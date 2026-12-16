# Neural Value evaluation

December 16, 2026 · Wesnoth 1.18.8 · Windows x64 · CPU inference

**The new model won 12 of 36 games against Classic.** The prior PPO checkpoint won 13 and drew one in the same matchups. The new player also finished below half the points against the previous player in both direct panels. Keep Classic as the default. The strongest result was five successful escapes in five trials of the opening of Heir to the Throne. Dead Water remains a weak point.

[Build and training guide](../docs/NEURAL-VALUE.md) · [Duel records](neural-value-games.csv) · [Campaign records](neural-value-campaigns.csv) · [Previous study](NEURAL-ARENA.md)

## Hamlets

Each row reports wins / losses / draws for the player in the first column. A draw earns half a point. Both players started with 100 gold, fog on and shroud off. The limit was 60 turns. The test used the strict two-session host in headless Wesnoth. Each seed ran twice with the policies exchanging seats. All scheduled games in these four panels finished. Training, tuning and interrupted pilot batches are excluded.

| Player | Opponent | Seeds | Seat 1 | Seat 2 | Total | Points per game |
| --- | --- | --- | --- | --- | --- | ---: |
| Prior PPO | Classic | 90000–90017 | 5 / 12 / 1 | 8 / 10 / 0 | 13 / 22 / 1 | 37.5% |
| Neural Value | Classic | 90000–90017 | 6 / 12 / 0 | 6 / 12 / 0 | 12 / 24 / 0 | 33.3% |
| Neural Value | Prior PPO, mirrors | 90300–90311 | 4 / 8 / 0 | 6 / 6 / 0 | 10 / 14 / 0 | 41.7% |
| Neural Value | Prior PPO, different factions | 90450–90464 | 8 / 7 / 0 | 6 / 9 / 0 | 14 / 16 / 0 | 46.7% |

For the two panels against Classic, the difference in points per game was **−4.2 percentage points**. Resampling the 18 common seeds 20,000 times with both seats and both models kept together gives a descriptive 95% bootstrap interval of −22.2 to +15.3 points. The sample supports neither an improvement nor a precise estimate of regression. Earlier Undead-only panels used a different mix of positions and should be kept separate.

| Faction | Leader | Prior PPO vs Classic | Neural Value vs Classic | Neural Value vs prior PPO, mirrors |
| --- | --- | --- | --- | --- |
| Undead | Revenant | 1 / 4 / 1 | 1 / 5 / 0 | 2 / 2 / 0 |
| Loyalists | Lieutenant | 3 / 3 / 0 | 1 / 5 / 0 | 0 / 4 / 0 |
| Drakes | Drake Flare | 3 / 3 / 0 | 2 / 4 / 0 | 3 / 1 / 0 |
| Rebels | Elvish Captain | 3 / 3 / 0 | 4 / 2 / 0 | 2 / 2 / 0 |
| Northerners | Orcish Warrior | 1 / 5 / 0 | 2 / 4 / 0 | 2 / 2 / 0 |
| Knalgan Alliance | Dwarvish Steelclad | 2 / 4 / 0 | 2 / 4 / 0 | 1 / 3 / 0 |

The three mirror panels fixed identical leaders and recruit lists in both seats. The different-faction panel covered all 15 unordered pairings once per seat assignment. Each policy therefore played each faction five times. Each pairing had just one seed. Dunefolk was excluded because Classic did not recruit with that roster in earlier tests.

## Campaign openings

Each player used seeds 90601–90605 on each installed opening scenario, on the highest difficulty. The campaign harness checks scripted events. These trials cover only the opening scenario and do not test desktop control or full campaigns. The duel value correction is disabled during campaigns. Both players use identical mission settings.

| Scenario | Difficulty | Prior PPO victories | Neural Value victories |
| --- | --- | ---: | ---: |
| Heir to the Throne, The Elves Besieged | HARD | 2 / 5 | 5 / 5 |
| Dead Water, Invasion | NIGHTMARE | 0 / 5 | 1 / 5 |

Konrad reached the exit with Delfador alive on turns 10, 10, 10, 12 and 10. In Dead Water, seed 90602 ended on turn 10 with Mal-Kevek dead and Wesnoth reporting side 1 as winner. The harness also printed a generic defeat event after the verdict. The other four trials ended with the deaths of Kai Krellis twice and Cylanna twice. The new policy recruited 13–16 units per trial in Dead Water. Protection of the required characters deserves attention.

## Training and model selection

- The v3 control is the [B10 PPO model](../docs/NEURAL-ARENA.md#reproduce-the-control-without-manual-preferences) recovered from `arena.wsnn` by removing the six extra preferences. We preserved opening and mission settings. Classic played the native v3 control. The direct matches used its zero-extended v4 equivalent, `old0.wsnn`. Scores, actions and the first 160 features agreed on all 28,854 alternatives from 72 positions across six factions. We also verified identical candidate evaluations between the final practice build and the benchmark executable on those positions.
- The board evaluator used 35,743 sampled player turns from 1,008 prior Undead rollout games. Whole seeds stayed together. Training used 28,975 samples from 407 seeds, validation used 3,465 from 50 and testing used 3,303 from 47. At selected epoch 28 the test Brier score was 0.118 against 0.211 for a constant 0.5. Accuracy on decisive-game positions was 77.9%. This measures outcome prediction on the earlier distribution. It cannot establish playing strength on other factions.
- In tuning games the prior actor with value weight 4 went 12 / 12 / 0 against its unmodified control. Weight 12 went 15 / 9 / 0. These were Undead mirrors, seeds 62001–62012, 50 turns. The weight 24 run stopped after 22 of 24 games and was excluded. We fixed weight 12 before the final comparison. Its adjustment changed the top action in only one of the 72 transfer positions for the prior actor.
- The policy started from B10 with zero weights on the extra inputs and no tuning during imitation. It learned from 74 complete Classic games with 30,216 decisions and 3,242,952 retained choices. Validation used eight separate games with all 1,070,067 choices at 2,646 decisions. Epoch 4 matched the teacher's first choice 55.37% of the time and put it in the top five 81.37% of the time.
- The Undead training seeds were 21101–21107, 21124–21130 and 21147–21153. Validation used 21170–21172. For the other five factions in table order we used 61001–61011, 61101–61116, 61201–61212, 61301–61308 and 61401–61411, reserving the fourth seed of each group for validation.
- Two PPO rounds covered 24 self-play games and 24 games against the frozen control, with 6,197 and 2,919 sampled actions respectively. Each round used 12 seed pairs, starting at 72000 and 72012, with a 38-turn cap. The maximum discrepancy between C++ and training logits was below 0.000017. We attached the independent evaluator after round two. Neither the reinforcement changes nor the value adjustment were isolated in the final panels.

## Timing and verification

Neural Value returned 6,249 orders in its 36 games against Classic. Among 5,372 ordinary actions with completion callbacks, median latency was 46 ms, the 95th percentile was 83 ms and the maximum was 221 ms. The slowest game opener took 404 ms and the slowest later turn opener took 188 ms. The host checks the response deadline even when a winning action ends a game before the final callback. Twelve such orders are included in the count and excluded from callback timing. The CSV marks them in `terminal`. All 20 campaign logs recorded zero timeouts and zero skipped orders.

The final file contains 78,273 policy parameters and 2,017 value parameters. SHA-256 for `neural/models/value.wsnn` is `7ebd7e79a9332b18b4167a4058d7a979acf4d2618d51a807050e7f5b0e6aa78a`. The practice build passed discovery, settings, recruitment and a strict headless game. The packaged Solver and Classic remained unchanged. Run the following from the repository root to check the published records and model with the Python standard library.

```powershell
python scripts/tests/test-neural-value-evidence.py
```
