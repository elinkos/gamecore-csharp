# 西幻神魔 UI 皮肤统一接入报告（western_divine_demon 主屏批次）

日期：2026-11-16。状态：**已接入并经三轮真实运行时验收，第三轮复核批准（approved）**。范围＝皮肤层统一接入全部现有主要 screen；未改玩法/剧情/存档/manifest 审核状态/Forge 接线产物。用户在任务指令中直接授权替换问题临时 UI（"用户授权替换问题临时UI"），本报告如实记录该授权，未伪造任何人工 approval。

**导航**：最短启动看 UI＝§0；主题链与验收入口＝§1；变更清单＝§2；积分与生成＝§3；Forge 本地加工证据＝§4；验收（行为断言/40 屏截图/两轮修复清单）＝§5；屏幕覆盖清单＝§6；预算/审计/回退＝§7；限制与未覆盖＝§8；三轮审查与回归记录＝§9。

## 0. 最短启动看 UI

**方式 A — 直接玩（生产入口，即主菜单西幻皮肤）**：

```
D:\Godot_v4.7.2_mono_win64\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe --path D:\proj\iml\iml
```

无参数启动即加载 `res://scenes/main_menu/main_menu.tscn`（project.godot 主场景）——金标题"西环神魔"+启程/追忆/抚琴/素材预览四铜板按钮即为西幻皮肤。进游戏后打开背包/商店/图鉴/系统等面板均走同一主题链。注意：此方式使用**真实用户目录**（正常游戏路径）。

**方式 B — 隔离预览全部 40 屏（自动逐屏切换，写隔离临时根）**（PowerShell）：

```powershell
$env:APPDATA = $env:XDG_DATA_HOME = $env:IML_DEV_USER_ROOT = "$env:TEMP\iml-ui-preview"
& "D:\Godot_v4.7.2_mono_win64\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe" `
  --path D:\proj\iml\iml res://scenes/dev/dev_test_scene.tscn -- --dev-action=ui-skin-acceptance
```

窗口（1080×1920）会自动依次打开全部 40 屏并逐屏截图到
`%TEMP%\iml-ui-preview\Godot\app_userdata\照夜天涯\ui-skin-probes\*.png`，结束后进程自动退出（exit 0）。
交付副本（已逐张目检的 40 张终版截图）：`D:\proj\iml\iml\artifacts\western-ui-audit-20261116\godot-probes\`。

**方式 C — dev 场景手动逐个开面板**：同上命令但去掉 `--dev-action=…` 参数——dev 测试场景提供"打开背包/队伍/商店/系统/素材预览"等按钮（隔离临时根下随便点，不影响真实存档）。

## 1. 打开方式（主题链）

- 主题链不变：`data/game-config.json` `worldviewId/visualThemeId=western_divine_demon`（本批未改）→ `VisualThemeCatalog.IsWesternActive`（`src/Game.Godot/Assets/VisualThemeCatalog.cs:17-19`）→ `UIRoot.ApplyActiveVisualTheme`（`src/Game.Godot/UI/UIRoot.cs:821-828`）两步：`ApiGeneratedAssets.ApplyUiSkin`（节点名换皮）+ `InkTheme.ApplyTo`（主题树）。
- **本批后的西幻分支**：`InkTheme.LoadTheme`（`src/Game.Godot/UI/Theme/InkTheme.cs`）检测西幻激活时改为调用 `WesternTheme.Apply(theme)`（`src/Game.Godot/UI/Theme/WesternTheme.cs`，本批新增）一次性显式定义全部主题条目；旧硬编码 `ApplyWesternChrome/ApplyWesternPalette`（深蓝 #101D2B/铜金 #A97935）已删除。旧仙武水墨路径（非西幻分支）原样保留——**无双入口**，回退见 §7。
- 皮肤验收入口：`Godot_v4.7.2-stable_mono_win64_console.exe --path D:\proj\iml\iml res://scenes/dev/dev_test_scene.tscn -- --dev-action=ui-skin-acceptance`，前置 `APPDATA=XDG_DATA_HOME=IML_DEV_USER_ROOT=临时根`（运行器：`D:/proj/iml/.investigation/scripts/run-ui-skin-acceptance.ps1`，`-Windowed` 出截图）。

## 2. 变更清单（皮肤层）

| 类别 | 文件 | 内容 |
| --- | --- | --- |
| 新增·令牌+主题 | `src/Game.Godot/UI/Theme/WesternTheme.cs` | 独立取值令牌（石板 #10131B/#171C26/#1F2632、羊皮纸 #E8DCC3/#D9C9A8、铜金 #B08D57/#D4B478/#8F6F3F、奥术 #5FA8D3/#3D6E8F、状态 #7FA86B/#D2A24C/#B4483E、文字四级 #EFE8D8/#B9B0A0/#6E675C/#D4B478）+ 全控件主题构建（Button 五态/LineEdit/TabBar/TabContainer/CheckBox/Slider/Scroll V+H/ProgressBar/Tooltip/ItemList/PopupMenu/分隔线/文本色/程序化勾选与滑柄图标/对比度计算）。所有样式盒带 meta `jyxr_western_skin` 供验收断言 |
| 修改·主题入口 | `src/Game.Godot/UI/Theme/InkTheme.cs` | 西幻分支改消费 WesternTheme；删除硬编码色；`FontPath` 从不存在的 LXGW 改为 HarmonyOS（`assets/font/HarmonyOS_SansSC_Medium.ttf` 实测在库） |
| 修改·换皮 | `src/Game.Godot/Assets/ApiGeneratedAssets.cs` | ①TextureButton 宽按钮（button_normal/button_blue 语义）改为清空贴图 + `WesternSurface` 覆盖面（`WesternTheme.GetWideButtonOverlayStyle` 五态：normal/hover/pressed/focus/disabled 各自可辨，纹理优先、平面回退）；②方形槽件/关闭钮四态各用不同切片（旧实现 hover=disabled=normal 同图）；③未命中名称映射的遗留占位 TextureRect 兜底（方形→icon_frame、宽→panel、细条遮罩→隐藏并清纹理） |
| 修改·硬编码收敛 | `src/Game.Godot/UI/MainMenu/MainMenu.cs` | 主菜单自绘按钮 11 处硬编码色收敛为 WesternTheme 令牌（与全项目 TextureButton 宽按钮共用同一覆盖面） |
| 修改·主题覆盖 | `src/Game.Godot/Map/MapScreen.cs` | `_Ready` 补 `InkTheme.ApplyTo(this)`（生产路径原来只有纹理换皮、无主题） |
| 修改·主题覆盖 | `src/Game.Godot/UI/MainMenu/AssetPreviewPanel.cs` | `_Ready` 西幻激活时自换皮（素材预览屏原来不吃全局主题） |
| 修改·自换肤 | `src/Game.Godot/UI/System/SaveSlotCard.cs` | 卡片 `_Ready` 清场景旧 stylebox 覆盖 + 自换肤（系统面板内嵌 4 卡与存档选择弹窗共用） |
| 修改·布局裁切 | `scenes/ui/inventory_panel/inventory_panel.tscn` | 分类列定宽（不再与格子区重叠）、ScrollContainer 右缘内收、GridContainer columns 6→3（第三列不再被裁） |
| 修改·布局裁切 | `scenes/ui/shop_panel/shop_item_box.tscn`、`scenes/ui/inventory_panel/inventory_item_box.tscn` | 旧竖条布局把图标/名称压进 12px 左条（图标完全不可见）；改为图标入框居中、名称底部横排、数量右上、稀有度竖带保留 |
| 修改·可读性 | `scenes/ui/battle/battle_settlement_panel.tscn` | 删除 4 处为旧亮底设计的深棕 `font_color` 覆盖（暗金文字在深石板上对比不足），落回主题 TextPrimary |
| 修改·布局裁切 | `scenes/ui/system_panel/system_panel.tscn` | SettingsVBox `grow_horizontal` 2→1（设置 8 项不再左溢出屏幕被裁） |
| 数据·映射 | `data/visual-theme.json` | `theme.western.*` 新增/重定向 28 条到 `assets/art/western/ui_kit/*`；**补上 `theme.western.stamina_bar`**（InkTheme 旧引用但映射缺失=耐力/气力条无主题填充的缺陷修复） |
| 交付·纹理 | `assets/art/western/ui_kit/`（27 张 PNG） | AI atlas 分格产物（可导入，无 .gdignore） |
| 验收·dev action | `src/Game.Godot/Dev/UiSkinAcceptanceDevAction.cs` + `DevTestScene.cs` switch | `--dev-action=ui-skin-acceptance`：行为断言 + 逐屏截图矩阵 |

## 3. 图像生成与预算

| 项 | 结果 |
| --- | --- |
| 免费核实 | `GET /v1/models`（免费）：`gpt-image-2.6` 在列；`GET /v1/balance`（免费）：接入前 39 分 |
| 收费生成 | **2 次、共扣 13 分（39→26）**：Atlas A 框件 1536 档 8 分、Atlas B 槽件 1024 档 5 分（与 2026-11-15 批次实测价一致：1K=5、2K=8），≤30 上限、无未知价预留 |
| 幂等 | 首轮提交后 16 分钟轮询超时（任务记录查询不到但**已扣费**，与上批相同服务端语义）；按**同一 client_task_id 幂等重读**取得结果，未换 id、未重复扣费（余额差额 13 分精确对账）。task id：`iml-west-ui-a1-321c4caecc2d4639b8a18e67f36cd627`、`iml-west-ui-b1-c4fe54bcad944001ac1141ba559b3a48`；回执目录 `artifacts/western-ui-audit-20261116/receipt/`——初版回执内嵌带签名的下载 URL，**复核发现后已整体重写脱敏**（签名 URL 全省略为 `<signed-url-omitted>`，仅保留 task id/model/尺寸/时间线/字节/SHA-256；目录内 grep 无 sig=/sk-/Bearer 残留）。无 API Key。 |
| 提示词 | 本批原创 UI kit 提示词（归档 `generation/payload_atlas_*.json`）：严格无文字/数字/符号、平直可九宫格、明确区域与边距（内容 68-78%、边距≥24px）、transparent 背景；未上传任何仓库/用户数据 |
| 实际输出 | gpt-image-2.6 实际输出 A=2508×2508、B=1254×1254（非请求尺寸）——按实际尺寸校准：A 以 4×4×627 直切，B 单次统一归一化 1024 后 4×4×256（沿用上批口径） |

## 4. 本地加工（零 Provider）

- 分格/归一化：`.investigation/scripts/slice_ui_kit.py`（新增，零网络零模型）：4×4 固定分格 → 低 alpha 去色污染（8≤alpha<48 的 RGB 取邻近实色均值）→ alpha==0 强制 RGB=0 → trim 到内容 bbox+6px → 面板/对白/条/按钮/tab 原生分辨率，槽件类统一 0.5 缩放（无生拉变形）。
- **问题生成物拒绝**：Atlas B 格 11 `selection_glow`（中心黑噪+洋红边）**拒绝硬接**，由脚本程序化生成发光框替换（`make_selection_glow`），审计 JSON 记录 `ai_rejected`。
- 归一化收尾：全部 27 张跑 alpha 卫生（edge halo 清零），随后 Forge 复检全 PASS。
- Forge（绝对路径 `C:/Users/Admin/AppData/Local/GameSpriteForge/bin/forge.cmd`，v0.7.7，doctor ok，未用 `forge generate`）：
  - `source inspect`：19 张交付 PNG 全 PASS（`touchesEdgeAlpha1/32=false`、`transparentPixelsWithRgb=0`），探针 JSON 存 `forge-verification/probe-json/`；
  - `plan prepare-static`（10 张槽件 icon_set，canvas 128）：`providerRequestEstimate=0, maximumProviderRequests=0` → `plan execute --wait` job `ebb35079-e11b-4cc2-b3ae-d131a7d36d4b` **succeeded/exported**；
  - `pack validate` → `{"valid":true}`；gsfpack 副本在 `forge-verification/prepare_static/`。

## 5. 验收（本次实际执行）

### 5.1 行为断言（headless，隔离临时用户根）

命令：`powershell -NoProfile -ExecutionPolicy Bypass -File D:/proj/iml/.investigation/scripts/run-ui-skin-acceptance.ps1`（内部：临时根 → `--headless --import` → `--headless … --dev-action=ui-skin-acceptance`）。
**结果：exit 0，179 PASS / 0 FAIL（179 条断言各打印一次；窗口化运行另含 40 条 screenshot-saved 断言，合计计数 219），`UI_SKIN_ACCEPTANCE_OK`。** 断言覆盖：主题激活；Button normal/hover/pressed/focus/disabled 五态带皮肤标记且 token 两两不同；Panel/LineEdit/TabBar/TabContainer/ScrollBar(V+H)/Slider/ProgressBar/Tooltip/ItemList/PopupMenu/分隔线全部有主题 stylebox；CheckBox/Slider 图标在位；对比度 TextPrimary≥7:1、TextSecondary≥4.5:1（对 SlateDeepest）；`theme.western.stamina_bar` 可解析；16 个物品语义 ID 图标链非占位符；40 屏逐屏 Instantiate→皮肤应用→根主题来自 WesternTheme→子树零占位符（HUD/Toast/HintBox/确认框/对话/选项/主菜单/四问询/地图/MUD/队伍/角色/背包/商店/储物箱/英雄/日志/系统/存档槽/内容中心/任务/炼造/家园/坐骑/副本/活动/图鉴/修炼/世界地图/出战选择/素材预览/结算/战报/失败/通关/战斗）。

### 5.2 截图断言（窗口化，真实渲染）

同 dev action 非 headless：运行时强制切回 **1080×1920 设计分辨率窗口**（project.godot 为 mode=2 最大化，宿主屏幕会把窗口压成 ~1024×697，脚本/动作内程序化矫正，不改仓库配置）→ 逐屏 ≥3 帧后 `GetViewport().GetTexture().GetImage().SavePng()` → 40 张 PNG（`user://ui-skin-probes/` 隔离临时根，副本 `artifacts/western-ui-audit-20261116/godot-probes/`）。**全部 40 张已逐张 Read 目检**（非仅统计）。代表性结论：

| 屏 | 观察（1080×1920 实拍，收尾轮修复后终版） |
| --- | --- |
| 主菜单 | 金标题+描边 ✓；4 按钮（启程/追忆/抚琴/素材预览）铜板覆盖面 ✓；背景仍 craftpix 浮空城堡（场景背景不属本批，见 §8） |
| HUD | 顶栏石板九宫格 ✓；**地图名/时钟/银两/金锭计数经去重叠后各自独立可读** ✓；头像框/系统四钮 ✓（截图仍含 dev 场景自身状态文字叠印，生产主入口无此覆盖） |
| 对白/选项 | 对白框石板+头像框+跳过 ✓；选项大板 9-slice 大尺寸干净、焦点态（奥术青边）与铜板选项并存可辨 ✓ |
| 背包 | 分类列定宽独立、与格子区无重叠 ✓；3 列×物品格（金框+图标+名称+数量）完整不裁 ✓ |
| 商店 | **竖屏适配后 4 件商品（小还丹/大还丹/冬虫夏草/大蟠桃）3 列全部可见**，分类列独立、快速买入独立 ✓；买入 disabled 灰/卖出铜金选中态可辨 ✓；掌柜立绘在竖屏无版位已隐藏（素材保留） |
| 储物箱 | **同款竖屏适配后 12 项物品 3 列可见**（滚动可见全部 25 项）+存入钮+取出/离开/存入五态可辨 ✓；第 4 行名称被滚动底缘半裁（滚动可见）与两行名压存入钮为小残余 |
| 战斗 | 战斗真实运行至结算（arena_三吃一 自动战斗即完）；"战斗胜利"结算板+确定钮 ✓；结算文字已改浅色可读 ✓（棋盘背景按边界不生成） |
| 出战选择 | 角色卡金框+选中角标+部署 disabled 态 ✓ |
| 系统 | 设置 8 项完整可见（grow 修复后）✓ 勾选图标/滑杆铜柄/2倍 ✓；右侧三导航钮 ✓ |
| 存档槽弹窗 | **4 卡铜金 2px 边框+石板底（WesternTheme 五态覆盖面）**、卡宽收进 2 列布局、标题浅色、删除红字完整 ✓；卡内头像底座深色残留为已记录瑕疵 |
| 头像选择 | **网格 5→2 列+滚动区加宽后全部槽位完整可见（此前第 3 列被裁成 20px 竖条、第 21 槽半框）**，空心金框小尺寸九宫格不压扁 ✓ |
| 掷属性 | 属性行金框+数值完整（第三列在 1080 竖屏仍贴右缘裁切——预存横屏三列布局，列内容 min 宽超容器，二批重排，见 §8）；左上角色名与等级列叠字为预存 ✓ 重置/确定 ✓ |
| 图鉴 | 列表/搜索/详情完整，**详情右缘不再裁切、条目计数 49/49 独立锚定到关闭钮左侧**（不再被压）✓ |
| 英雄 | 宗门/道德/好感三行进入面板内（1920 基准副标题锚点已改竖屏）✓；三铜牌为 TabContainer TabBar 全宽正常形态 |
| 家园 | 10 行建筑+升级按钮完整（内容区右移出框带）✓；首行与等级行轻微叠（可读，残余） |
| 炼造 | 等级/经验/丹方详情/产出/材料/成功率全部入板 ✓（RecipeContainer 收进面板+grow 修复） |
| 坐骑/副本/活动 | 条目/空态文本完整入板（60/-1220 横屏容器已收进面板内缩区）✓ |
| 日志/Toast | 标题与空态文字、toast 消息**改浅色后对比可读** ✓（原纯黑字压深石板） |
| 素材预览 | 工作台正常（分类/搜索/预览/操作排）；**world_map 叠印已由夹具关闭面板消除** ✓；右上信息条右缘裁切为预览台横排布局残余（功能可用） |
| 任务/MUD/世界地图/内容中心 | 空态/列表/快捷入口可读 ✓ |

人工核对 2 条（按方案）：①无裁切/重叠——背包、商店、系统等历史裁切点已修，残余见 §8；②选中/禁用/焦点可辨——卖出/取出选中铜金、买入/前往/出战 disabled 灰、story_choice 焦点奥术青边、hover 态经主题断言五态两两不同（本环境无真实鼠标能力，hover 焦点截图来自主题断言+默认焦点态渲染，**非鼠标人工目检**）。

### 5.3 收尾轮（复核反馈后）修复清单

| 问题（复核指出/实拍确认） | 修复 | 文件 |
| --- | --- | --- |
| `ResolveTextureRectSkin` 对未入树节点调 `GetPath()` 报引擎 ERROR 刷屏（40+ 条/次） | `IsInsideTree()` 守卫，未入树仅按节点名匹配；复跑 stderr 该错误 **0 条** | `src/Game.Godot/Assets/ApiGeneratedAssets.cs:219` |
| 回执内嵌带签名下载 URL，"URL 脱敏"表述不实 | 回执整体重写脱敏（签名 URL 全省略），grep 无 sig= 残留 | `artifacts/western-ui-audit-20261116/receipt/*.json` |
| 存档卡平涂无框、副标题暗红低对比、卡 650×2 列溢出左缘裁切 | SaveSlotCard 自换肤叠加 WesternTheme 宽按钮五态覆盖面（铜金 2px 边）；卡 min 650×295→420×250；标题/副标题改浅色；Checkbox 区加宽 | `SaveSlotCard.cs`、`save_slot_card.tscn`、`save_slot_selection_panel.tscn` |
| HUD 顶栏地图名与时钟、金锭图标与计数互叠 | MapLabel 移左区、时钟带收窄 ±175、银/金计数锚点右移出图标带 | `scenes/ui/hud/hud.tscn` |
| 图鉴详情右缘裁切、"49/49"压关闭钮 | margin_right 60→260；计数 Label 从 header 拆出独立锚定（594..820） | `src/Game.Godot/UI/Codex/CodexPanel.cs` |
| 炼造/家园/坐骑/副本/活动/任务内容容器 60/-1220 横屏基准溢出面板外、`grow_horizontal=0` 向左扩展致左缘裁切 | 容器收进面板内缩区（132/-88）、六面板 grow 0→1（向右扩展） | `alchemy/home/mount/dungeon/activity/quest_panel.tscn` |
| 炼造配方区与结果区叠印 | RecipeContainer 下移 | `alchemy_panel.tscn` |
| 日志标题/空态、Toast 消息纯黑字压深石板不可读 | 改浅色令牌 | `journal_panel.tscn`、`autoload/ui_root.tscn` |
| 商店 1920 横屏布局压成窄竖列仅 1 件可见、分类列与快速买入叠印、掌柜占位 | 竖屏适配：分类列定宽左置、商品区 3 列铺满、快速买入独立、掌柜竖屏隐藏（素材保留）、空态文字浅色 | `scenes/ui/shop_panel/shop_panel.tscn` |
| 素材预览截图被未关闭的 WorldMapPanel 叠印 | dev action 截 asset_preview 前 CloseMainPanel/ClosePopupPanel | `UiSkinAcceptanceDevAction.cs` |
| 背包第 3 列被面板右缘裁切、分类列叠格子 | 分类列定宽、ScrollContainer 右缘内收、GridContainer columns 6→3 | `inventory_panel.tscn` |
| 英雄宗门/道德/好感列 1920 基准锚点左溢出板外 | 页副标题锚点改竖屏（-300..140） | `scenes/ui/hero_panel/hero_panel.tscn` |
| 验收夹具：注入物品 toast 撞进无关截图 | 截图期间 SetToastSuppressed(true)，toast 屏单独放开；演示物品注入时点与日志 | `UiSkinAcceptanceDevAction.cs` |

修复后复核：headless exit 0 / 179 PASS / 0 FAIL；窗口化 1080×1920 重拍 40 张并逐张 Read（save_slots/商店/HUD/图鉴/英雄/炼造/家园/坐骑/副本/活动/日志/Toast/素材预览/掷属性均按上表核对）。

### 5.4 第二轮复核（二次反馈）修复清单

| 问题（二次复核指出） | 修复 | 文件 |
| --- | --- | --- |
| battle_report：'Replay: session missing.' 单字符竖排柱、条目标题被暗橙日期压叠、'共 1 场战斗'幽灵字、§5.2 静默省略该屏 | 全部文字深棕→浅色令牌；`_replayStatusLabel` 从回放按钮 HBox 拆出独立行（26px）；§5.2 补 battle_report 行 | `battle_report_panel.tscn`、`BattleReportPanel.cs` |
| select_head 第 3 列头像框裁成 20px 竖条（6 框不可用）+第 21 槽半框未披露 | HeadContainer columns 5→3→**2**、ScrollContainer anchor 0.0958..0.7406→0.05..0.95；§8 补披露 | `select_head_panel.tscn` |
| §5.2 储物箱 '25 项 ✓' 与实拍 4 项窄竖列矛盾、chest 未获适配且 §8 披露被收回 | chest 同款竖屏适配（分类列/商品区 3 列/掌柜隐藏/空态浅色）；§5.2 储物箱行按终版实拍重写并保留披露 | `chest_panel.tscn` |
| toast 抑制不挡已显示实例：toast 盖 confirm_dialog 确定/取消、盖 main_menu 追忆钮；cultivation 被 CodexPanel 残片污染 | 截图前 `HideLiveToast()` 隐藏存活 toast（toast 屏除外）；cultivation 前 CloseMainPanel/ClosePopupPanel | `UiSkinAcceptanceDevAction.cs` |
| HUD 地图名（长地图名）与时钟带互叠（地图名溢出 220px 容器） | MapLabel 移至最左左对齐+`clip_text` 截断 | `scenes/ui/hud/hud.tscn` |
| inventory 半透明"全部 25 项"幽灵标签叠在格子区 | Header offset_bottom -903→-1620（高 888→171 顶条）+ 左缘右移 | `inventory_panel.tscn` |
| input_name 确定钮压住 LineEdit 文本、黄标题字号 100 溢出面板左缘 | 标题字号 100→54、输入框加宽（0.10..0.90）、确定钮移至输入框下方 | `input_name_panel.tscn` |
| world_map [City]/[Sect] chips 出板左缘、ZoneInfoLabel 与 chips 交叠 | ZoneList 收进面板内缩区（132/-708）、ZoneInfoLabel anchor 左移 0.64 | `world_map_panel.tscn` |
| 回执 prompt_chars 漂移（重写时误写 2296/2146） | 从 payload 原文重算：A=2894、B=2580，prompt_sha256 同步重算；时间线注释补记（首次提交 04:04:49 服务端 created_at、幂等重读下载 ~12:22） | `receipt/*.json` |

修复后复核：headless exit 0 / 179 PASS / 0 FAIL；窗口化 1080×1920 重拍 40 张逐张 Read——battle_report（浅色+独立状态行+无压叠）、select_head（2 列全可见）、chest（12 项 3 列）、confirm_dialog/main_menu（toast 残留消除、确定/取消与追忆钮完整）、map_screen（地图名截断不叠）、world_map（chips 入板）、inventory（幽灵标签消除）、cultivation（codex 残片消除）、input_name（钮下移不压输入）。

## 6. 屏幕覆盖清单（逐屏写明）

方案 screens 40 项全覆盖（矩阵名→屏）：hud=HUD；story_dialogue/story_choice=剧情对白/选项；toast/hintbox/confirm_dialog=Toast/HintBox/确认弹窗；main_menu=主菜单；asset_preview=素材预览；select_sect/input_name/select_head/roll_stats/talent_select=开局问卷 5 屏；map_screen=地图；mud_panel=MUD；party_panel/character_panel/inventory_panel/shop_panel/chest_panel/hero_panel/journal_panel/system_panel/save_slots/content_hub=队伍/角色/背包/商店/储物箱/英雄/日志/系统/存档槽/内容中心；quest/alchemy/home/mount/dungeon/activity/codex/cultivation/world_map=任务/炼造/家园/坐骑/副本/活动/图鉴/修炼/世界地图；combatant_select/battle_screen/battle_settlement/battle_report=出战/战斗/结算/战报；gameover/gamefin=失败/通关。孤儿场景 `character_summary_panel.tscn`（全仓 0 引用）不在覆盖范围（与方案一致）。

## 7. 预算、审计与回退

- 预算：本批收费 13 分（39→26），全程仅 2 次生成调用、无重出；`docs/architecture/western-assets-integration.md §1` 的 111 分为上批历史值，本批开始时免费实测为 39（差额为两次会话间的其他消耗，本批未动）。
- 审计目录：`artifacts/western-ui-audit-20261116/`（带 `.gdignore`，`.gitignore` 已含 artifacts/）：`pre-edit-*`（visual-theme.json/game-config.json/manifest.json/theme tres/InkTheme/ApiGeneratedAssets/MainMenu/DevTestScene/MapScreen/shop_item_box/inventory_item_box 原件）、`RESTORE.md`（分步回退）、`generation/`（payload+切片映射）、`receipt/`（幂等回执）、`processing/`（归一化中间件+切片审计）、`forge-verification/`（inspect/prepare/validate 全记录）、`godot-probes/`（40 张截图）。
- 回退（可逆，详见 RESTORE.md）：拷回 pre-edit 文件 → 删除 WesternTheme.cs/UiSkinAcceptanceDevAction.cs/ui_kit 目录 → 重建。旧仙武资源全程未删除（ink_wash_theme.tres、ui.zhaoye.* 表、旧 western 贴图保留），`data/visual-theme.json` 被 retarget 的 13 个旧映射可逐条拷回。

## 8. 限制与未覆盖（如实）

1. **不宣称"所有 UI 视觉已完成"**：皮肤层（板面/按钮/槽/条/文字/状态）已统一并验收；以下为记录在案的残余：
   - **主菜单背景**仍为 craftpix 粉彩卡通城堡、地图背景为旧场景贴图——场景背景/立绘属"背景场景"边界，本批不生成（棋盘背景同样未生成）；商店掌柜立绘在竖屏无版位已隐藏（素材保留）。
   - **系统面板内嵌 4 张存档卡**：文字互相重叠（卡已换肤，容器为预存叠放布局）——二批处理。
   - **战斗棋盘截图未取得**：arena_三吃一 在 20 帧内自动打完进结算，battle_screen.png 拍到的是结算态；棋盘皮肤以 combatant_select/结算板佐证。
   - 内容层预存异常（非皮肤、未修）：`SelectSectScreen._Ready` 在西幻内容包下抛 "No selectable sect definitions"、`TalentSelectPanel._Ready` NRE（stderr 记录）→ 两屏为壳正常、内容空的截图。
   - **掷属性/角色面板属性三列第三列在 1080 竖屏贴右缘裁切**：attribute_tab 三列（图标+名+值）min 内容宽 > 竖屏容器，两轮收窄容器未消除（溢出源为列内容），需二批重排列内结构；左上角色名与等级列叠字为预存。
   - 家园首行与等级行轻微叠（可读）；素材预览右上信息条右缘裁切（预览台横排布局，功能可用）；save_slots 卡内头像底座深色残留。
   - select_head 第 21 槽半框为滚动视口底缘裁切（滚动可见，非素材缺陷）；combatant_select 角色名竖排贴边、content_hub 明细窄列——既有问题记录，二批。
   - battle_report 详情板底缘有来源未定位的浅灰 "Battle report" 裁切字（不遮任何交互控件，源码/场景 grep 无该文本命中，披露待查）。
   - inventory 首行物品名两行时与存入/价格行贴近（第 3 行"牛黄解毒片"名称第二行压"存入"小钮上缘）——小残余记录。
   - 坐骑面板首条目（云行驹+马厩 Lv.1 行+描述三行）横跨面板左上缘、第 2/3 条目完整——首块布局残余，随二批与掷属性第三列一并重排。
   - 活动面板首块"签到"钮压"每日签到"标题、"每日登录一次/日常活跃度"两行交错——首块布局残余，随二批重排。
   - quest/mud 内层黑色 Panel 为场景自带 stylebox 覆盖（非占位纹理），未批量强替。
2. **无鼠标能力**：hover/focus 的真人目检不可行；以主题五态断言 + 默认焦点渲染 + 信号层验证替代，报告中明确标注为非鼠标人工目检。
3. 收费模型 gpt-image-2.6 不保证输出请求尺寸（本批实测 2508/1254）——已按实际输出校准，后续批次沿用。
4. Release 门禁：本批新增纹理在 `assets/art/western/ui_kit/`（非 manifest 审核路径）、manifest.json 未改动——不触发候选/审核流程；若后续把 ui_kit 收进 manifest 审批体系，按既有流程另行提交。

## 9. 审查与回归记录（三轮闭环）

| 轮 | 结果 | 摘要 |
| --- | --- | --- |
| 第 1 轮复核 | 否决 | 主干（主题/40 屏接线）成立，但 §5.2 多屏结论与实拍矛盾、回执签名 URL 未脱敏、GetPath 错误刷屏、多处布局裁切/低对比未修——收尾轮（§5.3）逐项处置 |
| 第 2 轮复核 | 否决 | ①-④项主干修复经独立复跑确认，但 battle_report 未修未披露、select_head 第 3 列未披露、储物箱 §5.2 失实、toast 残留盖关键控件、4 处残余未披露、回执 prompt_chars 漂移——第二轮收尾（§5.4）逐项处置 |
| 第 3 轮复核 | **批准（approved）** | 独立运行器复跑（隔离临时根，不覆写交付证据）：build 0 错误、dotnet test 全量 970/0、headless exit 0/179 PASS/0 FAIL/GetPath 错误 0、窗口化 1080×1920 exit 0/219 PASS/0 FAIL/40 张 PNG 逐张 Read；§5.4 八项修复逐一证实；manifest/game-config/project.godot 与 pre-edit 备份 sha256 逐字节相同；收费 2 个 client_task_id 各一次 submit（13 分≤30）；回执脱敏 0 残留；结论"批准本批接入" |

回归记录（宿主脚本三轮全过）：`dotnet build` 第 1/2/3 轮均 0 警告 0 错误；`dotnet test` 全量 970 通过/0 失败（Game.Tests 959 + StoryDsl.Runtime 9 + StoryDsl.DetectiveConsumer 2）×3 轮。

授权与审核限制说明：①本批的"直接替换授权"来自任务指令原文（用户在启动本工作流时明确授权替换问题临时 UI），审查以独立复跑+逐张看图作为质量裁决，无任何伪造人工 approval；②`assets/art/zhaoye/manifest.json` 全程未改（`status: candidate`/`visualReview: pending` 等审核状态字段原样），本批皮肤资产走 `data/visual-theme.json` 主题映射（数据文件，不经 manifest 审核体系），审批系统未做任何改动；③`assets/art/western/ui_kit/` 不在 manifest 体系内，Release 构建下该目录仍可导入并经主题映射生效（如未来需要纳入审核，按既有流程另行提交）。
