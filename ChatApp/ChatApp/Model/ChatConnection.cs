using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;

namespace ChatApp.Model
{
    /// <summary>
    /// Håller i en etablerad TCP-anslutning efter att inbjudan accepterats.
    /// I labb 2 ansvarar den för att skicka/ta emot textmeddelanden som JSON.
    /// </summary>
    public sealed class ChatConnection : IDisposable
    {
        private readonly TcpClient _client;
        private readonly StreamReader _reader;
        private readonly StreamWriter _writer;
        private readonly CancellationTokenSource _cts = new();

        public string RemoteName { get; }

        public ChatConnection(TcpClient client, string remoteName)
        {
            _client = client ?? throw new ArgumentNullException(nameof(client));
            RemoteName = remoteName;

            var ns = _client.GetStream();
            _reader = new StreamReader(ns, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, bufferSize: 1024, leaveOpen: true);
            _writer = new StreamWriter(ns, Encoding.UTF8, 1024, leaveOpen: true)
            {
                AutoFlush = true
            };
        }

        /// <summary>
        /// Skickar ett textmeddelande till den andra klienten.
        /// </summary>
        public async Task SendMessageAsync(ChatMessage message, CancellationToken ct)
        {
            if (message is null) throw new ArgumentNullException(nameof(message));

            ct.ThrowIfCancellationRequested();

            var json = JsonSerializer.Serialize(message, Protocol.JsonOptions);
            await _writer.WriteLineAsync(json);
        }

        /// <summary>
        /// Skickar ett "buzz"-meddelande till den andra klienten (Labb 4).
        /// </summary>
        public async Task SendBuzzAsync(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();

            var payload = new { Type = "buzz" };
            var json = JsonSerializer.Serialize(payload, Protocol.JsonOptions);
            await _writer.WriteLineAsync(json);
        }

        /// <summary>
        /// Läser kontinuerligt från anslutningen tills peer kopplar ner eller token avbryts.
        /// Textmeddelanden vidarebefordras via <paramref name="onMessage" /> och
        /// "buzz"-signaler vidarebefordras via <paramref name="onBuzz" />.
        /// När anslutningen bryts anropas <paramref name="onDisconnected" />.
        /// </summary>
        public async Task RunReceiveLoopAsync(Action<ChatMessage> onMessage, Action onBuzz, Action onDisconnected, CancellationToken ct)
        {
            if (onMessage is null) throw new ArgumentNullException(nameof(onMessage));
            if (onBuzz is null) throw new ArgumentNullException(nameof(onBuzz));
            if (onDisconnected is null) throw new ArgumentNullException(nameof(onDisconnected));

            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token, ct);
            var token = linkedCts.Token;
            var disconnectedCalled = false;

            try
            {
                while (!token.IsCancellationRequested)
                {
                    string? line;
                    try
                    {
                        line = await _reader.ReadLineAsync(token);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }

                    // null innebär att motparten stängt anslutningen
                    if (line is null)
                    {
                        disconnectedCalled = true;
                        onDisconnected();
                        break;
                    }

                    try
                    {
                        using var doc = JsonDocument.Parse(line);
                        var root = doc.RootElement;
                        if (!root.TryGetProperty("type", out var typeProp))
                        {
                            continue;
                        }

                        var type = typeProp.GetString();
                        if (string.Equals(type, "message", StringComparison.OrdinalIgnoreCase))
                        {
                            var msg = root.Deserialize<ChatMessage>(Protocol.JsonOptions);
                            if (msg is null)
                            {
                                continue;
                            }
                            onMessage(msg);
                        }
                        else if (string.Equals(type, "buzz", StringComparison.OrdinalIgnoreCase))
                        {
                            onBuzz();
                        }
                        else
                        {
                            // Okänd typ – ignorera.
                            continue;
                        }
                    }
                    catch (JsonException ex)
                    {
                        Debug.WriteLine($"Invalid JSON payload ignored: {ex}");
                        // Felaktigt JSON-paket – ignorera men låt anslutningen leva.
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"Unexpected error while parsing incoming payload: {ex}");
                        // Unknown error while parsing; keep the connection alive.
                    }
                }
            }
            finally
            {
                if (!disconnectedCalled && !_cts.IsCancellationRequested)
                {
                    onDisconnected();
                }
            }
        }

        public void Dispose()
        {
            try
            {
                _cts.Cancel();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to cancel receive loop: {ex}");
            }

            try
            {
                _client.Close();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to close TCP client: {ex}");
            }
        }
    }
}
