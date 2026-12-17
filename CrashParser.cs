using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace NiasDiagnostic
{
    public sealed class DumpInfo
    {
        public string Path = "";
        public string Kind = "";
        public string Note = "";
        public uint BugCheck;
        public string[] Params = new string[0];
        public long Size;
        public DateTime Modified = DateTime.MinValue;
    }

    // Parses Windows crash-dump headers (MEMORY.DMP / PAGE and MDMP minidumps).
    public static class CrashParser
    {
        static readonly Regex HexToken = new Regex("0x[0-9A-Fa-f]{1,16}", RegexOptions.Compiled);

        public static bool TryParseHex(string text, out uint value)
        {
            value = 0;
            if (string.IsNullOrEmpty(text)) return false;
            string s = text.Trim();
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s.Substring(2);
            if (s.Length == 0) return false;
            int end = 0;
            while (end < s.Length && Uri.IsHexDigit(s[end])) end++;
            if (end == 0) return false;
            s = s.Substring(0, end);
            if (s.Length > 8) s = s.Substring(s.Length - 8);
            return uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
        }

        public static bool TryParseNumber(string text, out uint value)
        {
            value = 0;
            if (string.IsNullOrEmpty(text)) return false;
            string s = text.Trim();
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                return TryParseHex(s, out value);

            bool digits = s.Length > 0 && s.Length <= 10;
            for (int i = 0; i < s.Length && digits; i++)
                if (s[i] < '0' || s[i] > '9') digits = false;
            if (digits)
                return uint.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);

            return TryParseHex(s, out value);
        }

        public static DumpInfo AnalyzeDump(string path)
        {
            DumpInfo dump = new DumpInfo();
            dump.Path = path;
            try
            {
                FileInfo info = new FileInfo(path);
                dump.Size = info.Length;
                dump.Modified = info.LastWriteTime;
            }
            catch { }

            try
            {
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    long length = stream.Length;
                    int headLength = (int)Math.Min(length, 4096L);
                    byte[] head = ReadBytes(stream, 0, headLength);
                    if (head.Length < 8)
                    {
                        dump.Kind = "Too small to be a dump";
                        dump.Note = "The file is smaller than a dump header.";
                        return dump;
                    }

                    string signature = Encoding.ASCII.GetString(head, 0, 4);
                    if (signature == "PAGE") ParsePageHeader(dump, head);
                    else if (signature == "MDMP") ParseMdmpHeader(dump, stream, head, length);
                    else
                    {
                        dump.Kind = "Not a Windows crash dump";
                        dump.Note = "File signature: " + SafeAscii(head, 8);
                    }
                }
            }
            catch (UnauthorizedAccessException)
            {
                dump.Note = "Access denied. Restart the tool as administrator to read this dump.";
            }
            catch (IOException ex)
            {
                dump.Note = "Could not read the dump: " + ex.Message;
            }
            catch (Exception ex)
            {
                dump.Note = "Could not read the dump: " + ex.Message;
            }
            return dump;
        }

        static void ParsePageHeader(DumpInfo dump, byte[] head)
        {
            string valid = SafeAscii(head, 4, 4);
            bool x64 = valid.IndexOf("64", StringComparison.Ordinal) >= 0;
            bool x86 = valid == "DUMP";
            if (!x64 && !x86)
                x64 = dump.Path != null && dump.Path.ToUpperInvariant().Contains("MEMORY");

            uint code = 0;
            ulong[] parameters = new ulong[4];

            if (x64)
            {
                dump.Kind = "Kernel crash dump (64-bit)";
                if (head.Length >= 0x3C) code = BitConverter.ToUInt32(head, 0x38);
                for (int i = 0; i < 4; i++)
                {
                    int offset = 0x40 + i * 8;
                    if (head.Length >= offset + 8) parameters[i] = BitConverter.ToUInt64(head, offset);
                }
            }
            else
            {
                dump.Kind = "Kernel crash dump (32-bit)";
                if (head.Length >= 0x2C) code = BitConverter.ToUInt32(head, 0x28);
                for (int i = 0; i < 4; i++)
                {
                    int offset = 0x2C + i * 4;
                    if (head.Length >= offset + 4) parameters[i] = BitConverter.ToUInt32(head, offset);
                }
            }

            if (code != 0)
            {
                dump.BugCheck = code;
                dump.Params = FormatParams(parameters, 4);
                dump.Note = "Bug check recorded in the dump header.";
            }
            else
            {
                dump.Note = "No bug check recorded in the header (the dump may be incomplete).";
            }
        }

        static void ParseMdmpHeader(DumpInfo dump, FileStream stream, byte[] head, long length)
        {
            dump.Kind = "Minidump (MDMP)";
            if (head.Length < 32) return;

            int streamCount = BitConverter.ToInt32(head, 8);
            uint directoryRva = BitConverter.ToUInt32(head, 12);
            if (streamCount <= 0 || streamCount > 4096 || directoryRva == 0 || directoryRva >= length) return;

            long directoryBytes = (long)streamCount * 12L;
            if (directoryBytes > 1024 * 512) return;
            byte[] directory;
            try { directory = ReadBytes(stream, directoryRva, (int)directoryBytes); }
            catch { return; }
            if (directory.Length < 12) return;

            ushort architecture = 0;
            bool haveBugCheck = false;
            int entries = directory.Length / 12;
            for (int i = 0; i < entries; i++)
            {
                int offset = i * 12;
                uint type = BitConverter.ToUInt32(directory, offset);
                uint size = BitConverter.ToUInt32(directory, offset + 4);
                uint rva = BitConverter.ToUInt32(directory, offset + 8);
                if (rva == 0 || rva >= length) continue;
                if (size > 1024 * 1024) continue;

                try
                {
                    if (type == 7 && size >= 2)
                    {
                        byte[] info = ReadBytes(stream, rva, 2);
                        if (info.Length >= 2) architecture = BitConverter.ToUInt16(info, 0);
                    }
                    else if (type == 26 && size >= 4)
                    {
                        byte[] data = ReadBytes(stream, rva, (int)Math.Min(size, 64));
                        if (data.Length >= 4)
                        {
                            uint code = BitConverter.ToUInt32(data, 0);
                            if (code != 0 && code < 0x20000000)
                            {
                                ulong[] parameters = new ulong[4];
                                bool is64 = architecture == 9 || architecture == 12 ||
                                    architecture == 6 || (architecture == 0 && data.Length >= 36);
                                for (int k = 0; k < 4; k++)
                                {
                                    if (is64)
                                    {
                                        int po = 4 + k * 8;
                                        if (data.Length >= po + 8) parameters[k] = BitConverter.ToUInt64(data, po);
                                    }
                                    else
                                    {
                                        int po = 4 + k * 4;
                                        if (data.Length >= po + 4) parameters[k] = BitConverter.ToUInt32(data, po);
                                    }
                                }
                                dump.BugCheck = code;
                                dump.Params = FormatParams(parameters, 4);
                                dump.Note = "Bug check recorded in the minidump.";
                                haveBugCheck = true;
                            }
                        }
                    }
                }
                catch { }
            }

            if (!haveBugCheck)
                dump.Note = "No bug check stream in this minidump (it may be an application dump).";
        }

        static string[] FormatParams(ulong[] parameters, int count)
        {
            List<string> list = new List<string>();
            for (int i = 0; i < count; i++)
            {
                if (parameters[i] == 0) continue;
                list.Add("0x" + parameters[i].ToString("X", CultureInfo.InvariantCulture));
            }
            return list.ToArray();
        }

        static byte[] ReadBytes(FileStream stream, long offset, int count)
        {
            if (offset < 0 || offset > stream.Length) return new byte[0];
            if (offset + count > stream.Length) count = (int)(stream.Length - offset);
            if (count <= 0) return new byte[0];
            byte[] buffer = new byte[count];
            stream.Position = offset;
            int read = 0;
            while (read < count)
            {
                int n = stream.Read(buffer, read, count - read);
                if (n <= 0) break;
                read += n;
            }
            if (read < count)
            {
                byte[] smaller = new byte[read];
                Array.Copy(buffer, smaller, read);
                return smaller;
            }
            return buffer;
        }

        static string SafeAscii(byte[] data, int offset, int count)
        {
            if (data == null || offset >= data.Length) return "";
            int n = Math.Min(count, data.Length - offset);
            StringBuilder sb = new StringBuilder(n);
            for (int i = 0; i < n; i++)
            {
                char c = (char)data[offset + i];
                sb.Append(c >= 32 && c < 127 ? c : '.');
            }
            return sb.ToString();
        }

        static string SafeAscii(byte[] data, int count)
        {
            return SafeAscii(data, 0, count);
        }
    }
}
