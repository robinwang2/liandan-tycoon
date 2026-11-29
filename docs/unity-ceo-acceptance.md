# Unity 对手 CEO 验收

从仓库根目录运行。日常对拍和普通 autoplay 继续使用决策树。专用的 `ceo-shots` 使用内存中的两个假接口，使用独立试玩存档，也不读取本机 Key。

## 命令行复核

```powershell
dotnet build unity/GameCheck -c Release
dotnet build unity/KernelChecks -c Release
dotnet build unity/KernelCli -c Release
dotnet run --no-build -c Release --project unity/KernelCli -- ceo-check unity/.build/ceo-save
node tools/verify/save-roundtrip.mjs
```

最后一项会将实际生成的 Unity 假模型存档交给网页引擎，推进一月，再逐字段比较 CEO 档案。裁定单格式见同目录的 `ceo-ruling.schema.json`。裁定行只能引用双方确认过的条款编号。数值存在原谈判记录里，引用跨月未履行的约定也要复核原条款和结算收据。

已有真实联调记录时，可用原始月结输入和 journal 在命令行复核首月联合公关。命令在临时目录重新结算，输出本次月报和重试结果，原联调目录只读。

```powershell
dotnet run --no-build -c Release --project unity/KernelCli -- ceo-capture-check unity/.build/ceo-live-1
```

## Claude 在 Windows 图形会话运行

```powershell
dotnet run --no-build -c Release --project unity/KernelCli -- ceo-key-check
node tools/unity/run.mjs build-game
$ceoShots = "unity/.build/ceo-shots-$(Get-Date -Format yyyyMMdd-HHmmss)"
node tools/unity/run.mjs ceo-shots 2026 $ceoShots 3 1600x900
```

密钥检查使用一次性测试字符串，验证 Windows CurrentUser 加密和解密。播放器测试会核对退出码、日志标记、三张 PNG 的文件头和分辨率。打开生成的图片逐项验收。

| 图片 | 操作与预期 |
| --- | --- |
| `ai-settings.png` | 设置里的「AI 对手」显示两个 mock 配置、每家公司的选项和等待秒数。前两家分别绑定 mock，其余保持决策树。 |
| `ceo-negotiation.png` | 进入 OpenBI 的「他怎么看你」并谈判。第一轮联合公关有明确条款，点接受后显示双方已确认。拒绝和闲聊都只生成对话。手动试玩另核对隐藏一条回复后仍能查看条款。 |
| `ceo-report.png` | 月末后从新闻记录页打开「对手月报」，核对实际行动、已履约的约定、具体数值、理由与空谈。下一月回到 CEO 详情，核对记忆和好感。 |

## 真实接口自动联调（一个 Key）

Claude 在保存过接口的 Windows 用户图形会话中，从仓库根目录运行以下命令。重新构建完整版播放器，以便它识别 `-ceo-live`。

```powershell
node tools/unity/run.mjs build-game
if ($LASTEXITCODE -ne 0) { throw "播放器构建失败" }
$shots = "unity/.build/ceo-live-$(Get-Date -Format yyyyMMdd-HHmmss)"
node tools/unity/run.mjs ceo-live 2026 $shots 3 1600x900
```

播放器从「设置 → AI 对手」读取本机接口、模型及等待秒数，密钥沿用 Windows CurrentUser 解密。若仅零至一位对手有有效绑定，临时将列表中的第一个有效接口用于前两家公司。已有多位绑定时，按对手顺序选择使用相同协议、地址及模型的两位。其他对手使用决策树。联调绑定仅存在于内存，试玩使用独立存档。命令行无需填写地址、模型或 Key。

首月向第一位接入的 CEO 提议联合公关，接受其返回的白名单条款。第二月提出独占收益并明确拒绝替代条件，收到反提案时点击「拒绝条款」。第三月询问对方如何放松。指定更多月份时继续闲聊。每月从下一回合的月报和 CEO 详情核对刚结束的月份。

| 截图目录中的产物 | 核对内容 |
| --- | --- |
| `bindings.json` | 试玩模型、谈判对象、六家公司各自的决策来源。 |
| `month-01-negotiation.png`、`month-01-report.png`、`month-01-ceo.png` | 当月谈判、结算后的对手月报和 CEO 详情。每月三张，三个月共九张。 |
| `month-XX-talks.json`、`month-XX-journal.json` | 玩家原话、回复、条款、确认状态、每家实际行动、裁定、收据及月报。用会谈 ID 对照月报的 `ref`。首月须有且仅有一条对应的 `applied`，谈崩和闲聊都应无入账。 |
| `month-XX-before.json`、`month-XX-after.json`、`save/ldt_save_v1.json` | 月结输入、进入下一轮事件前的实际完整状态、最后一次月结的磁盘存档。 |
| `verification.json` | 从最终存档取出各月记录，逐字段比较每月回放与实际快照，再比较最终存档字段。成功时 `prApplied` 为 true（首月玩家热度、口碑及签约对手热度各加 2，遵守上下限）、`verifiedMonths` 覆盖所有月份、`replayNetworkRequests` 为 0、`retryReceipt` 为 `month-1`、`retryUnchanged` 为 true。重交在首月仍是当前月时执行。 |
| `requests.json`、`player.log` | 每次 HTTP 请求的月份、CEO、操作、耗时（ms）和结果，合计超时与决策回退次数。有 usage 的请求按接口数字累计，其余按请求及回复的 UTF-8 字节数除以四估算。被新提案替代的请求可显示为 cancelled。 |

成功时命令退出码为 0，并检查 PNG 签名及所选分辨率。接口超时、模型拒绝首月提议或裁定未兑现等情况会留下已生成的记录。运行器会将不满足验收的局判为失败，详情见 `requests.json` 的 `issues` 和 `player.log`。

## 月末结算规则

玩家回合开始时并行发起决策。接受新条款时只刷新签约一方的提案。月末等待预算包含裁定请求，如仍有未完成的决策，保留一半时间给裁定。总 Agent 按对手顺序优先使用有提案的已配置接口。双方确认的条款在当月按白名单履约，包括裁定超时或漏项的月份。旧档中尚待结算的条款在下一次 CEO 月结时核对原条款和收据。读入游戏时，当前月只使用已记录的输入，从进入下一个玩家回合起才恢复新请求。

总 Agent 的 `items` 通常为空。每项违约提议须填 `status="breach"`，并用 `agreement` 引用原会谈，用 `evidence` 引用当月 journal 的同名证据键。内核在对手实际行动完成后重建证据。互不挖人只核对合同期内的挖人行动，租金按已有租约优先、再按待结算租约逐笔核对当月可用现金和应付额。缺失、跨月、错约定的引用均按原条款履约，月报注明「无违约证据」。首月「没有记录联合发布会」应得到一条 `applied` 和 `month-1` 收据。同单号重交须保持完整快照逐字段相等。

算力按当月市价比例逐月计费；上游折扣在期限内生效。互不挖人从下一玩家回合起计算完整月份。联合公关影响热度和口碑。投资及收购只触发已有事件，保密交易留下现有系统可曝光的封口黑料。戏仿替换使用对手行动工作簿中的映射。打带 `LIANDAN_TRIAL` 编译符号的播放器时，AI 设置入口和本机接口载入均关闭。
