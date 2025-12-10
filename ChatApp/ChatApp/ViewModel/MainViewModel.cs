using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using ChatApp.Model;
using ChatApp.ViewModel.Commands;



namespace ChatApp.ViewModel
{
    public class MainViewModel : INotifyPropertyChanged
    {

        private readonly ConnectionClient _client = new();
        private readonly ConversationStore _conversationStore = new();

        public ICommand SendInviteCommand { get; }
        private readonly ConnectionListener _listener = new();
        private CancellationTokenSource? _listenCts;

        public TcpClient? _pendingClient;
        private string? _pendingName;

        private string _status = "Idle";
        private string _outgoingMessage = string.Empty;

        private ConversationRecord? _currentConversation;
        private readonly List<ConversationRecord> _allConversations = new();

        private string _historySearchText = string.Empty;
        private ConversationRecord? _selectedConversation;


        /// Samling av chattmeddelanden som visas i UI 
        public ObservableCollection<ChatMessage> Messages { get; } = new();


        /// Alla sparade konversationer som visas i historiklistan 
        public ObservableCollection<ConversationRecord> ConversationHistory { get; } = new();

        public event PropertyChangedEventHandler? PropertyChanged;


        /// /// Händelse som View kan lyssna på för att spela upp buzz-animation/ljud.
        public event Action? BuzzReceived;

        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        public string MyName { get; set; } = "";
        public string TargetIP { get; set; } = "127.0.0.1";
        public int TargetPort { get; set; }
        public int ListenPort { get; set; }

        public string Status
        {
            get => _status;
            set
            {
                if (_status != value)
                {
                    _status = value;
                    OnPropertyChanged();
                }
            }
        }


        /// Namnet på den som just nu har skickat en inbjudan till oss.
        /// Bindas mot PendingInviteName i XAML.
        public string? PendingInviteName
        {
            get => _pendingName;
            private set
            {
                if (_pendingName != value)
                {
                    _pendingName = value;
                    OnPropertyChanged();
                }
            }
        }


        /// Texten i inmatningsfältet för nya meddelanden.
        public string OutgoingMessage
        {
            get => _outgoingMessage;
            set
            {
                if (_outgoingMessage != value)
                {
                    _outgoingMessage = value;
                    OnPropertyChanged();
                }
            }
        }


        /// Sökrad för historiken (del av eller hela namnet på motparten).
        public string HistorySearchText
        {
            get => _historySearchText;
            set
            {
                if (_historySearchText != value)
                {
                    _historySearchText = value;
                    OnPropertyChanged();
                }
            }
        }

   
        /// Den konversation som är markerad i historiklistan.
        public ConversationRecord? SelectedConversation
        {
            get => _selectedConversation;
            set
            {
                if (!ReferenceEquals(_selectedConversation, value))
                {
                    _selectedConversation = value;
                    OnPropertyChanged();
                }
            }
        }

        public ICommand StartListeningCommand { get; }
        public ICommand AcceptInviteCommand { get; }
        public ICommand RejectInviteCommand { get; }
        public ICommand SendMessageCommand { get; }
        public ICommand SendBuzzCommand { get; }
        public ICommand DisconnectCommand { get; }

        public ICommand SearchHistoryCommand { get; }
        public ICommand OpenConversationCommand { get; }

        private ChatConnection? _activeConnection;

        public MainViewModel()
        {
            StartListeningCommand = new RelayCommand(_ => StartListening(), _ => _listenCts == null);
            AcceptInviteCommand = new RelayCommand(async _ => await AcceptInviteAsync(), _ => _pendingClient != null);
            RejectInviteCommand = new RelayCommand(async _ => await RejectInviteAsync(), _ => _pendingClient != null);
            SendInviteCommand = new RelayCommand(async _ => await SendInviteAsync(), _ => !string.IsNullOrWhiteSpace(MyName) && TargetPort > 0 && !string.IsNullOrWhiteSpace(TargetIP));
            SendMessageCommand = new RelayCommand(async _ => await SendChatMessageAsync(), _ => _activeConnection != null && !string.IsNullOrWhiteSpace(OutgoingMessage));
            SendBuzzCommand = new RelayCommand(async _ => await SendBuzzAsync(), _ => _activeConnection != null);
            DisconnectCommand = new RelayCommand(async _ => await DisconnectAsync("Disconnected by user"), _ => _activeConnection != null || _listenCts != null || _pendingClient != null);

            SearchHistoryCommand = new RelayCommand(_ => ApplyHistoryFilter(), _ => true);
            OpenConversationCommand = new RelayCommand(_ => OpenSelectedConversation(), _ => SelectedConversation != null && _activeConnection is null);

            _ = LoadConversationHistoryAsync();
        }

        private void StartListening()
        {
            if (_listenCts != null)
            {
                Status = "Already listening.";
                return;
            }

            try
            {
                _listenCts = new CancellationTokenSource();
                _listener.InviteReceived += OnInviteReceived;
                _listener.Start(ListenPort, _listenCts.Token);
                Status = $"Listening on {ListenPort}";
            }
            catch (Exception ex)
            {
                Status = $"Failed to start listening: {ex.Message}";
                _listenCts?.Cancel();
                _listenCts = null;
            }
            finally
            {
                CommandManager.InvalidateRequerySuggested();
            }
        }

        private void OnInviteReceived(string peerName, TcpClient? client)
        {
            _pendingClient = client;
            PendingInviteName = peerName;

            // UI-tråd
            App.Current.Dispatcher.Invoke(() =>
            {
                Status = $"Incoming invite from {PendingInviteName}";
            });
        }

        private async Task AcceptInviteAsync()
        {
            if (_pendingClient is null) return;

            try
            {
                var ns = _pendingClient.GetStream();
                var writer = new StreamWriter(ns, Encoding.UTF8, 1024, leaveOpen: true) { AutoFlush = true };

                var resp = new Response { Accepted = true, Name = MyName };
                await writer.WriteLineAsync(JsonSerializer.Serialize(resp, Protocol.JsonOptions));

                Status = $"Connected to {PendingInviteName}";

                _activeConnection?.Dispose();
                _activeConnection = new ChatConnection(_pendingClient, PendingInviteName!);
                CommandManager.InvalidateRequerySuggested();

                _currentConversation = new ConversationRecord
                {
                    MyName = MyName,
                    PeerName = PendingInviteName!,
                    StartedAt = DateTime.UtcNow
                };

                Messages.Clear();
                StartMessageLoop(_activeConnection);

                _pendingClient = null;
                PendingInviteName = null;
            }
            catch (Exception ex)
            {
                Status = $"Error on accept: {ex.Message}";
                Debug.WriteLine($"AcceptInviteAsync failed: {ex}");
            }
        }

        private async Task RejectInviteAsync()
        {
            if (_pendingClient is null) return;

            using var ns = _pendingClient.GetStream();
            using var writer = new StreamWriter(ns, Encoding.UTF8, 1024, leaveOpen: true) { AutoFlush = true };

            var resp = new Response { Accepted = false, Name = MyName, Reason = "User declined" };
            await writer.WriteLineAsync(JsonSerializer.Serialize(resp, Protocol.JsonOptions));

            try { _pendingClient.Close(); } catch { }
            Status = "Invite rejected";

            _pendingClient = null;
            PendingInviteName = null;
        }

        private async Task SendInviteAsync()
        {
            try
            {
                Status = $"Connecting to {TargetIP}:{TargetPort}...";
                OnPropertyChanged(nameof(Status));

                var (resp, client) = await _client.SendInviteAsync(TargetIP, TargetPort, MyName, TimeSpan.FromSeconds(30));

                if (resp.Accepted && client != null)
                {
                    Status = $"Accepted by {resp.Name}. Connected.";
                    OnPropertyChanged(nameof(Status));
                    _activeConnection?.Dispose();
                    _activeConnection = new ChatConnection(client, resp.Name);
                    CommandManager.InvalidateRequerySuggested();

                    _currentConversation = new ConversationRecord
                    {
                        MyName = MyName,
                        PeerName = resp.Name,
                        StartedAt = DateTime.UtcNow
                    };

                    Messages.Clear();
                    StartMessageLoop(_activeConnection);
                }
                else
                {
                    Status = $"Rejected by {resp.Name}. Reason: {resp.Reason ?? "(none)"}";
                    OnPropertyChanged(nameof(Status));
                }
            }
            catch (SocketException)
            {
                Status = "No one is listening on that IP/port.";
                OnPropertyChanged(nameof(Status));
            }
            catch (OperationCanceledException)
            {
                Status = "Invite timed out.";
                OnPropertyChanged(nameof(Status));
            }
            catch (Exception ex)
            {
                Status = $"Error: {ex.Message}";
                OnPropertyChanged(nameof(Status));
                Debug.WriteLine($"SendInviteAsync failed: {ex}");
            }
        }

  
        /// Startar bakgrundsloopen som lyssnar på inkommande meddelanden och
        /// uppdaterar GUI:t via Dispatcher (så att det inte blockeras).
        private void StartMessageLoop(ChatConnection connection)
        {
            _ = connection.RunReceiveLoopAsync(
                onMessage: msg =>
                {
                    msg.IsMine = false;
                    _currentConversation?.Messages.Add(msg);

                    App.Current.Dispatcher.Invoke(() =>
                    {
                        Messages.Add(msg);
                    });
                },
                onBuzz: () =>
                {
                    BuzzReceived?.Invoke();
                },
                onDisconnected: () => _ = HandleDisconnectedAsync("Disconnected"),
                CancellationToken.None);
        }

        private async Task SendChatMessageAsync()
        {
            if (_activeConnection is null)
            {
                Status = "Not connected.";
                OnPropertyChanged(nameof(Status));
                return;
            }

            if (string.IsNullOrWhiteSpace(OutgoingMessage))
            {
                return;
            }

            var text = OutgoingMessage;
            OutgoingMessage = string.Empty;

            var message = new ChatMessage
            {
                From = MyName,
                Text = text,
                SentAt = DateTime.UtcNow,
                IsMine = true
            };

            _currentConversation?.Messages.Add(message);

            App.Current.Dispatcher.Invoke(() =>
            {
                Messages.Add(message);
            });

            try
            {
                await _activeConnection.SendMessageAsync(message, CancellationToken.None);
            }
            catch (Exception ex)
            {
                Status = $"Error sending: {ex.Message}";
                OnPropertyChanged(nameof(Status));
                Debug.WriteLine($"SendChatMessageAsync failed: {ex}");
            }
        }

        private async Task SendBuzzAsync()
        {
            if (_activeConnection is null)
            {
                Status = "Not connected.";
                OnPropertyChanged(nameof(Status));
                return;
            }

            try
            {
                await _activeConnection.SendBuzzAsync(CancellationToken.None);
            }
            catch (Exception ex)
            {
                Status = $"Error sending buzz: {ex.Message}";
                OnPropertyChanged(nameof(Status));
                Debug.WriteLine($"SendBuzzAsync failed: {ex}");
            }
        }

        private async Task LoadConversationHistoryAsync()
        {
            try
            {
                var list = await _conversationStore.LoadAllAsync(CancellationToken.None);

                _allConversations.Clear();
                _allConversations.AddRange(list);

                ApplyHistoryFilter();
            }
            catch (Exception ex)
            {
                Status = $"Error loading history: {ex.Message}";
                OnPropertyChanged(nameof(Status));
            }
        }

        /// Använder LINQ för att filtrera historiken på motpartens namn (helt eller delvis)
        /// och uppdaterar vyn sorterad på startdatum.
        private void ApplyHistoryFilter()
        {
            IEnumerable<ConversationRecord> query = _allConversations;

            if (!string.IsNullOrWhiteSpace(HistorySearchText))
            {
                query = query.Where(c =>
                    !string.IsNullOrWhiteSpace(c.PeerName) &&
                    c.PeerName.Contains(HistorySearchText, StringComparison.OrdinalIgnoreCase));
            }

            var ordered = query.OrderByDescending(c => c.StartedAt).ToList();

            App.Current.Dispatcher.Invoke(() =>
            {
                ConversationHistory.Clear();
                foreach (var conv in ordered)
                {
                    ConversationHistory.Add(conv);
                }
            });
        }

        private async Task SaveCurrentConversationAsync()
        {
            var conv = _currentConversation;
            if (conv is null)
            {
                return;
            }

            if (conv.Messages.Count == 0)
            {
                _currentConversation = null;
                return;
            }

            // Sätt slut-tid om inte redan satt
            if (conv.EndedAt == default)
            {
                conv.EndedAt = DateTime.UtcNow;
            }

            try
            {
                await _conversationStore.SaveConversationAsync(conv, CancellationToken.None);
                _allConversations.Add(conv);
                ApplyHistoryFilter();
            }
            catch (Exception ex)
            {
                Status = $"Error saving conversation: {ex.Message}";
                OnPropertyChanged(nameof(Status));
                Debug.WriteLine($"SaveCurrentConversationAsync failed: {ex}");
            }
            finally
            {
                _currentConversation = null;
            }
        }

        private void OpenSelectedConversation()
        {
            if (SelectedConversation is null)
            {
                return;
            }

            if (_activeConnection != null)
            {
                Status = "Disconnect before opening history conversation.";
                OnPropertyChanged(nameof(Status));
                return;
            }

            Messages.Clear();

            var orderedMessages = SelectedConversation.Messages
                .OrderBy(m => m.SentAt)
                .ToList();

            foreach (var msg in orderedMessages)
            {
                msg.IsMine = string.Equals(msg.From, MyName, StringComparison.OrdinalIgnoreCase);
                Messages.Add(msg);
            }

            Status = $"Showing history with {SelectedConversation.PeerName}.";
            OnPropertyChanged(nameof(Status));
        }

        private Task HandleDisconnectedAsync(string statusMessage = "Disconnected")
        {
            if (_currentConversation != null && _currentConversation.EndedAt == default)
            {
                _currentConversation.EndedAt = DateTime.UtcNow;
            }

            _activeConnection = null;

            App.Current.Dispatcher.Invoke(() =>
            {
                Status = statusMessage;
                OnPropertyChanged(nameof(Status));
                CommandManager.InvalidateRequerySuggested();
            });

            return SaveCurrentConversationAsync();
        }

        private void StopListening()
        {
            if (_listenCts != null)
            {
                try
                {
                    _listenCts.Cancel();
                    _listenCts.Dispose();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Failed to stop listening: {ex}");
                }
                finally
                {
                    _listenCts = null;
                }
            }

            _listener.Stop();
            CommandManager.InvalidateRequerySuggested();
        }

        public async Task DisconnectAsync(string statusMessage = "Disconnected")
        {
            StopListening();

            if (_pendingClient != null)
            {
                try
                {
                    _pendingClient.Close();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Failed to close pending client: {ex}");
                }
                finally
                {
                    _pendingClient = null;
                    PendingInviteName = null;
                }
            }

            if (_activeConnection != null)
            {
                _activeConnection.Dispose();
            }

            await HandleDisconnectedAsync(statusMessage);
        }

        public Task ShutdownAsync()
        {
            return DisconnectAsync("Application closing");
        }
    }
}
