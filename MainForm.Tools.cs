using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

namespace NiasDiagnostic
{
    public sealed partial class MainForm
    {
        const int ToolCardWidth = 528;
        const int ToolCardGap = 10;
        const int ToolRowGap = 12;
        const int ToolPagePad = 8;

        sealed class ToolGroupView
        {
            public ToolGroupDefinition Definition;
            public GroupBox Box;
            public int NaturalHeight;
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
            int columns = Math.Max(1, definition.Columns);
            int count = definition.Tools.Length;
            Font toolFont = columns > 1 ? UiTheme.ToolFont : UiTheme.ButtonFont;
            int itemWidth = (ToolCardWidth - 24) / columns;
            int buttonHeight = Math.Max(32, TextRenderer.MeasureText("Ag", toolFont).Height + 12);
            int buttonWidth = itemWidth - 4;
            int textWidth = Math.Max(40, buttonWidth - 7 - 4 - 6);
            GroupBox group = new GroupBox {
                Text = definition.Title.Replace("&", "&&"), ForeColor = Accent, BackColor = Surface,
                Width = ToolCardWidth, Height = 60,
                Font = new Font("Segoe UI Semibold", 8.5F), Margin = Padding.Empty,
                Padding = new Padding(8)
            };
            FlowLayoutPanel items = new FlowLayoutPanel {
                Dock = DockStyle.Fill, AutoScroll = false, FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true, BackColor = Surface, Padding = new Padding(2)
            };
            group.Controls.Add(items);
            int totalHeight = 0;
            int rowHeight = 0;
            int column = 0;
            for (int i = 0; i < count; i++)
            {
                ToolDefinition tool = definition.Tools[i];
                string displayText = WrapToolButtonText(tool.Label + "  \u2197", toolFont, textWidth);
                int itemButtonHeight = buttonHeight;
                if (displayText.IndexOf('\n') >= 0)
                {
                    int wrappedHeight = TextRenderer.MeasureText(displayText, toolFont).Height + 10;
                    if (wrappedHeight > itemButtonHeight) itemButtonHeight = wrappedHeight;
                }
                Panel item = new Panel {
                    Width = itemWidth, Height = itemButtonHeight + 18, BackColor = Surface,
                    Margin = new Padding(0, 0, 0, 1)
                };
                Button button = UiTheme.MakeButton(displayText, Card, TextColor);
                button.Font = toolFont;
                button.Location = new Point(0, 0);
                button.Size = new Size(buttonWidth, itemButtonHeight);
                button.TextAlign = ContentAlignment.MiddleLeft;
                button.Padding = new Padding(7, 0, 4, 0);
                button.Click += delegate { LaunchTool(tool.Target, tool.Args, tool.Admin, tool.Label); };
                item.Controls.Add(button);
                Label descriptionLabel = new Label {
                    Text = tool.Description, Location = new Point(2, itemButtonHeight + 2), AutoSize = true,
                    MaximumSize = new Size(itemWidth - 7, 0), UseMnemonic = false,
                    ForeColor = Muted, BackColor = Surface, Font = descriptionFont
                };
                item.Controls.Add(descriptionLabel);
                item.Height = Math.Max(itemButtonHeight + 17, descriptionLabel.Bottom + 2);
                int outerHeight = item.Height + 1;
                rowHeight = Math.Max(rowHeight, outerHeight);
                column++;
                if (column == columns)
                {
                    totalHeight += rowHeight;
                    rowHeight = 0;
                    column = 0;
                }
                items.Controls.Add(item);
            }
            if (column > 0) totalHeight += rowHeight;
            group.Height = Math.Max(48, 38 + totalHeight);
            return new ToolGroupView {
                Definition = definition, Box = group, NaturalHeight = group.Height
            };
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

        void LayoutToolGroups(Panel page, List<ToolGroupView> views, Label note)
        {
            int width = Math.Max(1, page.ClientSize.Width);
            int available = Math.Max(ToolCardWidth, width - ToolPagePad * 2);
            int columns = available >= ToolCardWidth * 2 + ToolCardGap ? 2 : 1;
            int gridWidth = columns * ToolCardWidth + (columns - 1) * ToolCardGap;
            int left = Math.Max(ToolPagePad, (width - gridWidth) / 2);
            int scrollOffset = -page.AutoScrollPosition.Y;
            int y = ToolPagePad;
            for (int i = 0; i < views.Count; i += columns)
            {
                int rowEnd = Math.Min(views.Count, i + columns);
                int rowHeight = 0;
                for (int j = i; j < rowEnd; j++)
                    rowHeight = Math.Max(rowHeight, views[j].NaturalHeight);
                for (int j = i; j < rowEnd; j++)
                {
                    GroupBox box = views[j].Box;
                    box.Width = ToolCardWidth;
                    box.Height = rowHeight;
                    box.Location = new Point(left + (j - i) * (ToolCardWidth + ToolCardGap), y);
                }
                y += rowHeight + ToolRowGap;
            }
            note.MaximumSize = new Size(gridWidth, 0);
            note.Location = new Point(left, y);
            int contentBottom = note.Bottom + 8;
            page.AutoScrollMinSize = new Size(0, contentBottom);
            page.PerformLayout();
            int targetScroll = Math.Min(scrollOffset, Math.Max(0, contentBottom - page.ClientSize.Height));
            page.AutoScrollPosition = new Point(0, Math.Max(0, targetScroll));
        }
    }
}
