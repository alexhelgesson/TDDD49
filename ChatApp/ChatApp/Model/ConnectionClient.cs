using System;
using System.CodeDom;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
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
using ChatApp.Model;



namespace ChatApp.Model
{
   
    public sealed class ConnectionClient
    {
        public async Task<(Response, TcpClient?)> SendInviteAsync(string ip, int port, string myName, TimeSpan timeout, CancellationToken ct = default)
        {

            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
            linked.CancelAfter(timeout);

            var client = new TcpClient();
            try
            {
                await client.ConnectAsync(IPAddress.Parse(ip), port, linked.Token);

                var ns = client.GetStream();
                var writer = new StreamWriter(ns, Encoding.UTF8, 1024, leaveOpen: true) { AutoFlush = true };
                var reader = new StreamReader(ns, Encoding.UTF8, false, 1024, leaveOpen: true);

                var req = new Request { Type = "invite", Name = myName };
                await writer.WriteLineAsync(JsonSerializer.Serialize(req, Protocol.JsonOptions));

                var line = await reader.ReadLineAsync(linked.Token);
                if (string.IsNullOrWhiteSpace(line))
                    throw new IOException("Peer closed before responding");

                var resp = JsonSerializer.Deserialize<Response>(line, Protocol.JsonOptions)
                        ?? throw new InvalidDataException("invalid JSON response");

                if (!resp.Accepted)
                {
                    client.Close();
                    return (resp, null);
                }

                return (resp, client);
            }
            catch (OperationCanceledException ex)
            {
                client.Close();
                throw new ChatAppException("Invite timed out.", ex);
            }
            catch (SocketException ex)
            {
                client.Close();
                throw new ChatAppException("Unable to reach peer.", ex);
            }
            catch (FormatException ex)
            {
                client.Close();
                throw new ChatAppException("Invalid IP address format.", ex);
            }
            catch (Exception ex)
            {
                client.Close();
                throw new ChatAppException("Failed to send invite.", ex);
            }
        }
    }
}
