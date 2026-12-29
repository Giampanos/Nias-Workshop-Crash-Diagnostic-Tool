using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace NiasDiagnostic
{
    public sealed partial class MainForm : Form
    {
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, string lParam);
        const int EmSetCueBanner = 0x1501;

        static readonly Color Bg = UiTheme.Bg;
        static readonly Color Surface = UiTheme.Surface;
        static readonly Color Card = UiTheme.Card;
        static readonly Color Stroke = UiTheme.Stroke;
        static readonly Color TextColor = UiTheme.TextColor;
        static readonly Color Muted = UiTheme.Muted;
        static readonly Color Accent = UiTheme.Accent;
        static readonly Color Amber = UiTheme.Amber;
        static readonly Color BannerBg = UiTheme.BannerBg;

        static readonly string[] Categories = Scanner.Categories;
        static readonly string[] SpecificationHeadings = {
            "Windows & computer", "Processor", "Memory", "Motherboard & BIOS",
            "Graphics and Monitor", "Network", "Storage & free space"
        };

        readonly Dictionary<string, Button> navButtons = new Dictionary<string, Button>();
        readonly Dictionary<string, Label> metricValues = new Dictionary<string, Label>();
        readonly Dictionary<string, Button> categoryButtons = new Dictionary<string, Button>();
        readonly Dictionary<string, Panel> pages = new Dictionary<string, Panel>();
        readonly Dictionary<DiagnosticEvent, Panel> incidentTiles = new Dictionary<DiagnosticEvent, Panel>();
        readonly Dictionary<string, Label> specificationValues = new Dictionary<string, Label>();
        readonly List<TextBox> diagnosisTexts = new List<TextBox>();
        readonly AppSettings settings;
        readonly bool elevated;
        readonly bool skipUpdateCheck;
        bool startupUpdateStarted;
        List<DiagnosticEvent> events = new List<DiagnosticEvent>();
        List<DiagnosticEvent> routineEvents = new List<DiagnosticEvent>();
        List<EventGroup> visibleGroups = new List<EventGroup>();
        List<DiagnosticEvent> selectedOccurrences = new List<DiagnosticEvent>();
        EventGroup selectedGroup;
        Dictionary<string, string> systemInfo;
        ScanJob activeScan;
        ScanCoverage scanCoverage = new ScanCoverage();
        IncidentBuildResult incidentResult = new IncidentBuildResult();
        int scanRequest;
        bool scanning;
        bool errorOnly;
        bool showRoutine;
        bool broadScan;
        bool suppressRangeChange;
        bool suppressBroadChange;
        bool suppressOccurrenceChange;
        bool specsLoading;
        string scanNote = "";
        string scanRange = "";
        string searchQuery = "";
        EventSearchMode searchMode = EventSearchMode.Words;
        string activePage = "events";
        string activeCategory = "All Events";

        Label pageTitle, pageSubtitle, scanStatus, reportStatus, categoryCount, listHeadingLabel;
        TextBox diagnosisTitle, diagnosisCause, diagnosisFixes, diagnosisDates, diagnosisDetails;
        TextBox diagnosisTimeline, diagnosisCoverage;
        TextBox searchBox;
        Button scanButton, copyGuideButton, searchDriverButton, searchFailureButton, routineButton;
        CheckBox broadScanCheck;
        ComboBox timeRange, searchModeBox, occurrenceSelect;
        FlowLayoutPanel incidentList, categories, diagnosisContent, diagnosisSearchRow;
        Panel diagnosisScroll;
        TextBox reportPreview;
        Panel specifications, specificationsCards;
        Label specificationsStatus;
        ToolTip hints;

        public MainForm() : this(false)
        {
        }

        public MainForm(bool skipUpdateCheck)
        {
            this.skipUpdateCheck = skipUpdateCheck;
            settings = AppSettings.Load();
            elevated = AdminHelper.IsElevated();
            Text = "Nias Workshop Diagnostic Tool";
            try
            {
                using (Stream stream = typeof(MainForm).Assembly.GetManifestResourceStream(
                    "NiasDiagnostic.app.ico"))
                {
                    if (stream != null) Icon = new Icon(stream);
                }
            }
            catch { }
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            ClientSize = new Size(1320, 820);
            MinimumSize = new Size(1020, 680);
            BackColor = Bg;
            ForeColor = TextColor;
            Font = UiTheme.BodyFont;
            KeyPreview = true;
            BuildShell();
            ApplyStartupState();
            ShowPage("events");
            KeyDown += delegate(object sender, KeyEventArgs args) {
                if (args.KeyCode == Keys.F5)
                {
                    args.Handled = true;
                    StartScan();
                }
                else if (args.KeyCode == Keys.Escape)
                {
                    selectedGroup = null;
                    UpdateIncidentSelection();
                    ClearDiagnosis();
                }
                else if (args.Control && args.KeyCode == Keys.C && activePage == "report")
                {
                    args.Handled = true;
                    CopyReport();
                }
            };
            FormClosing += delegate
            {
                CancelActiveScan();
                scanRequest++;
                settings.RangeIndex = timeRange == null ? TimeRanges.DefaultIndex : timeRange.SelectedIndex;
                settings.BroadScan = broadScan;
                settings.Save();
            };
            Shown += delegate
            {
                StartScan();
                LoadSpecifications();
                if (settings.CheckForUpdates && !skipUpdateCheck)
                    StartStartupUpdateCheck();
            };
        }

        void ApplyStartupState()
        {
            int index = TimeRanges.ClampIndex(settings.RangeIndex);
            suppressRangeChange = true;
            timeRange.SelectedIndex = index;
            suppressRangeChange = false;
            broadScan = settings.BroadScan;
            if (broadScanCheck != null)
            {
                suppressBroadChange = true;
                broadScanCheck.Checked = broadScan;
                suppressBroadChange = false;
            }

            // Open as a large centered window covering about 80% of the screen.
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            int width = Math.Min(area.Width, Math.Max(MinimumSize.Width, (int)Math.Round(area.Width * 0.7935)));
            int height = Math.Min(area.Height, Math.Max(MinimumSize.Height, (int)Math.Round(area.Height * 0.7935)));
            WindowState = FormWindowState.Normal;
            StartPosition = FormStartPosition.Manual;
            Bounds = new Rectangle(area.Left + (area.Width - width) / 2,
                area.Top + (area.Height - height) / 2, width, height);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyDarkTitleBar();
        }

        void ApplyDarkTitleBar()
        {
            try
            {
                int enabled = 1;
                if (DwmSetWindowAttribute(Handle, 20, ref enabled, sizeof(int)) != 0)
                    DwmSetWindowAttribute(Handle, 19, ref enabled, sizeof(int));
                int caption = Surface.R | (Surface.G << 8) | (Surface.B << 16);
                int text = TextColor.R | (TextColor.G << 8) | (TextColor.B << 16);
                int border = Stroke.R | (Stroke.G << 8) | (Stroke.B << 16);
                DwmSetWindowAttribute(Handle, 35, ref caption, sizeof(int));
                DwmSetWindowAttribute(Handle, 36, ref text, sizeof(int));
                DwmSetWindowAttribute(Handle, 34, ref border, sizeof(int));
            }
            catch { }
        }

        void BuildShell()
        {
            TableLayoutPanel shell = new TableLayoutPanel {
                Dock = DockStyle.Fill, BackColor = Bg, ColumnCount = 2, RowCount = 1,
                Margin = Padding.Empty, Padding = Padding.Empty
            };
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 280));
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(shell);

            Panel sidebar = new Panel { Dock = DockStyle.Fill, BackColor = Surface };
            shell.Controls.Add(sidebar, 0, 0);
            BuildSidebar(sidebar);

            TableLayoutPanel workspace = new TableLayoutPanel {
                Dock = DockStyle.Fill, BackColor = Bg, ColumnCount = 1, RowCount = 3,
                Margin = Padding.Empty, Padding = Padding.Empty
            };
            workspace.RowStyles.Add(new RowStyle(SizeType.Absolute, 120));
            workspace.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            workspace.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
            shell.Controls.Add(workspace, 1, 0);
            BuildHeader(workspace);

            Panel pageHost = new Panel {
                Dock = DockStyle.Fill, BackColor = Bg,
                Padding = new Padding(25, 0, 25, 6), Margin = Padding.Empty
            };
            workspace.Controls.Add(pageHost, 0, 1);
            pages["events"] = BuildEventsPage();
            pages["system"] = BuildSpecificationsPage();
            pages["tools"] = BuildToolsPage();
            pages["report"] = BuildReportPage();
            pages["about"] = BuildAboutPage();
            foreach (KeyValuePair<string, Panel> page in pages)
            {
                page.Value.Dock = DockStyle.Fill;
                page.Value.Visible = false;
                pageHost.Controls.Add(page.Value);
            }
            string version = typeof(MainForm).Assembly.GetName().Version.ToString(3);
            Label footer = new Label {
                Text = "v" + version + "  \u2022  READ-ONLY  \u2022  GUIDANCE RUNS LOCALLY  \u2022  YOUR DATA STAYS HERE",
                Dock = DockStyle.Fill, BackColor = Bg, ForeColor = Muted,
                TextAlign = ContentAlignment.MiddleRight, Font = new Font("Segoe UI Semibold", 7.5F),
                Padding = new Padding(0, 0, 26, 0), AutoEllipsis = true
            };
            workspace.Controls.Add(footer, 0, 2);
        }

        void BuildSidebar(Control parent)
        {
            TableLayoutPanel layout = new TableLayoutPanel {
                Dock = DockStyle.Fill, BackColor = Surface, ColumnCount = 1, RowCount = 3,
                Padding = new Padding(0, 0, 0, 0)
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 190));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 118));
            parent.Controls.Add(layout);
            Panel brand = new Panel { Dock = DockStyle.Fill, BackColor = Surface };
            PictureBox mark = new PictureBox {
                Location = new Point(55, 12), Size = new Size(170, 170),
                BackColor = Surface, SizeMode = PictureBoxSizeMode.Zoom
            };
            try
            {
                using (Stream stream = typeof(MainForm).Assembly.GetManifestResourceStream(
                    "NiasDiagnostic.brand-logo.png"))
                {
                    if (stream != null)
                        using (Image image = Image.FromStream(stream))
                            mark.Image = new Bitmap(image);
                }
            }
            catch { }
            brand.Controls.Add(mark);
            layout.Controls.Add(brand, 0, 0);
            int menuSide = (280 - 198) / 2;
            FlowLayoutPanel menu = new FlowLayoutPanel {
                Dock = DockStyle.Fill, BackColor = Surface, FlowDirection = FlowDirection.TopDown,
                WrapContents = false, Padding = new Padding(menuSide, 12, 0, 0)
            };
            layout.Controls.Add(menu, 0, 1);
            menu.Controls.Add(new Label {
                Text = "MONITOR", Width = 198, Height = 28, ForeColor = UiTheme.Subtle,
                BackColor = Surface, Padding = new Padding(10, 8, 0, 0),
                Font = UiTheme.SmallSemiboldFont
            });
            AddNav(menu, "events", "\u25C8   Crash & Restart");
            AddNav(menu, "system", "\u25A6   PC Specs");
            AddNav(menu, "tools", "\u2699   System & Tools");
            AddNav(menu, "report", "\u25A4   Report");
            AddNav(menu, "about", "\u24D8   About");
            Label privacy = new Label {
                Text = "\u25CF  PRIVATE BY DESIGN\r\n\r\nRead-only checks.\r\nYour data stays on this PC.",
                Dock = DockStyle.Fill, BackColor = Surface, ForeColor = Accent,
                Padding = new Padding(18, 12, 8, 8), Font = new Font("Segoe UI", 8.5F)
            };
            layout.Controls.Add(privacy, 0, 2);
        }

        void AddNav(Control parent, string key, string text)
        {
            Button button = UiTheme.MakeButton(text, Surface, Muted);
            button.Width = 198;
            button.Height = 45;
            button.Margin = new Padding(0, 2, 0, 2);
            button.Padding = new Padding(10, 0, 4, 0);
            button.TextAlign = ContentAlignment.MiddleLeft;
            button.Font = UiTheme.BodyFont;
            button.Click += delegate { ShowPage(key); };
            navButtons[key] = button;
            parent.Controls.Add(button);
        }

        void BuildHeader(TableLayoutPanel parent)
        {
            Panel header = new Panel {
                Dock = DockStyle.Fill, BackColor = Bg, Padding = new Padding(25, 15, 25, 8)
            };
            parent.Controls.Add(header, 0, 0);
            Label eyebrow = new Label {
                Text = "WINDOWS DIAGNOSTICS  /  LOCAL ANALYSIS", AutoSize = true, UseMnemonic = false,
                Location = new Point(25, 14), ForeColor = Accent, BackColor = Bg,
                Font = UiTheme.SmallSemiboldFont
            };
            header.Controls.Add(eyebrow);
            pageTitle = new Label {
                Text = "System health", AutoSize = true, UseMnemonic = false,
                Location = new Point(25, 32),
                ForeColor = TextColor, BackColor = Bg, Font = new Font("Segoe UI Semibold", 23F)
            };
            header.Controls.Add(pageTitle);
            pageSubtitle = new Label {
                Text = "Understand unexpected restarts and blue screens.",
                AutoSize = true, MaximumSize = new Size(720, 0), UseMnemonic = false,
                Location = new Point(26, 84),
                ForeColor = Muted, BackColor = Bg
            };
            header.Controls.Add(pageSubtitle);
            scanButton = UiTheme.MakeButton("\u27F3   Run diagnostics", Accent, UiTheme.SelectedText);
            scanButton.Size = new Size(168, 42);
            scanButton.Location = new Point(header.ClientSize.Width - scanButton.Width - 25, 34);
            scanButton.Click += delegate { if (scanning) CancelScan(); else StartScan(); };
            header.Controls.Add(scanButton);
            header.Resize += delegate {
                scanButton.Left = Math.Max(25, header.ClientSize.Width - scanButton.Width - 25);
            };
            Action fitHeader = delegate {
                pageSubtitle.Top = pageTitle.Bottom + 2;
                int needed = pageSubtitle.Bottom + 10;
                if (parent.RowStyles.Count > 0 && parent.RowStyles[0].Height < needed)
                {
                    parent.RowStyles[0].Height = needed;
                    parent.PerformLayout();
                }
            };
            pageTitle.SizeChanged += delegate { fitHeader(); };
            pageSubtitle.SizeChanged += delegate { fitHeader(); };
            fitHeader();
            scanButton.BringToFront();
        }

        void ShowPage(string page)
        {
            activePage = page;
            foreach (KeyValuePair<string, Panel> item in pages)
                item.Value.Visible = item.Key == page;
            foreach (KeyValuePair<string, Button> item in navButtons)
            {
                bool current = item.Key == page;
                item.Value.BackColor = current ? UiTheme.SelectedBg : Surface;
                item.Value.ForeColor = current ? Accent : Muted;
            }
            switch (page)
            {
                case "system":
                    pageTitle.Text = "PC Specs";
                    pageSubtitle.Text = "Windows, processor, memory, motherboard, graphics, monitors, network, and storage.";
                    break;
                case "tools":
                    pageTitle.Text = "System & tools";
                    pageSubtitle.Text = "Shortcuts to Windows diagnostics, repair tools, and crash-dump resources.";
                    break;
                case "report":
                    pageTitle.Text = "Diagnostic report";
                    pageSubtitle.Text = "Review, copy, or save a readable summary of the latest scan.";
                    break;
                case "about":
                    pageTitle.Text = "About";
                    pageSubtitle.Text = "Application information, credits, and links.";
                    break;
                default:
                    pageTitle.Text = "System health";
                    pageSubtitle.Text = "Scans Windows System and Application logs, then explains what each incident likely means.";
                    break;
            }
            if (page == "system" && systemInfo == null && !specsLoading) LoadSpecifications();
            if (page == "report")
            {
                if (systemInfo == null && !specsLoading) LoadSpecifications();
                RefreshReport();
            }
        }

        void RestartElevated()
        {
            if (elevated)
            {
                MessageBox.Show(this, "This tool is already running as administrator.",
                    "Nias Workshop Diagnostic Tool", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            try
            {
                ProcessStartInfo info = new ProcessStartInfo(Application.ExecutablePath);
                info.UseShellExecute = true;
                info.Verb = "runas";
                Process.Start(info);
                Close();
            }
            catch (Exception ex)
            {
                if (IsCancelledElevation(ex)) return;
                MessageBox.Show(this, "Could not restart as administrator.\r\n\r\n" + ex.Message,
                    "Nias Workshop Diagnostic Tool", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        void LaunchTool(string target, string args, bool admin, string label)
        {
            try
            {
                if (target == "admin")
                {
                    RestartElevated();
                    return;
                }
                string expandedTarget = Environment.ExpandEnvironmentVariables(target ?? "");
                string expandedArgs = Environment.ExpandEnvironmentVariables(args ?? "");
                if (expandedTarget.StartsWith("http", StringComparison.OrdinalIgnoreCase) ||
                    expandedTarget.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase))
                    Process.Start(new ProcessStartInfo(expandedTarget) { UseShellExecute = true });
                else
                    Process.Start(new ProcessStartInfo(expandedTarget, expandedArgs) {
                        UseShellExecute = true, Verb = admin ? "runas" : "open"
                    });
            }
            catch (Exception ex)
            {
                if (IsCancelledElevation(ex)) return;
                MessageBox.Show(this, "Could not open " + label + ".\r\n\r\n" + ex.Message,
                    "Nias Workshop Diagnostic Tool", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        static bool IsCancelledElevation(Exception ex)
        {
            System.ComponentModel.Win32Exception win32 = ex as System.ComponentModel.Win32Exception;
            return win32 != null && win32.NativeErrorCode == 1223;
        }
    }
}
