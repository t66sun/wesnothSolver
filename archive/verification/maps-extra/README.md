# Additional tests on the original Caves of the Basilisk scenario

We tested both seats against Loyalists on `statues`. The map has a third side, so the reference AI uses its free-for-all strategy. Wesnoth declared both games wins with seed 97241. The first seat won in 13 turns and the second in 14.

The batch script listed 24 games by default. We stopped the extra queue after those two results. This interrupted both processes already running with seed 97242, leaving incomplete logs. All games here are excluded from the [24-game release retest](../final/results.csv).

```powershell
.\release\WesDuel.exe play --map statues --enemy Loyalists --side 1 --seed 97241 --trace
.\release\WesDuel.exe play --map statues --enemy Loyalists --side 2 --seed 97241 --trace
```
