using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace NiasDiagnostic
{
    public sealed partial class MainForm
    {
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
            AddDiagnosisHeader("EVENT DETAILS  \u2022  LOG FIELDS");
            diagnosisDetails = AddDiagnosisText("Select an event to see the log source and raw event fields.", 8.5F, Muted);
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
                Font = UiTheme.SmallSemiboldFont, Margin = new Padding(0, 12, 0, 5)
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
            diagnosisDetails.Text = DiagnosisText.FormatEventDetails(e);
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

        void CopyDiagnosis()
        {
            if (selectedGroup == null) return;
            if (TrySetClipboard(DiagnosisText.BuildClipboard(selectedGroup)))
                scanStatus.Text = "Diagnosis and event details copied.";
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
