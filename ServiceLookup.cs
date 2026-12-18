using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace NiasDiagnostic
{
    // Resolves service and driver names from Event Log records to local
    // Services registry metadata (display name, type, start mode, image path).
    public static class ServiceLookup
    {
        public sealed class ServiceInfo
        {
            public string Name = "";
            public string DisplayName = "";
            public string Description = "";
            public string Type = "";
            public string StartMode = "";
            public string ImagePath = "";
            public bool Found;
        }

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        static extern int SHLoadIndirectString(string pszSource, StringBuilder pszOutBuf,
            int cchOutBuf, IntPtr ppvReserved);

        static readonly Dictionary<string, ServiceInfo> Cache =
            new Dictionary<string, ServiceInfo>(StringComparer.OrdinalIgnoreCase);
        static readonly object Sync = new object();

        public static ServiceInfo Find(string name)
        {
            name = CleanName(name);
            ServiceInfo missing = new ServiceInfo();
            missing.Name = name;
            if (name.Length == 0) return missing;
            lock (Sync)
            {
                ServiceInfo cached;
                if (Cache.TryGetValue(name, out cached)) return cached;
            }
            ServiceInfo info = Load(name);
            lock (Sync) { Cache[name] = info; }
            return info;
        }

        public static string CleanName(string name)
        {
            string text = (name ?? "").Trim();
            if (text.Length >= 2 && text[0] == '"' && text[text.Length - 1] == '"')
                text = text.Substring(1, text.Length - 2).Trim();
            if (text.StartsWith(@"\Driver\", StringComparison.OrdinalIgnoreCase))
                text = text.Substring(8).Trim();
            return text;
        }

        // SCM 7026 stores one or more driver names in a single parameter.
        public static string[] SplitNames(string raw)
        {
            List<string> names = new List<string>();
            if (string.IsNullOrEmpty(raw)) return names.ToArray();
            string[] chunks = raw.Split(new char[] { '\r', '\n', ',', ';', '\t' },
                StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < chunks.Length; i++)
            {
                string chunk = CleanName(chunks[i]);
                if (chunk.Length == 0) continue;
                if (chunk.IndexOf(' ') >= 0)
                {
                    ServiceInfo whole = Find(chunk);
                    if (whole.Found)
                    {
                        AddUnique(names, chunk);
                        continue;
                    }
                    string[] parts = chunk.Split(new char[] { ' ', '\t' },
                        StringSplitOptions.RemoveEmptyEntries);
                    for (int p = 0; p < parts.Length; p++)
                    {
                        string part = CleanName(parts[p]);
                        if (part.Length > 0) AddUnique(names, part);
                    }
                    continue;
                }
                AddUnique(names, chunk);
            }
            return names.ToArray();
        }

        public static string Describe(ServiceInfo info)
        {
            if (info == null || !info.Found)
                return "not found in the local Services registry (removed, third-party, or not installed)";
            List<string> parts = new List<string>();
            if (info.Type.Length > 0) parts.Add(info.Type);
            if (info.StartMode.Length > 0) parts.Add(info.StartMode);
            if (info.ImagePath.Length > 0) parts.Add(info.ImagePath);
            string label = info.DisplayName.Length > 0 ? info.DisplayName : info.Name;
            if (parts.Count == 0) return label;
            return label + " (" + string.Join(", ", parts.ToArray()) + ")";
        }

        static void AddUnique(List<string> names, string name)
        {
            for (int i = 0; i < names.Count; i++)
                if (string.Equals(names[i], name, StringComparison.OrdinalIgnoreCase)) return;
            names.Add(name);
        }

        static ServiceInfo Load(string name)
        {
            ServiceInfo info = new ServiceInfo();
            info.Name = name;
            if (name.IndexOf('\\') >= 0 || name.IndexOf('/') >= 0) return info;
            try
            {
                using (RegistryKey services = Registry.LocalMachine.OpenSubKey(
                    @"SYSTEM\CurrentControlSet\Services"))
                {
                    if (services == null) return info;
                    using (RegistryKey key = services.OpenSubKey(name))
                    {
                        if (key == null) return info;
                        info.Found = true;
                        string displayName = ResolveText(ReadString(key, "DisplayName"));
                        info.DisplayName = displayName.Length > 0 ? displayName : name;
                        info.Description = ResolveText(ReadString(key, "Description"));
                        info.ImagePath = NormalizeImagePath(ReadString(key, "ImagePath"));
                        info.Type = TypeName(ReadInt(key, "Type", 0));
                        info.StartMode = StartName(ReadInt(key, "Start", -1));
                    }
                }
            }
            catch
            {
                // Registry metadata is optional; fall back to the raw event name.
            }
            return info;
        }

        static string ReadString(RegistryKey key, string name)
        {
            try
            {
                object value = key.GetValue(name);
                return value == null ? "" :
                    Convert.ToString(value, CultureInfo.InvariantCulture).Trim();
            }
            catch
            {
                return "";
            }
        }

        static int ReadInt(RegistryKey key, string name, int fallback)
        {
            try
            {
                object value = key.GetValue(name);
                if (value is int) return (int)value;
                int parsed;
                if (value != null && int.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture),
                    NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                    return parsed;
            }
            catch
            {
            }
            return fallback;
        }

        static string ResolveText(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            raw = raw.Trim();
            if (raw.StartsWith("@"))
            {
                try
                {
                    string expanded = Environment.ExpandEnvironmentVariables(raw);
                    StringBuilder buffer = new StringBuilder(1024);
                    int hr = SHLoadIndirectString(expanded, buffer, buffer.Capacity, IntPtr.Zero);
                    if (hr == 0 && buffer.Length > 0) return buffer.ToString().Trim();
                }
                catch
                {
                }
                return "";
            }
            return raw;
        }

        static string NormalizeImagePath(string raw)
        {
            string path = (raw ?? "").Trim();
            if (path.Length == 0) return "";
            string arguments = "";
            if (path[0] == '"')
            {
                int end = path.IndexOf('"', 1);
                if (end > 1)
                {
                    arguments = path.Substring(end + 1).Trim();
                    path = path.Substring(1, end - 1);
                }
                else
                {
                    path = path.Trim('"');
                }
            }
            path = Environment.ExpandEnvironmentVariables(path);
            if (path.StartsWith(@"\??\", StringComparison.OrdinalIgnoreCase))
                path = path.Substring(4);
            if (path.StartsWith(@"\SystemRoot\", StringComparison.OrdinalIgnoreCase))
            {
                path = @"%SystemRoot%\" + path.Substring(12);
            }
            else if (!System.IO.Path.IsPathRooted(path) && path.IndexOf(':') < 0)
            {
                path = @"%SystemRoot%\" + path;
            }
            return arguments.Length == 0 ? path : path + " " + arguments;
        }

        static string TypeName(int type)
        {
            if ((type & 0x1) != 0)
                return (type & 0x2) != 0 ? "kernel/file system driver" : "kernel driver";
            if ((type & 0x2) != 0) return "file system driver";
            if ((type & 0x10) != 0) return "Windows service (own process)";
            if ((type & 0x20) != 0) return "Windows service (shared process)";
            return type == 0 ? "" : "Windows service";
        }

        static string StartName(int start)
        {
            switch (start)
            {
                case 0: return "boot start";
                case 1: return "system start";
                case 2: return "automatic";
                case 3: return "manual";
                case 4: return "disabled";
                default: return "";
            }
        }
    }
}
