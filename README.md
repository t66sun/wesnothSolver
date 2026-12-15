# Wesnoth Solver

**[下载最新版 Windows x64 ZIP](https://github.com/t66sun/wesnothSolver/releases/latest/download/WesnothSolver-win-x64.zip)** · [全部版本](https://github.com/t66sun/wesnothSolver/releases) · [中英快速说明](docs/QUICKSTART.txt)

解压后双击 `WesnothSolver.exe`。本地对局先点 **初始化**，就绪后再点 **接管当前方**。命令行版为 `WesDuel.exe`。下载包里的两个程序可直接运行，以下开发命令以仓库根目录为基准。

Windows x64 本地对战程序，已用 Steam 版《韦诺之战》1.18.8 测试。图形版和命令行版均可独立运行，各自包含决策程序、Lua 插件和参考对手 JonAi。需要本机安装游戏和 .NET Framework 4.8，无需安装 Python 或向游戏目录写文件。

[限时突围实测](verification/MISSIONS.md) · [跨回合搜索实测](verification/HORIZON.md) · [上一版回合搜索](verification/SEARCH.md) · [旧版小村测试](#小村-1v1-同等视野测试) · [三组对照](verification/ROLLOUT.md) · [历史对局报告](archive/verification/REPORT.md) · [逐局成绩](archive/verification/final/results.csv) · [图形版](release/WesnothSolver.exe) · [命令行版](release/WesDuel.exe)

## 算法设置

点击接管窗口或练习窗口右上角的齿轮。默认 **Wesnoth Classic** 使用原有全回合搜索和 UCT。**Rollout** 使用单步抽样，**Baseline** 使用基础评分。点“完成”保存。接管或练习期间设置锁定，下一次启动决策时应用选择。

[一致性与性能实测](verification/ENGINES.md) · [英文设置界面](docs/engine-settings-en.png)

![中文算法设置](docs/engine-settings-zh.png)

第三方引擎按[标准引擎协议 v1](docs/ENGINES.md)读取本方可见局面，可自行决定招募、移动和攻击，也可以批量查询寻路、招募合法性和战斗概率。点“打开引擎目录”，放入包含 `engine.json` 和引擎程序的子目录后刷新。模型文件由相应引擎处理。只安装可信的外部程序。外部引擎失效时默认切回 Classic，也可以关闭回退以交还控制。

命令行通过 `./release/WesDuel.exe engines` 列出引擎，`play --engine rollout` 选择算法。命令行默认值独立于桌面偏好。开发验证可运行 `./scripts/tests/test-plugins.ps1 -WithGame` 和 `./scripts/tests/test-engine-settings.ps1`。用 `./scripts/tests/test-engine-replay.ps1` 与发布版 `5e197a3` 对照相同局面，先校验固定搜索进度下的指令，再计时真实 EXE 的同一批搜索输入。

## 原版窗口接管（实验性）

1. 用平时的方式打开 Wesnoth 1.18.8，进入允许 AI 的原版对局。只保留一个可见游戏窗口。
2. 打开 [WesnothSolver.exe](release/WesnothSolver.exe)，开启 **免调试多人模式**，选择 **原版窗口**。升级后如果记住的是 **独立客户端**，先切换一次。
3. 在自己的回合关掉弹窗和聊天框，点击 **接管当前方**。无需初始化。保持游戏在前台，接管时不要同时操作。点击 **停止接管** 可随时收回控制。

Solver 会在下达指令前核对游戏侧栏的坐标。途中遇敌停下后，它会按单位 ID 确认落点，清除残留选择，再决定下一步。招募框打开时和确认前，Solver 都会复核目标格。坐标不符就取消并重试一次，招募完成后再核对新兵的阵营、兵种和落点。标准升级框连续两帧识别成功时，Solver 会接受默认的第一项并继续接管。其他提示仍需手动处理，之后可重新接管。请保留默认字体和字号。

<img src="docs/stock-zh.jpg" alt="免调试多人模式下的原版窗口入口" width="576">

原版窗口接管期间请把鼠标留在游戏内。指针在窗口外时，游戏可能忽略选中单位和定位招募格的操作。接管时 Solver 会在必要时把指针移入游戏一次。停止接管时，如果指针仍在该位置，就恢复到原位。

原版窗口通过游戏的 `:w` 命令创建随机命名的本地临时存档，读取快照后删除本次文件。使用视野遮罩和小地图核对可见单位，由 Solver 搜索下一步，再用窗口内的鼠标和键盘操作。无需开启调试、加载 Solver Lua、更改游戏文件或启动第二个客户端。两种多人模式均禁用战役作弊。原版窗口的“保留最后一步”针对估计可能击杀敌方首领的攻击。

请使用默认主题与快捷键，显示小地图单位和阵营色，启用 gzip 或未压缩存档。地图必须能在最小缩放下完整显示。已测试 1152×768 窗口、小村 1v1、简中和英文。Solver 会缩小地图，停止时若焦点已离开游戏或弹窗阻挡，可能需手动按 `0` 恢复默认缩放。首选原版时代，特殊地形、技能、模组兵种和剧情目标可能无法准确还原。请遵守房间和服务器规则。**原版窗口仅在本地离线测试，未验证官方服务器或他人的联网房间。**

**独立客户端** 保留旧入口。选中后点 **启动游戏**，在新窗口加入允许 AI 的对局。在自己的回合点 **接管当前方**，必要时在地图上按 F8。它使用独立的核心、配置和存档，目录为 `%LOCALAPPDATA%\WesnothSolver\Multiplayer118`。旧的独立客户端存档请用相同入口读取。

**English** — Enable **Multiplayer → Stock game** to control an already open vanilla game. On your turn, close dialogs, click **Take control** and keep the game in front. Solver uses temporary saves, screen checks and normal input. No debug, Solver Lua or second client is needed. Keep the default theme, fonts and shortcuts, with side-colored minimap units visible. Solver checks the selected unit and recruit hex and accepts the first option in a recognized unit advancement dialog. Handle other prompts manually. Tested offline only. **Separate client → Launch game** keeps the previous isolated profile available.

[原版窗口对阵 JonAi](verification/JONAI.md) · [三条路线的实测范围和限制](verification/STOCK.md) · `./scripts/tests/test-stock.ps1 -Selection -Recruit -Advance -Weapons -Match` 运行隔离的选中单位、招募错格、中英升级、武器选择回放和双席位接管测试。加 `-Compare` 可测试三种识别路线。独立客户端的回归测试为 `./scripts/tests/test-multiplayer.ps1`。这些测试会打开游戏窗口并使用前台焦点。

## 接管已打开的本地对局

1. 自己打开《韦诺之战》1.18.8，进入本地对局。等到要交给 Solver 的人类方行动，关掉目标说明、聊天框等弹窗，停留在地图上。
2. 先存档。打开 [WesnothSolver.exe](release/WesnothSolver.exe)，关闭 **免调试多人模式**，点击 **初始化**。Solver 会检查调试模式和本局的 Lua 入口，按需开启调试、载入脚本。看到“本地对局已就绪”后，你仍可以自己行动。重复初始化会复用已有连接。
3. 想交给 Solver 时点击 **接管当前方**，让游戏保持在前台，保留默认的 F8 快捷键。Solver 会自动读取地图、当前席位、阵营、金币和单位，调用游戏原生招募、移动和攻击接口，结束本方回合。之后只在该席位行动时继续决策。热座模式下，另一方仍由原玩家操作。
4. 点击 **停止接管** 或关闭 Solver。同一窗口、同一局可直接再点 **接管当前方**。读档、换关、关闭调试或重启 Solver 后，请重新点 **初始化**。游戏保持运行，已经交给引擎的动作可能仍会完成。若要退出调试模式，在游戏里输入 `:nodebug` 并回车。

<img src="docs/initialize-zh.png" alt="本地对局初始化完成，等待玩家接管" width="576">

| 简体中文 | English |
| --- | --- |
| ![接管当前方](docs/takeover-zh.png) | ![Playing a live turn](docs/takeover-en.png) |

**English** — Save first. With **Multiplayer** off, close dialogs in a local game and click **Initialize**. This checks debug and Lua, loads the local handler if needed and leaves you in control. On your turn, click **Take control**. Keep the map focused and F8 available. After **Release control**, you can resume in the same game. Initialize again after a reload, scenario change, restarting Solver or using `:nodebug`.

### 原版单人战役

按上面的方式进入战役关卡并启动 Solver。它会自动启用战役策略，无需选择战役或阵营。游戏中的剧情对话、奖励和分支仍由你确认。进入下一关或重新读档后，请先点 **初始化**，就绪后再点 **接管当前方**。

**可选的「战役作弊」开关**　先另存游戏。在接管前打开开关，再点 **接管当前方**。已经接管时请先停止。开关只在本次接管期间生效，结束后自动关闭。仅限本地单人战役，普通接管不会安装投点脚本，独立陪练和 CLI 也不启用它。

**中途切换模式**　在同一个 Solver 窗口点 **停止接管**，切换开关，再点 **接管当前方**。我方回合内可以直接继续。如果停止时正在等待其他阵营行动，Solver 会等到原阵营下一回合再接管，等待时不操作单位或干预投点。可以随时取消。等待超过 5 分钟会过期。若等待期间读档或换关，请取消等待，重新初始化后再接管。

在 1.18.8 的默认模式下，每次[同步行动](https://github.com/wesnoth/wesnoth/blob/1.18.8/src/synced_context.cpp#L244-L252)都可能取得新种子。可选脚本通过 [mathx.random](https://github.com/wesnoth/wesnoth/blob/1.18.8/src/scripting/lua_mathx.cpp#L32-L38) 取得当前序列，按[原版命中规则](https://github.com/wesnoth/wesnoth/blob/1.18.8/src/actions/attack.cpp#L969-L1001)跳过不利投点，让接管方命中、敌方落空，包括双方反击。规划器仍按普通概率评估风险。

默认和确定性模式已用无界面单人测试关验证。固定的 0% 和 100% 不变，不支持 `biased` 模式。剧情脚本可能改变结果。每次接管内，投点不符会重新校准，累计第 5 次交还控制，已提交的战斗仍会结算。回放可能失步，确定性模式中的后续随机事件也可能变化。

**保留最后一步**　默认关闭，独立于「战役作弊」。在接管前勾选，再点 **接管当前方**。直到关闭窗口或手动取消勾选，本次窗口中后续接管也沿用这一选择。

- 当选中的攻击有机会击杀已识别的目标、最后一名可见敌方首领或无雾无遮罩时的最后一个敌人，程序会在移动和攻击前停下，显示目标坐标。即使击杀概率很低也会保留。交还后手动攻击使用游戏原有投点。
- 到达已识别的出口、路标或结束坚守任务的最后一回合前也会交还。敌方回合的反击、盟友行动、迷雾下的隐藏目标及特殊剧情触发无法可靠预留。

**Campaign cheat** is off by default. Save separately, turn it on before takeover and click **Take control**. It favors your strikes and dodges in local single-player campaigns, including retaliation. The switch resets after each session. Fixed odds still apply. Biased RNG is unsupported. Replays may desync and later deterministic events may change.

- **征兵和召回**　每一步读取当前阵营和首领能招募的兵种，比较费用、现有部队数量及老兵等级与经验。游戏引擎会核验每次招募或召回。首选兵种受限时尝试其他选择，离开主堡后会寻找附近可用的安全主堡。
- **围攻决策**　战役中根据游戏提供的单次战斗伤害分布，估算同一目标遭受多次攻击后的剩余血量和击杀概率。每层保留最多 12 条候选攻击序列，最多看 6 次攻击，排除重复单位和落脚格。每次实际出手后读盘重算。这个局部计算为跨回合规划提供先验评分，后续攻击估计没有完整模拟升级、状态变化和脚本事件。目标超过 160 血、伤害结果超过 12 种或概率列不可用时，该目标沿用原有评分。
- **关键角色**　保护首领、英雄标记单位、匹配失败条件的角色，以及部分不可改名的剧情单位。通常只允许这些角色在原地低风险攻击。护送任务中，德法多等随行角色也可以移动后攻击挡路敌军，前提是反击和下一轮集火风险较低。敌人靠近主堡或重要角色在堡外遇险时，会尝试调普通部队掩护。
- **角色遇险**　仍会尝试掩护和撤退。即使关键角色仍面临致命威胁，Solver 也会继续接管。
- **关卡目标**　除常规对战外，支持无首领队伍、部分坚守任务和前往路标的任务。内置 8 个固定出口规则，另用中英文目标文字识别部分单一路标和生存目标。无雾无遮罩、没有可识别的敌人或目标且没有优先行动时，先等待游戏结算。3 秒内未收到终局事件才提示手动推进，等待期间不结束回合。
- **限时突围**　根据已知地形和指定角色的移动消耗估算时间余量，比较前进、绕路、撤退和护卫开路。期限临近时会接受更高风险。指定角色能直接抵达就优先前往出口。跨回合推演会核对角色、出口和剩余回合。见[《王位继承人》挑战难度首关对照](verification/MISSIONS.md)。
- **主堡防守**　《死水》首关会优先招募法术单位，安排有等级的部队回防。祭司可以在首领附近低风险移动施法，主力优先集火逼近主堡的敌军。
- **限制**　脚本可能在行动过程中改变地形、敌军或胜负条件。复杂护送、隐蔽目标、物品解谜和多阶段事件仍可能需要你接手。风险估计不能保证角色存活。接管前建议先存档。

**English** — Open a local campaign on your turn and use the same **Take control** button. Solver recruits and recalls available units, protects identified story characters, and handles some escape and survival objectives. Confirm story prompts yourself. Initialize again after loading or changing scenarios. Save before takeover, especially for scripted missions.

### 工作方式和限制

- 支持允许调试命令的本地人类回合。标准对战需要己方首领，敌方首领可在雾内，单人战役可识别无首领队伍。游戏不允许调试命令、出现多个游戏窗口或缺少本场输出日志时，程序会提示并停止接管。普通联网对局不支持此模式。
- 初始化使用游戏默认的 [冒号命令栏](https://wiki.wesnoth.org/CommandMode) 检查并按需开启调试模式、载入本地 Lua。接管只通过请求文件和 F8 唤醒已有入口。窗口版需要默认快捷键和文件日志。如果未能打开命令栏，请先关闭游戏弹窗并检查快捷键。Solver 不会启动第二个游戏、替换任何一方的控制器、读取进程内存或修改游戏安装文件。
- Lua 模式在当前用户数据目录的 `data/add-ons/WS…` 中临时放置脚本与应答文件，读取 `logs/*.out.log` 中带有本次会话标识的消息。正常断开时清理会话文件。游戏日志会保留该席位可见的棋盘、单位、任务文字和动作数据，分享日志前请先检查内容。
- 本地初始化和操作可能影响撤销和回放。读档、切换场景后需重新初始化。标准分支升级默认选择游戏给出的第一项。部分剧情选项和必须由玩家确认的对话框仍需自行处理。
- 计时从读盘开始，包含候选动作计算、EXE 选招和回传，在提交动作给引擎前结束。移动和战斗动画不计时。第 1 回合接管首步限 10 秒，此后每回合首步限 5 秒（包括中途接管的首步），其余每步限 1 秒。决策超时会丢弃本次动作并重新读盘。一次接管内累计超时 10 次，或单次耗时达到该步时限的 10 倍，才因超时交还控制。重新接管时，超时与投点不符两个计数器均归零。
- 程序使用 WinForms 和 GDI+ 自绘，标题与正文使用无衬线字体。右上角可切换 **中文 / EN**。

### 战役实测

[战役逐步记录](verification/campaign-actions.csv) 来自开发期间两次原版游戏测试。表中的位置用 `x-y` 表示，计时结束于提交动作之前。对话由测试者推进，等待对话和播放动画均不计时。

| 原版关卡 | 测试范围和结果 |
| --- | --- |
| 《死水》第一关「入侵！」 | 在 NIGHTMARE 存档副本中，旧版前四回合招募 0 个单位。改进后首回合招募 6 个、前四回合共 12 个。首领第 12 回合撤离主堡，累计招募 24 个。该次测试在第 15 回合战败。 |
| 《王位继承人》第一关「受困的精灵」 | 首回合招募 8 个单位，第 11 回合科纳德到达 (1,1)，德法多存活，游戏判定胜利。 |

上述记录采集后新增了遇险交还功能。用同一份第 15 回合危局存档复测，程序在 (16,4) 标出风险并停止，没有提交结束回合。此项验证仅说明能在该局交还控制，未验证能从该局翻盘。

### 当前默认策略 search

接管、陪练和 CLI 共用 `search`。本地对战默认双方开雾，接管遵循当前对局已有的视野设置。所有策略都按己方视野读取单位，地图遮罩下的地形不进入棋盘，村庄使用最后观察到的归属。失联的敌军只依据最后一次观测推测，无法直接作为真实攻击目标。旧的 `--vision full` 会报参数错误。

用 `./scripts/tests/test-engine.ps1` 检查两个 EXE 的决策接口。安装 Wesnoth 且本地 Git 历史包含 `e1e3081` 时，可以运行 `./scripts/tests/test-parity.ps1` 和 `./scripts/tests/test-parity.ps1 -Campaign`。这两项无窗口测试让旧版 Lua 和新版 C# 观察同一局小村，逐步比较送入搜索器的数据，仅忽略随耗时变化的预算，并检查实际动作是否在旧版候选中。`-Campaign` 使用战役规则，正式战役关卡请用下方的独立测试。

所有入口调用同一套 [C# 决策引擎](src/Decision.cs)。[棋盘和规则接口](src/Position.cs) 提供可见状态、招募合法性、路径及战斗分布。Lua 模式向游戏查询这些数据。原版窗口通过存档和画面重建棋盘，用[本地规则](gui/StockAdapter.cs)和[战斗模拟](gui/StockCombat.cs)估算。罕见地形、技能、脚本、召回和屏幕识别会造成输入差异。普通对局中途接管时，如果已知地图公开的出生主堡，Solver 会把它当作回防目标。战役沿用角色和任务规则。

- **回合规划**　C# 生成招募、召回、移动和攻击候选，在轻量棋盘上搜索多单位行动序列，限制同一单位和目标格的使用。按可用单位、威胁和预算调整束宽，上限为 160。常规和长预算决策的同回合展开上限分别为 42,000 和 90,000。实际执行第一步后重新观察，处理战斗随机性和新出现的敌军。
- **双方集火**　己方攻击读取引擎给出的伤害分布。敌方回复按可见单位的下回合可达格、武器、地形防御、抗性和昼夜估算。卷积合并连续命中，死亡概率保留在生命耗尽的格子。对同一目标，攻击者和相邻攻击位置都不能重复使用。
- **分层蒙特卡洛树搜索**　UCT 依次选择战术目标、整套行动和对手的集火目标，再抽样战斗结果。评分结合兵力差、伤亡、经济、回合数、任务进度和迷雾风险。敌方选招时倾向于降低我方得分。
- **跨回合搜索**　按单位能否互相支援划分战区。模拟双方整轮行动、昼夜、治疗、占村、收入、维护费和招募。Expectiminimax 交替选择双方的区域策略，并对抽样结果取期望。Star1 根据剩余概率的评分上下界提前结束无望的分支。
- **选择性加深**　普通交战最多推演 5 个半回合，长预算交战最多 6 个，包括我方当前行动。没有失联敌军时，先让所有入选方案算完 3 层，再逐步收窄到前 3 和前 2 个方案。可能斩杀、升级或危及重要角色的局面额外延伸 1 到 2 层。关键角色按最差 5% 结果的额外风险计分。
- **迷雾推理**　根据最近三回合最后可见的移动力和地形代价推测位置，每个敌人最多重采样 128 次。己方探明空地后立即排除相应位置。信息集蒙特卡洛树搜索（ISMCTS）最多对 12 个失联单位联合采样，比较侦察、交战和避险的收益。
- **复用**　每次选招用 Zobrist 哈希缓存至多 16,384 个完整节点。下一步只有在同回合、连续请求、实盘符合预期且候选仍合法时，才用上一次的访问次数引导新搜索。
- **限时**　强制招募、救援或唯一候选可直接执行。搜索根据可用时间和交战复杂度分配预算，时间紧张时使用最近一层完整方案。候选数据超过通信上限或缺少关键概率时保留较浅的决策。动画不计入接管思考时间。

模拟采用本步可生成的候选和敌方可达范围。临时让路后才出现的走法需要下次读盘才能发现。对方的存款和可招单位由可见信息估算，多个敌对阵营合并建模。区域策略和战斗抽样没有穷举全部走法、特殊技能和剧情事件。历史战绩使用的不同视野及算法见各自报告。

[战役与小村回归](verification/MISSIONS.md) · [跨回合搜索逐局记录](verification/HORIZON.md) · [复测及调参方法](#离线调参)

### 早期 rollout 策略

CLI 可用 `--policy rollout` 对照。以下介绍旧版评分与抽样，原有全图读取已经移除。

- 局面评分结合单位价值、剩余生命、村庄归属、我方金币和剩余回合。在有路标任务时，评分还会考虑护送进度。护送路径使用地形代价、敌方可达范围及敌方驻守主堡的位置。护卫的集结点随角色前进。
- 每次从原策略中取最多 12 个高分候选。先为每个候选抽样 16 次，再用 UCB1 把余下的模拟次数分给有潜力或尚未充分探索的选项，每步总计最多 768 次。程序只执行第一步，行动结束后重读棋盘。
- 每次模拟包含本次行动、至多一次可行的友军补击，以及根据威胁图估算的敌方下一轮反扑。抽样使用单独的伪随机数流，不消耗游戏的随机数。双方的单次战斗结果分别抽样，未建模全部相关性。敌军反扑没有逐个枚举真实走法。
- 只有一个候选、强制招募或救援时直接沿用原有选择。缺失关键概率或消息过长时回到原评分。日志中的 `rollout_inputs` 统计带有模拟数据的决策请求，不能用它推算改变了多少次选招。

[本轮无界面对照](verification/ROLLOUT.md) · [逐局数据](verification/rollout.csv)

以下为复测示例。请先构建两个 EXE，或使用本分支中的版本。战役脚本需要本地原版游戏数据。设置 `WESNOTH_EXE` 可以指定安装路径。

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

战役脚本的 `-Baseline` 保留上一版的束搜索，同时关闭蒙特卡洛评分和护送改进。`-ExpectedDamageOnly` 还会关闭概率束搜索。小村 1v1 的 `-Policy baseline` 使用对战原评分。批测请为每轮选择新输出目录。

### 历史战役束搜索实测

在 Wesnoth 1.18.8 的《死水》第一关「入侵！」中，分别测试每档难度的 6 个种子。对手是这关的亡灵阵营，由原版 AI 控制。测试在独立的本地无界面进程中进行，沿用已安装的地图、剧情事件、征兵上限和难度配置。为使用引擎的无界面入口，脚本在临时目录把这关转换为双 AI 场景。电脑控制、升级选择和随机过程可能与游戏窗口中的人类回合有差异。

| 难度 | 原策略通关 | 束搜索通关 |
| --- | ---: | ---: |
| EASY | 6/6 | 6/6 |
| NORMAL | 5/6 | 6/6 |
| HARD | 1/6 | 5/6 |
| NIGHTMARE | 0/6 | 0/6 |
| 合计 | 12/24 | 17/24 |

[逐局数据](verification/strength.csv) 中，`base` 使用 `cb9f80a` 的 Lua 候选和原有期望伤害算法，`beam` 使用 `dbe71b3` 的概率束搜索。每档种子均为 73、101、167、211、281、353。只有引擎报告第 1 方获胜且记录敌方首领死亡才计为通关。其余各局都因关键角色遇险交还控制，记为 `handoff`，后续引擎结果不计入。相同种子下观察到不同的敌军行动。样本仅覆盖一关，无法推算其他战役的胜率。

束搜索版共提交 8,925 次决策，开局首步、后续回合首步、普通步最长分别为 36、54、67 毫秒，未记录超时或跳过。以下命令可在当前源码和对应的图形版 EXE 上复测。加 `-ExpectedDamageOnly` 可关闭概率列，使用原评分方式。`-Trace` 会在结束后用最多 128 组相同候选比较两种算法的选择。原始日志位于 `scratch/strength/`，相同难度、标签和种子的复测会覆盖该份日志。

```powershell
.\scripts\benchmarks\bench-campaign.ps1 -Difficulty HARD -Seed 73 -Label beam -Trace
.\scripts\benchmarks\bench-campaign.ps1 -Difficulty HARD -Seed 73 -Label base -ExpectedDamageOnly
```

### 接管实测

在 Steam 版 1.18.8 的「破败通路」上，先打开本地对局，再启动 Solver。第 1 方亡灵军团对第 2 方保王党人（原版 AI），游戏在第 27 回合判定我方获胜。[逐步记录](verification/live-takeover.csv) 包含 21 次招募、120 次移动、62 次攻击和 26 次结束回合。229 次决策都有对应的引擎执行记录，超时和跳过均为 0。本局仅验证接管流程，对参考 AI 的独立测试见[三组对照](verification/ROLLOUT.md) · [历史对局报告](archive/verification/REPORT.md)。

| 决策 | 次数 | 最长用时 | 限时 |
| --- | ---: | ---: | ---: |
| 开局首步 | 1 | 51 ms | 10,000 ms |
| 后续回合首步 | 26 | 261 ms | 5,000 ms |
| 普通步 | 202 | 45 ms | 1,000 ms |

## 独立陪练模式

只有显式指定 `--duel` 才会打开旧的陪练配置窗口。这个入口会在启动对局后另外打开无窗口的游戏进程。

```powershell
.\release\WesnothSolver.exe --duel
```

| 简体中文 | English |
| --- | --- |
| ![中文设置](docs/gui-zh.jpg) | ![English setup](docs/gui-en.jpg) |

- 右上角的 **中文 / EN** 随时切换语言，保留本局的配置和进度。首次启动默认中文。语言和游戏路径保存在 `%LOCALAPPDATA%\WesnothSolver\settings.txt`。
- 点击左下角的状态文字可选择游戏安装目录里的 `wesnoth.exe`。地图来自本机游戏数据，八个场景选项中，蛇怪之穴的两个版本使用同一张地形图。
- 通过地图下方的左右箭头切换场景，选择双方阵营、JonAi 或原版 AI、先后手。默认设置与 CLI 一致，种子为 1，回合上限为 60。可用 Tab 移动焦点，上下键切换选项，F4 展开菜单。
- 点击 **开始对局** 后，蓝色代表我方，红色代表敌方，菱形标记首领。地图与部队、村庄、金币数据来自我方最近一次决策前的可见局面。敌方行动期间和终局可能仍显示上一个快照，胜负以引擎判定为准。[查看对局截图](docs/match-zh.jpg)
- 点击 **停止对局** 或关闭窗口会终止本局启动的游戏进程并清理临时文件。结束后可以返回设置再开一局。

**English** — To run separate practice matches, start `WesnothSolver.exe --duel` and choose **EN** in the title bar. Click the bottom-left status to locate `wesnoth.exe` if needed. Select a scenario, factions, opponent and turn order, then choose **Start match**. The map shows units visible to your side at the latest decision. **Stop match** ends the local game.

### 小村 1v1 同等视野测试

2026-12-13，Wesnoth 1.18.8 无界面运行，当时的 Solver 使用 `rollout` 策略，回合上限 60。每组用保王党人、精灵、北方民族、亡灵、龙族各打两场。双方使用相同阵营，Solver 先后手各一次。对应种子为 261213 至 261217。

| 对手 | 战争迷雾 | 先手胜场 | 后手胜场 | 总计 | 胜率 |
| --- | --- | ---: | ---: | --- | ---: |
| 交付包参考 AI | 双方开启 | 4/5 | 5/5 | 9 胜 1 负 | 90% |
| 原版 RCA | 双方关闭 | 5/5 | 5/5 | 10 胜 0 负 | 100% |

参考 AI 按己方视野读取单位。该组 10 场 Solver 首次决策时均看不到敌军。根据 [Wesnoth 的 SideWML 文档](https://wiki.wesnoth.org/SideWML)，原版 AI 忽略战争迷雾，所以对阵 RCA 时双方都关闭迷雾。两组都关闭地图遮罩。Solver 在两组都按己方可见性读取单位，雾内村庄使用上次观察到的归属，未见敌方首领时用地图上的城堡估计方向。

共 3,274 次决策，开局首步、后续回合首步和普通步的最大用时依次为 76、72、79 毫秒。没有超时、回退或跳过。唯一一负发生在龙族先手第 23 回合。每组只有 10 局，两个对手的迷雾条件不同。此前 11/12 使用全图信息和自动选阵营，不能据此单独推算视野带来的收益。

[逐局数据](verification/vision.csv) · [开局和判胜日志摘录](verification/vision-evidence.txt) · [上轮测试](verification/ROLLOUT.md)

复跑需要 PowerShell 7。每次运行使用新的输出目录，脚本在结束时自动校验结果。保留原 EXE 和输出目录即可再次核对日志。

```powershell
$run = "scratch/vision-$(Get-Date -Format yyyyMMdd-HHmmss)"
.\scripts\benchmarks\bench-vision.ps1 -Jobs 2 -Output $run
.\scripts\benchmarks\verify-vision.ps1 -Directory $run
```

## 命令行版

在本目录打开 PowerShell，运行一场 1 对 1 对局。

```powershell
.\release\WesDuel.exe play
```

默认在自由之地先手对战 JonAi，敌方为保王党人（Loyalists）。下例将我方放在第 2 席，显示每一步。

```powershell
.\release\WesDuel.exe play --map ruined --side 2 --enemy Rebels --seed 42 --trace
```

若游戏不在程序自动查找的路径，可用 `--wesnoth` 指定文件，也可以设置当前 PowerShell 会话的环境变量。

```powershell
$env:WESNOTH_EXE = 'D:\SteamLibrary\steamapps\common\wesnoth\wesnoth.exe'
.\release\WesDuel.exe play --map basilisk --enemy Knalgan --faction Undead
```

程序启动一个无窗口的本地游戏进程。它不能接管已打开的对局，也不连接联机服务器。每局在系统临时目录单独解包，结束时清理。用 Ctrl+C 中止当前对局。

## 参数

| 参数 | 含义 |
| --- | --- |
| `--map` | `freelands`、`ruined`、`basilisk`、`statues`、`weldyn`、`hamlets`、`sullas`、`den` |
| `--side` | 我方席位 1 或 2，默认 1 |
| `--enemy` | 对手阵营，默认 `Loyalists` |
| `--faction` | 我方阵营，默认 `auto`。对 `Rebels` 选 `Drakes`，其余选 `Undead` |
| `--opponent` | `JonAi` 对交付包中的参考 AI，`default` 对游戏自带 RCA。旧参数 `teacher` 仍可用，结果行保留 `opponent=teacher` |
| `--vision` | `fog` 默认双方开雾，`open` 双方关雾。两种模式都按己方视野读取单位，独立对局要求双方关闭地图遮罩 |
| `--policy` | `search` 默认进行回合搜索和 UCT，`rollout` 使用单步抽样，`baseline` 使用早期对战评分 |
| `--weights` | `search` 的六个权重，逗号分隔，详见下方离线调参 |
| `--capture` | 每回合最多输出两组己方视野内的数字局面供离线训练，`--quiet` 会关闭输出 |
| `--turns` | 回合上限，默认 60。到上限时按引擎判定和棋 |
| `--seed` | 传给引擎的随机种子，默认 1。同一种子仍可能得到不同的首领、战斗结果和行动序列 |
| `--trace` | 输出加载记录、每步用时、坐标和攻击结果 |
| `--quiet` | 正常情况仅输出一行 `RESULT` |
| `--help` | 列出用法，例如 `.\release\WesDuel.exe --help` |

双方阵营支持 `Undead`、`Loyalists`、`Rebels`、`Northerners`、`Drakes`、`Knalgan`。采用游戏默认时代和地图开局设置。

原版蛇怪洞穴有一个只放置石像的隐藏第 3 方。交付包按阵营数选择算法，原图会触发混战分支。`statues` 保留原图原场景。`basilisk` 使用原图的地形、昼夜和后手初始村庄，去掉石像及第 3 方，使参考 AI 进入 `duel` 分支。`ruined` 直接运行原版 Ruined Passage。

## 命令行和独立陪练模式的运行方式

- EXE 通过 `--multiplayer` 和 `--ai-config` 启动引擎。Lua 发送可见棋盘。EXE 按需批量查询规则，最后返回动作和坐标。每批带步骤和批次序号，应答只作为数据解析。
- 独立陪练和 CLI 默认双方开启战争迷雾。`--vision open` 在创建独立对局时对双方关闭迷雾，无法用来更改已打开的游戏。程序没有改写金钱、生命值、战斗结果、敌方代码或胜负判定。
- Lua 调用原生寻路、战斗模拟和动作检查。EXE 评估集火、夺村、治疗、掩护和首领风险，用六个相邻格的位掩码排除重复的攻击者或站位。游戏确认动作合法后执行，下一步重新读盘。
- 每次候选动作的评估与执行合并计时。招募、移动、移动后攻击、结束回合各计一次。首步限 10 秒，之后每回合第一步 5 秒，其他步 1 秒。游戏加载、敌方思考不计入我方步时。普通步为通信、执行和系统调度预留时间，在剩余预算内搜索，常规交战给 EXE 最多 460 毫秒，涉及关键单位安全时最多 680 毫秒。回合首步的搜索预算可放宽至 3 秒，开局首步至 6.5 秒。超时丢弃动作。外层计时器在动作卡死时中止该局，记为错误。Windows 调度无法提供硬实时保证。
- 制胜攻击可能令引擎在 Lua 回调返回前直接结束，此时使用 EXE 收到动作开始和胜负消息之间的时间，日志标记为 `terminal`。

## 看懂结果

`RESULT win`、`loss`、`draw` 表示引擎判定的胜、负、和。正常完成退出码为 0。参数、引擎、对手身份校验或限时异常返回 2。对战参考 AI 时必须同时看到配置加载成功以及 `arena_bot` 动作实际执行的记录。

| 字段 | 含义 |
| --- | --- |
| `turn`、`steps` | 引擎结束回合编号和我方决策次数。到达回合上限时，结束编号可能是上限加 1 |
| `first_ms`、`turn_ms`、`step_ms` | 对局首步、后续回合首步、普通步各自的最大用时 |
| `over`、`fallback`、`skipped` | 超时、旧版 Lua 回退（保留字段，现为 0）、未产生状态变化的执行次数 |
| `wall_s`、`elapsed_ms` | 游戏进程持续秒数、我方步时总和（毫秒） |
| `cli_cpu_ms`、`cli_peak_mb` | EXE 的 CPU 时间和进程峰值工作集（MiB） |
| `game_peak_mb` | 每回合读取的游戏进程峰值工作集最大值（MiB），包括双方 Lua 和引擎，可能漏掉最后一次采样后的峰值 |
| `policy`、`weights` | 实际搜索策略及权重。`none` 表示该策略不用这组参数 |
| `teacher_actions` | 引擎记录的参考 AI 动作次数 |

## 离线调参

推荐先采集局面并用轻量模拟器做 CMA-ES 搜索。可选的 `compare-horizon.ps1` 在相同候选列表上比较有无跨回合棋盘的选招差异。每个局面固定一组候选，局部线性近似六个权重对评分的影响，在相同的抽样未来中比较候选。最后用另外的种子在游戏引擎里验证两个参数组，各跑 12 局。离线训练分数仅用于筛选。本轮保留原默认值，详见[参数对照](verification/HORIZON.md)。

```powershell
$tag = Get-Date -Format yyyyMMdd-HHmmss
.\scripts\tuning\collect-positions.ps1 -Jobs 2 -Output "scratch/frames-$tag"
.\scripts\tuning\compare-horizon.ps1 -Directory "scratch/frames-$tag" -Output "scratch/choices-$tag.csv"
.\scripts\tuning\replay-tune.ps1 -Directory "scratch/frames-$tag" -Output "scratch/fit-$tag" -Generations 200 -Population 14
.\scripts\tuning\compare-profiles.ps1 -Jobs 2 -Weights (Get-Content "scratch/fit-$tag/weights.txt") -Output "scratch/compare-$tag"
```

也可以直接在引擎中训练。

`tune.ps1` 在独立的无界面对局上运行 CMA-ES，使用完整协方差矩阵，训练代码不打包进游戏进程。六个权重依次影响敌方损失、村庄收益、我方损失、原始动作分、路线进度和雾区风险。每项允许 0.4 到 2.4。普通对战默认使用[已测试的六项系数](verification/duel-weights.txt)，战役保留六项均为 1 的配置。CLI 可用 `--weights 1,1,1,1,1,1` 复测原始权重。每代候选在相同场景交换先后手，以胜负为主，兼顾获胜速度和落败前坚持的回合数。训练后另换种子对照全 1 权重和最后一代中心。

以下命令生成独立目录。调参结果只会写入目录，加载时显式指定 `--weights`。训练时的随机首领及战斗结果会影响成绩。

```powershell
$dir = "scratch/cma-$(Get-Date -Format yyyyMMdd-HHmmss)"
.\scripts\tuning\tune.ps1 -Jobs 2 -Generations 2 -Population 6 -Output $dir
$weights = Get-Content "$dir/weights.txt"
.\release\WesDuel.exe play --map hamlets --faction Rebels --enemy Rebels --weights $weights --trace
$panel = "scratch/check-$(Get-Date -Format yyyyMMdd-HHmmss)"
.\scripts\benchmarks\bench-vision.ps1 -Jobs 2 -Weights $weights -Output $panel
.\scripts\benchmarks\verify-horizon.ps1 -Directory $panel
```

`SEARCH` 中的 `depth` 是同一回合内的行动数，`plies` 是跨回合完整搜索层数。`turns`、`nodes`、`hits`、`cuts`、`extensions` 记录模拟的单方行动轮数、展开的节点、缓存命中、剪枝和战术延伸次数，包含耗尽预算前做过的部分计算。`ismcts` 记录迷雾推演次数，`reused` 记录上一步引导新搜索的次数。只在完成搜索选招时写入这行。

## 目录与发布

| 目录 | 用途 |
| --- | --- |
| [release/](release/) | 当前图形版、命令行版和构建校验文件 |
| [scripts/](scripts/) | 构建和发布入口，测试、基准对局、调参工具分别在 `tests/`、`benchmarks/`、`tuning/` |
| [src/](src/) · [gui/](gui/) · [tests/](tests/) | 决策引擎、桌面接管及测试源文件 |
| [delivery/](delivery/) | 构建依赖的参考 AI |
| [verification/](verification/) · [archive/](archive/) | 对照报告及历史脚本、早期对局证据 |

使用 PowerShell 7.2 或更高版本。构建脚本核对源码和两份 EXE 的 SHA-256，输入变化或文件缺失时重新编译。发布脚本只打包两个 EXE 和 `QUICKSTART.txt`。不带参数时执行本地验证并清理临时包。

```powershell
.\scripts\build.ps1 -IfNeeded
.\scripts\publish.ps1
```

程序更新推送到 `main` 后，[工作流](.github/workflows/release.yml) 自动测试并创建 GitHub Release。分支需要提前发版时，先提交并推送已验证的构建，再运行 `.\scripts\publish.ps1 -Publish`。同一提交复用同一标签。下载地址保持不变，历史版本保留在 GitHub。

## 构建和验证

```powershell
.\scripts\tests\test-horizon.ps1
.\scripts\tests\test-search.ps1
.\scripts\tests\test-search.ps1 -Binary .\release\WesnothSolver.exe
.\scripts\tests\test-vision.ps1
.\scripts\tests\test-tuning.ps1
```

构建图形版后，可在单独的测试对局中验证实际接管。测试会推进对局，需先进入本地人类对电脑的测试局并关闭目标提示。请使用测试专用的游戏窗口。此测试检查同一个游戏进程中的跨回合操作、切换语言和停止接管。

```powershell
.\scripts\build.ps1 -Gui
.\scripts\tests\test-live.ps1 -GameId (Get-Process -Name wesnoth).Id
```

用单人战役测试存档分别加上 `-Reconnect SameTurn`、`-Reconnect DuringWait` 或 `-Reconnect AfterWait`，可验证同回合反复切换、对方行动时重连、轮回我方后再重连。每次测试前重新载入存档，确保有足够的可执行动作。`./scripts/tests/test-fortune-live.ps1` 还会无界面检查切换前后的攻击、反击和取消重连。

战役回归测试在独立的引擎进程中运行，覆盖 11 部战役的代表性兵种组合、召回、角色保护、主堡防守、路标和坚守目标。测试使用同一张地图逐项验证，不代表完整通关。游戏路径也可通过 `WESNOTH_EXE` 指定。

```powershell
.\scripts\tests\test-campaign.ps1 -Game 'D:\SteamLibrary\steamapps\common\wesnoth\wesnoth.exe'
```

以下为独立陪练模式的实机测试。默认用三回合的短局验证对战和清理流程，`-Full` 使用正常的 60 回合上限。测试会把窗口截图放进 `scratch/`，使用独立的临时偏好设置。

```powershell
.\scripts\tests\test-gui.ps1
.\scripts\tests\test-gui.ps1 -Full
```

以下为 CLI 构建和历史对局验证。构建使用 Windows 自带的 .NET Framework x64 C# 编译器，测试脚本使用 PowerShell 7。构建时对照原交付说明校验 `delivery/search_teacher_20261107/selected_teacher.zip` 的 SHA-256。

```powershell
.\scripts\tests\test.ps1
.\scripts\tests\test.ps1 -WithGame
.\archive\scripts\verify.ps1
```

`verify.ps1` 对照二进制哈希、原始日志和汇总表检查每局及每步。默认面板从 Git 提交 `59dd259` 流式读取原 CLI 以校验哈希，需保留相应 Git 历史。指定新面板目录时校验当前的 `release/WesDuel.exe`。重新生成的二进制可能有不同的哈希。

```powershell
.\scripts\build.ps1
.\archive\scripts\bench.ps1 -Jobs 1 -Output verification/run-new
.\archive\scripts\verify.ps1 -Directory verification/run-new
```

默认批测用两张地图、六个敌方阵营和两个席位共 24 局。输出目录应使用新名称。默认一次开一局，增加 `-Jobs` 会同时运行多个游戏进程，每局都需要独立的 CPU 和内存。
