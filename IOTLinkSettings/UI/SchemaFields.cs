using IOTLinkSettings.Schema;
using IOTLinkSettings.Yaml;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using YamlDotNet.Core;

namespace IOTLinkSettings.UI
{
    /// <summary>
    /// Creates input controls for the settings described by a schema and writes changes back to the file.
    /// </summary>
    internal sealed class SchemaFields
    {
        private readonly SettingsSession _session;
        private readonly Action<Exception> _reportError;

        private sealed record Choice(string Value, string Name)
        {
            public override string ToString() => Name;
        }

        public SchemaFields(SettingsSession session, ToolTip toolTip, Action<Exception> reportError)
        {
            _session = session;
            ToolTip = toolTip;
            _reportError = reportError;
        }

        /// <summary>
        /// Shows the YAML path of each setting.
        /// </summary>
        public ToolTip ToolTip { get; }

        /// <summary>
        /// Build controls for the properties of an object stored at the path in the file.
        /// </summary>
        public TableLayoutPanel Build(SchemaNode schema, SettingsFile file, IReadOnlyList<string> path)
        {
            var table = new TableLayoutPanel
            {
                ColumnCount = 2,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Top
            };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            if (path.Count > 0 && schema.Description != null)
                AddSpanning(table, PageLayout.CreateDescription(schema.Description));

            foreach (var (name, property) in schema.Properties)
            {
                var propertyPath = path.Append(name).ToList();
                if (property.Type == "object")
                {
                    Control body = property.AdditionalProperties != null
                        ? new MapEditor(this, _session, property, file, propertyPath)
                        : Build(property, file, propertyPath);
                    AddSpanning(table, PageLayout.CreateSection(property.Title ?? name, body));
                    continue;
                }

                Control input = CreateInput(property, file, propertyPath);
                ToolTip.SetToolTip(input, string.Join(".", propertyPath));
                AddRow(table, property.Type == "boolean" ? null : property.Title ?? name, input, property.Description);
            }
            return table;
        }

        private Control CreateInput(SchemaNode property, SettingsFile file, IReadOnlyList<string> path)
        {
            YamlTextDocument document = file.Document;
            string value = document.GetValue(path) ?? property.Default;

            if (property.Type == "boolean")
            {
                var box = new CheckBox { Text = property.Title, AutoSize = true, Checked = bool.TryParse(value, out bool on) && on };
                box.CheckedChanged += (sender, e) => Apply(file, doc => doc.SetValue(path, box.Checked ? "true" : "false"));
                return box;
            }

            if (property.EnumValues.Count > 0)
                return CreateChoice(property, file, path, value);

            switch (property.Type)
            {
                case "integer":
                    var number = new NumericUpDown
                    {
                        Minimum = property.Minimum ?? 0,
                        Maximum = property.Maximum ?? int.MaxValue,
                        Width = PageLayout.Scale(120),
                        Anchor = AnchorStyles.Left
                    };
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.CurrentCulture, out int parsed))
                        number.Value = Math.Clamp(parsed, number.Minimum, number.Maximum);
                    number.ValueChanged += (sender, e) =>
                        Apply(file, doc => doc.SetValue(path, ((int)number.Value).ToString(CultureInfo.InvariantCulture)));
                    return number;

                case "array":
                    return CreateList(property, file, path);

                default:
                    var text = new TextBox
                    {
                        Text = document.GetValue(path) ?? string.Empty,
                        PlaceholderText = property.Default ?? string.Empty,
                        UseSystemPasswordChar = property.Format == "password",
                        Anchor = AnchorStyles.Left | AnchorStyles.Right,
                        MinimumSize = new Size(PageLayout.Scale(260), 0)
                    };
                    text.TextChanged += (sender, e) => Apply(file, doc => doc.SetValue(path, text.Text));
                    return property.Format == "file" ? WithButton(text, "Browse…", () => BrowseFile(text)) : text;
            }
        }

        private Control CreateChoice(SchemaNode property, SettingsFile file, IReadOnlyList<string> path, string value)
        {
            var choices = property.EnumValues
                .Select((option, index) => new Choice(option, index < property.EnumNames.Count ? property.EnumNames[index] : option))
                .ToList();
            if (property.Type == "integer" && int.TryParse(value, NumberStyles.Integer, CultureInfo.CurrentCulture, out int number))
                value = number.ToString(CultureInfo.InvariantCulture);

            var combo = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = PageLayout.Scale(300),
                Anchor = AnchorStyles.Left
            };
            combo.Items.AddRange(choices.ToArray());
            Choice current = choices.FirstOrDefault(choice => choice.Value == value);
            if (current == null && value != null)
            {
                // Show an unsupported value as it is. Validation reports it until the user picks another one.
                current = new Choice(value, value);
                combo.Items.Add(current);
            }
            combo.SelectedItem = current;
            combo.SelectedIndexChanged += (sender, e) => Apply(file, doc => doc.SetValue(path, ((Choice)combo.SelectedItem).Value));
            return combo;
        }

        private Control CreateList(SchemaNode property, SettingsFile file, IReadOnlyList<string> path)
        {
            var list = new TextBox
            {
                Multiline = true,
                AcceptsReturn = true,
                ScrollBars = ScrollBars.Vertical,
                Height = PageLayout.Scale(70),
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                MinimumSize = new Size(PageLayout.Scale(260), 0),
                Text = string.Join(Environment.NewLine, file.Document.GetSequence(path))
            };
            list.TextChanged += (sender, e) => Apply(file, doc => doc.SetSequence(path,
                list.Lines.Select(line => line.Trim()).Where(line => line.Length > 0).ToList()));

            if (!property.ProcessPicker)
                return list;

            return WithButton(list, "Add running process…", () =>
            {
                string name = ProcessPickerDialog.Pick(list.FindForm());
                if (name != null)
                    list.AppendText((list.TextLength == 0 || list.Text.EndsWith(Environment.NewLine) ? string.Empty : Environment.NewLine) + name);
            });
        }

        /// <summary>
        /// Apply an edit, showing why it failed when the file layout does not allow it.
        /// </summary>
        public void Apply(SettingsFile file, Action<YamlTextDocument> change)
        {
            try
            {
                file.Edit(change);
            }
            catch (Exception ex) when (ex is InvalidOperationException or YamlException)
            {
                _reportError(ex);
            }
        }

        private static Control WithButton(Control input, string text, Action onClick)
        {
            var panel = new TableLayoutPanel
            {
                ColumnCount = 2,
                AutoSize = true,
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Margin = Padding.Empty
            };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var button = PageLayout.CreateButton(text);
            button.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            button.Click += (sender, e) => onClick();
            panel.Controls.Add(input, 0, 0);
            panel.Controls.Add(button, 1, 0);
            return panel;
        }

        private static void BrowseFile(TextBox text)
        {
            using var dialog = new OpenFileDialog
            {
                Filter = "Certificates (*.crt;*.cer;*.pem;*.pfx;*.p12)|*.crt;*.cer;*.pem;*.pfx;*.p12|All files (*.*)|*.*",
                FileName = text.Text
            };
            if (File.Exists(text.Text))
                dialog.InitialDirectory = Path.GetDirectoryName(text.Text);
            if (dialog.ShowDialog(text.FindForm()) == DialogResult.OK)
                text.Text = dialog.FileName;
        }

        private static void AddRow(TableLayoutPanel table, string label, Control input, string description)
        {
            int row = table.RowCount++;
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            if (label != null)
            {
                bool tall = input is TableLayoutPanel || (input is TextBox { Multiline: true });
                table.Controls.Add(new Label
                {
                    Text = label,
                    AutoSize = true,
                    Anchor = tall ? AnchorStyles.Top | AnchorStyles.Left : AnchorStyles.Left,
                    Margin = new Padding(3, tall ? PageLayout.Scale(6) : 3, PageLayout.Scale(12), 3)
                }, 0, row);
            }
            table.Controls.Add(input, 1, row);

            if (description != null)
            {
                row = table.RowCount++;
                table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                table.Controls.Add(PageLayout.CreateDescription(description), 1, row);
            }
        }

        private static void AddSpanning(TableLayoutPanel table, Control control)
        {
            int row = table.RowCount++;
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.Controls.Add(control, 0, row);
            table.SetColumnSpan(control, 2);
        }
    }
}
