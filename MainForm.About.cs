using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Security.Cryptography.X509Certificates;
using System.Windows.Forms;

namespace NiasDiagnostic
{
    public sealed partial class MainForm
    {
        Panel BuildAboutPage()
        {
            Panel page = new Panel {
                BackColor = Bg, AutoScroll = true, Padding = Padding.Empty
            };
            UiTheme.EnableDarkTheme(page);

            Assembly assembly = typeof(MainForm).Assembly;
            Version assemblyVersion = assembly.GetName().Version ?? new Version(0, 0, 0, 0);
            string version = assemblyVersion.ToString(3);
            string fileVersion = assemblyVersion.ToString(4);
            string signing = AboutInfo.FormatSigning(AboutSigningSubject());

            Panel identity = new Panel { BackColor = Surface, BorderStyle = BorderStyle.FixedSingle };
            page.Controls.Add(identity);
            PictureBox logo = new PictureBox {
                BackColor = Surface, SizeMode = PictureBoxSizeMode.Zoom
            };
            try
            {
                using (Stream stream = typeof(MainForm).Assembly.GetManifestResourceStream(
                    "NiasDiagnostic.brand-logo.png"))
                {
                    if (stream != null)
                        using (Image image = Image.FromStream(stream))
                            logo.Image = new Bitmap(image);
                }
            }
            catch { }
            identity.Controls.Add(logo);
            Label brand = new Label {
                Text = "NIAS WORKSHOP", AutoSize = true, ForeColor = Accent, BackColor = Surface,
                Font = new Font("Segoe UI Semibold", 8.5F), UseMnemonic = false
            };
            Label appName = new Label {
                Text = AboutInfo.ProductName, AutoSize = false, ForeColor = TextColor, BackColor = Surface,
                Font = new Font("Segoe UI Semibold", 20F), UseMnemonic = false
            };
            Label versionLabel = new Label {
                Text = "Version " + version + "  \u2022  " + AboutInfo.LicenseName,
                AutoSize = false, ForeColor = Accent, BackColor = Surface,
                Font = new Font("Segoe UI Semibold", 9F), UseMnemonic = false
            };
            Label tagline = new Label {
                Text = "Portable, read-only Windows diagnostics with plain-language causes and fixes.",
                AutoSize = false, ForeColor = Muted, BackColor = Surface,
                Font = UiTheme.BodyFont, UseMnemonic = false
            };
            identity.Controls.Add(brand);
            identity.Controls.Add(appName);
            identity.Controls.Add(versionLabel);
            identity.Controls.Add(tagline);

            Panel details = new Panel { BackColor = Surface, BorderStyle = BorderStyle.FixedSingle };
            page.Controls.Add(details);
            Label detailsTitle = new Label {
                Text = "APPLICATION DETAILS", AutoSize = true, ForeColor = Accent, BackColor = Surface,
                Font = new Font("Segoe UI Semibold", 9F), UseMnemonic = false
            };
            details.Controls.Add(detailsTitle);
            List<Label> detailLabels = new List<Label>();
            List<Label> detailValues = new List<Label>();
            Action<string, string> addDetail = delegate(string key, string value) {
                Label keyLabel = new Label {
                    Text = key, AutoSize = false, ForeColor = Muted, BackColor = Surface,
                    Font = UiTheme.SmallSemiboldFont, UseMnemonic = false
                };
                Label valueLabel = new Label {
                    Text = value, AutoSize = false, ForeColor = TextColor, BackColor = Surface,
                    Font = UiTheme.BodyFont, UseMnemonic = false
                };
                details.Controls.Add(keyLabel);
                details.Controls.Add(valueLabel);
                detailLabels.Add(keyLabel);
                detailValues.Add(valueLabel);
            };
            addDetail("Application", AboutInfo.ProductName);
            addDetail("Version", AboutInfo.FormatVersion(version, fileVersion));
            addDetail("Author", AboutInfo.Author);
            addDetail("License", AboutInfo.LicenseName);
            addDetail("Copyright", AboutInfo.Copyright);
            addDetail("Platform", "Windows 10 or Windows 11  \u2022  .NET Framework 4.x");
            addDetail("Code signing", signing);

            Panel privacy = new Panel { BackColor = Surface, BorderStyle = BorderStyle.FixedSingle };
            page.Controls.Add(privacy);
            Label privacyTitle = new Label {
                Text = "PRIVACY & SAFETY", AutoSize = true, ForeColor = Accent, BackColor = Surface,
                Font = new Font("Segoe UI Semibold", 9F), UseMnemonic = false
            };
            privacy.Controls.Add(privacyTitle);
            Label privacyText = new Label {
                Text = "\u2022  Everything runs locally and read-only. No installer, telemetry, " +
                    "accounts, analytics, or background services.\r\n\r\n" +
                    "\u2022  Network tests run only when clicked; external links open in your browser.\r\n\r\n" +
                    "\u2022  Repair, stress-test, and expert tools can change Windows files or settings. " +
                    "Use them with care and back up important data first.\r\n\r\n" +
                    "\u2022  Guidance is general and heuristic, not a guarantee.",
                AutoSize = false, ForeColor = Muted, BackColor = Surface,
                Font = UiTheme.BodyFont, UseMnemonic = false
            };
            privacy.Controls.Add(privacyText);

            Panel links = new Panel { BackColor = Surface, BorderStyle = BorderStyle.FixedSingle };
            page.Controls.Add(links);
            Label linksTitle = new Label {
                Text = "LINKS & UTILITIES", AutoSize = true, ForeColor = Accent, BackColor = Surface,
                Font = new Font("Segoe UI Semibold", 9F), UseMnemonic = false
            };
            links.Controls.Add(linksTitle);
            Button repositoryButton = UiTheme.MakeButton("Open GitHub repository", Card, TextColor);
            Button releasesButton = UiTheme.MakeButton("Latest release", Card, TextColor);
            Button signingButton = UiTheme.MakeButton("Code signing policy", Card, TextColor);
            Button licenseButton = UiTheme.MakeButton("MIT license", Card, TextColor);
            Button copyButton = UiTheme.MakeButton("Copy version info", Card, TextColor);
            Button[] linkButtons = new Button[] {
                repositoryButton, releasesButton, signingButton, licenseButton, copyButton
            };
            foreach (Button button in linkButtons)
                links.Controls.Add(button);
            Label aboutStatus = new Label {
                Text = "Links open in your default browser.", AutoSize = false, ForeColor = Muted,
                BackColor = Surface, Font = UiTheme.BodyFont, UseMnemonic = false
            };
            links.Controls.Add(aboutStatus);

            repositoryButton.Click += delegate {
                OpenAboutUrl(AboutInfo.RepositoryUrl, "the GitHub repository");
            };
            releasesButton.Click += delegate {
                OpenAboutUrl(AboutInfo.ReleasesUrl, "the latest release page");
            };
            signingButton.Click += delegate {
                OpenAboutUrl(AboutInfo.SigningPolicyUrl, "the code signing policy");
            };
            licenseButton.Click += delegate {
                OpenAboutUrl(AboutInfo.LicenseUrl, "the MIT license");
            };

            Action layout = null;
            copyButton.Click += delegate {
                string clipboard = AboutInfo.BuildClipboardText(version, fileVersion, signing);
                if (TrySetClipboard(clipboard))
                    aboutStatus.Text = "Version information copied to the clipboard.";
                else
                    aboutStatus.Text = "The clipboard is busy. Try copying again.";
                if (layout != null) layout();
            };

            layout = delegate {
                int pageWidth = page.ClientSize.Width;
                if (pageWidth <= 1) pageWidth = 900;
                int cardWidth = Math.Max(420, pageWidth - 12);
                int left = 4;
                int pad = 17;
                int inner = Math.Max(240, cardWidth - pad * 2 - 2);
                int y = 4;
                int scroll = -page.AutoScrollPosition.Y;

                identity.Location = new Point(left, y);
                identity.Width = cardWidth;
                logo.SetBounds(pad, pad, 96, 96);
                int textX = pad + 96 + 18;
                int textWidth = Math.Max(200, inner - 96 - 18);
                brand.Location = new Point(textX, pad - 1);
                appName.Location = new Point(textX, brand.Bottom + 2);
                appName.Width = textWidth;
                appName.Height = MeasureAboutText(appName, textWidth);
                versionLabel.Location = new Point(textX, appName.Bottom + 3);
                versionLabel.Width = textWidth;
                versionLabel.Height = MeasureAboutText(versionLabel, textWidth);
                tagline.Location = new Point(textX, versionLabel.Bottom + 6);
                tagline.Width = textWidth;
                tagline.Height = MeasureAboutText(tagline, textWidth);
                int identityHeight = Math.Max(pad + 96 + pad, tagline.Bottom + pad);
                identity.Height = identityHeight;
                y += identityHeight + 12;

                details.Location = new Point(left, y);
                details.Width = cardWidth;
                detailsTitle.Location = new Point(pad, pad - 2);
                int rowY = detailsTitle.Bottom + 10;
                int keyWidth = 124;
                int valueX = pad + keyWidth + 10;
                int valueWidth = Math.Max(160, inner - keyWidth - 10);
                for (int i = 0; i < detailLabels.Count; i++)
                {
                    Label keyLabel = detailLabels[i];
                    Label valueLabel = detailValues[i];
                    keyLabel.Location = new Point(pad, rowY + 1);
                    keyLabel.Width = keyWidth;
                    keyLabel.Height = MeasureAboutText(keyLabel, keyWidth);
                    valueLabel.Location = new Point(valueX, rowY);
                    valueLabel.Width = valueWidth;
                    valueLabel.Height = MeasureAboutText(valueLabel, valueWidth);
                    rowY += Math.Max(keyLabel.Height, valueLabel.Height) + 8;
                }
                int detailsHeight = rowY - 8 + pad;
                details.Height = detailsHeight;
                y += detailsHeight + 12;

                privacy.Location = new Point(left, y);
                privacy.Width = cardWidth;
                privacyTitle.Location = new Point(pad, pad - 2);
                privacyText.Location = new Point(pad, privacyTitle.Bottom + 10);
                privacyText.Width = inner;
                privacyText.Height = MeasureAboutText(privacyText, inner);
                int privacyHeight = privacyText.Bottom + pad;
                privacy.Height = privacyHeight;
                y += privacyHeight + 12;

                links.Location = new Point(left, y);
                links.Width = cardWidth;
                linksTitle.Location = new Point(pad, pad - 2);
                int buttonX = pad;
                int buttonY = linksTitle.Bottom + 10;
                int buttonHeight = 34;
                int gap = 8;
                for (int i = 0; i < linkButtons.Length; i++)
                {
                    Button button = linkButtons[i];
                    Size measured = TextRenderer.MeasureText(button.Text, button.Font);
                    int buttonWidth = Math.Max(112, measured.Width + 26);
                    if (buttonX > pad && buttonX + buttonWidth > pad + inner)
                    {
                        buttonX = pad;
                        buttonY += buttonHeight + gap;
                    }
                    button.Location = new Point(buttonX, buttonY);
                    button.Size = new Size(buttonWidth, buttonHeight);
                    buttonX += buttonWidth + gap;
                }
                aboutStatus.Location = new Point(pad, buttonY + buttonHeight + 10);
                aboutStatus.Width = inner;
                aboutStatus.Height = MeasureAboutText(aboutStatus, inner);
                int linksHeight = aboutStatus.Bottom + pad;
                links.Height = linksHeight;
                y += linksHeight + 4;

                page.AutoScrollMinSize = new Size(0, y);
                page.PerformLayout();
                if (scroll > 0)
                {
                    int max = Math.Max(0, y - page.ClientSize.Height);
                    page.AutoScrollPosition = new Point(0, Math.Min(scroll, max));
                }
            };

            int lastWidth = -1;
            bool layoutScheduled = false;
            Action layoutNow = null;
            layoutNow = delegate {
                layoutScheduled = false;
                if (page.IsDisposed || !page.IsHandleCreated) return;
                int width = page.ClientSize.Width;
                lastWidth = width;
                layout();
                if (page.ClientSize.Width != lastWidth && !layoutScheduled)
                {
                    layoutScheduled = true;
                    page.BeginInvoke(layoutNow);
                }
            };
            EventHandler scheduleLayout = delegate {
                if (layoutScheduled || !page.IsHandleCreated) return;
                layoutScheduled = true;
                page.BeginInvoke(layoutNow);
            };
            page.Resize += scheduleLayout;
            page.HandleCreated += delegate {
                lastWidth = -1;
                scheduleLayout(page, EventArgs.Empty);
            };
            layout();
            return page;
        }

        static int MeasureAboutText(Label label, int width)
        {
            int safeWidth = Math.Max(40, width);
            Size measured = TextRenderer.MeasureText(label.Text ?? "", label.Font,
                new Size(safeWidth, int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix);
            int preferred = label.GetPreferredSize(new Size(safeWidth, 0)).Height;
            return Math.Max(label.Font.Height + 2, Math.Max(measured.Height, preferred) + 2);
        }

        static string AboutSigningSubject()
        {
            try
            {
                string path = typeof(MainForm).Assembly.Location;
                if (string.IsNullOrEmpty(path)) path = Application.ExecutablePath;
                X509Certificate certificate = X509Certificate.CreateFromSignedFile(path);
                return certificate == null ? null : certificate.Subject;
            }
            catch
            {
                return null;
            }
        }

        void OpenAboutUrl(string url, string label)
        {
            LaunchTool(url, "", false, label);
        }
    }
}
