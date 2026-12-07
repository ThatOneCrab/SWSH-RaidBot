using Discord;
using Discord.Commands;
using System;
using System.Threading.Tasks;

namespace SysBot.Pokemon.Discord
{
    /// <summary>
    /// Commands to add/remove the current channel from the Max Lair online channel lists.
    /// </summary>
    public class LairChannelModule : ModuleBase<SocketCommandContext>
    {
        private static MaxLairOnlineConfig? Config => SysCordSettings.HubConfig?.SWSH_MaxLairOnline;

        private RemoteControlAccess GetReference() => new()
        {
            ID = Context.Channel.Id,
            Name = Context.Channel.Name,
            Comment = $"Added by {Context.User.Username} on {DateTime.Now:yyyy.MM.dd-hh:mm:ss}",
        };

        private async Task AddAsync(Func<MaxLairOnlineConfig, RemoteControlAccessList> select, string label)
        {
            var config = Config;
            if (config == null)
            {
                await ReplyAsync("Max Lair online settings not configured.").ConfigureAwait(false);
                return;
            }

            var list = select(config);
            if (list.Contains(Context.Channel.Id))
            {
                await ReplyAsync($"This channel is already in the {label} list.").ConfigureAwait(false);
                return;
            }

            list.AddIfNew(new[] { GetReference() });
            await ReplyAsync($"Added this channel to the {label} list.").ConfigureAwait(false);
        }

        private async Task RemoveAsync(Func<MaxLairOnlineConfig, RemoteControlAccessList> select, string label)
        {
            var config = Config;
            if (config == null)
            {
                await ReplyAsync("Max Lair online settings not configured.").ConfigureAwait(false);
                return;
            }

            var id = Context.Channel.Id;
            var removed = select(config).RemoveAll(z => z.ID == id);
            await ReplyAsync(removed > 0
                ? $"Removed this channel from the {label} list."
                : $"This channel is not in the {label} list.").ConfigureAwait(false);
        }

        [Command("addraidinfochannel")]
        [Summary("Adds this channel to the raid info channels (lobby, battle and completion embeds).")]
        [RequireOwner]
        public Task AddRaidInfoChannelAsync() => AddAsync(c => c.RaidInfoChannels, "raid info");

        [Command("removeraidinfochannel")]
        [Summary("Removes this channel from the raid info channels.")]
        [RequireOwner]
        public Task RemoveRaidInfoChannelAsync() => RemoveAsync(c => c.RaidInfoChannels, "raid info");

        [Command("addshinychannel")]
        [Alias("addshinyresultschannel")]
        [Summary("Adds this channel to the shiny results channels.")]
        [RequireOwner]
        public Task AddShinyChannelAsync() => AddAsync(c => c.ShinyResultsChannels, "shiny results");

        [Command("removeshinychannel")]
        [Alias("removeshinyresultschannel")]
        [Summary("Removes this channel from the shiny results channels.")]
        [RequireOwner]
        public Task RemoveShinyChannelAsync() => RemoveAsync(c => c.ShinyResultsChannels, "shiny results");

        [Command("addraidrequestchannel")]
        [Summary("Adds this channel to the channels where raid requests are allowed.")]
        [RequireOwner]
        public Task AddRaidRequestChannelAsync() => AddAsync(c => c.RaidRequestChannels, "raid request");

        [Command("removeraidrequestchannel")]
        [Summary("Removes this channel from the raid request channels.")]
        [RequireOwner]
        public Task RemoveRaidRequestChannelAsync() => RemoveAsync(c => c.RaidRequestChannels, "raid request");
    }
}
