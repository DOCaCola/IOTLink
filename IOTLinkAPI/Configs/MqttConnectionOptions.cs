using MQTTnet.Client.Options;
using System;
using System.Collections.Generic;
using System.Security.Cryptography.X509Certificates;

namespace IOTLinkAPI.Configs
{
    /// <summary>
    /// Builds the broker connection options from the MQTT configuration.
    /// </summary>
    public static class MqttConnectionOptions
    {
        /// <summary>
        /// Create the client options builder for the configured broker.
        /// </summary>
        /// <param name="config">MQTT configuration</param>
        /// <param name="error">Reason the configuration cannot connect, or null</param>
        /// <returns>Options builder, or null when the configuration cannot connect</returns>
        public static MqttClientOptionsBuilder CreateBuilder(MqttConfig config, out string error)
        {
            bool tcp = config.TCP != null && config.TCP.Enabled;
            bool webSocket = config.WebSocket != null && config.WebSocket.Enabled;
            error = (tcp, webSocket) switch
            {
                (false, false) => "You need to configure TCP or WebSocket connection",
                (true, true) => "You need to disable TCP or WebSocket connection. Cannot use both together.",
                (true, false) when string.IsNullOrWhiteSpace(config.TCP.Hostname) => "MQTT TCP Hostname not configured yet.",
                (false, true) when string.IsNullOrWhiteSpace(config.WebSocket.URI) => "MQTT WebSocket URI not configured yet.",
                _ => null
            };
            if (error != null)
                return null;

            var builder = new MqttClientOptionsBuilder();
            if (config.Credentials != null && !string.IsNullOrWhiteSpace(config.Credentials.Username))
                builder.WithCredentials(config.Credentials.Username, config.Credentials.Password);

            if (tcp)
            {
                builder.WithTcpServer(config.TCP.Hostname, config.TCP.Port);
                if (config.TCP.Secure)
                    builder.WithTls(GetTlsOptions(config.TCP.TlsConfig));
            }
            else
            {
                builder.WithWebSocketServer(config.WebSocket.URI);
                if (config.WebSocket.Secure)
                    builder.WithTls(GetTlsOptions(config.WebSocket.TlsConfig));
            }

            builder.WithClientId(string.IsNullOrEmpty(config.ClientId) ? Environment.MachineName : config.ClientId);
            if (config.CleanSession)
                builder.WithCleanSession();

            if (config.KeepAlivePeriod > 0)
                builder.WithKeepAlivePeriod(TimeSpan.FromSeconds(config.KeepAlivePeriod));

            return builder;
        }

        /// <summary>
        /// Describe the configured broker for logs and status displays.
        /// </summary>
        public static string GetBrokerInfo(MqttConfig config)
        {
            if (config.WebSocket != null && config.WebSocket.Enabled)
            {
                if (config.WebSocket.Secure)
                    return string.Format("wss://{0}", config.WebSocket.URI);
                else
                    return string.Format("ws://{0}", config.WebSocket.URI);
            }

            if (config.TCP != null && config.TCP.Enabled)
            {
                if (config.TCP.Secure)
                    return string.Format("tls://{0}:{1}", config.TCP.Hostname, config.TCP.Port);
                else
                    return string.Format("tcp://{0}:{1}", config.TCP.Hostname, config.TCP.Port);
            }

            return "Unknown";
        }

        private static MqttClientOptionsBuilderTlsParameters GetTlsOptions(MqttConfig.TlsConfig tlsConfig)
        {
            return new MqttClientOptionsBuilderTlsParameters()
            {
                UseTls = true,
                AllowUntrustedCertificates = tlsConfig.AllowUntrustedCertificates,
                IgnoreCertificateChainErrors = tlsConfig.IgnoreCertificateChainErrors,
                IgnoreCertificateRevocationErrors = tlsConfig.IgnoreCertificateRevocationErrors,
                Certificates = GetCertificateList(tlsConfig)
            };
        }

        private static List<X509Certificate> GetCertificateList(MqttConfig.TlsConfig tlsConfig)
        {
            List<X509Certificate> certList = new List<X509Certificate>();
            if (!string.IsNullOrWhiteSpace(tlsConfig.CACertificate))
            {
                X509Certificate caCert = X509Certificate.CreateFromCertFile(tlsConfig.CACertificate);
                certList.Add(caCert);
            }

            if (!string.IsNullOrWhiteSpace(tlsConfig.ClientCertificate))
            {
                X509Certificate clientCert;

                if (string.IsNullOrWhiteSpace(tlsConfig.ClientCertificatePassword))
                    clientCert = new X509Certificate2(tlsConfig.ClientCertificate);
                else
                    clientCert = new X509Certificate2(tlsConfig.ClientCertificate, tlsConfig.ClientCertificatePassword);

                certList.Add(clientCert);
            }

            return certList;
        }
    }
}
