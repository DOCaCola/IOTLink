using IOTLinkAPI.Helpers;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.ServiceProcess;
using System.Windows.Forms;

namespace IOTLinkSettings.UI
{
    internal sealed class MainForm : Form
    {
        public const string Title = "IOT Link Settings";

        private readonly SettingsSession _session;
        private readonly ToolTip _toolTip = new ToolTip();
        private readonly TreeView _navigation;
        private readonly Panel _content;
        private readonly Label _unsaved;
        private readonly Button _save;
        private readonly Button _revert;
        private readonly Dictionary<AddonEntry, TreeNode> _addonNodes = new Dictionary<AddonEntry, TreeNode>();

        public MainForm(SettingsSession session)
        {
            _session = session;
            PageLayout.Dpi = DeviceDpi;

            Text = Title;
            Font = SystemFonts.MessageBoxFont;
            Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath);
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(PageLayout.Scale(1000), PageLayout.Scale(720));
            MinimumSize = new Size(PageLayout.Scale(720), PageLayout.Scale(480));

            _navigation = new TreeView
            {
                Dock = DockStyle.Fill,
                HideSelection = false,
                FullRowSelect = true,
                ShowLines = false,
                ItemHeight = PageLayout.Scale(26),
                Margin = Padding.Empty
            };
            _navigation.Nodes.Add(CreateNode("Status", () => new StatusPage()));
            _navigation.Nodes.Add(CreateNode("MQTT and logging", CreateEnginePage));
            TreeNode addonsNode = CreateNode("Add-ons", () => new AddonsPage(_session, addon => _navigation.SelectedNode = _addonNodes[addon]));
            foreach (AddonEntry addon in session.Addons.Where(addon => addon.Config != null))
            {
                TreeNode node = CreateNode(addon.Name, () => CreateFilePage(addon.Config, addon.Name, addon.Config.Path));
                _addonNodes.Add(addon, node);
                addonsNode.Nodes.Add(node);
            }
            _navigation.Nodes.Add(addonsNode);
            _navigation.ExpandAll();
            _navigation.AfterSelect += (sender, e) => ShowPage((Func<Control>)e.Node.Tag);

            _content = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(PageLayout.Scale(16), PageLayout.Scale(12), PageLayout.Scale(16), PageLayout.Scale(12)) };

            _save = PageLayout.CreateButton("Save");
            _save.Click += (sender, e) => Save();
            _revert = PageLayout.CreateButton("Revert");
            _revert.Click += (sender, e) => Revert();
            _unsaved = new Label { AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = PageLayout.DescriptionColor };
            var bottomBar = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, Dock = DockStyle.Fill, Padding = new Padding(PageLayout.Scale(8)) };
            bottomBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bottomBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottomBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottomBar.Controls.Add(_unsaved, 0, 0);
            bottomBar.Controls.Add(_revert, 1, 0);
            bottomBar.Controls.Add(_save, 2, 0);

            var root = new TableLayoutPanel { ColumnCount = 2, RowCount = 2, Dock = DockStyle.Fill };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, PageLayout.Scale(220)));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.Controls.Add(_navigation, 0, 0);
            root.Controls.Add(_content, 1, 0);
            root.Controls.Add(bottomBar, 0, 1);
            root.SetColumnSpan(bottomBar, 2);
            Controls.Add(root);

            _session.FilesChanged += (sender, e) => UpdateUnsavedState();
            Activated += (sender, e) => ReloadFilesChangedOnDisk();
            FormClosing += OnFormClosing;
            UpdateUnsavedState();
            _navigation.SelectedNode = _navigation.Nodes[0];
        }

        private static TreeNode CreateNode(string text, Func<Control> createPage)
        {
            return new TreeNode(text) { Tag = createPage };
        }

        private void ShowPage(Func<Control> createPage)
        {
            _content.SuspendLayout();
            foreach (Control page in _content.Controls.Cast<Control>().ToList())
                page.Dispose();
            _content.AutoScrollPosition = Point.Empty;
            _content.Controls.Add(createPage());
            _content.ResumeLayout();
        }

        private Control CreateEnginePage()
        {
            Button test = PageLayout.CreateButton("Test connection");
            test.Click += async (sender, e) =>
            {
                test.Enabled = false;
                var (success, message) = await MqttConnectionTest.RunAsync(_session.Engine.Text);
                test.Enabled = true;
                MessageBox.Show(this, message, Title, MessageBoxButtons.OK, success ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            };
            return CreateFilePage(_session.Engine, "MQTT and logging", _session.Engine.Path, test);
        }

        private Control CreateFilePage(SettingsFile file, string title, string subtitle, params Control[] buttons)
        {
            var stack = PageLayout.CreateStack();
            PageLayout.Add(stack, PageLayout.CreateHeader(title, subtitle, buttons));
            PageLayout.Add(stack, new FileEditor(_session, file, file.Schema, _toolTip, showValidation: true));
            return stack;
        }

        private static string DisplayName(SettingsFile file)
        {
            return Path.GetRelativePath(PathHelper.BaseDataPath(), file.Path);
        }

        private List<SettingsFile> GetUnsavedFiles()
        {
            return _session.Files.Where(file => file.IsDirty).ToList();
        }

        private void UpdateUnsavedState()
        {
            List<SettingsFile> unsaved = GetUnsavedFiles();
            _unsaved.Text = unsaved.Count == 0 ? "No unsaved changes" : "Unsaved changes in " + string.Join(", ", unsaved.Select(DisplayName));
            _save.Enabled = unsaved.Count > 0;
            _revert.Enabled = unsaved.Count > 0;
        }

        /// <summary>
        /// Save all changed files. Returns false when nothing was saved because the user cancelled or a file could not be written.
        /// </summary>
        private bool Save()
        {
            List<SettingsFile> unsaved = GetUnsavedFiles();
            List<SettingsFile> unparsable = unsaved.Where(file => file.ParseError != null).ToList();
            if (unparsable.Count > 0)
            {
                ShowMessage("Fix the YAML errors in these files before saving:" + FormatList(unparsable.Select(DisplayName)), MessageBoxIcon.Error);
                return false;
            }

            List<string> problems = unsaved.SelectMany(file => _session.Validate(file).Select(problem => $"{DisplayName(file)}: {problem}")).Distinct().ToList();
            if (problems.Count > 0 && MessageBox.Show(this,
                    "Some settings are not valid:" + FormatList(problems) + Environment.NewLine + Environment.NewLine + "Save anyway?",
                    Title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                return false;
            }

            try
            {
                List<SettingsFile> changedOnDisk = unsaved.Where(file => file.ChangedOnDisk()).ToList();
                if (changedOnDisk.Count > 0)
                {
                    DialogResult answer = MessageBox.Show(this,
                        "These files were changed by another program after IOT Link Settings read them:" + FormatList(changedOnDisk.Select(DisplayName)) +
                        Environment.NewLine + Environment.NewLine + "Yes replaces them with your changes. No discards your changes to them and loads the new version.",
                        Title, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button3);
                    if (answer == DialogResult.Cancel)
                        return false;
                    if (answer == DialogResult.No)
                    {
                        foreach (SettingsFile file in changedOnDisk)
                            file.Reload();
                        unsaved = GetUnsavedFiles();
                    }
                }

                bool restartNeeded = unsaved.Any(file => file.NeedsRestartToApply());
                foreach (SettingsFile file in unsaved)
                    file.Save();

                if (restartNeeded && ServiceControl.GetStatus() == ServiceControllerStatus.Running &&
                    MessageBox.Show(this, "Some of the saved changes apply after the IOT Link service restarts. Restart it now?",
                        Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    RestartService();
                }
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                ShowMessage(ex.Message, MessageBoxIcon.Error);
                return false;
            }
        }

        private async void RestartService()
        {
            try
            {
                await ServiceControl.RunAsync("restart");
            }
            catch (OperationCanceledException)
            {
                // The user declined the administrator prompt.
            }
            catch (InvalidOperationException ex)
            {
                ShowMessage(ex.Message, MessageBoxIcon.Error);
            }
        }

        private void Revert()
        {
            if (MessageBox.Show(this, "Discard all unsaved changes?", Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            foreach (SettingsFile file in GetUnsavedFiles())
                file.Reload();
        }

        /// <summary>
        /// Pick up edits made in other programs to files without unsaved changes here.
        /// </summary>
        private void ReloadFilesChangedOnDisk()
        {
            foreach (SettingsFile file in _session.Files.Where(file => !file.IsDirty))
            {
                try
                {
                    if (file.ChangedOnDisk())
                        file.Reload();
                }
                catch (IOException)
                {
                    // Another program is writing the file. It is read again the next time the window is activated.
                }
            }
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (GetUnsavedFiles().Count == 0)
                return;

            DialogResult answer = MessageBox.Show(this, "Save your changes before closing?", Title, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            e.Cancel = answer == DialogResult.Cancel || (answer == DialogResult.Yes && !Save());
        }

        private void ShowMessage(string text, MessageBoxIcon icon)
        {
            MessageBox.Show(this, text, Title, MessageBoxButtons.OK, icon);
        }

        private static string FormatList(IEnumerable<string> lines)
        {
            return string.Concat(lines.Select(line => Environment.NewLine + "• " + line));
        }
    }
}
