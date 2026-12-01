# 网页 vs Unity 界面一致性清单

对照真源：`src/ui/ui.js`（及 `src/ui/*.js`、`src/hud.css`、`src/pdx.css`、`src/style.css`、`src/extra.css`、`src/ui/*.css`）。
Unity 实现：`unity/Game/Assets/Shell/*.cs` 与 `unity/Game/Assets/Shell/Resources/Shell.uss`。
对拍配置：`tools/visual/scenes.json`（网页基准由 `npm run visual:parity -- --web` 抓取，Unity 由 `node tools/unity/run.mjs visual-shots` 抓取并对比）。

| # | 组件 / 面板 | 网页实现位置 | Unity 实现位置 | 初始状态 | 对齐后状态 | 对拍场景 |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | 标题页 (`title`) | `src/ui/ui.js:title()` / `src/hud.css` | `GameShell.cs:DrawTitle()` / `Shell.uss` | 一致 | 一致 | `title` |
| 2 | 建角第 1 步（姓名/地区/穿搭/座右铭） | `src/ui/ui.js:wizard()` step 0 | `Wizard.cs` Step 0 / `Shell.uss` | 一致 | 一致 | `wizard-1` |
| 3 | 建角第 2 步（属性分配） | `src/ui/ui.js:wizard()` step 1 | `Wizard.cs` Step 1 / `Shell.uss` | 一致 | 一致 | `wizard-2` |
| 4 | 建角第 3 步（学历/经历/怪癖） | `src/ui/ui.js:wizard()` step 2 | `Wizard.cs` Step 2 / `Shell.uss` | 一致 | 一致 | `wizard-3` |
| 5 | 建角第 4 步（路线/赛道/合伙人/种子/区位） | `src/ui/ui.js:wizard()` step 3 | `Wizard.cs` Step 3 / `Shell.uss` | 一致 | 一致 | `wizard-4` |
| 6 | 建角第 5 步（公司与模型名/Logo/品牌色/使命/教学） | `src/ui/ui.js:wizard()` step 4 | `Wizard.cs` Step 4 / `Shell.uss` | 一致 | 一致 | `wizard-5` |
| 7 | 局外成长 / 图鉴 / 成就 (`meta`) | `src/ui/ui.js:metaScreen()` | `GameShell.cs:DrawMeta()` / `ShellSettings.cs:DrawCatalogue()` | 布局与样式不一致 | 已对齐 | `meta` |
| 8 | 经营主界面基础（顶栏/左栏行动/右栏榜单/底栏部件/跑马灯/存档角标/本月要事） | `src/ui/ui.js:topbar/leftPanel/rightPanel/bottom/alertsHTML` | `Dashboard.cs` / `Workstations.cs` / `MonthlyFocus.cs` | 样式小差异 | 已对齐 | `garage` |
| 9 | 经营左栏 — 政策选择器（工作制/定价/安全审核 `.seg`） | `src/ui/ui.js:opsPanel()` | `Dashboard.cs:Operations()` | 布局不一致（误作全屏大按钮弹窗） | 已对齐 | `ops-policies` |
| 10 | 经营左栏 — 算力集群控制 (`.gpu`) | `src/ui/ui.js:opsPanel()` | `Dashboard.cs:Operations()` | 布局不一致（误作全屏弹窗） | 已对齐 | `ops-policies` |
| 11 | 经营左栏 — 招聘候选人列表 (`candList`) | `src/ui/ui.js:candList()` | `Dashboard.cs:Candidates()` | 布局不一致（误作全屏弹窗） | 已对齐 | `team-cands` |
| 12 | 员工 / 候选人详情气泡 (`.pop`) | `src/ui/ui.js:popHTML()` | `Dashboard.cs:Person()` / `GameShell.cs:ShowPersonPopup()` | 样式与交互不一致 | 已对齐 | `staff-pop` |
| 13 | 经营左栏 — 意识形态页 (`ideoPanel`) | `src/ui/ui.js:ideoPanel()` | `Dashboard.cs:Ideology()` | 样式与布局不一致 | 已对齐 | `ideo-panel` |
| 14 | 经营右栏 — 外交页 (`diplomacy`) | `src/ui/ui.js:rightBody('diplomacy')` | `Dashboard.cs:Diplomacy()` | 样式不一致 | 已对齐 | `side-diplomacy` |
| 15 | 经营右栏 — 情境日志 / 特殊项目 (`chainTab`) | `src/ui/ui.js:chainTab()` | `Dashboard.cs:Projects()` | 样式与布局不一致 | 已对齐 | `side-chain` |
| 16 | 经营右栏 — 团队列表 (`team`) | `src/ui/ui.js:rightBody('team')` | `Dashboard.cs:Team()` | 布局与样式不一致 | 已对齐 | `side-team` |
| 17 | 经营右栏 — 保险柜 / 黑料 (`safe`) | `src/ui/ui.js:rightBody('safe')` | `Dashboard.cs:Safe()` | 样式不一致 | 已对齐 | `side-safe` |
| 18 | 经营右栏 — 董事会卡 / 功能 / 限时加成 / 创始人 (`perks`) | `src/ui/ui.js:rightBody('perks')` | `Dashboard.cs:Cards()` | 布局与样式不一致 | 已对齐 | `side-perks` |
| 19 | 经营右栏 — 财务 (`fin`) | `src/ui/ui.js:rightBody('fin')` | `Dashboard.cs:Finance()` | 布局与样式不一致 | 已对齐 | `side-fin` |
| 20 | 经营右栏 — 动态日志 (`log`) | `src/ui/ui.js:rightBody('log')` | `Dashboard.cs:Side("log")` | 样式不一致 | 已对齐 | `side-log` |
| 21 | 多层办公楼电梯面板 (`liftHTML`) | `src/ui/ui.js:liftHTML()` | `Workstations.cs:DrawLift()` | 布局不一致（底栏横排 vs 右侧竖排 LCD 电梯） | 已对齐 | `office-lift` |
| 22 | P 社风事件 / 行动子菜单（换训练数据 `furnace` / 发布模型 `release` / 融资 `raise` / 洗白 `wash` / 挖黑料 `digdirt` / 猎头 `headhunt` / 五年计划 `plan` / 末位淘汰 `yank` / 黑料引爆 `scandal` / 常规与路线之争事件） | `src/ui/ui.js:modal()` (`.pdx`) | `Panels.cs:EventPanel` | 布局与样式不一致（居中大按钮、通栏返回、缺 `.pdx-bar` 与富文本按钮解析） | 已对齐 | `dlg-furnace`, `dlg-raise`, `dlg-wash`, `dlg-event`, `dlg-ideo` |
| 23 | 卡牌三选一弹窗（功能冲刺 `sprint` / 董事会卡 `draft`） | `src/ui/ui.js:modal()` (`.pdx.wide` + `.pcards`) | `Panels.cs:EventPanel` | 部分不一致（`draft` 未走 `.pcards` 卡片网格） | 已对齐 | `sprint`, `dlg-draft` |
| 24 | 行动 / 事件结果弹窗 (`V.res`) | `src/ui/ui.js:modal()` (`.stamp` + `.pdx-fx` + `.opt.go`) | `Panels.cs:EventPanel` | 样式与布局不一致 | 已对齐 | `dlg-result` |
| 25 | 行动变更通知 & 月结 Toast (`toastHTML`) | `src/ui/ui.js:toastHTML()` | `GameShell.cs` (`change-notice` & `toast-card`) | 样式不一致 + 月结 Toast 缺失 | 已对齐 | `toast-change`, `toast-month` |
| 26 | 新手教学气泡（学长老周 `.tutor`） | `src/ui/ui.js:tutorHTML()` | `MonthlyFocus.cs:DrawBriefing()` / `Workstations.cs:DrawTutorial()` | 样式小差异 | 已对齐 | `tutor-tip` |
| 27 | 本地确认弹窗（暂停菜单 `menu` / 辞退确认 `fire` / 回合提醒询问 `focusPrompt` / 余 AP 结束本月确认 `next`） | `src/ui/ui.js:localDialog()` | `ShellSettings.cs:DrawMenu()` / `Dashboard.cs` / `MonthlyFocus.cs` / `GameShell.Ceo.cs` | 布局与样式不一致（全屏大按钮弹窗；`next` 缺失） | 已对齐 | `local-menu`, `local-fire`, `local-focus-prompt`, `local-next` |
| 28 | 存档槽弹窗 (`slots`) | `src/ui/save-slots.js` | `GameShell.Slots.cs` | 样式与按钮尺寸不一致（通栏返回与大确认页） | 已对齐 | `slots` |
| 29 | 设置弹窗 (`settings`) & AI 对手接口设置 (`ai-settings`) | `src/ui/ui.js:settingsHTML()` | `ShellSettings.cs:DrawSettings()` / `GameShell.Ceo.cs:DrawAiSettings()` | 设置主面板一致（桌面三页签适配）；`ai-settings` 返回按钮收紧 | 已对齐 | `settings` |
| 30 | 结局前奏 (`prelude`) & 结局结算页 (`end`) | `src/ui/ui.js:endingPrelude()` & `endScreen()` | `GameShell.Endings.cs` & `Panels.cs:EndingPanel` | 布局与内容不一致（缺 `.etext` / 8 项 `.estats` / 成就徽章 / 再来一局与局外成长按钮） | 已对齐 | `ending-prelude`, `ending-end` |
| 31 | 对手 CEO 详情 / 谈判 / 月报 (`ceo-detail`, `negotiation`, `report`) | 网页仅榜内 `.rival-detail` 与日志文本 | `GameShell.Ceo.cs` | Unity 独有扩展（收紧底部返回按钮，保持 `ui-audit` 通过） | 已对齐 | —（Unity 独有，`ui-audit` 覆盖） |
| 32 | 彩蛋陈列室 (`eggs`) | 网页无（场景直接展示） | `Eggs.cs` | Unity 独有 | 不适用（保持原样） | —（Unity 独有，`eggs-test` 覆盖） |
