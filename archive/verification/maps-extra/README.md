# 原版石像场景补测

只核对 `statues` 对忠诚派的两个席位。原图有第三方，参考 AI 在这里进入混战分支。两场都由游戏判胜，种子 97241，先手 13 回合，后手 14 回合。

批测脚本默认列出了 24 个场次。取得这两场结果后即停止附加队列。已启动的 97242 两个进程也随之中止，留下的日志不完整。这里的场次均未计入 [交付版 24 场复测](../final/results.csv)。

```powershell
.\release\WesDuel.exe play --map statues --enemy Loyalists --side 1 --seed 97241 --trace
.\release\WesDuel.exe play --map statues --enemy Loyalists --side 2 --seed 97241 --trace
```
