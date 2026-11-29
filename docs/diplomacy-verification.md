# 外交第 1、2 步验收

设计提交 `3ebae61`，上一个玩法基线 `b5f4893`。网页右栏有「外交」，Unity 从右栏榜单上的「外交」打开。可以看 21 对关系、当前盟约、封锁和报价，也可以发起行动。「找猎头」保留刷新候选人的选项，并可向指定高管报价。

## 结算口径

- 外交从第 4 月开放。玩家每月可发起一次外交行动。对手的外交与经营共用当月行动。双方均从实时菜单选择，内核在执行时复核对象、成员同意、预算、期限、报价轮次以及行动月份。
- 盟约占用一家公司的一个同盟席位。条款组合来自《对手行动.xlsx》的「盟约条款」。共同投票以过半数赞成通过封锁，已签约的成员一起执行。主动挖角、泄密和退出封锁都有可追溯的行为记录。对手向玩家发出邀请后要等玩家接受，玩家盟约扩员也需要玩家同意。
- 封锁成员按月付费。算力和生态封锁进入玩家的显卡租价、API 与企业订单收入，对手端分别进入扩建成本和接单所得。舆论围剿打击玩家口碑或对手热度。三家起的封锁增加成员监管压力。目标可请求解封、买通成员或举报。
- 对手的科学家、商务负责人有固定身份。玩家公司的同类岗位从在职员工中选出技能最高者，报价绑定员工 UID。员工在竞价中自行离职会撤销该次挖角。被挖走的员工会离开玩家名册，挖回会恢复同一人。原公司可以反报价，玩家还可以用培养或股权留人。

## 同一批 768 局

16 种开局 × 3 种经营打法 × 16 个固定种子。不利结局按设定表的 `ENDINGS.good = 0` 计算。

| 结局 | 原基线 | 外交版 |
|---|---:|---:|
| 上市敲钟 | 414（53.91%） | 413（53.78%） |
| 行业巨头 | 80（10.42%） | 60（7.81%） |
| 独角兽 | 24（3.13%） | 19（2.47%） |
| 对齐成功 | 1（0.13%） | 1（0.13%） |
| 被踢出局 | 203（26.43%） | 225（29.30%） |
| 一纸封杀 | 24（3.13%） | 24（3.13%） |
| 踩缝纫机 | 12（1.56%） | 19（2.47%） |
| 破产清算 | 10（1.30%） | 7（0.91%） |
| 它先把你优化了、卖身巨头、带资跑路、小而美、僵尸企业 | 各 0 | 各 0 |
| **不利结局合计** | **249（32.42%）** | **275（35.81%）** |

变化为 **+3.39 个百分点**。增幅主要来自被踢出局，多了 22 局。自然发生的行动按内核成功记账次数统计，持续多月的同一次封锁只数一次。

| 事件 | 次数 |
|---|---:|
| 成立盟约 | 7,219 |
| 加入已有盟约 | 1,014 |
| 发起联合封锁 | 2,033 |
| 发起挖角 | 21,662 |
| 挖角成交 | 19,600 |
| 背刺 | 2,149 |

## 两种玩家打法

每种各 128 局，使用相同的 16 种开局和每种 8 个种子。经营决策均沿用 clean 机器人。「只结盟」接受、签署或扩充盟约。「只背刺」先取得同盟身份，随后只向仍处于同盟状态的伙伴挖角。脚本断言每次出手都实际触发背刺。

| 打法 | 胜 | 负 | 上市 / 巨头 / 独角兽 / 对齐 | 出局 / 封杀 / 入狱 / 破产 |
|---|---:|---:|---|---|
| 只结盟 | 93 | 35 | 73 / 14 / 5 / 1 | 26 / 7 / 2 / 0 |
| 只背刺 | 97 | 31 | 74 / 19 / 4 / 0 | 25 / 4 / 2 / 0 |

83 对种子双方都赢，21 对都输，10 对只有结盟方赢，14 对只有背刺方赢。这批种子上，两种打法各有能赢过另一种的局面。

## 指纹与存档

在当前代码中撤掉新局和旧档迁移的外交初始化，其余代码和表格照常加载，恢复设计提交所带的旧 768 局逐月指纹。启用外交后重录 JS 基线，C# 整局通过 144/144 与 768/768。逐月 trace 覆盖 144 局、8,186 个月，ops 覆盖同批 144 局、459,534 步。

存档互读测试包括旧档迁移、真实外交提案、玩家同意扩员、封锁投票与解封、全网信任扣减、三轮报价、股权留任和跨端挖回同一名员工。内核另用本地假提案验证本月菜单、已执行行动重放和外交记忆检索。

## 给 Claude 的复验命令

从此工作树根目录执行。以下使用 Node 24、PowerShell 和 .NET 8。

```powershell
npm run tables
npm run tables:check
npm run check
npm run i18n
npm run i18n:parity
dotnet build unity/KernelCli -c Release
dotnet build unity/KernelChecks -c Release
dotnet build unity/GameCheck -c Release
$cli = 'unity/.build/KernelCli/bin/Release/net8.0/KernelCli.dll'
node tools/unity/export-i18n.mjs
dotnet $cli i18n-parity unity/Game/Assets/StreamingAssets/i18n/en.json
node tools/verify/save-roundtrip.mjs
node tools/verify/diplomacy-attribution.mjs
npm run parity
node tools/parity.mjs check tools/verify/baseline-768.json --diplomacy-stats
dotnet $cli parity
dotnet $cli parity tools/verify/baseline-768.json --seeds 16
node tools/verify/diplomacy-balance.mjs
node tools/parity.mjs trace tools/parity/trace
dotnet $cli trace tools/parity/trace
node tools/parity.mjs ops tools/parity/ops
dotnet $cli ops tools/parity/ops
```

Claude 做 Unity 实机验收时可运行以下命令。打开玩家构建，在第 4 月从「榜单 → 外交」签约，存档读回后核对成员和截止月，再切英文查看当月新闻。

```powershell
node tools/unity/run.mjs compile
node tools/unity/run.mjs editor-parity
node tools/unity/run.mjs build-game
& '.\unity\Game\Build\Game\Liandan.exe'
```
