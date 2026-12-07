using System.ComponentModel;

namespace SysBot.Pokemon
{
    public class MaxLairOnlineSettings
    {
        private const string OnlineLair = nameof(OnlineLair);
        public override string ToString() => "Max Lair Online Settings";

        [Category(OnlineLair), Description("When enabled, the bot will go online when starting a Max Lair raid.")]
        public bool EnableOnlineMode { get; set; } = false;

        [Category(OnlineLair), Description("Disable 1HKO cheat when hosting online raids (required to avoid bans). Set to true to disable the cheat for online raids.")]
        public bool DisableOHKO { get; set; } = true;

        [Category(OnlineLair), Description("Discord channel ID where shiny Pokémon from raids will be posted.")]
        public ulong ShinyResultsChannel { get; set; } = 0;

        [Category(OnlineLair), Description("Discord channel ID for raid request commands.")]
        public ulong RaidRequestChannel { get; set; } = 0;

        [Category(OnlineLair), Description("Number of raid requests to queue before starting. Set to 0 to start immediately.")]
        public int QueueSize { get; set; } = 1;

        [Category(OnlineLair), Description("Enable automatic injection of Pokéballs for raids.")]
        public bool AutoInjectPokeballs { get; set; } = true;

        [Category(OnlineLair), Description("Enable automatic injection of Ore for raids.")]
        public bool AutoInjectOre { get; set; } = true;

        [Category(OnlineLair), Description("Time in seconds to wait for internet connection when going online.")]
        public int ConnectionWaitTime { get; set; } = 15;
    }
}
