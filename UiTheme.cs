using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace NiasDiagnostic
{
    // Shared palette, cached fonts, and common control styling.
    internal static class UiTheme
    {
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr hwnd, string subAppName, string subIdList);

        public static readonly Color Bg = Color.FromArgb(5, 6, 7);
        public static readonly Color Surface = Color.FromArgb(14, 16, 19);
        public static readonly Color Card = Color.FromArgb(24, 27, 32);
        public static readonly Color Stroke = Color.FromArgb(37, 41, 47);
        public static readonly Color TextColor = Color.FromArgb(244, 246, 248);
        public static readonly Color Muted = Color.FromArgb(160, 167, 176);
        public static readonly Color Subtle = Color.FromArgb(105, 113, 124);
        public static readonly Color Accent = Color.FromArgb(89, 226, 189);
        public static readonly Color Amber = Color.FromArgb(245, 189, 88);
        public static readonly Color Danger = Color.FromArgb(255, 119, 119);
        public static readonly Color SelectedBg = Color.FromArgb(23, 33, 30);
        public static readonly Color SelectedText = Color.FromArgb(7, 21, 16);
        public static readonly Color BannerBg = Color.FromArgb(38, 32, 18);
        public static readonly Color ButtonHover = Color.FromArgb(37, 42, 49);
        public static readonly Color ButtonPressed = Color.FromArgb(47, 55, 62);

        public static readonly Font BodyFont = new Font("Segoe UI", 9F);
        public static readonly Font ButtonFont = new Font("Segoe UI Semibold", 8.5F);
        public static readonly Font CategoryFont = new Font("Segoe UI Semibold", 9F);
        public static readonly Font SmallSemiboldFont = new Font("Segoe UI Semibold", 8F);
        public static readonly Font ToolFont = new Font("Segoe UI Semibold", 8F);

        public static Button MakeButton(string text, Color background, Color foreground)
        {
            Button button = new Button {
                Text = text, BackColor = background, ForeColor = foreground,
                FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false, UseMnemonic = false,
                Font = ButtonFont, Cursor = Cursors.Hand
            };
            button.FlatAppearance.BorderColor = Stroke;
            button.FlatAppearance.MouseOverBackColor = ButtonHover;
            button.FlatAppearance.MouseDownBackColor = ButtonPressed;
            return button;
        }

        public static void EnableDarkTheme(Control control)
        {
            if (control == null) return;
            control.HandleCreated += delegate { ApplyExplorerTheme(control); };
            if (control.IsHandleCreated) ApplyExplorerTheme(control);
        }

        static void ApplyExplorerTheme(Control control)
        {
            try { SetWindowTheme(control.Handle, "DarkMode_Explorer", null); }
            catch { }
        }

        public static Color SeverityColor(string level)
        {
            if (level == null) return Accent;
            if (level.IndexOf("critical", StringComparison.OrdinalIgnoreCase) >= 0 ||
                level.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0)
                return Danger;
            if (level.IndexOf("warning", StringComparison.OrdinalIgnoreCase) >= 0)
                return Amber;
            return Accent;
        }
    }
}
