using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace NiasDiagnostic
{
    public sealed class AppSettings
    {
        public int RangeIndex = TimeRanges.DefaultIndex;
        public bool CheckForUpdates = true;
        public bool BroadScan;

        static string FilePath
        {
            get
            {
                string folder = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Nias Workshop Diagnostic Tool");
                return Path.Combine(folder, "settings.txt");
            }
        }

        public static AppSettings Load()
        {
            AppSettings settings = new AppSettings();
            try
            {
                if (!File.Exists(FilePath)) return settings;
                Dictionary<string, string> values = new Dictionary<string, string>(
                    StringComparer.OrdinalIgnoreCase);
                foreach (string line in File.ReadAllLines(FilePath))
                {
                    int split = line.IndexOf('=');
                    if (split <= 0) continue;
                    values[line.Substring(0, split).Trim()] = line.Substring(split + 1).Trim();
                }
                int range;
                if (int.TryParse(Value(values, "range"), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out range) &&
                    range >= 0 && range < TimeRanges.All.Length)
                    settings.RangeIndex = range;
                string check = Value(values, "checkForUpdates");
                if (check.Length > 0)
                    settings.CheckForUpdates = !check.Equals("false", StringComparison.OrdinalIgnoreCase);
                string broad = Value(values, "broadScan");
                if (broad.Length > 0)
                    settings.BroadScan = broad.Equals("true", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                // Missing or unreadable settings fall back to defaults.
            }
            return settings;
        }

        public void Save()
        {
            try
            {
                string folder = Path.GetDirectoryName(FilePath);
                if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
                File.WriteAllText(FilePath,
                    "range=" + RangeIndex.ToString(CultureInfo.InvariantCulture) + Environment.NewLine +
                    "checkForUpdates=" + (CheckForUpdates ? "true" : "false") + Environment.NewLine +
                    "broadScan=" + (BroadScan ? "true" : "false") + Environment.NewLine);
            }
            catch
            {
                // Saving settings is best effort and must not block closing.
            }
        }

        static string Value(Dictionary<string, string> values, string key)
        {
            string value;
            return values.TryGetValue(key, out value) ? value : "";
        }
    }
}
