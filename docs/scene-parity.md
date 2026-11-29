# 主场景相机与场景表现对齐清单（Web 3A vs Unity）

> 本文档对照网页端 `src/scene3a/stage.js`、`src/scene3a/city.js`、`src/scene3a/office.js`、`src/scene3a/index.js` 与 Unity 端 `Office.cs`、`OfficeMotion.cs`、`OfficeStreet.cs`、`OfficeProps.cs`、`OfficeStaff.cs`、`Whitebox.cs`、`OfficeSky.shader`、`tools/unity/export-office.mjs`、`tools/unity/office-street.mjs`，逐项梳理相机与 3D 场景表现并标注 Unity 现状。
>
> 状态约定：**已对齐** / **缺失** / **不一致**（括号中补充本轮试玩反馈 4 的处理方式）。

## 1. 相机系统（Camera）

| 分类 | 项目 | 网页实现（`stage.js`） | Unity 现状（修改前） | 状态 | 本轮处理 |
|---|---|---|---|---|---|
| 投影 | 投影方式与裁切面 | 透视长焦 `PerspectiveCamera`，`near = max(8, dist * 0.2)`，`far = 2400`，通过 `setViewOffset` 偏移视口中心同时保持全屏投影 | `Office.cs:357,374-385` 使用 `Perspective`、`near = max(8, dist*0.2)`、`far = 2400` 与 `projection.m02/m12` 偏移 | **已对齐** | 保持 |
| 角度 | 默认方位角与手动旋转范围 | 默认 `az = π/4 (45°)`；左键拖拽 `azUser -= dx * 0.005`，范围 `[-1.25, 1.25]` rad（约 `±71.6°`） | `Office.cs:355,389,404` 默认 `π/4`，`orbit ∈ [-1.25, 1.25]`，步长 `0.005` | **已对齐** | 保持；新增任意 `az` 支持供 0°/90°/180°/270° 对拍 |
| 俯仰 | 俯仰角范围与模式预设 | 不可手动俯仰；按模式自动切换：`play=0.60`、`title=0.34`、`wizard=0.50`、`end=0.45` rad；`fov` 对应 `22° / 28° / 24° / 24°`；`modeZoom` 对应 `1.0 / 0.76 / 0.92 / 0.80` | `Office.cs:345-353` 仅有 `title`/`wizard`/`play`，**缺少 `end` 模式**；模式切换立即跳变无过渡 | **不一致** | 补齐 `end` 模式 (`el=0.45, fov=24, zoom=0.80, orbit=0.35`) 与指数阻尼过渡 |
| 缩放 | 缩放范围与滚轮/捏合灵敏度 | `zoom ∈ [0.5, 2.2]`；滚轮 `deltaY > 0 ? *0.92 : *1.08`；双指捏合缩放；通过 `upp` 阻尼平滑过渡 (`k=5`) | `Office.cs:390,406` 范围 `[0.5, 2.2]`、滚轮系数一致，但直接跳变无 `upp` 平滑阻尼 | **不一致** | 加入 `upp` 指数阻尼 (`k=5`)，截图/重置时支持 `snap` 瞬时到位 |
| 平移 | 平移操作与边界 | 右键 / 中键 / Shift+左键沿相机 `right`/`up` 平移，`pan.clampLength(0, 12)` 球面 12m 限制 | `Office.cs:394-403` + `GameShell.cs:361,366` 右键/中键/Shift+左键平移，`ClampMagnitude(..., 12)` | **已对齐** | 保持 |
| 惯性 | 阻尼与镜头震动 | `el`/`fov` 指数阻尼 `1 - exp(-dt * 2.6)`；`upp` 指数阻尼 `1 - exp(-dt * 5)`；`shake(a)` 衰减 `-dt * 1.6` 随机偏移 | 无 `el`/`fov`/`upp` 阻尼；无 `shake` 镜头震动 | **缺失** | 在 `Office.cs` + `OfficeMotion.cs` 实现 `el`/`fov`/`upp` 阻尼、`SnapCamera()` 与 `Shake(amount)` |
| 环绕 | 自动环绕 / 呼吸摆动 | `sin(t * (orbit > 0.1 ? 0.07 : 0.25)) * M.orbit`：`play=0.012`（轻微呼吸）、`title=0.4`、`wizard=0.3`、`end=0.35` | `Office.cs:354` 仅 `title`/`wizard` 自动环绕，`play` 无 `0.012` 轻微呼吸，`end` 无 `0.35` 环绕 | **不一致** | 补齐 `play` 轻微呼吸与 `end` 环绕；截图冻结态 (`office.enabled=false`) 保持静止 |
| 取景 | 聚焦办公室与 UI Inset | `diag = hypot(W+6, D+6)`，`ph = diag*sin(el) + (H+3.4)*cos(el)`，`upp = max(diag/fw, ph/fh)/0.9/(zoom*M.zoom)`；按 `.left/.right/.top/.bottom` 留 8px 内边距偏移焦点；`title` 抬高焦点 `tgt.y += 5` | `Office.cs:346-357`、`GameShell.cs:344-352,373-393` 公式一致，右侧栏隐藏时（教程期）自动贴右边距 | **已对齐** | 保持，并确保 `SetCamera` 后实时同步遮挡判定 |

## 2. 遮挡处理（Occlusion & Cutaway）

| 分类 | 项目 | 网页实现（`city.js` / `office.js`） | Unity 现状（修改前） | 状态 | 本轮处理 |
|---|---|---|---|---|---|
| 周围建筑 | 周围 1~2 环建筑上部动态剖切 | `city.js:264,398-406,488-491,520-528`：每栋楼拆为 `base`（底层 `GF=3.6m`，常驻）与 `upper`（高层+女儿墙+屋顶设备）；每帧计算 `along = b.x*cx + b.z*cz`、`lat = |b.x*cz - b.z*cx|`、`allow = max(0, along - b.r - lotR*0.55)*tan(el)`；满足 `along > 0 && lat < (lotR + b.r + 4)*wide && b.h > allow + 2`（`title` 时 `wide=2.4`，其余 `1.0`）即剖切；过渡 `lerp(s, cut?0:1, 1 - exp(-dt*7))`（约 0.4s 平滑收起/升起），以 `y=3.6m` 为锚点沿 Y 缩放至 `0` 后隐藏，转离后平滑恢复 | `tools/unity/office-street.mjs:24-53` 仅在默认角 `az=π/4` 静态跑一次 `tick`，永久丢弃当下被剖切的楼、并把其余楼静态合批进 `street`，**旋转镜头时前景楼完全不隐藏，转离后原被剖切楼也不恢复** | **缺失** | 改造 `city.js`（仅加导出元数据）、`office-street.mjs`、`export-office.mjs` 导出全部 1~2 环建筑 `cutaways`（保留 `x,z,r,h,baseY`、模型及屋顶道具）与 `lotR`；Unity `OfficeCutaway.cs` 每帧按网页完全一致公式平滑缩收/恢复，截图/跳转可瞬时 `instant=true` |
| 屋顶道具 | 屋顶空调外机、太阳能板、天线、水箱、广告牌 | `city.js:251-262,285-286`：屋顶与外立面设备均挂在 `upper` 下，随大楼同步缩收/隐藏 | 导出时被展平进 `layout.instances` 独立实例化，不受剖切控制（即 `pt4-occlusion.png` 前景空调与太阳能板遮屏问题） | **缺失** | 将属于 `upper` 的屋顶/立面道具归属到对应 `Cutaway` 节点下，随建筑锚点同步平滑缩收与隐藏/恢复；`Office.Audit.cs` 识别被剖切隐藏的道具避免误报 |
| 树冠 | 相机与办公室之间遮挡视线的树冠 | 网页行道树 `city.js:471-486` 按 `clearSite` 避开建筑与地块，未做独立剖切；但在极端角度/低俯仰下前景高树冠可能侵占视线 | `Office.Audit.cs:42-60` 仅做占地防穿模避让，未对遮挡视线的树冠做动态避让/淡出 | **缺失** | Unity 对位于相机与办公室焦点连线前景通道内的街道/地块树冠执行平滑缩放隐藏（`along > 0` 且在视线锥内且树高超过视线允高），转离后平滑恢复，确保 0°/90°/180°/270° 及缩放下焦点可见度 |
| 墙外高结构 | 办公室自身墙外邻楼/幕墙剖切 (`drops`) | `office.js:303-306,346,355,376,1120-1123`：1 档 `loft`（邻楼+水塔+防火梯）、`village`（两面握手楼+水塔+晾衣架）、`park`（后墙上方两层玻璃幕墙+屋顶设备）挂入 `drops`（标注 `axis: 'z'|'x'`、`min`、`y0`）；每帧按 `target = clamp(((axis==='z'?cz:cx)+0.02)/0.2, 0, 1)` 以 `k=6` 平滑缩放到 `min + (1-min)*s`，`<=0.01` 隐藏 | `export-office.mjs:110` 将 `drops` 全部静默合批进静态 `shell`，转到后墙/左墙背侧时不会缩下 | **缺失** | 在 `office.js` 标注 `userData.drop`，`export-office.mjs` 单独导出 `layout.drops`（含模型与屋顶/墙外道具），Unity `OfficeCutaway.cs` 按网页公式每帧平滑缩收/恢复 |
| 办公室墙体 | 室内剖面两面墙 | `office.js:188-253`：1~4 档与多层展开层仅建后墙 (`z=-D/2`) 与左墙 (`x=-W/2`)，前/右敞开，顶带剖面压顶 | 直接从网页几何导出 | **已对齐** | 保持 |

## 3. 光照、天空、雾效、昼夜与天气

| 分类 | 项目 | 网页实现（`stage.js` / `index.js` / `city.js`） | Unity 现状（修改前） | 状态 | 本轮处理 |
|---|---|---|---|---|---|
| 天空 | 程序化天空穹顶 | `SKY_VS`/`SKY_FS`：7 帧太阳高度关键帧 `SKYKEYS`（-20°~90°）、太阳盘/光晕、月亮、闪烁星空、5 层 FBM 动态云、阴雨灰天混合、地平线雾融 | `OfficeSky.shader` 静态固定下午配色，无昼夜关键帧、无月亮/星空、无云量与时间驱动 | **不一致** | 升级 `OfficeSky.shader` 支持 `_Night`、`_Cloud`、`_TimeVal`、`_MoonDir` 与星空/云量/太阳光晕，由 `OfficeEnvironment.cs` 按 `SKYKEYS` 实时驱动 |
| 主光 | 方向光（太阳/月亮） | 太阳轨从早右前到晚左后；`night > 0.6` 切月亮蓝光 (`#9db6ff`, 0.55)；阴雨按天气系数降直射光 | `Whitebox.cs:12-19` 固定 `Euler(48,-30,0)`、`#fff0d9`、`intensity=1.04` | **不一致** | `OfficeEnvironment.cs` 按 `tod`/`weather` 驱动主方向光方向、颜色与强度；视觉对拍冻结态保持对齐默认白天光强避免破坏既有基线 |
| 阴影 | 软阴影与阴影范围 | `PCFShadowMap`，按画质档切换贴图 `0/2048/4096/8192`，阴影正交盒随 `frame` 自适应 | `LightShadows.Soft` 跟随 URP QualitySettings 预设 | **已对齐** | 保持（由画质预设控制） |
| 环境光 | 环境光照与反射 | PMREM 天空环境贴图随 `tod`/天气重烤；极致档 512 CubeCamera 城市实时反射 | 固定三色 `RenderSettings.ambientSky/Equator/GroundColor` | **不一致** | `OfficeEnvironment.cs` 随 `SKYKEYS` 昼夜/阴雨动态更新三色环境光（视觉对拍基线态保持现值） |
| 雾效 | 距离线性雾 | `THREE.Fog`，颜色 `hor.lerp(zen, 0.25)`，`near = dist + lerp(60, 10, isFog)`，`far = dist + lerp(620, 230, overcast)` | 未开启 `RenderSettings.fog` | **缺失** | 在 `OfficeEnvironment.cs` 开启线性雾并按 `dist`/天色/天气动态同步 `fogColor`/`fogStartDistance`/`fogEndDistance` |
| 昼夜 | 时段、996 夜景与延时摄影 | 标题页 `16.4h` 慢漂 (`+0.11h/s`)；建角 `10.2h`；经营页按月哈希取白天时段，996 政策切深夜 (`21.3~22.8h`)；翻月播 2.8s 延时摄影；夜间亮起室内暖光 (`lampA`/`lampB`) 与夜光材质 | 无 `tod`/996 夜景/翻月延时摄影/室内暖灯 | **缺失** | 在 `OfficeEnvironment.cs` + `GameShell.cs` 接入 `tod`、996 夜景、翻月 2.8s 延时摄影、标题页慢漂与室内双点光源暖灯（在视觉对拍模式保持确定性固定时间） |
| 天气 | 天气状态、雨线与湿路面 | 5 种天气 (`clear/cloudy/overcast/rain/fog`) 按地区/月份决定；雨天 2600 条下落雨线，路面变暗增反光 | 无天气系统、无雨滴、无湿路面 | **缺失** | 实现 `weatherOf(region, month)` 状态同步、轻量程序化雨线粒子/网格与天色/雾效联动 |
| 告急 | 现金危机滤镜与警报灯 | 现金告急时画面平滑去饱和偏红 (`uAlert`)，办公室角柱红灯脉冲闪烁 | 无告急后处理滤镜与警报灯脉冲 | **缺失** | 在 `OfficeEnvironment.cs` 接入 `alert` 平滑过渡（驱动 URP ColorAdjustments 轻度偏红/去饱和） |

## 4. 后处理（Post-Processing）

| 项目 | 网页实现（`stage.js`） | Unity 现状（修改前） | 状态 | 本轮处理 |
|---|---|---|---|---|
| HDR 与色调映射 | HalfFloat HDR + ACES Filmic 色调映射 | `Whitebox.cs:21-27` HDR + URP ACES Tonemapping | **已对齐** | 保持 |
| 调色（曝光/饱和度/对比度/分离色调） | `GRADE_FS`：曝光随昼夜变化、饱和度 `1.1→1.16`、对比度 `1.06→1.10`、暗部偏冷/亮部偏暖、暗角 `0.34→0.46` | 仅有 `ColorAdjustments`（`postExposure=0.48, saturation=-12`），缺 `Bloom`、`Vignette`、`SplitToning` | **不一致** | 在 `Whitebox.cs` 补充配置 URP `Bloom`（昼夜平滑强度）、`Vignette`（柔和暗角）、`SplitToning`（冷暗暖亮）并随画质档/昼夜动态调节（视觉对拍 `low` 档按网页 `low` 档关闭 DOF/AO 保持基线稳定） |
| 景深（DOF） | `med` 及以上档开启黄金角螺旋景深，焦点随 `st.dist` 与 `frame` 半径自动追踪形成微缩感 | `Whitebox.cs:31-36` + `Office.cs:360-368` 仅建角页开启固定参数高斯景深 (`55~145m`) | **不一致** | 焦点范围随相机 `dist` 与办公室半径动态更新；建角页启用柔和背景虚化，高画质档支持微缩景深 |
| 环境光遮蔽（GTAO/SSAO） | `med` 及以上档开启 GTAO（`ao=8/12/16/24`） | 由 URP Renderer Asset 统一控制 | **已对齐** | 保持（由 URP 画质预设控制） |

## 5. 多楼层切换、街道与室内动画

| 分类 | 项目 | 网页实现（`office.js` / `city.js`） | Unity 现状（修改前） | 状态 | 本轮处理 |
|---|---|---|---|---|---|
| 多楼层 | 楼层切换与观光电梯 | 5~8 档每层幕墙/内景切换；观光电梯 `easeIO` 缓动 + 到站阻尼微弹 (`bounce`) + 电梯门开关 (`1.7s`) + 镜头高度与取景框跟随；总览态每层挂朝向相机的部门人数牌 | `OfficeMotion.cs:41-100` 已有电梯缓动、门开关、镜头跟随、总览巡航；**缺少到站弹簧微弹 `bounce`**，楼层牌固定朝向 `az=π/4` 旋转时不朝向相机 | **不一致** | 在 `OfficeMotion.cs` 补齐到站微弹 `bounce` 与楼层牌 (`floor-label-*`) 朝向相机广告牌更新 |
| 街道动画 | 环路车流与防撞 | 4 辆环路车（防追尾车距 + 卸货让行 + 车轮旋转）+ 高档位外圈直街车 | `OfficeStreet.cs:55-131` 4 辆环路车（防追尾 + 卸货让行 + 车轮旋转，30Hz 步进） | **已对齐** | 保持 |
| 街道动画 | 人行道行人 | 环路外侧双向走动 + 上下步态起伏 | `OfficeStreet.cs:72,132-138` 同步逻辑 | **已对齐** | 保持 |
| 室内动画 | 货车送机柜 | 货车倒车、开后门、货箱飞入、机柜弹起 | `OfficeStreet.cs:141-215` 采样 30fps 轨迹还原 | **已对齐** | 保持 |
| 室内动画 | 员工、创始人与动态道具 | 打字/伸懒腰/走动/入职、创始人踱步、风扇/雷达/招财猫/游鱼/信号灯/屏幕滚动/服务器 LED/训练集群发光 | `OfficeStaff.cs` + `OfficeProps.cs` + `OfficeMotion.cs` 全量实现 | **已对齐** | 保持 |
| 室内特效 | 撒花/撒钱粒子与员工气泡 | `office.js:161-185,1053-1097` 表情精灵、对话气泡、彩带/钞票粒子 | 暂未在 3D 场景中实现（UI 与音效已有反馈） | **缺失** | 记录为低优后续项；本轮优先聚焦相机、遮挡、环境光雾昼夜与多楼层体验 |
