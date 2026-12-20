using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace NiasDiagnostic
{
    public sealed partial class MainForm
    {
        Panel BuildSpecificationsPage()
        {
            specifications = new Panel { BackColor = Bg, AutoScroll = true };
            UiTheme.EnableDarkTheme(specifications);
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
                Text = "Processor, memory, graphics, monitors, network, and storage are collected locally.",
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
            Button reload = UiTheme.MakeButton("Refresh specifications", Card, TextColor);
            reload.Size = new Size(190, 34);
            reload.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            reload.Click += delegate { LoadSpecifications(); };
            specifications.Controls.Add(reload);
            specificationsCards = new Panel {
                Location = new Point(4, 135), Size = new Size(900, 600), BackColor = Bg
            };
            specifications.Controls.Add(specificationsCards);
            foreach (string heading in SpecificationHeadings)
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
                    Text = "\u2014", Location = new Point(17, cardTitle.Bottom + 8), Size = new Size(390, 63),
                    ForeColor = TextColor, BackColor = Surface, Font = new Font("Segoe UI", 9.5F),
                    AutoEllipsis = true, UseMnemonic = false, Tag = "value"
                };
                if (heading == "Storage & free space" || heading == "Memory" ||
                    heading == "Graphics and Monitor" || heading == "Network")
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

        void LoadSpecifications()
        {
            if (specifications == null || specsLoading) return;
            specsLoading = true;
            specificationsStatus.Text = "Collecting PC information\u2026";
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
                    foreach (string heading in SpecificationHeadings)
                    {
                        string value;
                        if (info.TryGetValue(heading, out value))
                            SetSpecification(heading, value);
                    }
                    LayoutSpecificationCards();
                    specificationsStatus.Text = "Specifications collected locally \u00B7 " +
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
    }
}
