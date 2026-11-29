# 《大模型大亨》 / Model Mogul

玩家在大模型元年开公司，与 AI 驱动的对手 CEO 争算力、抢人才、谈条件。话匣科技发布会聊天的「搭腔一号」，投资人连夜改商业计划书。带老周的教学开局和自由开局共用这段引子。经营期从 2023 年 1 月到 2028 年 12 月，共 72 回合。

## 文案替换清单

| 旧称或场景 | 现在的中文 | 英文用词 |
|---|---|---|
| 炼丹大亨 / Alchemy Tycoon | 大模型大亨 | Model Mogul |
| AI 创业肉鸽模拟器、带地区与年份的副标题 | （暂不设副标题，`ui.title.sub` 留空即不显示；用户还在想） | （同左） |
| 丹炉、办公室里的鼎 | 训练集群、训练机柜 | training cluster, server racks |
| 炼丹派 / 套壳派的路线选择 | 自研派 / 套壳派 | In-house Researchers / The Wrappers |
| 炼丹团队、炼丹效率 | 模型研发团队、训练效率 | model research team, training efficiency |
| 火候、丹炉火候 | 模型能力 | model capability |
| 丹炉开火、点火 | 集群上线 | cluster goes online |
| 丹炉是凉的 | 训练集群空闲 | cluster is idle |
| 丹成、出炉发布 | 模型就绪、发布模型 | model ready, ship model |
| 丹炉换料、换燃料、现在烧的是 | 换训练数据、现在用的是 | switch training data, current dataset |
| 丹炉多烧小半个月 | 训练多跑小半个月 | nearly half a month of extra training |
| 炸炉、损失了一炉丹、回滚重炼 | 训练崩溃、丢了一周的训练进度、回滚重训 | training crash, lost training progress, retrain |
| 炼出 AGI、玄学炼丹 | 训练出 AGI、请大师调超参 | train AGI, let the guru tune the hyperparameters |
| 随机模型名「丹炉」、街边「炼丹炉专卖」 | 星阵、二手机柜专卖 | Star Array, Used Server Racks |
| 红色丹炉、国产丹炉开火 | 红色训练集群、国产集群上线 | red training cluster, homegrown cluster goes online |
| 开炉、炉盖弹起、火星 | 发布时整组指示灯增亮，AGI 结局满载 | full-load cluster lighting |
| 经营日期（顶栏、月报、存档槽、新闻及结局） | 2023年1月至2028年12月 | Jan 2023 – Dec 2028 |
| 真品牌出现在段子里 | 妈发来的消息、表格填充柄、困伯调度器 | Mom texts, spreadsheet fill handle, Kubernaps |

副标题的唯一内容键为 `ui.title.sub`。中文在 `tables/文本.xlsx` 的「界面」页，英文在 `src/i18n/en/text.json`。3A 版和经典版标题页、浏览器标签以及 Unity 标题页均读取该键，Windows 播放器也据此设置窗口标题。HTML 加载前用中文短名，Unity 产品名为 Model Mogul。授权素材保留原作者署名，外部模型连接保留真实请求地址。

## 训练集群

`src/scene/training-cluster.js` 为三台机柜生成深蓝柜体、每柜八排散热格栅和青色状态灯，柜顶各有一条光带。能力与 AGI 门槛的比值控制发光强度。发布时集群短暂增亮，两端沿用相同的 1.6 秒衰减。套壳路线的上游 API 装置在 3A 和 Unity 里继续使用，转向自研时换成训练集群。

Unity 的办公室导出器直接从网页生成器取得网格、材质和灯组节点，运行时按能力更新灯组。归档的 Tripo 模型只在独立的编辑器美术探针中可加载。事件插画、办公室海报及广告牌沿用既有美术 ID，显示机房。

## 存档与对拍

表键、占位符、浏览器存储键、动作 ID 和存档字段都沿用原值。例如，`furnace` 仍是换训练数据的动作 ID，`{火候}` 仍接收模型能力数值。旧玩家起的名字和已写入的历史记录按存档读取。Windows 旧安装若在同一公司目录的 `Game` 子目录有游戏数据，读写继续使用该目录。

原有整局指纹会记录对话标题、选项、新闻、日期、图标和状态。旧基线从首月出现文案差异，因而重录了 `tools/parity/baseline.json` 和 `tools/verify/baseline-768.json`。首轮另用改名前的代码跑 144 局，对开局、行动、菜单、对话、提示及逐月快照逐项记录，屏蔽展示字符串，保留数字、布尔值、对象键、内部 ID、选择序号和随机状态。改名后同一批 144 局全部匹配；正式对拍继续比较完整文案。两份基线的对局键、结束月和结局也可直接与父提交比较。

`npm run rebrand:check` 检查工作簿、导出的 JSON、中英词典、两套网页的界面字串和 Unity 界面。内部表键、模板参数、资源路径、归档素材的生成提示和自动验收日志标识各按用途保留。

## 第二轮修订

经营日期恢复为真实纪年，开场独白保留「大模型元年」。存档按经营月序读取，网页和 Unity 也能在旧计划公告中识别曾用的纪年格式。英文新闻条、日志页和项目记录按当前语言显示，读取时保留玩家自定义的公司名和模型名。两端英文能力卡共用 `Training cluster · Capability {火候}`。

Unity 的外交页签排在榜单之后，两者在教学的模型阶段一起解锁。1280×720 英文车库网页实测能力卡宽 365.45 px，产品卡左边缘为 711.59 px，两卡间距 7 px。Unity 已按该宽度与间距调整，最终像素位置由实拍核对。

日期和开场说明进入整局指纹，故第二轮重录了 144 局与 768 局基线。与 `89e86b3` 逐局比较，两份基线的对局键、结局和结束月份全部一致。网页与 Unity 实拍还会用同一份术语表检查拼接后的 HUD 文字。静态检查同时覆盖 Unity 的双语界面资源和 CEO 运行时代码。

## Claude 的 Unity 实拍

在仓库根目录运行。第二轮网页基准位于 `unity/.build/model-mogul-r2/web/`，包括中英两种语言、两种分辨率和三个场景，共 12 张。跨工作树可复制该目录，或先在新的输出目录运行 `npm.cmd run visual:parity -- --web --out unity/.build/model-mogul-r2`。共享依赖缺少 Playwright 时，`PLAYWRIGHT_MODULE` 可指向已安装的 `playwright-core` 目录。

```powershell
node tools/unity/run.mjs visual-shots unity/.build/model-mogul-r2/unity
npm.cmd run visual:parity -- --compare --out unity/.build/model-mogul-r2
```

第一条默认构建当前工作树的播放器并拍摄到空的 `unity/` 子目录。第二条生成 12 组对照、各卡片边界和 `report.html`。上一轮的 UI 审计和结局截图已通过。
