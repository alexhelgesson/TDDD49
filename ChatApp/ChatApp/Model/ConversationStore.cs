using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ChatApp.Model
{
    /// <summary>
    /// Ansvarar för att spara och läsa konversationer lokalt som JSON (Labb 3).
    /// </summary>
    public sealed class ConversationStore
    {
        private const int SaveRetryCount = 3;
        private const int SaveRetryDelayMs = 150;
        private readonly string _filePath;
        private readonly SemaphoreSlim _fileLock = new(1, 1);
        private static readonly Mutex GlobalMutex = new(false, @"Global\ChatAppConversationStore");

        public ConversationStore(string? filePath = null)
        {
            _filePath = filePath ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "ChatApp",
                "conversations.json");
        }

        public async Task<List<ConversationRecord>> LoadAllAsync(CancellationToken ct = default)
        {
            await _fileLock.WaitAsync(ct);
            try
            {
                return await LoadAllInternalAsync(ct);
            }
            finally
            {
                _fileLock.Release();
            }
        }

        public async Task SaveConversationAsync(ConversationRecord conversation, CancellationToken ct = default)
        {
            if (conversation is null) throw new ArgumentNullException(nameof(conversation));

            var directory = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var globalLockTaken = false;

            try
            {
                try
                {
                    GlobalMutex.WaitOne();
                    globalLockTaken = true;
                }
                catch (AbandonedMutexException)
                {
                    // Another process exited without releasing; we now own the mutex.
                    globalLockTaken = true;
                }

                await _fileLock.WaitAsync(ct);
            try
            {
                var all = await LoadAllInternalAsync(ct);
                all.Add(conversation);

                var tempPath = _filePath + ".tmp";

                await using (var tempStream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.Read))
                {
                    await JsonSerializer.SerializeAsync(tempStream, all, Protocol.JsonOptions, ct);
                    await tempStream.FlushAsync(ct);
                }

                var success = false;
                for (int attempt = 1; attempt <= SaveRetryCount && !success; attempt++)
                {
                    try
                    {
                        // Replace existing file atomically if possible to avoid lock conflicts when multiple app instances run.
                        if (File.Exists(_filePath))
                        {
                            File.Replace(tempPath, _filePath, null);
                        }
                        else
                        {
                            File.Move(tempPath, _filePath);
                        }

                        success = true;
                    }
                    catch (IOException) when (attempt < SaveRetryCount)
                    {
                        await Task.Delay(SaveRetryDelayMs, ct);
                    }
                }

                if (!success)
                {
                    // If replace/move still failed, surface the error.
                    throw new IOException($"Failed to write conversation history to {_filePath} after {SaveRetryCount} attempts.");
                }
            }
            finally
            {
                _fileLock.Release();
            }
            }
            finally
            {
                if (globalLockTaken)
                {
                    GlobalMutex.ReleaseMutex();
                }
            }
        }

        private async Task<List<ConversationRecord>> LoadAllInternalAsync(CancellationToken ct)
        {
            if (!File.Exists(_filePath))
            {
                return new List<ConversationRecord>();
            }

            await using var stream = new FileStream(_filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var list = await JsonSerializer.DeserializeAsync<List<ConversationRecord>>(stream, Protocol.JsonOptions, ct);
            return list ?? new List<ConversationRecord>();
        }
    }
}
