using System.Windows.Forms;

namespace IOTLinkSettings.UI
{
    internal static class DialogButtons
    {
        /// <summary>
        /// OK and Cancel buttons, right-aligned, wired up as the form's accept and cancel buttons.
        /// </summary>
        public static Control Create(Form form, out Button ok)
        {
            ok = PageLayout.CreateButton("OK");
            ok.DialogResult = DialogResult.OK;
            Button cancel = PageLayout.CreateButton("Cancel");
            cancel.DialogResult = DialogResult.Cancel;
            form.AcceptButton = ok;
            form.CancelButton = cancel;

            var row = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                AutoSize = true,
                Dock = DockStyle.Fill,
                Margin = new Padding(0, PageLayout.Scale(8), 0, 0)
            };
            row.Controls.Add(cancel);
            row.Controls.Add(ok);
            return row;
        }
    }
}
