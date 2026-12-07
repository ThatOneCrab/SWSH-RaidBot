using Discord;
using Discord.Commands;
using System;
using System.Threading.Tasks;

namespace SysBot.Pokemon.Discord
{
    [Summary("Commands for Max Lair bosses")]
    public class BossesModule : ModuleBase<SocketCommandContext>
    {
        [Command("bosses")]
        [Summary("Show list of available Max Lair boss Pokémon")]
        [RequireContext(ContextType.Guild)]
        public async Task ShowBossesAsync()
        {
            try
            {
                var lairBosses = new[] 
                { 
                    "Articuno", "Azelf", "Blacephalon", "Buzzwole", "Celesteela", "Cresselia", "Dialga", "Entei",
                    "Giratina", "Groudon", "Guzzlord", "Heatran", "HoOh", "Kartana", "Kyogre", "Kyurem",
                    "Landorus", "Latias", "Latios", "Lugia", "Lunala", "Mesprit", "Mewtwo", "Moltres", "Necrozma",
                    "Nihilego", "Palkia", "Pheromosa", "Raikou", "Rayquaza", "Reshiram", "Solgaleo", "Stakataka",
                    "Suicune", "TapuBulu", "TapuFini", "TapuKoko", "TapuLele", "Thundurus", "Tornadus", "Uxie",
                    "Xerneas", "Xurkitree", "Yveltal", "Zapdos", "Zekrom", "Zygarde"
                };

                // Create embed showing all bosses in the description
                var embed = new EmbedBuilder()
                    .WithTitle("Available Max Lair Bosses")
                    .WithColor(Color.Gold)
                    .WithDescription(string.Join(", ", lairBosses));

                embed.AddField("Usage", 
                    "`@bot lair <boss_name>` - Request a specific boss\n" +
                    "`@bot lairqueue` - Check queue status",
                    false);

                embed.WithTimestamp(DateTimeOffset.UtcNow);
                embed.WithFooter("Max Lair Online Raids");

                await ReplyAsync(embed: embed.Build()).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                await ReplyAsync($"Error showing bosses: {ex.Message}").ConfigureAwait(false);
            }
        }
    }
}
