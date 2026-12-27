# Sprite Forge 首批最小候选 —— 独立验收检查意见

- 角色：独立验收员（与执行会话分离；本会话**零收费调用、零 Key 读取、零批准动作**）
- 被检对象：`docs/architecture/sprite-forge-first-batch-report.md` 声称的首批产物，批次目录 `assets/art/generated/api_zhaoye/forge_first_batch_001/`
- 检查日期：2026-11-14（全部证据为本会话实际执行所得；未重跑项均如实标注）
- 结论先行：**技术验收通过（维持 candidate），报告主体可信；发现 2 处报告/清单与实际不符（P2 一处、P3 一处）与 2 处工程卫生问题（P3），均不阻塞 candidate 状态，但须在人工美术审核前知悉。美术 approved 仍 pending，本检查不构成美术通过。**

## 1. 独立重跑通过的检查（命令与结果）

### 1.1 像素级审计（自写 stdlib PNG 解码器，`python -I` 运行于项目外临时目录）

脚本：`C:\Users\Admin\AppData\Local\Temp\sf_review_20261114\png_audit.py`（stdlib zlib/struct，支持 8-bit RGBA non-interlaced；输出 `audit_out.json`）。

| 检查项 | 结果 |
| --- | --- |
| raw 尺寸 | `raw/icons_elixir_sheet_v1.png` 1254×1254（1,630,974 B）；`raw/fx_ink_burst_sheet_v1.png` 2508×2508（4,524,067 B）——与 receipt 内 bytes 逐字节一致 |
| raw sha256 | `a2aba0d4…01d6c8`、`b45fc1ae…274d78` —— 与两张 task receipt 及 `batch_manifest.json` 声明一致 |
| 图标图集 | `atlas/icons_elixir_atlas_1024.png` 1024×1024，ctype 6（RGBA）8-bit；4×4×256 精确；16 格全部 `alpha=0 像素 RGB=0`（dirty=0）；内容 bbox 均在 [33,221]（四边边距 ≥33px ≥ 合同 24）；**格 13 全空**（occ16=0.0, bbox=None），格 14/15 有内容——与"格 13 空置"声明一致 |
| 特效图集 | `atlas/fx_ink_burst_sheet_1536.png` 1536×1536 RGBA 8-bit；4×4×384 精确；16 格 dirty=0；**α≥1 与 α≥16 均无任何格触边**（独立证实 cellBoundarySafe）；峰值帧（格 7/8）α≥16 边距 32–39px ≥ 合同 24 |
| 冲击帧 | α≥16 占格率峰值在格 8（0.4126），两侧 0.3928/0.3534——与 impactFrame=8 声明一致；bbox 中心 (192,190.5) ≈ pivot (192,192) |
| 末帧衰减 | 格 15 α≥1 覆盖率仅 0.0573——"近不可见"成立 |
| 帧间连续性 | 行主序相邻帧平均 α 差（0–255 尺度）：8.7, 13.1, 16.2, 24.8, 10.8, 18.1, 23.2, 13.7, 21.9, 16.8, 23.7, 10.8, 12.4, 6.6, **3.1**——钟形曲线、尾部收敛，无跳变/断帧；与 Forge 自有指标（0.1–0.6，定义不同）方向一致 |
| 切片≡图集 | `slices/fx_frames` 相邻差与图集逐格差**完全相同** → 切片即图集来源，顺序为行主序 |
| straight alpha | 两图集均存在大量 RGB>α 像素（图标最高 7.1%、特效最高 26.2%）→ 非 premultiplied |

### 1.2 Forge 本地零 Provider 校验（本人重跑）

- `forge.cmd doctor --json` → exit 0；v0.7.7 release（commit 4205bb8，dirty:false）；capabilities 含 `source_png_inspection`/`local_animation_import`/`preserve_source_coordinates`/`local_animation_timing`/`whole_sheet_source_transform`/`effect_quality_profile`/`pack_validation`。
- `forge.cmd provider list --json` → **仅 `xai` + `fixture`，无 go2api provider** → 本批收费生成不可能经 Forge 发起，与报告"go2api 仅经自有脚本"一致。
- `forge.cmd pack validate --path …` 重跑两包：icons 与 fx 均 `{"valid": true}`，exit 0。
- `forge/fx_quality_report.json`：`verdict=game_ready`、`pixelDiagnostics.issues=[]`、`visualApproval=not_assessed`、`frameCount=16`、`frameSizeConsistent=true`、`cellBoundarySafe=true`——报告引用属实。
- `forge/prepare_static_plan.json`：`providerRequestEstimate=0, maximumProviderRequests=0`——"零 Provider"属实。
- gsfpack 内 `sprite_sheet.png`（1034×1034 / 1546×1546）与批次图集 sha 不同属预期：pack 自带 2px gutters 重排（`assets/atlas.json` frameWidth 256/384、步距 258/386 自洽），非内容不一致。

### 1.3 Godot 引擎验证（隔离沙箱，本会话新增——补上报告已知限制 #2）

- 环境：项目外 `C:\Users\Admin\AppData\Local\Temp\sf_review_20261114\godot_iso\`（镜像 res:// 目录布局），引擎 `D:\Godot_v4.7.2-stable_win64\Godot_v4.7.2-stable_win64_console.exe`；**项目本体 `.godot` 缓存零副作用**。
- `--headless --import` exit 0 后运行自写 `check_res.gd`（`extends SceneTree`），输出：
  - `anim_names=["ink_burst_impact"]`、`frame_count=16`、`speed=16.00 loop=false`
  - `regions_rowmajor_ok=true`（16 个 AtlasTexture region 与 4×4×384 行主序逐一相符）
  - `example_icon_00_region=[P:(0,0), S:(256,256)]` ✓
  - `frame8_region_vs_slice_mean_alpha_diff=0.000000`（图集格 8 区域与 `frame_08.png` 像素级一致）
  - `RESULT=PASS`
- **发现（P2）**：`godot/atlas_texture_example_fx_frame8.tres` 引擎解析 region = `(768,384,384,384)` = 行主序**格 6**（1-based 第 7 帧），并非"frame 8"（冲击帧 8 应为 `(0,768,384,384)`；1-based 第 8 帧应为 `(1152,384,384,384)`）。`batch_manifest.json` L128 沿用了该错误标注。示例仅作预览候选、未接入任何场景，但需更名或改 region 后再交人工。

### 1.4 视觉抽审（Read 实拍观察；**不构成美术通过**）

- 图标联络表与 1024 图集：15 格丹药/药材图标风格统一、主体居中、边缘干净，无格线/文字/品质框；深浅底均可辨。底部行经原图裁剪核验为 **人参(12) / 空(13) / 墨碗(14) / 卷轴(15)**，纠正了我初看整图时的列位误判，与像素审计一致。
- 特效帧实拍：frame 6 展开 → frame 8 冲击（墨黑星芒+内缘暖金色调，与"淡金缘"描述相符）→ frame 12 灰白雾化 → frame 15 近不可见；同一星形结构连续演化，无串格。
- **视觉观察留给人工复核（P3）**：①消散段蓝青倾向不只报告所记的 13–14 帧，**frame 15 残余液滴的蓝青色亦较明显**；②暗底下墨体四周有亮青白辉光缘（辉光设计 vs 色边属美术判断）。

### 1.5 预算 / 幂等 / 范围红线（逐条核实）

- **≤2 次收费、≤30 积分**：payloads 仅 2 个请求体；receipts 余额快照 137→132→124；两次实扣 5+8=13 ≤ 30 ✓。
- **幂等无重复扣费**：icons receipt 提交响应 `created_at=2026-11-14 17:27:50` 而 receipt `started_at=17:34:04`——同一 client_task_id 重入拿到原记录，与余额差值恰为单次扣费互证 ✓。
- **无 Key 泄露**：批次目录与 `.investigation/scripts` 全文 `sk-[A-Za-z0-9_-]{16,}` 扫描零命中；payloads 键集仅 `{client_task_id, model, prompt, size, background}`；`go2api_client.py` L41–47 对 sk-/Bearer/直链签名做 redact，Key 仅运行时从便签页内存解析（L93）。
- **未覆盖旧资产 / 未改生产代码**：`find . -newermt "2026-11-14 17:00" ! -newermt "2026-11-14 19:35"`（批次会话窗口，排除 batch 目录、docs、`.investigation`、`.godot`）**返回空**——批次窗口内项目无任何其他文件被写；`assets/art/zhaoye/manifest.json` mtime 仍为 2026-08-13 19:59（141 candidate/149 pending/20 rejected 原样）。今日 6 个 C# 源文件改动均发生在 09:23–10:15（另一条战术验收工作线，与 sprites 无关）。
- **未装 project skill**：项目内无 `.zcode/` 等 skill 目录；gsfpack 仅存在于批次证据目录。
- 提示词出处：`scripts/generate-zhaoye-content-art.ps1` L191/L259 确为图标/特效骨架句式，批次 prompts 开头与之结构一致。

## 2. 与报告不符 / 需修正项

| # | 级别 | 事项 | 证据 |
| --- | --- | --- | --- |
| 1 | P2 | `atlas_texture_example_fx_frame8.tres` 名实不符：region (768,384) = 格 6 而非 frame 8；`batch_manifest.json` L128 同误 | Godot 引擎解析输出（§1.3）；图集格 8 实为 (0,768) |
| 2 | P3 | 报告 §3 "receipt 不含直链签名"**不实**：两张 receipt 均含完整带 `sig=` 的图片直链（`exp≈2026-11-18` 过期）。非 API Key，属低敏过期 CDN 签名，但报告表述须更正，或 receipt 落盘前对 query 做 mask（与脚本内 mask_url 行为对齐） | `receipts/icons_elixir_task_receipt.json` L22、`fx_ink_burst_task_receipt.json` L22 |
| 3 | P3 | 批次目录位于 Godot 项目树内且**无 `.gdignore`**（同层 `generated/ui/`、`generated/world_packs/api_sources/` 等均有）→ 下次打开编辑器将自动导入本批 ~90 张 PNG（含 raw 1254/2508）产生 `.godot/imported` 缓存并在文件面板暴露候选资产；而若加 `.gdignore` 又会使候选 `.tres` 的 `res://` 引用失效——两者取舍需人工架构决策（移出项目树 / 加忽略 / 接受导入） | `find assets/art/generated -maxdepth 3 -name .gdignore` 结果 |
| 4 | P3 | 报告 §5.1 "占格率 0.7383" 未定义口径：实测逐格 α≥16 像素覆盖率为 0.11–0.37，0.7383 对应的是 bbox 最大边长/256（如 icon00 高 189/256）。建议在报告注明口径，避免误读为不合格 | audit_out.json per-cell occ16 |

## 3. 本检查未执行项（如实声明）

- **余额端点实时复核**：需要读取 Key，超出本验收员授权（不读取 Key）→ 未执行；余额证据仅为 receipts 快照与内部算术自洽。
- **收费生成/上传/重试出图**：按授权一律不调用 → icon_13 是否可修复、以及文档声称的"重试计费"行为均未验证。
- **prompt 逐字原创性比对**：仅核验骨架句式与引用行存在，未做全文 diff。
- **美术 approved 判定**：spec §9.5 要求人工美术负责人审核；本文件全部视觉内容仅为观察记录，不改变任何格的 candidate/pending 状态。
- `forge godot plan-install` / 正式管线接入：属架构决策，未执行（与报告限制一致）。

## 3.5 修复回访记录（2026-11-14 修复会话，独立于上述验收会话）

本节由修复会话补写。范围：仅本地加工/测试/文档更正；**零收费生成（本批仍为 2 请求 13 积分，未重出任何图）**、零 Key 读取、零 CDN 签名链接请求、未改 `assets/art/zhaoye/manifest.json`、未批准任何素材、未重采样像素（全批 120 张 PNG/GIF sha256 修复前后一致，含拒收 icon_13 与 raw 原图）。§2 各项处理如下（前状态 = §2 原文，后状态 = 本节实测）：

| §2 # | 前状态 | 修复动作 | 后状态（本会话实测命令/输出） |
| --- | --- | --- | --- |
| 1 (P2) | frame8 示例 region=(768,384,384,384)=行主序格 6；manifest L128 同误 | `delivery/godot/atlas_texture_example_fx_frame8.tres` region → `(0,768,384,384)`；manifest 更正并翻转 `engineValidated:true` | 隔离一次性 Godot 4.7.2（用户临时目录 `…/Temp/sf_fix_20261114/godot_iso/`）：`--headless --import` exit 0；`--headless --script res://check_res.gd` 输出 `frame8_example_region=[P:(0,768),S:(384,384)] ok=true`、`frame8_cell_vs_slice_bytes_equal=true`（格 8 与 `delivery/slices/fx_frames/frame_08.png` 逐字节一致，RGBA8）、`anim_names=["ink_burst_impact"] frame_count=16 speed=16.00 loop=false`、`regions_rowmajor_ok=true`（16 帧逐一相符）、满格 pivot=(192,192)、`example_icon_00_region` ok、`RESULT=PASS` exit 0；本项目 `.godot` 缓存 0 文件变化 |
| 2 (P3) | 两张 receipt 含完整带 `sig=` 的限时 CDN 直链（≈2026-11-18 过期）；报告 §3 表述不实 | 本地脱敏：`?exp=…[\\u0026]sig=…` 认证查询字段 → `?<REDACTED_CDN_SIG_QUERY>`（处理 raw 文本中 1–2 个反斜杠的 JSON 嵌套转义变体）；receipt 新增 `redaction` 字段；报告 §3 更正（明确先前 receipt 含限时 CDN 签名、非 API Key，现已脱敏） | 脱敏脚本（`python -I`）：`icons_elixir_task_receipt.json target_masked=1 residual=0`、`fx_ink_burst_task_receipt.json target_masked=1 residual=0`；模型/client_task_id/文件 sha256/字节/事件时间线/余额证据复核原样在；`docs/` 与批次目录复扫 `sig=[0-9a-fA-F]{8,}` 命中 0；`payloads/*.json` 键集仍仅 `{background,client_task_id,model,prompt,size}`；未扫描用户凭据（只扫 docs/ 与批次目录） |
| 3 (P3) | 批次目录无 `.gdignore`，Godot 将自动导入 raw/receipts/forge 全部资源；加 ignore 又会使候选 `.tres` 失效——需取舍 | 最小隔离布局（仅动本批目录内文件）：`delivery/`=atlas/slices/godot（唯一可导入子目录，候选 `.tres` 引用同步改为 `delivery/atlas/…`）；`source/.gdignore`+raw；`audit/.gdignore`+{receipts,payloads,prompts,forge}。未在批次根加 ignore（delivery 不失效），未动批次外资产，生产 manifest 仍未接线 | 隔离 Godot `--import` 后检查脚本输出 `ignored_dirs_import_files=0 (must be 0)`、`delivery_atlas_imported=true import_file_exists=true`；forge 两包在新路径 `audit/forge/` 重跑 `forge.cmd pack validate --path … --json` → 均 `{"valid": true}` exit 0 |
| 4 (P3) | "占格率 0.7383" 未注明口径 | 报告 §5.1 注明口径 = bbox 最大边长/256（bbox 边长比），并给出 alpha≥16 覆盖率 0.11–0.37 的独立复核区间；§9/manifest remediation 同步记录 | 文字更正落盘（无像素改动） |

**未修复/保持项（如实声明）**：icon_13 保持 **rejected**（切片/图集空格原样保留，未重出）；本批全部素材保持 **candidate**、人工美术审核 **pending**；特效消散段（13–15）蓝青倾向与暗底辉光缘仍留人工美术判断。修复会话自身一次检查输出曾短暂回显 receipt 中未脱敏前的查询串（会话内部输出，未落盘；脱敏后文件中已不存在）——如实记录。

## 4. 结论

报告与 `batch_manifest.json` 的技术声明经独立重跑全部成立（尺寸/分格/透明/边距/冲击帧/末帧/零 Provider/预算/幂等/范围红线/无 Key）；Godot 引擎验证在隔离沙箱补齐后，候选 `.tres` 亦为引擎可用状态。**本批维持 candidate、人工美术审核 pending 的状态机正确**。建议在人工审核前：修正 frame8 示例（#1）、更正报告 §3 直链签名表述并考虑 receipt 脱敏（#2）、对批次目录的 Godot 导入策略作出决策（#3）。

> **回访（2026-11-14）**：上列 #1/#2/#3 与 §2 #4 已由后续修复会话处理，见本文 §3.5 修复回访记录；#3 所列取舍已按"最小隔离布局"落地。
