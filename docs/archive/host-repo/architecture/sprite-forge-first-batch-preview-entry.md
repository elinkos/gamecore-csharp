# Sprite Forge 首批候选 —— Godot 预览入口（批次日志 + 使用说明）

- 日期：2026-11-14（本会话）
- 范围：为 `forge_first_batch_001` 候选提供用户可实际打开的 Godot 预览入口。**只改 Godot 表现与新增 dev 场景，不改正式资源审批、不改剧情、不调用图像 API、不读取 Key、不触碰真实用户存档。**
- 状态声明：本批全部素材仍为 **candidate / rejected（icon_13），人工美术审核 pending，未批准**。预览界面全程标注"候选未批准（candidate · 人工美术审核 pending）"，不构成任何批准动作。

## 1. 打开方式（三选一）

### A. 游戏内（推荐，无需命令行）

1. 启动游戏（主菜单即可，无需开始新游戏）。
2. 点击主菜单 **"素材预览"** 按钮（`main_menu.tscn` 的 `PreviewButton`，`MainMenu.OnPreviewPressed`）。
3. 顶部分类行点击 **"首批Forge候选(未批准)"**。
   - 条目 1 **"丹药药材候选图标 · 15候选 + 1拒收（icon_13）"**：4×4 网格（与图集行主序一致），"实际尺寸"选择器可切 64 / 48 / 128 / 256 px；**icon_13 显示为红框空位 + "拒收"标记，不加载拒收切片**；tooltip 给出图集格与切片引用。
   - 条目 2 **"特效 · 墨爆命中 · 16帧 / 16fps / 非循环"**：按已验证候选 SpriteFrames 播放；"重播"按钮 / 空格播放暂停 / 时间轴逐帧；背景"浅色/深色"按钮切换；缩放滑条 0.5–2.0。
- `consoleEnabled=false`（当前 `data/game-config.json` 即为 false）**不影响该入口**：主菜单素材预览按钮从不检查 `ConsoleEnabled`（仅 `SystemPanel` 的剧情控制台受它门禁），无需为看素材打开任何控制台。

### B. 独立承载场景（不初始化 Gameplay / 不读存档）

- 编辑器内：打开 `scenes/dev/forge_candidate_preview.tscn`，按 **F6** 直接运行。
- CLI：`Godot_v4.7.2-stable_mono_win64_console.exe --path <项目根> res://scenes/dev/forge_candidate_preview.tscn`
- 该场景只读批次候选纹理，复用现有 `AssetPreviewPanel`（不复制工具实现），不调用 `PreviewGameBootstrap.Initialize`。

### C. 框架测试场景（debug-only 显式入口）

- `dev_test_scene.tscn`（主菜单 DevTestButton 默认隐藏）新增按钮 **"打开首批Forge候选预览(未批准)"**。

## 2. 代码变更（全部本会话，git 工作区无版本控制，按 mtime 19:23–19:34 记录）

| 文件 | 变更 |
| --- | --- |
| `src/Game.Godot/Assets/ForgeFirstBatchCandidates.cs`（新增） | 只读候选提供器：解析 `batch_manifest.json`（icons.cells 状态 / fx.contract）、加载 `delivery/atlas/icons_elixir_atlas_1024.png`（4×4×256 行主序 AtlasTexture）、`delivery/godot/sprite_frames_ink_burst_impact.tres`、修复后 frame8 示例 `.tres`；缺失一律返回 null 并由面板给出明确提示，不抛异常 |
| `src/Game.Godot/UI/MainMenu/AssetPreviewPanel.cs`（最小扩展） | 新增 `ForgeFirstBatch` 分类 + "首批Forge候选(未批准)"分类按钮 + 图标网格（GridContainer 4 列对齐图集布局，64/48/128/256 实际尺寸选择器，拒收格留空标记）+ 特效路径（候选 SpriteFrames → AnimationLibrary 复用现有时间轴/播放/重播机制，普通 alpha 混合避免 Add 混合在浅底吃掉黑墨，0.9 缩放）；`CreateForgeFirstBatchPanel()` / `ShowForgeFirstBatch()` / `SelectForgeEntry(int)` 公共入口；该分类不触碰 `Game.ContentRepository`，独立场景无需会话 |
| `src/Game.Godot/Dev/ForgeCandidatePreviewHost.cs`（新增） | 独立承载场景脚本；`--forge-preview-selftest` 无头行为自测；`--forge-preview-shot` 真实 GUI 截图 |
| `src/Game.Godot/Dev/DevTestScene.cs` | 仅新增 1 行按钮（该文件历史遗留 mojibake 文案原样保留，未重写） |
| `scenes/dev/forge_candidate_preview.tscn`（新增） | 独立承载场景（结构镜像 `dev_test_scene.tscn`） |

## 3. 验证证据（全部本会话实际执行）

- 编译：`dotnet build engine-free-rpg.csproj` → **0 警告 0 错误**。
- 隔离导入：`APPDATA/XDG_DATA_HOME/IML_DEV_USER_ROOT=临时目录`，`Godot_v4.7.2-stable_mono_win64_console.exe --headless --import --path .` → exit 0（delivery 两张图集首次进入本项目 `.godot` 导入缓存并生成 `.import`——这是用户在编辑器打开项目时同样会发生的常规副作用）。
- **无头行为自测**（`--headless ... res://scenes/dev/forge_candidate_preview.tscn -- --forge-preview-selftest`，隔离临时 user 根）→ **exit 0，35/35 PASS，`FORGE_PREVIEW_SELFTEST_OK`**。覆盖：
  - 不初始化 Gameplay 会话（`!Game.IsInitialized`）；
  - manifest 16 格 = 15 candidate + 1 rejected(icon_13)；
  - 网格 16 槽：15 个 256×256 图集 region 纹理 + 恰 1 个无纹理拒收空位（格 #13）且标"拒收"；
  - 尺寸选择器 64 默认 / 48 可切，切换后按 48 重建；
  - 图集与切片引用存在（icon_13 切片留存但网格不使用）；
  - SpriteFrames：`ink_burst_impact` 16 帧 / 16 fps / `LoopMode.None`；frame8 region=(0,768,384,384)；构建动画 1.0s；
  - 自动播放 / 暂停 / 重播复位（position≈0.02s）；
  - 明暗背景切换作用舞台；缩放 1.5 → 舞台 scale=(1.5,1.5)；
  - 失败路径：伪造缺失批次根 → 状态栏明确"不可用"提示，面板不崩溃；恢复后回到候选预览。
- **真实 GUI 渲染截图**（`--forge-preview-shot` 窗口模式，隔离 user 根，非伪造）：5 张存于批次目录 `audit/forge_preview_shots/`（`audit/` 有 `.gdignore`，不影响导入）：
  - `forge-preview-grid.png`（64px 档）、`forge-preview-grid-48.png`（48px 档）、`forge-preview-grid-48-bottom.png`（滚到底：**icon_13 红框空位 + "拒收"标记可见，icon_12/14/15 正常**）；
  - `forge-preview-fx-light.png`（浅底黑墨，无白色光晕伪影）、`forge-preview-fx-dark.png`（深底墨黑+内缘暖金，状态栏含 contract 与 frame8 region）。
  - 会话内已逐张目检上述 5 张截图（观察记录，不构成美术通过）。

## 4. 边界与限制（如实声明）

1. **未做**：`forge godot plan-install` 正式接入、`AssetResolver` 架构改动、production `assets/art/zhaoye/manifest.json` / 批次 `batch_manifest.json` / `delivery/` 内容写入（本会话对批次目录仅新增截图证据于 gdignore 的 audit/，及 Godot 导入生成的 `.import`/`.uid` 元数据文件）。
2. 预览时长条目的"循环播放"勾选框为观察便利（进入条目默认关闭以对齐合同非循环）；候选资源本身 `loop=false` 未变。
3. 面板窗口较矮时（内容高度 ≈820px 以下）网格区出现滚动条，滚轮可看全部 4 行；这是复用现有面板布局的最小代价。
4. 退出时 `ObjectDB instances leaked` 警告与既有 `framework-smoke`（exit 0，`FRAMEWORK_SMOKE_OK`）一致为宿主既有退出期警告，非本变更引入（本次对照运行验证）。
5. 全量 `dotnet test` / 远程构建不在本会话范围，由编排后续执行；本会话仅跑了上述聚焦自测与一次既有 framework-smoke 对照。
6. 自测通过不等于美术批准：spec §9.5 人工美术负责人审核仍 pending。
