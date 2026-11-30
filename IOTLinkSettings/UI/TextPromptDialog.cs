using System.Drawing;
using System.Windows.Forms;

namespace IOTLinkSettings.UI
{
    /// <summary>
    /// Asks for a single line of text.
    /// </summary>
    internal sealed class TextPromptDialog : Form
    {
        private readonly TextBox _input;

        private TextPromptDialog(string title, string label)
        {
            Text = title;
            Font = SystemFonts.MessageBoxFont;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(PageLayout.Scale(12));

            var layout = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Dock = DockStyle.Fill };
            layout.Controls.Add(new Label { Text = label, AutoSize = true });
            _input = new TextBox { Width = PageLayout.Scale(320) };
            layout.Controls.Add(_input);
            layout.Controls.Add(DialogButtons.Create(this, out _));
            Controls.Add(layout);
        }

        /// <summary>
        /// Returns the entered text, or null when the dialog was cancelled.
        /// </summary>
        public static string Ask(IWin32Window owner, string title, string label)
        {
            using var dialog = new TextPromptDialog(title, label);
            return dialog.ShowDialog(owner) == DialogResult.OK ? dialog._input.Text : null;
        }
    }
}
