using System.Drawing;
using System.Windows.Forms;

namespace IOTLinkSettings.UI
{
    /// <summary>
    /// Shared building blocks for the settings pages.
    /// </summary>
    internal static class PageLayout
    {
        public static int Dpi { get; set; } = 96;

        public static int Scale(int logicalPixels) => logicalPixels * Dpi / 96;

        public static readonly Color DescriptionColor = SystemColors.GrayText;
        public static readonly Color ErrorColor = Color.Firebrick;

        /// <summary>
        /// Single-column panel that grows with its content and fills the available width.
        /// </summary>
        public static TableLayoutPanel CreateStack()
        {
            var stack = new TableLayoutPanel
            {
                ColumnCount = 1,
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink
            };
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            return stack;
        }

        public static void Add(TableLayoutPanel stack, Control control)
        {
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            stack.Controls.Add(control, 0, stack.RowCount++);
        }

        public static Control CreateHeader(string title, string subtitle, params Control[] buttons)
        {
            var header = new TableLayoutPanel
            {
                ColumnCount = 2,
                Dock = DockStyle.Top,
                AutoSize = true,
                Margin = new Padding(0, 0, 0, Scale(8))
            };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            var titleLabel = new Label
            {
                Text = title,
                AutoSize = true,
                Font = new Font(SystemFonts.MessageBoxFont.FontFamily, 14f),
                Margin = new Padding(0, 0, 0, Scale(2))
            };
            header.Controls.Add(titleLabel, 0, 0);
            if (subtitle != null)
                header.Controls.Add(CreateDescription(subtitle), 0, 1);

            var buttonRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            buttonRow.Controls.AddRange(buttons);
            header.Controls.Add(buttonRow, 1, 0);
            header.SetRowSpan(buttonRow, 2);
            return header;
        }

        public static Label CreateDescription(string text)
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                ForeColor = DescriptionColor,
                MaximumSize = new Size(Scale(640), 0),
                Margin = new Padding(3, 0, 3, Scale(6))
            };
        }

        public static Label CreateErrorLabel()
        {
            return new Label
            {
                AutoSize = true,
                ForeColor = ErrorColor,
                MaximumSize = new Size(Scale(720), 0),
                Visible = false,
                Margin = new Padding(3, 0, 3, Scale(8))
            };
        }

        public static GroupBox CreateSection(string title, Control body)
        {
            var section = new GroupBox
            {
                Text = title,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top,
                Padding = new Padding(Scale(8), Scale(4), Scale(8), Scale(4)),
                Margin = new Padding(0, 0, 0, Scale(10))
            };
            body.Dock = DockStyle.Top;
            section.Controls.Add(body);
            return section;
        }

        public static Button CreateButton(string text)
        {
            return new Button
            {
                Text = text,
                AutoSize = true,
                MinimumSize = new Size(Scale(88), 0),
                Padding = new Padding(Scale(6), 0, Scale(6), 0)
            };
        }
    }
}
