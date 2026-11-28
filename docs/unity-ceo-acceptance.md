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

## 真人接口联调

玩家在「设置 → AI 对手」本机录入两组测试凭据。OpenAI 兼容地址填到 API 根路径，通常以 `/v1` 结尾。Anthropic Messages 示例根地址为 `https://api.anthropic.com/v1`。两者均需填写账号可调用的模型 ID。点测试核对结果和耗时，分别绑定两位 CEO，第三位选决策树。重新启动播放器，核对密钥尾号、接口绑定和测试结果。真实 Key 只在本机输入。

玩家回合开始时并行发起决策。接受新条款时只刷新签约一方的提案。月末等待预算包含裁定请求，如仍有未完成的决策，保留一半时间给裁定。总 Agent 按对手顺序优先使用有提案的已配置接口。裁定超时的已确认约定保留为待履行，可在以后月份引用。读入游戏时，当前月只使用已记录的输入，从进入下一个玩家回合起才恢复新请求。

算力按当月市价比例逐月计费；上游折扣在期限内生效。互不挖人从下一玩家回合起计算完整月份。联合公关影响热度和口碑。投资及收购只触发已有事件，保密交易留下现有系统可曝光的封口黑料。戏仿替换使用对手行动工作簿中的映射。打带 `LIANDAN_TRIAL` 编译符号的播放器时，AI 设置入口和本机接口载入均关闭。
