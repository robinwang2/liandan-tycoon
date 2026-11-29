# 结局演出第二批

## 开工前的 768 局

基线提交 `31168f5`。湾区、深圳各有两条路线，每条路线四个赛道。每种开局分别用 `clean`、`shady`、`advice` 机器人跑种子 0 至 15，共 768 局，全部自然结束。复算命令为 `npm run endings:check -- --frequency`。

| 结局 ID | 结局名称 | 局数 | 频率 |
| --- | --- | ---: | ---: |
| `ipo` | 上市敲钟 | 413 | 53.78% |
| `ousted` | 被踢出局 | 225 | 29.30% |
| `giant` | 行业巨头 | 60 | 7.81% |
| `banned` | 一纸封杀 | 24 | 3.13% |
| `unicorn` | 独角兽 | 19 | 2.47% |
| `jail` | 踩缝纫机 | 19 | 2.47% |
| `bankrupt` | 破产清算 | 7 | 0.91% |
| `agi_good` | 对齐成功 | 1 | 0.13% |
| `agi_bad` | 它先把你优化了 | 0 | 0.00% |
| `acquired` | 卖身巨头 | 0 | 0.00% |
| `sellout` | 带资跑路 | 0 | 0.00% |
| `small` | 小而美 | 0 | 0.00% |
| `zombie` | 僵尸企业 | 0 | 0.00% |

### 第二批低触发率说明与测试触发方式

第二批四个结局（`agi_good`、`agi_bad`、`acquired`、`sellout`）在默认 768 局自动试玩中出现率均低于 0.3%：

- **`acquired`（0.00%）与 `sellout`（0.00%）**：自动试玩机器人（`tools/bot.mjs`、`unity/KernelChecks/Bot.cs`）在遇到 `acq_offer`、`acquihire`、`probe` 时显式过滤掉了「卖了」「抬价」「接受邀请」「出国」选项，避免提前退出正常长局。
- **`agi_good`（0.13%）与 `agi_bad`（0.00%）**：触发 AGI 需要自研模型真实能力达到 `AGI_CAP = 100`，而默认机器人在 D 轮连续盈利 3 个月后会立即点击「上市敲钟」（占 53.78%），在能力跨过 100 之前就已完赛。

测试强制触发方式：

1. **Unity 3D 实时动画关键帧拍摄（强制进入各结局动画）**：运行 `node tools/unity/run.mjs office-shots endings`，由 `OfficeShots.CaptureEndings()` 直接调用 `office.BeginEnding(id, seconds)` 拍摄全部 9 个结局（第一批 5 个 + 第二批 4 个）的开头、三分之一、三分之二、结尾四帧。
2. **双端完整局回放测试（不改游戏规则，仅在测试机器人中覆盖选项/策略）**：`npm run endings:check -- --kernel` 复用同一套内核规则，在测试模式下覆盖对应事件选项或推迟上市：
   - `agi_good`：`bay/model/companion/clean#26`（`mode: 'agi_good'`，安全审核设为「严防死守」，跳过上市直至 `cap >= 100` 后在「它醒了」按下发布键）
   - `agi_bad`：`bay/model/companion/clean#21`（`mode: 'agi_bad'`，安全审核设为「放飞自我」，跳过上市直至 `cap >= 100` 后在「它醒了」按下高风险发布键）
   - `acquired`：`bay/model/chat/clean#0`（`mode: 'acquired'`，在「收购要约」中选择「卖了」）
   - `sellout`：`bay/model/chat/clean#2`（`mode: 'sellout'`，在「只买人不买公司」中选择「接受邀请」）与 `bay/model/chat/shady#10`（`mode: 'sellout_probe'`，在「经侦上门」中选择「连夜出国」并成功过关）

## 第二批触发条件、前置事件与 Unity 分镜

第二批四个结局 ID 与游戏现存定义完全一致，无需映射。所有涉及算力设施的文案与 3D 演出均已统一为「训练集群」。

| 结局 ID | 名称 | 触发条件 | 前置事件取证（本局记录） | Unity 3D 分镜 | 时长 |
| --- | --- | --- | --- | --- | ---: |
| `agi_good` | 对齐成功 | 自研模型发布时真实能力 `cap >= AGI_CAP (100)` 触发系统事件 `agi`（「它醒了」）；安全审核为「严防死守」或已完成 4 个月沙盒对齐时选「按下发布键」必得，或未对齐时选高风险发布掷骰成功 | 发布日期、模型名与版本、实测能力与跑分、`AGI_CAP` 线、全周期「严防死守」占比与月数（含终局档位）、是否完成沙盒对齐、训练集群显卡数与累计训练月数；旧档缺记录时退回当前模型与安全档位 | 训练集群满载，机柜灯与集群状态条由青转暖金，柔和金光波纹与点光源从机柜扩散并逐层点亮整座城市天际线，镜头拉远环绕 | 9 秒 |
| `agi_bad` | 它先把你优化了 | 触发 `agi`（「它醒了」）时未处于「严防死守」且未完成沙盒对齐，选择高风险「按下发布键」且概率检定失败（默认 40% 成功，「放飞自我」降至 20%，受运气修正） | 发布日期、模型名与版本、实测能力与跑分、全周期「严防死守」低占比与终局档位、训练集群显卡数与连轴训练月数 | 训练集群满载转红光闪烁，6 块显示器逐个亮起同一行红色指令与闪烁光标，两名搬运人员进场抬起创始人工位（桌椅）搬离画面，创始人原地目送 | 9 秒 |
| `acquired` | 卖身巨头 | 融资达 `acq.stage (2)` 后月结随机触发，或与对手 CEO 谈判达成收购意向触发系统事件 `acq_offer`（「收购要约」），选择「卖了」或「抬价 50%」商业检定成功 | 签字日期、出价对手与老板（戏仿名动态中英切换）、收购总报价、持股比例与个人到手金额、此前各轮真实签约估值（无融资记录时展示终局估值与持股结算） | 会议桌后两家公司招牌收起并合并为一块巨头大招牌（原公司标志缩成角落小点），厚达六册带签字便签的 600 页合同从天落桌弹起并散落纸页，创始人落笔签字 | 8 秒 |
| `sellout` | 带资跑路 | 两条路径：① 随机事件 `acquihire`（「只买人不买公司」，`stage >= 2` 且 `t >= 24`）选「接受邀请」；② 系统事件 `probe`（「经侦上门」，`exposedCrime >= 40`）选「连夜出国」且概率检定成功 | 触发日期与具体触发选择（按事件来源分别引用私下人才收购估值或涉罪曝光点数 + 导火索黑料）、全员信发出时留守员工人数与士气、此前融资估值或账上剩余现金 | 绿色安全出口后门推开，创始人拎公文包快步钻入楼下等候的黑车并加速驶离；镜头切回办公室，留守员工低头抬手，全部手机屏幕同时亮起并弹出全员信提示 | 8 秒 |

## 实现说明

- **表格与双语**：`tables/设定.xlsx`「结局」页补齐四个结局的 `title`、`intro`、`historyOrder`、`historyText`、`historyLimit`、`seconds`、`skipLabel`，并导出 `src/data/tables/defs.json`；`src/i18n/en/defs.json` 补齐英文对应文案（零真实商标、零残留禁用词）。
- **双端记录与回放**：
  - `endingJournal` 新增 `releases`（每次模型发布的时间、版本、能力、跑分）、`safety`（每月各安全审核档位计数）、`deal`（接受收购时的日期、对手 ID、总价、到手、持股、是否抬价），并保持对旧存档的向后兼容。
  - JS 侧新增非枚举 `OPT_INDEX` 符号精确记录原始事件选项下标（覆盖 `EVENTS_CORE`、`EVENTS_PACK`、`EVENTS_CHAINS`，解决 `agi` 同名选项与 `acquihire` 位于随机事件包的问题），与 C# 侧 `ev["options"].IndexOf(o)` 完全一致。
  - `endingJournal` 仅在真实开局/读档调用 `beginEndingJournal` 后挂载，不进入对拍模拟状态；对拍基线无需修改。
- **人脉点一次结算**：沿用第一批「先写本局 `settled` 凭据存档，再写局外 `receipts[runId]`」机制，在全部 10 组真实结局存档上验证了落盘中断恢复、播完、跳过、中途退出重进、已花掉点数不回滚以及第二局再达同一结局正常计分。
- **Unity 与网页**：
  - 网页版沿用 `endingPhase`（`prelude` → `end`）自动按顺序展示第二批四个结局的前置事件卡与结算页。
  - Unity 侧 `Office.Endings.cs` 复用 `EndingFilm` 演出框架实现 `AlignmentDawn`、`OptimizedOut`、`BuyoutContract`、`BackdoorExit`，并在 `GameShell.cs` 中让 `agi_good` 于多层办公楼保持整楼视角以完整展现城市金光。

## 验证与交接

复跑双端结局用例（10 组真实结局存档，含第一批 5 个与第二批全部触发路径）：

```powershell
dotnet build unity/KernelCli -c Release --disable-build-servers -m:1 -p:UseSharedCompilation=false
npm run endings:check -- --kernel
```

Claude 在有图形环境的机器上运行以下命令，拍摄第一批 + 第二批共 9 个结局的关键帧（开头、三分之一、三分之二、结尾各 1 帧，共 36 张 1280×720 PNG）：

```powershell
node tools/unity/run.mjs office-shots endings
```

输出目录为 `unity/Game/Build/office-shots/endings/`，第二批新增文件为：
- `agi_good-0.png` 至 `agi_good-3.png`
- `agi_bad-0.png` 至 `agi_bad-3.png`
- `acquired-0.png` 至 `acquired-3.png`
- `sellout-0.png` 至 `sellout-3.png`

脚本会自动校验 36 张 1280×720 PNG 的尺寸与相邻帧可见像素变化（每组至少 2/3 对相邻帧变化）。人工复核四个第二批结局的镜头构图、灯光层次、招牌切换、合同落桌、工位搬移与手机同时亮屏是否清晰可读。
