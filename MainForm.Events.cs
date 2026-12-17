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
                Padding = new Padding(10, 0, 8, 0), Margin = Padding.Empty
            };
            Label text = new Label {
                Text = "Standard user mode: crash dumps and MEMORY.DMP may be unreadable.",
                Dock = DockStyle.Fill, UseMnemonic = false, ForeColor = Amber, BackColor = banner.BackColor,
                TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true
            };
            banner.Controls.Add(text);
            Button button = UiTheme.MakeButton("Restart as administrator", Card, Amber);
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

            categories = new FlowLayoutPanel {
                Dock = DockStyle.Fill, BackColor = Bg, WrapContents = true,
                AutoScroll = false, Padding = new Padding(0, 4, 0, 4)
            };
            page.Controls.Add(categories, 0, 3);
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
            UiTheme.EnableDarkTheme(incidentList);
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

        void StartScan()
        {
            if (timeRange == null) return;
            TimeRangeOption range = TimeRanges.At(timeRange.SelectedIndex);
            int request = ++scanRequest;
            CancelActiveScan();
            ScanJob job = new ScanJob();
            activeScan = job;
            scanning = true;
            scanButton.Enabled = true;
            scanButton.Text = "\u2715   Cancel scan";
            scanStatus.Text = "Scanning Windows System and Application logs\u2026";
            Task.Run(delegate
            {
                string note = "";
                List<DiagnosticEvent> found = null;
                List<DiagnosticEvent> dumps = null;
                string failure = null;
                Func<bool> isCancelled = delegate { return job.Cancelled; };
                try { found = Scanner.ReadEvents(range.Minutes, isCancelled, out note); }
                catch (Exception ex) { failure = ex.Message; }
                if (found != null && !job.Cancelled)
                {
                    try
                    {
                        string dumpNote;
                        dumps = DumpProbe.CollectEvents(found, isCancelled, out dumpNote);
                        if (!string.IsNullOrEmpty(dumpNote))
                            note = string.IsNullOrEmpty(note) ? dumpNote : note + " " + dumpNote;
                    }
                    catch
                    {
                        // Dump findings are optional and must not discard event results.
                    }
                }
                SafeInvoke(delegate
                {
                    if (request != scanRequest || job.Cancelled) return;
                    if (activeScan == job) activeScan = null;
                    scanning = false;
                    scanButton.Text = "\u27F3   Run diagnostics";
                    if (found == null)
                    {
                        scanStatus.Text = "Could not read the Windows event logs.";
                        MessageBox.Show(this, failure, "Event log scan failed",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    if (dumps != null && dumps.Count > 0) found.AddRange(dumps);
                    found = found.OrderByDescending(item => item.Time).ToList();
                    ShowEvents(found, note, range.Name);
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
                query = query.Where(item => item.Category == activeCategory);
            if (errorOnly)
                query = query.Where(item => Scanner.IsErrorLevel(item.Level) || item.BugCheck != 0);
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
                Color tileBack = selected ? UiTheme.SelectedBg : Card;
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
                    Dock = DockStyle.Left, Width = 3, BackColor = UiTheme.SeverityColor(e.Level)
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
                    Text = e.Provider + "  \u00B7  " + (e.Log == "Dump" ? "Crash dump" : "Event " + e.Id) +
                        "  \u00B7  " + group.Events.Count + " occurrence(s)",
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
                ? visibleGroups.Count + " types \u00B7 " + chosen.Count + " events"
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
    }
}
