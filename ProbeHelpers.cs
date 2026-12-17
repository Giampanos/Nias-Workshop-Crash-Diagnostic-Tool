using System;
using System.Globalization;
using System.Management;

namespace NiasDiagnostic
{
    // Small shared wrappers for WMI value conversion and disk/network formatting.
    internal static class WmiHelper
    {
        public static string Text(object value)
        {
            return value == null ? "" : Convert.ToString(value, CultureInfo.InvariantCulture).Trim();
        }

        public static long ToLong(object value)
        {
            if (value == null) return 0;
            try { return Convert.ToInt64(value, CultureInfo.InvariantCulture); }
            catch { return 0; }
        }

        public static object Value(string query, string property)
        {
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(query))
                using (ManagementObjectCollection items = searcher.Get())
                {
                    foreach (ManagementObject item in items)
                    {
                        object value = item[property];
                        if (value == null) continue;
                        string text = Convert.ToString(value, CultureInfo.InvariantCulture);
                        if (!string.IsNullOrEmpty(text)) return value;
                    }
                }
            }
            catch
            {
                // WMI providers/classes are optional and unavailable on some systems.
            }
            return null;
        }

        public static string TextValue(string query, string property)
        {
            object value = Value(query, property);
            if (value == null) return "Not reported";
            string text = Convert.ToString(value, CultureInfo.InvariantCulture);
            return string.IsNullOrEmpty(text) ? "Not reported" : text.Trim();
        }
    }

    internal static class FormatUtil
    {
        // Memory and graphics sizes: GB with one decimal, or MB below 1 GB.
        public static string Bytes(long bytes)
        {
            if (bytes <= 0) return "unknown";
            double gigabytes = bytes / (1024.0 * 1024.0 * 1024.0);
            if (gigabytes >= 1.0)
                return gigabytes.ToString("0.#", CultureInfo.InvariantCulture) + " GB";
            double megabytes = bytes / (1024.0 * 1024.0);
            return megabytes.ToString("0", CultureInfo.InvariantCulture) + " MB";
        }

        // Storage sizes: TB above 1024 GB, otherwise GB.
        public static string DiskSize(long bytes)
        {
            if (bytes <= 0) return "unknown size";
            double gigabytes = bytes / (1024.0 * 1024.0 * 1024.0);
            if (gigabytes >= 1024.0)
                return (gigabytes / 1024.0).ToString("0.##", CultureInfo.InvariantCulture) + " TB";
            return gigabytes.ToString("0.#", CultureInfo.InvariantCulture) + " GB";
        }

        public static string Speed(ulong bitsPerSecond)
        {
            if (bitsPerSecond <= 0) return "";
            double gbps = bitsPerSecond / 1000000000.0;
            if (gbps >= 1.0)
                return gbps.ToString("0.##", CultureInfo.InvariantCulture) + " Gbps";
            double mbps = bitsPerSecond / 1000000.0;
            if (mbps >= 1.0)
                return mbps.ToString("0.#", CultureInfo.InvariantCulture) + " Mbps";
            return (bitsPerSecond / 1000.0).ToString("0", CultureInfo.InvariantCulture) + " Kbps";
        }
    }
}
