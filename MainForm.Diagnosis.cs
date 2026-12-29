using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace NiasDiagnostic
{
    public sealed partial class MainForm
    {
        int selectedOccurrenceIndex = -1;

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
            UiTheme.EnableDarkTheme(diagnosisScroll);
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
            occurrenceSelect = new ComboBox {
                DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Card, ForeColor = TextColor,
                FlatStyle = FlatStyle.Flat, Visible = false, Font = new Font("Segoe UI", 8.5F),
                Margin = new Padding(0, 0, 0, 6), Width = DiagnosisTextWidth()
            };
            UiTheme.EnableDarkTheme(occurrenceSelect);
            occurrenceSelect.SelectedIndexChanged += delegate {
                if (!suppressOccurrenceChange) ShowOccurrence(occurrenceSelect.SelectedIndex, false);
            };
            diagnosisContent.Controls.Add(occurrenceSelect);

            AddDiagnosisHeader("CRASH INCIDENT TIMELINE");
            diagnosisTimeline = AddDiagnosisText(
                "Select an event to see the reconstructed crash incident timeline, confidence basis and limits.", 8.6F, TextColor);
            AddDiagnosisHeader("COVERAGE & ROUTINE FILTER");
            diagnosisCoverage = AddDiagnosisText(
                "Run diagnostics to see scan coverage, truncation, access issues and routine-filter accounting.", 8.4F, Muted);
            AddDiagnosisHeader("EVENT DETAILS  \u2022  LOG FIELDS");
            diagnosisDetails = AddDiagnosisText("Select an event to see the log source, provenance, system fields and raw event XML.", 8.5F, Muted);
            diagnosisSearchRow = new FlowLayoutPanel {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight, BackColor = Surface,
                Margin = new Padding(0, 2, 0, 6), Padding = Padding.Empty, Visible = false
            };
            diagnosisContent.Controls.Add(diagnosisSearchRow);
            searchDriverButton = MakeDiagnosisSearchButton("Search driver name \u2197");
            searchDriverButton.Click += delegate {
                SearchOnline(Convert.ToString(searchDriverButton.Tag), " driver");
            };
            searchDriverButton.MouseWheel += DiagnosisMouseWheel;
            diagnosisSearchRow.Controls.Add(searchDriverButton);
            searchFailureButton = MakeDiagnosisSearchButton("Search failure driver \u2197");
            searchFailureButton.Click += delegate {
                SearchOnline(Convert.ToString(searchFailureButton.Tag), " driver");
            };
            searchFailureButton.MouseWheel += DiagnosisMouseWheel;
            diagnosisSearchRow.Controls.Add(searchFailureButton);
            AddDiagnosisHeader("LIKELY CAUSE");
            diagnosisCause = AddDiagnosisText("Choose an incident to see its likely cause.", 9.5F, Muted);
            AddDiagnosisHeader("RECOMMENDED FIXES  \u2022  STEP BY STEP");
            diagnosisFixes = AddDiagnosisText("Select an event to see practical next steps.", 9.5F, TextColor);
            AddDiagnosisHeader("WHEN IT HAPPENED");
            diagnosisDates = AddDiagnosisText("Select an event to see its date and time.", 9F, TextColor);
            copyGuideButton = UiTheme.MakeButton("Copy guide & event details", Card, TextColor);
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
            Button button = UiTheme.MakeButton(text, Card, TextColor);
            button.AutoSize = true;
            button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            button.MinimumSize = new Size(0, 30);
            button.Margin = new Padding(0, 0, 7, 0);
            button.Padding = new Padding(6, 0, 6, 0);
            button.Font = UiTheme.SmallSemiboldFont;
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
                UseMnemonic = false, Font = UiTheme.SmallSemiboldFont, Margin = new Padding(0, 12, 0, 5)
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
            UiTheme.EnableDarkTheme(box);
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
            if (occurrenceSelect != null)
            {
                occurrenceSelect.Width = width;
                occurrenceSelect.DropDownWidth = Math.Max(width, 580);
            }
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

        string OccurrenceItemText(int index)
        {
            if (index < 0 || index >= selectedOccurrences.Count) return "";
            DiagnosticEvent item = selectedOccurrences[index];
            DateTime local = EventFacts.LocalTime(item);
            DateTime utc = EventFacts.UtcTime(item);
            string text = "Occurrence " + (index + 1).ToString(CultureInfo.InvariantCulture) + " of " +
                selectedOccurrences.Count.ToString(CultureInfo.InvariantCulture) + "  \u00B7  " +
                (local == DateTime.MinValue ? "time unavailable" : Guidance.FormatDate(local, true));
            if (utc != DateTime.MinValue)
                text += "  \u00B7  " + utc.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + " UTC";
            if (item.RecordId > 0)
                text += "  \u00B7  record " + item.RecordId.ToString(CultureInfo.InvariantCulture);
            return text;
        }

        void SelectGroup(EventGroup group)
        {
            if (group == null) return;
            selectedGroup = group;
            UpdateIncidentSelection();
            selectedOccurrences = group.Events.OrderByDescending(item => EventFacts.LocalTime(item))
                .ThenByDescending(item => item.RecordId).ToList();
            suppressOccurrenceChange = true;
            occurrenceSelect.Items.Clear();
            for (int i = 0; i < selectedOccurrences.Count; i++)
                occurrenceSelect.Items.Add(OccurrenceItemText(i));
            occurrenceSelect.Visible = selectedOccurrences.Count > 0;
            if (selectedOccurrences.Count > 0) occurrenceSelect.SelectedIndex = 0;
            suppressOccurrenceChange = false;
            selectedOccurrenceIndex = -1;
            if (selectedOccurrences.Count > 0) ShowOccurrence(0, false);
            else ClearDiagnosis();
            copyGuideButton.Enabled = selectedOccurrences.Count > 0;
            LayoutDiagnosisText();
            diagnosisScroll.AutoScrollPosition = new Point(0, 0);
            Panel tile;
            DiagnosticEvent latest = group.Latest;
            if (latest != null && incidentTiles.TryGetValue(latest, out tile))
                incidentList.ScrollControlIntoView(tile);
        }

        void ShowOccurrence(int index, bool resetScroll)
        {
            if (selectedGroup == null || index < 0 || index >= selectedOccurrences.Count) return;
            DiagnosticEvent e = selectedOccurrences[index];
            selectedOccurrenceIndex = index;
            diagnosisTitle.Text = (e.IsRoutine ? "[Routine] " : "") + e.Title;
            string cause, fixes;
            Guidance.Explain(e, out cause, out fixes);
            diagnosisCause.Text = cause;
            diagnosisFixes.Text = fixes;
            diagnosisDates.Text = BuildWhenText(e);
            diagnosisDetails.Text = DiagnosisText.FormatEventDetails(e);
            UpdateDriverButtons(e);
            Incident incident = IncidentBuilder.FindForEvent(incidentResult, e);
            diagnosisTimeline.Text = incident != null
                ? IncidentBuilder.BuildPaneTimeline(incident, e)
                : BuildNoIncidentText(e);
            diagnosisCoverage.Text = BuildCoveragePaneText(e);
            LayoutDiagnosisText();
            if (resetScroll && diagnosisScroll != null) diagnosisScroll.AutoScrollPosition = new Point(0, 0);
        }

        string BuildWhenText(DiagnosticEvent e)
        {
            StringBuilder sb = new StringBuilder();
            DateTime local = EventFacts.LocalTime(e);
            DateTime utc = EventFacts.UtcTime(e);
            sb.AppendLine("Selected occurrence: " + (local == DateTime.MinValue
                ? "time unavailable"
                : local.ToString("dddd, MMMM d, yyyy 'at' h:mm:ss tt", CultureInfo.InvariantCulture) + " local"));
            sb.AppendLine("UTC: " + EventFacts.FormatUtc(utc) +
                (e.RecordId > 0 ? "  \u00B7  Record ID " + e.RecordId.ToString(CultureInfo.InvariantCulture) : "") +
                (string.IsNullOrEmpty(e.Source) ? "" : "  \u00B7  " + e.Source));
            if (selectedOccurrences.Count > 1)
            {
                sb.AppendLine("All occurrences (" + selectedOccurrences.Count.ToString(CultureInfo.InvariantCulture) + "), newest first:");
                for (int i = 0; i < selectedOccurrences.Count; i++)
                {
                    DiagnosticEvent item = selectedOccurrences[i];
                    DateTime itemUtc = EventFacts.UtcTime(item);
                    sb.AppendLine((i == selectedOccurrenceIndex ? "\u25B8 " : "  ") +
                        Guidance.FormatDate(item.Time, true) +
                        (itemUtc == DateTime.MinValue ? "" : "  (" + EventFacts.FormatUtc(itemUtc) + ")") +
                        (item.RecordId > 0 ? "  [record " + item.RecordId.ToString(CultureInfo.InvariantCulture) + "]" : ""));
                }
            }
            return sb.ToString().TrimEnd();
        }

        void UpdateDriverButtons(DiagnosticEvent e)
        {
            string driverName = EventLogImporter.FindField(e.Details, "Failed service/driver");
            if (driverName.Length == 0)
                driverName = EventLogImporter.FindField(e.Details, "Failed service");
            if (driverName.Length == 0)
                driverName = EventLogImporter.FindField(e.Details, "Failed driver");
            if (driverName.Length == 0)
                driverName = EventLogImporter.FindField(e.Details, "Affected service");
            if (driverName.Length == 0)
                driverName = EventLogImporter.FindField(e.Details, "Driver Name");
            if (driverName.Length == 0)
                driverName = EventLogImporter.FindField(e.Details, "Driver");
            string failureName = EventLogImporter.FindField(e.Details, "Failed dependency service");
            if (failureName.Length == 0)
                failureName = EventLogImporter.FindField(e.Details, "Failure Name");
            bool hasDriver = driverName.Length > 0;
            bool hasFailure = failureName.Length > 0;
            searchDriverButton.Tag = driverName;
            searchDriverButton.Visible = hasDriver;
            searchFailureButton.Tag = failureName;
            searchFailureButton.Visible = hasFailure;
            diagnosisSearchRow.Visible = hasDriver || hasFailure;
        }

        string BuildNoIncidentText(DiagnosticEvent e)
        {
            StringBuilder sb = new StringBuilder();
            if (e != null && e.IsRoutine)
            {
                sb.AppendLine("Routine / non-diagnostic event hidden by the routine filter: [" +
                    (string.IsNullOrEmpty(e.RoutineReasonCode) ? "filtered" : e.RoutineReasonCode) + "]");
                sb.AppendLine(string.IsNullOrEmpty(e.RoutineReason)
                    ? "No reason text was recorded."
                    : e.RoutineReason);
                sb.AppendLine("This event is not used as crash evidence or in a reconstructed incident timeline. " +
                    "Use Routine/filtered on the Events page to show or hide the hidden-event list.");
                return sb.ToString().TrimEnd();
            }
            sb.Append("No reconstructed crash/restart incident includes this event. It is listed under Findings only.");
            if (incidentResult != null && !string.IsNullOrEmpty(incidentResult.UnassignedStatement))
                sb.Append("\r\n" + incidentResult.UnassignedStatement);
            if (e == null || EventFacts.LocalTime(e) == DateTime.MinValue)
                sb.Append("\r\nThis event has no usable timestamp and cannot be placed on a timeline.");
            return sb.ToString();
        }

        string BuildCoveragePaneText(DiagnosticEvent e)
        {
            StringBuilder sb = new StringBuilder();
            if (scanCoverage != null && !string.IsNullOrEmpty(scanCoverage.Source))
                sb.AppendLine(scanCoverage.FormatSummary());
            else
                sb.AppendLine("Coverage: no scan or import has completed yet.");
            if (routineEvents != null && routineEvents.Count > 0)
                sb.AppendLine("Routine/filtered list: " + routineEvents.Count.ToString(CultureInfo.InvariantCulture) +
                    " non-diagnostic event(s) are hidden from Findings; toggle Routine/filtered on the Events page to inspect them with reason codes.");
            else
                sb.AppendLine("Routine/filtered list: no routine/non-diagnostic events were hidden in this scan.");
            if (e != null && e.IsRoutine)
                sb.AppendLine("Selected event is filtered: [" +
                    (string.IsNullOrEmpty(e.RoutineReasonCode) ? "filtered" : e.RoutineReasonCode) + "] " +
                    (e.RoutineReason ?? ""));
            if (incidentResult != null && !string.IsNullOrEmpty(incidentResult.NoAnchorStatement))
                sb.AppendLine(incidentResult.NoAnchorStatement);
            return sb.ToString().TrimEnd();
        }

        void UpdateIncidentSelection()
        {
            foreach (KeyValuePair<DiagnosticEvent, Panel> item in incidentTiles)
            {
                bool selected = selectedGroup != null &&
                    Object.ReferenceEquals(item.Key, selectedGroup.Latest);
                Color background = selected ? UiTheme.SelectedBg : Card;
                item.Value.BackColor = background;
                foreach (Control child in item.Value.Controls)
                    if (child is Label) child.BackColor = background;
                item.Value.Invalidate();
            }
        }

        void ClearDiagnosis()
        {
            if (diagnosisTitle == null) return;
            selectedOccurrences.Clear();
            selectedOccurrenceIndex = -1;
            if (occurrenceSelect != null)
            {
                suppressOccurrenceChange = true;
                occurrenceSelect.Items.Clear();
                occurrenceSelect.Visible = false;
                suppressOccurrenceChange = false;
            }
            diagnosisTitle.Text = "Select an incident";
            if (diagnosisTimeline != null)
                diagnosisTimeline.Text = "Select an event to see the reconstructed crash incident timeline, confidence basis and limits.";
            if (diagnosisCoverage != null)
                diagnosisCoverage.Text = BuildCoveragePaneText(null);
            diagnosisCause.Text = "Choose an incident to see its likely cause.";
            diagnosisFixes.Text = "Select an event to see practical next steps.";
            diagnosisDates.Text = "Select an event to see its date and time.";
            diagnosisDetails.Text = "Select an event to see the log source, provenance, system fields and raw event XML.";
            if (diagnosisSearchRow != null)
            {
                searchDriverButton.Tag = "";
                searchFailureButton.Tag = "";
                diagnosisSearchRow.Visible = false;
            }
            copyGuideButton.Enabled = false;
            LayoutDiagnosisText();
        }

        void CopyDiagnosis()
        {
            if (selectedGroup == null) return;
            DiagnosticEvent e = selectedOccurrenceIndex >= 0 && selectedOccurrenceIndex < selectedOccurrences.Count
                ? selectedOccurrences[selectedOccurrenceIndex]
                : selectedGroup.Latest;
            Incident incident = IncidentBuilder.FindForEvent(incidentResult, e);
            if (TrySetClipboard(DiagnosisText.BuildClipboard(selectedGroup, e, incident, BuildCoveragePaneText(e))))
                scanStatus.Text = "Diagnosis, incident timeline, coverage and event details copied.";
            else
                scanStatus.Text = "The clipboard is busy. Try copying again.";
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
    }
}
