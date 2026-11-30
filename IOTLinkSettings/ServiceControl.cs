using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;
using System.ServiceProcess;
using System.Threading.Tasks;

namespace IOTLinkSettings
{
    /// <summary>
    /// Starts and stops the IOT Link Windows service, asking for administrator rights when needed.
    /// </summary>
    internal static class ServiceControl
    {
        public const string ServiceName = "IOTLink";

        /// <summary>
        /// Command-line switch the elevated copy of this program receives, followed by start, stop or restart.
        /// </summary>
        public const string ElevatedSwitch = "--service";

        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

        public static bool IsElevated { get; } =
            new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

        /// <summary>
        /// Current state, or null when the service is not installed.
        /// </summary>
        public static ServiceControllerStatus? GetStatus()
        {
            using var controller = new ServiceController(ServiceName);
            try
            {
                return controller.Status;
            }
            catch (InvalidOperationException)
            {
                return null;
            }
        }

        /// <param name="action">start, stop or restart</param>
        public static Task RunAsync(string action)
        {
            return Task.Run(() =>
            {
                int exitCode;
                if (IsElevated)
                {
                    exitCode = Execute(action);
                }
                else
                {
                    var startInfo = new ProcessStartInfo(Environment.ProcessPath, $"{ElevatedSwitch} {action}")
                    {
                        UseShellExecute = true,
                        Verb = "runas"
                    };
                    try
                    {
                        using Process process = Process.Start(startInfo);
                        process.WaitForExit();
                        exitCode = process.ExitCode;
                    }
                    catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
                    {
                        throw new OperationCanceledException("Administrator rights were not granted.", ex);
                    }
                }

                if (exitCode != 0)
                    throw new InvalidOperationException($"The IOT Link service did not {action} within {Timeout.TotalSeconds} seconds. Check the logs for details.");
            });
        }

        /// <summary>
        /// Perform the action in this process. Returns 0 on success.
        /// </summary>
        public static int Execute(string action)
        {
            using var controller = new ServiceController(ServiceName);
            try
            {
                if (action is "stop" or "restart")
                {
                    if (controller.Status is not (ServiceControllerStatus.Stopped or ServiceControllerStatus.StopPending))
                        controller.Stop();
                    controller.WaitForStatus(ServiceControllerStatus.Stopped, Timeout);
                }

                if (action is "start" or "restart")
                {
                    if (controller.Status is not (ServiceControllerStatus.Running or ServiceControllerStatus.StartPending))
                        controller.Start();
                    controller.WaitForStatus(ServiceControllerStatus.Running, Timeout);
                }
                return 0;
            }
            catch (Exception ex) when (ex is System.ServiceProcess.TimeoutException or InvalidOperationException)
            {
                return 1;
            }
        }
    }
}
