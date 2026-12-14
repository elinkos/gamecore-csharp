# 西幻素材接入报告（western_divine_demon 批次：物品图标图集 + shadow_malice 命中特效）

日期：2026-11-15。状态：**已接入并经真实运行时验收**（用户已明确授权"直接接入替换问题临时资源"，本批不伪造人工审核记录，详见 §6）。2026-11-15 复检会话已补齐 Forge 本地机检（§7）；该复检不改本批历史事实，仅更正 §1/§4 原先"Forge 未安装"的不实表述（Forge 当时已安装、本批未调用）。

## 1. 范围与结果

| 项 | 结果 |
| --- | --- |
| 收费生成 | **2 次**（图标图集 1 次 + 命中特效 1 次），**共扣 13 积分**（124→119→111，≤30 预算内；1K 档 5 分、2K 档 8 分） |
| 模型 | `gpt-image-2.6`，`background=transparent`（实际可用模型经 `GET /v1/models` 免费核实，来源 `note.csci.cc/tu` 配置页，凭据仅内存使用） |
| 批次A 图标 | 原生 1254x1254 → 单次统一归一化 1024x1024 → 4x4 固定分格 → 16 个 256x256 straight-alpha 图标，全部落位 |
| 批次B 特效 | 原生 2508x2508 → 合同变换 1536x1536（4x4x384、内容统一缩放 0.86）→ 替换 `skill_fx.shadow_malice` |
| 接线 | `data/visual-theme.json` +16 行；`assets/art/zhaoye/manifest.json` 仅 `skill_fx.shadow_malice` 1 个条目更新 |
| 验收 | 隔离临时 user 根内 Godot 4.7.2 headless 真实游戏入口 `--dev-action=western-assets-acceptance` 全部 PASS（exit 0） |
| 回滚 | 旧 sheet 原件未删；pre-edit 双 JSON 备份 + 恢复说明在 `artifacts/western-assets-audit-20261115/RESTORE.md` |

未做（与边界一致）：不碰 `data/worldview.json`、`data/story/**`、`forge_first_batch_001` 批次目录、其余 150 条 manifest 条目、全部游戏文本；不 git commit/push；未输出任何 Key/签名 URL；本批会话未调用任何 Forge 命令（含 generate），本地加工用既有零 Provider 脚本，见 §4。（更正 2026-11-15 复检：本节原句"Forge CLI 本机未安装"**不实**——Forge 已于 2026-11-14 安装于绝对路径 `C:\Users\Admin\AppData\Local\GameSpriteForge\bin\forge.cmd` 且从未卸载；本批"未调用 Forge"是事实、予保留，但原因并非未安装。复检补验见 §7。）

## 2. 实际接入位置（代码链证据）

### 2.1 图标（16 个物品语义 ID → western pack icons）

- 语义 ID 定义：`data/items.json` 的 `picture` 字段（30 个物品，24 个去重 picture 值中本批覆盖 16 个）；`data/shops.json` 商品以 `contentId` 引用物品（如 新手村.杂货店 → 小还丹/大还丹/冬虫夏草/大蟠桃），商店/图鉴/装备界面同链复用。
- 解析链：`AssetResolver.LoadTextureResource`（`src/Game.Godot/Assets/AssetResolver.cs:160-179`，无映射时最终落占位符 `button_nine_slice.png`，占位符常量 `AssetResolver.cs:18`）优先查主题映射 `VisualThemeCatalog.TryResolveTexture`（`src/Game.Godot/Assets/VisualThemeCatalog.cs:21-37`；主题文件 `VisualThemeCatalog.cs:13`；激活条件 `visualThemeId=western_divine_demon`，`VisualThemeCatalog.cs:17-19`）。`data/game-config.json` 已设 `"visualThemeId": "western_divine_demon"`，主题默认激活。
- 新增映射：`data/visual-theme.json` textures 段 +16 行（先例：`visual-theme.json:33` 第三灯灯匣 → western pack），格序与 `物品.*` 语义一一对应：
  1. 物品.小还丹 → `potion_lesser_healing.png`（红玻璃小瓶黄铜十字盖；新手村.杂货店/洛阳.商店.新手等 5 店在售）
  2. 物品.大还丹 → `draught_greater_healing.png`（金饰高瓶；3 店在售）
  3. 物品.止血草 → `herbs_healing_salve.png`（蜡封药膏+草束）
  4. 物品.冬虫夏草 → `jar_apothecary_reagent.png`（西式药剂罐）
  5. 物品.大蟠桃 → `relic_blessed_fruit.png`（圣髯盒金果）
  6. 物品.水晶 → `charm_crystal.png`（切面蓝晶坠）
  7. 物品.戒指4 → `ring_demon_sigil.png`（恶魔符文戒）
  8. 物品.乌蚕衣 → `tunic_demonweave.png`（黑魔织软甲）
  9. 物品.木刀 → `sword_wooden_waster.png`（练习木剑）
  10. 物品.阔剑 → `sword_knightly_broad.png`
  11. 物品.斩龙刀 → `blade_frost_rune.png`（寒霜符文刃）
  12. 物品.镇岳棍 → `staff_mountain_war.png`（铁箍战棍）
  13. 物品.黄金重甲 → `cuirass_gilded_plate.png`（圣纹金甲）
  14. 物品.盔甲 → `armor_heavy_knight.png`（重骑士甲）
  15. 物品.女衣1 → `gown_enchanted_noble.png`（星夜贵族裙）
  16. 物品.衣服8 → `robe_dreamweave.png`（幽梦法袍）
- 游戏可见消费点（全部经 `AssetResolver.LoadTextureResource(Definition.Picture)`，即 §3 验收直接验证的同一函数）：
  - 背包：`src/Game.Godot/UI/Inventory/InventoryItemBox.cs:83`
  - 商店：`src/Game.Godot/UI/Shop/ShopItemBox.cs:135`
  - 装备栏：`src/Game.Godot/UI/Character/CharacterEquipmentBox.cs:66`
  - 图鉴：`src/Game.Godot/UI/Codex/CodexPanel.cs:509-516`（`item.Picture`/`equipment.Picture` 进 CodexEntry）
  - 预览面板：`src/Game.Godot/UI/MainMenu/AssetPreviewPanel.cs:865-866`

### 2.2 命中特效（skill_fx.shadow_malice 替换）

- manifest 条目 `assets/art/zhaoye/manifest.json`（原 `:4685-4728`）：`path` → `assets/art/generated/world_packs/western_divine_demon/skill_fx/shadow_malice.png`，`sha256` → `5835bd04b507ff327fbfbd92d2fc612895a5675b15d8968604dbd74620afc8c8`，`assetVersion` 1→2，`status` 保持 `candidate`，`visualReview` 保持 `pending`（notes 如实记录 AI 检查与临时授权，见 §6），`animation` 合同不变（384x384、16 帧、4x4、16fps、pivot(192,192)、impactFrame 8、blend alpha、非循环）。
- 运行时切片：`AssetCatalog.LoadSkillAnimation`（`src/Game.Godot/Assets/AssetCatalog.cs:292-345`）按 manifest 动画元数据把 sheet 切成 16 张 AtlasTexture；条目运行时资格 `AssetCatalog.IsRuntimeEligible`（`AssetCatalog.cs:128-139`）——默认 catalog `AllowNonApprovedAssets = OS.IsDebugBuild()`（`AssetCatalog.cs:17-21`），dev 构建下 candidate 可用，Release 才要求 approved。
- 播放链：技能无专署动画时预载默认 `skill_fx.shadow_malice`（`src/Game.Godot/Assets/BattleAssetPreloader.cs:44-47`；公共预载清单 `AssetResolver.cs:26-39` 含 shadow_malice）→ 战斗表现 `BattleSkillPresentationContext.cs:84` → `BattleBoardView.PlaySkillImpactAsync`（`src/Game.Godot/UI/Battle/Widgets/BattleBoardView.cs:260-281`）→ `AssetResolver.LoadSkillAnimation`（`BattleBoardView.cs:274`）→ `AssetCatalog.TryGetSkillAnimationEntry`（`AssetCatalog.cs:347-352`；未识别技能名回退 shadow_malice 的映射在 `AssetCatalog.cs:418-444`）。技能 cast 上下文构造于 `src/Game.Core/Battle/BattleSkillCastInfo.cs:26`。
- 预览面板：`src/Game.Godot/UI/MainMenu/AssetPreviewPanel.cs:1214-1230`（SkillEffect 类目经 `LoadSkillAnimation` 播放）。

## 3. 验收（本次实际执行）

### 3.1 真实运行时验收（新增 dev action，模式沿用既有 battle-host-acceptance）

- 新增 `src/Game.Godot/Dev/WesternAssetsAcceptanceDevAction.cs` 与 `DevTestScene.cs` switch 的 2 处接入（`--dev-action=western-assets-acceptance`）。这是本批唯一的源码改动（验收工具，非内容/审核系统改动）。
- 命令：`Godot_v4.7.2-stable_mono_win64_console.exe --headless --path D:\proj\iml\iml res://scenes/dev/dev_test_scene.tscn -- --dev-action=western-assets-acceptance`，进程前置 `APPDATA=XDG_DATA_HOME=IML_DEV_USER_ROOT=<临时根>`（隔离模式与 `scripts/run-battle-host-acceptance.ps1`、`PreviewGameBootstrap.EnsureIsolatedUserRootForDevAction`（`src/Game.Godot/Bootstrap/PreviewGameBootstrap.cs:54-79`）一致；真实用户目录零写入，运行器脚本 `D:/proj/iml/.investigation/scripts/run-western-acceptance.ps1`）。
- 结果（exit 0，全部 PASS）：
  - 主题激活；16 个 `物品.*` 均验证了完整链：ContentRepository 实际物品定义引用该 picture → VisualThemeCatalog 命中 → `AssetResolver.LoadTextureResource` 返回主题纹理（路径在 `western_divine_demon/icons/items/`、非占位符、256x256）。
  - `skill_fx.shadow_malice`：manifest 条目 path=西幻新 sheet；文件字节 SHA-256 与期望一致；sheet 经 `AssetCatalog.Load` 为 1536x1536；`LoadSkillAnimation` 产出 16 帧、全部 AtlasTexture region 为 384x384 行主序。
  - `AssetResolver.PreloadCommonPresentationAsync`（战斗预载清单，含 shadow_malice）在真实场景节点内完成。
  - 运行时探针 PNG（`texture.GetImage()`，即导入管线解码结果）落隔离 user 根，已归档 `artifacts/western-assets-audit-20261115/godot-probes/`（17 张）；目检与源图一致（透明、无串色、格序正确）。
- 未以预览 .tres 加载代替：以上全部走 `AssetCatalog.Default`/`AssetResolver`/`VisualThemeCatalog` 生产静态入口。

### 3.2 像素合同审计（本地纯 stdlib 工具）

- 图标逐格：occ_long 全部 0.7344-0.7383（合同 68-78%），最小边距 ≥33px（合同 ≥24），alpha=0 像素 RGB=0（dirty=0），256x256 straight alpha —— PASS。
- 特效 sheet：每格最小边距 ≥27px（合同 ≥24），alpha=0 RGB=0（清洗 14760 个边缘脏像素），1536x1536/4x4x384 —— PASS。逐帧连续性目检：1-3 余烬聚集 → 4-7 扩张 → 8-11 冲击（帧 9 最强、淡圣金星芒缘）→ 12-16 衰减近不可见，为同一特效连续演化而非概念拼图。
- 明暗底与 48/64px 可读性：16 图标在 240/238/228 与 24/22/34 底色、64px 与 48px 缩放下逐张目检可读、无脏边（样张归档于审计目录 `processing/review_64px/`、`processing/review_48px/`、`processing/review_contact_dark.png`）。
- manifest 校验：`powershell scripts/validate-zhaoye-art.ps1` → 151 资产，**3 错误均为既有问题**（`ui.zhaoye.button/dialogue/panel` SHA256_MISMATCH，文件 mtime 2026-06-22 12:33、早于本批，实测 manifest 记录与磁盘不一致；本批条目无任何错误），4 条 paper_doll 库存缺失警告亦为既有。

### 3.3 与规范冲突判断

特效含品红（magenta）热边——超出计划文案"深渊紫黑+淡圣金缘"的字面描述，但属于同色系能量边，暗/亮底目检协调，与西幻恶魔主题（恶魔符文戒、深渊面板 UI 系）一致，判定**不构成明显冲突，予以接入**；如需纯黑紫版本可在下批以同 prompt 收紧色彩词重新生成（注意扣费）。

## 4. 生成与加工管线（零 Provider 本地加工）

- 生成：复用既有内存安全客户端 `D:/proj/iml/.investigation/scripts/go2api_client.py`（Key 每次运行从 note 页拉取、仅内存；回执断言无 sk- 串；URL 脱敏；`client_task_id` 幂等——本批两次提交都遇到"任务记录查询不到但已扣费"，按服务端去重语义用**同一 client_task_id 重读**取得结果，余额核对 124→119→111 证明每任务仅扣费一次，未发生重复收费）。prompt 为本批原创（归档 `artifacts/western-assets-audit-20261115/generation/payload_batch_*.json`）。
- 加工：`png_inspect.py`（解码+合同审计）、`downscale_sheet.py`（1254→1024 单次统一归一化）、`process_west_icons.py`（本批新增：固定分格+逐格 74% 归一化+alpha=0 RGB 清零）、`fx_contract_transform.py`（2508→1536，内容统一 0.86 缩放，无跨格采样）。均零网络、零模型调用。（更正 2026-11-15 复检：本条原句"Forge CLI 本机未安装"**不实**——安装见 §7；本批会话确实未运行任何 Forge 命令、未运行 `forge doctor`，"8/8 PASS" 系上一会话记录当时未复测，此事实保留。）2026-11-15 复检会话已用真实 Forge（绝对路径、零 Provider）对本批接线产物补齐 `source inspect` / `plan prepare-static` / `plan prepare-asset` / `pack validate` 加工验证，结果见 §7。
- 本地可证修补（未重新生成、未丢弃原始素材）：
  - 图集原生 1254px 非合同尺寸 → 单次统一几何归一化（等比，格形不变）。
  - 连通域分析发现袍子（格15）兜帽上探 4px 跨入格11 → 格11 置零该外来源素、格15 前置袍子自身相邻行像素保持主体完整（修法可证、非内容虚构）。
  - 戒指（格7）源内容偏小 → 归一化缩放取消 1.0 上限（≤1.11x mild 放大）以满足 68-78% 合同。
  - 特效边缘 alpha=0 而 RGB≠0 的 14760 像素 → 按合同清零（straight alpha 卫生，视觉不变）。

## 5. 备份与恢复

见 `artifacts/western-assets-audit-20261115/RESTORE.md`（pre-edit 双 JSON + 旧 sheet 副本 + 全部 payload/回执 + 运行时探针 + 分步恢复说明）。`artifacts/` 已在 .gitignore；已加 `.gdignore` 阻止 Godot 扫描审计目录（import 过程曾为其中 PNG 生成杂散 .import，已删除）。

## 6. 审核状态与诚实声明

- 用户在授权中明确"直接接入替换问题临时资源，不再只放预览或等待人工 candidate 批准，但不得假称人工审核发生"。据此：manifest `status` 保持 `candidate`（dev 构建 `AllowNonApprovedAssets=IsDebugBuild()` 下即可用，用户正常启动游戏即实际可见）；`visualReview.status` 保持 `pending`、`reviewer=null`，notes 仅记录 agent 技术审计+agent 视觉检查+用户临时替换授权，**未伪造任何 human approval 字段**；未改动审核系统结构，未把其他旧素材重标 approved。
- 既有问题（非本批引入，未修改）：3 条 `ui.zhaoye.*` manifest 哈希与磁盘不一致（2026-06-22 起）、paper_doll 4 条库存缺失警告。
- 不可达性声明：路线级商店/战斗可达性（maps.json 仅 1 张占位地图）未端到端走通，本报告的"可见性"以 §2 代码链+§3 真实运行时解析为证，不宣称已实机截图跑通完整商店/战斗画面。
- 凭据纪律：note 页 Key 仅内存；仓库/日志/回执均无 Key；签名 URL 在回执中已脱敏。

## 7. Forge 本地复检（2026-11-15 补做，非本批执行；零 Provider）

> 本节由独立复检会话补写。**不改变 §1–§6 的历史事实**：本批执行会话当时未调用 Forge；本节是事后对本批**接线产物**的机检补验，不追溯伪称批次当时用过 Forge。

- **安装核验（更正"未安装"旧表述）**：Forge v0.7.7 已安装于 `C:\Users\Admin\AppData\Local\GameSpriteForge\bin\forge.cmd`（2026-11-14 首批会话所装，官方 MIT portable 安装包 + MANIFEST.sha256 逐文件校验，未改 PATH、未装项目 skill）；复检实测 `doctor --json` exit 0（commit `4205bb829d5aa31a8197eac042a909fac2a97404`，dirty=false，release）、`--version` → `forge 0.7.7`、release 目录 `sha256sum -c MANIFEST.sha256` **20/20 OK**。判定为**正常可用**（非"不存在"、非"依赖缺失"；`godot` 仅可选工具未配置，本次验证未用到）。
- **PATH 澄清（教训）**：Forge **从未加入 PATH**（安装记录 `pathModified:false`）——`where forge` 找不到属预期，不能据 PATH 判定未安装；须用绝对路径调用（命令见下）。此前独立验收已成功调用同一绝对路径，本复检再次实测确认。
- **对本批产物补齐的 Forge 验证（输入只读，全部 exit 0）**：
  - `source inspect`：接线 `shadow_malice.png` 4×4×384 `divisible=true`，16 格零触边（alpha≥1/≥32 均 false）、`transparentPixelsWithRgb=0`；`processing/icons_atlas_1024.png`（分格前中间产物）8 格 alpha≥1 触边——接线资产是逐格修复后的 16 张独立 PNG，不据此中间产物改判。
  - `plan prepare-static`（16 接线图标 icon_set）job `601288b6` succeeded，`providerRequestEstimate=0, maximumProviderRequests=0`，gsfpack + 质量报告 verdict `game_ready`，`pack validate` `{"valid":true}`。
  - `plan prepare-asset`（接线 FX sheet，首批 v3 配方：fixed_grid 384×384 4×4 / preserve_alpha / preserve_source / manualAnchor 192,192 / effect profile / requireGameReady）job `8783c182` succeeded，**verdict `game_ready`、issues=[]、frameSizeConsistent=true、cellBoundarySafe=true**，16 帧 `alphaTouchesEdge` 全 false、透明像素 RGB 全零；`pack validate` `{"valid":true}`。
  - 全部证据归档 `artifacts/western-assets-audit-20261115/forge-verification/`（run-log.txt 逐命令 exit、wired_hashes_20261115.csv、requests/、probe-json/、jobs/ 两 job 导出），详见该目录 `VERIFICATION.md`。
- **Provider requests=0 证据**：两 plan estimate 0/0 且 effects 明示 "zero Provider requests"；`provider list --json` 仅 `xai`（`authenticated=false`）+ `fixture`，**无 go2api provider**；未调用 `forge generate`/`provider login`，job provenance localSources=16/1 无远程源。
- **接线资产零改动**：17 个接线文件 mtime（16:06:05/16:16:19）全部早于复检调用时刻；shadow_malice.png sha256 复测仍为 `5835bd04…afc8c8` = manifest 声明值。Forge 输出仅写 Roaming jobStore 与带 `.gdignore` 的审计目录。
- **结论边界**：Forge 只验证可机检的像素/结构（网格、触边、straight alpha 卫生、帧一致、cellBoundarySafe、pack 结构自洽）；FX 质量报告自带 `visualApproval=not_assessed`、note "structural_quality_is_not_visual_approval" —— **不构成美术审批**，manifest `status=candidate` / `visualReview=pending` 维持不变；Forge 也不验证 Godot 接线/运行时表现（该验证仍以 §3.1 为准）。gsfpack 自带 2px gutter，仅作验证证据、不进生产。
- **未改动的资产与状态**：本节为纯文档补记；未改任何图片、`data/visual-theme.json`、`assets/art/zhaoye/manifest.json`（含审核状态）、剧情与审批系统。
- **用户今后如何调用 Forge（绝对路径，不改 PATH）**：
  - CMD/PowerShell：`cmd /c "C:\Users\Admin\AppData\Local\GameSpriteForge\bin\forge.cmd" doctor --json`（PowerShell 直接 `"C:\Users\Admin\AppData\Local\GameSpriteForge\bin\forge.cmd" doctor --json` 亦可）
  - Git Bash：`cmd //c "C:\\Users\\Admin\\AppData\\Local\\GameSpriteForge\\bin\\forge.cmd" doctor --json`
  - 把 `doctor --json` 换成任意子命令即可；裸命令 `forge …` 不在 PATH 中属预期。重装流程（如确需）参照 `sprite-forge-first-batch-report.md` §2：官方 MIT 包下载至独立空目录、校验 zip 与内包 `.sha256`/`MANIFEST.sha256` 后运行 `install-windows.ps1`（仅写 `%LOCALAPPDATA%\GameSpriteForge`，不改 PATH，无需管理员）；校验失败即停，不绕过。
