using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace IOTLinkSettings.UI
{
    /// <summary>
    /// Lets the user pick the name of a running process.
    /// </summary>
    internal sealed class ProcessPickerDialog : Form
    {
        private readonly List<string> _names;
        private readonly TextBox _filter;
        private readonly ListBox _list;

        private ProcessPickerDialog()
        {
            Text = "Running processes";
            Font = SystemFonts.MessageBoxFont;
            FormBorderStyle = FormBorderStyle.SizableToolWindow;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            ClientSize = new Size(PageLayout.Scale(360), PageLayout.Scale(440));
            Padding = new Padding(PageLayout.Scale(12));

            _names = ReadProcessNames();
            _filter = new TextBox { Dock = DockStyle.Top, PlaceholderText = "Filter" };
            _filter.TextChanged += (sender, e) => ShowNames();
            _list = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false };
            _list.DoubleClick += (sender, e) => Accept();

            var layout = new TableLayoutPanel { ColumnCount = 1, RowCount = 3, Dock = DockStyle.Fill };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(_filter, 0, 0);
            layout.Controls.Add(_list, 0, 1);
            layout.Controls.Add(DialogButtons.Create(this, out Button ok), 0, 2);
            ok.DialogResult = DialogResult.None;
            ok.Click += (sender, e) => Accept();
            Controls.Add(layout);

            ShowNames();
        }

        /// <summary>
        /// Returns the picked process name without .exe, or null when the dialog was cancelled.
        /// </summary>
        public static string Pick(IWin32Window owner)
        {
            using var dialog = new ProcessPickerDialog();
            return dialog.ShowDialog(owner) == DialogResult.OK ? (string)dialog._list.SelectedItem : null;
        }

        private static List<string> ReadProcessNames()
        {
            var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Process process in Process.GetProcesses())
            {
                using (process)
                    names.Add(process.ProcessName);
            }
            return names.ToList();
        }

        private void ShowNames()
        {
            _list.BeginUpdate();
            _list.Items.Clear();
            _list.Items.AddRange(_names.Where(name => name.Contains(_filter.Text.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray<object>());
            _list.EndUpdate();
            if (_list.Items.Count > 0)
                _list.SelectedIndex = 0;
        }

        private void Accept()
        {
            if (_list.SelectedItem == null)
                return;

            DialogResult = DialogResult.OK;
        }
    }
}
