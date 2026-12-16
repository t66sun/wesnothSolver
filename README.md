# Wesnoth Solver

**[Download the latest Windows x64 ZIP](https://github.com/t66sun/wesnothSolver/releases/latest/download/WesnothSolver-win-x64.zip)** · [All releases](https://github.com/t66sun/wesnothSolver/releases) · [Quick start](docs/QUICKSTART.txt)

Extract the ZIP and double-click `WesnothSolver.exe`. For local games, click **Initialize**, then **Take control** when ready. Use `WesDuel.exe` for the command line. Both programs run directly from the extracted folder. Run the development commands below from the repository root.

Wesnoth Solver runs on Windows x64 and was tested with the Steam edition of The Battle for Wesnoth 1.18.8. The desktop and command-line programs each include the decision engine, Lua adapter and JonAi reference opponent. Install Wesnoth and .NET Framework 4.8 locally. Solver requires neither Python nor write access to the game installation.

[Timed escapes](verification/MISSIONS.md) · [Multi-turn search](verification/HORIZON.md) · [Earlier turn search](verification/SEARCH.md) · [Earlier Hamlets tests](#hamlets-1v1-with-equal-visibility) · [Three-way comparison](verification/ROLLOUT.md) · [Historical report](archive/verification/REPORT.md) · [Game results](archive/verification/final/results.csv) · [Desktop](release/WesnothSolver.exe) · [CLI](release/WesDuel.exe)

## Engine settings

Click the gear in the upper right of the takeover or practice window. **Wesnoth Classic**, the default, uses the original full-turn search and UCT. **Rollout** samples individual actions. **Baseline** uses basic scoring. Click **Done** to save your choice. Settings are locked during takeover and practice. Your selection takes effect the next time the engine starts.

[Decision parity and performance](verification/ENGINES.md) · [Settings in Simplified Chinese](docs/engine-settings-zh.png)

![Engine settings](docs/engine-settings-en.png)

Third-party engines use [engine protocol v1](docs/ENGINES.md) to read the position visible to your side. They can choose recruits, moves and attacks and submit batches of queries about paths, recruitment legality and combat odds. Click **Open folder**, add a subfolder containing `engine.json` and the engine executable, then click **Refresh**. The selected engine handles its own model files. Install only trusted programs. If an external engine fails, Solver switches to Classic by default. Disable fallback to regain control instead.

Run `./release/WesDuel.exe engines` to list engines and use `play --engine rollout` to select one. CLI defaults are independent of desktop preferences. Developers can run `./scripts/tests/test-plugins.ps1 -WithGame` and `./scripts/tests/test-engine-settings.ps1`. To compare identical positions against release `5e197a3`, run `./scripts/tests/test-engine-replay.ps1`. It checks actions at fixed search progress, then times the actual executables on the same search inputs.

### Neural engine example for developers

[Neural Value](docs/NEURAL-VALUE.md) combines a six-faction policy and an independent board evaluator. Run `./scripts/neural/arena.ps1 -Value` and start `scratch/neural-value/NeuralPractice.exe`. The [paired games and campaign checks](verification/NEURAL-VALUE.md) compare it with Classic and the previous PPO checkpoint. This experimental engine stays outside the release package.

[Neural Arena](docs/NEURAL-ARENA.md) is the experimental deep policy. Run `./scripts/neural/arena.ps1` and start `scratch/neural-arena/NeuralPractice.exe`. The C++ provider runs on the CPU. Training and self-play stay outside the release package. See the [evaluation](verification/NEURAL-ARENA.md).

For the trained Hamlets model, run `./scripts/neural/hamlets.ps1` and open `scratch/neural-hamlets/NeuralPractice.exe`. This CPU-only test package combines a learned policy with movement and combat planning. The `-NetworkOnly` switch builds the pure neural variant. Both use the same weights. See [training and usage](docs/NEURAL.md#neural-hamlets) and the [held-out results](verification/NEURAL-HAMLETS.md).

Run `./scripts/neural/demo.ps1` to build a C++ engine, collect offline Classic decisions, train a small neural model and verify it in a headless game. Open `scratch/neural-demo/NeuralPractice.exe` to try it in the practice window with separate settings. The demo stays under `scratch/` and is excluded from the Windows ZIP. See the [feature and model contracts](docs/NEURAL.md) and [integration results](verification/NEURAL.md).

## Stock game takeover (experimental)

1. Open Wesnoth 1.18.8 as usual and enter a standard game that allows AI. Keep only one game window visible.
2. Open [WesnothSolver.exe](release/WesnothSolver.exe), enable **Multiplayer** and select **Stock game**. After an upgrade, switch from **Separate client** if Solver remembers that selection.
3. On your turn, close any dialogs and chat, then click **Take control**. Skip initialization. Keep Wesnoth in front and leave the controls to Solver. Click **Release control** at any time to resume manual play.

Solver checks the coordinates in the game sidebar before issuing a command. If an encounter interrupts movement, Solver finds the unit's actual location by ID and clears the previous selection before deciding again. It checks the recruit hex when the dialog opens and again before confirming. A coordinate mismatch triggers one cancellation and retry. After recruitment, Solver checks the new unit's side, type and position. When it recognizes the standard advancement dialog in two consecutive frames, it accepts the first option and continues. Handle other prompts yourself and resume takeover afterwards. Keep the default fonts and font size.

[Stock game controls in Simplified Chinese](docs/stock-zh.jpg)

Keep the pointer inside Wesnoth during takeover. If the pointer is outside, the game may ignore unit selection and recruit placement. Solver moves the pointer inside once if needed. On release, it restores the original position if you have left the pointer where Solver placed it.

Stock game uses Wesnoth's `:w` command to create randomly named local saves. It deletes each temporary file after reading the snapshot. Solver checks visible units against the visibility mask and minimap, searches for the next move and sends mouse and keyboard input to the game. This works in the existing window without debug mode, Solver Lua, game file changes or a second client. Both multiplayer modes disable campaign cheats. In Stock game, **Finish manually** applies to attacks that Solver estimates could kill an enemy leader.

Use the default theme and shortcuts, show units and side colors on the minimap, and enable gzip or uncompressed saves. The entire map must fit at minimum zoom. We tested a 1152×768 window on Hamlets 1v1 in Simplified Chinese and English. Solver zooms out. If the game loses focus or a dialog blocks input when takeover ends, press `0` to restore default zoom. Use the Default era for best results. Custom terrain, abilities, add-on units and scripted objectives may be modeled incorrectly. Follow the room and server rules. **We tested Stock game offline only. The official server and other players' online rooms remain untested.**

**Separate client** keeps the previous setup available. Select it, click **Launch game** and join a game that allows AI in the new window. On your turn, click **Take control** and press F8 on the map if needed. This mode keeps its own core, settings and saves in `%LOCALAPPDATA%\WesnothSolver\Multiplayer118`. Use it to open earlier saves from the separate client.

[Stock game against JonAi](verification/JONAI.md) · [Coverage and limits of the three approaches](verification/STOCK.md)

Run `./scripts/tests/test-stock.ps1 -Selection -Recruit -Advance -Weapons -Match` for isolated tests of unit selection, incorrect recruit placement, advancement dialogs in both languages, weapon selection replay and takeover from both seats. Add `-Compare` to compare all three recognition approaches. Run `./scripts/tests/test-multiplayer.ps1` for Separate client regression tests. These tests open game windows and take foreground focus.

## Taking over an open local game

1. Open The Battle for Wesnoth 1.18.8 and enter a local game. Wait for the human side you want Solver to control. Dismiss objectives, chat and other dialogs so the map has focus.
2. Save first. Open [WesnothSolver.exe](release/WesnothSolver.exe), turn off **Multiplayer** and click **Initialize**. Solver checks debug mode and the game's Lua handler, enables debug and loads the script as needed. You still have control when Solver reports that the local game is ready. Repeating initialization reuses the connection.
3. Click **Take control** when ready. Keep the game in front and leave the default F8 shortcut available. Solver reads the map, current seat, faction, gold and units. It uses the game's native recruitment, movement and attack interfaces, then ends the turn. It resumes only on that seat's turns. In hotseat games, the other player keeps control of their side.
4. Click **Release control** or close Solver. In the same window and game you can click **Take control** again directly. Click **Initialize** again after loading a save, changing scenarios, turning off debug or restarting Solver. Wesnoth stays open, and actions already submitted to the game may finish. To leave debug mode, type `:nodebug` in the game and press Enter.

[Local game ready for takeover in Simplified Chinese](docs/initialize-zh.png)

| English | Simplified Chinese |
| --- | --- |
| ![Playing a live turn](docs/takeover-en.png) | ![Taking control of the active side](docs/takeover-zh.png) |

### Mainline single-player campaigns

Start the scenario and Solver as described above. Solver enables campaign strategy automatically and detects the campaign and side. Confirm story dialogs, rewards and branch choices yourself. After moving to the next scenario or reloading a save, click **Initialize** and then **Take control**.

**Campaign cheat** is optional and off by default. Make a separate save. Release any active session, turn on the switch and click **Take control**. The switch resets after each session. This feature is limited to local single-player campaigns. Normal takeover leaves the roll script unloaded. Standalone practice and the CLI also run without it.

**Switching modes mid-campaign.** In the same Solver window, click **Release control**, change the setting and click **Take control**. On your turn you can resume immediately. If another side is still playing, Solver waits for your original side's next turn and leaves units and rolls alone while waiting. Cancel at any time. The wait expires after 5 minutes. If you load a save or change scenarios while waiting, cancel, initialize again and resume.

In Wesnoth 1.18.8's default mode, each [synchronized action](https://github.com/wesnoth/wesnoth/blob/1.18.8/src/synced_context.cpp#L244-L252) can receive a fresh seed. The optional script reads the current sequence through [mathx.random](https://github.com/wesnoth/wesnoth/blob/1.18.8/src/scripting/lua_mathx.cpp#L32-L38) and skips unfavorable rolls according to the [standard hit rules](https://github.com/wesnoth/wesnoth/blob/1.18.8/src/actions/attack.cpp#L969-L1001). This favors hits for the controlled side and misses for enemies, including retaliation on both sides. The planner still evaluates risk using normal probabilities.

We verified default and deterministic modes in a headless single-player test scenario. Fixed 0% and 100% chances still apply. The `biased` mode is unsupported. Story scripts may change outcomes. Solver recalibrates after each roll mismatch and returns control on the fifth mismatch in a session. Committed combat still resolves. Replays may desynchronize, and subsequent random events may change in deterministic mode.

**Finish manually** starts off and works independently of **Campaign cheat**. Select it before clicking **Take control**. It stays selected for subsequent takeovers until you clear it or close the window.

- Solver stops before moving or attacking and displays the target coordinates if the attack could kill a recognized target, the last visible enemy leader or, with both fog and shroud off, the last enemy. Even a very small kill chance counts. Your manual attack uses normal rolls.
- Solver also returns control before reaching a recognized exit or signpost or ending the final turn of a survival mission. Retaliation during enemy turns, allied actions, hidden objectives under fog and special story triggers can bypass this pause.

#### Campaign strategy

- **Recruitment and recall.** At each step Solver reads the current side's and leader's recruit options and compares their costs, current force size and veterans' levels and experience. Wesnoth validates each recruit or recall. Solver tries alternatives if the first choice is restricted. After leaving a keep it looks for a safe, usable keep nearby.
- **Concentrated attacks.** Solver uses the game's single-combat damage distribution to estimate the remaining HP and kill probability after several attacks on one target. It keeps at most 12 sequences per layer, looks ahead up to 6 attacks and excludes repeated units and destination hexes. It reads the board again after each real attack. This estimate supplies a prior score for multi-turn planning. Later attacks only approximate advancement, status changes and scripted events. Targets with more than 160 HP, more than 12 damage outcomes or missing probabilities use the previous scoring method.
- **Key characters.** Solver protects leaders, units marked as heroes, characters named in defeat conditions and some fixed-name story units. It usually allows only low-risk attacks from their current hex. On escort missions, companions such as Delfador can move and attack enemies blocking the route if retaliation and next-turn concentrated attacks pose little risk. Solver tries to send regular troops to cover threatened characters outside the keep or to defend the keep as enemies approach.
- **Characters in danger.** Solver tries to shield the character or retreat and continues playing even if the threat remains lethal.
- **Scenario objectives.** Alongside standard matches, Solver handles leaderless sides, some survival missions and signpost objectives. It has 8 predefined exit rules and recognizes some single-signpost and survival goals from English and Simplified Chinese objective text. With fog and shroud off, if Solver sees no enemy, recognized objective or higher-priority action, it waits for the outcome without ending the turn. If no end event arrives within 3 seconds, it asks you to continue manually.
- **Timed escapes.** Solver estimates time remaining from known terrain and the designated character's movement costs. It compares advancing, detouring, retreating and clearing the way with escorts. It accepts more risk near the deadline and prioritizes a reachable exit. Multi-turn simulation checks the character, exit and remaining turns. See the [opening scenario of Heir to the Throne on Challenging](verification/MISSIONS.md).
- **Keep defense.** In the first scenario of Dead Water, Solver favors recruiting magic users and sends experienced units back to defend. Priestesses can move and cast near the leader at low risk. The main force concentrates on enemies approaching the keep.
- **Limitations.** Scripts can change terrain, enemies or victory conditions mid-action. Complex escorts, hidden objectives, item puzzles and multi-stage events may still require manual play. Risk estimates cannot guarantee survival. Save before takeover.

### How local takeover works

- This mode supports local human turns where debug commands are allowed. Standard matches require a friendly leader. Enemy leaders can be under fog. Campaigns support leaderless sides. Solver displays a message and stops if debug commands are unavailable, multiple game windows are open or the current output log is missing. This mode is unavailable in ordinary online matches.
- Initialization uses the default [colon command bar](https://wiki.wesnoth.org/CommandMode) to check and enable debug as needed and load local Lua. Takeover wakes the existing handler through a request file and F8. The desktop app requires default shortcuts and file logging. If the command bar fails to open, dismiss game dialogs and check the shortcuts. Solver leaves the existing controllers and game installation intact. It neither starts a second game nor reads process memory.
- Lua mode temporarily places scripts and reply files under `data/add-ons/WS…` in the current user data folder. It reads messages with the session ID from `logs/*.out.log`. A normal disconnect removes session files. The game log retains the board and units visible to the seat, objective text and action data. Review it before sharing.
- Local initialization and actions can affect undo and replay. Initialize again after loading a save or changing scenarios. Standard advancement branches default to the first choice. Some story choices and confirmation dialogs still require manual input.
- Timing starts when Solver reads the board and includes candidate generation, action selection in the EXE and the response. It stops before submission to Wesnoth, excluding movement and combat animations. The first decision on turn 1 has 10 seconds. The first decision of each later turn, including a mid-game takeover, has 5 seconds. Each other decision has 1 second. Solver discards a late action and reads the board again. It returns control after 10 timeouts in one session or one decision that takes at least 10 times its budget. Both timeout and roll mismatch counters reset on each takeover.
- The desktop app uses WinForms with custom GDI+ drawing and sans-serif headings and body text. Switch between Simplified Chinese and English in the upper right.

### Campaign tests

The [campaign action log](verification/campaign-actions.csv) covers two runs in the stock game during development. Positions use `x-y`. Timing stops before action submission. A tester advanced dialogs. The measurements exclude dialog waits and animations.

| Mainline scenario | Scope and outcome |
| --- | --- |
| Dead Water opening, Invasion! | On a copy of a NIGHTMARE save, the original version recruited 0 units in the first four turns. The revised version recruited 6 on the first turn and 12 over the first four turns. The leader left the keep on turn 12. Solver recruited 24 units in total and lost on turn 15. |
| Heir to the Throne opening, The Elves Besieged | Solver recruited 8 units on the first turn. On turn 11, Konrad reached (1,1) with Delfador alive. Wesnoth declared victory. |

**Historical behavior.** A later build introduced a handoff when a key character was in danger. On the same turn 15 save, that build flagged the danger at (16,4) and stopped before ending the turn. The test established that control returned to the player. Whether the position could be won remained open. Current builds keep playing when a character is in danger.

### Default search policy

Takeover, practice and the CLI share `search`. Standalone games default to fog for both sides. Takeover follows the game's existing visibility settings. All policies read units from the player's perspective, omit terrain under shroud and use the last observed owner of each village. Estimates for enemies lost from sight rely on their last observation. They cannot be targeted directly. The former `--vision full` option now returns an argument error.

Run `./scripts/tests/test-engine.ps1` to check the decision interface in both executables. If Wesnoth is installed and local Git history includes `e1e3081`, run `./scripts/tests/test-parity.ps1` and `./scripts/tests/test-parity.ps1 -Campaign`. These headless tests feed the earlier Lua and current C# implementations the same Hamlets game. They compare search inputs step by step, ignoring only the time-dependent budget, and check whether the actual move was among the older candidates. `-Campaign` applies campaign rules. Use the separate tests below for mainline campaign scenarios.

All entry points use the same [C# decision engine](src/Decision.cs). The [position and rules interface](src/Position.cs) provides visible state, recruitment legality, paths and combat distributions. Lua mode queries Wesnoth directly. Stock game reconstructs the board from saves and the screen and estimates outcomes with [local rules](gui/StockAdapter.cs) and [combat simulation](gui/StockCombat.cs). Rare terrain, abilities, scripts, recalls and screen recognition can change the inputs. When taking over a standard game in progress, Solver uses the map's public starting keep as the fallback defense point if known. Campaigns retain their character and objective rules.

- **Turn planning.** C# generates recruit, recall, move and attack candidates and searches sequences of actions by multiple units on a lightweight board. It limits reuse of units and destination hexes. Beam width adapts to available units, threats and time, up to 160. Same-turn expansion is capped at 42,000 for ordinary decisions and 90,000 for longer budgets. After executing the first step, Solver reads the board again to account for random outcomes and newly visible enemies.
- **Concentrated attacks on both sides.** Friendly attacks use the engine's damage distributions. Enemy responses depend on visible units' next-turn reach, weapons, terrain defense, resistances and time of day. Convolution combines successive hits and keeps lethal probability in the zero-HP bin. Against one target, each attacker and adjacent attack hex can be used only once.
- **Hierarchical Monte Carlo tree search.** UCT selects a tactical objective, a complete sequence of actions and a target for the enemy's concentrated attack, then samples combat results. Scoring combines relative force strength, casualties, economy, turn count, mission progress and fog risk. Enemy choices favor lower scores for our side.
- **Multi-turn search.** Units that can support each other form sectors. The simulation covers full turns for both sides, time of day, healing, village capture, income, upkeep and recruitment. Expectiminimax alternates between the sides' sector strategies and averages sampled outcomes. Star1 uses upper and lower score bounds on the remaining probability to prune unpromising branches.
- **Selective deepening.** Ordinary engagements look ahead up to 5 plies, longer searches up to 6, including our current action. When all known enemies are in sight, each shortlisted plan goes through 3 plies. The search then narrows to the top 3 and finally the top 2. Potential kills, advancements or threats to key characters extend the search by 1 to 2 plies. Scoring adds a risk penalty for the worst 5% of outcomes for key characters.
- **Fog inference.** Solver infers enemy positions from movement last observed within three turns and terrain costs. It resamples up to 128 times per enemy and immediately excludes hexes confirmed empty. Information set Monte Carlo tree search (ISMCTS) jointly samples up to 12 enemies lost from sight to compare scouting, fighting and avoiding danger.
- **Reuse.** Zobrist hashing caches up to 16,384 complete nodes per decision. The next search uses previous visit counts only for consecutive requests in the same turn when the actual board matches the expected state and the candidates remain legal.
- **Deadlines.** Forced recruits, rescues and sole candidates can proceed immediately. Solver allocates search time by budget and engagement complexity and uses the last complete layer when time runs short. If candidate data exceeds the communication limit or key probabilities are missing, it keeps the shallower decision. Takeover timing excludes animations.

The simulation uses currently available candidates and enemy reach. A move that becomes possible only after another unit vacates a hex appears on the next board read. Solver estimates enemy gold and recruit options from visible information and models multiple hostile sides together. Sector strategies and combat samples cover a subset of moves, abilities and story events. Each historical report documents its own visibility rules and algorithms.

[Campaign and Hamlets regression tests](verification/MISSIONS.md) · [Multi-turn search results](verification/HORIZON.md) · [Retesting and tuning](#offline-tuning)

### Earlier rollout policy

Use `--policy rollout` for CLI comparisons. This section describes the earlier scoring and sampling method. Full-map access has since been removed.

- Position scores combine unit value, remaining HP, village ownership, friendly gold and turns left. Signpost missions also reward escort progress. Escort routes account for terrain costs, enemy reach and enemy-held keeps. Escort rally points advance with the character.
- Solver takes up to 12 high-scoring candidates from the original policy. It samples each 16 times, then uses UCB1 to allocate remaining simulations to promising or underexplored options, up to 768 simulations per decision. It executes only the first step and reads the board again.
- Each simulation includes the current action, up to one feasible allied follow-up and an estimate of the next enemy response from the threat map. Sampling uses a separate pseudorandom stream and leaves Wesnoth's random sequence untouched. The two sides' combat outcomes are sampled separately, so some correlations are omitted. The response model approximates enemy moves.
- A sole candidate, forced recruit or rescue retains the original choice. Missing key probabilities or oversized messages cause a return to the original score. The `rollout_inputs` log field counts decision requests carrying simulation data. It cannot measure how often sampling changed a move.

[Headless comparison](verification/ROLLOUT.md) · [Game results](verification/rollout.csv)

Build both executables or use the versions on this branch before running the examples. Campaign scripts need local game data. Set `WESNOTH_EXE` to specify the installation path.

```powershell
.\scripts\benchmarks\bench-campaign.ps1 -Scenario DW -Difficulty HARD -Seed 301 -Label old -Baseline
.\scripts\benchmarks\bench-campaign.ps1 -Scenario DW -Difficulty HARD -Seed 301 -Label new -Trace
.\scripts\benchmarks\bench-campaign.ps1 -Scenario HTTT -Difficulty NORMAL -Seed 301 -Label old -Baseline
.\scripts\benchmarks\bench-campaign.ps1 -Scenario HTTT -Difficulty NORMAL -Seed 301 -Label new
.\scripts\benchmarks\bench-campaign.ps1 -Scenario HTTT -Difficulty HARD -Seed 1701 -Label escape
.\scripts\benchmarks\verify-missions.ps1
.\archive\scripts\bench.ps1 -Maps hamlets -Seed 18713 -Policy baseline -Output verification/run-hamlets-base
.\archive\scripts\bench.ps1 -Maps hamlets -Seed 18713 -Policy rollout -Output verification/run-hamlets-new
```

For campaign scripts, `-Baseline` keeps the previous beam search and turns off Monte Carlo scoring and escort improvements. `-ExpectedDamageOnly` also disables the probability beam search. For Hamlets 1v1, `-Policy baseline` selects the original duel scoring. Use a new output directory for each batch.

### Historical campaign beam search tests

We tested 6 seeds per difficulty in Invasion!, the opening scenario of Dead Water in Wesnoth 1.18.8. The stock AI controlled the opposing Undead side. Isolated headless processes used the installed map, story events, recruitment limits and difficulty settings. To use the headless interface, the script converted the scenario to a two-AI game in a temporary folder. Computer control, advancement choices and random events can differ from a human turn in the game window.

| Difficulty | Original wins | Beam search wins |
| --- | ---: | ---: |
| EASY | 6/6 | 6/6 |
| NORMAL | 5/6 | 6/6 |
| HARD | 1/6 | 5/6 |
| NIGHTMARE | 0/6 | 0/6 |
| Total | 12/24 | 17/24 |

In the [per-game data](verification/strength.csv), `base` uses the Lua candidates and original expected-damage method from `cb9f80a`. The `beam` runs use the probability beam search from `dbe71b3`. Each difficulty used seeds 73, 101, 167, 211, 281 and 353. A win required both a side 1 victory reported by Wesnoth and a recorded enemy leader death. Every other game returned control when a key character was in danger. We recorded these as `handoff` and ignored subsequent game outcomes. Enemy actions varied even with the same seed. These results cover a single scenario and cannot predict win rates in other campaigns.

The beam search build submitted 8,925 decisions. Maximum times for the opening decision, later turn openers and ordinary decisions were 36, 54 and 67 ms respectively. No timeouts or skips were recorded. Use the following commands with the current source and matching desktop executable. Add `-ExpectedDamageOnly` to disable probability columns and use the original scoring. After the run, `-Trace` compares both algorithms on up to 128 identical candidate sets. Reusing the same difficulty, label and seed overwrites the corresponding raw log in `scratch/strength/`.

```powershell
.\scripts\benchmarks\bench-campaign.ps1 -Difficulty HARD -Seed 73 -Label beam -Trace
.\scripts\benchmarks\bench-campaign.ps1 -Difficulty HARD -Seed 73 -Label base -ExpectedDamageOnly
```

### Live takeover test

We opened a local game on Ruined Passage in the Steam edition of Wesnoth 1.18.8, then started Solver. Side 1 (Undead) defeated side 2 (stock AI Loyalists) on turn 27. The [action log](verification/live-takeover.csv) records 21 recruits, 120 moves, 62 attacks and 26 end-turn commands. All 229 decisions had matching execution records, with 0 timeouts and 0 skips. This test covered takeover. For separate reference AI results, see the [three-way comparison](verification/ROLLOUT.md) and [historical report](archive/verification/REPORT.md).

| Decision | Count | Maximum | Limit |
| --- | ---: | ---: | ---: |
| Game opener | 1 | 51 ms | 10,000 ms |
| Later turn openers | 26 | 261 ms | 5,000 ms |
| Ordinary decisions | 202 | 45 ms | 1,000 ms |

## Standalone practice

Pass `--duel` to open the original practice setup window. Starting a match launches a separate headless game process.

```powershell
.\release\WesnothSolver.exe --duel
```

| English | Simplified Chinese |
| --- | --- |
| ![Practice setup in English](docs/gui-en.jpg) | ![Practice setup in Simplified Chinese](docs/gui-zh.jpg) |

- Switch languages at any time in the upper right without losing the match settings or progress. The first launch defaults to Simplified Chinese. Choose **EN** in the title bar to switch to English. Solver saves the language and game path in `%LOCALAPPDATA%\WesnothSolver\settings.txt`.
- Click the status text in the lower left to locate `wesnoth.exe` in the installation directory. Maps come from the local game data. Of the eight scenario options, both versions of Caves of the Basilisk share the same terrain map.
- Use the arrows below the map to switch scenarios. Select the factions, JonAi or stock AI, and turn order. Defaults match the CLI, with seed 1 and a 60-turn limit. Use Tab to move focus, the up and down arrow keys to change a choice and F4 to expand a menu.
- Click **Start match**. Blue marks your side, red marks enemies and diamonds mark leaders. The map, units, villages and gold reflect the visible position before your most recent decision. During enemy turns and after the game ends, the previous snapshot may remain on screen. Wesnoth determines the outcome. [Match screenshot in Simplified Chinese](docs/match-zh.jpg)
- Click **Stop match** or close the window to terminate the game process for this match and clean up its temporary files. Return to setup to start another game.

### Hamlets 1v1 with equal visibility

On 2026-12-13, we ran Wesnoth 1.18.8 headless with the then-current `rollout` policy and a 60-turn limit. Each group included two mirror matches per faction for Loyalists, Rebels, Northerners, Undead and Drakes. Solver played once from each seat. The corresponding seeds were 261213 through 261217.

| Opponent | Fog of war | First-seat wins | Second-seat wins | Total | Win rate |
| --- | --- | ---: | ---: | --- | ---: |
| Bundled reference AI | On for both | 4/5 | 5/5 | 9 wins, 1 loss | 90% |
| Stock RCA | Off for both | 5/5 | 5/5 | 10 wins, 0 losses | 100% |

The reference AI reads units visible to its side. Solver saw no enemies on the first decision in any of those 10 games. The [Wesnoth SideWML documentation](https://wiki.wesnoth.org/SideWML) states that the stock AI ignores fog, so we disabled fog for both sides against RCA. Shroud was off in both groups. Solver read units visible to its side, used last-known village ownership under fog and inferred direction from castles when the enemy leader was unseen.

Across 3,274 decisions, the maximum times for game openers, later turn openers and ordinary decisions were 76, 72 and 79 ms respectively. There were no timeouts, fallbacks or skips. The only loss came on turn 23 with Drakes moving first. Each group had just 10 games, with different fog settings for the two opponents. The earlier 11/12 result used full visibility and automatic faction selection, so it cannot isolate the benefit of visibility.

[Game results](verification/vision.csv) · [Opening and outcome log excerpts](verification/vision-evidence.txt) · [Previous tests](verification/ROLLOUT.md)

Reproduction requires PowerShell 7. Use a fresh output directory for each run. The script checks the results automatically when it finishes. Keep the original executable and output directory to verify the logs again.

```powershell
$run = "scratch/vision-$(Get-Date -Format yyyyMMdd-HHmmss)"
.\scripts\benchmarks\bench-vision.ps1 -Jobs 2 -Output $run
.\scripts\benchmarks\verify-vision.ps1 -Directory $run
```

## Command line

Open PowerShell in the repository root and start a 1v1 match.

```powershell
.\release\WesDuel.exe play
```

By default, Solver moves first on The Freelands against JonAi playing Loyalists. The following example puts Solver in seat 2 and traces each decision.

```powershell
.\release\WesDuel.exe play --map ruined --side 2 --enemy Rebels --seed 42 --trace
```

If Solver cannot find the game automatically, specify the file with `--wesnoth` or set the environment variable for the current PowerShell session.

```powershell
$env:WESNOTH_EXE = 'D:\SteamLibrary\steamapps\common\wesnoth\wesnoth.exe'
.\release\WesDuel.exe play --map basilisk --enemy Knalgan --faction Undead
```

The CLI launches a local headless game process. It cannot take over an open game or connect to an online server. Each match uses a separate system temporary folder that is cleaned up afterwards. Press Ctrl+C to stop the current match.

## Options

| Option | Meaning |
| --- | --- |
| `--map` | `freelands`, `ruined`, `basilisk`, `statues`, `weldyn`, `hamlets`, `sullas`, `den` |
| `--side` | Solver's seat, 1 or 2. Defaults to 1. |
| `--enemy` | Opponent's faction. Defaults to `Loyalists`. |
| `--faction` | Solver's faction. The default `auto` selects `Drakes` against `Rebels` and `Undead` otherwise. |
| `--opponent` | `JonAi` selects the bundled reference AI. `default` selects the game's RCA. The legacy `teacher` alias still works and the result line retains `opponent=teacher`. |
| `--vision` | `fog` (default) enables fog for both sides. `open` disables it for both. Each side reads the units it can see. Standalone matches require shroud off for both sides. |
| `--policy` | `search` (default) uses turn search and UCT, `rollout` samples single actions and `baseline` uses the original duel scoring. |
| `--weights` | Six comma-separated weights for `search`. See [Offline tuning](#offline-tuning). |
| `--capture` | Output up to two numeric positions per turn from the player's perspective for offline training. `--quiet` suppresses this output. |
| `--turns` | Turn limit, default 60. Wesnoth declares a draw at the limit. |
| `--seed` | Random seed passed to Wesnoth, default 1. The same seed can yield different leaders, combat outcomes and action sequences. |
| `--trace` | Print loading details, decision times, coordinates and attack results. |
| `--quiet` | Normally print a single `RESULT` line. |
| `--help` | Show usage, for example `.\release\WesDuel.exe --help`. |

Both sides support `Undead`, `Loyalists`, `Rebels`, `Northerners`, `Drakes` and `Knalgan`. Matches use the Default era and the map's starting settings.

The original Caves of the Basilisk scenario has a hidden third side containing only statues. The bundled opponent selects its algorithm by side count, so the original map triggers its free-for-all branch. Use `statues` to keep the original scenario. The `basilisk` variant preserves the terrain, time of day and starting villages for the second player. Removing the statues and third side selects the reference AI's `duel` branch. The `ruined` option runs the stock Ruined Passage scenario directly.

## How the CLI and standalone practice work

- The executable starts Wesnoth with `--multiplayer` and `--ai-config`. Lua sends the visible board. The executable submits rule queries in batches as needed and returns the action and coordinates. Each batch includes a step and batch number. Replies are parsed strictly as data.
- Standalone practice and the CLI enable fog for both sides by default. `--vision open` turns fog off for both sides when creating a standalone match. It cannot change an existing game. These modes leave gold, HP, combat outcomes, opponent code and victory conditions untouched.
- Lua uses native pathfinding, combat simulation and action validation. The executable evaluates concentrated attacks, village captures, healing, cover and leader risk. A bitmask of the six adjacent hexes helps exclude repeated attackers or positions. Wesnoth checks legality and executes the action. Solver reads the board again for the next step.
- Timing covers evaluation and execution together. Each recruit, move, move-and-attack or end-turn command counts as one step. The game opener has 10 seconds, each later turn opener 5 seconds and each other step 1 second. Game loading and opponent thinking time are excluded. Ordinary steps reserve time for communication, execution and scheduling. Search can use up to 460 ms in ordinary combat and up to 680 ms when key units are at risk. The search budget can reach 3 seconds for a turn opener and 6.5 seconds for the game opener. Solver discards late actions. An outer timer aborts a stalled game and records an error. Windows scheduling offers no hard real-time guarantee.
- A winning attack can end the game before the Lua callback returns. In that case the executable measures the interval between receiving the action-start message and the outcome message. The log marks the step as `terminal`.

## Reading the results

`RESULT win`, `loss` and `draw` report Wesnoth's verdict. Normal completion returns exit code 0. Argument, engine, opponent verification and timing errors return 2. For reference AI games, the log must confirm both successful configuration loading and actual execution of `arena_bot` actions.

| Field | Meaning |
| --- | --- |
| `turn`, `steps` | Final turn number reported by Wesnoth and Solver's decision count. The final turn number can be 1 above the turn limit. |
| `first_ms`, `turn_ms`, `step_ms` | Maximum times for game openers, later turn openers and ordinary steps, respectively. |
| `over`, `fallback`, `skipped` | Timeouts, legacy Lua fallbacks (retained field, now 0) and executions with no state change. |
| `wall_s`, `elapsed_ms` | Duration of the game process in seconds and total Solver decision time in milliseconds. |
| `cli_cpu_ms`, `cli_peak_mb` | CPU time of the executable and its peak working set in MiB. |
| `game_peak_mb` | Highest per-turn sample of the game process's peak working set in MiB, including both sides' Lua and the engine. A later peak may be missed. |
| `policy`, `weights` | Active search policy and weights. `none` means the policy does not use these parameters. |
| `teacher_actions` | Number of reference AI actions recorded by Wesnoth. |

## Offline tuning

Start by collecting positions and running CMA-ES with the lightweight simulator. The optional `compare-horizon.ps1` compares choices with and without multi-turn simulation on identical candidate lists. For each position, the tuner fixes the candidates, approximates the effect of the six weights on scores with a local linear model and compares candidates across the same sampled futures. Validate both weight sets in Wesnoth with fresh seeds, 12 games each. Offline scores are for screening only. This run retained the previous defaults. See the [parameter comparison](verification/HORIZON.md).

```powershell
$tag = Get-Date -Format yyyyMMdd-HHmmss
.\scripts\tuning\collect-positions.ps1 -Jobs 2 -Output "scratch/frames-$tag"
.\scripts\tuning\compare-horizon.ps1 -Directory "scratch/frames-$tag" -Output "scratch/choices-$tag.csv"
.\scripts\tuning\replay-tune.ps1 -Directory "scratch/frames-$tag" -Output "scratch/fit-$tag" -Generations 200 -Population 14
.\scripts\tuning\compare-profiles.ps1 -Jobs 2 -Weights (Get-Content "scratch/fit-$tag/weights.txt") -Output "scratch/compare-$tag"
```

You can also train directly in Wesnoth.

`tune.ps1` runs CMA-ES with a full covariance matrix in independent headless matches. The training code runs outside the game process. The six weights control enemy losses, village gains, friendly losses, original action score, route progress and fog risk, in that order. Each ranges from 0.4 to 2.4. Ordinary duels default to the [six tested coefficients](verification/duel-weights.txt). Campaigns keep all six at 1. Pass `--weights 1,1,1,1,1,1` to retest the original values in the CLI. Each generation plays candidates from both seats on the same scenarios. Scoring prioritizes the result and also considers how quickly a win came or how long the side survived a loss. After training, compare the final generation's center against the all-ones profile on new seeds.

The following commands create separate directories. Tuning writes its results only to the output directory. Pass `--weights` explicitly to load them. Random leaders and combat outcomes can affect training results.

```powershell
$dir = "scratch/cma-$(Get-Date -Format yyyyMMdd-HHmmss)"
.\scripts\tuning\tune.ps1 -Jobs 2 -Generations 2 -Population 6 -Output $dir
$weights = Get-Content "$dir/weights.txt"
.\release\WesDuel.exe play --map hamlets --faction Rebels --enemy Rebels --weights $weights --trace
$panel = "scratch/check-$(Get-Date -Format yyyyMMdd-HHmmss)"
.\scripts\benchmarks\bench-vision.ps1 -Jobs 2 -Weights $weights -Output $panel
.\scripts\benchmarks\verify-horizon.ps1 -Directory $panel
```

In `SEARCH`, `depth` counts actions within a turn and `plies` counts completed multi-turn search layers. The `turns`, `nodes`, `hits`, `cuts` and `extensions` fields count simulated single-side turns, expanded nodes, cache hits, prunes and tactical extensions respectively. These counters include partial work before the deadline. The `ismcts` field counts fog simulations and `reused` counts uses of the previous decision to guide a new search. Solver writes this line only when search finishes selecting an action.

## Repository layout and releases

| Directory | Contents |
| --- | --- |
| [release/](release/) | Current desktop and CLI executables and the build verification manifest |
| [scripts/](scripts/) | Build and release scripts, with tests in `tests/`, benchmarks in `benchmarks/` and tuning tools in `tuning/` |
| [src/](src/) · [gui/](gui/) · [tests/](tests/) | Decision engine, desktop takeover and test source files |
| [delivery/](delivery/) | Reference AI required for the build |
| [verification/](verification/) · [archive/](archive/) | Comparison reports, historical scripts and early match records |

Use PowerShell 7.2 or later. The build script checks SHA-256 hashes of the source and both executables. It recompiles if inputs change or files are missing. The release script packages only the two executables and `QUICKSTART.txt`. With no arguments it verifies the package locally and removes the temporary ZIP.

```powershell
.\scripts\build.ps1 -IfNeeded
.\scripts\publish.ps1
```

When product updates reach `main`, the [workflow](.github/workflows/release.yml) automatically tests the build and creates a GitHub Release. To publish from a branch before merging, first commit and push the verified build, then run `.\scripts\publish.ps1 -Publish`. The same commit reuses its tag. The latest download URL stays stable and GitHub retains previous releases.

## Building and testing

```powershell
.\scripts\tests\test-horizon.ps1
.\scripts\tests\test-search.ps1
.\scripts\tests\test-search.ps1 -Binary .\release\WesnothSolver.exe
.\scripts\tests\test-vision.ps1
.\scripts\tests\test-tuning.ps1
```

After building the desktop app, verify live takeover in a dedicated test game. This test advances the game. Start a local human-versus-AI match in a separate test window and dismiss the objectives dialog first. The test checks actions across turns in the same game process, language switching and release of control.

```powershell
.\scripts\build.ps1 -Gui
.\scripts\tests\test-live.ps1 -GameId (Get-Process -Name wesnoth).Id
```

With a single-player campaign test save, add `-Reconnect SameTurn`, `-Reconnect DuringWait` or `-Reconnect AfterWait` to test repeated switches on one turn, reconnection during another side's turn or reconnection once your turn resumes. Reload the save before each test and make sure enough actions remain. `./scripts/tests/test-fortune-live.ps1` also runs headless checks for attacks, retaliation before and after switching, and cancellation of reconnection.

Campaign regression tests run in a separate game process. They cover representative unit combinations from 11 campaigns, recalls, character protection, keep defense, signposts and survival objectives. Each check runs on the same map. These tests do not establish full campaign completion. You can also set the game path with `WESNOTH_EXE`.

```powershell
.\scripts\tests\test-campaign.ps1 -Game 'D:\SteamLibrary\steamapps\common\wesnoth\wesnoth.exe'
```

The standalone practice tests use a short three-turn match by default to check gameplay and cleanup. Use `-Full` for the normal 60-turn limit. The tests save screenshots in `scratch/` and use isolated temporary preferences.

```powershell
.\scripts\tests\test-gui.ps1
.\scripts\tests\test-gui.ps1 -Full
```

The following commands verify the CLI build and historical games. The build uses the .NET Framework x64 C# compiler included with Windows. The tests use PowerShell 7. The build checks the SHA-256 of `delivery/search_teacher_20261107/selected_teacher.zip` against the original delivery notes.

```powershell
.\scripts\tests\test.ps1
.\scripts\tests\test.ps1 -WithGame
.\archive\scripts\verify.ps1
```

`verify.ps1` checks each game and step against executable hashes, raw logs and summary tables. For the default test set it streams the original CLI from Git commit `59dd259` to verify its hash, so keep the relevant Git history. For a new test directory it checks the current `release/WesDuel.exe`. A rebuilt executable may have a different hash.

```powershell
.\scripts\build.ps1
.\archive\scripts\bench.ps1 -Jobs 1 -Output verification/run-new
.\archive\scripts\verify.ps1 -Directory verification/run-new
```

The default batch covers two maps, six enemy factions and both seats for 24 games. Choose a new output directory. The default runs one match at a time. Increasing `-Jobs` runs more game processes concurrently, each with its own CPU and memory requirements.
