using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace NiasDiagnostic
{
    // Resolves device instance/hardware IDs from the local Enum registry so
    // hardware events can show the friendly device name and location.
    public static class DeviceLookup
    {
        public sealed class DeviceInfo
        {
            public string DeviceId = "";
            public string Name = "";
            public string Description = "";
            public string Location = "";
            public string Service = "";
            public string Manufacturer = "";
            public bool Found;
        }

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        static extern int SHLoadIndirectString(string pszSource, StringBuilder pszOutBuf,
            int cchOutBuf, IntPtr ppvReserved);

        static readonly Dictionary<string, DeviceInfo> Cache =
            new Dictionary<string, DeviceInfo>(StringComparer.OrdinalIgnoreCase);
        static readonly object Sync = new object();

        public static DeviceInfo Find(string deviceId)
        {
            string id = (deviceId ?? "").Trim();
            if (id.StartsWith(@"\\?\", StringComparison.OrdinalIgnoreCase))
                id = id.Substring(4);
            if (id.StartsWith(@"\??\", StringComparison.OrdinalIgnoreCase))
                id = id.Substring(4);
            id = id.TrimStart('\\');
            DeviceInfo empty = new DeviceInfo();
            empty.DeviceId = id;
            if (id.Length == 0) return empty;
            lock (Sync)
            {
                DeviceInfo cached;
                if (Cache.TryGetValue(id, out cached)) return cached;
            }
            DeviceInfo info = Load(id);
            info.DeviceId = id;
            lock (Sync) { Cache[id] = info; }
            return info;
        }

        public static string Describe(DeviceInfo info)
        {
            if (info == null || !info.Found) return "";
            List<string> parts = new List<string>();
            if (!string.IsNullOrEmpty(info.Name)) parts.Add(info.Name);
            if (!string.IsNullOrEmpty(info.Manufacturer) &&
                !string.Equals(info.Manufacturer, info.Name, StringComparison.OrdinalIgnoreCase))
                parts.Add(info.Manufacturer);
            if (!string.IsNullOrEmpty(info.Location)) parts.Add(info.Location);
            if (!string.IsNullOrEmpty(info.Service)) parts.Add("driver service " + info.Service);
            return string.Join("; ", parts.ToArray());
        }

        static DeviceInfo Load(string id)
        {
            DeviceInfo info = new DeviceInfo();
            try
            {
                int slash = id.IndexOf('\\');
                if (slash <= 0 || slash >= id.Length - 1) return info;
                string root = id.Substring(0, slash);
                string rest = id.Substring(slash + 1);
                using (RegistryKey enumKey = Registry.LocalMachine.OpenSubKey(
                    @"SYSTEM\CurrentControlSet\Enum"))
                {
                    if (enumKey == null) return info;
                    using (RegistryKey rootKey = enumKey.OpenSubKey(root))
                    {
                        if (rootKey == null) return info;
                        using (RegistryKey exact = rootKey.OpenSubKey(rest))
                        {
                            if (exact != null)
                            {
                                Fill(info, exact);
                                info.Found = true;
                                return info;
                            }
                        }
                        // Hardware IDs (for example PCI\VEN_8086&DEV_7A3B&SUBSYS_...) sit
                        // above one or more instance subkeys.
                        using (RegistryKey hardware = rootKey.OpenSubKey(rest))
                        {
                            if (hardware != null) Fill(info, hardware);
                        }
                        if (!info.Found)
                        {
                            // Search direct child instance keys for a hardware-ID prefix.
                            foreach (string sub in rootKey.GetSubKeyNames())
                            {
                                using (RegistryKey hardware = rootKey.OpenSubKey(sub))
                                {
                                    if (hardware == null) continue;
                                    if (rest.IndexOf(sub, StringComparison.OrdinalIgnoreCase) >= 0)
                                    {
                                        Fill(info, hardware);
                                        break;
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
                // Registry metadata is optional; event details still show the raw ID.
            }
            return info;
        }

        static void Fill(DeviceInfo info, RegistryKey key)
        {
            try
            {
                string desc = ReadString(key, "DeviceDesc");
                string friendly = ReadString(key, "FriendlyName");
                string location = ReadString(key, "LocationInformation");
                string mfg = ReadString(key, "Mfg");
                string service = ReadString(key, "Service");
                info.Description = ResolveText(desc);
                string friendlyText = ResolveText(friendly);
                string name = friendlyText.Length > 0 ? friendlyText : info.Description;
                info.Name = name;
                info.Location = ResolveLocation(location);
                info.Manufacturer = ResolveText(mfg);
                info.Service = service;
                // A hardware-ID key without a DeviceDesc still holds instance subkeys.
                if (info.Description.Length == 0 && info.Name.Length == 0 && info.Location.Length == 0)
                {
                    foreach (string sub in key.GetSubKeyNames())
                    {
                        using (RegistryKey child = key.OpenSubKey(sub))
                        {
                            if (child == null) continue;
                            string childDesc = ReadString(child, "DeviceDesc");
                            if (childDesc.Length > 0)
                            {
                                Fill(info, child);
                                return;
                            }
                        }
                    }
                    return;
                }
                info.Found = true;
            }
            catch
            {
            }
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

        static string ResolveText(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            raw = raw.Trim();
            if (!raw.StartsWith("@", StringComparison.Ordinal)) return raw;
            try
            {
                string expanded = Environment.ExpandEnvironmentVariables(raw);
                StringBuilder buffer = new StringBuilder(1024);
                int hr = SHLoadIndirectString(expanded, buffer, buffer.Capacity, IntPtr.Zero);
                if (hr == 0 && buffer.Length > 0)
                {
                    string resolved = buffer.ToString().Trim();
                    if (resolved.Length > 0) return resolved;
                }
            }
            catch
            {
            }
            // Registry values such as
            // "@oem107.inf,%pci\ven_8086&dev_7a3bdesc%;Intel(R) PCI Express Root Port #4 - 7A3B"
            // carry the English fallback after the last semicolon.
            int semicolon = raw.LastIndexOf(';');
            if (semicolon >= 0 && semicolon < raw.Length - 1)
                return raw.Substring(semicolon + 1).Trim();
            return "";
        }

        static string ResolveLocation(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            raw = raw.Trim();
            if (!raw.StartsWith("@", StringComparison.Ordinal)) return raw;
            string[] parts = raw.Split(';');
            if (parts.Length < 2) return ResolveText(raw);
            string format = ResolveResourceFormat(parts[0] + ";" + parts[1]);
            if (format.Length == 0) format = parts[1].Trim();
            string args = parts.Length >= 3 ? parts[2].Trim() : "";
            if (args.Length >= 2 && args[0] == '(' && args[args.Length - 1] == ')')
                args = args.Substring(1, args.Length - 2);
            if (args.Length == 0) return format;
            string[] values = args.Split(',');
            for (int i = 0; i < values.Length && i < 8; i++)
            {
                string token = "%" + (i + 1).ToString(CultureInfo.InvariantCulture);
                format = format.Replace(token, values[i].Trim());
            }
            return format;
        }

        static string ResolveResourceFormat(string source)
        {
            try
            {
                // Try the resource handler first (parts[0] is @file,#id).
                string[] bits = source.Split(';');
                string resource = bits.Length > 0 ? bits[0].Trim() : source;
                string expanded = Environment.ExpandEnvironmentVariables(resource);
                StringBuilder buffer = new StringBuilder(512);
                int hr = SHLoadIndirectString(expanded, buffer, buffer.Capacity, IntPtr.Zero);
                if (hr == 0 && buffer.Length > 0)
                {
                    string resolved = buffer.ToString().Trim();
                    if (resolved.Length > 0 && resolved.IndexOf('%') >= 0) return resolved;
                }
            }
            catch
            {
            }
            return "";
        }
    }
}
