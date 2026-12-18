using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

namespace NiasDiagnostic
{
    public sealed partial class MainForm
    {
        const int ToolCardGap = 10;
        const int ToolRowGap = 12;
        const int ToolPagePad = 4;
        const int ToolTwoColumnMinWidth = 1000;

        sealed class ToolGroupView
        {
            public ToolGroupDefinition Definition;
            public GroupBox Box;
            public FlowLayoutPanel Items;
            public Panel[] ItemPanels;
            public Button[] Buttons;
            public Label[] Descriptions;
            public int NaturalHeight;
            public int Column;
        }

        Panel BuildToolsPage()
        {
            Panel page = new Panel {
                Dock = DockStyle.Fill, BackColor = Bg, AutoScroll = true, Padding = Padding.Empty
            };
            Font descriptionFont = new Font("Segoe UI", 7.3F);
            List<ToolGroupView> views = new List<ToolGroupView>();
            foreach (ToolGroupDefinition group in ToolCatalog.Groups)
            {
                ToolGroupView view = BuildToolGroup(group, descriptionFont);
                views.Add(view);
                page.Controls.Add(view.Box);
            }
            Label note = new Label {
                Text = "Repair actions can change Windows files or settings and may request administrator approval.",
                AutoSize = true, ForeColor = Muted, BackColor = Bg, Margin = Padding.Empty, UseMnemonic = false
            };
            page.Controls.Add(note);

            int lastWidth = -1;
            bool layoutScheduled = false;
            Action layoutNow = null;
            layoutNow = delegate {
                layoutScheduled = false;
                if (page.IsDisposed || !page.IsHandleCreated) return;
                int width = page.ClientSize.Width;
                if (width == lastWidth) return;
                lastWidth = width;
                LayoutToolGroups(page, views, note);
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
            page.ClientSizeChanged += scheduleLayout;
            page.HandleCreated += delegate {
                lastWidth = -1;
                scheduleLayout(page, EventArgs.Empty);
            };
            LayoutToolGroups(page, views, note);
            lastWidth = page.ClientSize.Width;
            return page;
        }

        ToolGroupView BuildToolGroup(ToolGroupDefinition definition, Font descriptionFont)
        {
            int count = definition.Tools.Length;
            GroupBox group = new GroupBox {
                Text = definition.Title.Replace("&", "&&"), ForeColor = Accent, BackColor = Surface,
                Width = 400, Height = 60,
                Font = new Font("Segoe UI Semibold", 8.5F), Margin = Padding.Empty,
                Padding = new Padding(8)
            };
            FlowLayoutPanel items = new FlowLayoutPanel {
                Dock = DockStyle.Fill, AutoScroll = false, FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true, BackColor = Surface, Padding = new Padding(2)
            };
            group.Controls.Add(items);
            ToolGroupView view = new ToolGroupView {
                Definition = definition, Box = group, Items = items,
                ItemPanels = new Panel[count], Buttons = new Button[count], Descriptions = new Label[count]
            };
            for (int i = 0; i < count; i++)
            {
                ToolDefinition tool = definition.Tools[i];
                Panel item = new Panel { BackColor = Surface, Margin = new Padding(0, 0, 0, 1) };
                Button button = UiTheme.MakeButton("", Card, TextColor);
                button.Location = new Point(0, 0);
                button.TextAlign = ContentAlignment.MiddleLeft;
                button.Padding = new Padding(7, 0, 4, 0);
                button.Click += delegate { LaunchTool(tool.Target, tool.Args, tool.Admin, tool.Label); };
                Label descriptionLabel = new Label {
                    Text = tool.Description, AutoSize = true, UseMnemonic = false,
                    ForeColor = Muted, BackColor = Surface, Font = descriptionFont
                };
                item.Controls.Add(button);
                item.Controls.Add(descriptionLabel);
                items.Controls.Add(item);
                view.ItemPanels[i] = item;
                view.Buttons[i] = button;
                view.Descriptions[i] = descriptionLabel;
            }
            return view;
        }

        static string WrapToolButtonText(string text, Font font, int maxWidth)
        {
            if (string.IsNullOrEmpty(text) || TextRenderer.MeasureText(text, font).Width <= maxWidth)
                return text;
            string[] words = text.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            StringBuilder result = new StringBuilder();
            string line = "";
            for (int i = 0; i < words.Length; i++)
            {
                string candidate = line.Length == 0 ? words[i] : line + " " + words[i];
                if (line.Length > 0 && TextRenderer.MeasureText(candidate, font).Width > maxWidth)
                {
                    if (result.Length > 0) result.Append('\n');
                    result.Append(line);
                    line = words[i];
                }
                else line = candidate;
            }
            if (line.Length > 0)
            {
                if (result.Length > 0) result.Append('\n');
                result.Append(line);
            }
            return result.ToString();
        }

        void MeasureToolGroup(ToolGroupView view, int cardWidth)
        {
            ToolGroupDefinition definition = view.Definition;
            int columns = Math.Max(1, definition.Columns);
            Font toolFont = columns > 1 ? UiTheme.ToolFont : UiTheme.ButtonFont;
            int itemWidth = Math.Max(120, (cardWidth - 24) / columns);
            int buttonHeight = Math.Max(32, TextRenderer.MeasureText("Ag", toolFont).Height + 12);
            int buttonWidth = itemWidth - 4;
            int textWidth = Math.Max(40, buttonWidth - 7 - 4 - 6);
            int totalHeight = 0;
            int rowHeight = 0;
            int column = 0;
            for (int i = 0; i < definition.Tools.Length; i++)
            {
                ToolDefinition tool = definition.Tools[i];
                Panel item = view.ItemPanels[i];
                Button button = view.Buttons[i];
                Label description = view.Descriptions[i];
                string displayText = WrapToolButtonText(tool.Label + "  \u2197", toolFont, textWidth);
                int itemButtonHeight = buttonHeight;
                if (displayText.IndexOf('\n') >= 0)
                {
                    int wrappedHeight = TextRenderer.MeasureText(displayText, toolFont).Height + 10;
                    if (wrappedHeight > itemButtonHeight) itemButtonHeight = wrappedHeight;
                }
                button.Font = toolFont;
                button.Text = displayText;
                button.Size = new Size(buttonWidth, itemButtonHeight);
                item.Width = itemWidth;
                description.MaximumSize = new Size(itemWidth - 7, 0);
                description.Location = new Point(2, itemButtonHeight + 2);
                item.Height = Math.Max(itemButtonHeight + 17, description.Bottom + 2);
                int outerHeight = item.Height + 1;
                rowHeight = Math.Max(rowHeight, outerHeight);
                column++;
                if (column == columns)
                {
                    totalHeight += rowHeight;
                    rowHeight = 0;
                    column = 0;
                }
            }
            if (column > 0) totalHeight += rowHeight;
            view.NaturalHeight = Math.Max(48, 38 + totalHeight);
        }

        void LayoutToolGroups(Panel page, List<ToolGroupView> views, Label note)
        {
            int width = Math.Max(1, page.ClientSize.Width);
            int available = Math.Max(280, width - ToolPagePad * 2);
            int columns = available >= ToolTwoColumnMinWidth ? 2 : 1;
            int cardWidth = columns == 1 ? available : (available - ToolCardGap) / 2;
            for (int i = 0; i < views.Count; i++)
                MeasureToolGroup(views[i], cardWidth);

            int[] loads = new int[columns];
            for (int i = 0; i < views.Count; i++)
            {
                int target = 0;
                if (columns > 1 && loads[1] < loads[0]) target = 1;
                views[i].Column = target;
                loads[target] += views[i].NaturalHeight + ToolRowGap;
            }

            // Rebalance the two columns by swapping cards when it reduces
            // the difference in total height; cards keep their order per column.
            if (columns > 1)
            {
                bool improved = true;
                while (improved)
                {
                    improved = false;
                    int sum0 = 0;
                    int sum1 = 0;
                    for (int i = 0; i < views.Count; i++)
                    {
                        int weight = views[i].NaturalHeight + ToolRowGap;
                        if (views[i].Column == 0) sum0 += weight;
                        else sum1 += weight;
                    }
                    int bestDiff = Math.Abs(sum0 - sum1);
                    int bestLeft = -1;
                    int bestRight = -1;
                    for (int i = 0; i < views.Count; i++)
                    {
                        if (views[i].Column != 0) continue;
                        int weightLeft = views[i].NaturalHeight + ToolRowGap;
                        for (int j = 0; j < views.Count; j++)
                        {
                            if (views[j].Column != 1) continue;
                            int weightRight = views[j].NaturalHeight + ToolRowGap;
                            int diff = Math.Abs((sum0 - weightLeft + weightRight) -
                                (sum1 - weightRight + weightLeft));
                            if (diff < bestDiff)
                            {
                                bestDiff = diff;
                                bestLeft = i;
                                bestRight = j;
                            }
                        }
                    }
                    if (bestLeft >= 0 && bestRight >= 0)
                    {
                        views[bestLeft].Column = 1;
                        views[bestRight].Column = 0;
                        improved = true;
                    }
                }
            }

            int[] columnBottoms = new int[columns];
            for (int c = 0; c < columns; c++) columnBottoms[c] = ToolPagePad;
            for (int i = 0; i < views.Count; i++)
            {
                ToolGroupView view = views[i];
                int target = view.Column;
                view.Box.Width = cardWidth;
                view.Box.Height = view.NaturalHeight;
                view.Box.Location = new Point(ToolPagePad + target * (cardWidth + ToolCardGap),
                    columnBottoms[target]);
                columnBottoms[target] += view.NaturalHeight + ToolRowGap;
            }
            int bottom = columnBottoms[0];
            for (int c = 1; c < columns; c++)
                if (columnBottoms[c] > bottom) bottom = columnBottoms[c];
            bottom -= ToolRowGap;
            int scrollOffset = -page.AutoScrollPosition.Y;
            note.MaximumSize = new Size(available, 0);
            note.Location = new Point(ToolPagePad, bottom + ToolRowGap);
            int contentBottom = note.Bottom + 8;
            page.AutoScrollMinSize = new Size(0, contentBottom);
            page.PerformLayout();
            int targetScroll = Math.Min(scrollOffset, Math.Max(0, contentBottom - page.ClientSize.Height));
            page.AutoScrollPosition = new Point(0, Math.Max(0, targetScroll));
        }
    }
}
