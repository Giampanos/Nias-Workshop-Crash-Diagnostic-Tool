using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Management;
using System.Text;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace NiasDiagnostic
{
    public sealed class MainForm : Form
    {
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr hwnd, string subAppName, string subIdList);

        static readonly Color Bg = Color.FromArgb(5, 6, 7);
        static readonly Color Surface = Color.FromArgb(14, 16, 19);
        static readonly Color Card = Color.FromArgb(24, 27, 32);
        static readonly Color Stroke = Color.FromArgb(37, 41, 47);
        static readonly Color TextColor = Color.FromArgb(244, 246, 248);
        static readonly Color Muted = Color.FromArgb(160, 167, 176);
        static readonly Color Accent = Color.FromArgb(89, 226, 189);
        static readonly string[] Categories = {
            "All Events", "Blue Screens", "Unexpected Restarts",
            "Hardware", "Storage", "Drivers & Services"
        };
        static readonly string[] RangeNames = {
            "5 minutes", "10 minutes", "30 minutes", "60 minutes", "12 hours",
            "24 hours", "7 days", "14 days", "30 days"
        };
        static readonly int[] RangeMinutes = { 5, 10, 30, 60, 720, 1440, 10080, 20160, 43200 };

        readonly Dictionary<string, Button> navButtons = new Dictionary<string, Button>();
        readonly Dictionary<string, Label> metricValues = new Dictionary<string, Label>();
        readonly Dictionary<string, Button> categoryButtons = new Dictionary<string, Button>();
        readonly Dictionary<string, Panel> pages = new Dictionary<string, Panel>();
        readonly Dictionary<DiagnosticEvent, Panel> incidentTiles = new Dictionary<DiagnosticEvent, Panel>();
        List<DiagnosticEvent> events = new List<DiagnosticEvent>();
        List<EventGroup> visibleGroups = new List<EventGroup>();
        EventGroup selectedGroup;
        Dictionary<string, string> systemInfo;
        int scanRequest;
        string activePage = "events";
        string activeCategory = "All Events";

        Label pageTitle, pageSubtitle, scanStatus, diagnosisTitle, diagnosisCause, diagnosisFixes,
            diagnosisDates, reportStatus, categoryCount;
        Button scanButton, copyGuideButton;
        ComboBox timeRange;
        FlowLayoutPanel incidentList, categories, diagnosisContent;
        Panel diagnosisScroll;
        TextBox reportPreview;
        Panel specifications, specificationsCards;
        Label specificationsStatus;
        Dictionary<string, Label> specificationValues = new Dictionary<string, Label>();

        public MainForm()
        {
            Text = "Nias Workshop Diagnostic Tool";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1320, 820);
            MinimumSize = new Size(1020, 680);
            BackColor = Bg;
            ForeColor = TextColor;
            Font = new Font("Segoe UI", 9F);
            BuildShell();
            ApplyDarkWindowTheme();
            ShowPage("events");
            Shown += delegate { BeginScan(); };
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
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220));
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
            workspace.RowStyles.Add(new RowStyle(SizeType.Absolute, 108));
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
            Label footer = new Label {
                Text = "READ-ONLY  •  GUIDANCE RUNS LOCALLY  •  YOUR DATA STAYS HERE",
                Dock = DockStyle.Fill, BackColor = Bg, ForeColor = Muted,
                TextAlign = ContentAlignment.MiddleRight, Font = new Font("Segoe UI Semibold", 7.5F),
                Padding = new Padding(0, 0, 26, 0)
            };
            workspace.Controls.Add(footer, 0, 2);
        }

        void BuildSidebar(Control parent)
        {
            TableLayoutPanel layout = new TableLayoutPanel {
                Dock = DockStyle.Fill, BackColor = Surface, ColumnCount = 1, RowCount = 3,
                Padding = new Padding(0, 0, 0, 0)
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 105));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 105));
            parent.Controls.Add(layout);
            Panel brand = new Panel { Dock = DockStyle.Fill, BackColor = Surface };
            Label mark = new Label {
                Text = "N", Location = new Point(20, 27), Size = new Size(38, 42),
                BackColor = Accent, ForeColor = Color.FromArgb(6, 16, 13),
                TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI Semibold", 18F)
            };
            brand.Controls.Add(mark);
            Label brandName = new Label {
                Text = "NIAS WORKSHOP", Location = new Point(68, 29), Size = new Size(140, 19),
                BackColor = Surface, ForeColor = TextColor, Font = new Font("Segoe UI Semibold", 9F)
            };
            brand.Controls.Add(brandName);
            Label brandSuite = new Label {
                Text = "DIAGNOSTIC SUITE", Location = new Point(68, 52), Size = new Size(140, 18),
                BackColor = Surface, ForeColor = Muted, Font = new Font("Segoe UI", 8F)
            };
            brand.Controls.Add(brandSuite);
            layout.Controls.Add(brand, 0, 0);
            FlowLayoutPanel menu = new FlowLayoutPanel {
                Dock = DockStyle.Fill, BackColor = Surface, FlowDirection = FlowDirection.TopDown,
                WrapContents = false, Padding = new Padding(10, 12, 8, 0)
            };
            layout.Controls.Add(menu, 0, 1);
            menu.Controls.Add(new Label {
                Text = "MONITOR", Width = 190, Height = 28, ForeColor = Color.FromArgb(105, 113, 124),
                BackColor = Surface, Padding = new Padding(9, 8, 0, 0),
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
                Text = "WINDOWS DIAGNOSTICS  /  LOCAL ANALYSIS", AutoSize = true,
                Location = new Point(0, 1), ForeColor = Accent, BackColor = Bg,
                Font = new Font("Segoe UI Semibold", 8F)
            };
            header.Controls.Add(eyebrow);
            pageTitle = new Label {
                Text = "System health", Location = new Point(0, 20), Size = new Size(650, 39),
                ForeColor = TextColor, BackColor = Bg, Font = new Font("Segoe UI Semibold", 23F)
            };
            header.Controls.Add(pageTitle);
            pageSubtitle = new Label {
                Text = "Understand unexpected restarts and blue screens.",
                Location = new Point(1, 65), Size = new Size(680, 24),
                ForeColor = Muted, BackColor = Bg
            };
            header.Controls.Add(pageSubtitle);
            scanButton = MakeButton("⟳   Run diagnostics", Accent, Color.FromArgb(7, 21, 16));
            scanButton.Size = new Size(168, 42);
            scanButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            scanButton.Location = new Point(header.ClientSize.Width - scanButton.Width, 30);
            header.Resize += delegate { scanButton.Left = header.ClientSize.Width - scanButton.Width; };
            scanButton.Click += delegate { BeginScan(); };
            header.Controls.Add(scanButton);
            scanButton.BringToFront();
        }

        Panel BuildEventsPage()
        {
            TableLayoutPanel page = new TableLayoutPanel {
                Dock = DockStyle.Fill, BackColor = Bg, ColumnCount = 1, RowCount = 4,
                Padding = Padding.Empty, Margin = Padding.Empty
            };
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            FlowLayoutPanel metricRow = new FlowLayoutPanel {
                Dock = DockStyle.Fill, BackColor = Bg, WrapContents = false, Padding = new Padding(0, 0, 8, 8)
            };
            page.Controls.Add(metricRow, 0, 0);
            AddMetric(metricRow, "events", "MATCHING EVENTS", "—");
            AddMetric(metricRow, "errors", "ERROR-LEVEL", "—");
            AddMetric(metricRow, "window", "SCAN WINDOW", "7 DAYS");

            Panel filterRow = new Panel { Dock = DockStyle.Fill, BackColor = Bg };
            page.Controls.Add(filterRow, 0, 1);
            scanStatus = new Label {
                Text = "Reading Windows event log…", Dock = DockStyle.Fill,
                ForeColor = Muted, BackColor = Bg, TextAlign = ContentAlignment.MiddleLeft
            };
            filterRow.Controls.Add(scanStatus);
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
            timeRange.SelectedIndex = 0;
            timeRange.SelectedIndexChanged += delegate {
                if (IsHandleCreated) BeginScan();
            };
            filterRow.Controls.Add(timeRange);
            rangeLabel.BringToFront();
            timeRange.BringToFront();

            categories = new FlowLayoutPanel {
                Dock = DockStyle.Fill, BackColor = Bg, WrapContents = false,
                AutoScroll = true, Padding = new Padding(0, 4, 0, 4)
            };
            page.Controls.Add(categories, 0, 2);
            foreach (string category in Categories)
            {
                Button button = MakeButton(category, Card, Muted);
                button.AutoSize = true;
                button.Height = 34;
                button.Padding = new Padding(11, 0, 11, 0);
                button.Margin = new Padding(0, 0, 6, 0);
                button.Tag = category;
                button.Click += delegate { SetCategory(category); };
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
                    body.SplitterDistance = Math.Min(590, body.Width - body.Panel2MinSize - body.SplitterWidth);
                }
            };
            page.Controls.Add(body, 0, 3);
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
                Text = "0 found", Dock = DockStyle.Right, Width = 160,
                ForeColor = Muted, BackColor = Surface, TextAlign = ContentAlignment.MiddleRight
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
            listPanel.Controls.Add(incidentList);
            incidentList.BringToFront();
            BuildDiagnosisPane(body.Panel2);
            UpdateCategoryButtons();
            return page;
        }

        void AddMetric(Control parent, string key, string title, string initial)
        {
            Panel card = new Panel {
                BackColor = Surface, Width = 190, Height = 68,
                Margin = new Padding(0, 0, 10, 0), Padding = new Padding(12, 6, 8, 5)
            };
            parent.Controls.Add(card);
            Label caption = new Label {
                Text = title, Location = new Point(12, 6), Size = new Size(166, 17),
                ForeColor = Muted, BackColor = Surface, Font = new Font("Segoe UI Semibold", 7.5F),
                TextAlign = ContentAlignment.MiddleLeft
            };
            card.Controls.Add(caption);
            Label value = new Label {
                Text = initial, Location = new Point(12, 24), Size = new Size(166, 34),
                ForeColor = TextColor, BackColor = Surface, Font = new Font("Segoe UI Semibold", 15F),
                TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true
            };
            card.Controls.Add(value);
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
            };
            AddDiagnosisHeader("DIAGNOSIS");
            diagnosisTitle = AddDiagnosisText("Select an incident", 16F, TextColor, 58);
            AddDiagnosisHeader("LIKELY CAUSE");
            diagnosisCause = AddDiagnosisText("Choose an incident to see its likely cause.", 9.5F, Muted, 74);
            AddDiagnosisHeader("RECOMMENDED FIXES  •  STEP BY STEP");
            diagnosisFixes = AddDiagnosisText("Select an event to see practical next steps.", 9.5F, TextColor, 110);
            AddDiagnosisHeader("WHEN IT HAPPENED");
            diagnosisDates = AddDiagnosisText("Select an event to see its date and time.", 9F, TextColor, 90);
            copyGuideButton = MakeButton("Copy guide & event details", Card, TextColor);
            copyGuideButton.Dock = DockStyle.Fill;
            copyGuideButton.Margin = new Padding(8, 4, 8, 4);
            copyGuideButton.Enabled = false;
            copyGuideButton.Click += delegate { CopyDiagnosis(); };
            layout.Controls.Add(copyGuideButton, 0, 1);
        }

        void AddDiagnosisHeader(string text)
        {
            diagnosisContent.Controls.Add(new Label {
                Text = text, AutoSize = true, ForeColor = Accent, BackColor = Surface,
                Font = new Font("Segoe UI Semibold", 8F), Margin = new Padding(0, 12, 0, 5)
            });
        }

        Label AddDiagnosisText(string text, float size, Color color, int minimumHeight)
        {
            Label label = new Label {
                Text = text, AutoSize = true, MaximumSize = new Size(350, 0),
                MinimumSize = new Size(300, minimumHeight), ForeColor = color, BackColor = Surface,
                Font = new Font("Segoe UI", size), Margin = new Padding(0, 0, 0, 6)
            };
            diagnosisContent.Controls.Add(label);
            return label;
        }

        Panel BuildSpecificationsPage()
        {
            specifications = new Panel { BackColor = Bg, AutoScroll = true };
            specifications.HandleCreated += delegate {
                try { SetWindowTheme(specifications.Handle, "DarkMode_Explorer", null); } catch { }
            };
            Label eyebrow = new Label {
                Text = "THIS PC", Location = new Point(4, 4), Size = new Size(200, 21),
                ForeColor = Accent, BackColor = Bg, Font = new Font("Segoe UI Semibold", 9F)
            };
            specifications.Controls.Add(eyebrow);
            Label title = new Label {
                Text = "Full PC specifications", Location = new Point(4, 28), Size = new Size(600, 39),
                ForeColor = TextColor, BackColor = Bg, Font = new Font("Segoe UI Semibold", 22F)
            };
            specifications.Controls.Add(title);
            Label subtitle = new Label {
                Text = "Processor and memory are shown separately; scroll for all system groups.",
                Location = new Point(5, 70), Size = new Size(700, 25), ForeColor = Muted, BackColor = Bg
            };
            specifications.Controls.Add(subtitle);
            specificationsStatus = new Label {
                Text = "Open this page to collect PC specifications.",
                Location = new Point(5, 100), Size = new Size(600, 24),
                ForeColor = Muted, BackColor = Bg
            };
            specifications.Controls.Add(specificationsStatus);
            Button reload = MakeButton("Refresh specifications", Card, TextColor);
            reload.Size = new Size(190, 34);
            reload.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            reload.Click += delegate { LoadSpecifications(); };
            specifications.Controls.Add(reload);
            specifications.Resize += delegate {
                reload.Location = new Point(Math.Max(5, specifications.ClientSize.Width - reload.Width - 5), 28);
                if (specificationsCards != null)
                    specificationsCards.Width = Math.Max(520, specifications.ClientSize.Width - 30);
                LayoutSpecificationCards();
            };
            specifications.HandleCreated += delegate {
                try { SetWindowTheme(specifications.Handle, "DarkMode_Explorer", null); } catch { }
            };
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
                    Text = heading.ToUpperInvariant(), Location = new Point(17, 15),
                    Size = new Size(350, 20), ForeColor = Accent, BackColor = Surface,
                    Font = new Font("Segoe UI Semibold", 9F), UseMnemonic = false
                };
                card.Controls.Add(cardTitle);
                Label value = new Label {
                    Text = "—", Location = new Point(17, 43), Size = new Size(390, 63),
                    ForeColor = TextColor, BackColor = Surface, Font = new Font("Segoe UI", 9.5F),
                    AutoEllipsis = true, UseMnemonic = false
                };
                if (heading == "Storage & free space" || heading == "Memory" || heading == "Graphics")
                    value.AutoEllipsis = false;
                card.Controls.Add(value);
                specificationValues[heading] = value;
                specificationsCards.Controls.Add(card);
            }
            LayoutSpecificationCards();
            return specifications;
        }

        void LayoutSpecificationCards()
        {
            if (specificationsCards == null) return;
            int width = Math.Max(520, specificationsCards.ClientSize.Width);
            int columns = width >= 780 ? 2 : 1;
            int gap = 12;
            int cardWidth = Math.Max(390, (width - gap * (columns + 1)) / columns);
            int wideWidth = Math.Max(390, width - gap * 2);
            int y = gap;
            int column = 0;
            int rowHeight = 0;
            for (int i = 0; i < specificationsCards.Controls.Count; i++)
            {
                Control card = specificationsCards.Controls[i];
                bool wide = string.Equals(Convert.ToString(card.Tag),
                    "Storage & free space", StringComparison.Ordinal);
                if (wide)
                {
                    // Storage lists every drive and volume, so it spans the full row
                    // and grows to fit its wrapped text.
                    if (column > 0)
                    {
                        y += rowHeight + gap;
                        column = 0;
                        rowHeight = 0;
                    }
                    card.Width = wideWidth;
                    card.Location = new Point(gap, y);
                    LayoutTextCard(card, "Storage & free space");
                    y += card.Height + gap;
                }
                else
                {
                    card.Width = cardWidth;
                    card.Location = new Point(gap + column * (cardWidth + gap), y);
                    foreach (Control child in card.Controls)
                        if (child is Label && child.Top > 30)
                            child.Width = cardWidth - 36;
                    string heading = Convert.ToString(card.Tag);
                    if (heading == "Memory" || heading == "Graphics")
                        LayoutTextCard(card, heading);
                    rowHeight = Math.Max(rowHeight, card.Height);
                    column++;
                    if (column >= columns)
                    {
                        y += rowHeight + gap;
                        column = 0;
                        rowHeight = 0;
                    }
                }
            }
            if (column > 0) y += rowHeight + gap;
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
            AddToolGroup(page, "WINDOWS TOOLS", new string[,] {
                { "Event Viewer", "Open the classic Windows event viewer.", "eventvwr.msc", "", "false" },
                { "Reliability Monitor", "Review reliability history and crash timeline.", "perfmon.exe", "/rel", "false" },
                { "Device Manager", "Check devices with warnings and update drivers.", "devmgmt.msc", "", "false" },
                { "Disk Management", "Inspect disks, partitions, and volumes.", "diskmgmt.msc", "", "false" },
                { "System Information", "View detailed hardware and Windows information.", "msinfo32.exe", "", "false" },
                { "Windows Update", "Check for Windows and optional driver updates.", "ms-settings:windowsupdate", "", "false" }
            });
            AddToolGroup(page, "REPAIR & DIAGNOSTICS", new string[,] {
                { "Memory Diagnostic", "Test RAM; Windows may ask to restart.", "mdsched.exe", "", "true" },
                { "Check system files (SFC)", "Scan and repair protected Windows files.", "cmd.exe", "/k sfc /scannow", "true" },
                { "Repair Windows image (DISM)", "Repair the Windows component store.", "cmd.exe", "/k DISM /Online /Cleanup-Image /RestoreHealth", "true" },
                { "Check system drive", "Run a scan without scheduling a repair.", "cmd.exe", "/k chkdsk %SystemDrive% /scan", "true" },
                { "Power efficiency report", "Generate a report about power and sleep issues on the Desktop.", "cmd.exe", "/k \"cd /d %USERPROFILE%\\Desktop && powercfg /energy\"", "true" }
            });
            AddToolGroup(page, "CRASH DUMPS & ANALYSIS", new string[,] {
                { "Open minidump folder", "Browse C:\\Windows\\Minidump, if it exists.", "explorer.exe", @"C:\Windows\Minidump", "false" },
                { "Open MEMORY.DMP location", "Browse for the configured dump file.", "explorer.exe", @"/select,C:\Windows\MEMORY.DMP", "false" },
                { "Startup and Recovery settings", "Configure dumps and automatic restart.", "SystemPropertiesAdvanced.exe", "", "true" },
                { "WinDbg dump-analysis guide", "Open Microsoft’s dump-analysis guide.", "https://learn.microsoft.com/en-us/windows-hardware/drivers/debugger/analyzing-a-kernel-mode-dump-file-with-windbg", "", "false" },
                { "BlueScreenView (NirSoft)", "Open the publisher’s page for this optional utility.", "https://www.nirsoft.net/utils/blue_screen_view.html", "", "false" }
            });
            Label note = new Label {
                Text = "Repair actions can change Windows files or settings and may request administrator approval.",
                AutoSize = true, ForeColor = Muted, BackColor = Bg, Margin = new Padding(2, 4, 2, 10)
            };
            page.Controls.Add(note);
            return page;
        }

        void AddToolGroup(Control parent, string title, string[,] tools)
        {
            GroupBox group = new GroupBox {
                Text = title, ForeColor = Accent, BackColor = Surface,
                Width = 330, Height = 74 + tools.GetLength(0) * 63,
                Font = new Font("Segoe UI Semibold", 8.5F), Margin = new Padding(0, 0, 10, 12),
                Padding = new Padding(8)
            };
            FlowLayoutPanel items = new FlowLayoutPanel {
                Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown,
                WrapContents = false, BackColor = Surface, Padding = new Padding(2)
            };
            group.Controls.Add(items);
            for (int i = 0; i < tools.GetLength(0); i++)
            {
                string label = tools[i, 0], description = tools[i, 1];
                string target = tools[i, 2], args = tools[i, 3];
                bool admin = tools[i, 4] == "true";
                Panel item = new Panel {
                    Width = 285, Height = 58, BackColor = Surface, Margin = new Padding(0, 0, 0, 3)
                };
                Button button = MakeButton(label + "  ↗", Card, TextColor);
                button.Location = new Point(0, 0);
                button.Size = new Size(280, 30);
                button.TextAlign = ContentAlignment.MiddleLeft;
                button.Padding = new Padding(9, 0, 5, 0);
                button.Click += delegate { LaunchTool(target, args, admin, label); };
                item.Controls.Add(button);
                item.Controls.Add(new Label {
                    Text = description, Location = new Point(2, 32), Size = new Size(280, 24),
                    ForeColor = Muted, BackColor = Surface, Font = new Font("Segoe UI", 7.8F)
                });
                items.Controls.Add(item);
            }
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
            AddReportButton(toolbar, "Save report...", delegate { SaveReport(); }, true);
            AddReportButton(toolbar, "Open reports folder", delegate { OpenReportsFolder(); }, false);
            reportStatus = new Label {
                Text = "Run diagnostics to generate a report.", Dock = DockStyle.Fill,
                ForeColor = Muted, BackColor = Bg, TextAlign = ContentAlignment.MiddleLeft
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
            button.Width = text == "Open reports folder" ? 150 : 125;
            button.Height = 34;
            button.Margin = new Padding(0, 0, 7, 0);
            button.Click += delegate { action(); };
            parent.Controls.Add(button);
        }

        static Button MakeButton(string text, Color background, Color foreground)
        {
            Button button = new Button {
                Text = text, BackColor = background, ForeColor = foreground,
                FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false,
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
            pageSubtitle.Text = page == "events" ? "Understand unexpected restarts and blue screens." :
                page == "system" ? "Windows, processor, memory, motherboard, graphics, and storage." :
                page == "tools" ? "Shortcuts to Windows diagnostics, repair tools, and crash-dump resources." :
                "Review, copy, or save a readable summary of the latest scan.";
            if (page == "system" && systemInfo == null) LoadSpecifications();
            if (page == "report") RefreshReport();
        }

        void BeginScan()
        {
            if (timeRange == null) return;
            int minutes = RangeMinutes[Math.Max(0, timeRange.SelectedIndex)];
            int request = ++scanRequest;
            scanButton.Enabled = false;
            scanButton.Text = "Scanning…";
            scanStatus.Text = "Scanning the Windows System event log…";
            System.Threading.Tasks.Task.Run(delegate
            {
                try
                {
                    List<DiagnosticEvent> found = Scanner.ReadEvents(minutes);
                    BeginInvoke((MethodInvoker)delegate {
                        if (request == scanRequest) ShowEvents(found);
                    });
                }
                catch (Exception ex)
                {
                    BeginInvoke((MethodInvoker)delegate {
                        if (request != scanRequest) return;
                        scanButton.Enabled = true;
                        scanButton.Text = "⟳   Run diagnostics";
                        scanStatus.Text = "Could not read the Windows event log.";
                        MessageBox.Show(this, ex.Message, "Event log scan failed",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    });
                }
            });
        }

        void ShowEvents(List<DiagnosticEvent> found)
        {
            events = found;
            selectedGroup = null;
            ClearDiagnosis();
            scanButton.Enabled = true;
            scanButton.Text = "⟳   Run diagnostics";
            UpdateCategoryButtons();
            PopulateIncidents();
            UpdateMetrics();
            if (activePage == "report") RefreshReport();
        }

        List<DiagnosticEvent> FilteredEvents()
        {
            return activeCategory == "All Events"
                ? events
                : events.Where(e => e.Category == activeCategory).ToList();
        }

        void SetCategory(string category)
        {
            activeCategory = category;
            selectedGroup = null;
            ClearDiagnosis();
            UpdateCategoryButtons();
            PopulateIncidents();
            UpdateMetrics();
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
            visibleGroups = activeCategory == "All Events"
                ? Scanner.Group(chosen)
                : chosen.Select(e => {
                    EventGroup group = new EventGroup();
                    group.Events.Add(e);
                    return group;
                }).ToList();
            int width = Math.Max(300, incidentList.ClientSize.Width - 25);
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
                Label title = new Label {
                    Text = e.Title, Location = new Point(15, 10), Size = new Size(width - 30, 23),
                    ForeColor = TextColor, BackColor = tileBack, Font = new Font("Segoe UI Semibold", 9.5F),
                    AutoEllipsis = true, Cursor = Cursors.Hand
                };
                tile.Controls.Add(title);
                Label detail = new Label {
                    Text = e.Provider + "  ·  Event " + e.Id + "  ·  " + group.Events.Count +
                        " occurrence(s)  ·  " + FormatDate(e.Time, false),
                    Location = new Point(15, 39), Size = new Size(width - 30, 21),
                    ForeColor = Muted, BackColor = tileBack, Font = new Font("Segoe UI", 8.3F),
                    AutoEllipsis = true, Cursor = Cursors.Hand
                };
                tile.Controls.Add(detail);
                BindIncidentClick(tile, group);
                incidentList.Controls.Add(tile);
                incidentTiles[e] = tile;
            }
            categoryCount.Text = activeCategory == "All Events"
                ? visibleGroups.Count + " types · " + chosen.Count + " events"
                : chosen.Count + " found";
            scanStatus.Text = activeCategory + "  /  " + chosen.Count + " matching event(s)  /  Newest first";
            incidentList.ResumeLayout();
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
            metricValues["errors"].Text = chosen.Count(e =>
                e.Level.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0 ||
                e.Level.IndexOf("critical", StringComparison.OrdinalIgnoreCase) >= 0).ToString();
            metricValues["window"].Text = RangeNames[Math.Max(0, timeRange.SelectedIndex)].ToUpperInvariant();
        }

        void SelectGroup(EventGroup group)
        {
            selectedGroup = group;
            UpdateIncidentSelection();
            DiagnosticEvent e = group.Latest;
            diagnosisTitle.Text = e.Title;
            string cause, fixes;
            Explain(e, out cause, out fixes);
            diagnosisCause.Text = cause;
            diagnosisFixes.Text = fixes;
            diagnosisDates.Text = string.Join(Environment.NewLine,
                group.Events.OrderByDescending(item => item.Time).Select(item => FormatDate(item.Time, true)).ToArray());
            diagnosisScroll.AutoScrollPosition = new Point(0, 0);
            diagnosisContent.PerformLayout();
            copyGuideButton.Enabled = true;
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
                {
                    if (child is Label) child.BackColor = background;
                }
                item.Value.Invalidate();
            }
        }

        void ClearDiagnosis()
        {
            diagnosisTitle.Text = "Select an incident";
            diagnosisCause.Text = "Choose an incident to see its likely cause.";
            diagnosisFixes.Text = "Select an event to see practical next steps.";
            diagnosisDates.Text = "Select an event to see its date and time.";
            copyGuideButton.Enabled = false;
        }

        static Color SeverityColor(string level)
        {
            if (level.IndexOf("critical", StringComparison.OrdinalIgnoreCase) >= 0 ||
                level.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0)
                return Color.FromArgb(255, 119, 119);
            if (level.IndexOf("warning", StringComparison.OrdinalIgnoreCase) >= 0)
                return Color.FromArgb(245, 189, 88);
            return Accent;
        }

        static string FormatDate(DateTime time, bool detailed)
        {
            if (time == DateTime.MinValue) return "Date and time unavailable";
            return detailed ? time.ToString("MMMM d, yyyy 'at' h:mm:ss tt") :
                time.ToString("MMM d, yyyy 'at' h:mm tt");
        }

        static void Explain(DiagnosticEvent e, out string cause, out string fixes)
        {
            string message = e.Message ?? "";
            string lower = (e.Provider + " " + message).ToLowerInvariant();
            if (e.Category == "Unexpected Restarts")
            {
                string digits = new string(message.SkipWhile(c => !char.IsDigit(c))
                    .TakeWhile(char.IsDigit).ToArray());
                int bugcheck;
                bool crashed = message.IndexOf("BugCheckCode", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    int.TryParse(digits, out bugcheck) && bugcheck != 0;
                cause = crashed
                    ? "Most likely: Windows recorded a non-zero bugcheck code (" + digits +
                      "), which points to a blue-screen crash before the restart. Event 41 confirms the unclean restart but does not identify the faulty component; the stop code or minidump is needed to narrow that down."
                    : "Most likely: Windows lost power or reset unexpectedly, or crashed too abruptly to save a stop code. Event 41/6008 records the unclean shutdown—it is not proof that the power supply is faulty. Nearby WHEA, disk, or BugCheck events can narrow down the cause.";
                fixes = crashed
                    ? "1. Open Reliability Monitor: press Win+R, type perfmon /rel, and press Enter. Select the red X at this time and note the blue-screen stop code.\r\n\r\n" +
                      "2. Check C:\\Windows\\Minidump for a file created at the same time. If a driver is named, update it from the PC/device maker; if the issue began after an update, use Device Manager → device → Properties → Driver → Roll Back Driver.\r\n\r\n" +
                      "3. Undo recent BIOS, memory (XMP/EXPO), CPU, or GPU overclock changes. Test one change at a time.\r\n\r\n" +
                      "4. If crashes continue or stop codes vary, run Windows Memory Diagnostic (Win+R → mdsched.exe) and check drive health. Back up important files first."
                    : "1. Open Reliability Monitor (Win+R → perfmon /rel) and inspect the red X at the restart time. Check the few minutes before it for BugCheck, WHEA, disk, or driver errors.\r\n\r\n" +
                      "2. If there is a BugCheck event, follow the Blue Screens guidance. If not, check the power cable/outlet and whether the PC or GPU is overheating under load.\r\n\r\n" +
                      "3. Return CPU, GPU, and memory overclocks/XMP/EXPO to default settings; temporarily disconnect recently added USB devices.\r\n\r\n" +
                      "4. If it happens during gaming/load, test with a known-good outlet and have the PSU, GPU power cables, and cooling checked. Event 41 alone cannot confirm which part is faulty.";
            }
            else if (e.Category == "Blue Screens")
            {
                string stopCode = System.Text.RegularExpressions.Regex.Match(message, @"0x[0-9a-f]{1,16}",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase).Value;
                cause = "Most likely: Windows stopped because of a driver, hardware fault, or low-level system error." +
                    (stopCode.Length == 0 ? "" : " Windows recorded stop code " + stopCode + ".") +
                    " The stop code and any named driver in this event/minidump are the strongest clues; this event alone may not identify the failing part.";
                fixes = "1. In Reliability Monitor (Win+R → perfmon /rel), open the failure at this time and write down the stop code and any driver filename shown.\r\n\r\n" +
                    "2. If it began after a driver/app update or new hardware, undo that change first. Otherwise install the latest stable driver from the PC/device manufacturer.\r\n\r\n" +
                    "3. Install pending Windows updates and restart. Check C:\\Windows\\Minidump for a dump from this crash; keep it available for a technician if the cause is unclear.\r\n\r\n" +
                    "4. If different stop codes keep appearing, back up files, then test memory (Win+R → mdsched.exe) and check drive health. Avoid repair commands on a drive that may be failing.";
            }
            else if (e.Category == "Hardware")
            {
                cause = "Most likely: Windows detected a hardware-level error. The event message may identify a processor/cache, memory, or PCIe device; corrected warnings can be transient, but repeated errors—especially near crashes—need investigation.";
                fixes = "1. Copy the full event details and look in the message for the error source (processor/cache, memory, or PCI Express) to focus testing.\r\n\r\n" +
                    "2. If this started after BIOS tuning, restore default BIOS settings and temporarily disable CPU/GPU/RAM overclocks or XMP/EXPO.\r\n\r\n" +
                    "3. Install stable BIOS, chipset, and device updates from the motherboard/PC manufacturer. Do not flash BIOS during unstable power or if unsure of the correct model.\r\n\r\n" +
                    "4. For recurring errors, test memory and have the named device/CPU/board checked. Back up important files before further stress tests.";
            }
            else if (e.Category == "Storage")
            {
                cause = "Most likely: Windows had trouble communicating with a drive or storage controller. Repeated errors can mean a loose connection, controller/driver issue, or a failing drive. This event alone cannot tell which.";
                fixes = "1. Back up important files from the affected drive now. If it is clicking, disappearing, or extremely slow, stop using it and get help recovering the data.\r\n\r\n" +
                    "2. Note the drive/controller named in the event details. For a desktop, power off before reseating SATA data/power cables; never remove an NVMe drive while powered on.\r\n\r\n" +
                    "3. Check drive health with the drive maker’s utility or Windows drive status. Install storage/chipset drivers from the PC or motherboard maker.\r\n\r\n" +
                    "4. After the backup and health check, run Windows Error Checking on the affected drive. Avoid repeated intensive scans if the drive may be failing.";
            }
            else if (e.Id == 4101 || (lower.Contains("display") && lower.Contains("driver")))
            {
                cause = "Most likely: the graphics driver timed out and Windows reset it. A recent driver change, GPU instability, overheating, or insufficient power can cause this; one isolated reset does not prove the GPU is damaged.";
                fixes = "1. If this began after a graphics-driver update, roll back the driver in Device Manager → Display adapters → your GPU → Properties → Driver → Roll Back Driver.\r\n\r\n" +
                    "2. Otherwise install a stable driver from NVIDIA, AMD, Intel, or your PC maker. Restart after installation; avoid third-party driver updater tools.\r\n\r\n" +
                    "3. Return GPU/CPU overclocks to default. Check GPU temperatures and fans during the workload that triggers the reset.\r\n\r\n" +
                    "4. If the PC also restarts or shuts off under load, stop stress testing and have GPU power cables and cooling checked.";
            }
            else if (e.Id == 161)
            {
                cause = "Most likely: Windows crashed but could not write the diagnostic dump, so the blue-screen cause may be missing. Low disk space or dump/paging-file settings are common reasons.";
                fixes = "1. Free several GB on the Windows drive and restart.\r\n\r\n" +
                    "2. Open System Properties → Advanced → Startup and Recovery → Settings. Set “Write debugging information” to Automatic memory dump.\r\n\r\n" +
                    "3. In Advanced System Settings → Performance → Advanced → Virtual memory, enable “Automatically manage paging file size for all drives”.\r\n\r\n" +
                    "4. After the next blue screen, check C:\\Windows\\Minidump. This event explains missing crash evidence; it does not identify the original crash cause.";
            }
            else if (e.Id == 7000 || e.Id == 7001 || e.Id == 7026)
            {
                cause = "Most likely: a Windows service or driver could not start. This is often caused by an update, removed device, or software dependency; it is not automatically the cause of a blue screen or restart.";
                fixes = "1. Read the event message for the exact service/driver name and error code. If Windows otherwise works normally, note it but avoid disabling core Windows services.\r\n\r\n" +
                    "2. If it began after installing software or a device, update or repair that specific vendor app/driver. If it began after an update, roll back that driver in Device Manager.\r\n\r\n" +
                    "3. Check Windows Update and the PC/device manufacturer's support app for a corrected driver.\r\n\r\n" +
                    "4. If the same driver failure appears just before each crash, use its name as the lead; do not remove unrelated drivers.";
            }
            else
            {
                cause = "This Windows warning may be related, but a single event does not prove the root cause. Timing and the provider/message matter; warnings with no related symptoms are often harmless.";
                fixes = "1. Compare this event’s time with the unexpected restart or blue screen. Prioritize errors in the minutes before it; events after a forced restart may be consequences, not causes.\r\n\r\n" +
                    "2. Review the provider, event ID, and full message using Copy guide & event details. Check whether it repeats at every crash.\r\n\r\n" +
                    "3. If the message names a device or driver and the problem began recently, update or roll back that specific item. Avoid changing BIOS settings based on one warning.\r\n\r\n" +
                    "4. If there are no symptoms and it appears once, monitor rather than making risky changes. Back up important files if crashes continue.";
            }
        }

        void CopyDiagnosis()
        {
            if (selectedGroup == null) return;
            DiagnosticEvent e = selectedGroup.Latest;
            string cause, fixes;
            Explain(e, out cause, out fixes);
            string text = "Event: " + e.Title + "\r\nSource: " + e.Provider + " (Event " + e.Id + ")" +
                "\r\nOccurrences:\r\n" +
                string.Join("\r\n", selectedGroup.Events.Select(item => "  " + FormatDate(item.Time, true)).ToArray()) +
                "\r\n\r\nLIKELY CAUSE\r\n" + cause + "\r\n\r\nRECOMMENDED FIXES\r\n" + fixes +
                "\r\n\r\nWINDOWS EVENT DETAILS\r\n" + e.Message;
            Clipboard.SetText(text);
            scanStatus.Text = "Diagnosis and event details copied.";
        }

        void LoadSpecifications()
        {
            if (specifications == null) return;
            specificationsStatus.Text = "Collecting PC information…";
            System.Threading.Tasks.Task.Run(delegate
            {
                Dictionary<string, string> info = ReadSystemInfo();
                BeginInvoke((MethodInvoker)delegate {
                    systemInfo = info;
                    SetSpecification("Windows & computer", info["Windows & computer"]);
                    SetSpecification("Processor", info["Processor"]);
                    SetSpecification("Memory", info["Memory"]);
                    SetSpecification("Motherboard & BIOS", info["Motherboard & BIOS"]);
                    SetSpecification("Graphics", info["Graphics"]);
                    SetSpecification("Storage & free space", info["Storage & free space"]);
                    SetSpecification("Network", info["Network"]);
                    LayoutSpecificationCards();
                    specificationsStatus.Text = "Specifications collected locally · " + DateTime.Now.ToString("h:mm tt");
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

        static string Wmi(string query, string property)
        {
            try
            {
                using (ManagementObjectSearcher search = new ManagementObjectSearcher(query))
                using (ManagementObjectCollection results = search.Get())
                    foreach (ManagementObject item in results)
                    {
                        object value = item[property];
                        if (value != null) return Convert.ToString(value);
                    }
            }
            catch { }
            return "Not reported";
        }

        static Dictionary<string, string> ReadSystemInfo()
        {
            Dictionary<string, string> info = new Dictionary<string, string>();
            string windows = Wmi("SELECT Caption FROM Win32_OperatingSystem", "Caption");
            info["Windows & computer"] = windows + " · Version " +
                Wmi("SELECT Version FROM Win32_OperatingSystem", "Version") + " · Build " +
                Wmi("SELECT BuildNumber FROM Win32_OperatingSystem", "BuildNumber") +
                Environment.NewLine + "Computer: " +
                Wmi("SELECT Manufacturer FROM Win32_ComputerSystem", "Manufacturer") + " " +
                Wmi("SELECT Model FROM Win32_ComputerSystem", "Model") +
                " · Name: " + Environment.MachineName;
            info["Processor"] = Wmi("SELECT Name FROM Win32_Processor", "Name") +
                Environment.NewLine + Wmi("SELECT NumberOfCores FROM Win32_Processor", "NumberOfCores") +
                " cores / " + Wmi("SELECT NumberOfLogicalProcessors FROM Win32_Processor", "NumberOfLogicalProcessors") +
                " logical processors";
            info["Memory"] = SpecProbe.DescribeMemory();
            info["Motherboard & BIOS"] = Wmi("SELECT Manufacturer FROM Win32_BaseBoard", "Manufacturer") +
                " " + Wmi("SELECT Product FROM Win32_BaseBoard", "Product") + Environment.NewLine +
                Wmi("SELECT Manufacturer FROM Win32_BIOS", "Manufacturer") + " " +
                Wmi("SELECT SMBIOSBIOSVersion FROM Win32_BIOS", "SMBIOSBIOSVersion");
            info["Graphics"] = SpecProbe.DescribeGraphics();
            info["Storage & free space"] = StorageProbe.Describe();
            info["Network"] = Wmi("SELECT Name FROM Win32_NetworkAdapter WHERE NetEnabled=True", "Name");
            return info;
        }

        void LaunchTool(string target, string args, bool admin, string label)
        {
            try
            {
                if (target.StartsWith("http", StringComparison.OrdinalIgnoreCase) ||
                    target.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase))
                    Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
                else
                    Process.Start(new ProcessStartInfo(target, args) {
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

        string BuildReport()
        {
            StringBuilder sb = new StringBuilder();
            string separator = new string('=', 74);
            sb.AppendLine("Nias Workshop Diagnostic Tool - Windows crash and restart diagnostics");
            sb.AppendLine(separator);
            sb.AppendLine("Generated      : " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("Computer       : " + Environment.MachineName);
            sb.AppendLine("Scan window    : last " + RangeNames[Math.Max(0, timeRange.SelectedIndex)]);
            sb.AppendLine("Events found   : " + events.Count);
            sb.AppendLine();
            sb.AppendLine("SUMMARY");
            sb.AppendLine(separator);
            foreach (string category in Categories.Skip(1))
                sb.AppendLine(category.PadRight(24) + ": " + events.Count(e => e.Category == category));
            sb.AppendLine();
            sb.AppendLine("FINDINGS");
            sb.AppendLine(separator);
            foreach (EventGroup group in Scanner.Group(events))
            {
                DiagnosticEvent e = group.Latest;
                string cause, fixes;
                Explain(e, out cause, out fixes);
                sb.AppendLine("[" + e.Level + "] " + e.Title);
                sb.AppendLine("  Type: " + e.Category + " | Source: " + e.Provider +
                    " | Event ID: " + e.Id + " | Occurrences: " + group.Events.Count);
                sb.AppendLine("  Dates (local time):");
                foreach (DiagnosticEvent occurrence in group.Events)
                    sb.AppendLine("    - " + FormatDate(occurrence.Time, true));
                sb.AppendLine("  Likely cause: " + cause);
                sb.AppendLine("  Recommended fixes: " + fixes);
                if (!string.IsNullOrEmpty(e.Message)) sb.AppendLine("  Latest event details: " + e.Message);
                sb.AppendLine();
            }
            sb.AppendLine("PC SPECIFICATIONS");
            sb.AppendLine(separator);
            if (systemInfo == null)
                sb.AppendLine("Not loaded. Open PC Specifications to collect this information.");
            else
                foreach (KeyValuePair<string, string> item in systemInfo)
                {
                    string[] lines = (item.Value ?? "").Replace("\r\n", "\n").Split('\n');
                    if (lines.Length <= 1)
                    {
                        sb.AppendLine(item.Key + ": " + (lines.Length == 0 ? "" : lines[0]));
                        continue;
                    }
                    sb.AppendLine(item.Key + ":");
                    foreach (string line in lines)
                        sb.AppendLine("  " + line);
                }
            sb.AppendLine();
            sb.AppendLine("NOTES");
            sb.AppendLine(separator);
            sb.AppendLine("This report contains local event-log information and optional PC specifications.");
            sb.AppendLine("The app does not send this report anywhere. Review it before sharing.");
            return sb.ToString();
        }

        void RefreshReport()
        {
            if (reportPreview == null) return;
            reportPreview.Text = BuildReport();
            reportStatus.Text = "Report preview updated · " + events.Count + " event(s) · " +
                DateTime.Now.ToString("MMM d, yyyy h:mm tt");
        }

        void CopyReport()
        {
            Clipboard.SetText(BuildReport());
            reportStatus.Text = "Report copied to the clipboard.";
        }

        string ReportsFolder()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "Nias Workshop Diagnostic Tool");
        }

        void SaveReport()
        {
            string folder = ReportsFolder();
            Directory.CreateDirectory(folder);
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Title = "Save Nias Workshop diagnostic report";
                dialog.Filter = "Text file (*.txt)|*.txt|All files (*.*)|*.*";
                dialog.InitialDirectory = folder;
                dialog.FileName = "Nias-report-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                File.WriteAllText(dialog.FileName, BuildReport(), new UTF8Encoding(true));
                reportStatus.Text = "Report saved to " + dialog.FileName;
            }
        }

        void OpenReportsFolder()
        {
            string folder = ReportsFolder();
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + folder + "\"") { UseShellExecute = true });
        }
    }
}
