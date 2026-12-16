# Wesnoth Solver engine protocol v1

## Packaging and selection

Create `engines/my-bot/` next to the two Solver executables. Put your Windows executable and a UTF-8 `engine.json` manifest in that folder.

```json
{"protocol":1,"name":"My Bot","version":"1.0","author":"Example","command":"my-bot.exe"}
```

The folder name is the engine ID. Use 1 to 48 ASCII letters, digits, underscores or hyphens, starting with a letter or digit. Solver reserves `classic`, `rollout` and `baseline`. The `name`, `author` and `version` fields are optional strings. The manifest can be up to 16 KiB. Set `command` to the filename of an EXE in the same folder. Omit command-line arguments and path components. The directory, manifest and executable must be free of reparse points.

An engine can supply model files in its own `models/` folder. Solver passes the selected filename to the engine. An empty string selects the engine default. The engine determines the model format and runs inference. **Install only trusted engines.** Each runs as your Windows user, and process isolation provides no security sandbox. Solver scans the list without launching any engines.

```powershell
./WesDuel.exe engines
./WesDuel.exe play --engine my-bot --model generation-001.onnx --strict-engine --map hamlets --trace
```

The CLI defaults to Classic. The optional `--model` must name a listed file. Choose either `--engine` or the legacy `--policy`. Only Classic uses the six `--weights` coefficients. For an external engine, `RESULT` also reports the selected engine, the engine that finished the game and whether Solver fell back. Use `--strict-engine` to abort a benchmark if the engine fails.

## Communication

Each takeover or test game uses one persistent process with the engine package folder as its working directory. Solver starts the process on the first decision and resets it when the scenario or side changes or the turn number decreases. An engine can keep state between decisions. Ending takeover terminates the process, so save any essential data during play.

Send one UTF-8 JSON message per line over standard input and output, without a BOM. For each request, write exactly one response line and flush it immediately. Send diagnostics to standard error. Echo the current integer `protocol` and `id` values unchanged in each response. Responses must be shorter than 65,536 characters. This complete response ends the turn.

```json
{"protocol":1,"id":1,"type":"end"}
```

In a `type=decide` request, `sequence` counts decisions from 1 within the game. The host increments `id` for each exchange. Use the latest ID for each rule query and the final action.

`budgetMs` reports the plugin time remaining when the host creates the request. Serialization, process startup, communication and rule queries all count towards the same deadline for that decision. Leave time for communication. The host allows up to 10 seconds for the first decision of the game, 5 seconds for the first decision of each subsequent turn and 1 second for each other decision.

A timeout, crash, illegal action or protocol mismatch terminates the process. By default, Solver switches to Classic for the rest of the session. With fallback disabled, Solver returns control to the player.

### Position fields

The engine sees only what the player's side can see. Coordinates start at 1. Encode a hex as `x * 1000 + y`. Only the top-level `side` field is an absolute side number. Units and villages use relative ownership, with 1 for the player's side, 2 for allies, -1 for enemies and 0 for unowned or unknown. A fogged hex with no observed unit may still be occupied.

| Field | Meaning |
| --- | --- |
| width, height, side, turn, lastTurn | Map dimensions, current side, current turn and turn limit |
| scenario, campaign, objectives, signpost, spawn | Scenario, campaign flag, original objective text, signpost and starting hex. Unknown locations use 0. |
| fog, shroud, reserveFinish | Fog of war, shroud and the player's request to finish manually |
| gold, income, villageGold, support | Current gold, base income, gold per village and village support |
| tod, nextTod, cycle | Time-of-day bonuses in percent and the forecast sequence |
| model | Optional model filename |
| tiles | Array of `[location, terrainIndex, owner, flags]` entries. Combine flag bits for village (1), castle (2), keep (4) and fog (8). Unknown hexes may be omitted. |
| units | Visible units with position `at`, relative `side`, `id`, `name`, `type`, `leader`, `hero`, `hp`, `maxHp`, `moves`, `speed`, `attacks`, `level`, `cost`, `xp`, `needed`, `alignment`, `poison`, `slow`, `heals`, `regenerates`, `skirmisher`, `statue` and `fixedName` |
| units[].moveCost, defense, resistance | Look up movement and defense by terrain index for the current observation. Defense is the chance to evade, in percent. Resistance order is blade, pierce, impact, fire, cold and arcane. Custom damage types may follow. |
| units[].reach, weapons | Reachable hexes and a list of weapons numbered from 1. Each weapon has `damage`, `count`, `kind` (damage type numbered from 0), `ranged` and `accuracy`. |
| roster | Entries contain `index`, `type`, `id`, `cost`, `hp`, `level`, `xp`, `maxXp` and `recall`. A `recall` value of -1 marks a recruit. Other values give the recall cost. Stock game lists only recruitable types. |

### Action responses

| type | Required fields and behavior |
| --- | --- |
| move | `from` and `to`. Select a friendly unit you control that can move and a reachable empty hex. |
| attack | `from`, `to`, `target` and `weapon`. Set `to` equal to `from` to attack in place. The `target` must be a visible enemy on a hex adjacent to `to`. |
| recruit / recall | Set `hire` to the roster `index` and `to` to an available connected castle hex. |
| end | End the current turn. |
| stop | Return control to the player. In the CLI, terminate the test game. |

The host checks the action again and honors the player's **Finish manually** setting. Stock game estimates the rules from local data. Wesnoth determines the actual result. Encounters during movement, combat and recruitment can all change the position. Use the next observation as the authoritative state.

### Optional rule queries

Each decision allows up to 3 batches of 1 to 32 queries each. The following exchange shows a query batch, its results and the final action.

```json
{"protocol":1,"id":7,"type":"query","queries":[{"type":"legal","hire":1,"to":1002},{"type":"path","from":1001,"to":2001}]}
{"protocol":1,"id":8,"type":"results","budgetMs":390,"results":[true,{"cost":1,"steps":[2001]}]}
{"protocol":1,"id":8,"type":"recruit","hire":1,"to":1002}
```

The engine writes the first and third lines. The host returns the second line, with results in request order.

- `legal` takes `hire` and `to` and returns a Boolean.
- `path` takes `from` and `to` and returns `cost` and `steps`, excluding the starting hex. It returns `null` if there is no path.
- `combat` takes the same fields as `attack` and returns `attacker` and `defender`. Each includes mean remaining hit points (`average`), the probabilities of being slowed (`slowed`) or poisoned (`poisoned`) and an `hp` array of `[hit points, probability]` pairs. Probabilities range from 0 to 1.

Run `./scripts/tests/test-plugins.ps1 -WithGame` to check communication and actions in an offline game. The test engine [EngineProbe.cs](../tests/EngineProbe.cs) communicates over standard input and output and has no dependency on Solver.

For a complete C++ example using these observations, see [Neural action scoring](NEURAL.md). Its versioned feature and weight formats are optional conventions for external engines. The host treats the selected model as a filename.
