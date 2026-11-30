using IOTLinkAPI.Helpers;
using System;
using System.IO;
using System.Windows.Forms;

namespace IOTLinkSettings.UI
{
    /// <summary>
    /// Installed add-ons with switches to turn them on or off.
    /// </summary>
    internal sealed class AddonsPage : UserControl
    {
        private static readonly string[] EnabledPath = { "enabled" };

        private readonly SettingsSession _session;
        private readonly ListView _list;

        public AddonsPage(SettingsSession session, Action<AddonEntry> openSettings)
        {
            _session = session;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Dock = DockStyle.Top;

            _list = new ListView
            {
                View = View.Details,
                CheckBoxes = true,
                FullRowSelect = true,
                MultiSelect = false,
                HeaderStyle = ColumnHeaderStyle.Nonclickable,
                Dock = DockStyle.Top,
                Height = PageLayout.Scale(240)
            };
            _list.Columns.Add("Add-on", PageLayout.Scale(200));
            _list.Columns.Add("ID", PageLayout.Scale(150));
            _list.Columns.Add("Compatible", PageLayout.Scale(200));
            _list.Columns.Add("Folder", PageLayout.Scale(160));
            _list.ItemActivate += (sender, e) =>
            {
                var addon = (AddonEntry)_list.SelectedItems[0].Tag;
                if (addon.Config != null)
                    openSettings(addon);
            };

            var stack = PageLayout.CreateStack();
            PageLayout.Add(stack, PageLayout.CreateHeader("Add-ons",
                "Turn add-ons on or off. Changes apply after the IOT Link service restarts. Double-click an add-on to open its settings."));
            PageLayout.Add(stack, _list);
            Controls.Add(stack);

            Populate();
            _list.ItemCheck += OnItemCheck;
            _list.ItemChecked += OnItemChecked;
            foreach (AddonEntry addon in session.Addons)
                addon.Manifest.Reloaded += OnManifestReloaded;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (AddonEntry addon in _session.Addons)
                    addon.Manifest.Reloaded -= OnManifestReloaded;
            }
            base.Dispose(disposing);
        }

        private void Populate()
        {
            _list.ItemChecked -= OnItemChecked;
            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (AddonEntry addon in _session.Addons)
            {
                var item = new ListViewItem(addon.Name) { Tag = addon };
                item.SubItems.Add(addon.Id);
                item.SubItems.Add(DescribeCompatibility(addon.Manifest));
                item.SubItems.Add(Path.GetFileName(addon.Directory));
                item.Checked = addon.Manifest.ParseError == null && bool.TryParse(addon.Manifest.Document.GetValue(EnabledPath), out bool enabled) && enabled;
                _list.Items.Add(item);
            }
            _list.EndUpdate();
            _list.ItemChecked += OnItemChecked;
        }

        private static string DescribeCompatibility(SettingsFile manifest)
        {
            if (manifest.ParseError != null)
                return "addon.yaml is not valid YAML";

            // An empty bound means no limit, as when the service reads addon.yaml.
            string minimum = manifest.Document.GetValue(new[] { "minApiVersion" }) ?? string.Empty;
            string maximum = manifest.Document.GetValue(new[] { "maxApiVersion" }) ?? string.Empty;
            if (AssemblyHelper.CheckAssemblyVersion(minimum, maximum))
                return "Yes";
            return $"No, needs API {(minimum.Length > 0 ? minimum : "any")} to {(maximum.Length > 0 ? maximum : "any")}";
        }

        private void OnItemCheck(object sender, ItemCheckEventArgs e)
        {
            // The switch is written into addon.yaml, which cannot be edited while it is not valid YAML.
            var addon = (AddonEntry)_list.Items[e.Index].Tag;
            if (addon.Manifest.ParseError != null)
                e.NewValue = e.CurrentValue;
        }

        private void OnItemChecked(object sender, ItemCheckedEventArgs e)
        {
            var addon = (AddonEntry)e.Item.Tag;
            addon.Manifest.Edit(document => document.SetValue(EnabledPath, e.Item.Checked ? "true" : "false"));
        }

        private void OnManifestReloaded(object sender, EventArgs e)
        {
            Populate();
        }
    }
}
