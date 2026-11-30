using IOTLinkSettings.UI;
using System;
using System.IO;
using System.Windows.Forms;

namespace IOTLinkSettings
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length == 2 && args[0] == ServiceControl.ElevatedSwitch)
                return ServiceControl.Execute(args[1]);

            ApplicationConfiguration.Initialize();
            SettingsSession session;
            try
            {
                session = SettingsSession.Load();
            }
            catch (FileNotFoundException ex)
            {
                MessageBox.Show(ex.Message, MainForm.Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }

            Application.Run(new MainForm(session));
            return 0;
        }
    }
}
