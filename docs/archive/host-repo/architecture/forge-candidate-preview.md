# Forge 候选预览使用说明（forge_first_batch_001）

**状态：passed=false —— 本批全部素材为 candidate / rejected（icon_13），人工美术审核 pending（spec §9.5），未批准。**
预览界面全程标注"候选未批准"；本预览仅供查看效果，不构成任何批准动作，不接正式资源审批。

## 1. 最短打开方法（三选一）

**方式 A · 编辑器 F6（最直接，推荐）**
1. 用 Godot 4.7.2 打开项目 `D:\proj\iml\iml`；
2. 在文件面板双击打开 `scenes/dev/forge_candidate_preview.tscn`；
3. 按 **F6**（运行当前场景）。

**方式 B · 命令行（可复制）**

```
"D:\Godot_v4.7.2_mono_win64\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe" --path "D:\proj\iml\iml" res://scenes/dev/forge_candidate_preview.tscn
```

加 `-- --forge-preview-selftest` 可附带无头自测（35 项断言，exit 0 = 通过；须配合临时 `APPDATA`/`IML_DEV_USER_ROOT` 隔离根，见 §5）。

**方式 C · 游戏内菜单**
启动游戏 → 主菜单点 **"素材预览"** → 顶部分类行点 **"首批Forge候选(未批准)"**。
`consoleEnabled=false`（`data/game-config.json` 当前即为 false）不影响该入口——它只门禁系统面板的剧情控制台（`src/Game.Godot/UI/System/SystemPanel.cs:184-192`），主菜单素材预览按钮不检查它，无需为看素材开控制台。

另有 debug-only 入口：框架测试场景 `scenes/dev/dev_test_scene.tscn` 内"打开首批Forge候选预览(未批准)"按钮（主菜单 DevTestButton 默认隐藏）。

## 2. 你会看到什么

- **条目 1 "丹药药材候选图标 · 15候选 + 1拒收（icon_13）"**：4×4 网格与图集行主序一致；"实际尺寸"选择器切 **64 / 48 / 128 / 256 px**；**icon_13 为红框空位 + "拒收"标记，不加载拒收切片**；tooltip 标注图集格与切片路径。
- **条目 2 "特效 · 墨爆命中 · 16帧 / 16fps / 非循环"**：按已验证候选 SpriteFrames 播放；空格播放/暂停、"重播"按钮、时间轴逐帧；背景"浅色/深色"切换；缩放滑条 0.5–2.0；frame8 为修复后 region(0,768,384,384)。

## 3. 候选状态与红线（务必知悉）

| 项 | 状态 |
| --- | --- |
| 图标 icon_00–12、14–15（15 张） | **candidate**（技术 pass，人工美术审核 pending） |
| 图标 icon_13 | **rejected**（竹筒主体源格裁断不可恢复；切片留存留证，未重出；预览中恒为空位标记） |
| 特效 ink_burst_impact（16帧/16fps/非循环） | **candidate**（Forge game_ready ≠ 美术 approved） |
| 正式资产 | `assets/art/zhaoye/manifest.json`（mtime 2026-08-13）与任何 approved 资产**未被读取写入**；本预览只读批次 `delivery/`（图集/切片/候选 .tres）与 `batch_manifest.json`，不建立第二套资产目录，不把候选接线到任何物品/技能语义 |
| API | 零收费调用、零 Key 读取（本预览功能为纯本地） |

## 4. 验证证据（摘要）

- `dotnet build engine-free-rpg.csproj` → 0 警告 0 错误；全量 `dotnet test` → 970 通过 0 失败（编排侧三轮复跑一致）。
- 无头自测：`--headless --path . res://scenes/dev/forge_candidate_preview.tscn -- --forge-preview-selftest` → exit 0，35/35 PASS（覆盖图标数/拒收空格/尺寸切换/引用存在/16帧16fps非循环/frame8/播放暂停重播/明暗背景/缩放/失败路径不崩溃），三轮独立隔离复跑一致。
- 真实 GUI 截图 5 张（`--forge-preview-shot` 实际渲染，非伪造）：`assets/art/generated/api_zhaoye/forge_first_batch_001/audit/forge_preview_shots/`（`forge-preview-grid*.png` 含 icon_13 拒收空位，`forge-preview-fx-light/dark.png` 浅底黑墨无光晕、深底墨黑+淡金缘）。目检为静态观察记录，不构成美术通过。

## 5. 已知限制

1. 独立场景运行时 UIRoot autoload 的 HUD 横条会覆盖窗口顶部（遮挡横幅首行，纯外观）。
2. 窗口内容高度约 820px 以下时网格区出现滚动条（64px 档第 3 行起需滚动；48px 档最紧凑）。
3. 退出期 "ObjectDB instances leaked" 警告为宿主既有现象（framework-smoke 同样出现），非本功能引入。
4. 自测/截图须在临时 `APPDATA`/`XDG_DATA_HOME`/`IML_DEV_USER_ROOT` 根内运行（`IML_DEV_USER_ROOT` 强校验仅覆盖 `--dev-action=` 启动，见 `src/Game.Godot/Bootstrap/PreviewGameBootstrap.cs:54-79`）；正常游戏内使用（方式 C）无此要求。

## 6. 文件导航

- 入口场景：`scenes/dev/forge_candidate_preview.tscn` + `src/Game.Godot/Dev/ForgeCandidatePreviewHost.cs`
- 面板扩展（Forge 分类/网格/特效）：`src/Game.Godot/UI/MainMenu/AssetPreviewPanel.cs`
- 只读候选提供器：`src/Game.Godot/Assets/ForgeFirstBatchCandidates.cs`
- debug-only 按钮：`src/Game.Godot/Dev/DevTestScene.cs`
- 批次产物与登记：`assets/art/generated/api_zhaoye/forge_first_batch_001/`（`batch_manifest.json` + `delivery/`；`source/`、`audit/` 带 `.gdignore` 不参与导入）
- 批次历史（未重写）：`docs/architecture/sprite-forge-first-batch-report.md`、`sprite-forge-first-batch-review.md`、`sprite-forge-first-batch-preview-entry.md`、生产计划 `sprite-forge-production-plan.md`
