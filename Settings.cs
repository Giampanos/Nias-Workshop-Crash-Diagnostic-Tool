using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace NiasDiagnostic
{
    public sealed class AppSettings
    {
        public bool Loaded;
        public Rectangle Bounds;
        public bool Maximized;
        public int RangeIndex = 6;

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
                int left, top, width, height, range;
                if (int.TryParse(Value(values, "left"), NumberStyles.Integer, CultureInfo.InvariantCulture, out left) &&
                    int.TryParse(Value(values, "top"), NumberStyles.Integer, CultureInfo.InvariantCulture, out top) &&
                    int.TryParse(Value(values, "width"), NumberStyles.Integer, CultureInfo.InvariantCulture, out width) &&
                    int.TryParse(Value(values, "height"), NumberStyles.Integer, CultureInfo.InvariantCulture, out height) &&
                    width >= 640 && height >= 480)
                {
                    settings.Bounds = new Rectangle(left, top, width, height);
                    settings.Loaded = true;
                }
                if (int.TryParse(Value(values, "range"), NumberStyles.Integer, CultureInfo.InvariantCulture, out range) &&
                    range >= 0 && range < 16)
                    settings.RangeIndex = range;
                settings.Maximized = Value(values, "maximized") == "1";
            }
            catch { }
            return settings;
        }

        public void Save(Form form)
        {
            try
            {
                Rectangle bounds = form.WindowState == FormWindowState.Normal
                    ? form.Bounds : form.RestoreBounds;
                string folder = Path.GetDirectoryName(FilePath);
                if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
                File.WriteAllText(FilePath,
                    "left=" + bounds.Left.ToString(CultureInfo.InvariantCulture) + Environment.NewLine +
                    "top=" + bounds.Top.ToString(CultureInfo.InvariantCulture) + Environment.NewLine +
                    "width=" + bounds.Width.ToString(CultureInfo.InvariantCulture) + Environment.NewLine +
                    "height=" + bounds.Height.ToString(CultureInfo.InvariantCulture) + Environment.NewLine +
                    "maximized=" + (form.WindowState == FormWindowState.Maximized ? "1" : "0") + Environment.NewLine +
                    "range=" + RangeIndex.ToString(CultureInfo.InvariantCulture) + Environment.NewLine);
            }
            catch { }
        }

        public static bool IsOnScreen(Rectangle bounds)
        {
            foreach (Screen screen in Screen.AllScreens)
                if (bounds.IntersectsWith(screen.WorkingArea)) return true;
            return false;
        }

        static string Value(Dictionary<string, string> values, string key)
        {
            string value;
            return values.TryGetValue(key, out value) ? value : "";
        }
    }
}
