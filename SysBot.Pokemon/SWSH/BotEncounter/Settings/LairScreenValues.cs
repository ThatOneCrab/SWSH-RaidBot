using System;
using System.ComponentModel;
using System.Globalization;

namespace SysBot.Pokemon
{
    [TypeConverter(typeof(ExpandableObjectConverter))]
    public class LairScreenValues
    {
        private const string Lair = nameof(Lair);
        public override string ToString() => "Lair Screen Values";

        [Category(Lair), Description("Lair Lobby (CurrentScreen).")]
        public string LairLobbyValue { get; set; } = "0x00008FE0";

        [Category(Lair), Description("Lair Adventure Path (CurrentScreen).")]
        public string LairAdventurePathValue { get; set; } = "0x0000CAD8";

        [Category(Lair), Description("Lair Dmax Band Animation (MiscScreen).")]
        public string LairDmaxValue { get; set; } = "0x00000B8B";

        [Category(Lair), Description("Lair Battle Menu (MiscScreen).")]
        public string LairBattleMenuValue { get; set; } = "0x0000032E";

        [Category(Lair), Description("Lair Move Selection (MiscScreen).")]
        public string LairMovesMenuValue { get; set; } = "0x00000387";

        [Category(Lair), Description("Lair Catch Screen (MiscScreen). Used to detect when a Pokémon can be caught.")]
        public string LairCatchScreenValue { get; set; } = "0x000003C9";

        [Category(Lair), Description("Lair Rewards Screen (CurrentScreen).")]
        public string LairRewardsScreenValue { get; set; } = "0x00008DC0";

        [Category(Lair), Description("Pok\u00e9mon Summary screen (MiscScreen). When this shows up mid-battle the bot presses B to get back to the move menu. Leave empty to disable. If the bot gets stuck in the summary, the log prints the current screen value so you can enter it here.")]
        public string LairSummaryScreenValue { get; set; } = string.Empty;

        public static ushort Parse(string? text, ushort fallback)
        {
            var value = text?.Trim() ?? string.Empty;
            if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                value = value.Substring(2);
            return ushort.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var result) ? result : fallback;
        }
    }
}
