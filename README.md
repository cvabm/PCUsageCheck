# 电脑使用痕迹检查工具 (PCUsageCheck)

一个绿色单文件的 Windows 图形工具，用来快速检查电脑是否被别人动过（开机/关机、锁屏、登录、最近文件、运行过的程序、USB 设备）。
只读取系统日志、注册表和用户目录，**不修改任何系统设置**，也不联网。

## 运行

双击 `PCUsageCheck.exe`（会弹 UAC，因为读取“安全”日志、Prefetch、全用户 Recent 目录需要管理员权限）。

顶部选择时间范围（今天 / 近3天 / 近7天 / 近30天 / 全部），点“刷新”。
- 点表头可排序；`Ctrl+C` 复制选中行；右键可复制整行；鼠标悬停可看完整单元格内容。
- “导出当前页 CSV”：导出当前标签页为 CSV（UTF-8 带 BOM，Excel 可直接打开）。
- “导出完整报告 (HTML)”：把所有标签页汇总成一个带样式、异常标红的 HTML 报告。

## 各标签页说明

| 标签页 | 数据来源 | 说明 |
| --- | --- | --- |
| 时间线 | 合并下面几类事件 | 按时间倒序；可用复选框过滤“开关机/电源、锁屏/解锁、登录/远程”；异常事件标红 |
| 开关机/电源 | Windows 日志 → 系统 | 6005 开机、6006 关机、6008 意外关机、1074 进程发起关机/重启、41 异常断电/强制重启、12/13 内核启动/关闭、42/107 睡眠/唤醒（12/13、41/42/107 已限定提供程序，避免混入其他来源的同 ID 事件） |
| 锁屏/解锁 | Windows 日志 → 安全 | 4800 锁屏、4801 解锁、4802/4803 屏保启动/退出。依赖“审核其他登录/注销事件”策略，没开时查不到记录 |
| 登录记录 | Windows 日志 → 安全 | 4624 登录成功、4625 登录失败、4634 注销、4647 用户发起注销、4778/4779 远程会话重连/断开。默认只显示交互/远程登录（类型 2/7/10/11）并隐藏系统账户，可取消勾选查看全部；类型 10 = 远程桌面(RDP)，重点看来源 IP |
| 最近文件 | 各用户 `%APPDATA%\Microsoft\Windows\Recent` | .lnk/.url 快捷方式，解析出目标路径、参数、目标是否还存在；时间 = 快捷方式写入时间。若当前用户关闭了“显示最近使用的文件”(Start_TrackDocs=0)，列表可能为空（界面会提示） |
| 运行记录 (Prefetch) | `C:\Windows\Prefetch\*.pf` | 文件名前半段即程序名；时间取 .pf 文件最后修改时间（约等于最后运行）。Windows 约保留最近 1024 个，被清理过就查不到 |
| 运行记录 (UserAssist) | 注册表 `HKCU\...\Explorer\UserAssist` | ROT13 解码，含运行次数和最后运行时间；只记录通过资源管理器启动的程序，命令行启动的不在此列 |
| USB 设备 | 注册表 `USBSTOR` 与 `USB` | 曾经连接过的 U 盘/移动硬盘/USB 键鼠/摄像头/手机等；时间为注册表键最后写入时间，近似为最近接入/安装时间，仅供参考 |

## 使用限制（查不到不代表没动过）

- 日志被清理、被覆盖（日志滚动），或相关审核策略未开启时，对应记录会缺失。
- Prefetch、USB、Recent 都可能被清理或关闭记录；这些痕迹本身不是完整审计。
- Prefetch 时间、USB 注册表时间、Recent 快捷方式时间都是近似值，精确时间以事件日志为准。
- 每次事件日志查询最多取 5000 条，超出会截断并在页面顶部提示，请缩小时间范围。

## 手动开启锁屏审核策略（可选）

以管理员身份运行：

```cmd
auditpol /set /subcategory:"Other Logon/Logoff Events" /success:enable /failure:enable
```

中文系统子类别名可能是“其他登录/注销事件”，也可以使用 GUID：

```cmd
auditpol /set /subcategory:"{0CCE921C-69AE-11D9-BED3-505054503030}" /success:enable
```

## 重新编译

无需安装额外依赖，使用 Windows 自带的 .NET Framework 4.x `csc.exe`：

```cmd
build.cmd
```

源码位于 `src\`：

- `Program.cs`：入口，处理 `--tab N`（启动时定位标签页）和 `--selftest <目录>`（无界面自检，导出 CSV/HTML 与 summary.txt）
- `MainForm.cs`：WinForms 界面
- `TraceData.cs`：事件日志 / Recent / Prefetch / UserAssist / USB 采集
- `Tables.cs`：DataTable 构建、CSV 与 HTML 报告导出
- `SelfTest.cs`：自检逻辑
- `app.manifest`：要求管理员权限、DPI 感知

## 发布

推送 `v*` 标签（如 `v1.0.0`）后，GitHub Actions（`.github/workflows/release.yml`）会在 `windows-latest` 上调用 `build.cmd` 编译，并自动创建 Release，上传 `PCUsageCheck.exe` 与 `SHA256SUMS.txt`。也可以在 Actions 页面手动运行 Release 工作流并填写标签。
