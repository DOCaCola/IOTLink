using IOTLinkAPI.Configs;
using MQTTnet;
using MQTTnet.Client;
using MQTTnet.Client.Options;
using System;
using System.Threading;
using System.Threading.Tasks;
using YamlDotNet.Serialization;

namespace IOTLinkSettings
{
    /// <summary>
    /// Connects once to the broker described by unsaved engine settings.
    /// </summary>
    internal static class MqttConnectionTest
    {
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

        public static async Task<(bool Success, string Message)> RunAsync(string engineYaml)
        {
            try
            {
                object settings = new DeserializerBuilder().Build().Deserialize<object>(engineYaml);
                MqttConfig config = MqttConfig.FromConfiguration(Configuration.BuildConfiguration(null, settings)?.GetValue("mqtt"));
                MqttClientOptionsBuilder builder = MqttConnectionOptions.CreateBuilder(config, out string error);
                if (builder == null)
                    return (false, error);

                // A separate client ID keeps the broker from disconnecting the running service,
                // and a clean session leaves no stored session behind.
                string clientId = (string.IsNullOrEmpty(config.ClientId) ? Environment.MachineName : config.ClientId) + "-settings-test";
                IMqttClientOptions options = builder.WithClientId(clientId).WithCleanSession().Build();

                using IMqttClient client = new MqttFactory().CreateMqttClient();
                using var timeout = new CancellationTokenSource(Timeout);
                await client.ConnectAsync(options, timeout.Token);
                await client.DisconnectAsync();
                return (true, $"Connected to {MqttConnectionOptions.GetBrokerInfo(config)}.");
            }
            catch (OperationCanceledException)
            {
                return (false, $"The broker did not answer within {Timeout.TotalSeconds} seconds.");
            }
            catch (Exception ex)
            {
                string details = ex.InnerException == null ? ex.Message : $"{ex.Message} {ex.InnerException.Message}";
                return (false, details);
            }
        }
    }
}
