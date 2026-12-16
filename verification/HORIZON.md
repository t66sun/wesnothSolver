# Multi-turn search under equal visibility

2026-12-13, Windows x64, Wesnoth 1.18.8. All games ran in the local headless engine, which determined the outcomes. Training, parameter selection, campaigns and short regression games are reported separately.

## Hamlets 1v1

Both versions played 20 games per batch. Each seed corresponded to a mirror matchup, in order, with Loyalists, Rebels, Northerners, Undead and Drakes. Each version played both seats against both opponents with a 60-turn limit. We compared `search` from commit `80b7a23` against multi-turn `search` with the same [duel weights](duel-weights.txt).

| Batch and seeds | Opponent | Previous | Multi-turn |
| --- | --- | --- | --- |
| A · 262401–262405 | Reference AI, fog on for both | 6 wins, 4 losses | 9 wins, 1 loss |
| A · 262401–262405 | Stock RCA, fog off for both | 9 wins, 1 loss | 10 wins |
| B · 262501–262505 | Reference AI, fog on for both | 8 wins, 2 losses | 9 wins, 1 loss |
| B · 262501–262505 | Stock RCA, fog off for both | 10 wins | 10 wins |
| Total | Reference AI | 14/20 | **18/20** |
| Total | Stock RCA | 19/20 | **20/20** |

Across 40 matched pairs, the previous version lost and the new one won in 6 pairs. The reverse happened in 1 pair. The new version lost twice to the reference AI, going first as Rebels on turn 34 and as Northerners on turn 39. In the latter game, Solver last recruited on turn 23 and finished with 79 gold. It still struggled to resume recruitment after leaving the keep.

We used the bundled `selected_teacher` as the reference AI and verified its configuration and recorded actions. Following the explanation of built-in AI visibility in [Wesnoth SideWML](https://wiki.wesnoth.org/SideWML), we disabled fog for both sides against stock RCA. Shroud was off in every game. Solver relied only on units visible to its side and past observations. For each match we checked both fog flags, the initial visible enemy count, opponent, outcome and step deadlines. The difference between opponent groups cannot be attributed to any one factor. Even identical seeds can produce different leaders and combat sequences. This limited sample cannot predict performance across all maps and campaigns.

- Batch A · [Previous version](horizon-before.csv) · [New version](horizon-first.csv) · [Engine log excerpts](horizon-first-evidence.txt)
- Batch B · [Previous version](horizon-control.csv) · [New version](horizon-final.csv) · [Engine log excerpts](horizon-evidence.txt)

## Depth and cost

Across the 40 games, the new version made 6,342 decisions. Of these, 4,707 logged multi-turn search, 4,284 reached at least 3 plies, 1,682 reached at least 4, 680 reached at least 5 and 29 reached 6. Even with longer budgets, candidate count, sampling, opponent replies and board size compete for time. Few decisions reached the cap.

| Across 40 games | Previous | Multi-turn |
| --- | ---: | ---: |
| Longest game opener | 49 ms | 51 ms |
| Longest later turn opener | 110 ms | 1,764 ms |
| Median ordinary step | 20 ms | 179 ms |
| Ordinary step P95 | 42 ms | 342 ms |
| Longest ordinary step | 235 ms | 431 ms |
| Mean CLI CPU time per step | 8.6 ms | 181.3 ms |
| Highest process working set in a game | 52.7 MiB | 74.8 MiB |

Neither batch recorded a timeout, fallback or skipped step. The scripts checked each step against its 10,000, 5,000 or 1,000 ms limit. Times include reading the board and sending the response and exclude animations. Concurrent tests introduce scheduling variability. Working set covers one Solver CLI process and excludes the game process. Ordinary-step P95 is the observation at rank ⌈0.95 × N⌉ in sorted order.

Across 40 games, the search performed 12,596,813 single-side turn simulations and 283,646 information set simulations, recorded 1,466,058 transposition table hits and reused previous visit statistics 22,221 times. Star1 stopped 94,056 chance branches early. Volatile positions triggered 3,144,501 extensions.

`depth` is the action sequence length within the current turn. `plies` counts completed multi-turn layers. One ply represents one side's turn, starting with ours. A 3-ply search covers our plan, the enemy response and our next turn. Depth statistics use the deepest completed layer. Simulation and cache hit counts include work interrupted by the deadline. A sole legal action, recruitment, forced escape or end-turn command may execute directly without a deep search record.

- **Within and across turns.** Probability convolution, beam search and hierarchical UCT shortlist plans. Reinforcement distance groups units into sectors. Each response changes tactical preferences in one sector, while units elsewhere also act. The opponent minimizes the score and our side maximizes it. Chance nodes use stratified sampling. Star1 prunes only from the sampled distribution and bounded scores.
- **Critical branches.** Combat search goes up to 5 plies for ordinary decisions or 6 for longer budgets. Once all candidates finish 3 plies, a search with no missing enemies narrows to the best 3 and then the best 2. Low HP, possible advancement or threats to key characters can trigger 1–2 more plies of quiescence search. Scoring includes extra losses for key characters in the worst 5% of outcomes and avoids penalizing certain damage twice.
- **Fog and caching.** Solver estimates positions only for enemies seen within the last three turns. It resamples up to 128 times per enemy, excluding known empty hexes and conflicting positions. ISMCTS shares statistics across identical observations, rewards scouting and selects only legal candidates supplied by the engine for this step. The transposition table stores completed nodes for the current decision. Only visit counts carry over after the position, turn and request number match.
- **Model limits.** The simulator approximates movement, zones of control, combat, experience, time of day, healing, income, upkeep and recruitment. Visible forces and known villages inform estimates of enemy gold and reinforcements. Multiple opponents share one model. Special abilities, correlations between attacks and retaliation, exact advancements and WML events are only partially represented. Large maps, oversized messages and tight deadlines may trigger a shallower decision.

### Move changes on identical positions

In the [position replays](horizon-choices.csv) the release build received each full request and a version with the multi-turn board removed. Both kept identical actions, budgets, concentrated attack estimates, convolution, beam search, UCT and weights. Each pair ran the version without the board first, with previous visit counts cleared. The first choice changed in 33 of 328 frames, including 13 that completed at least 5 plies. These counts measure differences only. They cannot show which move was better. Training frames are subject to timing variability. Independent win rates come from full games.

## Campaign openings

The release build reached the exit with both key characters alive in all 3 Normal games of Heir to the Throne. In Dead Water on Hard it won 4 of 12 games. The remaining 8 ended in danger handoffs, all counted as non-wins. [The earlier build on the same seeds](horizon-campaign-before.csv) won 3 games of Heir to the Throne and recorded 2 wins, 8 handoffs and 2 losses in Dead Water. The new version still struggles to clear the Dead Water opening on Hard consistently.

The [release game records](horizon-campaign.csv) include 4,048 decisions and 392 recruits. Maximum times for game openers, later turn openers and ordinary steps were 42, 1,944 and 644 ms. No timeouts or skips occurred.

[Development trials](horizon-campaign-trials.csv) list another 18 games. The first 3 Dead Water trials produced 2 handoffs and 1 death of Cylanna. Adding cover outside the keep and a lethal-risk check produced 2 wins and 1 handoff. Deeper search then yielded 3 handoffs. Finally, we added a damage limit for returning to the keep so minor harassment would no longer prevent recruitment indefinitely. The release totals exclude the first three rounds. With random variation, these 3 seeds alone cannot establish cause and effect.

The test scripts copied installed mainline scenarios into an isolated directory and adapted them for two AI sides, preserving maps, events and difficulty-specific economies. Results counted only while Solver retained control. Dead Water required a reported victory and the enemy leader's death. Heir to the Throne required Konrad at the exit, Delfador alive and normal scenario completion. Results after handoff were excluded. These two opening scenarios cannot establish full campaign completion rates.

## Parameter training and independent validation

We captured visible information from the first 15 turns of 12 games on Hamlets, Ruined Passage and The Freelands. Each of six factions played both seats with seeds 294101–294106. Of 328 frames, 311 allowed comparison of at least two plans. Training games against the stock opponent included some fog samples and served only to generate positions.

CMA-ES used a full covariance matrix, seed 903, 200 generations and 14 weight sets per generation. Each generation compared plans across 32 shared scenarios. With candidate sets fixed, a local linear approximation estimated how weight changes affected expected returns across sampled futures. The run covered 6,400 sampled scenarios and 31,964 plan simulations. Two runs on identical input files produced matching SHA-256 hashes for the 200-row record of distribution centers. No neural network was used. Simulations are excluded from game counts.

| Selection stage | Stock AI, fog off for both | Reference AI, fog on for both | Total |
| --- | --- | --- | --- |
| Existing duel weights | 7/8 | 4/4 | 11/12 |
| Generation 200 candidate | 7/8 | 2/4 | 9/12 |

The comparison used new seeds 294701–294706 with seats swapped within groups. It preceded the final search deepening and campaign protection changes. The candidate showed no advantage, so we kept the existing duel defaults. All six campaign multipliers remain at 1. See the [capture games](horizon-frames.csv), [generation results](horizon-centers.csv), [candidate weights](horizon-candidate.txt) and [24 independent comparison games](horizon-profiles.csv).

## Reproduction

Use PowerShell 7 at the repository root. Set `WESNOTH_EXE` to specify the game path. Use the current build with a fresh output directory for each rerun. For the earlier build, use its own batch scripts and `verify-search.ps1`. Recompiled executables may have different hashes.

```powershell
.\scripts\tests\test-horizon.ps1
.\scripts\tests\test-search.ps1
.\scripts\tests\test-search.ps1 -Binary .\release\WesnothSolver.exe
.\scripts\tests\test-campaign.ps1
.\scripts\tests\test-vision.ps1
.\scripts\tests\test-tuning.ps1
.\scripts\tests\test.ps1 -WithGame
.\scripts\tests\test-gui.ps1
$tag = Get-Date -Format yyyyMMdd-HHmmss
foreach ($seed in 262401,262501) {
    $out = "scratch/duel-$tag-$seed"
    .\scripts\benchmarks\bench-vision.ps1 -Jobs 4 -Seed $seed -Output $out
    .\scripts\benchmarks\verify-horizon.ps1 -Directory $out
}
foreach ($seed in 321,627,931,301,607,911,73,101,167,1213,1511,1811) {
    .\scripts\benchmarks\bench-campaign.ps1 -Scenario DW -Difficulty HARD -Seed $seed -Label $tag
    if ($seed -in 321,627,931) {
        .\scripts\benchmarks\bench-campaign.ps1 -Scenario HTTT -Difficulty NORMAL -Seed $seed -Label $tag
    }
}
```

[Capture and offline training commands](../README.md#offline-tuning)

### Build SHA-256 hashes

These hashes identify the builds used at the time of testing. See [release/build.json](../release/build.json) for the current release hashes.

| Build | SHA-256 |
| --- | --- |
| Previous CLI | `74BBBE82EE7FD37CCBD488886F72F122BBD70CABAA0F1F599EF4A4433E4DDF25` |
| Training and parameter comparison CLI | `2A2D6F0B5984DA9D44E082F01F9A0F21C212B9F231BF35494208D70A48BBEBD1` |
| Batch A new CLI | `487E71E3266E02E06880A73D96141035F9D7E5EFC75C75A3012BE22E01EC452D` |
| Batch B and released CLI | `FBFABAEA076101BBF5D06DFFFB083BFAF3693CB34034E2671BB2B57233B38A4E` |
| Previous campaign GUI | `EAFDD93F01DB97FE7E9B39B615641CD91086440868EE6CA8F2D222903CE2CB02` |
| Campaign and released GUI | `6B34CB8913D182B7A3B9315E3CBB383A291A2072AA1EB1DEA33CFF0CF63A05B2` |

Both new duel builds in batches A and B used the same search code. Comparing the embedded resources showed that only the campaign-specific `campaign.lua` changed. The release CLI and GUI had 11 identical shared resources. The takeover script also matched the source.
