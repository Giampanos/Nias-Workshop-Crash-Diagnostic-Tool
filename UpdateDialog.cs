using System;
using System.Drawing;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace NiasDiagnostic
{
    // Small modal progress window used while a release is downloaded.
    internal sealed class UpdateProgressDialog : Form
    {
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        readonly string latestVersion;
        readonly ProgressBar progressBar;
        readonly Label statusLabel;
        readonly Button closeButton;
        bool finished;

        public bool Succeeded;
        public string DownloadedPath = "";
        public string Error = "";

        public UpdateProgressDialog(string latestVersion)
        {
            this.latestVersion = UpdateChecker.NormalizeVersion(latestVersion);
            Text = "Updating Nias Workshop Diagnostic Tool";
            BackColor = UiTheme.Surface;
            ForeColor = UiTheme.TextColor;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ControlBox = false;
            ClientSize = new Size(500, 196);
            UiTheme.EnableDarkTheme(this);

            Label title = new Label {
                Text = "Downloading version " + this.latestVersion,
                AutoSize = false, ForeColor = UiTheme.TextColor, BackColor = UiTheme.Surface,
                Font = new Font("Segoe UI Semibold", 12F), UseMnemonic = false,
                Bounds = new Rectangle(22, 20, 456, 28)
            };
            Controls.Add(title);

            statusLabel = new Label {
                Text = "Connecting to GitHub...",
                AutoSize = false, ForeColor = UiTheme.Muted, BackColor = UiTheme.Surface,
                Font = UiTheme.BodyFont, UseMnemonic = false,
                Bounds = new Rectangle(22, 54, 456, 40)
            };
            Controls.Add(statusLabel);

            progressBar = new ProgressBar {
                Minimum = 0, Maximum = 100, Value = 0,
                Style = ProgressBarStyle.Continuous,
                Bounds = new Rectangle(22, 104, 456, 18)
            };
            Controls.Add(progressBar);
            UiTheme.EnableDarkTheme(progressBar);

            closeButton = UiTheme.MakeButton("Close", UiTheme.Card, UiTheme.TextColor);
            closeButton.Bounds = new Rectangle(398, 142, 80, 32);
            closeButton.Visible = false;
            closeButton.Click += delegate { Close(); };
            Controls.Add(closeButton);

            FormClosing += delegate(object sender, FormClosingEventArgs e) {
                if (!finished) e.Cancel = true;
            };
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
                Color caption = UiTheme.Surface;
                Color text = UiTheme.TextColor;
                Color border = UiTheme.Stroke;
                int captionColor = caption.R | (caption.G << 8) | (caption.B << 16);
                int textColor = text.R | (text.G << 8) | (text.B << 16);
                int borderColor = border.R | (border.G << 8) | (border.B << 16);
                DwmSetWindowAttribute(Handle, 35, ref captionColor, sizeof(int));
                DwmSetWindowAttribute(Handle, 36, ref textColor, sizeof(int));
                DwmSetWindowAttribute(Handle, 34, ref borderColor, sizeof(int));
            }
            catch { }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Task.Run(delegate { RunDownload(); });
        }

        void RunDownload()
        {
            try
            {
                string path = UpdateInstaller.BuildDownloadPath(latestVersion);
                UpdateInstaller.Download(AboutInfo.LatestDownloadUrl, path,
                    delegate(int percent) { ReportProgress(percent); });
                string error = UpdateInstaller.Validate(path, latestVersion);
                if (!string.IsNullOrEmpty(error))
                {
                    Finish(false, error);
                    return;
                }
                DownloadedPath = path;
                Finish(true, "Update downloaded. Restarting...");
            }
            catch (WebException)
            {
                Finish(false, "Could not download the update. Check your internet connection and try again.");
            }
            catch
            {
                Finish(false, "Could not download the update. Try again later.");
            }
        }

        void ReportProgress(int percent)
        {
            Post(delegate {
                if (finished) return;
                if (percent > 0) progressBar.Value = Math.Max(0, Math.Min(100, percent));
                if (percent >= 100)
                    statusLabel.Text = "Verifying the downloaded file...";
                else
                    statusLabel.Text = "Downloading from GitHub... " + percent + "%";
            });
        }

        void Finish(bool success, string message)
        {
            Post(delegate {
                if (finished) return;
                finished = true;
                Succeeded = success;
                if (success)
                {
                    progressBar.Value = 100;
                    statusLabel.Text = message;
                    DialogResult = DialogResult.OK;
                    Close();
                    return;
                }

                Error = message;
                ControlBox = true;
                statusLabel.ForeColor = UiTheme.Amber;
                statusLabel.Text = message;
                progressBar.Visible = false;
                closeButton.Visible = true;
                closeButton.Focus();
            });
        }

        void Post(MethodInvoker action)
        {
            if (IsDisposed || Disposing || !IsHandleCreated || action == null) return;
            try { BeginInvoke(action); }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }
    }
}
