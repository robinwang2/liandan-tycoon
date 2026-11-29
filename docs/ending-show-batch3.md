# 结局演出第三批

## 768 局频率统计

基线提交 `e63373a`。湾区、深圳各有两条路线，每条路线四个赛道。每种开局分别用 `clean`、`shady`、`advice` 机器人跑种子 0 至 15，共 768 局，全部自然结束。复算命令为 `npm run endings:check -- --frequency`。

| 结局 ID | 结局名称 | 局数 | 频率 | 所属批次 |
| --- | --- | ---: | ---: | :---: |
| `ipo` | 上市敲钟 | 413 | 53.78% | 一 |
| `ousted` | 被踢出局 | 225 | 29.30% | 一 |
| `giant` | 行业巨头 | 60 | 7.81% | 一 |
| `banned` | 一纸封杀 | 24 | 3.13% | 三 |
| `unicorn` | 独角兽 | 19 | 2.47% | 三 |
| `jail` | 踩缝纫机 | 19 | 2.47% | 一 |
| `bankrupt` | 破产清算 | 7 | 0.91% | 一 |
| `agi_good` | 对齐成功 | 1 | 0.13% | 二 |
| `agi_bad` | 它先把你优化了 | 0 | 0.00% | 二 |
| `acquired` | 卖身巨头 | 0 | 0.00% | 二 |
| `sellout` | 带资跑路 | 0 | 0.00% | 二 |
| `small` | 小而美 | 0 | 0.00% | 三 |
| `zombie` | 僵尸企业 | 0 | 0.00% | 三 |

### 第三批低触发率说明与测试触发方式

第三批四个结局中，`banned`（3.13%）与 `unicorn`（2.47%）在默认 768 局与对拍基线中已自然出现；`small`（0.00%）与 `zombie`（0.00%）在默认机器人策略下出现率为 0%：

- **`small`（0.00%）与 `zombie`（0.00%）**：默认自动试玩机器人（`tools/bot.mjs`、`unity/KernelChecks/Bot.cs`）持续高频融资至 D 轮并优先上市，导致能撑满 72 个月的对局估值几乎全部超过独角兽线（`end.unicorn = 100000`）进入 `giant` 或 `unicorn`。

测试强制触发方式（沿用第二批做法，不修改任何游戏规则）：

1. **Unity 3D 实时动画关键帧与审计拍摄**：运行 `node tools/unity/run.mjs office-shots endings`，由 `OfficeShots.CaptureEndings()` 覆盖全部 13 个结局（第一批 5 个 + 第二批 4 个 + 第三批 4 个），拍摄 13×4 = 52 张 1280×720 PNG 并执行 0 穿插、0 悬浮与曝光审计（`deltaLum <= +0.12`、`White97 <= 3%`、`ClippedWhite <= 3%`）。
2. **双端完整局回放测试**：`npm run endings:check -- --kernel` 覆盖全部 13 个结局共 15 组真实对局存档（第三批新增 5 组）：
   - `unicorn`：`bay/model/chat/clean#2`（基线自然触发）
   - `banned`：`bay/model/code/clean#2`（湾区基线自然触发）与 `banned_sz`：`sz/app/chat/clean#2`（深圳基线自然触发）
   - `small`：`sz/app/chat/clean#0`（`mode: 'small'`，严审 + 高价订阅 + 保持精简不扩张至独角兽线，连续盈利满 72 个月）
   - `zombie`：`bay/app/code/clean#1`（`mode: 'zombie'`，严审 + 免费冲量 + 早期融完天使轮后停止发版/融资/扩张，长期无新闻且末期不盈利撑满 72 个月）

## 第三批触发条件、前置事件与 Unity 分镜

| 结局 ID | 名称 | 触发条件 | 前置事件取证（本局记录） | Unity 3D 分镜 | 时长 |
| --- | --- | --- | --- | --- | ---: |
| `unicorn` | 独角兽 | 第 72 个月结算时估值 `end.unicorn (100000) <= val < end.giant (4000000)` | 收官月数、终局估值与独角兽线，按真实估值曲线 `hist` 拐点排序并按时间顺序回放最多 3 个拐点（缺失时回退融资轮次） | 前台台面摆上多部件雕塑感独角兽奖杯（实落台面、零悬浮），旁边落地三脚架相机就位，创始人与员工沿无遮挡路径围拢到前台合影挥手并撒落彩带 | 8 秒 |
| `small` | 小而美 | 第 72 个月结算时 `val < end.unicorn` 且连续盈利月数 `streak.profit >= end.smallProfit (3)` | 收官月数、终局估值、连续盈利总月数与账上现金；按时间顺序列出末尾连续盈利月份列表及各月真实净利与连盈序（旧档缺记录时回退连盈摘要） | 工位按排分组点亮柔和工作屏与暖色区域灯，员工背上通勤包按队列顺序沿走廊从真实大门离开，办公区屏幕与灯光一排排熄灭、天色转为柔和暮色，创始人最后关掉门口灯后走出 | 8 秒 |
| `zombie` | 僵尸企业 | 第 72 个月结算时 `val < end.unicorn` 且 `streak.profit < end.smallProfit` | 公司最后一条公开动态（综合模型发布、融资、功能上线、迁新办公室、自研立项与成立记录）的真实日期与沉寂月数，以及收官热度、留守人数、士气与现金 | 通过 URP `ColorAdjustments` 渐进深度去饱和（保持亮度清晰不压黑）+ 飘散灰尘粒子与柔光尘束，空荡工位屏幕暗淡蒙灰，只剩创始人一人独坐在工位上缓缓叹气环顾 | 8 秒 |
| `banned` | 一纸封杀 | 监管压力触顶触发系统事件 `crackdown`（「监管重锤」），选择「公开硬刚」且口才检定失败 | 三行字监管通报原文（含真实终局监管指数）、按深圳/湾区区分的通报第 1 条、公开点名最重黑料（若有）、封杀时的真实用户数与安全审核档位，以及触发选项回放 | 墙面大屏 `tv_wall` 与全办公区工位屏幕显示 12 枚彩色应用商店图标逐个闪红叉熄灭消失；随后镜头摇至门头招牌，带红色封条的折皱帆布从招牌顶部垂落盖住公司名并系绳封存 | 8 秒 |

## 实现说明

- **表格与双语**：`tables/设定.xlsx`「结局」页补齐 `unicorn`、`small`、`zombie`、`banned` 的 `title`、`intro`、`historyOrder`、`historyText`、`historyLimit`、`seconds`、`skipLabel`，并导出 `src/data/tables/defs.json`；`src/i18n/en/defs.json` 补齐完整英文文案（零真实商标、零禁用词）。
- **双端记录与回放**：
  - `endingJournal` 新增 `profits`（盈利月份的 `{ t, net }`）与 `press`（迁新办公室 `office` 与立项自研 `selfdev` 的 `{ t, kind }`），与既有的 `releases`、`rounds`、`featDone` 共同支撑「小而美」连盈月份列表与「僵尸企业」最后一条公司动态日期，同时兼容旧存档回退。
  - `endingJournal` 仅在调用 `beginEndingJournal` 后写入，不污染对拍状态；144 局 JS/C# 对拍基线保持 100% 一致。
- **人脉点一次结算**：全部 15 组真实存档（覆盖全部 13 个结局）均验证了落盘中断恢复、播完、跳过、中途退出重进、已花点数不回滚以及二周目同结局正常计分。
- **Unity 3D 与审计**：
  - `Office.Endings.cs` 实现 `UnicornPhoto`、`ClockOutLights`、`DustyOffice`、`StorefrontTakedown`。
  - `OfficeShots.Endings.cs` 与 `tools/unity/run.mjs` 扩展至全部 13 个结局（52 帧）的穿插、悬浮、曝光与相邻帧变化审计。

## 验证与交接

双端内核与表格校验：

```powershell
npm run tables:check
npm run check
npm run i18n
npm run i18n:parity
npm run parity
dotnet build unity/GameCheck/GameCheck.csproj -c Release --disable-build-servers -m:1 -p:UseSharedCompilation=false
dotnet build unity/KernelChecks/KernelChecks.csproj -c Release --disable-build-servers -m:1 -p:UseSharedCompilation=false
dotnet build unity/KernelCli -c Release --disable-build-servers -m:1 -p:UseSharedCompilation=false
dotnet unity/.build/KernelCli/bin/Release/net8.0/KernelCli.dll parity
node tools/verify/save-roundtrip.mjs
npm run endings:check -- --kernel
```

Claude 在有图形环境的机器上运行以下命令，拍摄并审计全部 13 个结局（含第三批 4×4 帧，共 52 张 1280×720 PNG）：

```powershell
node tools/unity/run.mjs office-shots endings
```

第三批新增截图位于 `unity/Game/Build/office-shots/endings/`：
- `unicorn-0.png` 至 `unicorn-3.png`
- `small-0.png` 至 `small-3.png`
- `zombie-0.png` 至 `zombie-3.png`
- `banned-0.png` 至 `banned-3.png`
