using System.ComponentModel;

namespace SysBot.Pokemon
{
    public class MaxLairSettings
    {
        private const string SWSH_MaxLair = nameof(SWSH_MaxLair);
        public override string ToString() => "Max Lair Settings";

        [Category(SWSH_MaxLair), Description("Edit the lair path to the selected species. Ignored if None.")]
        public LairSpecies EditLairPath { get; set; } = LairSpecies.None;

        [Category(SWSH_MaxLair), Description("Inject 1HKO cheat to rush the enemies. It is unlikely to be able to complete an adventure without this cheat enabled.")]
        public bool InstantKill { get; set; } = true;

        [Category(SWSH_MaxLair), Description("IMPORTANT: Disable this for online raids to avoid being banned. The online settings can override this per-raid.")]
        public bool AllowInstantKillOnline { get; set; } = false;

        [Category(SWSH_MaxLair), Description("Only keep Shiny Legendaries if set to False. Keep all random shiny found during the adventure otherwise.")]
        public bool KeepShinies { get; set; } = true;

        [Category(SWSH_MaxLair), Description("Reset the caught flag of every Legendary before each adventure, so they can keep being hunted after one is caught.")]
        public bool ResetLegendaryCaughtFlag { get; set; } = true;
    }
}