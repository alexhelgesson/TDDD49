
using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace ChatApp.Model
{
    public class NetworkService
    {
        private TcpListener _listener = null!;
        private TcpClient _client = null!;
        private NetworkStream _stream = null!;

        public event Action<string> MessageReceived = null!;
        public event Action<string> ConnectionStatusChanged = null!;

        public async Task StartListening(int port)
        {
            try
            {
                _listener = new TcpListener(IPAddress.Any, port);
                _listener.Start();
                ConnectionStatusChanged?.Invoke("Listening for connections...");
                _client = await _listener.AcceptTcpClientAsync();
                _stream = _client.GetStream();
                ConnectionStatusChanged?.Invoke("Connection established!");
                await Task.Run(() => ReceiveMessages());
            }
            catch (Exception ex)
            {
                ConnectionStatusChanged?.Invoke($"Error: {ex.Message}");
            }
        }

        public async Task Connect(string ipAddress, int port)
        {
            try
            {
                _client = new TcpClient();
                await _client.ConnectAsync(ipAddress, port);
                _stream = _client.GetStream();
                ConnectionStatusChanged?.Invoke("Connection established!");
                await Task.Run(() => ReceiveMessages());
            }
            catch (Exception ex)
            {
                ConnectionStatusChanged?.Invoke($"Error: {ex.Message}");
            }
        }

        private async Task ReceiveMessages()
        {
            var buffer = new byte[4096];
            while (true)
            {
                try
                {
                    var bytesRead = await _stream.ReadAsync(buffer, 0, buffer.Length);
                    if (bytesRead == 0) continue;
                    var message = Encoding.UTF8.GetString(buffer, 0, bytesRead);
                    MessageReceived?.Invoke(message);
                }
                catch (Exception ex)
                {
                    ConnectionStatusChanged?.Invoke($"Connection lost: {ex.Message}");
                    break;
                }
            }
        }

        public async Task SendMessage(string message)
        {
            if (_stream == null) return;
            var buffer = Encoding.UTF8.GetBytes(message);
            await _stream.WriteAsync(buffer, 0, buffer.Length);
        }
    }
}
