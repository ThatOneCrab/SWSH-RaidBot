using Discord;
using Discord.Commands;
using System;
using System.Linq;
using System.Threading.Tasks;
using PKHeX.Core;

namespace SysBot.Pokemon.Discord
{
    [Summary("Commands for Max Lair online connection")]
    public class LairOnlineModule<T> : ModuleBase<SocketCommandContext> where T : PKM, new()
    {
        [Command("online")]
        [Summary("Connect to the internet for Max Lair online raids")]
        [RequireContext(ContextType.Guild)]
        public async Task GoOnlineAsync()
        {
            try
            {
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

                // Get the Max Lair bot
                var lairBot = me.Bots.FirstOrDefault(b => b.Bot is EncounterBotLair);
                if (lairBot == null)
                {
                    await ReplyAsync("No Max Lair bot is currently running.").ConfigureAwait(false);
                    return;
                }

                // Signal the bot to go online via Y-Comm
                if (lairBot.Bot is EncounterBotLair encounterBot)
                {
                    var embed = new EmbedBuilder()
                        .WithTitle("Connecting to Internet")
                        .WithColor(Color.Blue)
                        .WithDescription("Connecting via Y-Comm...")
                        .AddField("Status", "Opening Y-Comm menu", false)
                        .AddField("Action", "Connecting to internet", false)
                        .WithTimestamp(DateTimeOffset.UtcNow)
                        .Build();

                    await ReplyAsync(embed: embed).ConfigureAwait(false);

                    // The bot will handle going online automatically
                    // This just confirms the connection intent to Discord
                }
            }
            catch (Exception ex)
            {
                await ReplyAsync($"Error: {ex.Message}").ConfigureAwait(false);
            }
        }
    }
}
