using System.Collections.Generic;

namespace IOTLinkAPI.Platform.WebSocket
{
    /// <summary>
    /// Service state reported to local clients in response to REQUEST_SERVICE_STATUS.
    /// </summary>
    public class ServiceStatus
    {
        public string Version { get; set; }

        public bool MqttConnected { get; set; }

        /// <summary>
        /// Configured broker, or null when the MQTT configuration cannot connect.
        /// </summary>
        public string Broker { get; set; }

        public string TopicPrefix { get; set; }

        /// <summary>
        /// Users whose agents are connected.
        /// </summary>
        public List<string> Agents { get; set; }
    }
}
