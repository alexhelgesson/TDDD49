
using System;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace ChatApp.Model
{
   
    public sealed class NetworkService
    {
        private readonly ConnectionListener _listener = new();
        private readonly ConnectionClient _client = new();
        private bool _isListening;

        public event Action<string, TcpClient?> InviteReceived = delegate { };

        public bool IsListening => _isListening;

        public void StartListening(int port, CancellationToken ct)
        {
            if (port <= 0 || port > 65535)
            {
                throw new ChatAppException("Port must be between 1 and 65535.");
            }

            if (_isListening)
            {
                throw new ChatAppException("Already listening on a port.");
            }

            try
            {
                _listener.InviteReceived += RelayInvite;
                _listener.Start(port, ct);
                _isListening = true;
            }
            catch (OperationCanceledException)
            {
                StopListening();
                throw;
            }
            catch (Exception ex)
            {
                StopListening();
                throw new ChatAppException("Failed to start listening.", ex);
            }
        }

        public void StopListening()
        {
            if (!_isListening) return;

            _listener.InviteReceived -= RelayInvite;
            _listener.Stop();
            _isListening = false;
        }

        public async Task<(Response response, TcpClient? client)> SendInviteAsync(string ip, int port, string myName, TimeSpan timeout, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(myName))
            {
                throw new ChatAppException("Name is required before sending an invite.");
            }

            try
            {
                return await _client.SendInviteAsync(ip, port, myName, timeout, ct);
            }
            catch (ChatAppException)
            {
                throw;
            }
            catch (OperationCanceledException ex)
            {
                throw new ChatAppException("Invite timed out.", ex);
            }
            catch (SocketException ex)
            {
                throw new ChatAppException("No peer listening on the target IP/port.", ex);
            }
            catch (FormatException ex)
            {
                throw new ChatAppException("Invalid IP address.", ex);
            }
            catch (Exception ex)
            {
                throw new ChatAppException("Failed to send invite.", ex);
            }
        }

        private void RelayInvite(string peerName, TcpClient? client) => InviteReceived(peerName, client);
    }
}
