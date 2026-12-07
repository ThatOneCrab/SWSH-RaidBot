using Discord;
using Discord;
using Discord.Commands;
using Discord.WebSocket;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using PKHeX.Core;
using SysBot.Pokemon.Discord;

namespace SysBot.Pokemon.Discord
{
    [Group("lair")]
    [Summary("Commands for Max Lair raids")]
    public class MaxLairModule<T> : ModuleBase<SocketCommandContext> where T : PKM, new()
    {
        [Command("")]
        [Summary("Request a Max Lair raid path with a specific Pokémon")]
        [RequireContext(ContextType.Guild)]
        public async Task RequestRaidDefaultAsync([Remainder] string species = "")
        {
            await HandleRaidRequest(species).ConfigureAwait(false);
        }

        [Command("request")]
        [Summary("Request a Max Lair raid path with a specific Pokémon")]
        [RequireContext(ContextType.Guild)]
        public async Task RequestRaidAsync([Remainder] string species = "")
        {
            await HandleRaidRequest(species).ConfigureAwait(false);
        }

        private async Task HandleRaidRequest(string species)
        {
            try
            {
                // Skip processing if "bosses" command is used - it has its own handler
                if (species.Equals("bosses", StringComparison.OrdinalIgnoreCase))
                {
                    // Don't process, let the bosses command handle it
                    return;
                }

                // Check if species is a valid boss in our list
                if (!IsValidBoss(species))
                {
                    await ReplyAsync(string.IsNullOrWhiteSpace(species)
                        ? "Please specify a boss, e.g. `lair Blacephalon`. Use `@bot lair bosses` to see valid options."
                        : $"Invalid Pokémon: **{species}**. Use `@bot lair bosses` to see valid options.").ConfigureAwait(false);
                    return;
                }

                // Get the bot and config
                var me = SysCord<T>.Runner;
                if (me == null)
                {
                    await ReplyAsync("Bot runner not initialized.").ConfigureAwait(false);
                    return;
                }

                var config = me.Hub?.Config?.SWSH_MaxLairOnline;
                if (config == null)
                {
                    await ReplyAsync("Max Lair online settings not configured.").ConfigureAwait(false);
                    return;
                }

                // Check if online mode is enabled
                if (!config.EnableOnlineMode)
                {
                    await ReplyAsync("Max Lair online mode is not enabled in settings.").ConfigureAwait(false);
                    return;
                }

                // Get the Max Lair bot and raid manager
                var raidManager = EncounterBotLair.GetOrCreateRaidManager();
                var lairBot = me.Bots.FirstOrDefault(b => b.Bot is EncounterBotLair);

                if (lairBot == null)
                {
                    await ReplyAsync("No Max Lair bot is currently available. Please ensure a Max Lair Online bot is configured.").ConfigureAwait(false);
                    return;
                }

                if (!raidManager.IsOnline && !lairBot.IsRunning)
                {
                    await ReplyAsync("Max Lair Online bot is not currently running. Starting bot...").ConfigureAwait(false);
                    lairBot.Start();
                }

                // Initialize the Discord logger with the bot's Discord client and channel
                try
                {
                    var discordClient = Context.Client as DiscordSocketClient;
                    Console.WriteLine($"Discord client check: {(discordClient != null ? "Valid" : "Null")}");
                    Console.WriteLine($"Raid info channels: {config.RaidInfoChannels.List.Count}");

                    if (discordClient != null && config.RaidInfoChannels.List.Count != 0)
                    {
                        Console.WriteLine("Creating MaxLairDiscordLogger and setting callback...");
                        var logger = new MaxLairDiscordLogger(discordClient, config.RaidInfoChannels, config.ShinyResultsChannels);

                        // Set the logger callback in the raid manager
                        raidManager.SetDiscordLogger(async (bossName, raidCode, screenshot, hostName) =>
                        {
                            Console.WriteLine($"Raid manager callback invoked: boss={bossName}, code={raidCode}");
                            await logger.LogRaidStartAsync(bossName, raidCode, screenshot, hostName).ConfigureAwait(false);
                        });
                        Console.WriteLine("Discord logger callback set successfully in raid manager!");
                    }
                    else
                    {
                        Console.WriteLine($"Discord logger not initialized: client={discordClient}, channels={config.RaidInfoChannels.List.Count}");
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Discord logger initialization failed: {ex.Message}");
                    Console.WriteLine($"Exception: {ex}");
                }

                // Parse the requested species
                var requestedSpecies = ParseSpecies(species);

                // Let the bot DM requesters when their raid starts and when their code is ready
                if (Context.Client is DiscordSocketClient dmClient)
                {
                    raidManager.SetUserNotifier(async (userId, message) =>
                    {
                        var user = await dmClient.GetUserAsync(userId).ConfigureAwait(false);
                        if (user == null)
                            throw new InvalidOperationException($"User {userId} not found.");
                        await user.SendMessageAsync(message).ConfigureAwait(false);
                    });
                }

                // Create the raid request
                var raid = new MaxLairRaidRequest(
                    Context.User.Id,
                    Context.User.Username,
                    Context.Message.Id,
                    requestedSpecies,
                    $"Requested by {Context.User.Mention}"
                );

                // Queue the raid
                raidManager.EnqueueRaid(raid);

                // Get the Pokémon image URL
                string imageUrl = GetPokemonImageUrl(species);

                // Estimate 15-25 minutes per request ahead of and including this one
                var position = raidManager.QueueCount;
                var estimate = $"{position * 15}-{position * 25} minutes";

                // Create embed response with boss image and requester
                var embed = new EmbedBuilder()
                    .WithTitle("Raid Request Confirmed")
                    .WithColor(Color.Green)
                    .WithThumbnailUrl(imageUrl)
                    .AddField("Species", requestedSpecies == LairSpecies.None ? "Any" : requestedSpecies.ToString(), false)
                    .AddField("Requested By", Context.User.Mention, false)
                    .AddField("Queue Position", $"{position}", false)
                    .AddField("Estimated Wait", estimate, false)
                    .AddField("Status", "Queued - waiting for bot to process", false)
                    .WithTimestamp(DateTimeOffset.UtcNow)
                    .Build();

                await ReplyAsync(embed: embed).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                await ReplyAsync($"Error: {ex.Message}").ConfigureAwait(false);
            }
        }

        private bool IsValidBoss(string species)
        {
            // A specific boss is required; "any" is not a valid request
            if (string.IsNullOrWhiteSpace(species) || species.Equals("any", StringComparison.OrdinalIgnoreCase))
                return false;

            // Check if species exists in our Pokemon ID map
            var pokemonIds = new Dictionary<string, int>
            {
                { "articuno", 144 }, { "zapdos", 145 }, { "moltres", 146 },
                { "raikou", 243 }, { "entei", 244 }, { "suicune", 245 },
                { "lugia", 249 }, { "hooh", 250 }, { "ho-oh", 250 },
                { "latias", 379 }, { "latios", 380 },
                { "kyogre", 382 }, { "groudon", 383 }, { "rayquaza", 384 },
                { "uxie", 480 }, { "mesprit", 481 }, { "azelf", 482 },
                { "dialga", 483 }, { "palkia", 484 }, { "heatran", 485 }, { "regigigas", 486 }, { "giratina", 487 }, { "cresselia", 488 },
                { "cobalion", 513 }, { "terrakion", 514 }, { "virizion", 515 },
                { "tornadus", 641 }, { "thundurus", 642 },
                { "reshiram", 643 }, { "zekrom", 644 }, { "landorus", 645 }, { "kyurem", 646 },
                { "xerneas", 717 }, { "yveltal", 718 }, { "zygarde", 719 },
                { "blacephalon", 806 }, { "buzzwole", 794 }, { "celesteela", 795 }, { "guzzlord", 799 },
                { "kartana", 798 }, { "lunala", 792 }, { "mewtwo", 150 }, { "necrozma", 800 },
                { "nihilego", 793 }, { "pheromosa", 796 }, { "solgaleo", 791 }, { "stakataka", 805 },
                { "tapubulu", 787 }, { "tapufini", 788 }, { "tapukoko", 785 }, { "tapulele", 786 },
                { "xurkitree", 797 }
            };

            // Must be exactly in the list (case-insensitive)
            return pokemonIds.ContainsKey(species.ToLower());
        }

        private string GetPokemonImageUrl(string species)
        {
            // For "any", return a question mark image URL
            if (species.Equals("any", StringComparison.OrdinalIgnoreCase))
            {
                return "https://media.tenor.com/OPn74TiVetgAAAAj/pokemon-emerald-question-mark.gif";
            }

            // Normalize species name (remove spaces, convert to lowercase)
            string normalizedSpecies = species.ToLower().Replace(" ", "-");

            // Use official Pokemon artwork from raw.githubusercontent.com
            // This provides high-quality official Pokemon artwork
            string imageUrl = $"https://raw.githubusercontent.com/PokeAPI/sprites/master/sprites/pokemon/other/official-artwork/{GetPokemonId(normalizedSpecies)}.png";

            return imageUrl;
        }

        private int GetPokemonId(string species)
        {
            // Map of species names to their Pokedex IDs
            var pokemonIds = new Dictionary<string, int>
            {
                { "articuno", 144 }, { "zapdos", 145 }, { "moltres", 146 },
                { "raikou", 243 }, { "entei", 244 }, { "suicune", 245 },
                { "lugia", 249 }, { "hooh", 250 }, { "ho-oh", 250 },
                { "latias", 380 }, { "latios", 381 },
                { "kyogre", 382 }, { "groudon", 383 }, { "rayquaza", 384 },
                { "uxie", 480 }, { "mesprit", 481 }, { "azelf", 482 },
                { "dialga", 483 }, { "palkia", 484 }, { "heatran", 485 }, { "regigigas", 486 }, { "giratina", 487 }, { "cresselia", 488 },
                { "cobalion", 638 }, { "terrakion", 639 }, { "virizion", 640 },
                { "tornadus", 641 }, { "thundurus", 642 },
                { "reshiram", 643 }, { "zekrom", 644 }, { "landorus", 645 }, { "kyurem", 646 },
                { "xerneas", 716 }, { "yveltal", 717 }, { "zygarde", 718 },
                { "blacephalon", 806 }, { "buzzwole", 794 }, { "celesteela", 797 }, { "guzzlord", 799 },
                { "kartana", 798 }, { "lunala", 792 }, { "mewtwo", 150 }, { "necrozma", 800 },
                { "nihilego", 793 }, { "pheromosa", 795 }, { "solgaleo", 791 }, { "stakataka", 805 },
                { "tapubulu", 787 }, { "tapufini", 788 }, { "tapukoko", 785 }, { "tapulele", 786 },
                { "xurkitree", 796 }, { "any", 25 } // Default to Pikachu for "any"
            };

            if (pokemonIds.TryGetValue(species.ToLower(), out int id))
            {
                return id;
            }

            // Return Pikachu only if we get here (shouldn't happen if validation works)
            return 25;
        }

        private async Task ProcessRaidRequestAsync(string species)
        {
            try
            {
                // Start with a simple acknowledgment
                await ReplyAsync($"?? Processing raid request for: {species}").ConfigureAwait(false);

                var me = SysCord<T>.Runner;
                if (me == null)
                {
                    await ReplyAsync("? Bot runner not initialized.").ConfigureAwait(false);
                    return;
                }

                var config = me.Hub?.Config?.SWSH_MaxLairOnline;
                if (config == null)
                {
                    await ReplyAsync("? Max Lair online settings not configured.").ConfigureAwait(false);
                    return;
                }

                // Check if online raids are enabled
                if (!config.EnableOnlineMode)
                {
                    await ReplyAsync("? Max Lair online raids are not currently enabled. Enable 'EnableOnlineMode' in settings.").ConfigureAwait(false);
                    return;
                }

                // Check if this is the correct channel (but allow if no channel is set)
                if (config.RaidRequestChannels.List.Count != 0 && !config.RaidRequestChannels.Contains(Context.Channel.Id))
                {
                    var allowed = string.Join(", ", config.RaidRequestChannels.List.Select(c => $"<#{c.ID}>"));
                    await ReplyAsync($"? Please use {allowed} for raid requests.").ConfigureAwait(false);
                    return;
                }

                // Parse the requested species
                var requestedSpecies = ParseSpecies(species.Trim());
                if (requestedSpecies == LairSpecies.None && !species.Equals("any", StringComparison.OrdinalIgnoreCase))
                {
                    await ReplyAsync($"? Unknown Pokémon species: {species}. Use 'any' for random or a valid Lair boss species.").ConfigureAwait(false);
                    return;
                }

                // Create the raid request
                var raid = new MaxLairRaidRequest(
                    Context.User.Id,
                    Context.User.Username,
                    Context.Message.Id,
                    requestedSpecies,
                    $"Requested by {Context.User.Mention}"
                );

                // Add to the appropriate bot's queue
                var bot = me.Bots.FirstOrDefault(b => b.Bot is EncounterBotLair);
                if (bot == null)
                {
                    await ReplyAsync("? No Max Lair bot is currently running. Start a Max Lair encounter bot first.").ConfigureAwait(false);
                    return;
                }

                // Queue size response
                var queueSize = config.QueueSize;
                var currentQueue = 0; // Would need to track this in the bot itself
                var estimatedWaitTime = (currentQueue + 1) * 15; // Rough estimate

                var embed = new EmbedBuilder()
                    .WithTitle("? Raid Request Received")
                    .WithColor(Color.Green)
                    .AddField("Species", requestedSpecies == LairSpecies.None ? "Any" : requestedSpecies.ToString())
                    .AddField("Requester", Context.User.Mention)
                    .AddField("Queue Position", $"{currentQueue + 1} / {queueSize}")
                    .AddField("Estimated Wait", $"~{estimatedWaitTime} minutes")
                    .WithTimestamp(DateTimeOffset.UtcNow)
                    .Build();

                await ReplyAsync(embed: embed).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                await ReplyAsync($"? Error: {ex.GetType().Name}: {ex.Message}").ConfigureAwait(false);
            }
        }

        [Command("cancel")]
        [Summary("Cancel your pending raid request")]
        [RequireContext(ContextType.Guild)]
        public async Task CancelRequestAsync()
        {
            try
            {
                // Implementation would need to track requests by user ID
                await ReplyAsync("Raid request cancellation not yet implemented.").ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                await ReplyAsync($"Error cancelling request: {ex.Message}").ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Parse a species name to a LairSpecies enum value
        /// </summary>
        private static LairSpecies ParseSpecies(string speciesName)
        {
            if (speciesName.Equals("any", StringComparison.OrdinalIgnoreCase))
                return LairSpecies.None;

            // Try to parse as enum
            if (Enum.TryParse<LairSpecies>(speciesName, true, out var result))
                return result;

            // Try to match by species name (without converting)
            try
            {
                // All available Lair boss species
                var lairBosses = new[] 
                { 
                    "Articuno", "Azelf", "Blacephalon", "Buzzwole", "Celesteela", "Cresselia", "Dialga", "Entei",
                    "Giratina", "Groudon", "Guzzlord", "Heatran", "HoOh", "Kartana", "Kyogre", "Kyurem",
                    "Landorus", "Latias", "Latios", "Lugia", "Lunala", "Mesprit", "Mewtwo", "Moltres", "Necrozma",
                    "Nihilego", "Palkia", "Pheromosa", "Raikou", "Rayquaza", "Reshiram", "Solgaleo", "Stakataka",
                    "Suicune", "TapuBulu", "TapuFini", "TapuKoko", "TapuLele", "Thundurus", "Tornadus", "Uxie",
                    "Xerneas", "Xurkitree", "Yveltal", "Zapdos", "Zekrom", "Zygarde"
                };

                foreach (var boss in lairBosses)
                {
                    if (boss.Equals(speciesName, StringComparison.OrdinalIgnoreCase))
                    {
                        if (Enum.TryParse<LairSpecies>(boss, true, out var lairSpecies))
                            return lairSpecies;
                    }
                }
            }
            catch { }

            return LairSpecies.None;
        }
    }
}
