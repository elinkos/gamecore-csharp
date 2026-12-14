# Sprite Forge 首批最小候选执行报告

状态：**已执行（首批最小候选，2 次收费生成，技术门全过，人工视觉审核 pending）**。
上游：`docs/architecture/sprite-forge-production-plan.md`（调查报告）→ 本报告为其 §6/§7 的第一批落地执行。
本报告不含任何 API Key；凭据处理见 §3。

## 1. 执行范围

按 ask 只做首批最小候选：1 张同类通用战棋图标 4×4 图集 + 1 张 4×4 连续基础特效 sheet（首次技术/质量可用后）。候选产物全部放在独立批次目录
`assets/art/generated/api_zhaoye/forge_first_batch_001/`，未覆盖任何现有 asset/manifest approved，未改任何 `combat_*` 候选状态（`assets/art/zhaoye/manifest.json` 本会话零写入，mtime 仍为 2026-08-13）。

## 2. 安装与工具链证据（全部本会话实测）

| 步骤 | 命令 | 结果 |
| --- | --- | --- |
| 官方包下载 | `curl -L …/v0.7.7/forge-windows-installer.zip`(+`.sha256`) 至新空隔离目录 `.investigation/untrusted/forge-dl-20261114/` | 47,816,930 B；`sha256sum` = `9d635187…37b67d66` 与随附 `.sha256` 逐字节一致 |
| 安装脚本审查 | 通读 `install-windows.ps1`（96 行）与 `windows-package-common.ps1`（99 行） | 仅写入 `$env:LOCALAPPDATA\GameSpriteForge`；拒绝 reparse point/symlink/脏构建；逐文件 `MANIFEST.sha256` 校验；不改 PATH、无需管理员；无网络行为 |
| 内包校验 | `sha256sum unpacked/forge-x86_64-pc-windows-msvc.zip` | `837af53f…53fd3a2cc` 与随附 `.sha256` 一致 |
| 安装 | `powershell.exe -NoProfile -ExecutionPolicy Bypass -File ./unpacked/install-windows.ps1` | exit 0；`action=installed`，payload `releases\v0.7.7-837af53f1243af67`，**`pathModified:false`** |
| 诊断 | `forge.cmd doctor --json` | exit 0；v0.7.7 release build；capabilities 含本批所需 `source_png_inspection`、`local_animation_import`、`preserve_source_coordinates`、`local_animation_timing`、`whole_sheet_source_transform`、`effect_quality_profile`、`pack_validation` 等 |
| Provider 核实 | `forge provider list --json` | **仅 xai + fixture，无 go2api provider** → 不调用 Forge generate；go2api 仅经自有脚本调用 |
| 命令面 | `source inspect --help` / `plan prepare-asset --help` / `plan prepare-static --help` / `guide animation --json` | 与计划 §4 文档一致，全部本地零 Provider |
| Godot | 未执行 `forge setup godot`（预览资源走候选目录内文本资源，见 §6）；本机有 `D:\Godot_v4.7.2-stable_win64\..._console.exe`（4.6.x/4.7.x 支持） | — |

明确未执行：`forge provider login`（不接任何付费账号）、`forge skill install --project`（默认不装第三方 skill 进项目）、任何远程项目 build、Godot headless 导入（避免本项目 `.godot` 缓存副作用，见 §7 限制）。

## 3. 凭据管理（无 Key 泄露声明）

- 配置页 `https://note.csci.cc/tu` 安全 GET（单次、curl→`python -I` 内存解析；元数据 `hasPassword=False`、`burnAfterRead=False`，读取无破坏）。**凭据实际可得**：页面含 1 个 Key 形 token（先前会话输出中为 `<REDACTED sha256:32503dbc len=41>`），未以"环境变量未设"为由拒绝使用。
- Key **仅存在于进程内存**：`.investigation/scripts/go2api_client.py`（可信目录，`python -I` 运行）每次运行重新获取便签并内存解析；不打印、不写盘、不经命令行参数传递。
- `receipts/*.json` 写盘前有 `assert "sk-" not in text` 拦截；本批目录全文扫描 `sk-[A-Za-z0-9_-]{16,}` 零命中（唯一 "sk-" 命中为报告文字引用该断言本身）。
- 图片直链（带签名参数）仅在内存使用、打印时 query 省略。
- **更正（2026-11-14 修复会话）**：独立复核发现上句"receipt 不含直链签名"**不实**——当时两张 receipt 的 submit 响应回显中含完整带 `?exp=…&sig=…` 的图片 CDN 限时签名直链（约 2026-11-18 过期）。该签名为**低敏限时 CDN 参数、非 API Key**（`sk-` 扫描零命中结论不受影响）。已在本批次目录内**本地脱敏**：认证查询字段替换为 `?<REDACTED_CDN_SIG_QUERY>`，`receipts/*.json` 内新增 `redaction` 字段记录脱敏动作；模型、client_task_id、hash、字节、事件时间线与扣费相关证据原样保留。未请求、未使用任何签名链接。

## 4. API 实测与预算（免费端点先行，只列非敏感摘要）

- `GET /v1/models`（HTTP 200）：图像模型 **gpt-image-2 / 2.5 / 2.6 / nano-banana-2 / 2.1 / pro** 全部在线 → 选择 **gpt-image-2.6**（文档标注原生 `background=transparent` + 计划 §6.3 首选；未凭假设，实测确认）。
- `GET /v1/balance`（HTTP 200）：执行前 **137 credits** ≥ 30 上限 → 收费放行。
- 计费上限依据：文档图像模型全档区间 5–15 积分 → 单次 ≤15 可由文档保证；每张生成前余额 ≥ 剩余预留。

| 生成 | client_task_id | 请求尺寸 | 实扣 | 余额 |
| --- | --- | --- | --- | --- |
| 图标图集 | `iml-forge-b1-4410e81d…5981` | 1024x1024 | **5** | 137→132 |
| 特效图集 | `iml-forge-b2-2cac59c9…8d32` | 1536x1536 | **8** | 132→124 |

**合计 2 次收费、13 积分 ≤ 30 上限 ✓；结束余额 124。**
幂等性实测：两次均在异步轮询中遭遇网络闪断（WinError 10060）后**以同一 client_task_id 重入**——服务端幂等（重复提交返回同一 `created_at` 与结果），**未重复扣费**（余额差值 = 实际请求数 1 次/张）。注意：`GET /api/image-tasks?ids=` 查询端点**不返回已完成记录**（一直 NOT FOUND），已作为服务行为差异记录；重入安全性由提交端幂等保证。
提示词纪律：仅发送本批原创文本提示词（`prompts/*.txt`，沿用房内骨架 `generate-zhaoye-content-art.ps1` L191/L259 + spec §1/§3/§5 词汇，去绿幕句改原生透明底，无新增世界观人物）；**未上传任何项目/用户文件**（纯文生图，无 `/images/edits`）。

## 5. 产物与技术门（批次目录 `assets/art/generated/api_zhaoye/forge_first_batch_001/`）

### 5.1 Batch A 图标（16 格丹药/药材同类图标）

- **原生源图** `source/raw/icons_elixir_sheet_v1.png`（2026-11-14 布局重组前为 `raw/…`，下同）：1254×1254（1K 档实际出图，非请求的 1024；1254 不整除 4，Forge `source inspect` 实测 `divisible=false, remainder=2`）。保留原图作追溯，**不做变形补齐冒充严格格**。
- **归一化**（纯几何，无内容伪造）：313/314 非均匀边界切片 → 逐格 bbox → 统一等比缩放到 256 画布 74%（占格率 0.7383 ∈ [0.68,0.78]。**口径更正（2026-11-14）**：0.7383 为**逐格内容 bbox 最大边长 / 256（bbox 边长比）**，非 alpha 像素覆盖率；独立复核逐格 alpha≥16 像素实际覆盖率约 **0.11–0.37**，两口径勿混读；四边边距 ≥33px ≥ 24 合同）→ 8,865 个 alpha<24 高饱和边缘像素 RGB 去饱和（防 mipmap 色边）→ icon_09 去除 296px 断开杂散碎片（相邻格渗入的 clay pot 边缘）。
- **逐格验收**：16 格中 **15 格 candidate（技术 pass）**，**icon_13 拒收**（竹筒主体在源格边界被裁断，缺像素不可恢复；预算上限内无法重出，如实标拒收）。
- **重建图集** `atlas/icons_elixir_atlas_1024.png`：1024×1024、4×4×256 精确格（格 13 空置）。
- **Forge 证据**（零 Provider）：`plan prepare-static` job `7b2d9e94` succeeded → `forge_first_batch_001_icons.gsfpack`（`pack validate: valid`）+ 联络表 + quality report。
- **独立像素审计**：16/16 为 256×256 8bit RGBA straight alpha、`dirty_transparent_rgb=0`、无 chroma 绿残留。

### 5.2 Batch B 墨爆命中特效（16 帧连续图集）

- **原生源图** `source/raw/fx_ink_burst_sheet_v1.png`：2508×2508（2K 档实际出图；=4×627 **恰为严格 4×4 网格**）。无 1536 原生档；**未用 1534 之类变形补齐**。
- **合同变换**：2508→1536 单次重采样，内容绕格心统一缩放 0.86（16 帧同一变换 → 连续性数学保持；采样钳制源格内防串格；无像素丢弃）→ `atlas/fx_ink_burst_sheet_1536.png`：**1536×1536、4×4×384 精确格、straight alpha、alpha=0 像素 RGB 清零**。
- 合同量：frameCount 16、fps 16、pivot (192,192)、impactFrame 8（第 9 帧最强接触——实测占格率峰值 0.82 恰在格 7/8）、`loop:false`、blend `alpha`、末帧衰减近不可见 ✓、四边 24px 边距满足（alpha≥16 内容边距 32–35px）。
- **Forge 证据**（零 Provider，plan estimate 明示 0）：`plan prepare-asset`（fixed_grid 384×384 4×4、preserve_alpha、preserve_source、manualAnchor 192,192、effect profile + allowTransparentTail）job `3a998257` **succeeded，verdict `game_ready`，issues=0，cellBoundarySafe=true** → `Ink-burst-impact-mark.gsfpack`（`pack validate: valid`）。前两次 job（`3cf880d5`/`d9a5ae2c`，误指 raw 路径与变换前源）`awaiting_review` 未导出，记录留存。
- 初版（变换前）曾 `needs_cleanup`：全 16 帧 `canvas_edge_contact` 警告 → 以上述统一变换修复后归零。

### 5.3 Godot 开发预览候选资源（批次目录内，未接入正式资源树）

- `delivery/godot/sprite_frames_ink_burst_impact.tres`：SpriteFrames（16 个 AtlasTexture 子资源引用本批 1536 图集 region、16fps、非循环）。
- `delivery/godot/atlas_texture_example_fx_frame8.tres` / `atlas_texture_example_icon_00.tres`：AtlasTexture 示例。frame8 示例 region 已于 2026-11-14 修复为 `(0,768,384,384)`（原 `(768,384)` 实为行主序格 6，名实不符）。
- 引擎验证（2026-11-14 修复会话补做）：隔离一次性 Godot 4.7.2 项目 headless `--import` + 资源解析 **RESULT=PASS**（详见 §9；本项目 `.godot` 缓存零副作用）。
- 未运行 `godot plan-install` 写入项目、未改 `AssetResolver` 架构、gsfpack 仅作为本批 Forge 证据文件留存（**未引入正式依赖**）。样例只供开发加载，不自动进入生产。

## 6. 视觉审核（实际观察记录，非脚本统计批准）

可用视觉工具 = Read 工具图像渲染 + 官方 browser 技能本地预览（localhost HTTP 页，127.0.0.1:8931，已按 skill 规则执行并截图，结束即关闭/停服）。

- **图标**：原始整图、灰底 3× 边缘放大（cells 5/12——确认"红色光晕"为黑底合成伪影，真实数据为 alpha≤4 边缘像素）、Forge 联络表（深底）、64px/48px 缩小可读性——全部实拍观察，清晰可辨、无可见色边、无文字/品质框/格线/人物。
- **特效**：浏览器逐帧实拍 frame 6（展开）/ 8（冲击：墨黑星芒+淡金缘）/ 12（灰白雾化）/ 15（近不可见，50% 缩放基本空），明暗双底色，无色边、无串格、主体居中；连续性由帧 6→8→12→15 目视 + Forge adjacent-alpha-diff（0.1–0.6，冲击→消散段 0.6 为设计节奏）共同佐证。
- **结论**：**agent 视觉检查 pass**（以上证据）；**人工美术负责人审核 pending**（spec §9.5：自生成自审核不得同一人；本批无一格自动 approved）。
- 留给人工复核的观察项：特效消散段（13–14）轻微蓝灰倾向（属"墨色 blue-black"范畴）；icon_09 石盘底部边缘略平（源图即如此，非切片致）；icon_12 左缘木色纹理偏红（源图内容，非 alpha 边缘）。

## 7. 接受 / 拒收 / pending 汇总与限制

| 对象 | 状态 |
| --- | --- |
| 图标 icon_00–12、14–15（15 张 256×256） | **candidate**（技术 pass，agent 视觉 pass，人工 pending） |
| 图标 icon_13 | **rejected**（源格裁断，不可恢复，未重出） |
| 重建图标图集 1024×1024 | candidate（格 13 空置） |
| 特效图集 1536×1536 + 16 帧 + SpriteFrames | **candidate**（Forge game_ready，agent 视觉 pass，人工 pending） |
| 原生 raw 1254 / 2508 源图 | 留存（receipt/追溯用，非交付物） |

已知限制：

1. 端点无 1024/1536 原生档（出 1254/2508）——本批以"归一化/统一变换 + 原图留存"处理，后续批次如需原生精确档须先与 API 方确认能力或改异步重试参数（每次尝试都计费）。
2. ~~`.tres` 候选未做 Godot headless 引擎验证~~ → **已补齐（2026-11-14 修复会话）**：在隔离一次性 Godot 4.7.2 项目（用户临时目录，非本项目）完成 headless `--import` + SceneTree 资源解析验证，`RESULT=PASS`（详见 §9）；本项目 `.godot` 缓存零副作用（mtime 未变）。引擎内**交互预览**与 `forge godot plan-install` 正式接入仍留给人工架构决策后的下一步。
3. `GET /api/image-tasks` 查询端点对已完成任务返回 NOT FOUND（文档与实际行为不符）——幂等重入依赖提交端行为，已在 receipt 记录。
4. 预算上限（2 次）使 icon_13 无重出机会；后续批次可对缺陷格单独出图（计划 §6 途径）。
5. Forge `game_ready` ≠ 美术 approved；`visualApproval=not_assessed`，人工审核完成前本批全部停留在候选区。

## 8. 文件索引（全部 workspace 相对路径）

```
iml/assets/art/generated/api_zhaoye/forge_first_batch_001/
├── batch_manifest.json              # 本批登记（candidate 状态机；含 layout/remediation 节）
├── delivery/                        # ★ 唯一可被 Godot 导入的子目录（仅开发加载用）
│   ├── atlas/icons_elixir_atlas_1024.png      # 4×4×256 精确图标图集
│   ├── atlas/fx_ink_burst_sheet_1536.png      # 4×4×384 精确特效图集
│   ├── slices/icons/icon_00..15.png           # 256×256 图标切片（icon_13 拒收未删，留证）
│   ├── slices/fx_frames/frame_00..15.png      # 384×384 帧切片
│   └── godot/                                 # SpriteFrames / AtlasTexture 候选示例（.tres 引用 delivery/atlas）
├── source/.gdignore                 # Godot 忽略
│   └── raw/                         # 服务端原生出图 1254 / 2508（追溯用，未改动）
├── audit/.gdignore                  # Godot 忽略
│   ├── receipts/                    # 收据 + 余额快照（137/132/124；签名 URL 已脱敏，含 redaction 字段）
│   ├── payloads/                    # API 请求体（含 client_task_id，无凭据）
│   ├── prompts/                     # 原创提示词（来源=房内骨架+spec）
│   └── forge/                       # Forge 任务/校验/报告/pack/预览证据
│       ├── forge_first_batch_001_icons.gsfpack    # pack validate: valid（2026-11-14 在新路径重跑仍 valid）
│       ├── Ink-burst-impact-mark.gsfpack          # verdict: game_ready（同上重跑 valid）
│       ├── prepare_static_* / fx_quality_report.json / source_inspect_*.json
│       └── preview/preview.html + frame_*.png     # 本地动画预览页（可离线复用）
```

脚本（可信目录，`python -I` 运行）：`.investigation/scripts/{go2api_client,png_inspect,png_slice,normalize_icons,downscale_sheet,fx_contract_transform}.py`。
安装/下载隔离目录：`.investigation/untrusted/forge-dl-20261114/`（新空目录，zip+解包未动）；Forge 安装于 `C:\Users\Admin\AppData\Local\GameSpriteForge\bin\forge.cmd`（v0.7.7，PATH 未改）。

## 9. 修复记录（2026-11-14 修复会话——只修候选交付，零收费、零生成）

本节由独立修复会话补写。范围：仅本地加工/测试/文档更正；**未发起任何收费生成（本批仍是 2 请求 13 积分）**、未读取 API Key、未请求任何 CDN 签名链接、未改 `assets/art/zhaoye/manifest.json`、未批准任何素材、未重采样任何像素（全批 PNG/GIF sha256 修复前后一致）。

| # | 级别 | 问题（修复前） | 修复动作 | 修复后证据 |
| --- | --- | --- | --- | --- |
| 1 | P2 | `atlas_texture_example_fx_frame8.tres` region=(768,384,384,384) 实为行主序格 6，名实不符；`batch_manifest.json` 同误 | region 改为 `(0,768,384,384)`（impactFrame 8 所在格，0-based），manifest 相应更正 | 隔离 Godot 4.7.2 解析输出 `frame8_example_region=[P:(0,768),S:(384,384)] ok=true`；图集格 8 与 `delivery/slices/fx_frames/frame_08.png` **逐字节一致**（`frame8_cell_vs_slice_bytes_equal=true`） |
| 2 | P3 | 报告 §3 称"receipt 不含直链签名"不实：两张 receipt 的 submit 响应回显含带 `sig=` 的限时 CDN 直链（≈2026-11-18 过期，非 API Key） | 本地脱敏：认证查询字段替换为 `?<REDACTED_CDN_SIG_QUERY>`，receipt 新增 `redaction` 字段；§3 表述已更正 | 脱敏脚本对 2 文件 `target_masked=1 residual=0`；`docs/` 与批次目录复扫：hex 签名值命中 0（`grep -rEo "sig=[0-9a-fA-F]{8,}"` 两处均 0） |
| 3 | P3 | 批次目录无 `.gdignore`，raw/receipts/forge 中间文件会被 Godot 自动导入（~90 张 PNG + gsfpack 资源） | 最小隔离布局：`source/.gdignore`+raw、`audit/.gdignore`+{receipts,payloads,prompts,forge}、`delivery/`（atlas/slices/godot）为唯一可导入子目录；候选 `.tres` 引用同步改为 `delivery/atlas/…`；未在批次根加 ignore（不使 delivery 失效），未移动批次外任何资产，生产 manifest 仍未接线 | 隔离 Godot `--import` 后 `ignored_dirs_import_files=0`、`delivery_atlas_imported=true`；本项目 `.godot` 缓存 0 文件变化 |
| 4 | P3 | §5.1 "占格率 0.7383" 未注明口径，易误读为 alpha 覆盖率 | 已注明：0.7383 = **bbox 最大边长/256（bbox 边长比）**；alpha≥16 逐格实际覆盖率 0.11–0.37（独立复核值） | §5.1 口径更正已写入 |

**未修复/保持项（如实声明）**：icon_13 仍为 **rejected**（源格裁断不可恢复，切片与图集空格原样保留，未重出——本会话零生成）；全部素材仍为 **candidate**，人工美术审核 **pending**（本会话不含任何美术批准动作）；特效消散段/辉光缘等视觉观察项仍留给人工复核。修复会话自己的一次检查输出曾短暂回显过 receipt 中未脱敏前的查询串（本会话内部输出，未写入任何文件；该签名当时已临近过期且仅为低敏 CDN 参数，脱敏后文件中不再存在）——如实记录，不遮掩。

修复会话验证命令（全部一次性临时环境，密钥无关）：

- 隔离 Godot：`Godot_v4.7.2-stable_win64_console.exe --headless --import --path <用户临时目录>/godot_iso`（exit 0）→ `--headless --script res://check_res.gd --path …`（exit 0，`RESULT=PASS`：frame8 region/像素一致、16 帧行主序、speed=16.0、loop=false、满格 pivot(192,192)、icon_00 region、`.gdignore` 生效）。
- Forge 本地零 Provider：`forge.cmd pack validate --path audit/forge/<两包> --json` → 均 `{"valid": true}`，exit 0。
- 脱敏复扫：批次目录与 `docs/` 全文 `sig=<hex>` 命中 0；payloads 键集仍仅 `{client_task_id, model, prompt, size, background}`。
