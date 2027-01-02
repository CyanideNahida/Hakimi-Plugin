# Hakimi Plugin

**Antigravity 哈基米桌面猫猫挂件** · Windows x64 (`v1.3.1`)

一只住在 Google Antigravity 桌面窗口边缘的原生 WPF 猫猫挂件。保留低延迟零外部依赖的 Windows 原生 `WS_CHILD` 子窗口架构，支持 **右侧侧边栏智能避让与边缘半身探头（Mini Peek）**、**像素级透明边缘点击穿透**、**本地双帧静态 PNG 皮肤免编译热加载**、**多账号纯本地脱敏配额快照看板**、**多模型胶囊页签气泡与中文标点禁则断行（CJK Kinsoku）**，以及 **Gemini Neon / Helium / Carbon / Hydrogen / Orchestrator** 随模型自动换装与 `agy-soul` 人格卡联动、炫彩盲盒 **Roll**、三段式戳猫／点气泡互动、多窗口并行任务一键切窗、提前重置每周额度金色报喜卡、活人感微动画与 **「！？区区？！」区形态（Beta）** 四壁贴墙巡逻。

> 本项目为非官方社区扩展，源代码遵循 MIT 协议并在本项目原创部分附带 **No Claude 排他条款**（参考 `MITNC-1.0`，见 [LICENSE](LICENSE)）；部分第三方参考立绘与衍生爬行精灵表排除于 MIT 商业再分发范围，详见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。

![Hakimi Plugin 预览图](docs/preview.png)

## 核心特性

- **右侧面板自动避让 + 边缘半身探头（Mini Peek）**：
  - 自动探测右侧停靠的侧边栏面板（Soul Studio、Monitor、内置浏览器、DevTools 等），临时收缩可用停靠区域使猫猫与气泡顺滑左移，**不改写也不污染原记忆停靠位置（`layout.txt`）**，关闭侧栏即精准归位；
  - 可选独立开关 **边缘半身探头模式** 与 **常驻迷你额度胶囊**（右键菜单与挂件设置均支持分开控制）：探头模式下贴近底边待机收起半身仅露猫耳，悬停丝滑滑出；迷你额度胶囊可在全身或探头形态下常驻展示五小时／每周余量（展开气泡自动让位）。
- **像素级 Alpha 透明边缘点击穿透 + 本地双帧 PNG 皮肤热加载**：
  - 在 `WS_CHILD` 原生消息循环中拦截 `WM_NCHITTEST`，按当前立绘的 64×64 像素级 Alpha 遮罩（合并默认与按压帧，精确逆变换左右镜像与四壁爬行旋转）把猫耳与肩膀外侧透明边缘直接透传给底层 Antigravity 界面（`HTTRANSPARENT`），绝不误拦按钮点击；
  - 将任意静态 PNG（支持 `<名称>.png` + `<名称>.pressed.png` 或 `<目录>/idle.png` + `pressed.png`）放入 `%LOCALAPPDATA%\QuotaBuddy\skins\` 即可在右键「角色形象」菜单免编译热加载，自动按双帧联合 Alpha 包围盒零偏移裁切并生成 36×36 高清圆形菜单头像。
- **多账号本地脱敏配额快照看板（最多 4 号实时推算）**：
  - 本地自动记录最近 4 个已登录 Antigravity 账号的五小时／每周余量与重置时间戳至 `%LOCALAPPDATA%\QuotaBuddy\account-quotas.json`；**磁盘零明文邮箱**（仅保存 16 位 SHA-256 哈希 ID 与脱敏邮箱如 `cy***a@gmail.com`）；
  - 在「用量账本与趋势」顶部展示多账号快照卡片（0 条记录时自动折叠），每 30 秒本地推算后台账号是否已到点回满并支持一键 `×` 遗忘。
- **多模型胶囊页签气泡 + 中文标点禁则断行（CJK Kinsoku）**：
  - 开启「显示全部模型额度」且存在多个模型分组时，余额气泡顶部自动呈现紧凑胶囊页签（`Gemini`、`Claude/GPT` 等，带 `<15%` 珊瑚红低额圆点），支持点击与滚轮切换、根据当前模型智能选中初始页签，单分组时严格维持原版极简布局；
  - 语录气泡支持中文标点禁则断行（行首不孤立标点、行尾不孤立前引号／前括号、不劈裂 UTF-16 代理对）与椭圆气泡弦宽自适应字号拟合。
- **全系模型形象 + 炫彩盲盒 Roll + Soul 人格联动**：
  - 自动识别官方中英文模型选择器与 `Orchestrator` 子模型（兼容 `Low / Medium / High / Extra High` 与中文档位），实时切换 **Neon / Helium / Carbon / Hydrogen** 形象（保留已下架 `Argon` 供手动固定）；
  - 内置 `assets/chroma/` 5 套炫彩哈基米，支持右键 **Roll** 不连续重复随机切猫；
  - 可在「挂件设置」中开关 **随模型切换 Soul 人格**，切换元素模型时自动同步本机 `agy-soul` 角色卡。
- **三段式气泡互动 & 模型专属语录**：
  - **第 1 下**戳猫 → 弹出矢量额度气泡（五小时 & 每周剩余额度、重置倒计时与颜色预警）；
  - **第 2 下**戳猫或**直接点余额气泡** → 切换随机猫猫语录（支持 `{model}` / `{5h}` / `{week}` 实时变量、加权抽取与贴图彩蛋）；
  - **第 3 下**戳猫或**再点语录气泡** → 收起关闭；
  - 支持 **Neon / Helium / Carbon / Hydrogen / Orchestrator** 专属语录标签（当前模型约 45% 优先说对应猫猫台词，绝不串台），可在「管理自动语录」编辑器自由增删与试播。
- **多窗口并行任务角标 + 待批一键切窗**：
  - 头顶状态胶囊实时展示并发任务数（`N 任务`）与后台待批窗口数（琥珀色 `待批 N`）；
  - 点击角标弹出多窗口状态看板，点一下直接把对应 Antigravity 窗口拉到前台；单窗口时自动跳过额外跨窗扫描，零多余开销。
- **官方提前重置每周额度 · 金色报喜卡**：
  - 每 15 分钟低频巡检并在检测到周额度提前或大幅重置时（含同周期二次跳升去重），播放 4 音欢快和弦、发 Windows 原生 Toast 并在前台弹出金色报喜卡（标注比原定提前了多久）；后台触发时回前台自动补播。
- **活人感微动画 + 低周额（`<15%`）表情**：
  - 待机轻眨眼／轻抖耳、AI 干活时随机抖耳与弹性呼吸、持续空闲 5 分钟自动打瞌睡并飘浮 `z Z Z`、周额度低于 `15%` 自动切换低周额表情（无独立差分图的自定义立绘自动平滑降级为轻歪头打瞌睡与轻抖耳，不穿帮）。
- **「！？区区？！」区形态 + 四壁贴墙爬行巡逻（Beta）**：
  - 右键 **「形态 (Beta)」** 或在设置窗一键切换 `好女孩` ↔ `！？区区？！ (Beta)`；
  - 基于原生 `WS_CHILD` 客户端坐标零缩放重排滑行，支持四壁旋转贴合、`暂停 / 慢 / 中 / 快` 四档速度、`绕窗口整圈爬行` 及 24 FPS 干活狂爬动画；切回 `好女孩` 立即卸载渲染钩子并原样恢复当前角色。
- **用量账本、五槽自定义音效与原生稳定性加固**：
  - 自动记录每轮净消耗（兼容子代理归并、并发标记与幂等 `.ledger` 落盘）至 `%LOCALAPPDATA%\QuotaBuddy\history.jsonl`，右键「用量账本与趋势」查看今日／近 7 天／全部 KPI、趋势柱状图与模型排行；
  - 支持按压 / 松开 / 完成 / 审批 / 提问 5 槽自定义 WAV/MP3/M4A 音效及主音量滑块（音量 0% 时同步静音 Toast）；
  - 完整保留右键系统托盘菜单不消失修复（`IsTransientHostMenu`）、断电/锁屏/改分辨率子窗口自愈、128 KiB 脱敏轮转错误日志（`error.log`）以及 `mascot_say` / `get_quota_summary` MCP 工具。

## 安装方式

需要 **Windows x64、Antigravity 桌面应用** 与可用的 `agy` CLI。仓库已包含预编译的 `scripts/QuotaBuddy.exe`，可直接通过 GitHub 地址安装：

```powershell
agy plugin install https://github.com/CyanideNahida/Hakimi-Plugin.git
agy plugin list --json
```

或克隆到本地后验证并安装：

```powershell
git clone https://github.com/CyanideNahida/Hakimi-Plugin.git
cd Hakimi-Plugin
agy plugin validate --strict .
agy plugin install .
```

安装后在 Antigravity 的 **Customizations → Installed** 中确认 `Hakimi Plugin`（标识 `hakimi-plugin`）已启用，重开 Antigravity 主窗口即可看到猫猫出现在右下角。若之前启用过上游 `antigravity-catgirl-quota-plugin` 或旧版 `quota-buddy`，请先禁用避免重复挂载钩子。

## 从源码构建与测试

在 Windows x64 的 64 位 PowerShell 中运行（仅依赖系统自带 `.NET Framework 4.x` 编译器与 Windows WinRT 元数据，无需安装 .NET SDK）：

```powershell
.\build.ps1
.\tests\run.ps1
agy plugin validate --strict .
.\package.ps1
```

## 本地数据目录

所有个人配置与本地统计均保存在 `%LOCALAPPDATA%\QuotaBuddy\`，**零云端遥测、零外部联网上传**：

- `appearance.txt`：固定角色、炫彩皮肤或自定义 PNG 皮肤选择
- `skins\`：本地免编译静态 PNG 自定义皮肤目录（支持 `<名称>.png` 与 `<名称>.pressed.png`）
- `account-quotas.json`：多账号纯本地脱敏配额快照（最多 4 个，仅存哈希与脱敏邮箱）
- `layout.txt`：缩放比例与停靠边缘坐标（区形态巡逻与侧栏避让均不污染原记忆锚点）
- `alerts.txt`：气泡时长、提醒、音量、侧栏避让、半身探头、账号快照、微动画、Soul 联动与区形态设置
- `quotes.v3.json` / `quotes.txt` / `quote-images\`：语录库与自定义贴图
- `sounds\`：自定义音效转码缓存与配置
- `history.jsonl`：本地每轮额度消耗账本（自动按水位压缩）
- `refill-watch.txt`：回满与提前周额重置监测状态
- `error.log`：本地脱敏错误日志（上限 128 KiB 自动轮转）

## 开源协议与致谢

- 完整版本变更记录见 [CHANGELOG.md](CHANGELOG.md)。
- 源代码采用 [MIT License + No Claude Exclusion Addendum](LICENSE)（上游既有 MIT 授权不撤销，本项目原创增量部分明确排除 Anthropic / Claude / ClaudeBot 与 TDM 数据挖掘）。
- 第三方素材边界、版权排除说明及致谢名单见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。
