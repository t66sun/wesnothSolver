# Wesnoth Solver 引擎协议 v1

## 打包与选择

在两个 EXE 所在目录下建立 `engines/my-bot/`，放入自己的 Windows 程序和 UTF-8 编码的 `engine.json`。

```json
{"protocol":1,"name":"My Bot","version":"1.0","author":"Example","command":"my-bot.exe"}
```

文件夹名是引擎 ID，允许 1 至 48 个 ASCII 字母、数字、下划线和连字符，首字符须为字母或数字。保留 `classic`、`rollout`、`baseline`。名称、作者和版本为可选字符串。清单上限 16 KiB，command 必须是本目录中的 EXE 文件名。禁止命令行参数和路径跳转。目录、清单和程序不使用重解析点。

引擎可在自己的 `models/` 目录下提供模型文件。Solver 传递选择的文件名，模型格式及推理由引擎决定。空字符串表示引擎默认值。仅安装可信程序。外部进程以当前用户身份运行，进程隔离不提供安全沙箱。扫描列表时不会启动程序。

```powershell
./WesDuel.exe engines
./WesDuel.exe play --engine my-bot --model generation-001.onnx --strict-engine --map hamlets --trace
```

命令行默认使用 Classic。可选的 `--model` 只接受列出的文件名。`--engine` 和旧 `--policy` 互斥。六个 `--weights` 系数只用于 Classic。使用外部引擎时，RESULT 额外给出所选引擎、最终实际引擎和是否回退。正式评测可加 `--strict-engine`，让异常中止测试。

## 通信

每次接管或测试对局使用一个常驻进程，工作目录为引擎包目录。程序在第一次决策启动，场景或阵营改变、回合倒退时重置。停止接管会终止进程。引擎可在各步之间保留自己的记忆。不要依赖退出时保存数据。

标准输入和标准输出各用一行 UTF-8 JSON 表示一条消息，不加 BOM。收到请求后输出一行并立即刷新，诊断写入标准错误。每次答复都要原样返回当前整数 `protocol` 和 `id`。只接受一条答复，长度须小于 65,536 个字符。以下是一个结束回合的完整答复。

```json
{"protocol":1,"id":1,"type":"end"}
```

宿主发出 `type=decide` 时，`sequence` 为本局决策序号，从 1 开始。`id` 在每次交换时递增，规则查询和最终动作使用各自最新的 ID。`budgetMs` 是生成该请求时剩余的插件预算，含序列化、进程启动、通信和规则查询。每一步共用同一截止时间，请预留通信余量。整局首步、回合首步、普通步的宿主上限分别为 10 秒、5 秒和 1 秒。超时、崩溃、非法动作或协议不匹配会终止该进程，默认在本次接管余下时间切回 Classic。关闭回退时交还控制。

### 局面字段

只提供我方视野。六边格使用 `x * 1000 + y`，坐标从 1 开始。绝对阵营编号仅用于局面顶层的 side。单位和村庄均采用相对关系，1 为我方，2 为友军，-1 为敌方，0 表示无主或未知。迷雾中没有观察到单位不表示空地。

| 字段 | 说明 |
| --- | --- |
| width, height, side, turn, lastTurn | 地图大小、当前方、回合、回合上限 |
| scenario, campaign, objectives, signpost, spawn | 场景、战役标记、目标原文、路标及起点，未知位置为 0 |
| fog, shroud, reserveFinish | 战争迷雾、黑幕、用户要求保留最后一步 |
| gold, income, villageGold, support | 当前金币、基础收入及村庄收益和供养 |
| tod, nextTod, cycle | 昼夜加成百分数与预测序列 |
| model | 可选模型的文件名 |
| tiles | 格子数组。每项为 [位置, 地形索引, 所属, 标志]。标志 1 村庄、2 城堡、4 主堡、8 迷雾，按位相加。未知格可能省略 |
| units | 可见单位数组。位置 at、相对方 side、id、name、type、leader、hero、hp、maxHp、moves、speed、attacks、level、cost、xp、needed、alignment、poison、slow、heals、regenerates、skirmisher、statue、fixedName |
| units[].moveCost, defense, resistance | 前两项按本次观察的地形索引查表，防御为闪避百分数。抗性依次为刃、刺、冲击、火、冰、奥术，模组伤害类型可追加 |
| units[].reach, weapons | 可达格位置数组。武器顺序从 1 编号，包含 damage、count、kind（伤害类型从 0 编号）、ranged、accuracy |
| roster | 每项含 index、type、id、cost、hp、level、xp、maxXp、recall。recall 为 -1 时可招募，否则为召回费用。原版窗口仅提供可招募兵种 |

### 返回动作

| type | 还需填写的字段 |
| --- | --- |
| move | from、to。必须是己方可移动单位和可达的空格 |
| attack | from、to、target、weapon。原地攻击时 to 等于 from。target 是与攻击格相邻的可见敌人位置 |
| recruit / recall | hire 为 roster 中的 index，to 为可用的相连城堡格 |
| end | 结束当前回合 |
| stop | 交还控制，CLI 终止本次测试 |

宿主重新核对动作并保留用户设置的最后一步。原版窗口的规则由本地数据估算，最终结果仍取决于游戏。移动后遇敌、战斗或招募均可能改变局面，请以下一次观察为准。

### 可选的规则查询

每步最多 3 批，每批 1 至 32 项。一次请求示例和最终答复如下。

```json
{"protocol":1,"id":7,"type":"query","queries":[{"type":"legal","hire":1,"to":1002},{"type":"path","from":1001,"to":2001}]}
{"protocol":1,"id":8,"type":"results","budgetMs":390,"results":[true,{"cost":1,"steps":[2001]}]}
{"protocol":1,"id":8,"type":"recruit","hire":1,"to":1002}
```

第一行和第三行由引擎输出，中间一行是宿主回复。查询结果保持输入顺序。

- `legal` 使用 hire、to，返回布尔值。
- `path` 使用 from、to，返回 cost 和不含起点的 steps，无路径时为 null。
- `combat` 字段与 attack 相同，返回 attacker 和 defender。各含战后平均生命 average、减速概率 slowed、中毒概率 poisoned、[生命值, 概率] 数组 hp，概率范围 0 到 1。

可运行 `./scripts/tests/test-plugins.ps1 -WithGame` 检查通信和实际离线动作。测试端 [EngineProbe.cs](../tests/EngineProbe.cs) 只使用标准输入输出，不引用 Solver。
