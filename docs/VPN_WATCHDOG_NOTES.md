# VPN 看门狗 / UI（当前版本快照说明）

> 目的：将现有已做的 VPN 看门狗 + UI 脚本工作“固化存档”，便于随后全部删除并从头重做（做成真正的软件）。

## 目录位置
- 工作目录（当前使用）：`C:\Users\SWJ\.openclaw\workspace\automation\vpn`
- 先前存在副本：`C:\Users\SWJ\.openclaw\workspace\automation\vpn - 副本`

## 现有文件（关键）
- `vpn-watchdog.ps1`：VPN 断线检测与自动重连逻辑（包含 manual pause 概念、日志记录等）。
- `vpn-ui.ps1`：Windows Forms UI（需要交互桌面会话才能看到窗口）。
- `start-vpn-ui.ps1` / `start-vpn-ui.cmd`：用于清理残留进程与 flag，再启动 UI。
- `start-vpn-watchdog.cmd`：启动看门狗入口。
- `watchdog.log`：看门狗运行日志。
- `ui-start.log`：UI 启动器日志。

## 关键机制（已实现）
1. **manual-pause.flag**
   - UI 关闭/断开时写入该文件，禁止看门狗自动重连。
   - 退出暂停时清除该文件并恢复监督。

2. **ui-running.flag**
   - UI 启动时创建，用于向看门狗标识“UI 正在运行”。
   - 看门狗检测该标记：UI 关闭后看门狗退出。

3. **启动脚本的交互桌面检测（HasInteractiveDesktop）**
   - 检测到无交互桌面时，会在 `ui-start.log` 提示 UI 启动可能失败。

## 已知问题（当前未完全闭环）
- 在部分环境下：`start-vpn-ui.cmd` 双击后命令窗闪退、UI 不弹出。
- 需要在可见桌面会话中以“可捕获错误输出”的方式运行，才能定位具体异常（例如 WinForms/STA/权限/执行策略/路径等）。

## 存档
- 建议以 zip 方式固化 `automation\vpn` 全量目录（包含脚本、日志与截图），再进行删除重做。
