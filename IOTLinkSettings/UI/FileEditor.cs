using IOTLinkSettings.Schema;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace IOTLinkSettings.UI
{
    /// <summary>
    /// Edits one settings file, either with a form built from its schema or as YAML text.
    /// </summary>
    internal sealed class FileEditor : UserControl
    {
        private readonly SettingsSession _session;
        private readonly SettingsFile _file;
        private readonly SchemaNode _schema;
        private readonly SchemaFields _fields;
        private readonly bool _showValidation;
        private readonly Label _validation;
        private readonly Label _message;
        private readonly Button _modeButton;
        private readonly Panel _body;
        private bool _yamlMode;

        /// <param name="schema">Schema of the whole file, or null to edit it only as YAML</param>
        /// <param name="showValidation">List schema problems of the file and the files it includes</param>
        public FileEditor(SettingsSession session, SettingsFile file, SchemaNode schema, ToolTip toolTip, bool showValidation)
        {
            _session = session;
            _file = file;
            _schema = schema;
            _showValidation = showValidation;
            _fields = new SchemaFields(session, toolTip, ShowEditError);
            _yamlMode = schema == null;

            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Dock = DockStyle.Top;

            var toolbar = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Top, Margin = Padding.Empty };
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _validation = PageLayout.CreateErrorLabel();
            _modeButton = PageLayout.CreateButton("Edit YAML");
            _modeButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _modeButton.Visible = schema != null;
            _modeButton.Click += (sender, e) => ToggleMode();
            toolbar.Controls.Add(_validation, 0, 0);
            toolbar.Controls.Add(_modeButton, 1, 0);

            _message = PageLayout.CreateErrorLabel();
            _body = new Panel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, Margin = Padding.Empty };

            var stack = PageLayout.CreateStack();
            stack.Margin = Padding.Empty;
            PageLayout.Add(stack, toolbar);
            PageLayout.Add(stack, _message);
            PageLayout.Add(stack, _body);
            Controls.Add(stack);

            file.Changed += OnFileChanged;
            file.Reloaded += OnFileReloaded;
            if (showValidation)
                session.FilesChanged += OnFilesChanged;

            Rebuild();
            UpdateState();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _file.Changed -= OnFileChanged;
                _file.Reloaded -= OnFileReloaded;
                _session.FilesChanged -= OnFilesChanged;
            }
            base.Dispose(disposing);
        }

        private void ToggleMode()
        {
            _yamlMode = !_yamlMode;
            Rebuild();
            UpdateState();
        }

        private void Rebuild()
        {
            if (_file.ParseError != null)
                _yamlMode = true;

            foreach (Control child in _body.Controls.Cast<Control>().ToList())
                child.Dispose();

            _body.Controls.Add(_yamlMode ? CreateYamlEditor() : _fields.Build(_schema, _file, Array.Empty<string>()));
        }

        private Control CreateYamlEditor()
        {
            // The text box needs CRLF line breaks. Files with LF line breaks get them back when the text is applied.
            bool usesCrLf = _file.Text.Contains("\r\n");
            var editor = new TextBox
            {
                Multiline = true,
                AcceptsReturn = true,
                WordWrap = false,
                ScrollBars = ScrollBars.Both,
                MaxLength = 0,
                Font = new Font("Consolas", 10f),
                Dock = DockStyle.Top,
                Height = PageLayout.Scale(480),
                Text = _file.Text.ReplaceLineEndings("\r\n")
            };
            editor.TextChanged += (sender, e) => _file.SetText(usesCrLf ? editor.Text : editor.Text.ReplaceLineEndings("\n"));
            return editor;
        }

        private void ShowEditError(Exception error)
        {
            _message.Text = error.Message;
            _message.Visible = true;
        }

        private void OnFileChanged(object sender, EventArgs e)
        {
            UpdateState();
        }

        private void OnFileReloaded(object sender, EventArgs e)
        {
            Rebuild();
            UpdateState();
        }

        private void OnFilesChanged(object sender, EventArgs e)
        {
            UpdateValidation();
        }

        private void UpdateState()
        {
            _message.Text = _file.ParseError;
            _message.Visible = _file.ParseError != null;
            _modeButton.Text = _yamlMode ? "Show form" : "Edit YAML";
            _modeButton.Enabled = _file.ParseError == null;
            UpdateValidation();
        }

        private void UpdateValidation()
        {
            // A parse error is already shown below the toolbar.
            List<string> problems = _showValidation && _file.ParseError == null ? _session.Validate(_file) : new List<string>();
            _validation.Text = "Check these settings:" + string.Concat(problems.Select(problem => Environment.NewLine + "• " + problem));
            _validation.Visible = problems.Count > 0;
        }
    }
}
