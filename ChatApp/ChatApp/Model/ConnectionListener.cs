using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;

using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading;
using ChatApp.Model;
using System.Net.Cache;
using System.Linq.Expressions;
using System.Diagnostics;



namespace ChatApp.Model
{

    public  class ConnectionListener
    {
        private TcpListener? _listener;



        public event Action<string, TcpClient?> InviteReceived = delegate { };

        public void Start(int port, CancellationToken ct)
        {
            _listener = new TcpListener(IPAddress.Any, port);
            _listener.Start();

            Task.Run(async () =>
            {
                while (!ct.IsCancellationRequested)
                {
                    TcpClient client;
                    try
                    {
                        client = await _listener.AcceptTcpClientAsync(ct);
                    }
                    catch (OperationCanceledException)
                    {
                        break; // stopp/avbryt
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"Listener accept failed: {ex}");
                        break;
                    }

                    _ = HandleIncoming(client, ct);
                }
            }, ct);

        }

        private async Task HandleIncoming(TcpClient client, CancellationToken ct)
        {
            try
            {
                var ns = client.GetStream();
                var reader = new StreamReader(ns, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, bufferSize: 1024, leaveOpen: true);
                var line = await reader.ReadLineAsync(ct);
                if (line is null)
                {
                    client.Close();
                    return;
                }
                var req = JsonSerializer.Deserialize<Request>(line, Protocol.JsonOptions);
                if (req is null || !string.Equals(req.Type, "invite", StringComparison.OrdinalIgnoreCase))
                {
                    client.Close();
                    return;
                }

                InviteReceived?.Invoke(req.Name, client);
            }
            catch (JsonException ex)
            {
                Debug.WriteLine($"Failed to parse invite JSON: {ex}");
                try { client.Close(); } catch (Exception closeEx) { Debug.WriteLine($"Error closing client after parse failure: {closeEx}"); }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error handling incoming connection: {ex}");
                try { client.Close(); } catch (Exception closeEx) { Debug.WriteLine($"Error closing client after handling failure: {closeEx}"); }
            }
        }

       public void Stop()
        {
            try
            {
                _listener?.Stop();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Listener stop failed: {ex}");
            }   
        }
    }
    
   
}
