using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace NiasDiagnostic
{
    public sealed class MainForm : Form
    {
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr hwnd, string subAppName, string subIdList);

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        static readonly Color Bg = Color.FromArgb(5, 6, 7);
        static readonly Color Surface = Color.FromArgb(14, 16, 19);
        static readonly Color Card = Color.FromArgb(24, 27, 32);
        static readonly Color Stroke = Color.FromArgb(37, 41, 47);
        static readonly Color TextColor = Color.FromArgb(244, 246, 248);
        static readonly Color Muted = Color.FromArgb(160, 167, 176);
        static readonly Color Accent = Color.FromArgb(89, 226, 189);
        static readonly Color Amber = Color.FromArgb(245, 189, 88);
        static readonly string[] Categories = Scanner.Categories;
        static readonly string[] RangeNames = {
            "5 minutes", "10 minutes", "30 minutes", "60 minutes", "12 hours",
            "24 hours", "7 days", "14 days", "30 days", "90 days",
            "6 months", "12 months", "24 months"
        };
        static readonly int[] RangeMinutes = {
            5, 10, 30, 60, 720, 1440, 10080, 20160, 43200, 129600,
            259200, 525600, 1051200
        };

        readonly Dictionary<string, Button> navButtons = new Dictionary<string, Button>();
        readonly Dictionary<string, Label> metricValues = new Dictionary<string, Label>();
        readonly Dictionary<string, Button> categoryButtons = new Dictionary<string, Button>();
        readonly Dictionary<string, Panel> pages = new Dictionary<string, Panel>();
        readonly Dictionary<DiagnosticEvent, Panel> incidentTiles = new Dictionary<DiagnosticEvent, Panel>();
        readonly List<TextBox> diagnosisTexts = new List<TextBox>();
        readonly AppSettings settings;
        readonly bool elevated;
        List<DiagnosticEvent> events = new List<DiagnosticEvent>();
        List<EventGroup> visibleGroups = new List<EventGroup>();
        EventGroup selectedGroup;
        Dictionary<string, string> systemInfo;
        int scanRequest;
        bool scanning;
        bool errorOnly;
        bool suppressRangeChange;
        bool specsLoading;
        string scanNote = "";
        string scanRange = "";
        string activePage = "events";
        string activeCategory = "All Events";

        Label pageTitle, pageSubtitle, scanStatus, reportStatus, categoryCount;
        TextBox diagnosisTitle, diagnosisCause, diagnosisFixes, diagnosisDates, diagnosisDetails;
        Button scanButton, copyGuideButton, searchDriverButton, searchFailureButton;
        ComboBox timeRange;
        FlowLayoutPanel incidentList, categories, diagnosisContent, diagnosisSearchRow;
        Panel diagnosisScroll;
        TextBox reportPreview;
        Panel specifications, specificationsCards;
        Label specificationsStatus;
        Dictionary<string, Label> specificationValues = new Dictionary<string, Label>();

        public MainForm()
        {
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
            Font = new Font("Segoe UI", 9F);
            KeyPreview = true;
            BuildShell();
            ApplyDarkWindowTheme();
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
                scanRequest++;
                settings.RangeIndex = timeRange == null ? 6 : timeRange.SelectedIndex;
                settings.Save(this);
            };
            Shown += delegate
            {
                StartScan();
                LoadSpecifications();
            };
        }

        void ApplyStartupState()
        {
            int index = Math.Max(0, Math.Min(RangeNames.Length - 1, settings.RangeIndex));
            suppressRangeChange = true;
            timeRange.SelectedIndex = index;
            suppressRangeChange = false;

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

        void ApplyDarkWindowTheme()
        {
            try
            {
                Control[] controls = { diagnosisScroll, incidentList, reportPreview, specifications };
                foreach (Control control in controls)
                    if (control != null && control.IsHandleCreated)
                        SetWindowTheme(control.Handle, "DarkMode_Explorer", null);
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
            foreach (KeyValuePair<string, Panel> page in pages)
            {
                page.Value.Dock = DockStyle.Fill;
                page.Value.Visible = false;
                pageHost.Controls.Add(page.Value);
            }
            string version = typeof(MainForm).Assembly.GetName().Version.ToString(3);
            Label footer = new Label {
                Text = "v" + version + "  •  READ-ONLY  •  GUIDANCE RUNS LOCALLY  •  YOUR DATA STAYS HERE",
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
                Text = "MONITOR", Width = 198, Height = 28, ForeColor = Color.FromArgb(105, 113, 124),
                BackColor = Surface, Padding = new Padding(10, 8, 0, 0),
                Font = new Font("Segoe UI Semibold", 8F)
            });
            AddNav(menu, "events", "◈   Crash & Restart");
            AddNav(menu, "system", "▦   PC Specifications");
            AddNav(menu, "tools", "⚙   System & Tools");
            AddNav(menu, "report", "▤   Report");
            Label privacy = new Label {
                Text = "●  PRIVATE BY DESIGN\r\n\r\nRead-only checks.\r\nYour data stays on this PC.",
                Dock = DockStyle.Fill, BackColor = Surface, ForeColor = Accent,
                Padding = new Padding(18, 12, 8, 8), Font = new Font("Segoe UI", 8.5F)
            };
            layout.Controls.Add(privacy, 0, 2);
        }

        void AddNav(Control parent, string key, string text)
        {
            Button button = MakeButton(text, Surface, Muted);
            button.Width = 198;
            button.Height = 45;
            button.Margin = new Padding(0, 2, 0, 2);
            button.Padding = new Padding(10, 0, 4, 0);
            button.TextAlign = ContentAlignment.MiddleLeft;
            button.Font = new Font("Segoe UI", 9F);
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
                Font = new Font("Segoe UI Semibold", 8F)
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
            scanButton = MakeButton("⟳   Run diagnostics", Accent, Color.FromArgb(7, 21, 16));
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

        Panel BuildAdminBanner()
        {
            Panel banner = new Panel {
                Dock = DockStyle.Fill, BackColor = Color.FromArgb(38, 32, 18),
                Padding = new Padding(10, 0, 8, 0), Margin = Padding.Empty
            };
            Label text = new Label {
                Text = "Standard user mode: crash dumps and MEMORY.DMP may be unreadable.",
                Dock = DockStyle.Fill, UseMnemonic = false, ForeColor = Amber, BackColor = banner.BackColor,
                TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true
            };
            banner.Controls.Add(text);
            Button button = MakeButton("Restart as administrator", Card, Amber);
            button.Dock = DockStyle.Right;
            button.Width = 185;
            button.Margin = new Padding(8, 5, 0, 5);
            button.Click += delegate { RestartElevated(); };
            banner.Controls.Add(button);
            button.BringToFront();
            if (elevated)
            {
                banner.Visible = false;
                banner.BackColor = Bg;
            }
            return banner;
        }

        Panel BuildEventsPage()
        {
            TableLayoutPanel page = new TableLayoutPanel {
                Dock = DockStyle.Fill, BackColor = Bg, ColumnCount = 1, RowCount = 5,
                Padding = Padding.Empty, Margin = Padding.Empty
            };
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, elevated ? 0 : 38));
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 86));
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            page.Controls.Add(BuildAdminBanner(), 0, 0);

            FlowLayoutPanel metricRow = new FlowLayoutPanel {
                Dock = DockStyle.Fill, BackColor = Bg, WrapContents = false, Padding = new Padding(0, 0, 8, 8)
            };
            page.Controls.Add(metricRow, 0, 1);
            AddMetric(metricRow, "events", "MATCHING EVENTS", "—", delegate {
                ApplyFilter("All Events", false);
            });
            AddMetric(metricRow, "errors", "ERROR-LEVEL", "—", delegate {
                ApplyFilter("All Events", true);
            });
            AddMetric(metricRow, "window", "SCAN WINDOW", "7 DAYS", delegate {
                if (timeRange == null) return;
                timeRange.Focus();
                timeRange.DroppedDown = true;
            });

            Panel filterRow = new Panel { Dock = DockStyle.Fill, BackColor = Bg };
            page.Controls.Add(filterRow, 0, 2);
            scanStatus = new Label {
                Text = "Reading Windows event logs…", Dock = DockStyle.Fill, UseMnemonic = false,
                ForeColor = Muted, BackColor = Bg, TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true
            };
            filterRow.Controls.Add(scanStatus);
            Button importButton = MakeButton("Load log XML...", Card, TextColor);
            importButton.Dock = DockStyle.Right;
            importButton.Width = 128;
            importButton.Click += delegate { LoadEventLogFile(); };
            filterRow.Controls.Add(importButton);
            Label rangeLabel = new Label {
                Text = "TIME RANGE", Dock = DockStyle.Right, Width = 82,
                ForeColor = Muted, BackColor = Bg, TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI Semibold", 7.5F)
            };
            filterRow.Controls.Add(rangeLabel);
            timeRange = new ComboBox {
                DropDownStyle = ComboBoxStyle.DropDownList, Width = 132, Dock = DockStyle.Right,
                BackColor = Card, ForeColor = TextColor, FlatStyle = FlatStyle.Flat
            };
            timeRange.Items.AddRange(RangeNames);
            timeRange.SelectedIndexChanged += delegate {
                if (suppressRangeChange || timeRange.SelectedIndex < 0) return;
                StartScan();
            };
            filterRow.Controls.Add(timeRange);
            importButton.BringToFront();
            rangeLabel.BringToFront();
            timeRange.BringToFront();

            categories = new FlowLayoutPanel {
                Dock = DockStyle.Fill, BackColor = Bg, WrapContents = true,
                AutoScroll = false, Padding = new Padding(0, 4, 0, 4)
            };
            page.Controls.Add(categories, 0, 3);
            foreach (string category in Categories)
            {
                Button button = MakeButton(category, Card, Muted);
                button.AutoSize = true;
                button.Height = 34;
                button.Padding = new Padding(9, 0, 9, 0);
                button.Margin = new Padding(0, 0, 6, 4);
                button.Tag = category;
                button.Click += delegate { ApplyFilter(category, false); };
                categoryButtons[category] = button;
                categories.Controls.Add(button);
            }

            SplitContainer body = new SplitContainer {
                Dock = DockStyle.Fill, BackColor = Bg, SplitterWidth = 8, BorderStyle = BorderStyle.None
            };
            body.SizeChanged += delegate {
                if (body.Width > 660)
                {
                    body.Panel1MinSize = 300;
                    body.Panel2MinSize = 300;
                    body.SplitterDistance = Math.Min(708, body.Width - body.Panel2MinSize - body.SplitterWidth);
                }
            };
            page.Controls.Add(body, 0, 4);
            Panel listPanel = new Panel {
                Dock = DockStyle.Fill, BackColor = Surface, Padding = new Padding(10),
                BorderStyle = BorderStyle.FixedSingle
            };
            body.Panel1.Controls.Add(listPanel);
            Panel listHeading = new Panel { Dock = DockStyle.Top, Height = 34, BackColor = Surface };
            listPanel.Controls.Add(listHeading);
            listHeading.Controls.Add(new Label {
                Text = "RECENT INCIDENTS", Dock = DockStyle.Left, Width = 180, ForeColor = TextColor,
                BackColor = Surface, TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI Semibold", 9F)
            });
            categoryCount = new Label {
                Text = "0 found", Dock = DockStyle.Right, Width = 160, UseMnemonic = false,
                ForeColor = Muted, BackColor = Surface, TextAlign = ContentAlignment.MiddleRight,
                AutoEllipsis = true
            };
            listHeading.Controls.Add(categoryCount);
            incidentList = new FlowLayoutPanel {
                Dock = DockStyle.Fill, BackColor = Surface, AutoScroll = true,
                FlowDirection = FlowDirection.TopDown, WrapContents = false,
                Padding = new Padding(1, 4, 5, 4)
            };
            incidentList.HandleCreated += delegate {
                try { SetWindowTheme(incidentList.Handle, "DarkMode_Explorer", null); } catch { }
            };
            incidentList.Resize += delegate { LayoutIncidentTiles(); };
            listPanel.Controls.Add(incidentList);
            incidentList.BringToFront();
            BuildDiagnosisPane(body.Panel2);
            UpdateCategoryButtons();
            return page;
        }

        void AddMetric(Control parent, string key, string title, string initial, Action click)
        {
            Panel card = new Panel {
                BackColor = Surface, Width = 190, Height = 68,
                Margin = new Padding(0, 0, 10, 0), Padding = new Padding(12, 6, 8, 5),
                Cursor = Cursors.Hand
            };
            parent.Controls.Add(card);
            Label caption = new Label {
                Text = title, AutoSize = true, Location = new Point(12, 5), UseMnemonic = false,
                ForeColor = Muted, BackColor = Surface, Font = new Font("Segoe UI Semibold", 7.5F),
                TextAlign = ContentAlignment.MiddleLeft, Cursor = Cursors.Hand
            };
            card.Controls.Add(caption);
            Label value = new Label {
                Text = initial, AutoSize = true, Location = new Point(12, caption.Bottom + 4),
                ForeColor = TextColor, BackColor = Surface, Font = new Font("Segoe UI Semibold", 15F),
                TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false, Cursor = Cursors.Hand
            };
            card.Controls.Add(value);
            card.Height = Math.Max(68, value.Bottom + 8);
            TableLayoutPanel page = parent.Parent as TableLayoutPanel;
            if (page != null && page.RowStyles.Count > 1 &&
                page.RowStyles[1].Height < card.Height + 8)
                page.RowStyles[1].Height = card.Height + 8;
            EventHandler handler = delegate { click(); };
            card.Click += handler;
            caption.Click += handler;
            value.Click += handler;
            metricValues[key] = value;
        }

        void BuildDiagnosisPane(Control parent)
        {
            TableLayoutPanel layout = new TableLayoutPanel {
                Dock = DockStyle.Fill, BackColor = Surface, ColumnCount = 1, RowCount = 2,
                Padding = new Padding(0), Margin = new Padding(0)
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            parent.Controls.Add(layout);
            diagnosisScroll = new Panel {
                Dock = DockStyle.Fill, BackColor = Surface, AutoScroll = true,
                Padding = new Padding(17), BorderStyle = BorderStyle.FixedSingle
            };
            diagnosisScroll.HandleCreated += delegate {
                try { SetWindowTheme(diagnosisScroll.Handle, "DarkMode_Explorer", null); } catch { }
            };
            layout.Controls.Add(diagnosisScroll, 0, 0);
            diagnosisContent = new FlowLayoutPanel {
                Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Surface,
                Width = Math.Max(280, parent.ClientSize.Width - 48), Padding = Padding.Empty
            };
            diagnosisScroll.Controls.Add(diagnosisContent);
            parent.Resize += delegate {
                diagnosisContent.Width = Math.Max(280, parent.ClientSize.Width - 45);
                LayoutDiagnosisText();
            };
            AddDiagnosisHeader("DIAGNOSIS");
            diagnosisTitle = AddDiagnosisText("Select an incident", 16F, TextColor);
            AddDiagnosisHeader("EVENT DETAILS  •  LOG FIELDS");
            diagnosisDetails = AddDiagnosisText("Select an event to see the log source and raw event fields.", 8.5F, Muted);
            diagnosisSearchRow = new FlowLayoutPanel {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight, BackColor = Surface,
                Margin = new Padding(0, 2, 0, 6), Padding = Padding.Empty, Visible = false
            };
            diagnosisContent.Controls.Add(diagnosisSearchRow);
            searchDriverButton = MakeDiagnosisSearchButton("Search driver name ↗");
            searchDriverButton.Click += delegate {
                SearchOnline(Convert.ToString(searchDriverButton.Tag), " driver");
            };
            searchDriverButton.MouseWheel += DiagnosisMouseWheel;
            diagnosisSearchRow.Controls.Add(searchDriverButton);
            searchFailureButton = MakeDiagnosisSearchButton("Search failure driver ↗");
            searchFailureButton.Click += delegate {
                SearchOnline(Convert.ToString(searchFailureButton.Tag), " driver");
            };
            searchFailureButton.MouseWheel += DiagnosisMouseWheel;
            diagnosisSearchRow.Controls.Add(searchFailureButton);
            AddDiagnosisHeader("LIKELY CAUSE");
            diagnosisCause = AddDiagnosisText("Choose an incident to see its likely cause.", 9.5F, Muted);
            AddDiagnosisHeader("RECOMMENDED FIXES  •  STEP BY STEP");
            diagnosisFixes = AddDiagnosisText("Select an event to see practical next steps.", 9.5F, TextColor);
            AddDiagnosisHeader("WHEN IT HAPPENED");
            diagnosisDates = AddDiagnosisText("Select an event to see its date and time.", 9F, TextColor);
            copyGuideButton = MakeButton("Copy guide & event details", Card, TextColor);
            copyGuideButton.Dock = DockStyle.Fill;
            copyGuideButton.Margin = new Padding(8, 4, 8, 4);
            copyGuideButton.Enabled = false;
            copyGuideButton.Click += delegate { CopyDiagnosis(); };
            copyGuideButton.MouseWheel += DiagnosisMouseWheel;
            layout.Controls.Add(copyGuideButton, 0, 1);
        }

        // Selectable read-only text boxes swallow mouse-wheel messages, so forward
        // wheel input from the diagnosis pane's children to the scrolling panel.
        void DiagnosisMouseWheel(object sender, MouseEventArgs e)
        {
            if (diagnosisScroll == null || e.Delta == 0) return;
            int lines = SystemInformation.MouseWheelScrollLines;
            if (lines <= 0) lines = 3;
            int step = lines * 18;
            int amount = (e.Delta / 120) * step;
            if (amount == 0) amount = e.Delta > 0 ? step : -step;
            int current = -diagnosisScroll.AutoScrollPosition.Y;
            int max = Math.Max(0, diagnosisScroll.DisplayRectangle.Height - diagnosisScroll.ClientSize.Height);
            int target = Math.Max(0, Math.Min(max, current - amount));
            diagnosisScroll.AutoScrollPosition = new Point(0, target);
        }

        static Button MakeDiagnosisSearchButton(string text)
        {
            Button button = MakeButton(text, Card, TextColor);
            button.AutoSize = true;
            button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            button.MinimumSize = new Size(0, 30);
            button.Margin = new Padding(0, 0, 7, 0);
            button.Padding = new Padding(6, 0, 6, 0);
            button.Font = new Font("Segoe UI Semibold", 8F);
            return button;
        }

        void SearchOnline(string query, string suffix)
        {
            query = (query ?? "").Trim();
            if (query.Length == 0) return;
            string url = "https://www.google.com/search?q=" +
                Uri.EscapeDataString(query + (suffix ?? ""));
            LaunchTool(url, "", false, "driver search");
        }

        void AddDiagnosisHeader(string text)
        {
            Label header = new Label {
                Text = text, AutoSize = true, ForeColor = Accent, BackColor = Surface,
                Font = new Font("Segoe UI Semibold", 8F), Margin = new Padding(0, 12, 0, 5)
            };
            diagnosisContent.Controls.Add(header);
        }

        TextBox AddDiagnosisText(string text, float size, Color color)
        {
            TextBox box = new TextBox {
                Text = text, Multiline = true, ReadOnly = true, AutoSize = false,
                WordWrap = true, ScrollBars = ScrollBars.None, BorderStyle = BorderStyle.None,
                ShortcutsEnabled = true, TabStop = true, ForeColor = color, BackColor = Surface,
                Font = new Font("Segoe UI", size), Margin = new Padding(0, 0, 0, 6),
                Width = DiagnosisTextWidth()
            };
            box.HandleCreated += delegate {
                try { SetWindowTheme(box.Handle, "DarkMode_Explorer", null); } catch { }
            };
            box.MouseWheel += DiagnosisMouseWheel;
            diagnosisContent.Controls.Add(box);
            diagnosisTexts.Add(box);
            return box;
        }

        int DiagnosisTextWidth()
        {
            int width = diagnosisContent == null ? 0 : diagnosisContent.ClientSize.Width;
            if (width <= 0 && diagnosisScroll != null) width = diagnosisScroll.ClientSize.Width - 40;
            return Math.Max(240, width - 8);
        }

        void LayoutDiagnosisText()
        {
            int width = DiagnosisTextWidth();
            foreach (TextBox box in diagnosisTexts)
            {
                box.Width = width;
                box.Height = MeasureDiagnosisTextHeight(box, width);
            }
            if (diagnosisSearchRow != null) diagnosisSearchRow.MaximumSize = new Size(width, 0);
            if (diagnosisContent != null) diagnosisContent.PerformLayout();
        }

        static int MeasureDiagnosisTextHeight(TextBox box, int width)
        {
            string text = box.Text ?? "";
            if (text.Length == 0) return 20;
            Size measured = TextRenderer.MeasureText(text, box.Font,
                new Size(Math.Max(40, width - 4), int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix);
            return Math.Max(20, measured.Height + 4);
        }

        Panel BuildSpecificationsPage()
        {
            specifications = new Panel { BackColor = Bg, AutoScroll = true };
            specifications.HandleCreated += delegate {
                try { SetWindowTheme(specifications.Handle, "DarkMode_Explorer", null); } catch { }
            };
            Label eyebrow = new Label {
                Text = "THIS PC", AutoSize = true, UseMnemonic = false,
                Location = new Point(4, 3),
                ForeColor = Accent, BackColor = Bg, Font = new Font("Segoe UI Semibold", 9F)
            };
            specifications.Controls.Add(eyebrow);
            Label title = new Label {
                Text = "Full PC specifications", AutoSize = true, UseMnemonic = false,
                Location = new Point(4, 25),
                ForeColor = TextColor, BackColor = Bg, Font = new Font("Segoe UI Semibold", 22F)
            };
            specifications.Controls.Add(title);
            Label subtitle = new Label {
                Text = "Processor, memory, graphics, network, and storage are collected locally.",
                AutoSize = true, MaximumSize = new Size(720, 0), UseMnemonic = false,
                Location = new Point(5, 76),
                ForeColor = Muted, BackColor = Bg
            };
            specifications.Controls.Add(subtitle);
            specificationsStatus = new Label {
                Text = "Open this page to collect PC specifications.",
                AutoSize = true, MaximumSize = new Size(720, 0), UseMnemonic = false,
                Location = new Point(5, 104),
                ForeColor = Muted, BackColor = Bg
            };
            specifications.Controls.Add(specificationsStatus);
            Button reload = MakeButton("Refresh specifications", Card, TextColor);
            reload.Size = new Size(190, 34);
            reload.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            reload.Click += delegate { LoadSpecifications(); };
            specifications.Controls.Add(reload);
            specificationsCards = new Panel {
                Location = new Point(4, 135), Size = new Size(900, 600), BackColor = Bg
            };
            specifications.Controls.Add(specificationsCards);
            string[] headings = { "Windows & computer", "Processor", "Memory",
                "Motherboard & BIOS", "Graphics", "Network", "Storage & free space" };
            foreach (string heading in headings)
            {
                Panel card = new Panel {
                    BackColor = Surface, Height = 122, Padding = new Padding(17),
                    BorderStyle = BorderStyle.FixedSingle, Tag = heading
                };
                Label cardTitle = new Label {
                    Text = heading.ToUpperInvariant(), AutoSize = true,
                    Location = new Point(17, 15), ForeColor = Accent, BackColor = Surface,
                    Font = new Font("Segoe UI Semibold", 9F), UseMnemonic = false
                };
                card.Controls.Add(cardTitle);
                Label value = new Label {
                    Text = "—", Location = new Point(17, cardTitle.Bottom + 8), Size = new Size(390, 63),
                    ForeColor = TextColor, BackColor = Surface, Font = new Font("Segoe UI", 9.5F),
                    AutoEllipsis = true, UseMnemonic = false, Tag = "value"
                };
                if (heading == "Storage & free space" || heading == "Memory" ||
                    heading == "Graphics" || heading == "Network")
                    value.AutoEllipsis = false;
                card.Controls.Add(value);
                specificationValues[heading] = value;
                specificationsCards.Controls.Add(card);
            }
            Action layoutHeader = delegate {
                subtitle.Top = title.Bottom + 2;
                specificationsStatus.Top = subtitle.Bottom + 4;
                specificationsCards.Top = specificationsStatus.Bottom + 10;
            };
            title.SizeChanged += delegate { layoutHeader(); };
            subtitle.SizeChanged += delegate { layoutHeader(); };
            specificationsStatus.SizeChanged += delegate { layoutHeader(); };
            specifications.Resize += delegate {
                reload.Location = new Point(Math.Max(5, specifications.ClientSize.Width - reload.Width - 5), 28);
                int textWidth = Math.Max(320, specifications.ClientSize.Width - 60);
                subtitle.MaximumSize = new Size(textWidth, 0);
                specificationsStatus.MaximumSize = new Size(textWidth, 0);
                if (specificationsCards != null)
                    specificationsCards.Width = Math.Max(520, specifications.ClientSize.Width - 30);
                layoutHeader();
                LayoutSpecificationCards();
            };
            layoutHeader();
            LayoutSpecificationCards();
            return specifications;
        }

        void LayoutSpecificationCards()
        {
            if (specificationsCards == null) return;
            int width = Math.Max(520, specificationsCards.ClientSize.Width);
            int columns = width >= 820 ? 2 : 1;
            int gap = 12;
            int innerWidth = width - gap * 2;
            int cardWidth = Math.Max(390, (innerWidth - gap * (columns - 1)) / columns);
            int wideWidth = Math.Max(390, innerWidth);
            int y = gap;
            int index = 0;
            while (index < specificationsCards.Controls.Count)
            {
                Control first = specificationsCards.Controls[index];
                bool wide = string.Equals(Convert.ToString(first.Tag),
                    "Storage & free space", StringComparison.Ordinal);
                if (wide)
                {
                    // Storage lists every drive and volume, so it spans the full row
                    // and grows to fit its wrapped text.
                    first.Width = wideWidth;
                    first.Location = new Point(gap, y);
                    LayoutTextCard(first, "Storage & free space");
                    y += first.Height + gap;
                    index++;
                    continue;
                }

                // Collect one row of cards, lay out their text, then stretch every
                // card in the row to the tallest one so the grid stays even.
                List<Control> row = new List<Control>();
                while (index < specificationsCards.Controls.Count && row.Count < columns)
                {
                    Control next = specificationsCards.Controls[index];
                    if (string.Equals(Convert.ToString(next.Tag),
                        "Storage & free space", StringComparison.Ordinal)) break;
                    row.Add(next);
                    index++;
                }
                int rowHeight = 0;
                for (int column = 0; column < row.Count; column++)
                {
                    Control card = row[column];
                    int thisWidth = cardWidth;
                    if (column == row.Count - 1 && row.Count == columns)
                        thisWidth = innerWidth - (cardWidth + gap) * (row.Count - 1);
                    card.Width = thisWidth;
                    card.Location = new Point(gap + column * (cardWidth + gap), y);
                    foreach (Control child in card.Controls)
                        if (child is Label && child.Top > 30)
                            child.Width = thisWidth - 36;
                    LayoutTextCard(card, Convert.ToString(card.Tag));
                    rowHeight = Math.Max(rowHeight, card.Height);
                }
                for (int column = 0; column < row.Count; column++)
                    row[column].Height = rowHeight;
                y += rowHeight + gap;
            }
            specificationsCards.Height = y;
        }

        void LayoutTextCard(Control card, string key)
        {
            Label value;
            if (!specificationValues.TryGetValue(key, out value)) return;
            int textWidth = Math.Max(240, card.Width - 34);
            value.Width = textWidth;
            Size measured = TextRenderer.MeasureText(value.Text ?? "", value.Font,
                new Size(textWidth, int.MaxValue), TextFormatFlags.WordBreak);
            value.Height = Math.Max(63, measured.Height + 8);
            card.Height = value.Top + value.Height + 17;
        }

        Panel BuildToolsPage()
        {
            FlowLayoutPanel page = new FlowLayoutPanel {
                Dock = DockStyle.Fill, BackColor = Bg, AutoScroll = true, WrapContents = true,
                FlowDirection = FlowDirection.LeftToRight, Padding = new Padding(2)
            };
            AddToolGroup(page, "WINDOWS TOOLS", 2, new string[,] {
                { "Event Viewer", "Open the classic Windows event viewer.", "eventvwr.msc", "", "false" },
                { "Reliability Monitor", "Review reliability history and crash timeline.", "perfmon.exe", "/rel", "false" },
                { "Resource Monitor", "Live CPU, memory, disk, and network activity.", "resmon.exe", "", "false" },
                { "Services", "Check Windows services and startup failures.", "services.msc", "", "false" },
                { "Device Manager", "Check devices with warnings and update drivers.", "devmgmt.msc", "", "false" },
                { "Disk Management", "Inspect disks, partitions, and volumes.", "diskmgmt.msc", "", "false" },
                { "System Information", "View detailed hardware and OS details.", "msinfo32.exe", "", "false" },
                { "DirectX Diagnostic (DXDiag)", "Check display and DirectX driver details.", "dxdiag.exe", "", "false" },
                { "Windows Update", "Check for Windows and optional driver updates.", "ms-settings:windowsupdate", "", "false" },
                { "Windows Update history", "See which updates were installed recently.", "ms-settings:windowsupdate-history", "", "false" },
                { "Task Manager", "Check running processes and live resource use.", "taskmgr.exe", "", "false" },
                { "System Configuration", "Safe Mode, boot options, and startup services.", "msconfig.exe", "", "false" },
                { "System Restore", "Roll back recent driver, update, or app changes.", "rstrui.exe", "", "false" },
                { "Task Scheduler", "Find tasks that restart or shut down the PC.", "taskschd.msc", "", "false" },
                { "Computer Management", "Manage devices, disks, services, and events.", "compmgmt.msc", "", "false" },
                { "Network Connections", "Check adapter status and connection details.", "ncpa.cpl", "", "false" },
                { "Startup Apps", "Disable apps that start with Windows.", "ms-settings:startupapps", "", "false" },
                { "Power & sleep settings", "Review sleep, hibernate, and power settings.", "ms-settings:powersleep", "", "false" },
                { "Programs and Features", "Review installed apps and recent changes.", "appwiz.cpl", "", "false" },
                { "Security and Maintenance", "See issues Windows is already flagging.", "wscui.cpl", "", "false" },
                { "Recovery", "Open Advanced startup and recovery options.", "ms-settings:recovery", "", "false" },
                { "Disk Cleanup", "Free space so Windows can write crash dumps.", "cleanmgr.exe", "", "false" },
                { "Performance Options", "Paging file and virtual memory settings.", "SystemPropertiesPerformance.exe", "", "false" },
                { "Optimize Drives", "Storage maintenance and SSD TRIM.", "dfrgui.exe", "", "false" }
            });
            AddToolGroup(page, "REPAIR & DIAGNOSTICS", 2, new string[,] {
                { "Memory Diagnostic", "Test RAM; Windows may ask to restart.", "mdsched.exe", "", "true" },
                { "Check system files (SFC)", "Scan and repair protected Windows files.", "cmd.exe", "/k sfc /scannow", "true" },
                { "DISM ScanHealth", "Check component store for corruption.", "cmd.exe", "/k DISM /Online /Cleanup-Image /ScanHealth", "true" },
                { "Repair Windows image (DISM)", "Repair the Windows component store.", "cmd.exe", "/k DISM /Online /Cleanup-Image /RestoreHealth", "true" },
                { "Check system drive", "Run a scan without scheduling a repair.", "cmd.exe", "/k chkdsk %SystemDrive% /scan", "true" },
                { "Power efficiency report", "Create a power and sleep report on Desktop.", "cmd.exe", "/k \"cd /d %USERPROFILE%\\Desktop && powercfg /energy\"", "true" },
                { "System diagnostics report", "Collect a full health report in 60 seconds.", "perfmon.exe", "/report", "true" },
                { "Last wake source", "Show what device or timer last woke the PC.", "cmd.exe", "/k powercfg /lastwake", "true" },
                { "Available sleep states", "Show supported sleep and hibernate states.", "cmd.exe", "/k powercfg /a", "true" },
                { "Sleep blockers", "Show what is preventing sleep.", "cmd.exe", "/k powercfg /requests", "true" },
                { "Active wake timers", "List timers that can wake the PC.", "cmd.exe", "/k powercfg /waketimers", "true" },
                { "Wake-capable devices", "List devices allowed to wake the PC.", "cmd.exe", "/k powercfg /devicequery wake_armed", "true" },
                { "Battery report", "Save a laptop battery health report.", "cmd.exe", "/k powercfg /batteryreport", "false" },
                { "Sleep study", "Run a laptop sleep and wake study.", "cmd.exe", "/k powercfg /sleepstudy", "true" },
                { "List installed drivers", "Show driver names, versions, and paths.", "cmd.exe", "/k driverquery /v", "false" },
                { "List driver packages", "List third-party and OEM driver packages.", "cmd.exe", "/k pnputil /enum-drivers", "true" },
                { "Problem devices only", "List devices with warnings or errors.", "powershell.exe", "-NoExit -Command \"Get-PnpDevice | Where-Object { $_.Status -ne 'OK' } | Format-Table Status,Class,FriendlyName,InstanceId -Auto\"", "false" },
                { "Drive health (SMART/NVMe)", "Show drive wear, temperature, and errors.", "powershell.exe", "-NoExit -Command \"Get-PhysicalDisk | Get-StorageReliabilityCounter | Format-List *\"", "true" },
                { "Boot configuration", "Show boot settings and Safe Mode flags.", "cmd.exe", "/k bcdedit /enum {current}", "true" },
                { "Installed updates", "List installed hotfixes, newest first.", "powershell.exe", "-NoExit -Command \"Get-HotFix | Sort-Object InstalledOn -Descending | Format-Table -Auto\"", "false" },
                { "Component store size", "Check if component cleanup is recommended.", "cmd.exe", "/k DISM /Online /Cleanup-Image /AnalyzeComponentStore", "true" },
                { "Dirty-bit check", "Check if the system drive needs repair.", "cmd.exe", "/k fsutil dirty query %SystemDrive%", "true" },
                { "Memory test results", "Read latest Memory Diagnostic results.", "powershell.exe", "-NoExit -Command \"$e=Get-WinEvent -FilterHashtable @{LogName='System'; ProviderName='Microsoft-Windows-MemoryDiagnostics-Results'} -MaxEvents 5 -ErrorAction SilentlyContinue; if($e){$e | Format-List TimeCreated,Id,Message}else{'No Windows Memory Diagnostic results were found in the System log.'}\"", "false" },
                { "Recovery environment status", "Check if Windows Recovery is enabled.", "cmd.exe", "/k reagentc /info", "true" }
            });
            AddToolGroup(page, "CRASH DUMPS & ANALYSIS", 2, new string[,] {
                { "Restart as administrator", "Relaunch with access to crash dumps and MEMORY.DMP.", "admin", "", "false" },
                { "Open minidump folder", "Browse C:\\Windows\\Minidump, if it exists.", "explorer.exe", @"C:\Windows\Minidump", "false" },
                { "Open MEMORY.DMP location", "Browse for the configured dump file.", "explorer.exe", @"/select,C:\Windows\MEMORY.DMP", "false" },
                { "Open CrashDumps folder", "Browse application crash dumps for this user.", "explorer.exe", @"%LOCALAPPDATA%\CrashDumps", "false" },
                { "Open LiveKernelReports", "Browse Windows live kernel and hardware reports.", "explorer.exe", @"C:\Windows\LiveKernelReports", "false" },
                { "Open WER report archive", "Browse archived Windows Error Reporting crash reports.", "explorer.exe", @"%ProgramData%\Microsoft\Windows\WER\ReportArchive", "false" },
                { "Open WER report queue", "Browse pending Windows Error Reporting crash reports.", "explorer.exe", @"%ProgramData%\Microsoft\Windows\WER\ReportQueue", "false" },
                { "Open user WER archive", "Browse per-user archived crash reports.", "explorer.exe", @"%LOCALAPPDATA%\Microsoft\Windows\WER\ReportArchive", "false" },
                { "Open current user Startup folder", "Browse shortcuts launched at sign-in for this user.", "explorer.exe", @"%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup", "false" },
                { "Open all users Startup folder", "Browse machine-wide startup shortcuts.", "explorer.exe", @"%ProgramData%\Microsoft\Windows\Start Menu\Programs\StartUp", "false" },
                { "Startup and Recovery settings", "Configure dumps and automatic restart.", "SystemPropertiesAdvanced.exe", "", "true" },
                { "WinDbg dump-analysis guide", "Open Microsoft’s dump-analysis guide.", "https://learn.microsoft.com/en-us/windows-hardware/drivers/debugger/analyzing-a-kernel-mode-dump-file-with-windbg", "", "false" },
                { "BlueScreenView (NirSoft)", "Open the publisher’s page for this optional utility.", "https://www.nirsoft.net/utils/blue_screen_view.html", "", "false" }
            });
            AddToolGroup(page, "THIRD-PARTY UTILITIES", 2, new string[,] {
                { "WhoCrashed (Resplendence)", "Reads crash dumps and gives a plain-English driver suspect list; complements BlueScreenView.", "https://www.resplendence.com/whocrashed", "", "false" },
                { "MemTest86 (PassMark)", "Deeper bootable RAM test than Windows Memory Diagnostic; run from a USB stick before replacing hardware.", "https://www.memtest86.com/", "", "false" },
                { "CrystalDiskInfo", "Readable SMART/NVMe drive health, temperature, and wear.", "https://crystalmark.info/en/software/crystaldiskinfo/", "", "false" },
                { "HWiNFO", "Temperatures, voltages, fan speeds, and power sensors.", "https://www.hwinfo.com/", "", "false" },
                { "GPU-Z", "GPU temperatures, clocks, power draw, BIOS, and driver details.", "https://www.techpowerup.com/gpuz/", "", "false" },
                { "LatencyMon", "Identifies drivers causing DPC latency, stutter, or audio dropouts.", "https://www.resplendence.com/latencymon", "", "false" },
                { "Display Driver Uninstaller (DDU)", "Advanced: clean GPU driver removal. Use Safe Mode and have the driver installer ready first.", "https://www.wagnardsoft.com/", "", "false" },
                { "OCCT", "Advanced stress test for CPU, GPU, RAM, and power; monitor temperatures and back up important files first.", "https://www.ocbase.com/", "", "false" },
                { "Prime95", "Advanced CPU/RAM torture test; can overheat hardware, so monitor temperatures and stop if unstable.", "https://www.mersenne.org/download/", "", "false" },
                { "FurMark", "Advanced GPU stress test; heats the GPU quickly, so check cooling and stop if artifacts appear.", "https://geeks3d.com/furmark/", "", "false" }
            });
            Label note = new Label {
                Text = "Repair actions can change Windows files or settings and may request administrator approval.",
                AutoSize = true, ForeColor = Muted, BackColor = Bg, Margin = new Padding(2, 4, 2, 10)
            };
            page.Controls.Add(note);
            return page;
        }

        void AddToolGroup(Control parent, string title, int columns, string[,] tools)
        {
            columns = Math.Max(1, columns);
            int count = tools.GetLength(0);
            Font toolFont = new Font("Segoe UI Semibold", columns > 1 ? 8F : 8.5F);
            int maxLabelWidth = 0;
            for (int i = 0; i < count; i++)
                maxLabelWidth = Math.Max(maxLabelWidth,
                    TextRenderer.MeasureText(tools[i, 0], toolFont).Width);
            int itemWidth = columns == 1 ? 285 : Math.Max(252, maxLabelWidth + 42);
            int groupWidth = Math.Max(494, columns * itemWidth + 24);
            int buttonHeight = Math.Max(32, TextRenderer.MeasureText("Ag", toolFont).Height + 12);
            GroupBox group = new GroupBox {
                Text = title.Replace("&", "&&"), ForeColor = Accent, BackColor = Surface,
                Width = groupWidth, Height = 60,
                Font = new Font("Segoe UI Semibold", 8.5F), Margin = new Padding(0, 0, 10, 12),
                Padding = new Padding(8)
            };
            FlowLayoutPanel items = new FlowLayoutPanel {
                Dock = DockStyle.Fill, AutoScroll = false, FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true, BackColor = Surface, Padding = new Padding(2)
            };
            group.Controls.Add(items);
            int totalHeight = 0;
            int rowHeight = 0;
            int column = 0;
            for (int i = 0; i < count; i++)
            {
                string label = tools[i, 0], description = tools[i, 1];
                string target = tools[i, 2], args = tools[i, 3];
                bool admin = tools[i, 4] == "true";
                Panel item = new Panel {
                    Width = itemWidth, Height = buttonHeight + 18, BackColor = Surface,
                    Margin = new Padding(0, 0, 0, 1)
                };
                Button button = MakeButton(label + "  ↗", Card, TextColor);
                button.Font = toolFont;
                button.Location = new Point(0, 0);
                button.Size = new Size(itemWidth - 4, buttonHeight);
                button.TextAlign = ContentAlignment.MiddleLeft;
                button.Padding = new Padding(7, 0, 4, 0);
                button.Click += delegate { LaunchTool(target, args, admin, label); };
                item.Controls.Add(button);
                Label descriptionLabel = new Label {
                    Text = description, Location = new Point(2, buttonHeight + 2), AutoSize = true,
                    MaximumSize = new Size(itemWidth - 7, 0), UseMnemonic = false,
                    ForeColor = Muted, BackColor = Surface, Font = new Font("Segoe UI", 7.3F)
                };
                item.Controls.Add(descriptionLabel);
                item.Height = Math.Max(buttonHeight + 17, descriptionLabel.Bottom + 2);
                int outerHeight = item.Height + 1;
                rowHeight = Math.Max(rowHeight, outerHeight);
                column++;
                if (column == columns)
                {
                    totalHeight += rowHeight;
                    rowHeight = 0;
                    column = 0;
                }
                items.Controls.Add(item);
            }
            if (column > 0) totalHeight += rowHeight;
            group.Height = Math.Max(48, 38 + totalHeight);
            parent.Controls.Add(group);
        }

        Panel BuildReportPage()
        {
            TableLayoutPanel page = new TableLayoutPanel {
                Dock = DockStyle.Fill, BackColor = Bg, ColumnCount = 1, RowCount = 3
            };
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 27));
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            FlowLayoutPanel toolbar = new FlowLayoutPanel {
                Dock = DockStyle.Fill, BackColor = Bg, WrapContents = false, Padding = new Padding(0, 2, 0, 2)
            };
            page.Controls.Add(toolbar, 0, 0);
            AddReportButton(toolbar, "Refresh report", delegate { RefreshReport(); }, false);
            AddReportButton(toolbar, "Copy report", delegate { CopyReport(); }, false);
            AddReportButton(toolbar, "Save report...", delegate { SaveReport(false); }, true);
            AddReportButton(toolbar, "Save JSON...", delegate { SaveReport(true); }, false);
            AddReportButton(toolbar, "Open reports folder", delegate { OpenReportsFolder(); }, false);
            reportStatus = new Label {
                Text = "Run diagnostics to generate a report.", Dock = DockStyle.Fill, UseMnemonic = false,
                ForeColor = Muted, BackColor = Bg, TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true
            };
            page.Controls.Add(reportStatus, 0, 1);
            reportPreview = new TextBox {
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false,
                Dock = DockStyle.Fill, BackColor = Surface, ForeColor = TextColor,
                BorderStyle = BorderStyle.FixedSingle, Font = new Font("Consolas", 9F)
            };
            reportPreview.HandleCreated += delegate {
                try { SetWindowTheme(reportPreview.Handle, "DarkMode_Explorer", null); } catch { }
            };
            page.Controls.Add(reportPreview, 0, 2);
            return page;
        }

        void AddReportButton(Control parent, string text, Action action, bool primary)
        {
            Button button = MakeButton(text, primary ? Accent : Card, primary ? Color.FromArgb(7, 21, 16) : TextColor);
            Size measured = TextRenderer.MeasureText(text, button.Font);
            button.Width = Math.Max(110, measured.Width + 26);
            button.Height = 34;
            button.Margin = new Padding(0, 0, 7, 0);
            button.Click += delegate { action(); };
            parent.Controls.Add(button);
        }

        static Button MakeButton(string text, Color background, Color foreground)
        {
            Button button = new Button {
                Text = text, BackColor = background, ForeColor = foreground,
                FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false, UseMnemonic = false,
                Font = new Font("Segoe UI Semibold", 8.5F), Cursor = Cursors.Hand
            };
            button.FlatAppearance.BorderColor = Stroke;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(37, 42, 49);
            button.FlatAppearance.MouseDownBackColor = Color.FromArgb(47, 55, 62);
            return button;
        }

        void ShowPage(string page)
        {
            activePage = page;
            foreach (KeyValuePair<string, Panel> item in pages)
                item.Value.Visible = item.Key == page;
            foreach (KeyValuePair<string, Button> item in navButtons)
            {
                bool current = item.Key == page;
                item.Value.BackColor = current ? Color.FromArgb(23, 33, 30) : Surface;
                item.Value.ForeColor = current ? Accent : Muted;
            }
            pageTitle.Text = page == "events" ? "System health" :
                page == "system" ? "PC specifications" :
                page == "tools" ? "System & tools" : "Diagnostic report";
            pageSubtitle.Text = page == "events" ? "Scans Windows System and Application logs, then explains what each incident likely means." :
                page == "system" ? "Windows, processor, memory, motherboard, graphics, network, and storage." :
                page == "tools" ? "Shortcuts to Windows diagnostics, repair tools, and crash-dump resources." :
                "Review, copy, or save a readable summary of the latest scan.";
            if (page == "system" && systemInfo == null && !specsLoading) LoadSpecifications();
            if (page == "report")
            {
                if (systemInfo == null && !specsLoading) LoadSpecifications();
                RefreshReport();
            }
        }

        void StartScan()
        {
            if (timeRange == null) return;
            int index = Math.Max(0, Math.Min(RangeNames.Length - 1, timeRange.SelectedIndex));
            int minutes = RangeMinutes[index];
            string rangeName = RangeNames[index];
            int request = ++scanRequest;
            scanning = true;
            scanButton.Enabled = true;
            scanButton.Text = "✕   Cancel scan";
            scanStatus.Text = "Scanning Windows System and Application logs…";
            Task.Run(delegate
            {
                string note = "";
                List<DiagnosticEvent> found = null;
                List<DiagnosticEvent> dumps = null;
                string failure = null;
                try { found = Scanner.ReadEvents(minutes, out note); }
                catch (Exception ex) { failure = ex.Message; }
                if (found != null)
                {
                    try
                    {
                        string dumpNote;
                        dumps = DumpProbe.CollectEvents(found, out dumpNote);
                        if (!string.IsNullOrEmpty(dumpNote))
                            note = string.IsNullOrEmpty(note) ? dumpNote : note + " " + dumpNote;
                    }
                    catch { }
                }
                SafeInvoke(delegate
                {
                    if (request != scanRequest) return;
                    scanning = false;
                    scanButton.Text = "⟳   Run diagnostics";
                    if (found == null)
                    {
                        scanStatus.Text = "Could not read the Windows event logs.";
                        MessageBox.Show(this, failure, "Event log scan failed",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    if (dumps != null && dumps.Count > 0) found.AddRange(dumps);
                    found = found.OrderByDescending(e => e.Time).ToList();
                    ShowEvents(found, note, rangeName);
                });
            });
        }

        void CancelScan()
        {
            scanRequest++;
            scanning = false;
            scanButton.Text = "⟳   Run diagnostics";
            scanStatus.Text = "Scan cancelled.";
        }

        void SafeInvoke(MethodInvoker action)
        {
            if (IsDisposed || Disposing || !IsHandleCreated || action == null) return;
            try { BeginInvoke(action); }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }

        void ShowEvents(List<DiagnosticEvent> found, string note, string range)
        {
            events = found;
            scanNote = note;
            scanRange = range;
            selectedGroup = null;
            ClearDiagnosis();
            UpdateCategoryButtons();
            PopulateIncidents();
            UpdateMetrics();
            if (activePage == "report") RefreshReport();
        }

        void ApplyFilter(string category, bool errors)
        {
            activeCategory = category;
            errorOnly = errors;
            selectedGroup = null;
            ClearDiagnosis();
            UpdateCategoryButtons();
            PopulateIncidents();
            UpdateMetrics();
        }

        List<DiagnosticEvent> FilteredEvents()
        {
            IEnumerable<DiagnosticEvent> query = events;
            if (activeCategory != "All Events")
                query = query.Where(e => e.Category == activeCategory);
            if (errorOnly)
                query = query.Where(e => Scanner.IsErrorLevel(e.Level) || e.BugCheck != 0);
            return query.ToList();
        }

        void UpdateCategoryButtons()
        {
            foreach (KeyValuePair<string, Button> item in categoryButtons)
            {
                int count = item.Key == "All Events" ? events.Count : events.Count(e => e.Category == item.Key);
                item.Value.Text = item.Key + "  " + count;
                bool selected = item.Key == activeCategory;
                item.Value.BackColor = selected ? Accent : Card;
                item.Value.ForeColor = selected ? Color.FromArgb(7, 21, 16) : TextColor;
                item.Value.Font = new Font("Segoe UI Semibold", 9F);
            }
        }

        void PopulateIncidents()
        {
            if (incidentList == null) return;
            incidentList.SuspendLayout();
            incidentList.Controls.Clear();
            incidentTiles.Clear();
            List<DiagnosticEvent> chosen = FilteredEvents();
            visibleGroups = Scanner.Group(chosen);
            if (selectedGroup != null && !visibleGroups.Any(g =>
                Object.ReferenceEquals(g.Latest, selectedGroup.Latest)))
                selectedGroup = null;

            int width = Math.Max(300, incidentList.ClientSize.Width - 30);
            if (visibleGroups.Count == 0)
            {
                Label empty = new Label {
                    Text = "No matching events were found in this window.\r\n" +
                        "Try a wider time range or a different category.",
                    Width = width, Height = 78, UseMnemonic = false, ForeColor = Muted, BackColor = Surface,
                    TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(6, 12, 6, 6)
                };
                incidentList.Controls.Add(empty);
            }
            foreach (EventGroup group in visibleGroups)
            {
                DiagnosticEvent e = group.Latest;
                bool selected = selectedGroup != null &&
                    Object.ReferenceEquals(group.Latest, selectedGroup.Latest);
                Color tileBack = selected ? Color.FromArgb(23, 33, 30) : Card;
                Panel tile = new Panel {
                    Width = width, Height = 78, BackColor = tileBack,
                    Margin = new Padding(1, 3, 5, 3), Cursor = Cursors.Hand
                };
                tile.Paint += delegate(object sender, PaintEventArgs args) {
                    bool isSelected = selectedGroup != null &&
                        Object.ReferenceEquals(e, selectedGroup.Latest);
                    using (Pen pen = new Pen(isSelected ? Accent : Stroke))
                        args.Graphics.DrawRectangle(pen, 0, 0, tile.Width - 1, tile.Height - 1);
                };
                Panel stripe = new Panel {
                    Dock = DockStyle.Left, Width = 3, BackColor = SeverityColor(e.Level)
                };
                tile.Controls.Add(stripe);
                string date = e.Time == DateTime.MinValue ? "date unavailable" :
                    Guidance.FormatDate(e.Time, false);
                Label title = new Label {
                    Text = e.Title + " - " + date, Location = new Point(15, 10), Size = new Size(width - 30, 23),
                    ForeColor = TextColor, BackColor = tileBack, Font = new Font("Segoe UI Semibold", 9.5F),
                    AutoEllipsis = true, UseMnemonic = false, Cursor = Cursors.Hand, Tag = "title"
                };
                tile.Controls.Add(title);
                Label detail = new Label {
                    Text = e.Provider + "  ·  " + (e.Log == "Dump" ? "Crash dump" : "Event " + e.Id) +
                        "  ·  " + group.Events.Count + " occurrence(s)",
                    Location = new Point(15, 39), Size = new Size(width - 30, 21),
                    ForeColor = Muted, BackColor = tileBack, Font = new Font("Segoe UI", 8.3F),
                    AutoEllipsis = true, UseMnemonic = false, Cursor = Cursors.Hand, Tag = "detail"
                };
                tile.Controls.Add(detail);
                BindIncidentClick(tile, group);
                incidentList.Controls.Add(tile);
                incidentTiles[e] = tile;
            }
            LayoutIncidentTiles();
            categoryCount.Text = activeCategory == "All Events"
                ? visibleGroups.Count + " types · " + chosen.Count + " events"
                : chosen.Count + " found";
            string status = errorOnly
                ? "Error-level events  /  " + chosen.Count + " matching event(s)"
                : activeCategory + "  /  " + chosen.Count + " matching event(s)  /  Newest first";
            if (!string.IsNullOrEmpty(scanNote)) status += "  /  " + scanNote;
            scanStatus.Text = status;
            incidentList.ResumeLayout();
        }

        void LayoutIncidentTiles()
        {
            if (incidentList == null) return;
            int width = Math.Max(300, incidentList.ClientSize.Width - 30);
            foreach (Panel tile in incidentTiles.Values)
            {
                tile.Width = width;
                foreach (Control child in tile.Controls)
                {
                    if (child.Tag == null) continue;
                    if (Convert.ToString(child.Tag) == "title" || Convert.ToString(child.Tag) == "detail")
                        child.Width = width - 30;
                }
                tile.Invalidate();
            }
            foreach (Control control in incidentList.Controls)
                if (control is Label) control.Width = width;
        }

        void BindIncidentClick(Control control, EventGroup group)
        {
            control.Click += delegate { SelectGroup(group); };
            foreach (Control child in control.Controls) BindIncidentClick(child, group);
        }

        void UpdateMetrics()
        {
            List<DiagnosticEvent> chosen = FilteredEvents();
            metricValues["events"].Text = chosen.Count.ToString();
            metricValues["errors"].Text = chosen.Count(e => Scanner.IsErrorLevel(e.Level) || e.BugCheck != 0).ToString();
            metricValues["window"].Text = RangeNames[Math.Max(0, timeRange.SelectedIndex)].ToUpperInvariant();
        }

        void SelectGroup(EventGroup group)
        {
            selectedGroup = group;
            UpdateIncidentSelection();
            DiagnosticEvent e = group.Latest;
            diagnosisTitle.Text = e.Title;
            string cause, fixes;
            Guidance.Explain(e, out cause, out fixes);
            diagnosisCause.Text = cause;
            diagnosisFixes.Text = fixes;
            diagnosisDates.Text = string.Join(Environment.NewLine,
                group.Events.OrderByDescending(item => item.Time)
                    .Select(item => Guidance.FormatDate(item.Time, true)).ToArray());
            diagnosisDetails.Text = FormatEventDetails(e);
            string driverName = EventLogImporter.FindField(e.Details, "Driver Name");
            if (driverName.Length == 0)
                driverName = EventLogImporter.FindField(e.Details, "Driver");
            string failureName = EventLogImporter.FindField(e.Details, "Failure Name");
            bool hasDriver = driverName.Length > 0;
            bool hasFailure = failureName.Length > 0;
            searchDriverButton.Tag = driverName;
            searchDriverButton.Visible = hasDriver;
            searchFailureButton.Tag = failureName;
            searchFailureButton.Visible = hasFailure;
            diagnosisSearchRow.Visible = hasDriver || hasFailure;
            LayoutDiagnosisText();
            diagnosisScroll.AutoScrollPosition = new Point(0, 0);
            copyGuideButton.Enabled = true;
            Panel tile;
            if (e != null && incidentTiles.TryGetValue(e, out tile))
                incidentList.ScrollControlIntoView(tile);
        }

        void UpdateIncidentSelection()
        {
            foreach (KeyValuePair<DiagnosticEvent, Panel> item in incidentTiles)
            {
                bool selected = selectedGroup != null &&
                    Object.ReferenceEquals(item.Key, selectedGroup.Latest);
                Color background = selected ? Color.FromArgb(23, 33, 30) : Card;
                item.Value.BackColor = background;
                foreach (Control child in item.Value.Controls)
                    if (child is Label) child.BackColor = background;
                item.Value.Invalidate();
            }
        }

        void ClearDiagnosis()
        {
            if (diagnosisTitle == null) return;
            diagnosisTitle.Text = "Select an incident";
            diagnosisCause.Text = "Choose an incident to see its likely cause.";
            diagnosisFixes.Text = "Select an event to see practical next steps.";
            diagnosisDates.Text = "Select an event to see its date and time.";
            diagnosisDetails.Text = "Select an event to see the log source and raw event fields.";
            if (diagnosisSearchRow != null)
            {
                searchDriverButton.Tag = "";
                searchFailureButton.Tag = "";
                diagnosisSearchRow.Visible = false;
            }
            copyGuideButton.Enabled = false;
            LayoutDiagnosisText();
        }

        static Color SeverityColor(string level)
        {
            if (level == null) return Accent;
            if (level.IndexOf("critical", StringComparison.OrdinalIgnoreCase) >= 0 ||
                level.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0)
                return Color.FromArgb(255, 119, 119);
            if (level.IndexOf("warning", StringComparison.OrdinalIgnoreCase) >= 0)
                return Amber;
            return Accent;
        }

        void CopyDiagnosis()
        {
            if (selectedGroup == null) return;
            DiagnosticEvent e = selectedGroup.Latest;
            string cause, fixes;
            Guidance.Explain(e, out cause, out fixes);
            string text = "Event: " + e.Title + "\r\nSource: " + e.Provider +
                (e.Log == "Dump" ? " (crash dump)" : " (Event " + e.Id + ")") +
                "\r\nOccurrences:\r\n" +
                string.Join("\r\n", selectedGroup.Events.Select(item =>
                    "  " + Guidance.FormatDate(item.Time, true)).ToArray()) +
                "\r\n\r\nLIKELY CAUSE\r\n" + cause + "\r\n\r\nRECOMMENDED FIXES\r\n" + fixes +
                (string.IsNullOrEmpty(e.DumpPath) ? "" : "\r\n\r\nDUMP FILE\r\n" + e.DumpPath) +
                "\r\n\r\nWINDOWS EVENT DETAILS\r\n" + e.Message +
                (string.IsNullOrEmpty(e.Details) ? "" : "\r\n\r\nSTRUCTURED EVENT FIELDS\r\n" + e.Details);
            if (TrySetClipboard(text))
                scanStatus.Text = "Diagnosis and event details copied.";
            else
                scanStatus.Text = "The clipboard is busy. Try copying again.";
        }

        static string FormatEventDetails(DiagnosticEvent e)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("Log: " + (string.IsNullOrEmpty(e.Log) ? "Unknown" : e.Log));
            sb.Append("  ·  Provider: " + (string.IsNullOrEmpty(e.Provider) ? "Unknown" : e.Provider));
            if (e.Log != "Dump") sb.Append("  ·  Event ID: " + e.Id);
            if (!string.IsNullOrEmpty(e.Level)) sb.Append("  ·  Level: " + e.Level);
            if (!string.IsNullOrEmpty(e.Details))
                sb.Append("\r\n" + e.Details);
            else if (!string.IsNullOrEmpty(e.Message))
                sb.Append("\r\n" + TrimText(e.Message, 900));
            return sb.ToString();
        }

        static string TrimText(string text, int max)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string cleaned = text.Replace("\r", " ").Replace("\n", " ").Trim();
            if (cleaned.Length > max) cleaned = cleaned.Substring(0, max - 3) + "...";
            return cleaned;
        }

        void LoadEventLogFile()
        {
            string path;
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "Open an exported Event Viewer log";
                dialog.Filter = "Event Viewer exports (*.xml;*.evtx)|*.xml;*.evtx|" +
                    "Event Viewer XML (*.xml)|*.xml|Saved event log (*.evtx)|*.evtx|All files (*.*)|*.*";
                dialog.Multiselect = false;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                path = dialog.FileName;
            }
            int request = ++scanRequest;
            scanning = false;
            scanButton.Enabled = true;
            scanButton.Text = "⟳   Run diagnostics";
            scanStatus.Text = "Reading " + Path.GetFileName(path) + "…";
            Task.Run(delegate
            {
                string note = "";
                List<DiagnosticEvent> loaded = null;
                try { loaded = EventLogImporter.ReadFile(path, out note); }
                catch (Exception ex) { note = ex.Message; }
                SafeInvoke(delegate
                {
                    if (request != scanRequest) return;
                    if (loaded == null)
                    {
                        scanStatus.Text = "Could not load the event log file.";
                        MessageBox.Show(this, note, "Event log import failed",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    if (loaded.Count == 0)
                    {
                        scanStatus.Text = note;
                        MessageBox.Show(this, string.IsNullOrEmpty(note)
                            ? "No diagnostic events were found in the selected file." : note,
                            "Event log import", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                    ShowEvents(loaded, note, "imported from " + Path.GetFileName(path));
                });
            });
        }

        static bool TrySetClipboard(string text)
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    Clipboard.SetText(text);
                    return true;
                }
                catch
                {
                    System.Threading.Thread.Sleep(90);
                }
            }
            return false;
        }

        void LoadSpecifications()
        {
            if (specifications == null || specsLoading) return;
            specsLoading = true;
            specificationsStatus.Text = "Collecting PC information…";
            Task.Run(delegate
            {
                Dictionary<string, string> info = null;
                string failure = null;
                try { info = SystemInfoProbe.ReadAll(); }
                catch (Exception ex) { failure = ex.Message; }
                SafeInvoke(delegate
                {
                    specsLoading = false;
                    if (info == null)
                    {
                        specificationsStatus.Text = "Could not collect PC information. " +
                            (failure == null ? "" : failure);
                        return;
                    }
                    systemInfo = info;
                    SetSpecification("Windows & computer", info["Windows & computer"]);
                    SetSpecification("Processor", info["Processor"]);
                    SetSpecification("Memory", info["Memory"]);
                    SetSpecification("Motherboard & BIOS", info["Motherboard & BIOS"]);
                    SetSpecification("Graphics", info["Graphics"]);
                    SetSpecification("Storage & free space", info["Storage & free space"]);
                    SetSpecification("Network", info["Network"]);
                    LayoutSpecificationCards();
                    specificationsStatus.Text = "Specifications collected locally · " +
                        DateTime.Now.ToString("h:mm tt", CultureInfo.InvariantCulture);
                    if (activePage == "report") RefreshReport();
                });
            });
        }

        void SetSpecification(string key, string value)
        {
            Label label;
            if (specificationValues.TryGetValue(key, out label))
                label.Text = string.IsNullOrWhiteSpace(value) ? "Not reported" : value;
        }

        string ReportRange()
        {
            string range = string.IsNullOrEmpty(scanRange) ? RangeNames[
                Math.Max(0, Math.Min(RangeNames.Length - 1, timeRange.SelectedIndex))] : scanRange;
            if (range.StartsWith("imported", StringComparison.OrdinalIgnoreCase)) return range;
            return "last " + range;
        }

        string BuildReportText()
        {
            return ReportBuilder.Build(events, systemInfo, ReportRange(), elevated, scanNote);
        }

        string BuildReportJson()
        {
            return ReportBuilder.BuildJson(events, systemInfo, ReportRange(), elevated, scanNote);
        }

        void RefreshReport()
        {
            if (reportPreview == null) return;
            reportPreview.Text = BuildReportText();
            reportStatus.Text = "Report preview updated · " + events.Count + " event(s) · " +
                DateTime.Now.ToString("MMM d, yyyy h:mm tt", CultureInfo.InvariantCulture);
        }

        void CopyReport()
        {
            if (TrySetClipboard(BuildReportText()))
                reportStatus.Text = "Report copied to the clipboard.";
            else
                reportStatus.Text = "The clipboard is busy. Try copying again.";
        }

        string ReportsFolder()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "Nias Workshop Diagnostic Tool");
        }

        void SaveReport(bool json)
        {
            string folder = ReportsFolder();
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            try { Directory.CreateDirectory(folder); }
            catch { }
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Title = "Save Nias Workshop diagnostic report";
                dialog.Filter = json
                    ? "JSON file (*.json)|*.json|All files (*.*)|*.*"
                    : "Text file (*.txt)|*.txt|All files (*.*)|*.*";
                dialog.DefaultExt = json ? "json" : "txt";
                dialog.InitialDirectory = folder;
                dialog.FileName = "Nias-report-" + stamp + (json ? ".json" : ".txt");
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    File.WriteAllText(dialog.FileName, json ? BuildReportJson() : BuildReportText(),
                        new UTF8Encoding(true));
                    reportStatus.Text = "Report saved to " + dialog.FileName;
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Could not save the report.\r\n\r\n" + ex.Message,
                        "Nias Workshop Diagnostic Tool", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        void OpenReportsFolder()
        {
            try
            {
                string folder = ReportsFolder();
                Directory.CreateDirectory(folder);
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + folder + "\"") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not open the reports folder.\r\n\r\n" + ex.Message,
                    "Nias Workshop Diagnostic Tool", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
            catch (System.ComponentModel.Win32Exception ex)
            {
                if (ex.NativeErrorCode == 1223) return;
                MessageBox.Show(this, "Could not restart as administrator.\r\n\r\n" + ex.Message,
                    "Nias Workshop Diagnostic Tool", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch (Exception ex)
            {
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
                if (ex is System.ComponentModel.Win32Exception &&
                    ((System.ComponentModel.Win32Exception)ex).NativeErrorCode == 1223) return;
                MessageBox.Show(this, "Could not open " + label + ".\r\n\r\n" + ex.Message,
                    "Nias Workshop Diagnostic Tool", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
