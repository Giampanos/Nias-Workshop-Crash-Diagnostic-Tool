using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace NiasDiagnostic
{
    public sealed partial class MainForm
    {
        sealed class ScanJob
        {
            public volatile bool Cancelled;
        }

        Panel BuildAdminBanner()
        {
            Panel banner = new Panel {
                Dock = DockStyle.Fill, BackColor = BannerBg,
                Padding = Padding.Empty, Margin = Padding.Empty
            };
            TableLayoutPanel layout = new TableLayoutPanel {
                Dock = DockStyle.Fill, BackColor = banner.BackColor, ColumnCount = 2, RowCount = 1,
                Padding = new Padding(10, 0, 8, 0), Margin = Padding.Empty
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            banner.Controls.Add(layout);
            Label text = new Label {
                Text = "Standard user mode: crash dumps and MEMORY.DMP may be unreadable.",
                Dock = DockStyle.Fill, UseMnemonic = false, ForeColor = Amber, BackColor = banner.BackColor,
                TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, Margin = Padding.Empty
            };
            layout.Controls.Add(text, 0, 0);
            Button button = UiTheme.MakeButton("Restart as administrator", Card, Amber);
            button.AutoSize = true;
            button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            button.MinimumSize = new Size(0, 30);
            button.Padding = new Padding(14, 0, 14, 0);
            button.Anchor = AnchorStyles.Right;
            button.Margin = new Padding(8, 4, 0, 4);
            button.Click += delegate { RestartElevated(); };
            layout.Controls.Add(button, 1, 0);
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
                Dock = DockStyle.Fill, BackColor = Bg, ColumnCount = 1, RowCount = 6,
                Padding = Padding.Empty, Margin = Padding.Empty
            };
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, elevated ? 0 : 38));
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 86));
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            page.Controls.Add(BuildAdminBanner(), 0, 0);

            FlowLayoutPanel metricRow = new FlowLayoutPanel {
                Dock = DockStyle.Fill, BackColor = Bg, WrapContents = false, Padding = new Padding(0, 0, 8, 8)
            };
            page.Controls.Add(metricRow, 0, 1);
            AddMetric(metricRow, "events", "MATCHING EVENTS", "\u2014", delegate {
                ApplyFilter("All Events", false);
            });
            AddMetric(metricRow, "errors", "ERROR-LEVEL", "\u2014", delegate {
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
                Text = "Reading Windows event logs\u2026", Dock = DockStyle.Fill, UseMnemonic = false,
                ForeColor = Muted, BackColor = Bg, TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true
            };
            filterRow.Controls.Add(scanStatus);
            Button importButton = UiTheme.MakeButton("Load log XML...", Card, TextColor);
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
            foreach (TimeRangeOption option in TimeRanges.All)
                timeRange.Items.Add(option.Name);
            timeRange.SelectedIndexChanged += delegate {
                if (suppressRangeChange || timeRange.SelectedIndex < 0) return;
                StartScan();
            };
            filterRow.Controls.Add(timeRange);
            importButton.BringToFront();
            rangeLabel.BringToFront();
            timeRange.BringToFront();

            page.Controls.Add(BuildEventToolsRow(), 0, 3);

            categories = new FlowLayoutPanel {
                Dock = DockStyle.Fill, BackColor = Bg, WrapContents = true,
                AutoScroll = false, Padding = new Padding(0, 4, 0, 4)
            };
            page.Controls.Add(categories, 0, 4);
            foreach (string category in Categories)
            {
                Button button = UiTheme.MakeButton(category, Card, Muted);
                button.Font = UiTheme.CategoryFont;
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
            page.Controls.Add(body, 0, 5);
            Panel listPanel = new Panel {
                Dock = DockStyle.Fill, BackColor = Surface, Padding = new Padding(10),
                BorderStyle = BorderStyle.FixedSingle
            };
            body.Panel1.Controls.Add(listPanel);
            Panel listHeading = new Panel { Dock = DockStyle.Top, Height = 34, BackColor = Surface };
            listPanel.Controls.Add(listHeading);
            listHeadingLabel = new Label {
                Text = "RECENT INCIDENTS", Dock = DockStyle.Left, Width = 230, ForeColor = TextColor,
                BackColor = Surface, TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI Semibold", 9F), AutoEllipsis = true
            };
            listHeading.Controls.Add(listHeadingLabel);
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
            UiTheme.EnableDarkTheme(incidentList);
            incidentList.Resize += delegate { LayoutIncidentTiles(); };
            listPanel.Controls.Add(incidentList);
            incidentList.BringToFront();
            BuildDiagnosisPane(body.Panel2);
            UpdateCategoryButtons();
            return page;
        }

        // Search, search mode, broad-scan toggle and routine/filtered list toggle.
        // A 5-column toolbar keeps uniform control heights and spacing: the label
        // and buttons size to their text (never clipped), the search box absorbs
        // the remaining width, and the right edge lines up with the list below.
        Control BuildEventToolsRow()
        {
            const int controlHeight = 28;
            TableLayoutPanel row = new TableLayoutPanel {
                Dock = DockStyle.Fill, BackColor = Bg, ColumnCount = 5, RowCount = 1,
                Margin = Padding.Empty, Padding = new Padding(0, 4, 0, 4)
            };
            row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            Label searchLabel = new Label {
                Text = "SEARCH", AutoSize = true, ForeColor = Muted, BackColor = Bg,
                Font = new Font("Segoe UI Semibold", 7.5F), Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 0, 8, 0)
            };
            row.Controls.Add(searchLabel, 0, 0);

            searchBox = new TextBox {
                AutoSize = false, Height = controlHeight, BackColor = Card, ForeColor = TextColor,
                BorderStyle = BorderStyle.FixedSingle, Font = UiTheme.BodyFont,
                Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(0, 0, 8, 0)
            };
            searchBox.HandleCreated += delegate {
                try { SendMessage(searchBox.Handle, EmSetCueBanner, new IntPtr(1), "Search events..."); }
                catch { }
            };
            searchBox.TextChanged += delegate {
                searchQuery = searchBox.Text ?? "";
                OnFilterChanged();
            };
            row.Controls.Add(searchBox, 1, 0);

            int modeWidth = Math.Max(
                TextRenderer.MeasureText("Words", UiTheme.BodyFont).Width,
                TextRenderer.MeasureText("Substring", UiTheme.BodyFont).Width) + 40;
            searchModeBox = new ComboBox {
                DropDownStyle = ComboBoxStyle.DropDownList, Width = Math.Max(108, modeWidth),
                BackColor = Card, ForeColor = TextColor, FlatStyle = FlatStyle.Flat,
                Font = UiTheme.BodyFont, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 8, 0)
            };
            UiTheme.EnableDarkTheme(searchModeBox);
            searchModeBox.Items.Add("Words");
            searchModeBox.Items.Add("Substring");
            searchModeBox.SelectedIndex = 0;
            searchModeBox.SelectedIndexChanged += delegate {
                searchMode = searchModeBox.SelectedIndex == 1 ? EventSearchMode.Substring : EventSearchMode.Words;
                if (searchQuery.Trim().Length > 0) OnFilterChanged();
            };
            row.Controls.Add(searchModeBox, 2, 0);

            int toggleWidth = Math.Max(108,
                TextRenderer.MeasureText("Broad scan", UiTheme.ToolFont).Width + 28);
            broadScanCheck = new CheckBox {
                Text = "Broad scan", Appearance = Appearance.Button, AutoSize = true,
                MinimumSize = new Size(toggleWidth, controlHeight),
                FlatStyle = FlatStyle.Flat, BackColor = Card, ForeColor = Muted,
                TextAlign = ContentAlignment.MiddleCenter, Font = UiTheme.ToolFont,
                Cursor = Cursors.Hand, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 8, 0)
            };
            broadScanCheck.FlatAppearance.BorderColor = Stroke;
            broadScanCheck.FlatAppearance.MouseOverBackColor = UiTheme.ButtonHover;
            broadScanCheck.FlatAppearance.MouseDownBackColor = UiTheme.ButtonPressed;
            broadScanCheck.CheckedChanged += delegate {
                broadScan = broadScanCheck.Checked;
                UpdateBroadScanLook();
                if (suppressBroadChange) return;
                settings.BroadScan = broadScan;
                StartScan();
            };
            row.Controls.Add(broadScanCheck, 3, 0);
            UpdateBroadScanLook();

            routineButton = UiTheme.MakeButton("\u25B8 Routine/filtered  0", Card, Muted);
            routineButton.AutoSize = true;
            routineButton.MinimumSize = new Size(0, controlHeight);
            routineButton.Padding = new Padding(12, 0, 12, 0);
            routineButton.TextAlign = ContentAlignment.MiddleCenter;
            routineButton.Anchor = AnchorStyles.Left;
            routineButton.Margin = Padding.Empty;
            routineButton.Click += delegate { ToggleRoutine(); };
            row.Controls.Add(routineButton, 4, 0);
            UpdateRoutineButton();

            hints = new ToolTip();
            hints.SetToolTip(searchBox, "Filter the event list in-app. Words matches every term as a whole word; Substring matches the query as a phrase.");
            hints.SetToolTip(searchModeBox, "Words: all terms must match as whole words. Substring: the exact query text must appear.");
            hints.SetToolTip(broadScanCheck, "Also read System/Application Critical/Error/Warning events and optional diagnostic channels. Slower; coverage is accounted explicitly.");
            hints.SetToolTip(routineButton, "Show or hide routine/non-diagnostic events hidden by the routine filter, with the reason for each.");
            return row;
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

        void UpdateBroadScanLook()
        {
            if (broadScanCheck == null) return;
            broadScanCheck.BackColor = broadScanCheck.Checked ? Accent : Card;
            broadScanCheck.ForeColor = broadScanCheck.Checked ? UiTheme.SelectedText : Muted;
        }

        void UpdateRoutineButton()
        {
            if (routineButton == null) return;
            int count = routineEvents == null ? 0 : routineEvents.Count;
            routineButton.Text = (showRoutine ? "\u25BE " : "\u25B8 ") + "Routine/filtered  " +
                count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            routineButton.BackColor = showRoutine ? Accent : Card;
            routineButton.ForeColor = showRoutine ? UiTheme.SelectedText : Muted;
            if (listHeadingLabel != null)
                listHeadingLabel.Text = showRoutine ? "ROUTINE / FILTERED EVENTS" : "RECENT INCIDENTS";
        }

        void ToggleRoutine()
        {
            showRoutine = !showRoutine;
            OnFilterChanged();
        }

        void OnFilterChanged()
        {
            selectedGroup = null;
            ClearDiagnosis();
            UpdateRoutineButton();
            PopulateIncidents();
            UpdateMetrics();
        }

        void StartScan()
        {
            if (timeRange == null) return;
            TimeRangeOption range = TimeRanges.At(timeRange.SelectedIndex);
            bool useBroad = broadScan;
            int request = ++scanRequest;
            CancelActiveScan();
            ScanJob job = new ScanJob();
            activeScan = job;
            scanning = true;
            scanButton.Enabled = true;
            scanButton.Text = "\u2715   Cancel scan";
            scanStatus.Text = useBroad
                ? "Broad scanning Windows System, Application and optional diagnostic channels\u2026"
                : "Scanning Windows System and Application logs\u2026";
            Task.Run(delegate
            {
                string note = "";
                EventScanResult scanResult = null;
                List<DiagnosticEvent> dumps = null;
                string failure = null;
                Func<bool> isCancelled = delegate { return job.Cancelled; };
                try { scanResult = Scanner.ReadEventsDetailed(range.Minutes, useBroad, isCancelled, out note); }
                catch (Exception ex) { failure = ex.Message; }
                if (scanResult != null && !job.Cancelled)
                {
                    scanResult.Coverage.RequestedRange = "last " + range.Name;
                    string dumpNote = "";
                    try
                    {
                        dumps = DumpProbe.CollectEvents(scanResult.Events, isCancelled, out dumpNote);
                    }
                    catch
                    {
                        // Dump findings are optional and must not discard event results.
                        dumps = null;
                        dumpNote = "";
                    }
                    if (dumps != null && !job.Cancelled)
                    {
                        Scanner.RecordDumpProbe(scanResult.Coverage, dumps.Count, dumpNote);
                        scanResult.Events.AddRange(dumps);
                        string combined = note ?? "";
                        if (!string.IsNullOrEmpty(dumpNote))
                            combined = combined.Length == 0 ? dumpNote : combined + " " + dumpNote;
                        scanResult.Note = combined;
                    }
                }
                SafeInvoke(delegate
                {
                    if (request != scanRequest || job.Cancelled) return;
                    if (activeScan == job) activeScan = null;
                    scanning = false;
                    scanButton.Text = "\u27F3   Run diagnostics";
                    if (scanResult == null)
                    {
                        scanStatus.Text = "Could not read the Windows event logs.";
                        MessageBox.Show(this, failure, "Event log scan failed",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    scanResult.Events.Sort(delegate(DiagnosticEvent a, DiagnosticEvent b) {
                        int byTime = EventFacts.LocalTime(b).CompareTo(EventFacts.LocalTime(a));
                        if (byTime != 0) return byTime;
                        return b.RecordId.CompareTo(a.RecordId);
                    });
                    ShowEvents(scanResult, range.Name);
                });
            });
        }

        void CancelScan()
        {
            scanRequest++;
            CancelActiveScan();
            scanning = false;
            scanButton.Text = "\u27F3   Run diagnostics";
            scanStatus.Text = "Scan cancelled.";
        }

        void CancelActiveScan()
        {
            if (activeScan == null) return;
            activeScan.Cancelled = true;
            activeScan = null;
        }

        void SafeInvoke(MethodInvoker action)
        {
            if (IsDisposed || Disposing || !IsHandleCreated || action == null) return;
            try { BeginInvoke(action); }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }

        void ShowEvents(EventScanResult result, string range)
        {
            if (result == null) return;
            events = result.Events ?? new List<DiagnosticEvent>();
            routineEvents = result.Filtered ?? new List<DiagnosticEvent>();
            scanCoverage = result.Coverage ?? new ScanCoverage();
            scanNote = result.Note ?? "";
            scanRange = range ?? "";
            selectedGroup = null;
            incidentResult = IncidentBuilder.Build(events);
            selectedOccurrences.Clear();
            ClearDiagnosis();
            UpdateCategoryButtons();
            UpdateRoutineButton();
            PopulateIncidents();
            UpdateMetrics();
            if (activePage == "report") RefreshReport();
        }

        void ApplyFilter(string category, bool errors)
        {
            activeCategory = category;
            errorOnly = errors;
            OnFilterChanged();
        }

        // Appends the in-app search predicate shared by the normal and routine views.
        IEnumerable<DiagnosticEvent> ApplySearch(IEnumerable<DiagnosticEvent> query)
        {
            string trimmed = (searchQuery ?? "").Trim();
            if (trimmed.Length == 0) return query;
            return query.Where(item => EventSearch.Matches(item, trimmed, searchMode));
        }

        List<DiagnosticEvent> FilteredEvents()
        {
            IEnumerable<DiagnosticEvent> query = events ?? new List<DiagnosticEvent>();
            if (activeCategory != "All Events")
                query = query.Where(item => item.Category == activeCategory);
            if (errorOnly)
                query = query.Where(item => Scanner.IsErrorLevel(item.Level) || item.BugCheck != 0);
            query = ApplySearch(query);
            return query.ToList();
        }

        List<DiagnosticEvent> FilteredRoutineEvents()
        {
            IEnumerable<DiagnosticEvent> query = routineEvents ?? new List<DiagnosticEvent>();
            if (activeCategory != "All Events")
                query = query.Where(item => item.Category == activeCategory);
            if (errorOnly)
                query = query.Where(item => Scanner.IsErrorLevel(item.Level) || item.BugCheck != 0);
            query = ApplySearch(query);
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
                item.Value.ForeColor = selected ? UiTheme.SelectedText : TextColor;
            }
        }

        void PopulateIncidents()
        {
            if (incidentList == null) return;
            incidentList.SuspendLayout();
            incidentList.Controls.Clear();
            incidentTiles.Clear();
            List<DiagnosticEvent> chosen = showRoutine ? FilteredRoutineEvents() : FilteredEvents();
            visibleGroups = Scanner.Group(chosen);
            if (selectedGroup != null && !visibleGroups.Any(g =>
                Object.ReferenceEquals(g.Latest, selectedGroup.Latest)))
                selectedGroup = null;

            int width = Math.Max(300, incidentList.ClientSize.Width - 30);
            bool hasSearch = (searchQuery ?? "").Trim().Length > 0;
            if (visibleGroups.Count == 0)
            {
                string emptyText;
                if (showRoutine)
                {
                    emptyText = "No routine/non-diagnostic events match this view.\r\n" +
                        (routineEvents.Count == 0
                            ? "Nothing was hidden by the routine filter in this scan."
                            : "Try clearing the search text, the search mode, or the category filter.");
                }
                else if (hasSearch)
                {
                    emptyText = "No diagnostic events match \"" + searchQuery.Trim() + "\".\r\n" +
                        "Try different words, switch to Substring, or clear the search box.";
                }
                else
                {
                    emptyText = "No matching events were found in this window.\r\n" +
                        "Try a wider time range or a different category.";
                }
                Label empty = new Label {
                    Text = emptyText, Width = width, Height = 84, UseMnemonic = false, ForeColor = Muted, BackColor = Surface,
                    TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(6, 12, 6, 6)
                };
                incidentList.Controls.Add(empty);
            }
            foreach (EventGroup group in visibleGroups)
            {
                DiagnosticEvent e = group.Latest;
                bool selected = selectedGroup != null &&
                    Object.ReferenceEquals(group.Latest, selectedGroup.Latest);
                Color tileBack = selected ? UiTheme.SelectedBg : Card;
                int tileHeight = showRoutine ? 102 : 78;
                Panel tile = new Panel {
                    Width = width, Height = tileHeight, BackColor = tileBack,
                    Margin = new Padding(1, 3, 5, 3), Cursor = Cursors.Hand
                };
                tile.Paint += delegate(object sender, PaintEventArgs args) {
                    bool isSelected = selectedGroup != null &&
                        Object.ReferenceEquals(e, selectedGroup.Latest);
                    using (Pen pen = new Pen(isSelected ? Accent : Stroke))
                        args.Graphics.DrawRectangle(pen, 0, 0, tile.Width - 1, tile.Height - 1);
                };
                Panel stripe = new Panel {
                    Dock = DockStyle.Left, Width = 3,
                    BackColor = showRoutine ? Amber : UiTheme.SeverityColor(EventSeverity.Effective(e))
                };
                tile.Controls.Add(stripe);
                string date = EventFacts.LocalTime(e) == DateTime.MinValue ? "date unavailable" :
                    Guidance.FormatDate(EventFacts.LocalTime(e), false);
                Label title = new Label {
                    Text = e.Title + " - " + date, Location = new Point(15, 10), Size = new Size(width - 30, 23),
                    ForeColor = TextColor, BackColor = tileBack, Font = new Font("Segoe UI Semibold", 9.5F),
                    AutoEllipsis = true, UseMnemonic = false, Cursor = Cursors.Hand, Tag = "title"
                };
                tile.Controls.Add(title);
                Label detail = new Label {
                    Text = e.Provider + "  \u00B7  " + (e.Log == "Dump" ? "Crash dump" : "Event " + e.Id) +
                        "  \u00B7  " + group.Events.Count +
                        (showRoutine ? " filtered occurrence(s)" : " occurrence(s)"),
                    Location = new Point(15, 39), Size = new Size(width - 30, 21),
                    ForeColor = Muted, BackColor = tileBack, Font = new Font("Segoe UI", 8.3F),
                    AutoEllipsis = true, UseMnemonic = false, Cursor = Cursors.Hand, Tag = "detail"
                };
                tile.Controls.Add(detail);
                if (showRoutine)
                {
                    string code = string.IsNullOrEmpty(e.RoutineReasonCode) ? "filtered" : e.RoutineReasonCode;
                    Label reason = new Label {
                        Text = "Hidden by routine filter [" + code + "]: " + (e.RoutineReason ?? ""),
                        Location = new Point(15, 62), Size = new Size(width - 30, 34),
                        ForeColor = Amber, BackColor = tileBack, Font = new Font("Segoe UI", 8F),
                        AutoEllipsis = true, UseMnemonic = false, Cursor = Cursors.Hand, Tag = "reason"
                    };
                    tile.Controls.Add(reason);
                    if (hints != null) hints.SetToolTip(reason, reason.Text);
                }
                BindIncidentClick(tile, group);
                incidentList.Controls.Add(tile);
                incidentTiles[e] = tile;
            }
            LayoutIncidentTiles();
            if (showRoutine)
            {
                categoryCount.Text = activeCategory == "All Events"
                    ? visibleGroups.Count + " types \u00B7 " + chosen.Count + " filtered"
                    : chosen.Count + " filtered";
            }
            else
            {
                categoryCount.Text = activeCategory == "All Events"
                    ? visibleGroups.Count + " types \u00B7 " + chosen.Count + " events"
                    : chosen.Count + " found";
            }
            string status;
            if (showRoutine)
                status = "Routine/filtered view  /  " + chosen.Count + " hidden event(s) with reasons";
            else if (errorOnly)
                status = "Error-level events  /  " + chosen.Count + " matching event(s)";
            else
                status = activeCategory + "  /  " + chosen.Count + " matching event(s)  /  Newest first";
            if (hasSearch)
                status += "  /  Search: \"" + searchQuery.Trim() + "\" (" +
                    (searchMode == EventSearchMode.Substring ? "substring" : "words") + ")";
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
                    string tag = Convert.ToString(child.Tag);
                    if (tag == "title" || tag == "detail" || tag == "reason")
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
            metricValues["window"].Text = TimeRanges.At(timeRange.SelectedIndex).Name.ToUpperInvariant();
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
            CancelActiveScan();
            int request = ++scanRequest;
            scanning = false;
            scanButton.Enabled = true;
            scanButton.Text = "\u27F3   Run diagnostics";
            scanStatus.Text = "Reading " + Path.GetFileName(path) + "\u2026";
            Task.Run(delegate
            {
                EventScanResult loaded = null;
                string note = "";
                try { loaded = EventLogImporter.ReadFileDetailed(path, out note); }
                catch (Exception ex) { note = ex.Message; loaded = null; }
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
                    if (loaded.Events.Count == 0)
                    {
                        scanStatus.Text = note;
                        MessageBox.Show(this, string.IsNullOrEmpty(note)
                            ? "No diagnostic events were found in the selected file." : note,
                            "Event log import", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                    loaded.Events.Sort(delegate(DiagnosticEvent a, DiagnosticEvent b) {
                        int byTime = EventFacts.LocalTime(b).CompareTo(EventFacts.LocalTime(a));
                        if (byTime != 0) return byTime;
                        return b.RecordId.CompareTo(a.RecordId);
                    });
                    ShowEvents(loaded, "imported from " + Path.GetFileName(path));
                });
            });
        }
    }
}
