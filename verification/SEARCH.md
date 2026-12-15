# 己方视野与回合搜索验证

2026-12-13 在本机 Wesnoth 1.18.8 x64 上无界面运行。这里分开记录训练、选参数和最终验证。训练局、短局和历史版本都不计入最终战绩。

## 最终版小村 1v1

种子 261313 至 261317 在确定权重后首次使用。五种镜像阵营依次为保王党人、精灵、北方民族、亡灵、龙族。每个对手各 10 场，每个阵营均交换先后手，60 回合封顶。Solver 使用默认 `search`，没有传入权重覆盖参数。

| 对手 | 视野 | 先手 | 后手 | 合计 |
| --- | --- | --- | --- | --- |
| 交付包参考 AI | 双方开雾 | 4 胜 1 和 | 3 胜 2 负 | 7 胜 2 负 1 和 |
| 原版 RCA | 双方关雾 | 5 胜 | 5 胜 | 10 胜 |

2,990 次决策中 2,205 次返回完整回合搜索结果，818 次改变先验选招。共展开 2,597,473 个局面，评估敌方集火 1,012,562 次，完成 9,381,282 次 UCT 抽样。单次最高搜索到本方 14 个行动。开局首步、其余回合首步、普通步最大耗时分别为 35、86、97 毫秒，2,572 个普通步的中位用时 20 毫秒，P95 为 37 毫秒，CLI 峰值工作集最高 46.1 MiB。超时、回退和跳步均为 0。

参考 AI 组中，北方民族后手和亡灵后手分别于第 30、18 回合落败。北方民族先手在 60 回合上限后和棋，日志结束编号为 61。该局首领在第 22 回合离开主堡后未再招募，第 50 回合持有 168 金，说明撤退后的经济恢复仍有问题。

**同一构建下的单步对照**　使用完全相同的种子、对手、阵营和席位再跑 `--policy rollout`，对参考 AI 为 5 胜 4 负 1 和，对原版 AI 为 10 胜。两种策略都用新版可见性过滤和失联记忆。对照组 3,465 次决策，普通步最长 48 毫秒，零超时、零本地回退、零跳步。[单步对照逐局记录](search-control.csv)。这套对照同时改变了搜索方式、候选范围和评分权重。

[逐局统计](search-final.csv) · [双方视野、开局和引擎判胜摘录](search-evidence.txt)

参考 AI 组双方开雾，Solver 的 10 次首次决策均未见敌方单位。根据 [Wesnoth SideWML](https://wiki.wesnoth.org/SideWML)，自带 AI 忽略战争迷雾。因此原版 RCA 组双方关闭迷雾。两组均关闭地图遮罩，Solver 按本方视野筛选单位。两组之间的胜率差不能单独归因于对手实力。

## 调参及候选筛选

1. 在 24 场训练中运行两代 CMA-ES，每代六个向量，每个向量打两场换先后手的镜像局。第一代小村保王党人，第二代破败通路精灵。对手为原版 RCA，双方关雾。胜、负分别给正、负分，绝对值为 1 减去 0.002 乘以回合数，和棋得 0。优化器只使用终局结果和回合数。
2. 用 81391、81392 两个新种子在破败通路和自由之地交叉检验。全 1 权重 2 胜 2 负，第二代中心 4 胜 0 负。[训练和留出记录](cma-games.csv) · [每代中心](cma-centers.csv)
3. 用 261213 至 261217 和相同镜像阵营进行两轮小村选参。全 1 权重对参考 AI 6/10、对原版 AI 10/10。[逐局记录](search-neutral.csv)。第二代中心对参考 AI 9/10、对原版 AI 9/10。[逐局记录](search-cma.csv)。这两轮各自记录了 3,551 和 2,879 次决策，均零超时、零本地回退、零跳步。
4. 普通对战默认采用[第二代中心](duel-weights.txt)，战役权重维持全 1。普通对战可用 `--weights 1,1,1,1,1,1` 重新对照。早期 `rollout` 版本的小村 9/10 和 10/10 见[原记录](vision.csv)。同一种子仍可能产生不同首领和战斗过程。这些样本不足以证明稳定优于旧版，也不能判断某个模块的独立收益。

## 两部原版战役的第一关

| 场景 | 首批 301、607、911 | 最终版 1213、1511、1811 | 合计 |
| --- | --- | --- | --- |
| 《王位继承人》普通 | 3 次到达出口 | 3 次到达出口 | 6/6 |
| 《死水》困难 | 1 胜，2 次交还 | 1 胜，2 次交还 | 2/6 |

[首批结果](search-campaign.csv) · [最终版结果](search-campaign-final.csv)。12 局共 2,417 次决策、222 次招募，普通步最长 212 毫秒，未超时或跳步。战役脚本在独立引擎内载入原版关卡和角色，复用接管决策路径。《死水》4 次因关键角色遇险交还控制，按未通关计。未验证整部战役或玩家现有存档的窗口接管。

## 读表与复测

- `Searches` 统计返回了完整搜索方案的步数，强制招募等步骤可以直接执行。`Changes` 统计相对同一步候选列表的先验选择发生变化的次数。
- `MaxDepth` 是同一回合内搜索到的行动层数。`Positions` 为展开数，`FocusSearches` 为评估单个友军受到集火的次数。`UCTSamples` 是程序内抽样次数，不消耗游戏随机数。
- `PeakMiB` 只计算 CLI 进程的峰值工作集。CLI 计时含引擎执行，图形接管在提交动作前计时，动画单独播放。
- 测试还覆盖了隐藏对方单位血量、招募表、金钱及村庄归属的变化。两组真实引擎用例分别关闭和开启地图遮罩，观测与首步招募保持一致。测试从桌面 EXE 中直接提取 Lua，并验证它会拒绝接管 AI 控制的回合。离屏 WinForms 陪练短局覆盖双语、开始、停止和关闭流程。
- 局面模拟用当前合法候选作为每次搜索的起点。战斗伤害与反击使用边际分布，敌方集火假设单次命中独立并对攻击格做剪枝。多处交火、特殊技能、雾内位置和脚本变化仍有近似误差。首领安全没有绝对保证。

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

## 构建 SHA-256

| 构建 | 文件 | SHA-256 |
| --- | --- | --- |
| 选参 | WesDuel.exe | `77B368CA97882254490C3A1B3D3D3E4AE6D3D390D914EDC1B9488154F0F11E8F` |
| 首批战役 | WesnothSolver.exe | `66316AA486E290F76BD2DAC75DEAA79C22ABF464ECE6D530781978B7769C1887` |
| 最终版 | WesDuel.exe | `74BBBE82EE7FD37CCBD488886F72F122BBD70CABAA0F1F599EF4A4433E4DDF25` |
| 最终版 | WesnothSolver.exe | `EAFDD93F01DB97FE7E9B39B615641CD91086440868EE6CA8F2D222903CE2CB02` |
