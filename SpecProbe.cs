using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Management;
using System.Text;
using Microsoft.Win32;

namespace NiasDiagnostic
{
    // Memory and graphics details for the PC Specifications page.
    public static class SpecProbe
    {
        public static string DescribeMemory()
        {
            List<string> parts = new List<string>();
            long installed = 0;
            int modules = 0;
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT Capacity, Speed, ConfiguredClockSpeed, Manufacturer, PartNumber, " +
                    "DeviceLocator, BankLabel, SMBIOSMemoryType, MemoryType, FormFactor " +
                    "FROM Win32_PhysicalMemory"))
                using (ManagementObjectCollection items = searcher.Get())
                {
                    foreach (ManagementObject item in items)
                    {
                        long capacity = ToLong(item["Capacity"]);
                        installed += capacity;
                        modules++;

                        long speed = ToLong(item["ConfiguredClockSpeed"]);
                        if (speed <= 0) speed = ToLong(item["Speed"]);
                        string type = MapMemoryType(ToLong(item["SMBIOSMemoryType"]),
                            ToLong(item["MemoryType"]));
                        string form = MapFormFactor(ToLong(item["FormFactor"]));

                        string first = FormatBytes(capacity);
                        if (!string.IsNullOrEmpty(type) && speed > 0)
                            first += " " + type + "-" + speed.ToString(CultureInfo.InvariantCulture);
                        else if (!string.IsNullOrEmpty(type)) first += " " + type;
                        else if (speed > 0) first += " " + speed.ToString(CultureInfo.InvariantCulture) + " MHz";
                        if (!string.IsNullOrEmpty(form)) first += " " + form;
                        parts.Add(first);

                        List<string> detail = new List<string>();
                        string slot = Text(item["DeviceLocator"]);
                        if (string.IsNullOrEmpty(slot)) slot = Text(item["BankLabel"]);
                        if (!string.IsNullOrEmpty(slot)) detail.Add(slot);
                        string maker = Text(item["Manufacturer"]);
                        if (!string.IsNullOrEmpty(maker) &&
                            !maker.Equals("Unknown", StringComparison.OrdinalIgnoreCase)) detail.Add(maker);
                        string part = Text(item["PartNumber"]);
                        if (!string.IsNullOrEmpty(part) &&
                            !part.Equals("Unknown", StringComparison.OrdinalIgnoreCase)) detail.Add(part);
                        if (detail.Count > 0) parts.Add("    " + string.Join(" \u00B7 ", detail.ToArray()));
                    }
                }
            }
            catch { }

            if (installed <= 0)
                installed = ToLong(WmiValue("SELECT TotalPhysicalMemory FROM Win32_ComputerSystem",
                    "TotalPhysicalMemory"));
            if (installed <= 0 && parts.Count == 0) return "Not reported";

            int slots;
            long maxCapacityKb;
            ReadMemoryArray(out slots, out maxCapacityKb);
            StringBuilder sb = new StringBuilder();
            sb.Append(FormatBytes(installed) + " installed");
            if (slots > 0 && modules > 0)
                sb.Append(" \u00B7 " + modules.ToString(CultureInfo.InvariantCulture) +
                    " of " + slots.ToString(CultureInfo.InvariantCulture) + " slots used");
            else if (modules > 0)
                sb.Append(" \u00B7 " + modules.ToString(CultureInfo.InvariantCulture) +
                    (modules == 1 ? " module" : " modules"));
            if (maxCapacityKb > 0)
                sb.Append(" \u00B7 max " + FormatBytes(maxCapacityKb * 1024L));

            if (parts.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine();
                foreach (string part in parts) sb.AppendLine(part);
            }
            return sb.ToString().TrimEnd('\r', '\n');
        }

        public static string DescribeGraphics()
        {
            List<string> blocks = new List<string>();
            Dictionary<string, long> dedicated = ReadDedicatedVideoMemory();
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT Name, AdapterRAM, DriverVersion, DriverDate, CurrentHorizontalResolution, " +
                    "CurrentVerticalResolution, CurrentRefreshRate, Status FROM Win32_VideoController"))
                using (ManagementObjectCollection items = searcher.Get())
                {
                    foreach (ManagementObject item in items)
                    {
                        string name = Text(item["Name"]);
                        if (string.IsNullOrEmpty(name)) continue;

                        long memory = 0;
                        long known;
                        if (dedicated.TryGetValue(name, out known)) memory = known;
                        else
                        {
                            long adapterRam = ToLong(item["AdapterRAM"]);
                            if (adapterRam > 0 && adapterRam < 4294967295L) memory = adapterRam;
                        }

                        List<string> facts = new List<string>();
                        if (memory > 0) facts.Add(FormatBytes(memory) + " VRAM");
                        string driver = Text(item["DriverVersion"]);
                        if (!string.IsNullOrEmpty(driver))
                        {
                            string date = FormatDriverDate(item["DriverDate"]);
                            facts.Add("Driver " + driver + (string.IsNullOrEmpty(date) ? "" : " (" + date + ")"));
                        }
                        long width = ToLong(item["CurrentHorizontalResolution"]);
                        long height = ToLong(item["CurrentVerticalResolution"]);
                        long hz = ToLong(item["CurrentRefreshRate"]);
                        if (width > 0 && height > 0)
                            facts.Add(width.ToString(CultureInfo.InvariantCulture) + " x " +
                                height.ToString(CultureInfo.InvariantCulture) +
                                (hz > 0 ? " @ " + hz.ToString(CultureInfo.InvariantCulture) + " Hz" : ""));
                        string status = Text(item["Status"]);
                        if (!string.IsNullOrEmpty(status) &&
                            !status.Equals("OK", StringComparison.OrdinalIgnoreCase)) facts.Add(status);

                        StringBuilder block = new StringBuilder();
                        block.Append(name);
                        if (facts.Count > 0)
                            block.AppendLine().Append(string.Join(" \u00B7 ", facts.ToArray()));
                        blocks.Add(block.ToString());
                    }
                }
            }
            catch { }

            if (blocks.Count == 0) return "Not reported";
            return string.Join(Environment.NewLine + Environment.NewLine, blocks.ToArray());
        }

        static void ReadMemoryArray(out int slots, out long maxCapacityKb)
        {
            slots = 0;
            maxCapacityKb = 0;
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT MemoryDevices, MaxCapacity, MaxCapacityEx FROM Win32_PhysicalMemoryArray"))
                using (ManagementObjectCollection items = searcher.Get())
                    foreach (ManagementObject item in items)
                    {
                        slots += (int)ToLong(item["MemoryDevices"]);
                        long capacity = ToLong(item["MaxCapacityEx"]);
                        if (capacity <= 0) capacity = ToLong(item["MaxCapacity"]);
                        if (capacity > maxCapacityKb) maxCapacityKb = capacity;
                    }
            }
            catch { }
        }

        static Dictionary<string, long> ReadDedicatedVideoMemory()
        {
            Dictionary<string, long> result = new Dictionary<string, long>(
                StringComparer.OrdinalIgnoreCase);
            try
            {
                using (RegistryKey displayClass = Registry.LocalMachine.OpenSubKey(
                    @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                {
                    if (displayClass == null) return result;
                    foreach (string name in displayClass.GetSubKeyNames())
                    {
                        if (name.Length != 4) continue;
                        using (RegistryKey adapter = displayClass.OpenSubKey(name))
                        {
                            if (adapter == null) continue;
                            object description = adapter.GetValue("DriverDesc");
                            object size = adapter.GetValue("HardwareInformation.qwMemorySize");
                            if (description == null || size == null) continue;
                            long bytes;
                            if (!long.TryParse(Convert.ToString(size, CultureInfo.InvariantCulture),
                                out bytes) || bytes <= 0) continue;
                            result[Convert.ToString(description)] = bytes;
                        }
                    }
                }
            }
            catch { }
            return result;
        }

        static object WmiValue(string query, string property)
        {
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(query))
                using (ManagementObjectCollection items = searcher.Get())
                    foreach (ManagementObject item in items)
                    {
                        object value = item[property];
                        if (value != null) return value;
                    }
            }
            catch { }
            return null;
        }

        static string Text(object value)
        {
            return value == null ? "" : Convert.ToString(value).Trim();
        }

        static long ToLong(object value)
        {
            if (value == null) return 0;
            try { return Convert.ToInt64(value, CultureInfo.InvariantCulture); }
            catch { return 0; }
        }

        static string FormatDriverDate(object value)
        {
            string text = Text(value);
            if (text.Length < 8) return "";
            DateTime date;
            if (DateTime.TryParseExact(text.Substring(0, 8), "yyyyMMdd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out date))
                return date.ToString("MMM yyyy", CultureInfo.InvariantCulture);
            return "";
        }

        static string MapMemoryType(long smbiosType, long legacyType)
        {
            switch (smbiosType)
            {
                case 20: return "DDR";
                case 21: return "DDR2";
                case 22: return "DDR2 FB-DIMM";
                case 24: return "DDR3";
                case 26: return "DDR4";
                case 27: return "LPDDR";
                case 28: return "LPDDR2";
                case 29: return "LPDDR3";
                case 30: return "LPDDR4";
                case 34: return "DDR5";
                case 35: return "LPDDR5";
            }
            switch (legacyType)
            {
                case 20: return "DDR";
                case 21: return "DDR2";
                case 22: return "DDR2 FB-DIMM";
                case 24: return "DDR3";
            }
            return "";
        }

        static string MapFormFactor(long value)
        {
            switch (value)
            {
                case 8: return "DIMM";
                case 12: return "SODIMM";
                case 13: return "SRIMM";
                case 24: return "FB-DIMM";
                default: return "";
            }
        }

        static string FormatBytes(long bytes)
        {
            if (bytes <= 0) return "unknown";
            double gigabytes = bytes / (1024.0 * 1024.0 * 1024.0);
            if (gigabytes >= 1.0)
                return gigabytes.ToString("0.#", CultureInfo.InvariantCulture) + " GB";
            double megabytes = bytes / (1024.0 * 1024.0);
            return megabytes.ToString("0", CultureInfo.InvariantCulture) + " MB";
        }
    }
}
