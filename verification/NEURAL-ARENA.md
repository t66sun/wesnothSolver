# Neural Arena evaluation

The experimental engine uses one external CPU process per player. It ranks the actions in the v1 observation. The optional campaign and opening preferences are part of the external package. The shipped Classic engine, observation protocol and desktop settings are unchanged.

## Evaluation plan

Choose one checkpoint and its calibration before the final games. Record both SHA-256 digests before the first held-out launch. Keep the first eight head-to-head games separate from the replication. Count draws explicitly. An interrupted match, missed deadline, skipped action or engine substitution invalidates a game and must be reported separately.

| Group | Seeds | Games | Conditions |
| --- | --- | ---: | --- |
| Primary | 51001–51004 | 8 | Candidate versus Classic, both seats |
| Replication | 51005–51020 | 32 | Same frozen candidate and settings, new seeds |
| Stock control | 52001–52004 | 8 per engine | Candidate and Classic versus the default AI, both seats |
| Fixed stock control | 52011–52014 | 8 per engine | Additional default AI panel with both leaders fixed to Revenant and fog checked at prestart |
| Campaigns | 53001–53005 | 5 per scenario per engine | Dead Water on NIGHTMARE and Heir to the Throne on HARD, opening scenarios |

The head-to-head arena uses Hamlets with 60 turns, fog for both players, 100 starting gold, identical Undead rosters and Revenant leaders. The host checks both openings and rejects a visible opponent at spawn. The stock control uses the ordinary CLI with the default Undead faction on each side and lets the game pick leaders. The ordinary CLI can select different leaders for the same seed. We added the fixed stock panel after observing this on development games, before any held-out matches. The fixed panel applies the Solver configuration only to the controlled seat and verifies both leaders and vision flags at prestart. Campaign benchmarks load the installed opening scenarios into the local test harness and check scripted victory events. They do not measure completion of an entire campaign or exercise desktop clicks.

## Data separation

- Classic demonstrations were recorded in headless games. The older corpus contains 72 games against the default AI and 12 mirror games. The new mirror corpus uses 21101–21172 with Revenant, Dark Sorcerer and Bone Shooter leaders. Campaign examples use 21201–21210 and 21221–21230.
- Validation holds out whole games from 11325–11326, 11365–11372, 13111–13112, 21170–21172, 21210 and 21230 whenever the corresponding corpus is included. Both players of a game stay in the same split. Validation includes every candidate, even distant moves.
- Development games use separate seeds below 51000. Decisions on model width, checkpoint, preference weights and training settings may use these results. They do not count toward the final estimate.
- Both policies receive their own side-visible observations throughout. Opposing army values in a self-play trace are used only for training rewards after the match. The deployment build excludes sampling and trace collection.
