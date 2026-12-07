using System;
using System.Threading;
using System.Threading.Tasks;
using Discord.WebSocket;

namespace SysBot.Pokemon.Discord
{
    /// <summary>
    /// Manager for Discord raid logging across the bot application
    /// </summary>
    public class DiscordRaidLoggerManager
    {
        private static DiscordRaidLoggerManager? _instance;
        private MaxLairDiscordLogger? _logger;
        private DiscordSocketClient? _client;

        public static DiscordRaidLoggerManager Instance => _instance ??= new DiscordRaidLoggerManager();

        /// <summary>
        /// Initialize the Discord raid logger with channels
        /// </summary>
        public void Initialize(DiscordSocketClient client, RemoteControlAccessList raidInfoChannels, RemoteControlAccessList shinyResultsChannels)
        {
            _client = client;
            if (raidInfoChannels.List.Count != 0 || shinyResultsChannels.List.Count != 0)
            {
                _logger = new MaxLairDiscordLogger(client, raidInfoChannels, shinyResultsChannels);
            }
        }

        /// <summary>
        /// Log raid start with optional lobby screenshot
        /// </summary>
        public async Task LogRaidStartAsync(string bossName, string raidCode, byte[]? lobbyScreenshot = null, string? hostName = null)
        {
            if (_logger == null)
                return;

            try
            {
                await _logger.LogRaidStartAsync(bossName, raidCode, lobbyScreenshot, hostName).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Raid logger error: {ex.Message}");
            }
        }

        /// <summary>
        /// Log battle start with optional screenshot
        /// </summary>
        public async Task LogBattleStartAsync(int battleNumber, string pokemonSpecies, byte[]? battleScreenshot = null)
        {
            if (_logger == null)
                return;

            try
            {
                await _logger.LogBattleStartAsync(battleNumber, pokemonSpecies, battleScreenshot).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Raid logger error: {ex.Message}");
            }
        }

        /// <summary>
        /// Log raid completion
        /// </summary>
        public async Task LogRaidCompleteAsync(int battlesWon, int battlesLost, bool hasShiny)
        {
            if (_logger == null)
                return;

            try
            {
                await _logger.LogRaidCompleteAsync(battlesWon, battlesLost, hasShiny).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Raid logger error: {ex.Message}");
            }
        }

        /// <summary>
        /// Log shiny found with optional screenshot (to shiny channel)
        /// </summary>
        public async Task LogShinyFoundAsync(string pokemonName, byte[]? shinyScreenshot = null)
        {
            if (_logger == null)
                return;

            try
            {
                await _logger.LogShinyFoundAsync(pokemonName, shinyScreenshot).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Raid logger error: {ex.Message}");
            }
        }

        /// <summary>
        /// Post shiny Pokémon file (to shiny channel)
        /// </summary>
        public async Task PostShinyFileAsync(string fileName, byte[] fileData)
        {
            if (_logger == null)
                return;

            try
            {
                await _logger.PostShinyFileAsync(fileName, fileData).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Raid logger error: {ex.Message}");
            }
        }
    }
}
