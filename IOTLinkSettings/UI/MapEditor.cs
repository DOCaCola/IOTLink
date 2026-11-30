using IOTLinkSettings.Schema;
using IOTLinkSettings.Yaml;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows.Forms;

namespace IOTLinkSettings.UI
{
    /// <summary>
    /// Edits a group of entries whose names are chosen by the user, such as process monitors.
    /// Entries are written inline or reference a separate file with !include.
    /// </summary>
    internal sealed class MapEditor : UserControl
    {
        private readonly SchemaFields _fields;
        private readonly SettingsSession _session;
        private readonly SchemaNode _schema;
        private readonly SettingsFile _file;
        private readonly IReadOnlyList<string> _path;
        private readonly ListBox _list;
        private readonly Button _remove;
        private readonly Panel _detail;

        private sealed record Entry(string Key, string Include)
        {
            public override string ToString() => Include == null ? Key : $"{Key}   ({Include})";
        }

        public MapEditor(SchemaFields fields, SettingsSession session, SchemaNode schema, SettingsFile file, IReadOnlyList<string> path)
        {
            _fields = fields;
            _session = session;
            _schema = schema;
            _file = file;
            _path = path;

            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Dock = DockStyle.Top;

            var stack = PageLayout.CreateStack();
            stack.Margin = Padding.Empty;
            if (schema.Description != null)
                PageLayout.Add(stack, PageLayout.CreateDescription(schema.Description));

            var listRow = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Top, Margin = Padding.Empty };
            listRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            listRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _list = new ListBox { Dock = DockStyle.Fill, Height = PageLayout.Scale(150), IntegralHeight = false };
            _list.SelectedIndexChanged += (sender, e) => ShowSelected();
            listRow.Controls.Add(_list, 0, 0);

            var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
            if (schema.NewEntry != null)
            {
                Button add = PageLayout.CreateButton("Add…");
                add.Click += (sender, e) => AddEntry();
                buttons.Controls.Add(add);
            }
            if (schema.Templates != null)
            {
                Button addTemplate = PageLayout.CreateButton("Add from template ▾");
                addTemplate.Click += (sender, e) => ShowTemplates(addTemplate);
                buttons.Controls.Add(addTemplate);
            }
            _remove = PageLayout.CreateButton("Remove");
            _remove.Click += (sender, e) => RemoveSelected();
            buttons.Controls.Add(_remove);
            listRow.Controls.Add(buttons, 1, 0);
            PageLayout.Add(stack, listRow);

            _detail = new Panel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, Margin = new Padding(0, PageLayout.Scale(8), 0, 0) };
            PageLayout.Add(stack, _detail);
            Controls.Add(stack);

            RefreshList(null);
        }

        private YamlTextDocument Document => _file.Document;

        private List<Entry> ReadEntries()
        {
            return Document.GetKeys(_path)
                .Select(key => new Entry(key, Document.GetInclude(_path.Append(key).ToList())))
                .ToList();
        }

        private void RefreshList(string selectKey)
        {
            List<Entry> entries = ReadEntries();
            _list.BeginUpdate();
            _list.Items.Clear();
            _list.Items.AddRange(entries.ToArray());
            _list.EndUpdate();

            _list.SelectedItem = entries.FirstOrDefault(entry => entry.Key == selectKey) ?? entries.FirstOrDefault();
            ShowSelected();
        }

        private void ShowSelected()
        {
            foreach (Control child in _detail.Controls.Cast<Control>().ToList())
                child.Dispose();

            var entry = (Entry)_list.SelectedItem;
            _remove.Enabled = entry != null;
            _detail.Controls.Add(entry == null ? PageLayout.CreateDescription("No entries yet.") : CreateDetail(entry));
        }

        private Control CreateDetail(Entry entry)
        {
            SchemaNode entrySchema = _schema.AdditionalProperties;
            if (entry.Include == null)
                return _fields.Build(entrySchema, _file, _path.Append(entry.Key).ToList());

            var stack = PageLayout.CreateStack();
            stack.Margin = Padding.Empty;
            SettingsFile included;
            try
            {
                included = _session.OpenInclude(_file, entry.Include, entrySchema);
            }
            catch (IOException ex)
            {
                Label error = PageLayout.CreateErrorLabel();
                error.Text = $"{entry.Include} cannot be opened. {ex.Message}";
                error.Visible = true;
                PageLayout.Add(stack, error);
                return stack;
            }

            int sharing = ReadEntries().Count(other => string.Equals(other.Include, entry.Include, StringComparison.OrdinalIgnoreCase));
            string caption = $"The settings of {entry.Key} are stored in {entry.Include}.";
            if (sharing > 1)
                caption += $" {sharing} entries include this file and share its settings.";
            PageLayout.Add(stack, PageLayout.CreateDescription(caption));
            PageLayout.Add(stack, new FileEditor(_session, included, entrySchema, _fields.ToolTip, showValidation: false));
            return stack;
        }

        private void AddEntry()
        {
            string name = TextPromptDialog.Ask(FindForm(), $"Add to {_schema.Title}", "Name:");
            if (string.IsNullOrWhiteSpace(name))
                return;

            name = name.Trim();
            if (ReadEntries().Any(entry => entry.Key == name))
            {
                MessageBox.Show(FindForm(), $"An entry named {name} already exists.", MainForm.Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            _fields.Apply(_file, document => WriteValues(document, _path.Append(name).ToList(), _schema.NewEntry, name));
            RefreshList(name);
        }

        private static void WriteValues(YamlTextDocument document, IReadOnlyList<string> path, JsonObject values, string name)
        {
            foreach (var (key, value) in values)
            {
                var valuePath = path.Append(key).ToList();
                switch (value)
                {
                    case JsonObject group:
                        WriteValues(document, valuePath, group, name);
                        break;
                    case JsonArray list:
                        document.SetSequence(valuePath, list.Select(item => FillName(item.AsValue(), name)).ToList());
                        break;
                    default:
                        document.SetValue(valuePath, FillName(value.AsValue(), name));
                        break;
                }
            }
        }

        private static string FillName(JsonValue value, string name)
        {
            return SchemaNode.ToScalarText(value).Replace("{name}", name);
        }

        private void ShowTemplates(Button button)
        {
            // Templates is a pattern such as "apps/*.yaml", relative to the edited file.
            string folder = Path.GetDirectoryName(_schema.Templates);
            string directory = Path.Combine(Path.GetDirectoryName(_file.Path), folder);
            string[] templates = Directory.Exists(directory) ? Directory.GetFiles(directory, Path.GetFileName(_schema.Templates)) : Array.Empty<string>();

            List<Entry> entries = ReadEntries();
            var menu = new ContextMenuStrip();
            menu.Closed += (sender, e) => BeginInvoke(menu.Dispose);
            foreach (string template in templates.OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
            {
                string include = folder.Replace('\\', '/') + "/" + Path.GetFileName(template);
                string key = Path.GetFileNameWithoutExtension(template);
                var item = new ToolStripMenuItem(key)
                {
                    Enabled = !entries.Any(entry => entry.Key == key || string.Equals(entry.Include, include, StringComparison.OrdinalIgnoreCase))
                };
                item.Click += (sender, e) =>
                {
                    _fields.Apply(_file, document => document.SetInclude(_path.Append(key).ToList(), include));
                    RefreshList(key);
                };
                menu.Items.Add(item);
            }
            if (menu.Items.Count == 0)
                menu.Items.Add(new ToolStripMenuItem($"No templates in {folder}") { Enabled = false });

            menu.Show(button, 0, button.Height);
        }

        private void RemoveSelected()
        {
            var entry = (Entry)_list.SelectedItem;
            _fields.Apply(_file, document => document.Remove(_path.Append(entry.Key).ToList()));
            RefreshList(null);
        }
    }
}
