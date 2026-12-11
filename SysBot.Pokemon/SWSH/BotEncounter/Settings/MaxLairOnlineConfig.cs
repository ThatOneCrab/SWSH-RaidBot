using System.ComponentModel;
using SysBot.Base;

namespace SysBot.Pokemon
{
    public class MaxLairOnlineConfig : IBotStateSettings
    {
        public override string ToString() => "Max Lair Online Settings";

        // ========== INTERFACE REQUIREMENTS ==========

        [Category("General"), Description("When enabled, the screen will be turned off during normal bot loop operation to save power.")]
        public bool ScreenOff { get; set; } = false;

        // ========== MAX LAIR SETTINGS ==========

        [Category("Max Lair"), Description("Edit the lair path to the selected species. Ignored if None.")]
        public LairSpecies EditLairPath { get; set; } = LairSpecies.None;

        [Category("Max Lair"), Description("Only keep Shiny Legendaries if set to False. Keep all random shiny found during the adventure otherwise.")]
        public bool KeepShinies { get; set; } = true;

        // ========== ONLINE SETTINGS ==========

        [Category("Online"), Description("Enable automatic online hosting for raids.")]
        public bool EnableOnlineMode { get; set; } = true;

        [Category("Online"), Description("Number of raid requests to queue before starting. Set to 0 to start immediately.")]
        public int QueueSize { get; set; } = 1;

        [Category("Online"), Description("Time in seconds to wait for internet connection when going online.")]
        public int ConnectionWaitTime { get; set; } = 15;

        [Category("Online"), Description("Failsafe: if a raid is still running this many minutes after it started, close and restart the game so the bot can't stay stuck. Set to 0 to disable.")]
        public int RaidTimeLimitMinutes { get; set; } = 40;

        [Category("Max Lair"), Description("Reset the caught flag of every Legendary before each raid, so they can keep being hunted after one is caught.")]
        public bool ResetLegendaryCaughtFlag { get; set; } = true;

        [Category("Catching"), Description("Catch the regular Pokémon found during the adventure so they can be checked for shininess. The Legendary is always caught.")]
        public bool CatchLairPokemon { get; set; } = true;

        [Category("Catching"), Description("Catch a regular Pokémon and swap it in when its total stats are higher than your current Pokémon's.")]
        public bool UpgradePokemon { get; set; } = false;

        [Category("Catching"), Description("Ball used to catch the regular Pokémon. It is injected automatically so you never run out.")]
        public LairBall LairBall { get; set; } = LairBall.Poke;

        [Category("Catching"), Description("Ball used to catch the Legendary boss. It is injected automatically so you never run out.")]
        public LairBall BossBall { get; set; } = LairBall.Poke;

        [Category("Catching"), Description("Screen offset values used to detect Lair screens.")]
        public LairScreenValues LairScreenValues { get; set; } = new();

        // ========== DISCORD INTEGRATION ==========

        [Category("Discord"), Description("Discord channel IDs for raid information logs (boss, code, battles, results). Embeds are posted to every channel listed.")]
        public RemoteControlAccessList RaidInfoChannels { get; set; } = new();

        [Category("Discord"), Description("Discord channel IDs where shiny Pokémon results and files will be posted. Posted to every channel listed.")]
        public RemoteControlAccessList ShinyResultsChannels { get; set; } = new();

        [Category("Discord"), Description("Discord channel IDs where raid request commands are allowed. If empty, any channel can be used.")]
        public RemoteControlAccessList RaidRequestChannels { get; set; } = new();

        // ========== SAFETY SETTINGS ==========

        [Category("Safety"), Description("1HKO (OHKO) is always disabled for online raids, because using it online risks a ban. This setting is kept for the config file and cannot enable it.")]
        public bool DisableOHKO { get; set; } = true;

        [Category("Max Lair"), Description("Dynamax or Gigantamax when the option is available during an online raid battle.")]
        public bool UseDynamax { get; set; } = true;

        [Category("Max Lair"), Description("Pick the move that does the most estimated damage each turn instead of always using the highlighted move.")]
        public bool SmartMoveSelection { get; set; } = true;

        [Category("Safety"), Description("Enable automatic injection of Pokéballs for raids.")]
        public bool AutoInjectPokeballs { get; set; } = true;

        [Category("Safety"), Description("Enable automatic injection of Ore for raids.")]
        public bool AutoInjectOre { get; set; } = true;

        public int AddCompletedEncounters() => 0;
        public int AddCompletedLegends() => 0;
    }
}
