using System.Diagnostics;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using System;
using PKHeX.Core;
using static SysBot.Base.SwitchButton;
using static SysBot.Pokemon.PokeDataOffsets;
using SysBot.Base;

namespace SysBot.Pokemon
{
    public sealed class EncounterBotLair : EncounterBot
    {
        private static MaxLairRaidManager? _raidManager;

        public static MaxLairRaidManager GetOrCreateRaidManager()
        {
            return _raidManager ??= new MaxLairRaidManager();
        }

        public EncounterBotLair(PokeBotState cfg, PokeBotHub<PK8> hub) : base(cfg, hub)
        {
        }

        protected override async Task EncounterLoop(SAV8SWSH sav, CancellationToken token)
        {
            Log("Identifying trainer data of the host console.");
            var trainer = await IdentifyTrainer(token).ConfigureAwait(false);
            hostName = trainer.OT;

            try
            {
                await InitializeHardware(Settings, token).ConfigureAwait(false);
                Log($"Starting main MaxLairBot loop.");
                Config.IterateNextRoutine();

                // Determine if this is online mode based on routine type
                bool isOnlineMode = Config.NextRoutineType == PokeRoutineType.SWSH_MaxLairOnline;

                if (isOnlineMode)
                {
                    await OnlineLairLoop(token).ConfigureAwait(false);
                }
                else
                {
                    await InnerLoop(token).ConfigureAwait(false);
                }
            }
#pragma warning disable CA1031 // Do not catch general exception types
            catch (Exception e)
#pragma warning restore CA1031 // Do not catch general exception types
            {
                Log(e.Message);
            }

            Log($"Ending {nameof(EncounterBotLair)} loop.");
            await HardStop().ConfigureAwait(false);
        }

        private int completedAdventures;
        private uint? detectedSpeciesOffset;
        private string hostName = string.Empty;
        private const uint standardDemage = 0x7900E808;
        private const uint alteredDemage = 0x7900E81F;

        private async Task OnlineLairLoop(CancellationToken token)
        {
            var manager = GetOrCreateRaidManager();
            var settings = Hub.Config.SWSH_MaxLairOnline;

            Log("Max Lair Online mode activated. Bot is now online and waiting for raid requests...");
            manager.SetOnlineStatus(true);

            // Detect offset version once at startup
            bool canEditSpecies = true;
            uint pathOffset = LairSpeciesSelector;

            var current_try1 = await Connection.ReadBytesAsync(LairSpeciesSelector, 2, token).ConfigureAwait(false);
            var current_try2 = await Connection.ReadBytesAsync(LairSpeciesSelector2, 2, token).ConfigureAwait(false);

            var val1 = BitConverter.ToInt16(current_try1, 0);
            var val2 = BitConverter.ToInt16(current_try2, 0);

            Log($"Offset detection: Offset1 value = {val1}, Offset2 value = {val2}");

            if (Enum.IsDefined(typeof(LairSpecies), (ushort)val1))
            {
                pathOffset = LairSpeciesSelector;
                Log($"Using LairSpeciesSelector (0x{LairSpeciesSelector:X})");
            }
            else if (Enum.IsDefined(typeof(LairSpecies), (ushort)val2))
            {
                pathOffset = LairSpeciesSelector2;
                Log($"Using LairSpeciesSelector2 (0x{LairSpeciesSelector2:X})");
            }
            else
            {
                canEditSpecies = false;
                Log("WARNING: Neither offset has valid species data!");
            }

            if (!canEditSpecies)
            {
                Log("Warning: Unable to determine correct offset for species injection. Raids will use current path.");
            }
            else
            {
                detectedSpeciesOffset = pathOffset;
                Log($"Species injection enabled. Offset: 0x{pathOffset:X}");
            }

            // 1HKO must never be active online (ban risk), regardless of any setting.
            await EnsureInstantKillDisabled(token).ConfigureAwait(false);

            // Main online loop - continuously wait for raid requests
            var loggedIdle = false;
            while (!token.IsCancellationRequested)
            {
                // A raid may already be running (for example we got pulled into another lobby). Finish it instead of hosting on top of it.
                if (await IsRaidRunning(token).ConfigureAwait(false))
                {
                    Log("A raid is already running. Playing it out before hosting another lobby.");
                    await PlayOnlineRaid(LairSpecies.None, true, null, token).ConfigureAwait(false);
                    continue;
                }

                // Check if there are pending raid requests
                if (manager.QueueCount > 0)
                {
                    loggedIdle = false;
                    var nextRaid = manager.GetNextRaid();
                    if (nextRaid != null)
                    {
                        Log($"Processing raid request from {nextRaid.UserName}: {nextRaid.RequestedSpecies}");

                        // Inject the requested species - set as class variable so ExecuteOnlineRaid can use it
                        Log($"Species to inject: {nextRaid.RequestedSpecies}");

                        // Process the raid with the species to inject
                        await ExecuteOnlineRaid(nextRaid.RequestedSpecies, token, false, nextRaid).ConfigureAwait(false);
                    }
                }
                else
                {
                    // No raids queued, log idle status
                    if (!loggedIdle)
                    {
                        Log("No requests queued. Running open lobbies with random bosses until a request comes in...");
                        loggedIdle = true;
                    }
                    var values = Enum.GetValues(typeof(LairSpecies)).Cast<LairSpecies>().Where(x => x != LairSpecies.None).ToArray();
                    var randomBoss = values[openLobbyRandom.Next(values.Length)];
                    Log($"Starting open lobby (no code) with random boss: {randomBoss}");
                    await ExecuteOnlineRaid(randomBoss, token, true).ConfigureAwait(false);
                }
            }

            manager.SetOnlineStatus(false);
        }

        private static readonly Random openLobbyRandom = new();

        private async Task EnsureInstantKillDisabled(CancellationToken token)
        {
            var state = await SwitchConnection.ReadBytesMainAsync(demageOutputOffset, 4, token).ConfigureAwait(false);
            if (!BitConverter.GetBytes(alteredDemage).SequenceEqual(state))
                return;

            Log("1HKO is active, disabling it before going online.");
            await SwitchConnection.WriteBytesMainAsync(BitConverter.GetBytes(standardDemage), demageOutputOffset, token).ConfigureAwait(false);

            var verify = await SwitchConnection.ReadBytesMainAsync(demageOutputOffset, 4, token).ConfigureAwait(false);
            if (BitConverter.GetBytes(alteredDemage).SequenceEqual(verify))
                throw new InvalidOperationException("Could not disable 1HKO. Stopping to avoid a ban.");
        }

        // Order of the caught flags in memory (one byte per boss, 0x38 apart).
        private static readonly LairSpecies[] LairFlagOrder =
        {
            LairSpecies.Zapdos, LairSpecies.Moltres, LairSpecies.Articuno, LairSpecies.Mewtwo, LairSpecies.Suicune,
            LairSpecies.Entei, LairSpecies.Raikou, LairSpecies.Lugia, LairSpecies.HoOh, LairSpecies.Latias,
            LairSpecies.Latios, LairSpecies.Groudon, LairSpecies.Kyogre, LairSpecies.Rayquaza, LairSpecies.Uxie,
            LairSpecies.Azelf, LairSpecies.Mesprit, LairSpecies.Dialga, LairSpecies.Palkia, LairSpecies.Giratina,
            LairSpecies.Heatran, LairSpecies.Cresselia, LairSpecies.Tornadus, LairSpecies.Thundurus, LairSpecies.Landorus,
            LairSpecies.Reshiram, LairSpecies.Zekrom, LairSpecies.Kyurem, LairSpecies.Xerneas, LairSpecies.Yveltal,
            LairSpecies.Zygarde, LairSpecies.TapuKoko, LairSpecies.TapuLele, LairSpecies.TapuBulu, LairSpecies.TapuFini,
            LairSpecies.Solgaleo, LairSpecies.Lunala, LairSpecies.Necrozma, LairSpecies.Nihilego, LairSpecies.Buzzwole,
            LairSpecies.Pheromosa, LairSpecies.Xurkitree, LairSpecies.Kartana, LairSpecies.Celesteela, LairSpecies.Guzzlord,
            LairSpecies.Blacephalon, LairSpecies.Stakataka,
        };

        // Clears the caught flag of the boss being hunted. With no specific boss (None), every set flag is cleared.
        private async Task ResetLegendaryCaughtFlags(LairSpecies boss, CancellationToken token)
        {
            try
            {
                var reset = 0;
                for (uint i = 0; i < LairFlagOrder.Length; i++)
                {
                    if (boss != LairSpecies.None && LairFlagOrder[i] != boss)
                        continue;

                    var offset = ResetLegendFlagOffset + (i * 0x38);
                    var flag = await Connection.ReadBytesAsync(offset, 1, token).ConfigureAwait(false);
                    if (flag[0] == 0)
                        continue;

                    await Connection.WriteBytesAsync(new byte[1], offset, token).ConfigureAwait(false);
                    Log($"Reset caught flag for {LairFlagOrder[i]}.");
                    reset++;
                }

                if (reset == 0)
                    Log(boss == LairSpecies.None ? "No Legendary caught flags needed resetting." : $"{boss} was not marked as caught, nothing to reset.");
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                Log($"Error resetting Legendary caught flags: {ex.Message}");
            }
        }

        private async Task RestartGameAfterTimeout(CancellationToken token)
        {
            await CloseGame(Hub.Config, token).ConfigureAwait(false);
            await StartGame(Hub.Config, token).ConfigureAwait(false);
            Log("Game restarted. Going back to hosting raids.");
        }

        // Reads the first rental slot once. Returns null when it doesn't hold a valid Pokemon.
        private async Task<PK8?> ReadRentalOnce(CancellationToken token)
        {
            var data = await Connection.ReadBytesAsync(RentalMon1, BoxFormatSlotSize, token).ConfigureAwait(false);
            var pk = new PK8(data);
            return pk.Species != 0 && pk.ChecksumValid ? pk : null;
        }

        // True when the game is clearly past the lobby: in a battle, on the rental/reward screens, or at a catch prompt.
        private async Task<bool> IsRaidRunning(CancellationToken token)
        {
            if (await IsInBattle(token).ConfigureAwait(false))
                return true;
            if (await IsInLairEndList(token).ConfigureAwait(false))
                return true;

            var catchScreen = LairScreenValues.Parse(Hub.Config.SWSH_MaxLairOnline.LairScreenValues.LairCatchScreenValue, 0x03C9);
            return await IsLairMiscScreen(catchScreen, token).ConfigureAwait(false);
        }

        private async Task<bool> WaitForOverworld(int timeoutMs, CancellationToken token)
        {
            for (var waited = 0; waited < timeoutMs; waited += 500)
            {
                if (await IsOnOverworld(Hub.Config, token).ConfigureAwait(false))
                    return true;
                await Task.Delay(500, token).ConfigureAwait(false);
            }
            return false;
        }

        private async Task NotifyRequester(MaxLairRaidRequest? request, string message)
        {
            if (request == null || request.UserId == 0)
                return;

            var sent = await GetOrCreateRaidManager().NotifyUserAsync(request.UserId, message).ConfigureAwait(false);
            if (!sent)
                Log($"Could not DM {request.UserName} (DMs closed or Discord not connected).");
        }

        private async Task ExecuteOnlineRaid(LairSpecies requestedSpecies, CancellationToken token, bool openLobby = false, MaxLairRaidRequest? request = null)
        {
            await NotifyRequester(request, $"Your raid for **{requestedSpecies}** is starting! I'm getting the lobby ready, your code will follow in a moment.").ConfigureAwait(false);

            lairBoss = null;

            // Ensure we're online by connecting to the internet FIRST
            await EnsureInstantKillDisabled(token).ConfigureAwait(false);
            Log("Connecting to the internet for online raid...");
            await ConnectToInternet(token).ConfigureAwait(false);

            // Inject items
            Log("Injecting raid items (Pokéballs and Dynite Ore)...");
            await InjectRaidItems(token).ConfigureAwait(false);

            if (Hub.Config.SWSH_MaxLairOnline.ResetLegendaryCaughtFlag)
                await ResetLegendaryCaughtFlags(requestedSpecies, token).ConfigureAwait(false);

            // Return to overworld after connecting to internet
            Log("Returning to overworld...");
            await ReturnToOverworld(token).ConfigureAwait(false);

            // NOW inject the species
            Log($"Injecting species: {requestedSpecies}");
            try
            {
                // Use the standard offsets for species injection
                uint pathOffset = LairSpeciesSelector;
                var testVal = await Connection.ReadBytesAsync(LairSpeciesSelector, 2, token).ConfigureAwait(false);
                var testVal2 = await Connection.ReadBytesAsync(LairSpeciesSelector2, 2, token).ConfigureAwait(false);

                // Check which offset is valid
                var val1 = BitConverter.ToInt16(testVal, 0);
                var val2 = BitConverter.ToInt16(testVal2, 0);
                Log($"Species selector values: 0x{LairSpeciesSelector:X} = {val1}, 0x{LairSpeciesSelector2:X} = {val2}");

                if (detectedSpeciesOffset is uint detected)
                {
                    // Use the address found at startup; re-detecting each raid can pick a stale one.
                    pathOffset = detected;
                }
                else if (!Enum.IsDefined(typeof(LairSpecies), (ushort)val1))
                {
                    pathOffset = LairSpeciesSelector2;
                }

                // Inject the species
                if (requestedSpecies != LairSpecies.None)
                {
                    var wantedPath = BitConverter.GetBytes((ushort)requestedSpecies);
                    await Connection.WriteBytesAsync(wantedPath, pathOffset, token);
                    Log($"✓ Injected {requestedSpecies} at offset 0x{pathOffset:X}");

                    // Wait for injection to take effect
                    await Task.Delay(1_000, token).ConfigureAwait(false);

                    // Read it back so a failed write doesn't silently start the wrong boss.
                    var verified = false;
                    for (var attempt = 0; attempt < 3 && !verified; attempt++)
                    {
                        var check = await Connection.ReadBytesAsync(pathOffset, 2, token).ConfigureAwait(false);
                        if (BitConverter.ToUInt16(check, 0) == (ushort)requestedSpecies)
                        {
                            verified = true;
                            break;
                        }

                        Log($"Species at 0x{pathOffset:X} reads {BitConverter.ToUInt16(check, 0)}, expected {(ushort)requestedSpecies}. Re-injecting (attempt {attempt + 1}/3)...");
                        await Connection.WriteBytesAsync(wantedPath, pathOffset, token).ConfigureAwait(false);
                        await Task.Delay(1_000, token).ConfigureAwait(false);
                    }

                    // Last resort for this raid only: also write the other known selector. The saved address is left unchanged.
                    if (!verified && detectedSpeciesOffset != null)
                    {
                        var other = pathOffset == LairSpeciesSelector ? LairSpeciesSelector2 : LairSpeciesSelector;
                        Log($"Could not confirm species at 0x{pathOffset:X}. Also injecting at 0x{other:X} for this raid.");
                        await Connection.WriteBytesAsync(wantedPath, other, token).ConfigureAwait(false);
                        await Task.Delay(1_000, token).ConfigureAwait(false);
                    }
                }
            }
            catch (Exception ex)
            {
                Log($"Error injecting species: {ex.Message}");
            }

            Log("Talking to lair lady...");
            while (!await IsInLairWait(token).ConfigureAwait(false))
                await Click(A, 0_500, token).ConfigureAwait(false);

            await Task.Delay(2_000, token).ConfigureAwait(false);

            // At this point, we're at the Invite Others menu (Invite Others / Don't Invite Others / Quit)
            // "Invite Others" is already highlighted at the top
            // DO NOT PRESS A YET! We need to set the code first with +

            if (openLobby)
            {
                raidCode = "";
                Log("Opening lobby with no code...");
                await Click(A, 1_000, token).ConfigureAwait(false);
                await Task.Delay(3_000, token).ConfigureAwait(false);
            }
            else
            {
            Log("Setting raid code from invite menu...");
            await Click(PLUS, 1_500, token).ConfigureAwait(false);  // Press + to open code menu

            // Wait for code entry menu to open
            Log("Waiting for code entry menu to open...");
            await Task.Delay(2_000, token).ConfigureAwait(false);

            // Generate a random 8-digit code for the raid
            var random = new Random();
            raidCode = random.Next(10000000, 99999999).ToString();
            Log($"Generated raid code: {raidCode}");

            // Type the 8-digit code
            Log($"Typing code: {raidCode}");
            foreach (char digit in raidCode)
            {
                // Convert digit character to key press
                int digitValue = int.Parse(digit.ToString());
                await TypeDigit(digitValue, token).ConfigureAwait(false);
            }

            // Wait a moment after typing all digits
            await Task.Delay(500, token).ConfigureAwait(false);

            // Press + to close code input menu
            Log("Pressing + to close code input menu...");
            await Click(PLUS, 1_000, token).ConfigureAwait(false);

            // Wait 1 second
            await Task.Delay(1_000, token).ConfigureAwait(false);

            // Press A to confirm code is correct
            Log("Confirming code with A button...");
            await Click(A, 1_000, token).ConfigureAwait(false);

            // Wait 1 second
            await Task.Delay(1_000, token).ConfigureAwait(false);

            // Press A to select "Invite Others"
            Log("Pressing A to select 'Invite Others'...");
            await Click(A, 1_000, token).ConfigureAwait(false);
            await Task.Delay(1_000, token).ConfigureAwait(false);

            // Wait for lobby to be created
            Log("Waiting for lobby to be created...");
            await Task.Delay(2_000, token).ConfigureAwait(false);
            }

            byte[]? lobbyScreenshot = null;
            Log("Capturing lobby screenshot...");
            lobbyScreenshot = await CaptureScreenshotAsync(token).ConfigureAwait(false);
            Log(lobbyScreenshot != null ? $"Screenshot captured ({lobbyScreenshot.Length} bytes)." : "Screenshot unavailable, sending embed without image.");

            // Send Discord embed with raid info
            try
            {
                string bossName = requestedSpecies.ToString();

                Log($"Raid Lobby: {bossName} Code: {(openLobby ? "none (open lobby)" : raidCode)} Host: {hostName}");

                var manager = GetOrCreateRaidManager();
                await manager.LogRaidToDiscordAsync(bossName, raidCode, lobbyScreenshot, hostName).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Log($"Discord error: {ex.Message}");
            }

            if (!openLobby)
                await NotifyRequester(request, $"Your raid is ready! Boss: **{requestedSpecies}**. Raid code: `{raidCode}`. Join within about 3 minutes or the lobby will be opened to everyone.").ConfigureAwait(false);

            // Wait for user to join the lobby (170 seconds). Every second we also check whether a raid has started without us
            // (for example when we ended up in another player's lobby), so we notice right away instead of getting out of sync.
            Log(openLobby ? "Open lobby running (170 seconds, will close if a request arrives)..." : "Waiting for user to join the lobby (170 seconds)...");
            var baselineRental = await ReadRentalOnce(token).ConfigureAwait(false);
            var raidStarted = false;
            for (int w = 0; w < 170; w++)
            {
                var rentalNow = await ReadRentalOnce(token).ConfigureAwait(false);
                var newRental = rentalNow != null && (baselineRental == null || rentalNow.EncryptionConstant != baselineRental.EncryptionConstant);
                if (newRental || await IsRaidRunning(token).ConfigureAwait(false))
                {
                    Log("The raid started while waiting in the lobby. Continuing.");
                    raidStarted = true;
                    break;
                }

                if (openLobby && GetOrCreateRaidManager().QueueCount > 0)
                {
                    Log("Raid request received. Closing open lobby.");
                    for (int b = 0; b < 30 && !await IsOnOverworld(Hub.Config, token).ConfigureAwait(false); b++)
                    {
                        await Click(B, 1_000, token).ConfigureAwait(false);
                        if (b % 5 == 4)
                            await Click(A, 1_000, token).ConfigureAwait(false);
                    }
                    return;
                }
                await Task.Delay(1_000, token).ConfigureAwait(false);
            }

            // The lobby wait is over. Give the game 15 seconds to load the rental Pokemon: if they show up the raid is running,
            // otherwise nobody joined and the lobby is left and reopened as an open lobby.
            var rental = raidStarted ? null : await ReadUntilPresent(RentalMon1, 15_000, 0_500, BoxFormatSlotSize, token).ConfigureAwait(false);
            if (raidStarted)
                Log("Raid already running, skipping the rental check.");
            else if (rental != null)
                Log("Rental Pokemon found, the raid is starting.");
            else if (await IsRaidRunning(token).ConfigureAwait(false))
                Log("No rental Pokemon read, but a raid is already running. Continuing.");
            else
            {
                // With nobody inside, the game waits at zero seconds for a button and one A press sends us back to the overworld.
                // If players joined, the game moves on by itself and an A press is harmless, so a running raid is never interrupted.
                Log("No rental Pokemon after the lobby wait. Pressing A once to see if the lobby is empty.");
                await Click(A, 1_000, token).ConfigureAwait(false);

                if (await WaitForOverworld(8_000, token).ConfigureAwait(false))
                {
                    Log("Back on the overworld, nobody joined.");
                    if (!openLobby && request != null)
                    {
                        Log($"Reopening {requestedSpecies} as an open lobby for {request.UserName}.");
                        await NotifyRequester(request, $"Nobody joined your lobby for **{requestedSpecies}**, so I reopened it as an **open lobby** with no code.").ConfigureAwait(false);
                        await ExecuteOnlineRaid(requestedSpecies, token, true).ConfigureAwait(false);
                    }
                    return;
                }

                Log("Not on the overworld after pressing A, so the raid is running. Continuing.");
            }

            await PlayOnlineRaid(requestedSpecies, openLobby, request, token).ConfigureAwait(false);
        }

        private async Task PlayOnlineRaid(LairSpecies requestedSpecies, bool openLobby, MaxLairRaidRequest? request, CancellationToken token)
        {
            // Main raid loop
            var raidCount = 1;
            var inBattle = false;
            var lost = false;
            Stopwatch battleStopwatch = new();
            battleStopwatch.Start();
            PK8? currentEncounter = null;
            var dynamaxUsed = false;
            var moveChosen = false;

            Log("Online raid battle sequence started.");
            await EnsureInstantKillDisabled(token).ConfigureAwait(false);

            // Failsafe: this timer starts when the raid starts. If the raid is still going after the limit, restart the game so we can't stay stuck.
            Stopwatch raidStopwatch = new();
            raidStopwatch.Start();
            var raidLimitMs = Hub.Config.SWSH_MaxLairOnline.RaidTimeLimitMinutes * 60_000L;

            while (!(await IsInLairEndList(token).ConfigureAwait(false) || lost || token.IsCancellationRequested))
            {
                if (raidLimitMs > 0 && raidStopwatch.ElapsedMilliseconds > raidLimitMs)
                {
                    Log($"The raid has been running for over {Hub.Config.SWSH_MaxLairOnline.RaidTimeLimitMinutes} minutes. Restarting the game to avoid getting stuck.");
                    await RestartGameAfterTimeout(token).ConfigureAwait(false);
                    return;
                }

                var summaryScreen = Hub.Config.SWSH_MaxLairOnline.LairScreenValues.LairSummaryScreenValue;
                if (inBattle && !string.IsNullOrWhiteSpace(summaryScreen) && await IsLairMiscScreen(LairScreenValues.Parse(summaryScreen, 0), token).ConfigureAwait(false))
                {
                    // A player left, so the forced move timer is gone and the game can stay on the summary.
                    // Press B until the main battle menu (Fight / Pokemon / Bag / Run) is showing, then open Fight.
                    Log("In the Pok\u00e9mon summary, backing out to the battle menu.");
                    var battleMenu = LairScreenValues.Parse(Hub.Config.SWSH_MaxLairOnline.LairScreenValues.LairBattleMenuValue, 0x032E);
                    var backedOut = false;
                    for (var b = 0; b < 15 && !token.IsCancellationRequested; b++)
                    {
                        await Click(B, 0_700, token).ConfigureAwait(false);
                        if (await IsLairMiscScreen(battleMenu, token).ConfigureAwait(false))
                        {
                            backedOut = true;
                            break;
                        }
                    }

                    if (!backedOut)
                    {
                        Log("Did not reach the battle menu after backing out of the summary, trying again.");
                        battleStopwatch.Restart();
                        continue;
                    }

                    // The cursor is on the entry under Fight, so Up goes to Fight and A opens the moves.
                    await Click(DUP, 0_500, token).ConfigureAwait(false);
                    await Click(A, 1_000, token).ConfigureAwait(false);

                    // The move menu keeps the cursor on the last move used, so moveCursor is left as it was.
                    moveChosen = false;
                    battleStopwatch.Restart();
                    continue;
                }
                var catchScreen = LairScreenValues.Parse(Hub.Config.SWSH_MaxLairOnline.LairScreenValues.LairCatchScreenValue, 0x03C9);
                if (await IsLairMiscScreen(catchScreen, token).ConfigureAwait(false))
                {
                    await HandleOnlineCatch(raidCount, currentEncounter, token).ConfigureAwait(false);
                    battleStopwatch.Restart();
                    continue;
                }

                // Check for Dynamax before the A presses below can skip past the prompt.
                if (inBattle && Hub.Config.SWSH_MaxLairOnline.UseDynamax && !dynamaxUsed && await TryDynamax(token).ConfigureAwait(false))
                {
                    dynamaxUsed = true;
                    battleStopwatch.Restart();
                    continue;
                }

                if (Hub.Config.SWSH_MaxLairOnline.SmartMoveSelection)
                {
                    var movesScreen = LairScreenValues.Parse(Hub.Config.SWSH_MaxLairOnline.LairScreenValues.LairMovesMenuValue, 0x0387);
                    if (await IsLairMiscScreen(movesScreen, token).ConfigureAwait(false))
                    {
                        if (!moveChosen)
                        {
                            var committed = await ChooseMove(currentEncounter, token).ConfigureAwait(false);
                            moveChosen = committed;
                            battleStopwatch.Restart();

                            // The move could not be used, the menu was reopened so choose again.
                            if (!committed)
                                continue;
                        }
                    }
                    else
                        moveChosen = false;
                }

                await Click(A, 0_200, token).ConfigureAwait(false);
                if (await IsOnOverworld(Hub.Config, token).ConfigureAwait(false))
                {
                    lost = true;
                    Log("Lost at first raid. Preparing for next request.");
                }
                else if (!await IsInBattle(token).ConfigureAwait(false) && inBattle)
                    inBattle = false;
                else if (await IsInBattle(token).ConfigureAwait(false) && !inBattle)
                {
                    var pk = await ReadUntilPresent(RaidPokemonOffset, 2_000, 0_200, BoxFormatSlotSize, token).ConfigureAwait(false);
                    if (pk != null)
                        Log($"Battle {raidCount}: ({pk.Species}) {pk.Nickname}");
                    else
                        Log($"Battle {raidCount}.");

                    await Task.Delay(8_500, token).ConfigureAwait(false);
                    var battleShot = await CaptureScreenshotAsync(token).ConfigureAwait(false);
                    var battleName = pk != null ? $"{(Species)pk.Species}" : "Unknown";
                    await GetOrCreateRaidManager().LogBattleToDiscordAsync(raidCount, battleName, battleShot).ConfigureAwait(false);

                    inBattle = true;
                    currentEncounter = pk;
                    dynamaxUsed = false;
                    moveChosen = false;
                    moveCursor = 0;
                    dmaxTurnsLeft = 0;
                    stuckMove = -1;
                    lastPlayerEc = 0;
                    lairMoves.TerrainDur = -1;
                    if (raidCount == 1)
                        lairBoss = null;
                    raidCount++;
                    battleStopwatch.Restart();
                }
                else if (await IsInBattle(token).ConfigureAwait(false) && inBattle)
                {
                    if (battleStopwatch.ElapsedMilliseconds > 20_000)
                    {
                        // Log the current screen values so the Pok\u00e9mon summary value can be found and entered in the settings.
                        var miscValue = BitConverter.ToUInt16(await SwitchConnection.ReadBytesMainAsync(LairMiscScreenOffset, 2, token).ConfigureAwait(false), 0);
                        Log($"Stuck in battle for 20 seconds. Current screen value: 0x{miscValue:X4}.");
                        Log("Stuck in battle, trying to change move.");
                        for (int j = 0; j < 50; j++)
                            await Click(B, 0_100, token).ConfigureAwait(false);
                        // B backs out of the move selection: A reopens the move menu, Down changes the move, A picks it
                        await Click(A, 1_000, token).ConfigureAwait(false);
                        // Only press Down when the move menu is open. On the battle menu it would move to the Pokemon entry and open the summary.
                        if (await IsLairMiscScreen(LairScreenValues.Parse(Hub.Config.SWSH_MaxLairOnline.LairScreenValues.LairMovesMenuValue, 0x0387), token).ConfigureAwait(false))
                        {
                            await Click(DDOWN, 0_500, token).ConfigureAwait(false);
                            moveCursor = (moveCursor + 1) % 4;
                        }
                        await Click(A, 0_800, token).ConfigureAwait(false);
                        battleStopwatch.Restart();
                    }
                }
            }

            // Nobody joined: we ended up back outside before any battle started. Reopen the same boss as an open lobby instead of giving up.
            if (lost && raidCount == 1 && !openLobby && request != null)
            {
                Log($"Nobody joined {request.UserName}'s lobby. Reopening {requestedSpecies} as an open lobby.");
                await NotifyRequester(request, $"Nobody joined your lobby for **{requestedSpecies}**, so I reopened it as an **open lobby** with no code.").ConfigureAwait(false);
                await ExecuteOnlineRaid(requestedSpecies, token, true).ConfigureAwait(false);
                return;
            }

            if (!lost)
            {
                // Only take a Pokémon
                var selection = 0;
                for (int i = 0; i < 4; i++)
                {
                    var result = await ReadLairResult(i, token).ConfigureAwait(false);
                    if (result != null && result.IsShiny)
                        selection = i + 1;
                }
                completedAdventures++;
                Log($"Online adventure {completedAdventures} completed.");

                if (selection > 0)
                {
                    var pk = await ReadLairResult(selection - 1, token).ConfigureAwait(false);
                    await Task.Delay(1_500, token).ConfigureAwait(false);
                    for (int i = 1; i < selection; i++)
                        await Click(DDOWN, 1_000, token).ConfigureAwait(false);
                    await Click(A, 0_900, token).ConfigureAwait(false);
                    await Click(DDOWN, 0_800, token).ConfigureAwait(false);
                    await Click(A, 2_300, token).ConfigureAwait(false);

                    if (pk != null)
                    {
                        Log($"Shiny reward taken: {(Species)pk.Species}");
                        var shinyShot = await CaptureScreenshotAsync(token).ConfigureAwait(false);
                        var stats = ShowdownParsing.GetShowdownText(pk);
                        var title = $"Shiny {(Species)pk.Species} found!";
                        await GetOrCreateRaidManager().LogShinyToDiscordAsync(title, $"```{stats}```", shinyShot, pk.DecryptedPartyData, $"{pk.Species} - {pk.EncryptionConstant:X8}.pk8").ConfigureAwait(false);
                    }

                    await Task.Delay(1_500, token).ConfigureAwait(false);
                    await Click(B, 1_500, token).ConfigureAwait(false);
                    while (!await IsOnOverworld(Hub.Config, token).ConfigureAwait(false))
                        await Click(A, 1_000, token).ConfigureAwait(false);
                }
                else
                {
                    Log("No shiny found, not taking a Pokémon.");
                    await Task.Delay(1_500, token).ConfigureAwait(false);
                    await Click(B, 1_000, token).ConfigureAwait(false);
                    while (!await IsOnOverworld(Hub.Config, token).ConfigureAwait(false))
                        await Click(A, 1_000, token).ConfigureAwait(false);
                }
            }

            Log("Raid complete. Returning to wait state...");
        }

        private async Task ConnectToInternet(CancellationToken token)
        {
            try
            {
                // Step 1: Ensure we're in overworld
                Log("Ensuring we are in the overworld...");
                int attempts = 0;
                while (attempts < 10 && await IsOnOverworld(Hub.Config, token).ConfigureAwait(false) == false)
                {
                    await Click(B, 0_500, token).ConfigureAwait(false);
                    attempts++;
                }

                // Step 2: Press Y to open menu
                Log("Opening Y menu to connect to internet...");
                await Click(Y, 1_000, token).ConfigureAwait(false);
                await Task.Delay(2_000, token).ConfigureAwait(false); // Wait for menu to open

                // Step 3: Press + to connect to internet
                Log("Pressing + to connect to internet...");
                await Click(PLUS, 1_000, token).ConfigureAwait(false);

                // Step 4: Wait for internet connection
                Log("Waiting for internet connection to establish...");
                await Task.Delay(10_000, token).ConfigureAwait(false); // Wait 10 seconds for connection

                Log("Internet connection established. Ready for online raid.");
            }
            catch (Exception ex)
            {
                Log($"Error connecting to internet: {ex.Message}");
                // Continue anyway - the game might already be online
            }
        }

        private static readonly ushort[] AllBallIds = Enum.GetValues(typeof(LairBall)).Cast<LairBall>().Select(z => (ushort)z).ToArray();

        // The Dynamax band animation only shows up on the battle menu when Dynamax can be used.
        private async Task<bool> TryDynamax(CancellationToken token)
        {
            var values = Hub.Config.SWSH_MaxLairOnline.LairScreenValues;
            var dmaxScreen = LairScreenValues.Parse(values.LairDmaxValue, 0x0B8B);
            var battleMenu = LairScreenValues.Parse(values.LairBattleMenuValue, 0x032E);
            var movesMenu = LairScreenValues.Parse(values.LairMovesMenuValue, 0x0387);

            if (!await IsLairMiscScreen(dmaxScreen, token).ConfigureAwait(false))
                return false;

            // Let the animation finish and make sure we are back on the battle menu.
            await Task.Delay(2_000, token).ConfigureAwait(false);
            if (!await IsLairMiscScreen(battleMenu, token).ConfigureAwait(false))
                return false;

            // Open the move menu, move left to the Dynamax button and confirm it.
            Log("Dynamax available. Dynamaxing...");
            await Click(A, 1_000, token).ConfigureAwait(false);
            if (!await IsLairMiscScreen(movesMenu, token).ConfigureAwait(false))
            {
                Log("Move menu did not open, skipping Dynamax this turn.");
                return false;
            }

            await Click(DLEFT, 0_400, token).ConfigureAwait(false);
            await Click(A, 1_000, token).ConfigureAwait(false);

            // Move back to the moves. The move itself is chosen by ChooseMove.
            await Click(DRIGHT, 0_400, token).ConfigureAwait(false);
            dmaxTurnsLeft = 3;
            return true;
        }

        // Cursor position in the move menu, remaining Dynamax turns, the move that could not be used
        // last turn and the lead's encryption constant, all tracked per battle.
        private int moveCursor;
        private int dmaxTurnsLeft;
        private int stuckMove = -1;
        private uint lastPlayerEc;

        // Damage weighting ported from NotForkBot. Keeps the terrain boost state between turns.
        private readonly LairMoveData lairMoves = new();
        private PK8? lairBoss;

        private async Task<int> GetPPCount(int move, CancellationToken token) => BitConverter.ToInt32(await Connection.ReadBytesAsync((uint)(LairMove1Offset + (move * 0xC)), 4, token).ConfigureAwait(false), 0);

        private async Task<PK8[]> ReadLairParty(CancellationToken token)
        {
            var party = new List<PK8>();
            foreach (var offset in new[] { LairPartyP2Offset, LairPartyP3Offset, LairPartyP4Offset })
            {
                var pk = await ReadUntilPresent(offset, 0_500, 0_200, BoxFormatSlotSize, token).ConfigureAwait(false);
                if (pk != null)
                    party.Add(pk);
            }
            return party.ToArray();
        }

        private async Task<PK8?> ReadLairBoss(CancellationToken token)
        {
            if (lairBoss != null && lairBoss.Species != 0)
                return lairBoss;

            var boss = await ReadUntilPresentPointer(LairBossPointer, 0_500, 0_200, BoxFormatSlotSize, token).ConfigureAwait(false);
            if (boss != null && boss.Species != 0)
                lairBoss = boss;
            return lairBoss;
        }

        // Returns false when the chosen move could not be used and the menu was reopened for another choice.
        private async Task<bool> ChooseMove(PK8? enemy, CancellationToken token)
        {
            var player = await ReadUntilPresent(LairPartyP1Offset, 1_000, 0_200, BoxFormatSlotSize, token).ConfigureAwait(false);
            enemy = await ReadUntilPresent(RaidPokemonOffset, 1_000, 0_200, BoxFormatSlotSize, token).ConfigureAwait(false) ?? enemy;
            if (player == null || enemy == null || player.Species == 0 || enemy.Species == 0)
                return true;

            // A different lead means ours fainted and was replaced: Dynamax is over and the menu cursor is back on top.
            if (lastPlayerEc != 0 && player.EncryptionConstant != lastPlayerEc)
            {
                Log("Our Pokémon was replaced, Dynamax is over.");
                dmaxTurnsLeft = 0;
                moveCursor = 0;
                stuckMove = -1;
            }
            lastPlayerEc = player.EncryptionConstant;

            // The two slots swap when our lead is a Ditto, since it copies the opponent.
            if (player.Species == (int)Species.Ditto)
            {
                (player, enemy) = (enemy, player);
                player.Move1_PP = await GetPPCount(0, token).ConfigureAwait(false);
                player.Move2_PP = await GetPPCount(1, token).ConfigureAwait(false);
                player.Move3_PP = await GetPPCount(2, token).ConfigureAwait(false);
                player.Move4_PP = await GetPPCount(3, token).ConfigureAwait(false);
            }

            var party = await ReadLairParty(token).ConfigureAwait(false);
            var dynamax = dmaxTurnsLeft > 0;
            var weight = lairMoves.WeightedDamage(party, player, enemy, dynamax);
            var best = Array.IndexOf(weight, weight.Max());

            // Belch can't be used unless a berry was eaten, so never choose it.
            while (player.Moves[best] == (int)Move.Belch && weight.Any(z => z > 0.0))
            {
                weight[best] = 0.0;
                best = Array.IndexOf(weight, weight.Max());
            }

            // The same move failed last turn (no target, disabled, etc.), so skip it this time.
            if (stuckMove >= 0 && best == stuckMove)
            {
                weight[best] = 0.0;
                best = Array.IndexOf(weight, weight.Max());
            }

            // Only press anything while the move menu is really open. On the battle menu a Down press moves to the Pokemon entry, which leads into the summary.
            var movesScreen = LairScreenValues.Parse(Hub.Config.SWSH_MaxLairOnline.LairScreenValues.LairMovesMenuValue, 0x0387);
            if (!await IsLairMiscScreen(movesScreen, token).ConfigureAwait(false))
            {
                Log("The move menu is not open, not pressing anything.");
                return false;
            }

            // Move straight to the wanted move with Up or Down so the number of presses never depends on the menu wrapping around.
            var steps = best - moveCursor;
            Log($"Selecting {LairMoveData.GetMoveName(player.Moves[best])}{(dynamax ? " (Dynamax)" : string.Empty)} (slot {best + 1}, cursor on slot {moveCursor + 1}).");

            for (var i = 0; i < Math.Abs(steps); i++)
                await Click(steps > 0 ? DDOWN : DUP, 0_300, token).ConfigureAwait(false);

            moveCursor = best;
            await Click(A, 1_500, token).ConfigureAwait(false);

            // If the move menu is still open the move was rejected.
            if (await IsLairMiscScreen(movesScreen, token).ConfigureAwait(false))
            {
                Log($"{LairMoveData.GetMoveName(player.Moves[best])} cannot be executed, trying to select a different move.");
                stuckMove = best;
                for (var i = 0; i < 2; i++)
                    await Click(B, 1_000, token).ConfigureAwait(false);
                await Click(A, 1_000, token).ConfigureAwait(false);
                return false;
            }

            // The turn went through. Only now does a Dynamax turn count, and the cursor resets once it ends.
            stuckMove = -1;
            if (dynamax && --dmaxTurnsLeft == 0)
            {
                Log("Dynamax ended.");
                moveCursor = 0;
            }
            return true;
        }

        private static bool IsApricornBall(LairBall ball) => ball is LairBall.Fast or LairBall.Level or LairBall.Lure or LairBall.Heavy
            or LairBall.Love or LairBall.Friend or LairBall.Moon or LairBall.Sport;

        private async Task HandleOnlineCatch(int raidCount, PK8? encounter, CancellationToken token)
        {
            var settings = Hub.Config.SWSH_MaxLairOnline;

            // raidCount is incremented when a battle starts, so the Legendary is the fifth value.
            var isBoss = raidCount == 5;
            var name = encounter != null ? ((Species)encounter.Species).ToString() : "Pokémon";

            var upgrade = false;
            if (settings.UpgradePokemon && !isBoss && encounter != null)
                upgrade = await IsUpgrade(encounter, token).ConfigureAwait(false);

            await Task.Delay(6_000, token).ConfigureAwait(false);
            if (isBoss || settings.CatchLairPokemon || upgrade)
            {
                var ball = isBoss ? settings.BossBall : settings.LairBall;
                await SelectLairBall(ball, token).ConfigureAwait(false);
                Log($"Catching {(isBoss ? "Legendary" : "encounter")} {name} with a {ball} Ball...");
                await Task.Delay(isBoss ? 35_000 : 25_000, token).ConfigureAwait(false);

                if (!isBoss)
                {
                    // Down declines swapping the caught Pokémon in, A confirms the choice.
                    if (!upgrade)
                        await Click(DDOWN, 1_000, token).ConfigureAwait(false);
                    await Click(A, 1_000, token).ConfigureAwait(false);
                }
                Log($"Caught {name}.");
            }
            else
            {
                await Click(DDOWN, 1_000, token).ConfigureAwait(false);
                await Click(A, 1_000, token).ConfigureAwait(false);
                Log($"Defeated {name}.");
            }
        }

        private async Task<bool> IsUpgrade(PK8 encounter, CancellationToken token)
        {
            var current = await ReadUntilPresent(LairPartyP1Offset, 1_000, 0_200, BoxFormatSlotSize, token).ConfigureAwait(false);
            var boss = await ReadLairBoss(token).ConfigureAwait(false);
            if (current == null || boss == null)
                return false;

            var party = await ReadLairParty(token).ConfigureAwait(false);
            if (!lairMoves.IsUpgrade(party, current, encounter, boss))
                return false;

            Log($"{(Species)encounter.Species} is better than {(Species)current.Species} against {(Species)boss.Species}. Catching it to swap it in.");
            return true;
        }

        private async Task SelectLairBall(LairBall ball, CancellationToken token)
        {
            Log($"Selecting {ball} Ball...");
            await Click(A, 0_500, token).ConfigureAwait(false);

            var (valid, address) = await ValidatePointerAll(LairBallSelectionPointer, token).ConfigureAwait(false);
            if (!valid)
            {
                Log("Could not read the selected ball, using the ball that is currently highlighted.");
                await Click(A, 0_500, token).ConfigureAwait(false);
                return;
            }

            var button = IsApricornBall(ball) ? DLEFT : DRIGHT;
            for (var i = 0; i < 50; i++)
            {
                var current = BitConverter.ToInt32(await SwitchConnection.ReadBytesAbsoluteAsync(address, 4, token).ConfigureAwait(false), 0);
                if (current == (int)ball)
                    break;

                if (i == 49)
                    Log($"Could not find the {ball} Ball in the menu, using the ball that is currently highlighted.");
                else
                    await Click(button, 0_050, token).ConfigureAwait(false);
            }
            await Click(A, 0_500, token).ConfigureAwait(false);
        }

        private async Task InjectRaidItems(CancellationToken token)
        {
            try
            {
                Log("Attempting to inject raid items...");

                // Item block layout (PKHeX MyItem8): Treasures start at +3800, Balls at +240, Items at +760.
                const uint blockStart = PokeDataOffsets.ItemTreasureAddress - 3800;
                const int amount = 900;

                bool balls = true;
                var settings = Hub.Config.SWSH_MaxLairOnline;
                foreach (var ball in new[] { settings.LairBall, settings.BossBall }.Distinct())
                {
                    var ok = await SetPouchItemAsync(blockStart + 240, InventoryType.Balls, AllBallIds, 30, (ushort)ball, amount, token).ConfigureAwait(false);
                    Log(ok ? $"{ball} Ball set to {amount}." : $"Could not set {ball} Ball.");
                    balls &= ok;
                }

                bool ore = await SetPouchItemAsync(blockStart + 760, InventoryType.Items, new ushort[] { 1604 }, 550, 1604, amount, token).ConfigureAwait(false);
                Log(ore ? $"Dynite Ore set to {amount}." : "Could not set Dynite Ore.");
            }
            catch (Exception ex)
            {
                Log($"Error injecting raid items: {ex.Message}");
                // Continue anyway - bot can still raid
            }
        }

        private string raidCode = "";

        private async Task<bool> SetPouchItemAsync(uint offset, InventoryType type, ushort[] legal, int slots, ushort itemId, int count, CancellationToken token)
        {
            var data = await Connection.ReadBytesAsync(offset, slots * 4, token).ConfigureAwait(false);
            var pouch = new InventoryPouch8(type, legal, 999, 0, slots);
            pouch.GetPouch(data);

            var item = pouch.Items.FirstOrDefault(z => z.Index == itemId) ?? pouch.Items.FirstOrDefault(z => z.Index == 0);
            if (item == null)
                return false;

            item.Index = itemId;
            item.Count = count;
            pouch.SetPouch(data);

            await Connection.WriteBytesAsync(data, offset, token).ConfigureAwait(false);

            var verify = await Connection.ReadBytesAsync(offset, slots * 4, token).ConfigureAwait(false);
            var check = new InventoryPouch8(type, legal, 999, 0, slots);
            check.GetPouch(verify);
            return check.Items.Any(z => z.Index == itemId && z.Count == count);
        }

        private static string DumpPouch(InventoryPouch8 pouch)
        {
            return string.Join(", ", pouch.Items.Where(z => z.Index != 0).Select(z => $"{z.Index}x{z.Count}"));
        }

        private async Task TypeDigit(int digit, CancellationToken token)
        {
            // Type a single digit using keyboard
            HidKeyboardKey key = digit switch
            {
                0 => HidKeyboardKey.D0,
                1 => HidKeyboardKey.D1,
                2 => HidKeyboardKey.D2,
                3 => HidKeyboardKey.D3,
                4 => HidKeyboardKey.D4,
                5 => HidKeyboardKey.D5,
                6 => HidKeyboardKey.D6,
                7 => HidKeyboardKey.D7,
                8 => HidKeyboardKey.D8,
                9 => HidKeyboardKey.D9,
                _ => HidKeyboardKey.D0
            };

            await Connection.SendAsync(SwitchCommand.TypeKey(key), token).ConfigureAwait(false);
            await Task.Delay(100, token).ConfigureAwait(false);
        }

        private async Task<byte[]?> CaptureScreenshotAsync(CancellationToken token)
        {
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(20_000);
                var task = SwitchConnection.PixelPeek(timeout.Token);
                if (await Task.WhenAny(task, Task.Delay(20_000, token)).ConfigureAwait(false) != task)
                {
                    Log("Screenshot timed out.");
                    return null;
                }

                var data = await task.ConfigureAwait(false);
                return data != null && data.Length > 100 ? data : null;
            }
            catch (Exception ex)
            {
                Log($"Screenshot error: {ex.Message}");
                return null;
            }
        }

        private async Task ReturnToOverworld(CancellationToken token)
        {
            try
            {
                // Press B repeatedly to exit any menus and return to overworld
                Log("Closing internet menu and returning to overworld...");
                for (int i = 0; i < 5; i++)
                {
                    await Click(B, 0_500, token).ConfigureAwait(false);
                }

                // Wait a bit for the overworld to load
                await Task.Delay(2_000, token).ConfigureAwait(false);

                // Verify we're in overworld
                int attempts = 0;
                while (attempts < 10 && !await IsOnOverworld(Hub.Config, token).ConfigureAwait(false))
                {
                    await Click(B, 0_500, token).ConfigureAwait(false);
                    attempts++;
                }

                Log("Successfully returned to overworld.");
            }
            catch (Exception ex)
            {
                Log($"Error returning to overworld: {ex.Message}");
                // Continue anyway - we're close enough to the lair
            }
        }

        private async Task InnerLoop(CancellationToken token)
        {
            var target = Settings.MaxLairSettings.EditLairPath;
            Stopwatch stopwatch = new();

            bool caneditspecies = true;
            uint pathoffset = LairSpeciesSelector;

            stopwatch.Start();

            //Check offset version
            var current_try1 = await Connection.ReadBytesAsync(LairSpeciesSelector, 2, token).ConfigureAwait(false);
            var current_try2 = await Connection.ReadBytesAsync(LairSpeciesSelector2, 2, token).ConfigureAwait(false);
            if (Enum.IsDefined(typeof(LairSpecies), (ushort)BitConverter.ToInt16(current_try1, 0)))
                pathoffset = LairSpeciesSelector;
            else if (Enum.IsDefined(typeof(LairSpecies), (ushort)BitConverter.ToInt16(current_try2, 0)))
                pathoffset = LairSpeciesSelector2;
            else
                caneditspecies = false;

            if (caneditspecies)
            {
                var currentpath = await Connection.ReadBytesAsync(pathoffset, 2, token).ConfigureAwait(false);
                var wantedpath = BitConverter.GetBytes((ushort)target);

                if ((ushort)target != 0 && currentpath != wantedpath && !Enum.IsDefined(typeof(LairSpecies), target))
                {
                    Log($"{target} is not an available Lair Boss species. Check your configurations and restart the bot.");
                    return;
                }
                else if ((ushort)target != 0 && currentpath != wantedpath && Enum.IsDefined(typeof(LairSpecies), target))
                {
                    await Connection.WriteBytesAsync(wantedpath, pathoffset, token);
                    Log($"{target} ready to be hunted.");
                }
                else if ((ushort)target == 0)
                    Log("(Any) Legendary ready to be hunted.");
            }
            else
            {
                Log($"{Environment.NewLine}________________________________{Environment.NewLine}ATTENTION!" +
                    $"{Environment.NewLine}{target} may not be your first path pokemon. Ignore this message if the Pokémon on the Stop Condition matches the Pokémon on your current Lair Path." +
                    $"{Environment.NewLine}________________________________");
            }

            while (!token.IsCancellationRequested)
            {
                //Talk to the Lady
                if (Settings.MaxLairSettings.ResetLegendaryCaughtFlag)
                    await ResetLegendaryCaughtFlags(target, token).ConfigureAwait(false);

                Log("Talking to lair lady...");
                while (!await IsInLairWait(token).ConfigureAwait(false))
                    await Click(A, 0_500, token).ConfigureAwait(false);

                await Task.Delay(2_000, token).ConfigureAwait(false);

                //Select Solo Adventure
                Log("Select Solo...");
                await Click(DDOWN, 1_800, token).ConfigureAwait(false);
                await Click(A, 1_000, token).ConfigureAwait(false);

                //MAIN LOOP
                var raidCount = 1;
                var inBattle = false;
                var lost = false;

                //Allows 1HKO
                if (Settings.MaxLairSettings.InstantKill)
                {
                    Log("1HKO enabled.");
                    var demageTemporalState = await SwitchConnection.ReadBytesMainAsync(demageOutputOffset, 4, token).ConfigureAwait(false);
                    if (BitConverter.GetBytes(standardDemage).SequenceEqual(demageTemporalState))
                        await SwitchConnection.WriteBytesMainAsync(BitConverter.GetBytes(alteredDemage), demageOutputOffset, token).ConfigureAwait(false);
                }

                Log("Main loop started.");
                while (!(await IsInLairEndList(token).ConfigureAwait(false) || lost || token.IsCancellationRequested))
                {
                    await Click(A, 0_200, token).ConfigureAwait(false);
                    if (await IsOnOverworld(Hub.Config, token).ConfigureAwait(false))
                    {
                        lost = true;
                        Log("Lost at first raid. Starting again.");
                    }
                    else if (!await IsInBattle(token).ConfigureAwait(false) && inBattle)
                        inBattle = false;
                    else if (await IsInBattle(token).ConfigureAwait(false) && !inBattle)
                    {
                        var pk = await ReadUntilPresent(RaidPokemonOffset, 2_000, 0_200, BoxFormatSlotSize, token).ConfigureAwait(false);
                        if (pk != null)
                            Log($"Raid Battle {raidCount}: ({pk.Species}) {pk.Nickname}");
                        else
                            Log($"Raid Battle {raidCount}.{Environment.NewLine}RAM probably shifted. It is suggested to reboot the game or console.");

                        inBattle = true;
                        raidCount++;
                        stopwatch.Restart();
                    }
                    else if (await IsInBattle(token).ConfigureAwait(false) && inBattle)
                    {
                        if (stopwatch.ElapsedMilliseconds > 120_000)
                        {
                            Log("Stuck in a battle, trying to change move.");
                            for (int j = 0; j < 50; j++)
                                await Click(B, 0_100, token).ConfigureAwait(false);
                            await Click(A, 0_500, token).ConfigureAwait(false);
                            await Click(DDOWN, 0_500, token).ConfigureAwait(false);
                            stopwatch.Restart();
                        }
                    }
                }

                //Disable 1HKO
                if (Settings.MaxLairSettings.InstantKill)
                {
                    Log("1HKO disabled.");
                    var demageTemporalState = await SwitchConnection.ReadBytesMainAsync(demageOutputOffset, 4, token).ConfigureAwait(false);
                    if (BitConverter.GetBytes(alteredDemage).SequenceEqual(demageTemporalState))
                        await SwitchConnection.WriteBytesMainAsync(BitConverter.GetBytes(standardDemage), demageOutputOffset, token).ConfigureAwait(false);
                }

                if (!lost)
                {
                    //Check for shinies, check all the StopConditions for the Legendary
                    (var selection, var legendary_defeated, var stopConditions_match) = await IsAdventureHuntFound(token).ConfigureAwait(false);

                    completedAdventures++;
                    if (raidCount < 5)
                        Log($"Lost at battle n. {(raidCount - 1)}, adventure n. {completedAdventures}.");
                    else if (!legendary_defeated)
                        Log($"Lost at battle n. 4, adventure n. {completedAdventures}.");
                    else
                        Log($"Adventure n. {completedAdventures} completed.");

                    if (selection > 0)
                    {
                        var pk = await ReadLairResult(selection-1, token).ConfigureAwait(false);

                        await Task.Delay(1_500, token).ConfigureAwait(false);
                        for (int i = 1; i < selection; i++)
                            await Click(DDOWN, 1_000, token).ConfigureAwait(false);
                        await Click(A, 0_900, token).ConfigureAwait(false);
                        await Click(DDOWN, 0_800, token).ConfigureAwait(false);
                        await Click(A, 2_300, token).ConfigureAwait(false);
                        if (Hub.Config.StopConditions.CaptureVideoClip == true)
                            await PressAndHold(CAPTURE, 2_000, 10_000, token).ConfigureAwait(false);

                        if (pk != null && stopConditions_match)
                        {
                            Log($"Found match in result n. {selection}: {(Species)pk.Species}");
                            return;
                        }
                        else
                        {
                            if(pk != null)
                                Log($"Found shiny in result n. {selection}: {(Species)pk.Species}");

                            await Task.Delay(1_500, token).ConfigureAwait(false);
                            await Click(B, 1_500, token).ConfigureAwait(false);
                            while (!await IsOnOverworld(Hub.Config, token).ConfigureAwait(false))
                                await Click(A, 1_000, token).ConfigureAwait(false);
                        }
                    }
                    else
                    {
                        Log("No result found, starting again.");
                        await Task.Delay(1_500, token).ConfigureAwait(false);
                        await Click(B, 1_000, token).ConfigureAwait(false);
                        while (!await IsOnOverworld(Hub.Config, token).ConfigureAwait(false))
                            await Click(A, 1_000, token).ConfigureAwait(false);
                        Log("Back to overworld. Restarting the routine...");
                    }
                }
            }
        }

        private async Task<(int, bool, bool)> IsAdventureHuntFound(CancellationToken token)
        {
            var selection = 0;
            var legendary_defeated = false;
            var stopConditions_match = false;
            int i = 0;

            while (i < 4)
            {
                var pkm = await ReadLairResult(i, token).ConfigureAwait(false);
                if (pkm != null)
                {
                    if (i == 3)
                        legendary_defeated = true;

                    if(await HandleEncounter(pkm, token, true).ConfigureAwait(false))
					{
                        selection = i + 1;
                        stopConditions_match = true;
                    }
                    else if (pkm.IsShiny && Hub.Config.SWSH_Encounter.MaxLairSettings.KeepShinies && !stopConditions_match)
                        selection = i + 1;
                }
                i++;
            }
            return (selection, legendary_defeated, stopConditions_match);
        }

        private async Task<PK8?> ReadLairResult(int slot, CancellationToken token)
        {
            var pointer = new long[] { 0x28F4060, 0x1B0, 0x68, 0x58 + 0x08 * slot, 0x58, 0x0 };
            var pkm = await ReadUntilPresentPointer(pointer, 2_000, 0_200, BoxFormatSlotSize, token).ConfigureAwait(false);
            if (pkm is not null && pkm.Species == 0)
                return null;
            return pkm;
        }

        public override async Task HardStop()
        {
            await CleanExit(Hub.Config.SWSH_Encounter, CancellationToken.None).ConfigureAwait(false);
        }
    }
}
