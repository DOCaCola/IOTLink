using IOTLinkAPI.Helpers;
using IOTLinkAPI.Platform.WebSocket;
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Windows.Forms;

namespace IOTLinkSettings.UI
{
    /// <summary>
    /// Service state with start and stop controls, and the MQTT and agent state reported by the running service.
    /// </summary>
    internal sealed class StatusPage : UserControl
    {
        private const int BCM_SETSHIELD = 0x160C;

        private readonly ServiceStatusClient _client = new ServiceStatusClient();
        private readonly Timer _timer = new Timer { Interval = 2000 };
        private readonly Label _serviceState = CreateValueLabel();
        private readonly Label _version = CreateValueLabel();
        private readonly Label _mqttState = CreateValueLabel();
        private readonly Label _broker = CreateValueLabel();
        private readonly Label _topicPrefix = CreateValueLabel();
        private readonly Label _agents = CreateValueLabel();
        private readonly Button _start = PageLayout.CreateButton("Start");
        private readonly Button _stop = PageLayout.CreateButton("Stop");
        private readonly Button _restart = PageLayout.CreateButton("Restart");
        private bool _busy;

        public StatusPage()
        {
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Dock = DockStyle.Top;

            Button openLogs = PageLayout.CreateButton("Open logs");
            openLogs.Click += (sender, e) => OpenFolder(PathHelper.LogsPath());
            Button openData = PageLayout.CreateButton("Open data folder");
            openData.Click += (sender, e) => OpenFolder(PathHelper.BaseDataPath());

            var serviceButtons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, PageLayout.Scale(6), 0, 0) };
            foreach (var (button, action) in new[] { (_start, "start"), (_stop, "stop"), (_restart, "restart") })
            {
                // The system draws the administrator shield only on buttons with the system style.
                if (!ServiceControl.IsElevated)
                {
                    button.FlatStyle = FlatStyle.System;
                    button.HandleCreated += (sender, e) => SendMessage(button.Handle, BCM_SETSHIELD, IntPtr.Zero, (IntPtr)1);
                }
                button.Click += (sender, e) => RunServiceAction(action);
                serviceButtons.Controls.Add(button);
            }

            var stack = PageLayout.CreateStack();
            PageLayout.Add(stack, PageLayout.CreateHeader("Status", null, openLogs, openData));
            PageLayout.Add(stack, PageLayout.CreateSection("Service", CreateTable(("State", _serviceState), ("Version", _version), (null, serviceButtons))));
            PageLayout.Add(stack, PageLayout.CreateSection("MQTT", CreateTable(("Connection", _mqttState), ("Broker", _broker), ("Topic prefix", _topicPrefix))));
            PageLayout.Add(stack, PageLayout.CreateSection("Agents", CreateTable(("Connected users", _agents))));
            Controls.Add(stack);

            ShowServiceStatus(null);
            UpdateServiceState();
            _client.StatusReceived += ShowServiceStatus;
            _client.Start();
            _timer.Tick += (sender, e) => UpdateServiceState();
            _timer.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Dispose();
                _client.Dispose();
            }
            base.Dispose(disposing);
        }

        private async void RunServiceAction(string action)
        {
            _busy = true;
            UpdateServiceState();
            try
            {
                await ServiceControl.RunAsync(action);
            }
            catch (OperationCanceledException)
            {
                // The user declined the administrator prompt.
            }
            catch (InvalidOperationException ex)
            {
                MessageBox.Show(FindForm(), ex.Message, MainForm.Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            _busy = false;
            UpdateServiceState();
        }

        private void UpdateServiceState()
        {
            ServiceControllerStatus? status = ServiceControl.GetStatus();
            _serviceState.Text = status switch
            {
                null => "Not installed",
                ServiceControllerStatus.Running => "Running",
                ServiceControllerStatus.Stopped => "Stopped",
                ServiceControllerStatus.StartPending => "Starting",
                ServiceControllerStatus.StopPending => "Stopping",
                _ => status.ToString()
            };
            _start.Enabled = !_busy && status == ServiceControllerStatus.Stopped;
            _stop.Enabled = !_busy && status == ServiceControllerStatus.Running;
            _restart.Enabled = !_busy && status == ServiceControllerStatus.Running;
        }

        private void ShowServiceStatus(ServiceStatus status)
        {
            if (status == null)
            {
                const string unknown = "Unknown";
                _version.Text = unknown;
                _mqttState.Text = unknown;
                _broker.Text = unknown;
                _topicPrefix.Text = unknown;
                _agents.Text = unknown;
                return;
            }

            _version.Text = status.Version;
            _mqttState.Text = status.MqttConnected ? "Connected" : "Not connected";
            _broker.Text = status.Broker ?? "Not configured";
            _topicPrefix.Text = status.TopicPrefix;
            _agents.Text = status.Agents.Count == 0 ? "No agent connected" : string.Join(Environment.NewLine, status.Agents);
        }

        private static void OpenFolder(string path)
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
        }

        private static Label CreateValueLabel()
        {
            return new Label { AutoSize = true, Margin = new Padding(3, 3, 3, PageLayout.Scale(4)) };
        }

        private static TableLayoutPanel CreateTable(params (string Label, Control Value)[] rows)
        {
            var table = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, PageLayout.Scale(140)));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (var (label, value) in rows)
            {
                int row = table.RowCount++;
                table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                if (label != null)
                    table.Controls.Add(new Label { Text = label, AutoSize = true, ForeColor = PageLayout.DescriptionColor, Margin = new Padding(3, 3, 3, PageLayout.Scale(4)) }, 0, row);
                table.Controls.Add(value, 1, row);
            }
            return table;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    }
}
