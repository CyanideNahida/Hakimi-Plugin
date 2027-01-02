# Hakimi Plugin v1.3.1

Windows x64 版（2027-01-02 22:18）。全仓红队审计加固版本：根治系统免打扰 Toast 日志刷屏、修复跨屏混合 DPI 子窗与 150%/175% 弹窗裁切、单调时钟防回拨冻结、锁屏/休眠零耗电挂起与唤醒恢复、220ms 画刷分配消除与多窗口焦点切换保护。

## 本版修复与加固

- **P0 — 系统通知免打扰静默降级**：发送 Toast 前预检 `notifier.Setting`，对 `0x803E0111`（通知已禁用/专注助手）与 `0x803E0105` 停止无效重试与 `ToastFailed` 刷屏，改为单次 `ToastSuppressed` 记录并在通知恢复后自动复位，补齐并发回调原子锁。
- **P0 — 跨屏混合 DPI 与高分弹窗适配**：拦截 `WM_DPICHANGED` / `WM_DPICHANGED_AFTERPARENT` 并配合 `GetDpiForWindow` 自动重挂子窗；统一按宿主所在显示器工作区钳位与居中（兼容负坐标副屏与 150%/175% 缩放），为 `SoundEditor` 补充可滚动 `ScrollViewer`。
- **P1 — 性能、时钟与多窗口稳健性**：缓存冻结角标画刷消除 220ms 高频分配并修复区形态工作中角标被误藏缺陷；全链路轮询与缓存 TTL 改单调 `Stopwatch` 防时钟回拨冻结；锁屏/休眠自动暂停 60FPS 巡逻与 UIA 扫描，唤醒自动清旧缓存并续探过期额度；修复 `ModelSelectorEvents` 解绑异常卡死、补全全局 `DispatcherUnhandledException` 兜底与 `ReadBalance` 空指针守卫，并防止多窗口切换误关已打开的设置/统计/音效窗口。
- **P2 — 资源回收与布局细节**：停表清理 `peekRetractTimer` 与幂等 `Dispose()`；`Place()` 按侧栏避让后的有效宽度限缩缩放并为独立迷你胶囊预留净空；自定义皮肤目录指纹去重避免重复解码 PNG。
- **回归测试**：新增 `tests/HardeningAudit.cs`，全套 16 项审计与核心回归零警告通过。

## 安装方式

```powershell
agy plugin install https://github.com/CyanideNahida/Hakimi-Plugin.git
```

或下载 Release 附件中的 `hakimi-plugin-1.3.1-windows-x64.zip` 与 `.sha256` 校验后解压执行 `agy plugin install .\hakimi-plugin`。
