using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using PKHeX.Core;

namespace SysBot.Pokemon
{
    public enum LairMoveCategory
    {
        Status,
        Physical,
        Special,
    }

    public enum LairMoveTarget
    {
        AllAdjacentOpponents,
        AllAdjacent,
        AllAllies,
        AllyOrSelf,
        Ally,
        AnyExceptSelf,
        Self,
        SideSelf,
        SideAll,
        Counter,
        All,
        Opponent,
        RandomOpponent,
    }

    public enum LairStatusCondition
    {
        NoCondition,
        Paralyzed,
        Asleep,
        Frozen,
        Burned,
        Poisoned,
    }

    public enum LairPriorityMoves : ushort
    {
        Accelerock = 709,
        FakeOut = 252,
        ExtremeSpeed = 245,
        Feint = 364,
        FirstImpression = 660,
        AquaJet = 453,
        BulletPunch = 418,
        IceShard = 420,
        MachPunch = 183,
        QuickAttack = 98,
        ShadowSneak = 425,
        SuckerPunch = 389,
        VacuumWave = 410,
        WaterShuriken = 594,
    }

    /// <summary>
    /// Move data (from MoveInfo.json) and the damage weighting used to pick moves and decide on upgrades in Max Lair battles.
    /// Ported from NotForkBot.NET's LairBotUtil.
    /// </summary>
    public class LairMoveData
    {
        public class MoveEntry
        {
            public int MoveID { get; set; }
            public string Name { get; set; } = string.Empty;
            public int Type { get; set; }
            public LairMoveCategory Category { get; set; }
            public int Power { get; set; }
            public int Accuracy { get; set; }
            public int Priority { get; set; }
            public int EffectSequence { get; set; }
            public int Recoil { get; set; }
            public int PowerGmax { get; set; }
            public bool Contact { get; set; }
            public bool Charge { get; set; }
            public bool Recharge { get; set; }
            public bool Sound { get; set; }
            public bool Gravity { get; set; }
            public bool Defrost { get; set; }
            public LairMoveTarget Target { get; set; }
        }

        private class MoveRoot
        {
            public List<MoveEntry> Moves { get; set; } = new();
        }

        private static Dictionary<int, MoveEntry>? _moves;

        public static Dictionary<int, MoveEntry> Moves => _moves ??= Load();

        private static Dictionary<int, MoveEntry> Load()
        {
            var assembly = typeof(LairMoveData).Assembly;
            var name = assembly.GetManifestResourceNames().FirstOrDefault(z => z.EndsWith("MoveInfo.json", StringComparison.OrdinalIgnoreCase));
            if (name == null)
                return new Dictionary<int, MoveEntry>();

            using var stream = assembly.GetManifestResourceStream(name)!;
            using var reader = new StreamReader(stream);
            var root = JsonConvert.DeserializeObject<MoveRoot>(reader.ReadToEnd());
            return root?.Moves.GroupBy(z => z.MoveID).ToDictionary(z => z.Key, z => z.First()) ?? new Dictionary<int, MoveEntry>();
        }

        public static MoveEntry? Get(int id) => Moves.TryGetValue(id, out var move) ? move : null;

        public static string GetMoveName(int id) => Moves.TryGetValue(id, out var move) ? move.Name : $"Move {id}";

        // Remaining turns of the terrain boost that Dynamax moves set up. -1 means none is active.
        public int TerrainDur = -1;

        public static int CalculateEffectiveStat(int statIV, int statEV, int statBase, int level) => ((statIV + (2 * statBase) + (statEV / 4)) * level / 100) + 5; // Taken from PKHeX

        public static int PriorityIndex(PK8 pk)
        {
            for (var i = 0; i < pk.Moves.Length; i++)
            {
                if (Enum.IsDefined(typeof(LairPriorityMoves), pk.Moves[i]))
                    return i;
            }
            return -1;
        }

        // Attacker rows, defender columns. Order: Normal, Fighting, Flying, Poison, Ground, Rock, Bug, Ghost, Steel, Fire, Water, Grass, Electric, Psychic, Ice, Dragon, Dark, Fairy.
        private static readonly double[][] TypeChart =
        {
            new[] { 1.0, 1.0, 1.0, 1.0, 1.0, 0.5, 1.0, 0.0, 0.5, 1.0, 1.0, 1.0, 1.0, 1.0, 1.0, 1.0, 1.0, 1.0 }, // Normal
            new[] { 2.0, 1.0, 0.5, 0.5, 1.0, 2.0, 0.5, 0.0, 2.0, 1.0, 1.0, 1.0, 1.0, 0.5, 2.0, 1.0, 2.0, 0.5 }, // Fighting
            new[] { 1.0, 2.0, 1.0, 1.0, 1.0, 0.5, 2.0, 1.0, 0.5, 1.0, 1.0, 2.0, 0.5, 1.0, 1.0, 1.0, 1.0, 1.0 }, // Flying
            new[] { 1.0, 1.0, 1.0, 0.5, 0.5, 0.5, 1.0, 0.5, 0.0, 1.0, 1.0, 2.0, 1.0, 1.0, 1.0, 1.0, 1.0, 2.0 }, // Poison
            new[] { 1.0, 1.0, 0.0, 2.0, 1.0, 2.0, 0.5, 1.0, 2.0, 2.0, 1.0, 0.5, 2.0, 1.0, 1.0, 1.0, 1.0, 1.0 }, // Ground
            new[] { 1.0, 0.5, 2.0, 1.0, 0.5, 1.0, 2.0, 1.0, 0.5, 2.0, 1.0, 1.0, 1.0, 1.0, 2.0, 1.0, 1.0, 1.0 }, // Rock
            new[] { 1.0, 0.5, 0.5, 0.5, 1.0, 1.0, 1.0, 0.5, 0.5, 0.5, 1.0, 2.0, 1.0, 2.0, 1.0, 1.0, 2.0, 0.5 }, // Bug
            new[] { 0.0, 1.0, 1.0, 1.0, 1.0, 1.0, 1.0, 2.0, 1.0, 1.0, 1.0, 1.0, 1.0, 2.0, 1.0, 1.0, 0.5, 1.0 }, // Ghost
            new[] { 1.0, 1.0, 1.0, 1.0, 1.0, 2.0, 1.0, 1.0, 0.5, 0.5, 0.5, 1.0, 0.5, 1.0, 2.0, 1.0, 1.0, 2.0 }, // Steel
            new[] { 1.0, 1.0, 1.0, 1.0, 1.0, 0.5, 2.0, 1.0, 2.0, 0.5, 0.5, 2.0, 1.0, 1.0, 2.0, 0.5, 1.0, 1.0 }, // Fire
            new[] { 1.0, 1.0, 1.0, 1.0, 2.0, 2.0, 1.0, 1.0, 1.0, 2.0, 0.5, 0.5, 1.0, 1.0, 1.0, 0.5, 1.0, 1.0 }, // Water
            new[] { 1.0, 1.0, 0.5, 0.5, 2.0, 2.0, 0.5, 1.0, 0.5, 0.5, 2.0, 0.5, 1.0, 1.0, 1.0, 0.5, 1.0, 1.0 }, // Grass
            new[] { 1.0, 1.0, 2.0, 1.0, 0.0, 1.0, 1.0, 1.0, 1.0, 1.0, 2.0, 0.5, 0.5, 1.0, 1.0, 0.5, 1.0, 1.0 }, // Electric
            new[] { 1.0, 2.0, 1.0, 2.0, 1.0, 1.0, 1.0, 1.0, 0.5, 1.0, 1.0, 1.0, 1.0, 0.5, 1.0, 1.0, 0.0, 1.0 }, // Psychic
            new[] { 1.0, 1.0, 2.0, 1.0, 2.0, 1.0, 1.0, 1.0, 0.5, 0.5, 0.5, 2.0, 1.0, 1.0, 0.5, 2.0, 1.0, 1.0 }, // Ice
            new[] { 1.0, 1.0, 1.0, 1.0, 1.0, 1.0, 1.0, 1.0, 0.5, 1.0, 1.0, 1.0, 1.0, 1.0, 1.0, 2.0, 1.0, 0.0 }, // Dragon
            new[] { 1.0, 0.5, 1.0, 1.0, 1.0, 1.0, 1.0, 2.0, 1.0, 1.0, 1.0, 1.0, 1.0, 2.0, 1.0, 1.0, 0.5, 0.5 }, // Dark
            new[] { 1.0, 2.0, 1.0, 0.5, 1.0, 1.0, 1.0, 1.0, 0.5, 0.5, 1.0, 1.0, 1.0, 1.0, 1.0, 2.0, 2.0, 1.0 }, // Fairy
        };

        private static double[] TypeDamageMultiplier(int[] enemyTypes, int moveType)
        {
            double[] effectiveness = { -1, -1 };
            for (var i = 0; i < enemyTypes.Length; i++)
            {
                var defender = enemyTypes[i];
                effectiveness[i] = moveType >= 0 && moveType < 18 && defender >= 0 && defender < 18 ? TypeChart[moveType][defender] : 1.0;
            }
            return effectiveness;
        }

        // Type indices match the order of the chart above.
        private const int Normal = 0, Flying = 2, Ground = 4, Fire = 9, Water = 10, Grass = 11, Electric = 12, Psychic = 13, Ice = 14, Dark = 16, Fairy = 17;

        private static bool AbilityImmunity(int ourAbility, int enemyAbility, int[] enemyTypes, int ourMoveType, int ourMoveID, PK8[]? party = null)
        {
            if (ourAbility == (int)Ability.Turboblaze || ourAbility == (int)Ability.Teravolt || ourAbility == (int)Ability.MoldBreaker)
                return false;

            var partyStop = false;
            if (party != null)
            {
                if (ourMoveType == Water)
                    partyStop = party.Any(x => x.Ability == (int)Ability.StormDrain);
                else if (ourMoveType == Electric)
                    partyStop = party.Any(x => x.Ability == (int)Ability.LightningRod);
            }

            if (partyStop)
                return true;

            if (ourMoveType == Ground && ourMoveID != (int)Move.ThousandArrows && enemyTypes.Contains(Flying))
                return true;

            return enemyAbility switch
            {
                (int)Ability.DrySkin or (int)Ability.WaterAbsorb or (int)Ability.StormDrain when ourMoveType == Water => true,
                (int)Ability.VoltAbsorb or (int)Ability.LightningRod or (int)Ability.MotorDrive when ourMoveType == Electric => true,
                (int)Ability.Levitate when ourMoveType == Ground => true,
                (int)Ability.FlashFire when ourMoveType == Fire => true,
                (int)Ability.SapSipper when ourMoveType == Grass => true,
                _ => false,
            };
        }

        /// <summary>
        /// Weighs each of the attacker's moves against the defender. Higher is better. Moves with no PP get a large negative weight.
        /// </summary>
        public double[] WeightedDamage(PK8[] party, PK8 pk, PK8 lairPk, bool dmax)
        {
            if (TerrainDur >= 0)
                --TerrainDur;

            int[] movePP = { pk.Move1_PP, pk.Move2_PP, pk.Move3_PP, pk.Move4_PP };
            var dmgCalc = new double[4];
            int[] enemyTypes = { lairPk.PersonalInfo.Type1, lairPk.PersonalInfo.Type2 };
            var encAbility = lairPk.Ability;
            var ourAbility = pk.Ability;

            for (var i = 0; i < pk.Moves.Length; i++)
            {
                var move = Get(pk.Moves[i]);
                if (move == null)
                {
                    dmgCalc[i] = -100.0;
                    continue;
                }

                var typeMultiplier = -1.0;
                var power = Convert.ToDouble(move.Power);
                var immune = AbilityImmunity(pk.Ability, lairPk.Ability, enemyTypes, move.Type, move.MoveID, party);

                var typeMulti = move.Category == LairMoveCategory.Status ? new[] { 1.0, 1.0 } : TypeDamageMultiplier(enemyTypes, move.Type);
                if (typeMulti[0] == 0.0 || typeMulti[1] == 0.0)
                    typeMultiplier = 0.0;
                else if (typeMulti[0] == 0.5 && typeMulti[1] == 0.5 && enemyTypes[0] != enemyTypes[1])
                    typeMultiplier = 0.25;
                else if (typeMulti[0] == 0.5 || typeMulti[1] == 0.5)
                    typeMultiplier = 0.5;
                else if (typeMulti[0] == 1.0 && typeMulti[1] == 1.0)
                    typeMultiplier = 1.0;
                else if (typeMulti[0] == 2.0 && typeMulti[1] == 2.0 && enemyTypes[0] != enemyTypes[1])
                    typeMultiplier = 4.0;
                else if (typeMulti[0] == 2.0 || typeMulti[1] == 2.0)
                    typeMultiplier = 2.0;

                if (immune || (move.MoveID == (int)Move.WillOWisp && enemyTypes.Contains(Fire)) || (move.MoveID == (int)Move.DreamEater && lairPk.Status_Condition != (int)LairStatusCondition.Asleep))
                    typeMultiplier = -1.0;

                var target = move.Target switch
                {
                    LairMoveTarget.All or LairMoveTarget.AllAdjacentOpponents => 0.75,
                    _ => 1.0,
                };

                var ownType = pk.PersonalInfo.Type1 == move.Type || pk.PersonalInfo.Type2 == move.Type;
                var stab = ourAbility == (int)Ability.Adaptability && ownType ? 2.0 : ownType ? 1.5 : 1.0;
                var multiplier = movePP[i] == 0 || (move.MoveID == (int)Move.SteelRoller && TerrainDur == -1) ? -100.0 : 1.0;

                multiplier *= encAbility switch // Target ability influence
                {
                    (int)Ability.Fluffy => move.Type == Fire && !move.Contact ? 2.0 : 0.5,
                    (int)Ability.DrySkin => move.Type == Fire ? 1.25 : move.Type == Water ? -1.25 : 1.0,
                    (int)Ability.ThickFat => move.Type == Fire || move.Type == Ice ? 0.5 : 1.0,
                    (int)Ability.Heatproof => move.Type == Fire ? 0.5 : 1.0,
                    (int)Ability.PrismArmor => typeMultiplier >= 2.0 ? 0.75 : 1.0,
                    (int)Ability.PunkRock => move.Sound ? 0.5 : 1.0,
                    _ => 1.0,
                };

                multiplier *= ourAbility switch // Our ability influence
                {
                    (int)Ability.TintedLens => typeMultiplier < 1.0 ? 2.0 : 1.0,
                    (int)Ability.IronFist => move.Name.Contains("Punch") || move.Name.Contains("Hammer") || move.MoveID == (int)Move.MeteorMash || move.MoveID == (int)Move.SkyUppercut ? 1.2 : 1.0,
                    (int)Ability.StrongJaw => move.Name.Contains("Fang") || move.MoveID == (int)Move.Bite || move.MoveID == (int)Move.Crunch || move.MoveID == (int)Move.JawLock ? 1.5 : 1.0,
                    (int)Ability.Adaptability => move.Type == pk.PersonalInfo.Type1 || move.Type == pk.PersonalInfo.Type2 ? 1.75 : 1.0,
                    (int)Ability.PunkRock => move.Sound ? 1.3 : 1.0,
                    (int)Ability.Normalize or (int)Ability.Refrigerate or (int)Ability.Aerilate or (int)Ability.Galvanize or (int)Ability.Pixilate => move.Type == Normal ? 1.2 : 1.0,
                    _ => 1.0,
                };

                multiplier *= pk.HeldItem switch // Held item influence
                {
                    268 => typeMultiplier >= 2 ? 1.2 : 1.0, // Expert Belt
                    270 => 1.3, // Life Orb
                    _ => 1.0,
                };

                var auras = ourAbility == (int)Ability.FairyAura || encAbility == (int)Ability.FairyAura;
                var darkAuras = ourAbility == (int)Ability.DarkAura || encAbility == (int)Ability.DarkAura;
                var auraBreak = ourAbility == (int)Ability.AuraBreak || encAbility == (int)Ability.AuraBreak;
                multiplier *= move.Type switch
                {
                    Fairy => auras && auraBreak ? 0.75 : auras ? 1.33 : 1.0,
                    Dark => auras && auraBreak ? 0.75 : darkAuras ? 1.33 : 1.0,
                    _ => 1.0,
                };

                multiplier *= target * 0.925 * typeMultiplier * stab * (dmax ? 1.0 : move.Accuracy / 100.0);

                var physical = move.Category == LairMoveCategory.Physical;
                var bodyPress = move.MoveID == (int)Move.BodyPress;
                var foulPlay = move.MoveID == (int)Move.FoulPlay;
                var psy = move.MoveID == (int)Move.Psyshock || move.MoveID == (int)Move.Psystrike;

                double effectiveAttack = physical
                    ? CalculateEffectiveStat(bodyPress ? pk.IV_DEF : foulPlay ? lairPk.IV_ATK : pk.IV_ATK, bodyPress ? pk.EV_DEF : foulPlay ? lairPk.EV_ATK : pk.EV_ATK, bodyPress ? pk.PersonalInfo.DEF : foulPlay ? lairPk.PersonalInfo.ATK : pk.PersonalInfo.ATK, pk.CurrentLevel)
                    : CalculateEffectiveStat(pk.IV_SPA, pk.EV_SPA, pk.PersonalInfo.SPA, pk.CurrentLevel);

                double effectiveDefense = physical
                    ? CalculateEffectiveStat(lairPk.IV_DEF, lairPk.EV_DEF, lairPk.PersonalInfo.DEF, lairPk.CurrentLevel)
                    : CalculateEffectiveStat(psy ? lairPk.IV_DEF : lairPk.IV_SPD, psy ? lairPk.EV_DEF : lairPk.EV_SPD, psy ? lairPk.PersonalInfo.DEF : lairPk.PersonalInfo.SPD, lairPk.CurrentLevel);

                power *= move.MoveID switch
                {
                    (int)Move.Acrobatics => pk.HeldItem == 0 && !dmax ? 2.0 : 1.0,
                    (int)Move.Hex => lairPk.Status_Condition != (int)LairStatusCondition.NoCondition && !dmax ? 2.0 : 1.0,
                    (int)Move.Venoshock => lairPk.Status_Condition == (int)LairStatusCondition.Poisoned && !dmax ? 2.0 : 1.0,
                    (int)Move.DreamEater => lairPk.Status_Condition == (int)LairStatusCondition.Asleep && !dmax ? 1.5 : 1.0,
                    _ => dmax ? 2.0 : 1.0,
                };

                var status = pk.Status_Condition switch // Add extra weight based on niche circumstances
                {
                    (int)LairStatusCondition.Burned => move.Category == LairMoveCategory.Physical && ourAbility != (int)Ability.Guts ? 0.5 : 1.0,
                    (int)LairStatusCondition.Frozen => move.Defrost ? 10.0 : 1.0,
                    (int)LairStatusCondition.Asleep => move.MoveID == (int)Move.Snore || move.MoveID == (int)Move.SleepTalk ? 10.0 : 1.0,
                    _ => 1.0,
                };

                var usefulStatus = (!dmax && ((move.MoveID == (int)Move.Toxic && lairPk.Status_Condition != (int)LairStatusCondition.Poisoned) || move.MoveID == (int)Move.Counter || move.MoveID == (int)Move.LifeDew ||
                    move.MoveID == (int)Move.WideGuard || (move.MoveID == (int)Move.Yawn && lairPk.Status_Condition != (int)LairStatusCondition.Asleep)))
                    || (move.MoveID == (int)Move.Protect && dmax) ? 1.2 : 1.0;

                power *= status * (!dmax && (move.Charge || move.Recharge) ? 0.5 : 1.0);

                var terrain = 1.0;
                if (dmax || TerrainDur > 0)
                {
                    terrain = move.Type switch
                    {
                        Fire or Water => 1.5,
                        Grass or Electric or Psychic => 1.3,
                        _ => 1.0,
                    };

                    if (terrain > 1.0 && TerrainDur < 0)
                        TerrainDur = 5;
                }

                power *= terrain;
                dmgCalc[i] = ((((2 * pk.CurrentLevel / 5) + 2) * power * (effectiveAttack / effectiveDefense) / 50) + 2) * multiplier * usefulStatus;
            }
            return dmgCalc;
        }

        /// <summary>
        /// Decides whether a lair encounter is better than the current Pokémon. Ported from NotForkBot's CheckIfUpgrade.
        /// </summary>
        public bool IsUpgrade(PK8[] party, PK8 current, PK8 lairPk, PK8 boss)
        {
            var dmgWeightPlayer = WeightedDamage(party, current.Species == (int)Species.Ditto ? boss : current, boss, false);
            var dmgWeightLair = WeightedDamage(new[] { new PK8() }, lairPk, boss, false);
            return dmgWeightLair.Max() > dmgWeightPlayer.Max();
        }
    }
}
