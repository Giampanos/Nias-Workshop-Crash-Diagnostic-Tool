using System;
using System.Drawing;
using System.Windows.Forms;

namespace NiasDiagnostic
{
    public sealed partial class MainForm
    {
        Panel BuildToolsPage()
        {
            FlowLayoutPanel page = new FlowLayoutPanel {
                Dock = DockStyle.Fill, BackColor = Bg, AutoScroll = true, WrapContents = true,
                FlowDirection = FlowDirection.LeftToRight, Padding = new Padding(2)
            };
            foreach (ToolGroupDefinition group in ToolCatalog.Groups)
                AddToolGroup(page, group);
            Label note = new Label {
                Text = "Repair actions can change Windows files or settings and may request administrator approval.",
                AutoSize = true, ForeColor = Muted, BackColor = Bg, Margin = new Padding(2, 4, 2, 10)
            };
            page.Controls.Add(note);
            return page;
        }

        void AddToolGroup(Control parent, ToolGroupDefinition definition)
        {
            int columns = Math.Max(1, definition.Columns);
            int count = definition.Tools.Length;
            Font toolFont = columns > 1 ? UiTheme.ToolFont : UiTheme.ButtonFont;
            int maxLabelWidth = 0;
            for (int i = 0; i < count; i++)
                maxLabelWidth = Math.Max(maxLabelWidth,
                    TextRenderer.MeasureText(definition.Tools[i].Label, toolFont).Width);
            int itemWidth = columns == 1 ? 285 : Math.Max(252, maxLabelWidth + 42);
            int groupWidth = Math.Max(494, columns * itemWidth + 24);
            int buttonHeight = Math.Max(32, TextRenderer.MeasureText("Ag", toolFont).Height + 12);
            GroupBox group = new GroupBox {
                Text = definition.Title.Replace("&", "&&"), ForeColor = Accent, BackColor = Surface,
                Width = groupWidth, Height = 60,
                Font = new Font("Segoe UI Semibold", 8.5F), Margin = new Padding(0, 0, 10, 12),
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
                Panel item = new Panel {
                    Width = itemWidth, Height = buttonHeight + 18, BackColor = Surface,
                    Margin = new Padding(0, 0, 0, 1)
                };
                Button button = UiTheme.MakeButton(tool.Label + "  \u2197", Card, TextColor);
                button.Font = toolFont;
                button.Location = new Point(0, 0);
                button.Size = new Size(itemWidth - 4, buttonHeight);
                button.TextAlign = ContentAlignment.MiddleLeft;
                button.Padding = new Padding(7, 0, 4, 0);
                button.Click += delegate { LaunchTool(tool.Target, tool.Args, tool.Admin, tool.Label); };
                item.Controls.Add(button);
                Label descriptionLabel = new Label {
                    Text = tool.Description, Location = new Point(2, buttonHeight + 2), AutoSize = true,
                    MaximumSize = new Size(itemWidth - 7, 0), UseMnemonic = false,
                    ForeColor = Muted, BackColor = Surface, Font = new Font("Segoe UI", 7.3F)
                };
                item.Controls.Add(descriptionLabel);
                item.Height = Math.Max(buttonHeight + 17, descriptionLabel.Bottom + 2);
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
            parent.Controls.Add(group);
        }
    }
}
