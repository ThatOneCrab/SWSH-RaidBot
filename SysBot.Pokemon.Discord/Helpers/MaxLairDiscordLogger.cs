using System;
using System.IO;
using System.Threading.Tasks;
using Discord;
using Discord.WebSocket;

namespace SysBot.Pokemon.Discord
{
    /// <summary>
    /// Handles Discord raid logging with embeds and images
    /// </summary>
    public class MaxLairDiscordLogger
    {
        private readonly DiscordSocketClient _client;
        private readonly RemoteControlAccessList _raidInfoChannels;
        private readonly RemoteControlAccessList _shinyResultsChannels;

        public MaxLairDiscordLogger(DiscordSocketClient client, RemoteControlAccessList raidInfoChannels, RemoteControlAccessList shinyResultsChannels)
        {
            _client = client;
            _raidInfoChannels = raidInfoChannels;
            _shinyResultsChannels = shinyResultsChannels;
            EnsureShinyCountFile();
        }

        private System.Collections.Generic.List<ITextChannel> GetChannels(RemoteControlAccessList list)
        {
            var result = new System.Collections.Generic.List<ITextChannel>();
            if (list == null)
                return result;
            foreach (var entry in list.List)
            {
                if (entry.ID != 0 && _client.GetChannel(entry.ID) is ITextChannel channel)
                    result.Add(channel);
            }
            return result;
        }

        private System.Collections.Generic.List<ITextChannel> RaidInfoTargets => GetChannels(_raidInfoChannels);
        private System.Collections.Generic.List<ITextChannel> ShinyTargets => GetChannels(_shinyResultsChannels);

        private static void EnsureShinyCountFile()
        {
            lock (ShinyCountLock)
            {
                try
                {
                    var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "shiny_count.txt");
                    if (!File.Exists(path))
                        File.WriteAllText(path, "0");
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Shiny counter file error: {ex.Message}");
                }
            }
        }

        /// <summary>
        /// Log raid start with lobby information and screenshot
        /// </summary>
        public async Task LogRaidStartAsync(string bossName, string raidCode, byte[] lobbyScreenshot = null, string hostName = null)
        {
            try
            {
                var channels = RaidInfoTargets;
                if (channels.Count == 0)
                    return;

                System.Diagnostics.Debug.WriteLine($"LogRaidStartAsync: boss={bossName}, code={raidCode}, screenshot={lobbyScreenshot?.Length ?? 0} bytes");

                var isOpen = string.IsNullOrEmpty(raidCode);
                var requester = EncounterBotLair.GetOrCreateRaidManager().CurrentRaid?.UserName;
                var requestTitle = string.IsNullOrWhiteSpace(requester) ? "Raid Starting!" : $"{requester}'s raid";
                var embedBuilder = new EmbedBuilder()
                    .WithTitle(isOpen ? "Open Lobby!" : requestTitle)
                    .WithColor(Color.Blue)
                    .AddField("Boss Pokemon", bossName, true)
                    .AddField("Raid Code", isOpen ? "None (open lobby)" : $"`{raidCode}`", true);

                if (!string.IsNullOrEmpty(hostName))
                    embedBuilder.AddField("Host", hostName, true);

                embedBuilder
                    .AddField("Status", isOpen ? "Open to everyone - search for the host and join!" : "Waiting for players to join...", false)
                    .WithTimestamp(DateTimeOffset.UtcNow)
                    .WithFooter("Max Lair Online Raid");

                if (lobbyScreenshot != null && lobbyScreenshot.Length > 0)
                    embedBuilder.WithImageUrl("attachment://lobby.jpg");
                var embed = embedBuilder.Build();

                foreach (var channel in channels)
                {
                    if (lobbyScreenshot != null && lobbyScreenshot.Length > 0)
                    {
                        using (var stream = new MemoryStream(lobbyScreenshot))
                        {
                            await channel.SendFileAsync(stream, "lobby.jpg", embed: embed).ConfigureAwait(false);
                        }
                    }
                    else
                    {
                        await channel.SendMessageAsync(embed: embed).ConfigureAwait(false);
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Discord logging error: {ex.Message}");
            }
        }

        /// <summary>
        /// Log battle start with screenshot
        /// </summary>
        public async Task LogBattleStartAsync(int battleNumber, string pokemonSpecies, byte[] battleScreenshot = null)
        {
            try
            {
                var channels = RaidInfoTargets;
                if (channels.Count == 0)
                    return;

                var hasShot = battleScreenshot != null && battleScreenshot.Length > 0;
                var battleBuilder = new EmbedBuilder()
                    .WithTitle($"Battle {battleNumber} of 4")
                    .WithColor(Color.Orange)
                    .AddField("Opponent", pokemonSpecies, true)
                    .AddField("Status", "Battle in progress...", true)
                    .WithTimestamp(DateTimeOffset.UtcNow)
                    .WithFooter("Max Lair Online Raid");

                if (hasShot)
                    battleBuilder.WithImageUrl($"attachment://battle_{battleNumber}.jpg");

                var embed = battleBuilder.Build();

                foreach (var channel in channels)
                {
                    if (hasShot)
                    {
                        using (var stream = new MemoryStream(battleScreenshot))
                        {
                            await channel.SendFileAsync(stream, $"battle_{battleNumber}.jpg", embed: embed).ConfigureAwait(false);
                        }
                    }
                    else
                    {
                        await channel.SendMessageAsync(embed: embed).ConfigureAwait(false);
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Discord logging error: {ex.Message}");
            }
        }

        private static readonly object ShinyCountLock = new object();

        private static int IncrementShinyCount()
        {
            lock (ShinyCountLock)
            {
                var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "shiny_count.txt");
                var count = 0;
                try
                {
                    if (File.Exists(path) && int.TryParse(File.ReadAllText(path).Trim(), out var saved))
                        count = saved;
                    count++;
                    File.WriteAllText(path, count.ToString());
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Shiny counter error: {ex.Message}");
                    count++;
                }
                return count;
            }
        }

        /// <summary>
        /// Log a shiny reward as an embed with the screenshot, stats and the PK8 file attached
        /// </summary>
        public async Task LogShinyRewardAsync(string title, string stats, byte[] screenshot, byte[] pkData, string fileName)
        {
            try
            {
                var totalShinies = IncrementShinyCount();

                var channels = ShinyTargets;
                if (channels.Count == 0)
                    return;

                var builder = new EmbedBuilder()
                    .WithTitle(title)
                    .WithColor(Color.Gold)
                    .WithDescription(stats)
                    .WithTimestamp(DateTimeOffset.UtcNow)
                    .WithFooter($"Max Lair Online Raid • Total shinies found: {totalShinies}");

                var hasShot = screenshot != null && screenshot.Length > 0;
                if (hasShot)
                    builder.WithImageUrl("attachment://shiny.jpg");

                var embedToSend = builder.Build();
                foreach (var channel in channels)
                {
                    var attachments = new System.Collections.Generic.List<FileAttachment>();
                    var pkStream = new MemoryStream(pkData);
                    attachments.Add(new FileAttachment(pkStream, fileName));
                    MemoryStream shotStream = null;
                    if (hasShot)
                    {
                        shotStream = new MemoryStream(screenshot);
                        attachments.Add(new FileAttachment(shotStream, "shiny.jpg"));
                    }

                    try
                    {
                        await channel.SendFilesAsync(attachments, string.Empty, embed: embedToSend).ConfigureAwait(false);
                    }
                    finally
                    {
                        pkStream.Dispose();
                        shotStream?.Dispose();
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Discord logging error: {ex.Message}");
            }
        }

        /// <summary>
        /// Log raid completion
        /// </summary>
        public async Task LogRaidCompleteAsync(int battlesWon, int battlesLost, bool hasShiny)
        {
            try
            {
                var channels = RaidInfoTargets;
                if (channels.Count == 0)
                    return;

                var embed = new EmbedBuilder()
                    .WithTitle("Raid Complete!")
                    .WithColor(Color.Green)
                    .AddField("Battles Won", battlesWon.ToString(), true)
                    .AddField("Battles Lost", battlesLost.ToString(), true)
                    .AddField("Shiny Found", hasShiny ? "Yes!" : "No", false)
                    .WithTimestamp(DateTimeOffset.UtcNow)
                    .WithFooter("Max Lair Online Raid")
                    .Build();

                foreach (var channel in channels)
                    await channel.SendMessageAsync(embed: embed).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Discord logging error: {ex.Message}");
            }
        }

        /// <summary>
        /// Log shiny found
        /// </summary>
        public async Task LogShinyFoundAsync(string pokemonName, byte[] shinyScreenshot = null)
        {
            try
            {
                var channels = ShinyTargets;
                if (channels.Count == 0)
                    return;

                var embed = new EmbedBuilder()
                    .WithTitle("Shiny Found!")
                    .WithColor(Color.Gold)
                    .AddField("Pokemon", pokemonName, false)
                    .WithTimestamp(DateTimeOffset.UtcNow)
                    .WithFooter("Max Lair Online Raid")
                    .Build();

                foreach (var channel in channels)
                {
                    if (shinyScreenshot != null && shinyScreenshot.Length > 0)
                    {
                        using (var stream = new MemoryStream(shinyScreenshot))
                        {
                            await channel.SendFileAsync(stream, "shiny.png", embed: embed).ConfigureAwait(false);
                        }
                    }
                    else
                    {
                        await channel.SendMessageAsync(embed: embed).ConfigureAwait(false);
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Discord logging error: {ex.Message}");
            }
        }

        /// <summary>
        /// Post shiny file
        /// </summary>
        public async Task PostShinyFileAsync(string fileName, byte[] fileData)
        {
            try
            {
                var channels = ShinyTargets;
                if (channels.Count == 0)
                    return;

                if (fileData != null && fileData.Length > 0)
                {
                    foreach (var channel in channels)
                    {
                        using (var stream = new MemoryStream(fileData))
                        {
                            await channel.SendFileAsync(stream, fileName).ConfigureAwait(false);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Discord logging error: {ex.Message}");
            }
        }
    }
}
