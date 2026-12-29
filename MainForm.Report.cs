using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace NiasDiagnostic
{
    public sealed partial class MainForm
    {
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
            UiTheme.EnableDarkTheme(reportPreview);
            page.Controls.Add(reportPreview, 0, 2);
            return page;
        }

        void AddReportButton(Control parent, string text, Action action, bool primary)
        {
            Button button = UiTheme.MakeButton(text, primary ? Accent : Card,
                primary ? UiTheme.SelectedText : TextColor);
            Size measured = TextRenderer.MeasureText(text, button.Font);
            button.Width = Math.Max(110, measured.Width + 26);
            button.Height = 34;
            button.Margin = new Padding(0, 0, 7, 0);
            button.Click += delegate { action(); };
            parent.Controls.Add(button);
        }

        string ReportRange()
        {
            string range = string.IsNullOrEmpty(scanRange) ? TimeRanges.At(timeRange.SelectedIndex).Name : scanRange;
            if (range.StartsWith("imported", StringComparison.OrdinalIgnoreCase)) return range;
            return "last " + range;
        }

        string AppVersionText()
        {
            return typeof(MainForm).Assembly.GetName().Version.ToString(3);
        }

        ReportContext CurrentReportContext()
        {
            return new ReportContext {
                Coverage = scanCoverage,
                FilteredEvents = routineEvents,
                Source = scanCoverage == null ? "" : (scanCoverage.Source ?? ""),
                AppVersion = AppVersionText(),
                BroadScan = broadScan
            };
        }

        string BuildReportText()
        {
            return ReportBuilder.Build(events, systemInfo, ReportRange(), elevated, scanNote, CurrentReportContext());
        }

        string BuildReportJson()
        {
            return ReportBuilder.BuildJson(events, systemInfo, ReportRange(), elevated, scanNote, CurrentReportContext());
        }

        void RefreshReport()
        {
            if (reportPreview == null) return;
            reportPreview.Text = BuildReportText();
            int incidentCount = incidentResult == null || incidentResult.Incidents == null ? 0 : incidentResult.Incidents.Count;
            reportStatus.Text = "Report preview updated \u00B7 " + events.Count + " event(s) \u00B7 " +
                incidentCount + " incident(s) \u00B7 " + routineEvents.Count + " routine/filtered \u00B7 " +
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
            catch
            {
                // Best effort: the save dialog can still open if the default folder is unavailable.
            }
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
    }
}
