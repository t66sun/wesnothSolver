# Wesnoth Solver

Windows x64 本地对战程序，已用 Steam 版《韦诺之战》1.18.8 测试。图形版和命令行版均可独立运行，各自包含决策程序、Lua 插件和参考 AI。需要本机安装游戏和 .NET Framework 4.8，无需安装 Python 或向游戏目录写文件。

[对局报告](verification/REPORT.md) · [逐局成绩](verification/final/results.csv) · [图形版](WesnothSolver.exe) · [命令行版](WesDuel.exe)

## 图形版

双击 [WesnothSolver.exe](WesnothSolver.exe) 即可打开设置窗口。程序使用 WinForms 和 GDI+ 自绘，标题和正文分别使用 Segoe UI 和 Microsoft YaHei UI 无衬线字体。

| 简体中文 | English |
| --- | --- |
| ![中文设置](docs/gui-zh.jpg) | ![English setup](docs/gui-en.jpg) |

- 右上角的 **中文 / EN** 随时切换语言，保留本局的配置和进度。首次启动默认中文。语言和游戏路径保存在 `%LOCALAPPDATA%\WesnothSolver\settings.txt`。
- 点击左下角的状态文字可选择游戏安装目录里的 `wesnoth.exe`。地图来自本机游戏数据，八个场景选项中，蛇怪之穴的两个版本使用同一张地形图。
- 通过地图下方的左右箭头切换场景，选择双方阵营、参考 AI 或原版 AI、先后手。默认设置与 CLI 一致，种子为 1，回合上限为 60。可用 Tab 移动焦点，上下键切换选项，F4 展开菜单。
- 点击 **开始对局** 后，蓝色代表我方，红色代表敌方，菱形标记首领。地图与部队、村庄、金币数据来自我方最近一次决策前的全图快照。敌方行动期间和终局可能仍显示上一个快照，胜负以引擎判定为准。[查看对局截图](docs/match-zh.jpg)
- 点击 **停止对局** 或关闭窗口会终止本局启动的游戏进程并清理临时文件。结束后可以返回设置再开一局。

**English** — Open [WesnothSolver.exe](WesnothSolver.exe) and choose **EN** in the title bar. Click the bottom-left status to locate `wesnoth.exe` if needed. Select a scenario, factions, opponent and turn order, then choose **Start match**. The map shows the full board before your solver’s latest decision. **Stop match** ends the local game.

## 命令行版

在本目录打开 PowerShell，运行一场 1 对 1 对局。

```powershell
.\WesDuel.exe play
```

默认在自由之地先手对战参考 AI，敌方为保王党人（Loyalists）。下例将我方放在第 2 席，显示每一步。

```powershell
.\WesDuel.exe play --map ruined --side 2 --enemy Rebels --seed 42 --trace
```

若游戏不在程序自动查找的路径，可用 `--wesnoth` 指定文件，也可以设置当前 PowerShell 会话的环境变量。

```powershell
$env:WESNOTH_EXE = 'D:\SteamLibrary\steamapps\common\wesnoth\wesnoth.exe'
.\WesDuel.exe play --map basilisk --enemy Knalgan --faction Undead
```

程序启动一个无窗口的本地游戏进程。它不能接管已打开的对局，也不连接联机服务器。每局在系统临时目录单独解包，结束时清理。用 Ctrl+C 中止当前对局。

## 参数

| 参数 | 含义 |
| --- | --- |
| `--map` | `freelands`、`ruined`、`basilisk`、`statues`、`weldyn`、`hamlets`、`sullas`、`den` |
| `--side` | 我方席位 1 或 2，默认 1 |
| `--enemy` | 对手阵营，默认 `Loyalists` |
| `--faction` | 我方阵营，默认 `auto`。对 `Rebels` 选 `Drakes`，其余选 `Undead` |
| `--opponent` | `teacher` 对交付包中的 AI，`default` 对游戏自带 RCA |
| `--turns` | 回合上限，默认 60。到上限时按引擎判定和棋 |
| `--seed` | 传给引擎的随机种子，默认 1。同一种子仍可能得到不同的首领、战斗结果和行动序列 |
| `--trace` | 输出加载记录、每步用时、坐标和攻击结果 |
| `--quiet` | 正常情况仅输出一行 `RESULT` |
| `--help` | 列出用法，例如 `.\WesDuel.exe --help` |

双方阵营支持 `Undead`、`Loyalists`、`Rebels`、`Northerners`、`Drakes`、`Knalgan`。采用游戏默认时代和地图开局设置。

原版蛇怪洞穴有一个只放置石像的隐藏第 3 方。交付包按阵营数选择算法，原图会触发混战分支。`statues` 保留原图原场景。`basilisk` 使用原图的地形、昼夜和后手初始村庄，去掉石像及第 3 方，使参考 AI 进入 `duel` 分支。`ruined` 直接运行原版 Ruined Passage。

## 运行方式与信息范围

- EXE 通过 `--multiplayer` 和双方的 `--ai-config` 启动引擎。引擎中的 Lua 插件用标准输出发送候选动作，EXE 计算并返回带序号的动作编号。插件只读取本场临时目录里的数字响应。
- 我方读取完整棋盘，包括雾区内的单位和村庄归属。参考 AI 按照它自己的可见性逻辑决策。这一信息优势影响胜率。程序没有改写金钱、生命值、战斗结果、敌方代码或胜负判定。
- Lua 调用原生寻路和战斗模拟，评估集火、夺村、治疗、掩护和首领风险。EXE 用六个相邻格的位掩码计算后续可投入的攻击，排除重复的攻击者或站位。引擎确认动作合法后执行，下一步重新读盘。
- 每次候选动作的评估与执行合并计时。招募、移动、移动后攻击、结束回合各计一次。首步限 10 秒，之后每回合第一步 5 秒，其他步 1 秒。游戏加载、敌方思考不计入我方步时。Lua 通常在 630 毫秒前停止扩展，等 EXE 最多 180 毫秒，留出执行时间。超时未收回复则选当前最高本地评分。外层计时器在动作卡死时中止该局，记为错误。Windows 调度无法提供硬实时保证。
- 制胜攻击可能令引擎在 Lua 回调返回前直接结束，此时使用 EXE 收到动作开始和胜负消息之间的时间，日志标记为 `terminal`。

## 看懂结果

`RESULT win`、`loss`、`draw` 表示引擎判定的胜、负、和。正常完成退出码为 0。参数、引擎、对手身份校验或限时异常返回 2。对战参考 AI 时必须同时看到配置加载成功以及 `arena_bot` 动作实际执行的记录。

| 字段 | 含义 |
| --- | --- |
| `turn`、`steps` | 引擎结束回合编号和我方决策次数。到达回合上限时，结束编号可能是上限加 1 |
| `first_ms`、`turn_ms`、`step_ms` | 对局首步、后续回合首步、普通步各自的最大用时 |
| `over`、`fallback`、`skipped` | 超时、本地回退、未产生状态变化的执行次数 |
| `wall_s`、`elapsed_ms` | 游戏进程持续秒数、我方步时总和（毫秒） |
| `cli_cpu_ms`、`cli_peak_mb` | EXE 的 CPU 时间和进程峰值工作集（MiB） |
| `game_peak_mb` | 每回合读取的游戏进程峰值工作集最大值（MiB），包括双方 Lua 和引擎，可能漏掉最后一次采样后的峰值 |
| `teacher_actions` | 引擎记录的参考 AI 动作次数 |

## 构建和验证

图形版的构建与实机测试命令如下。测试需要安装游戏，默认用三回合的短局验证对战和清理流程，`-Full` 使用正常的 60 回合上限。测试会把窗口截图放进 `scratch/`，使用独立的临时偏好设置。

```powershell
.\build.ps1 -Gui
.\test-gui.ps1
.\test-gui.ps1 -Full
```

以下为 CLI 构建和历史对局验证。构建使用 Windows 自带的 .NET Framework x64 C# 编译器，测试脚本使用 PowerShell 7。构建时对照原交付说明校验 `delivery/search_teacher_20261107/selected_teacher.zip` 的 SHA-256。

```powershell
.\test.ps1
.\test.ps1 -WithGame
.\verify.ps1
```

`verify.ps1` 对照二进制哈希、原始日志和汇总表检查每局及每步。先核验随附版本，再按需重编译。重新生成的二进制可能有不同的哈希。

```powershell
.\build.ps1
.\bench.ps1 -Jobs 1 -Output verification/new-run
.\verify.ps1 -Directory verification/new-run
```

默认批测用两张地图、六个敌方阵营和两个席位共 24 局。输出目录应使用新名称。默认一次开一局，增加 `-Jobs` 会同时运行多个游戏进程，每局都需要独立的 CPU 和内存。
