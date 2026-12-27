# Sprite Forge 图像生产管线调查报告（照夜天涯）

状态：**仅调查**。本报告基于对配置页、本项目文档/manifest/脚本与 GameSpriteForge 仓库（隔离下载）的阅读；未安装 Forge、未生成任何图像、未调用任何收费 API、未改动剧情设定。

## 1. 目的与范围

- 调查图像 API（`note.csci.cc/tu` 配置页）实际可用的图像模型、能力与计费规则。
- 审查 `MightyKartz/GameSpriteForge`（下称 Forge）的许可证、依赖、安装方式与官方 CLI 命令面。
- 给出最小可审阅批次建议：同类小图标与战棋基础特效，明确格距/留白/切片规则与审核门槛。
- 不改 `docs/zhaoye-art-direction.md`（视觉方向）与 `docs/zhaoye-art-production-spec.md`（生产合同）；本报告服从两者。

## 2. 信息来源与安全阅读方式

| 来源 | 内容 |
| --- | --- |
| `https://note.csci.cc/tu`（用户指定配置页） | API 服务网址、调用说明、模型与计费。经安全 HTTP 单次 GET，响应未回显、未落盘，由 `python -I` 脚本在内存解析，Key 行被掩码（输出中仅见 `<REDACTED>` 占位）；便签元数据确认 `hasPassword=False`、`burnAfterRead=False`，读取无破坏 |
| `iml/AGENTS.md`、`docs/zhaoye-art-direction.md`、`docs/zhaoye-art-production-spec.md`、`docs/schema/zhaoye-art-manifest.schema.json` | 项目定位、视觉方向、生产合同、机器可读合同 |
| `assets/art/zhaoye/manifest.json`、`assets/art/generated/api_zhaoye/*` | 资产登记现状与既有生成管线产物 |
| `scripts/generate-zhaoye-assets.ps1`、`scripts/generate-zhaoye-content-art.ps1`、`scripts/validate-zhaoye-art.ps1` | 既有生成/校验脚本 |
| `GameSpriteForge`（git clone，隔离目录，未安装） | README、`docs/automation/forge-cli.md`、`docs/releases/windows-portable.md`、`.agents/skills/forge-use/references/*`、`packages/providers/src/xai.rs`、`Cargo.toml`/`Cargo.lock`、`install.sh`、`LICENSE`、`THIRD_PARTY_NOTICES.md` |

安全约束执行情况：凭据未显示、未写入任何文件；本报告不含任何 Key；API Key 环境变量名（`GO2API_API_KEY`）来自 `asset-provenance.json` 的 `generator.keyEnvironmentVariable` 字段，属变量名非凭据本体。

## 3. 图像 API 服务事实（来自配置页，非敏感部分）

- Base URL：`https://tu.go2api.cc/v1`；鉴权 `Authorization: Bearer $API_KEY`；OpenAI SDK 兼容（`base_url` 同上）。
- 常见状态码：401 鉴权失败；402 积分不足；400 参数不支持/错误。
- 免费查询端点：`GET /v1/models`（列模型）、`GET /v1/balance`（查积分余额，返回 `{"object":"balance","balance":N,"unit":"credits"}`）。
- 图像端点：
  - `POST /v1/images/generations`：文生图，同步（有时 1–3 分钟）。
  - `POST /v1/images/edits`：图生图/参考图，multipart（`image` 字段可重复传多张参考图）。
  - `POST /api/image-tasks/generations` / `edits`：异步提交；`GET /api/image-tasks?ids=a,b` 轮询；`POST /api/image-tasks/cancel` 取消。
  - `POST /v1/images/vectorize`：导出 SVG，**免费**；仅限本账号用 gpt-image-2.6 生成的图，不支持 GIF；适合 Logo/图标/扁平插画，照片级写实图效果差且细节过多会 400。
- 视频端点（`/v1/videos*`）与本管线无关，此处不展开。

### 3.1 实际可用图像模型（以 API 文档为准；本会话未持有凭据，未调用 `/v1/models` 核实）

| 模型 | 清晰度 | 价格 | 特殊能力 |
| --- | --- | --- | --- |
| gpt-image-2 | 1K/2K/4K | 5–15 积分 | 基础文生图/图生图 |
| gpt-image-2.5 | 1K/2K/4K | 5–15 积分 | 透明底 |
| gpt-image-2.6 | 1K/2K/4K | 5–15 积分 | 透明底、GIF 动图（9 帧循环）、导出 SVG |
| nano-banana-2 | 1K/2K/4K | 4–15 积分 | 图像 |
| nano-banana-2.1 | 1K/2K/4K | 4–15 积分 | 图像 |
| nano-banana-pro | 1K/2K/4K | 5–18 积分 | 图像 |

文档注明：同一模型可能由多个后端提供，能力取并集、价格取各档最低。

### 3.2 参数与计费规则

- `resolution`（1K/2K/4K）优先级最高；`size` 为宽x高，长边 ≥1536 算 2K、≥3072 算 4K；`quality` 只记录，不影响清晰度与计费。
- `background: "transparent"` 输出带 alpha 通道 PNG，**仅限 gpt-image-2.5 / 2.6**，其他模型传了会 400。
- `output_format: "gif"` 输出 9 帧循环 GIF，价格同普通出图，**仅限 gpt-image-2.6**，且不能与透明底同开。
- 异步任务：`client_task_id` 必填（建议 UUID，≤128 字符，同 ID 重复提交只算第一次）；**积分在任务开始生成时扣**；失败自动退回；建议每 3–5 秒轮询；单任务约 15 分钟无结果判失败；任务记录保留 7 天；图片直链会过期，需尽快转存。
- **明确未知**：每个分辨率档（1K/2K/4K）的确切单价文档未列出，只有 4–15/5–18 的区间；当前积分余额未知（本会话环境未设 `GO2API_API_KEY`，未调用 `/v1/balance`）。

## 4. GameSpriteForge 审查结论

- 定位：面向 AI agent 的游戏资源 CLI（Rust，`Cargo.toml` workspace：`packages/cli|core|pack|providers`），当前版本 v0.7.7，**MIT 许可**（`LICENSE`；Forge PRO 是另行收费产品，与本项目无关）。
- 依赖：`Cargo.lock` 共 375 个 crate，网络栈 reqwest 0.12.28 + rustls，图像解码 `image`/`gif`/`webp`，凭据存取 `keyring`（OS 凭据库），无 npm 式安装脚本。随包分发的 FFmpeg/FFprobe 为 8.1.2、未启用 GPL 组件（`THIRD_PARTY_NOTICES.md`，LGPL-2.1+）。
- 安装脚本：`install.sh` 仅支持 macOS Apple Silicon（逐段审查，只访问 GitHub releases 并做 SHA-256/manifest/代码签名校验，无可疑行为）。**Windows 是实验性、未签名的便携包**（`docs/releases/windows-portable.md`），含完整 SHA-256 文件清单，安装器不改 PATH、不需管理员权限。
- 命令面（`docs/automation/forge-cli.md:81-114` 官方 Command reference，全部有文档出处，未虚构）：

```text
forge doctor --json
forge guide [RESOURCE] [--json]          # 离线只读用法指南
forge skill show|install|check --json
forge provider list --json
forge provider login --provider xai --method api-key|oauth   # 仅 xAI
forge project init / style create / style inspect
forge generate character|icon-set|prop-set --project --spec [--wait] --json
forge job get|report|cancel|retry|review
forge pack validate / pack preview        # preview 输出 mp4，需 pack_mp4_preview 能力
forge asset verify-images --root --lock --scan
forge source inspect --path sheet.png --frame-width W --frame-height H
forge receipt export|verify
forge godot plan-install / verify-install
forge plan prepare-static|prepare-asset|prepare-character|prepare-audio / plan execute
forge audio tools list|doctor / audio inspect / audio import
forge storage check / setup godot / godot lock|check|verify|export   # 后者需 godot_environment_setup 能力
```

- 处理/审核/导出支持：
  - 本地静态集：`plan prepare-static`，输入已是透明背景的单体 PNG（画布 64/128/256/512，1–64 项），前景适配到画布 82%，icons 居中，props 落地线 `(canvas/2, canvas - canvas/16)`；**零 Provider 请求**。
  - 本地动画/特效：`plan prepare-asset`（单动作）/`prepare-character`（多动作），输入 `png_sequence` 或 `sprite_sheet`（`split:{"mode":"fixed_grid",...}`，row-major）；`matting:{"mode":"preserve_alpha"}`、`normalize.mode:"preserve_source"`、`manualAnchor`、`frameDurationsMs`；特效可用 `"quality":{"profile":"effect","requireGameReady":true,"allowTransparentTail":true}`（要求非循环）。
  - 审核边界：一致性画像只有 `game_ready / awaiting_review / regenerate|blocked` 三态；`job review` 只能提升 `awaiting_review` 灰带结果，**不能绕过缺帧/损坏/Alpha/裁切/画布等硬门**（forge-cli.md "job review" 节）；receipt 校验只证明证据链，`visualReview` 需独立阅读，可以是 `pending/rejected/not_recorded`。
  - Godot 交付：校验 Pack → 头less 导入 → 安装纹理/SpriteFrames/场景/音频，带安装回执、失败回滚、`forge_usage.json` 锚点元数据。
- 明确的能力事实（源码核对）：
  - Provider **仅 xAI**：`packages/providers/src/` 只有 `xai.rs` 与离线 `fixture.rs`；默认 `DEFAULT_BASE_URL="https://api.x.ai/v1"`、`DEFAULT_IMAGE_MODEL="grok-imagine-image-quality"`（`xai.rs:26-27`）。
  - CLI **没有** base URL 覆盖入口（无环境变量、无登录 flag；`validate_base_url` 仅对 OAuth 限定 x.ai 域，`xai.rs:744-756`，但用户侧无法配置自定义 base URL）。
  - **结论：本项目的 go2api 图像服务无法接入 Forge 的 generate 管线。** Forge 的 `generate` 属于另一笔 xAI 账号费用，本次不使用。Forge 在本管线中的正确角色是**零 Provider 请求的本地处理/检查/验证/交付工具**。

## 5. 既有项目管线现状（对接点）

- 运行时：Godot 4.6 + .NET 10 战棋 RPG（`iml/AGENTS.md`）；战斗动画经 `AssetResolver` 从 `assets/animation/combatant|skill` 加载 AnimationLibrary；图集经 `assets/art/atlas*`。
- 生产合同：`icon_item`/`icon_skill` 256×256 straight alpha、单体 68–78%、四边 ≥24px、无文字/品质框；`skill_fx` 图集固定 1536×1536、4×4 严格 16 帧、单帧 384×384、pivot (192,192)、16fps、impactFrame=8、`blend` 显式登记（`docs/zhaoye-art-production-spec.md` §3/§5）。
- 既有生成脚本（`scripts/generate-zhaoye-content-art.ps1`）：
  - 默认 `gpt-image-2` + `resolution 2K`（L4/L6），请求 `POST /v1/images/generations`（L50）与 `/v1/images/edits`（L60）。
  - **透明度获取方式**：不是 `background=transparent`（gpt-image-2 不支持），而是提示词强制纯绿 `#00FF00` 背景 + `Convert-Image` 绿色占优度 alpha 抽取（L96-104）。
  - 图标：一次 `1024x1024` 4×4 十六格图集请求（L191-192），逐格裁 256×256 再抠像（L196-215）。
  - 特效：一次 `1536x1536` 请求，提示词按"帧 1-3 蓄势 / 4-7 展开 / 8-11 冲击（第 9 帧最强接触）/ 12-16 消散"描述连续演化（L259-261）。
- 现状统计（`assets/art/zhaoye/manifest.json`，本会话脚本汇总）：151 条资产 = **141 candidate + 10 rejected + 0 approved**；`icon_item` 99 条（256×256 straight）、`skill_fx` 16 条（1536×1536、`animation` 子对象含 frameCount 16/impactFrame 8/blend alpha，与 spec 完全一致）；全部 `visualReview: pending`。
- 发现的遗留不一致（本次不修改，仅记录）：14 条 `combat_*`/`paper_doll_part` 历史条目中仍有 `candidate` 状态（如 `character.liu_jingtao.combat.idle`），而 spec §9.2 规定该两类只可保留为 `legacy_noncompliant` 或 `rejected`，需要人工整改。

## 6. 最小可审阅批次建议

前提：当前瓶颈是 141 条 candidate 的**人工视觉审核积压（0 approved）**。任何新批次应先消耗既有审核产能，或与审核并行小步推进。候选区（`status=candidate/generated`）**绝不自动 approved**——项目层与 Forge 层的任何自动结果都只是技术证据，`approved` 只能由人工审核写入（spec §9）。

### Batch A：同类小图标（优先，单张图集）

- **目标**：同类道具图标 16 个（同一材质家族，如"丹药/药材"一类），风格沿用 manifest `styleProfile` 与既有提示词骨架（`generate-zhaoye-content-art.ps1:191`），不改剧情设定。
- **请求**：1 次 `POST /v1/images/generations`；`size=1024x1024`（1K 档，约 5 积分档，**档位单价未知**）；模型建议见 §6.3。批量>1 张时改走 `/api/image-tasks` 异步。
- **图集与切片规则（必须先声明后执行）**：
  - 源图 1024×1024 → 4×4 → 每格 256×256，row-major；格距为硬边界（模型提示词要求"十六等分格、无格线/边框"）。
  - 每格单体占 68%–78%，格内四边 ≥24px，透明 straight alpha，无文字/数字/数量/品质框/背景板。
  - 逐格切片后**逐格**独立验收；任一格构图/材质/透明度不合格即该格废弃，不得以整图集"看起来没问题"放行。
  - 不合格格的补救：整图重出（≤2 次，计入请求数）或对缺陷格单独出 1024×1024 单体图后按 68–78% 规范裁切登记。
- **产物**：≤16 个 `icon_item` PNG（256×256 RGBA）→ `assets/art/generated/api_zhaoye/icons/items/` 暂存 → 登记 manifest（candidate + SHA-256 + provenance：`kind=generated, producer=go2api_image_generation, model, promptId`，沿用 `asset-provenance.json` 的既有字段模式）→ `pwsh -NoProfile -File scripts/validate-zhaoye-art.ps1` 全绿 → 人工视觉审核 → approved 才可迁入生产目录引用。
- **不把 16 格概念拼图当 16 个成品**：切片产物必须逐个过校验与审核；图集源图只留作 receipt/追溯。

### Batch B：战棋基础特效（16 帧图集）

- **目标**：1–2 个通用战斗反馈特效（如"墨爆命中印""淡金治疗余波"），对应 spec §5 的通用层（轨迹/接触闪/命中符号），复用于多技能，不绑定具体剧情技能。
- **请求**：每个特效 1 次 `POST /v1/images/generations`，`size=1536x1536`（2K 档）。帧数/分辨率按生产合同定死（16 帧、384×384/帧），**不因工具能力调整合同**。
- **连续性是硬门槛**：提示词按"同一效果连续演化、0-2 蓄势/3-6 展开/7-10 冲击（impactFrame=8）/11-15 余波消散"描述（沿用 `generate-zhaoye-content-art.ps1:259` 骨架，去掉绿幕句改用透明底）；成品逐帧检查"每格必须是同一效果的连续演化，不得是 16 个图标、不同技能或完整场景"（spec §5）。任何拼贴/跳变 → 整张拒收重出；**严禁把一张概念拼图或 16 个静态变体登记成可用动画**。
- **候选辅助手段（可选，不算成品）**：`gpt-image-2.6` 的 `output_format=gif`（9 帧循环、同价）可先出一张小 GIF 确认运动感与节奏，再按 16 帧合同正式出图。注意 GIF 不能与透明底同开、无 alpha 通道，仅作运动参考，不作为帧来源。
- **产物**：每特效 1 个 1536×1536 RGBA 图集 → manifest `skill_fx` 登记（candidate，`animation` 子对象填 frameCount 16/columns 4/rows 4/fps 16/pivot 192,192/impactFrame 8/blend alpha|additive）→ 校验脚本 → 人工逐帧审核（spec §5.4 清单 8 项）→ approved。
- **一次小批合计**：Batch A 1 次 + Batch B 1–2 次 = **2–3 次请求**；估算区间成本：图标 1K 约 5 积分档 + 特效 2K 约 10 积分档 → **合计约 15–30 积分（区间估计；各档确切单价文档未列，明确未知）**；余额未知，执行前应先 `GET /v1/balance` 确认（免费端点）。

### 6.3 模型选择建议

- **最适合：gpt-image-2.6**。理由：与 gpt-image-2 同价（5–15），且是唯一同时具备 `background=transparent`（原生 straight alpha，省去绿幕抠像及其色边风险）+ GIF（运动参考）+ 免费 SVG 导出的模型；图标/特效都吃 alpha。
- 备选：gpt-image-2 + 既有绿幕抠像管线（已被 141 条 candidate 验证过的成熟路径；如 2.6 透明底在校验/审核中出现边缘色边，回退此路径）。
- 成本优化候选：nano-banana-2 / 2.1（区间 4–15 更低），但文档未标注透明底能力 → 必须走绿幕抠像；留作后续批次试验，不进首个批次。
- SVG 导出注意：仅适用于 gpt-image-2.6 产出；本项目是厚涂写实风，写实图标细节密度高，SVG 转换可能 400 或效果差——只作图标矢量备份探索，非生产必需。
- 提示词纪律：只发送必要的原创提示文本（沿用房内提示词骨架 + 本批次对象描述）；`/images/edits` 仅上传房内自有参考图（如角色母版）；**不上传整个项目、代码或任何用户数据**。

## 7. Forge 的接入方式与精确安装步骤（Windows）

Forge 在本管线中**只承担零 Provider 请求的本地环节**，推荐最小接入：

1. `forge source inspect --path <图集>.png --frame-width 384 --frame-height 384`：切片前检查实际格边界、边缘触界/残影，作为切片规则的独立证据。
2. （可选）`forge asset verify-images`：对项目已声明 PNG 的哈希/尺寸/alpha 契约做第二道技术校验（需 `project_image_contract_verification` 能力）。
3. （可选试点，需架构决策后再做）特效经 `plan prepare-asset` + `sprite_sheet fixed_grid(384×384, 4×4)` + `matting preserve_alpha` + `normalize preserve_source` + `quality.profile=effect, allowTransparentTail=true, loop=false` 生成 SpriteFrames 并 `godot plan-install`——但项目运行时当前走 `AssetResolver` + zhaoye manifest 自有路径，引入 Forge gsfpack 交付是并行资源路径变更，**须先由人工架构决策，不在首个批次内**。
4. `pack preview`（mp4）可作人工审核的快速过目材料，不替代 Godot 实机验收（Forge 文档原话：*"A generated battle illustration is a concept, not an engine capture"*，`.agents/skills/forge-use/references/animation.md`）。

安装步骤（全部引用 `README.md` Install 节与 `docs/releases/windows-portable.md`，v0.7.7）：

```powershell
# 0) 在仓库外的隔离目录进行（例如 D:\proj\iml\.investigation\untrusted\forge-install\）
# 1) 下载官方最新发布的单一安装包与校验文件
#    https://github.com/MightyKartz/GameSpriteForge/releases/latest/download/forge-windows-installer.zip
#    以及同名 .sha256；逐字节校验哈希（Windows 包 experimental、未签名，哈希即完整性依据）
# 2) 解包并审阅安装脚本后执行（包内含 install-windows.ps1 与共享安装脚本，先读再跑）
Expand-Archive .\forge-windows-installer.zip .\forge-windows
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\forge-windows\install-windows.ps1
#    可选：-InstallDirectory 'C:\Tools\Forge'（不改 PATH、无需管理员）
# 3) 验证安装（入口固定为 bin\forge.cmd）
& "$env:LOCALAPPDATA\GameSpriteForge\bin\forge.cmd" doctor --json
#    检查 data.build（gitCommit/target/features）与 data.capabilities：
#    本计划用到的能力 ID 至少含 source_png_inspection；试点交付还需 local_animation_import、
#    preserve_source_coordinates、local_animation_timing、whole_sheet_source_transform、
#    pack_validation、godot_install、project_image_contract_verification
# 4) 离线读用法指南（只读、无凭据访问）
& "$env:LOCALAPPDATA\GameSpriteForge\bin\forge.cmd" guide overview
& "$env:LOCALAPPDATA\GameSpriteForge\bin\forge.cmd" guide static
& "$env:LOCALAPPDATA\GameSpriteForge\bin\forge.cmd" guide animation
# 5) Godot 4.6.x 对接（项目当前为 Godot 4.6，Forge 支持 4.6.x/4.7.x；可用 --path 指向本机已验证 console 版）
& "$env:LOCALAPPDATA\GameSpriteForge\bin\forge.cmd" setup godot --path <Godot4.6_console_exe>
# 6) 明确不执行：forge provider login（本次不接任何付费账号；其默认 provider 是 xAI，与本项目 go2api 服务无关）
```

可选项（须用户确认）：`forge skill install --project D:\proj\iml\iml` 会把 `.agents/skills/forge-use/` 写入并提交到游戏仓库（第三方内容入库），README 推荐但**须经用户决定**；不装也不影响使用，`forge guide` 提供同等离线内容。

版本纪律：游戏侧锁定已验证的 `forge.cmd` 绝对路径为 `FORGE_BIN`，升级后先 `doctor --json` 核对 capabilities，再换 pin（forge-cli.md）。

## 8. 产物与审核门槛（双层）

| 层 | 技术证据 | 人工门槛 |
| --- | --- | --- |
| 项目层（权威，发布只消费 `approved`） | `scripts/validate-zhaoye-art.ps1` 零错误；尺寸/alpha/哈希与 manifest 一致；Godot 原生尺寸 + `AtlasTexture.Region` 裁切验证 | `visualReview.approved` 由美术负责人填写（自生成、自审核不得同一人，spec §9.5）；`candidate` 永不自动升级 |
| Forge 层（辅助，不替代项目层） | `doctor` capabilities、`source inspect` 格边界报告、`plan prepare-*` quality report、`pack validate`、`receipt verify`（`visualReview` 字段独立可查） | `job review` 不能越过硬门；Forge 的 `game_ready` ≠ 美术 approved |

## 9. 凭据管理

- `GO2API_API_KEY` 只存在于允许的本机私有存储或运行环境（现有管线经 `asset-provenance.json` 登记环境变量名并在进程内读取，`generate-zhaoye-assets.ps1:12-13` 强制要求进程环境提供）。
- 禁止把 Key 写入 repo、manifest、receipt、日志、报告或命令可见文本（spec §8 明令；本报告与本次会话均未出现 Key 明文）。
- 不向 GitHub 或任何第三方发送凭据；Forge 不需要 go2api 凭据（本地环节零 Provider 请求）。

## 10. 检查清单与已知边界

本会话实际执行：

- [x] 安全读取并内存解析 `note.csci.cc/tu`（curl 单次 GET + `python -I` 脚本；元数据确认未加密未焚毁；Key 行掩码，未回显原文）。
- [x] 隔离 clone `MightyKartz/GameSpriteForge`（首连超时，重试成功；`git log` 最新提交 05e3e53）。
- [x] 审查 Forge README/安装脚本（install.sh 全文）/许可证（MIT）/依赖（Cargo.lock 375 crates + THIRD_PARTY_NOTICES）/CLI 文档（forge-cli.md 全文）/provider 源码（xai.rs）。
- [x] manifest 汇总与既有脚本证据链（model/尺寸/切片/抠像规则均定位到行号）。
- [x] 确认候选区现状：141 candidate / 0 approved / visualReview 全 pending。

未执行（与调查边界一致）：

- [ ] `forge doctor` 等任何 Forge 命令（未安装——本次只调查；命令面均以仓库文档/源码为准，未本地验证）。
- [ ] `GET /v1/models`、`GET /v1/balance`（免费端点，但当前环境未设 `GO2API_API_KEY`；实际可用模型与余额以 API 文档为准，余额未知）。
- [ ] 任何图像生成请求（禁止触发收费 API）。
- [ ] Forge skill 写入本仓库（须用户决定）。

已知边界与风险：

1. Forge Windows 包为 experimental、未签名——安装时必须校验 `.sha256` 并先审阅安装脚本。
2. 每个分辨率档的确切单价未知（文档仅给区间），一次小批的实际扣费以服务端结算为准；余额未知。
3. AI 模型对"16 帧连续演化"的遵循度不稳定，Batch B 预期存在拒收重出成本；每次重出都计入请求数。
4. manifest 中遗留 `combat_*` 条目状态与 spec §9.2 冲突，需单独人工整改。
5. Forge 特效交付（gsfpack/SpriteFrames）与现有 `AssetResolver` 路径的取舍是架构决策，首个批次不引入。
