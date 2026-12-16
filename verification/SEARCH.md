# Testing side visibility and turn search

We ran Wesnoth 1.18.8 x64 locally in headless mode on 2026-12-13. Training, parameter selection and final verification are reported separately. Final results exclude training games, short games and historical builds.

## Final Hamlets 1v1 results

We first used seeds 261313 to 261317 after selecting the weights. The mirror factions were Loyalists, Rebels, Northerners, Undead and Drakes, in that order. Each opponent played 10 games with seats swapped for each faction and a 60-turn limit. Solver used the default `search` policy with no weight override.

| Opponent | Visibility | First seat | Second seat | Total |
| --- | --- | --- | --- | --- |
| Bundled reference AI | Fog on for both | 4 wins, 1 draw | 3 wins, 2 losses | 7 wins, 2 losses, 1 draw |
| Stock RCA | Fog off for both | 5 wins | 5 wins | 10 wins |

Of 2,990 decisions, 2,205 returned complete turn plans and 818 changed the initial choice. The search expanded 2,597,473 positions, evaluated 1,012,562 enemy concentrated attacks and completed 9,381,282 UCT samples. The longest search reached 14 friendly actions. Maximum times for game openers, later turn openers and ordinary steps were 35, 86 and 97 ms. The 2,572 ordinary steps had a median of 20 ms and P95 of 37 ms. The highest CLI working set was 46.1 MiB. Timeouts, fallbacks and skipped steps were all 0.

Against the reference AI, Solver lost from the second seat on turn 30 as Northerners and turn 18 as Undead. The first-seat Northerners game drew at the 60-turn limit, with the final log numbered 61. The leader left the keep on turn 22 and never recruited again. Holding 168 gold on turn 50 indicated a continuing problem with economic recovery after retreat.

**Single-step comparison on the same build.** With identical seeds, opponents, factions and seats, `--policy rollout` recorded 5 wins, 4 losses and 1 draw against the reference AI and 10 wins against stock AI. Both policies used the revised visibility filter and memory for enemies lost from sight. The comparison group made 3,465 decisions. The longest ordinary step took 48 ms. There were no timeouts, local fallbacks or skipped steps. The [single-step comparison](search-control.csv) changed the search method, candidate range and scoring weights together.

[Per-game statistics](search-final.csv) · [Visibility, opening and result log excerpts](search-evidence.txt)

Both sides used fog against the reference AI. Solver saw no enemy units on any of the 10 opening decisions. According to [Wesnoth SideWML](https://wiki.wesnoth.org/SideWML), the built-in AI ignores fog. We therefore disabled fog for both sides against stock RCA. Both groups had shroud off. Solver filtered units by its side's visibility. The tests cannot isolate the effect of opponent strength on the win rates.

## Tuning and candidate selection

1. We ran two CMA-ES generations over 24 training games, with six vectors per generation. Each vector played two mirror games from opposite seats. The first generation used Loyalists on Hamlets and the second used Rebels on Ruined Passage. Stock RCA was the opponent, with fog off for both sides. Wins scored positively and losses negatively, with magnitude `1 − 0.002 × turns`. Draws scored 0. The optimizer used only outcomes and turn counts.
2. We cross-checked on Ruined Passage and The Freelands with new seeds 81391 and 81392. All-ones weights recorded 2 wins and 2 losses. The second-generation center recorded 4 wins and 0 losses. [Training and holdout games](cma-games.csv) · [Generation centers](cma-centers.csv)
3. Two selection rounds on Hamlets used seeds 261213 to 261217 and the same mirror factions. The [all-ones profile](search-neutral.csv) won 6/10 against the reference AI and 10/10 against stock AI. The [second-generation center](search-cma.csv) won 9/10 against the reference AI and 9/10 against stock AI. The rounds recorded 3,551 and 2,879 decisions respectively. Neither recorded timeouts, local fallbacks or skipped steps.
4. Ordinary duels default to the [second-generation center](duel-weights.txt). Campaigns retain all-ones weights. Pass `--weights 1,1,1,1,1,1` for a duel comparison. The [earlier records](vision.csv) show Hamlets results of 9/10 and 10/10 for `rollout`. Identical seeds can produce different leaders and combat sequences. These samples cannot demonstrate consistent superiority over the previous build or isolate the effect of one component.

## Opening scenarios of two mainline campaigns

| Scenario | Initial seeds 301, 607, 911 | Final seeds 1213, 1511, 1811 | Total |
| --- | --- | --- | --- |
| Heir to the Throne, Normal | 3 exits reached | 3 exits reached | 6/6 |
| Dead Water, Hard | 1 win, 2 handoffs | 1 win, 2 handoffs | 2/6 |

[Initial results](search-campaign.csv) · [Final results](search-campaign-final.csv)

Across 12 games, Solver made 2,417 decisions and recruited 222 units. The slowest ordinary step took 212 ms. No timeouts or skips occurred. The campaign script loaded mainline scenarios and characters in an isolated engine and reused the takeover decision path. Dead Water had 4 handoffs when key characters were in danger, all counted as non-wins. These tests covered neither complete campaigns nor window takeover of existing player saves.

## Interpreting and reproducing the results

- `Searches` counts steps that returned complete search plans. Forced recruits and other actions may execute directly. `Changes` counts decisions where the final action differed from the initial choice on the same candidate list.
- `MaxDepth` measures action depth within a turn. `Positions` counts expanded positions. `FocusSearches` counts evaluations of concentrated attacks on a single friendly unit. `UCTSamples` counts internal samples, which leave the game's random sequence untouched.
- `PeakMiB` measures only the CLI process's peak working set. CLI timing includes execution in Wesnoth. Desktop takeover timing ends before submission, and animations run separately.
- Tests also varied hidden enemy HP, recruit lists, gold and village ownership. Two real engine cases with shroud off and on produced consistent observations and opening recruits. The tests extracted Lua directly from the desktop executable and verified that it refused to take over an AI-controlled turn. An offscreen WinForms practice game covered both languages, startup, stopping and closing.
- Each position search starts with the currently legal candidates. The model uses marginal distributions for combat damage and retaliation. Enemy concentrated attacks assume independent hits and prune attack hexes. Multiple engagements, special abilities, fogged positions and script changes introduce approximation errors. Leader safety cannot be guaranteed.

```powershell
.\scripts\tests\test.ps1 -WithGame
.\scripts\tests\test-search.ps1
.\scripts\tests\test-search.ps1 -Binary .\release\WesnothSolver.exe
.\scripts\tests\test-vision.ps1
.\scripts\tests\test-campaign.ps1
.\scripts\tests\test-tuning.ps1
$run = "scratch/final-$(Get-Date -Format yyyyMMdd-HHmmss)"
.\scripts\benchmarks\bench-vision.ps1 -Seed 261313 -Jobs 4 -Output $run
.\scripts\benchmarks\verify-search.ps1 -Directory $run
$control = "scratch/control-$(Get-Date -Format yyyyMMdd-HHmmss)"
.\scripts\benchmarks\bench-vision.ps1 -Seed 261313 -Jobs 4 -Policy rollout -Output $control
foreach ($seed in 1213,1511,1811) {
    .\scripts\benchmarks\bench-campaign.ps1 -Scenario DW -Difficulty HARD -Seed $seed -Label reproduce
    .\scripts\benchmarks\bench-campaign.ps1 -Scenario HTTT -Difficulty NORMAL -Seed $seed -Label reproduce
}
```

## Build SHA-256 hashes

| Build | File | SHA-256 |
| --- | --- | --- |
| Parameter selection | WesDuel.exe | `77B368CA97882254490C3A1B3D3D3E4AE6D3D390D914EDC1B9488154F0F11E8F` |
| Initial campaign tests | WesnothSolver.exe | `66316AA486E290F76BD2DAC75DEAA79C22ABF464ECE6D530781978B7769C1887` |
| Final | WesDuel.exe | `74BBBE82EE7FD37CCBD488886F72F122BBD70CABAA0F1F599EF4A4433E4DDF25` |
| Final | WesnothSolver.exe | `EAFDD93F01DB97FE7E9B39B615641CD91086440868EE6CA8F2D222903CE2CB02` |
