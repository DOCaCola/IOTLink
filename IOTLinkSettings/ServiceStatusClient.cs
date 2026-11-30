using IOTLink.Platform.WebSocket;
using IOTLinkAPI.Platform.WebSocket;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace IOTLinkSettings
{
    /// <summary>
    /// Polls the running service for its MQTT and agent state over the local WebSocket.
    /// </summary>
    internal sealed class ServiceStatusClient : IDisposable
    {
        private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

        private readonly CancellationTokenSource _stop = new CancellationTokenSource();
        private readonly SynchronizationContext _context = SynchronizationContext.Current;

        /// <summary>
        /// Raised on the creating thread with the latest status, or null when the service cannot be reached.
        /// </summary>
        public event Action<ServiceStatus> StatusReceived;

        public void Start()
        {
            _ = RunAsync(_stop.Token);
        }

        public void Dispose()
        {
            _stop.Cancel();
        }

        private async Task RunAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    using var socket = new ClientWebSocket();
                    await socket.ConnectAsync(new Uri(WebSocketEndpoint.URI), token);
                    Task receiving = ReceiveAsync(socket, token);
                    while (socket.State == WebSocketState.Open && !receiving.IsCompleted)
                    {
                        await SendStatusRequestAsync(socket, token);
                        await Task.WhenAny(receiving, Task.Delay(PollInterval, token));
                    }
                    await receiving;
                }
                catch (Exception) when (!token.IsCancellationRequested)
                {
                    // The service is stopped or restarting. Try again after the poll interval.
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                Report(null);
                try
                {
                    await Task.Delay(PollInterval, token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }

        private static Task SendStatusRequestAsync(ClientWebSocket socket, CancellationToken token)
        {
            var request = new
            {
                messageType = MessageType.CLIENT_REQUEST,
                content = new { type = RequestTypeClient.REQUEST_SERVICE_STATUS, data = new { } }
            };
            byte[] payload = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(request));
            return socket.SendAsync(payload, WebSocketMessageType.Text, true, token);
        }

        private async Task ReceiveAsync(ClientWebSocket socket, CancellationToken token)
        {
            var buffer = new byte[4096];
            while (socket.State == WebSocketState.Open)
            {
                using var message = new MemoryStream();
                WebSocketReceiveResult result;
                do
                {
                    result = await socket.ReceiveAsync(buffer, token);
                    if (result.MessageType == WebSocketMessageType.Close)
                        return;
                    message.Write(buffer, 0, result.Count);
                } while (!result.EndOfMessage);

                // The service also broadcasts agent requests to every connection. Only status responses matter here.
                JObject json = JObject.Parse(Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length));
                if (json.Value<int>("messageType") == (int)MessageType.SERVER_RESPONSE &&
                    json["content"]?.Value<int>("type") == (int)ResponseTypeServer.RESPONSE_SERVICE_STATUS)
                {
                    Report(json["content"]["data"].ToObject<ServiceStatus>());
                }
            }
        }

        private void Report(ServiceStatus status)
        {
            _context.Post(_ => StatusReceived?.Invoke(status), null);
        }
    }
}
