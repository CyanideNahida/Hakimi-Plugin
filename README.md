# Hakimi Plugin

**Antigravity 哈基米桌面猫猫挂件** · Windows x64 (`v1.2.1`)

一只住在 Google Antigravity 桌面窗口边缘的原生 WPF 猫猫挂件。保留低延迟零外部依赖的 Windows 原生 `WS_CHILD` 子窗口架构，支持 **Gemini Neon / Helium / Carbon / Hydrogen / Orchestrator** 随模型自动换装与 `agy-soul` 人格卡联动、炫彩盲盒 **Roll** 随机切猫、三段式戳猫／点气泡互动与模型专属语录、多窗口并行任务与待批一键切窗、官方提前重置每周额度金色报喜卡、活人感微动画（眨眼／抖耳／打瞌睡飘 `Zzz`／低周额表情）、五槽自定义音效以及 **「！？区区？！」区形态（Beta）** 四壁贴墙巡逻。

> 本项目为非官方开源社区扩展，源码采用 MIT 协议；部分第三方参考立绘与衍生爬行精灵表排除于 MIT 商业再分发范围，详见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。

![Hakimi Plugin 预览图](docs/preview.png)

## 核心特性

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

- `appearance.txt`：固定角色或炫彩皮肤选择
- `layout.txt`：缩放比例与停靠边缘坐标
- `alerts.txt`：气泡时长、提醒、音量、微动画、Soul 联动与区形态设置
- `quotes.v3.json` / `quotes.txt` / `quote-images\`：语录库与自定义贴图
- `sounds\`：自定义音效转码缓存与配置
- `history.jsonl`：本地每轮额度消耗账本（自动按水位压缩）
- `refill-watch.txt`：回满与提前周额重置监测状态
- `error.log`：本地脱敏错误日志（上限 128 KiB 自动轮转）

## 开源协议与致谢

- 完整版本变更记录见 [CHANGELOG.md](CHANGELOG.md)。
- 源代码采用 [MIT License](LICENSE)。
- 第三方素材边界、版权排除说明及致谢名单见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。
