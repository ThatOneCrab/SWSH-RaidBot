using Discord;
using Discord.Commands;
using System;
using System.Linq;
using System.Threading.Tasks;
using PKHeX.Core;

namespace SysBot.Pokemon.Discord
{
    public class LairQueueModule<T> : ModuleBase<SocketCommandContext> where T : PKM, new()
    {
        [Command("lairqueue")]
        [Summary("Check the current raid request queue")]
        [RequireContext(ContextType.Guild)]
        public async Task CheckQueueAsync()
        {
            try
            {
                var me = SysCord<T>.Runner;
                var config = me.Hub.Config.SWSH_MaxLairOnline;

                if (!config.EnableOnlineMode)
                {
                    await ReplyAsync("Max Lair online raids are not currently enabled.").ConfigureAwait(false);
                    return;
                }

                var bot = me.Bots.FirstOrDefault(b => b.Bot is EncounterBotLair);
                if (bot == null)
                {
                    await ReplyAsync("No Max Lair bot is currently running.").ConfigureAwait(false);
                    return;
                }

                var raidManager = EncounterBotLair.GetOrCreateRaidManager();
                var queued = raidManager.QueueCount;
                var position = raidManager.GetQueuePosition(Context.User.Id);
                var current = raidManager.CurrentRaid;

                string yourStatus;
                if (position > 0)
                {
                    var request = raidManager.GetQueuedRequest(Context.User.Id);
                    var boss = request == null || request.RequestedSpecies == LairSpecies.None ? "Any" : request.RequestedSpecies.ToString();
                    yourStatus = $"#{position} of {queued} ({boss})";
                }
                else if (current != null && current.UserId == Context.User.Id)
                    yourStatus = $"Your raid for {current.RequestedSpecies} is running now";
                else
                    yourStatus = "You have no request in the queue";

                var embed = new EmbedBuilder()
                    .WithTitle("Max Lair Raid Queue")
                    .WithColor(Color.Blue)
                    .AddField("Your Position", yourStatus)
                    .AddField("Requests Waiting", queued)
                    .WithTimestamp(DateTimeOffset.UtcNow)
                    .Build();

                await ReplyAsync(embed: embed).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                await ReplyAsync($"Error checking queue: {ex.Message}").ConfigureAwait(false);
            }
        }
    }
}
