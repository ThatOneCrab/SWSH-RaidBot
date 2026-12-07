using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SysBot.Pokemon
{
    /// <summary>
    /// Manager for Max Lair online raid requests from Discord
    /// </summary>
    public class MaxLairRaidManager
    {
        private readonly Queue<MaxLairRaidRequest> _raidQueue = new();
        private bool _isOnline = false;
        private DateTime _lastOnlineCheck = DateTime.MinValue;

        // Discord logger callback with screenshot support
        private Func<string, string, byte[]?, string?, Task>? _discordLogAction;

        private Func<int, string, byte[]?, Task>? _battleLogAction;
        private Func<string, string, byte[]?, byte[], string, Task>? _shinyLogAction;

        public void SetBattleLogger(Func<int, string, byte[]?, Task> action) => _battleLogAction = action;

        public void SetShinyLogger(Func<string, string, byte[]?, byte[], string, Task> action) => _shinyLogAction = action;

        // Sends a direct message to a Discord user. Set by the Discord layer, which owns the client.
        private Func<ulong, string, Task>? _userNotifyAction;

        public void SetUserNotifier(Func<ulong, string, Task> action) => _userNotifyAction = action;

        /// <summary>
        /// Sends a DM to the user. Returns false when there is no notifier or the message could not be delivered.
        /// </summary>
        public async Task<bool> NotifyUserAsync(ulong userId, string message)
        {
            if (_userNotifyAction == null || userId == 0)
                return false;
            try
            {
                await _userNotifyAction(userId, message).ConfigureAwait(false);
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"User notify error: {ex.Message}");
                return false;
            }
        }

        public async Task LogBattleToDiscordAsync(int battleNumber, string species, byte[]? screenshot)
        {
            if (_battleLogAction == null)
                return;
            try
            {
                await _battleLogAction(battleNumber, species, screenshot).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Battle logging error: {ex.Message}");
            }
        }

        public async Task LogShinyToDiscordAsync(string title, string stats, byte[]? screenshot, byte[] pkData, string fileName)
        {
            if (_shinyLogAction == null)
                return;
            try
            {
                await _shinyLogAction(title, stats, screenshot, pkData, fileName).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Shiny logging error: {ex.Message}");
            }
        }

        public int QueueCount => _raidQueue.Count;

        /// <summary>
        /// Gets the 1-based position of the user's oldest waiting request, or 0 if they have none queued.
        /// </summary>
        public int GetQueuePosition(ulong userId)
        {
            var index = 0;
            foreach (var request in _raidQueue.ToArray())
            {
                index++;
                if (request.UserId == userId)
                    return index;
            }
            return 0;
        }

        /// <summary>
        /// Gets the user's oldest waiting request, or null if they have none queued.
        /// </summary>
        public MaxLairRaidRequest? GetQueuedRequest(ulong userId) => _raidQueue.ToArray().FirstOrDefault(z => z.UserId == userId);
        public bool IsOnline => _isOnline;
        public MaxLairRaidRequest? CurrentRaid { get; private set; }

        /// <summary>
        /// Set the Discord logging action (called when raid starts)
        /// </summary>
        public void SetDiscordLogger(Func<string, string, byte[]?, string?, Task> logAction)
        {
            _discordLogAction = logAction;
            System.Diagnostics.Debug.WriteLine("Discord logger callback set in raid manager");
        }

        /// <summary>
        /// Log raid to Discord with screenshot
        /// </summary>
        public bool HasDiscordLogger => _discordLogAction != null;

        public async Task LogRaidToDiscordAsync(string bossName, string raidCode, byte[]? screenshot = null, string? hostName = null)
        {
            if (_discordLogAction == null)
            {
                System.Diagnostics.Debug.WriteLine("Discord logger callback is null - Discord embed will not be sent");
                return;
            }

            try
            {
                System.Diagnostics.Debug.WriteLine($"Invoking Discord logger callback: boss={bossName}, code={raidCode}, screenshot={screenshot?.Length ?? 0} bytes");
                await _discordLogAction(bossName, raidCode, screenshot, hostName).ConfigureAwait(false);
                System.Diagnostics.Debug.WriteLine("Discord logger completed successfully");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Discord logging error: {ex.Message}");
                System.Diagnostics.Debug.WriteLine($"Exception: {ex}");
            }
        }

        /// <summary>
        /// Add a raid request to the queue
        /// </summary>
        public void EnqueueRaid(MaxLairRaidRequest request)
        {
            _raidQueue.Enqueue(request);
        }

        /// <summary>
        /// Check if we should start the next raid (based on queue size or timeout)
        /// </summary>
        public bool ShouldStartRaid(int queueThreshold, int timeoutSeconds = 300)
        {
            if (_raidQueue.Count == 0)
                return false;

            if (queueThreshold == 0)
                return true; // Start immediately

            if (_raidQueue.Count >= queueThreshold)
                return true; // Queue threshold reached

            // If queue has been waiting too long, start anyway
            if (_lastOnlineCheck != DateTime.MinValue && DateTime.Now - _lastOnlineCheck > TimeSpan.FromSeconds(timeoutSeconds))
                return true;

            return false;
        }

        /// <summary>
        /// Get the next raid request
        /// </summary>
        public MaxLairRaidRequest? GetNextRaid()
        {
            if (_raidQueue.Count > 0)
            {
                var raid = _raidQueue.Dequeue();
                CurrentRaid = raid;
                _lastOnlineCheck = DateTime.Now;
                return raid;
            }
            return null;
        }

        /// <summary>
        /// Set online status
        /// </summary>
        public void SetOnlineStatus(bool online)
        {
            _isOnline = online;
        }

        /// <summary>
        /// Clear all queued raids
        /// </summary>
        public void ClearQueue()
        {
            _raidQueue.Clear();
            CurrentRaid = null;
        }
    }
}
