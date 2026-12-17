using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Management;
using System.Text;
using System.Threading.Tasks;

namespace NiasDiagnostic
{
    // Builds the PC Specifications cards. Independent probes run in parallel so the
    // page fills in about as fast as the slowest WMI query instead of their sum.
    public static class SystemInfoProbe
    {
        public static Dictionary<string, string> ReadAll()
        {
            Dictionary<string, Task<string>> tasks = new Dictionary<string, Task<string>>();
            tasks["Windows & computer"] = Task.Run(delegate { return DescribeWindows(); });
            tasks["Processor"] = Task.Run(delegate { return DescribeProcessor(); });
            tasks["Memory"] = Task.Run(delegate { return SpecProbe.DescribeMemory(); });
            tasks["Motherboard & BIOS"] = Task.Run(delegate { return DescribeMotherboard(); });
            tasks["Graphics"] = Task.Run(delegate { return SpecProbe.DescribeGraphics(); });
            tasks["Storage & free space"] = Task.Run(delegate { return StorageProbe.Describe(); });
            tasks["Network"] = Task.Run(delegate { return NetworkProbe.Describe(); });

            try { Task.WaitAll(tasks.Values.ToArray()); }
            catch { }

            Dictionary<string, string> result = new Dictionary<string, string>();
            foreach (KeyValuePair<string, Task<string>> pair in tasks)
            {
                string value = "";
                try
                {
                    if (pair.Value.Status == TaskStatus.RanToCompletion) value = pair.Value.Result;
                }
                catch { }
                if (string.IsNullOrEmpty(value)) value = "Not reported";
                result[pair.Key] = value;
            }
            return result;
        }

        static string DescribeWindows()
        {
            string caption = Wmi("SELECT Caption FROM Win32_OperatingSystem", "Caption");
            string version = Wmi("SELECT Version FROM Win32_OperatingSystem", "Version");
            string build = Wmi("SELECT BuildNumber FROM Win32_OperatingSystem", "BuildNumber");
            string architecture = Wmi("SELECT OSArchitecture FROM Win32_OperatingSystem", "OSArchitecture");
            string manufacturer = Wmi("SELECT Manufacturer FROM Win32_ComputerSystem", "Manufacturer");
            string model = Wmi("SELECT Model FROM Win32_ComputerSystem", "Model");
            DateTime installed = DateValue("SELECT InstallDate FROM Win32_OperatingSystem", "InstallDate");
            DateTime booted = DateValue("SELECT LastBootUpTime FROM Win32_OperatingSystem", "LastBootUpTime");

            StringBuilder sb = new StringBuilder();
            sb.Append(caption + " \u00B7 Version " + version + " \u00B7 Build " + build +
                (string.IsNullOrEmpty(architecture) ? "" : " \u00B7 " + architecture));
            sb.AppendLine();
            sb.Append("Computer: " + manufacturer + " " + model + " \u00B7 Name: " + Environment.MachineName);
            if (installed != DateTime.MinValue || booted != DateTime.MinValue)
            {
                sb.AppendLine();
                List<string> facts = new List<string>();
                if (installed != DateTime.MinValue)
                    facts.Add("Installed " + installed.ToString("MMM d, yyyy", CultureInfo.InvariantCulture));
                if (booted != DateTime.MinValue)
                    facts.Add("Uptime " + Uptime(DateTime.Now - booted));
                sb.Append(string.Join(" \u00B7 ", facts.ToArray()));
            }
            return sb.ToString();
        }

        static string DescribeProcessor()
        {
            string name = Wmi("SELECT Name FROM Win32_Processor", "Name");
            string cores = Wmi("SELECT NumberOfCores FROM Win32_Processor", "NumberOfCores");
            string logical = Wmi("SELECT NumberOfLogicalProcessors FROM Win32_Processor", "NumberOfLogicalProcessors");
            string current = Wmi("SELECT CurrentClockSpeed FROM Win32_Processor", "CurrentClockSpeed");
            string maximum = Wmi("SELECT MaxClockSpeed FROM Win32_Processor", "MaxClockSpeed");
            string socket = Wmi("SELECT SocketDesignation FROM Win32_Processor", "SocketDesignation");

            StringBuilder sb = new StringBuilder();
            sb.Append(name);
            sb.AppendLine();
            List<string> facts = new List<string>();
            facts.Add(cores + " cores / " + logical + " logical processors");
            long currentMhz = ParseLong(current);
            long maxMhz = ParseLong(maximum);
            if (maxMhz > 0)
                facts.Add((currentMhz > 0
                    ? (currentMhz / 1000.0).ToString("0.0#", CultureInfo.InvariantCulture) + " GHz current / "
                    : "") + (maxMhz / 1000.0).ToString("0.0#", CultureInfo.InvariantCulture) + " GHz max");
            if (!string.IsNullOrEmpty(socket) && socket != "Not reported") facts.Add("Socket " + socket);
            sb.Append(string.Join(" \u00B7 ", facts.ToArray()));
            return sb.ToString();
        }

        static string DescribeMotherboard()
        {
            string boardMaker = Wmi("SELECT Manufacturer FROM Win32_BaseBoard", "Manufacturer");
            string board = Wmi("SELECT Product FROM Win32_BaseBoard", "Product");
            string biosMaker = Wmi("SELECT Manufacturer FROM Win32_BIOS", "Manufacturer");
            string bios = Wmi("SELECT SMBIOSBIOSVersion FROM Win32_BIOS", "SMBIOSBIOSVersion");
            DateTime released = DateValue("SELECT ReleaseDate FROM Win32_BIOS", "ReleaseDate");

            StringBuilder sb = new StringBuilder();
            sb.Append(boardMaker + " " + board);
            sb.AppendLine();
            sb.Append(biosMaker + " " + bios);
            if (released != DateTime.MinValue)
                sb.Append(" \u00B7 BIOS date " + released.ToString("MMM d, yyyy", CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        static string Uptime(TimeSpan span)
        {
            if (span.TotalMinutes < 1) return "just started";
            if (span.TotalHours < 1)
                return ((int)span.TotalMinutes).ToString(CultureInfo.InvariantCulture) + " minutes";
            if (span.TotalDays < 1)
                return (int)span.TotalHours + " hours, " + span.Minutes + " minutes";
            return (int)span.TotalDays + (span.TotalDays < 2 ? " day, " : " days, ") +
                span.Hours + " hours";
        }

        static long ParseLong(string text)
        {
            long value;
            return long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
                ? value : 0;
        }

        static string Wmi(string query, string property)
        {
            try
            {
                using (ManagementObjectSearcher search = new ManagementObjectSearcher(query))
                using (ManagementObjectCollection results = search.Get())
                    foreach (ManagementObject item in results)
                    {
                        object value = item[property];
                        if (value != null)
                        {
                            string text = Convert.ToString(value, CultureInfo.InvariantCulture);
                            if (!string.IsNullOrEmpty(text)) return text.Trim();
                        }
                    }
            }
            catch { }
            return "Not reported";
        }

        static DateTime DateValue(string query, string property)
        {
            try
            {
                using (ManagementObjectSearcher search = new ManagementObjectSearcher(query))
                using (ManagementObjectCollection results = search.Get())
                    foreach (ManagementObject item in results)
                    {
                        object value = item[property];
                        if (value != null)
                            return ManagementDateTimeConverter.ToDateTime(
                                Convert.ToString(value, CultureInfo.InvariantCulture));
                    }
            }
            catch { }
            return DateTime.MinValue;
        }
    }
}
