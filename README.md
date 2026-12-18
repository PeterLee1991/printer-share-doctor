# 打印共享医生（PrinterShareDoctor）

（当前版本：1.1.0）一款面向 Windows 10/11 的打印机共享诊断与修复工具。图形界面一次检查 **23 个项目**，其中 **20 项**具备自动修复逻辑；按所选选项与安全条件自动处理常见故障，并提供命令行版、错误代码速查、备份快照与回滚、HTML/JSON 报告。1.1.0 融合了旧共享修复工具中可安全落地的能力，并为 **0x00000040（网络名不再可用）** 增加了专门的 RPC 端点与端口排查路线。

![诊断修复页（基础界面）](assets/screenshot-dashboard.png)

**GitHub 仓库**：<https://github.com/PeterLee1991/printer-share-doctor>　·　**下载发布包**：[v1.1.0 Releases](https://github.com/PeterLee1991/printer-share-doctor/releases/tag/v1.1.0)

## 快速开始

直接运行 [PrinterShareDoctor.exe](dist/PrinterShareDoctor.exe)：

1. 程序启动时自动请求管理员权限；取消 UAC 后仍会以**只读模式**打开，可完成大多数只读诊断。
2. 首次打开自动执行诊断，状态分为：**正常、提示、异常、故障、未知**。
3. 检查“修复选项”，需要时点击 **一键修复**；也可在列表选中某一项后点击 **修复选中**。
4. 需要处理指定错误时，打开 **故障代码** 页选择代码，再点击 **修复相关项**。`0x00000040` 的路线见下文。
5. 修复后在 **修复记录** 页查看快照，必要时撤销对应修改；在诊断页可导出 HTML / JSON 报告。

> 0x0000011B、0x00000709、0x00000040 等共享连接错误通常需要**服务器端和客户端分别运行本工具**。服务器端指直接连接打印机并启用共享的电脑。

## 覆盖范围

| 分类 | 检查项目 | 可自动处理的内容 |
| --- | --- | --- |
| 核心服务 | RPCSS、RpcEptMapper/DcomLaunch（RPC 端点映射与 TCP 135 监听）、Print Spooler、LanmanServer、LanmanWorkstation | 在已安装的前提下启动服务、纠正异常启动类型；缺少系统组件时只给出 SFC/DISM 建议，不伪造服务 |
| 网络与防火墙 | BFE/MpsSvc 防火墙基础服务、网络发现相关服务 | 启动并解除被禁用的发现服务 |
| 网络与防火墙 | 活动网络位置 | 按选项把活动公用网络切换为专用，不改非活动配置 |
| 网络与防火墙 | 文件和打印机共享、网络发现内置入站规则 | 仅为活动专用网络启用适用的原有规则，不对公用网络开放 |
| 网络与防火墙 | 打印共享 RPC 端口规则（`rpc_ports`） | 在活动专用网络且共享内置规则就绪时，按选项添加/启用 TCP 135、TCP 49152–65535 入站规则；仅 LocalSubnet，动态端口规则仅允许 spoolsv.exe |
| 共享配置 | `print$` 隐藏共享、共享读取权限 | 缺失时创建并授予 Everyone 只读；权限不足时补授 Everyone/Authenticated Users 只读；不覆盖自定义共享路径 |
| 兼容性 | RPC 认证级别 RpcAuthnLevelPrivacyEnabled | 按选项写为 0 并重启 Print Spooler |
| 兼容性 | RestrictDriverInstallationToAdministrators | 按选项写为 0 并重启 Print Spooler；默认关闭 |
| 兼容性 | 来宾/免密登录 AllowInsecureGuestAuth | 按选项写入来宾策略并尝试重启 Workstation；默认关闭，不启用 Guest 系统账号、不清空密码 |
| 兼容性 | 旧版 RPC over Named Pipes 策略、旧版 Point and Print 提示策略 | 仅当显式勾选“旧版兼容”才写入受控兼容值并重启 Print Spooler；默认只提示 |
| 打印队列 | 后台打印目录、磁盘空间、队列积压文件 | 创建目录；按选项备份并清空队列，必要时重启服务；低磁盘空间只提示 |
| 打印机设置 | 默认打印机是否缺失或状态异常 | 仅当原默认缺失或异常时，备份 HKCU 的 Device 值并选择状态正常的本地物理打印机；不切换健康的默认设备，不选虚拟或网络队列 |
| 共享配置 | 本机共享打印机列表、打印机状态、近 7 天服务错误与 spoolsv.exe 崩溃记录 | 提示项，不自动改动设备、驱动、硬件或历史日志 |

“具备自动修复逻辑”不等于无条件全部修改：只处理当前异常、对应选项已启用且安全前置条件满足的项目；每次修改后复检。凭据、DNS、第三方防火墙、厂商驱动包和硬件故障仍需人工处理。

### 修复选项

| 选项 | 默认 | 作用与影响 |
| --- | --- | --- |
| RPC 兼容（0x11B） | 开 | 将 RpcAuthnLevelPrivacyEnabled 写为 0，重启 Print Spooler；会降低打印 RPC 认证隐私要求，两端按需设置 |
| 网络切为专用 | 开 | 把活动的公用网络切换为专用，再启用共享规则；不会把内置共享规则开放到公用网络 |
| 允许来宾访问 | 关 | 设置 AllowInsecureGuestAuth=1，尝试重启 Workstation；仅用于无密码共享的受控局域网，会降低默认防护 |
| 清空打印队列 | 关 | 停止 Print Spooler，把队列文件备份进快照，清空 spool\PRINTERS 后恢复服务；会删除所有待处理打印任务 |
| 允许安装打印驱动 | 关 | 将 RestrictDriverInstallationToAdministrators 写为 0；放宽普通用户安装共享打印机驱动的限制 |
| 添加专用网络 RPC 端口规则 | 开 | 仅在活动专用网络且内置共享规则已就绪时，创建/启用 `PrinterShareDoctor-PrintRpc-135` 与 `PrinterShareDoctor-PrintRpc-Dynamic`。前者为入站 TCP 135；后者为入站 TCP 49152–65535，限定 spoolsv.exe。两者都仅 Profile=Private、RemoteAddress=LocalSubnet。不会修改公用配置或关闭防火墙 |
| 自动选择默认打印机 | 开 | 仅当默认打印机缺失或状态异常且存在健康本地物理候选时，备份并设置默认；不会抢占状态正常或虚拟的默认打印机 |
| 旧版兼容（降低安全限制） | 关 | 写入 RpcUseNamedPipeProtocol=1、RpcProtocols=7，若 ForceKerberosForRpc 存在则置 0；写入 NoWarningNoElevationOnInstall=1、UpdatePromptSettings=2，并重启 Print Spooler。会放宽 RPC 传输与驱动安装提示，仅在旧服务器/旧驱动确需时用于受信任专用网络。它不改变驱动安装管理员限制，也不启用 SMB1 |

“当前可自动修复”数量会随选项实时变化。未勾选对应选项的异常不会在一键修复中自动处理；关闭选项并不会撤销此前已经生效的系统设置。

### 0x00000040（网络名不再可用）

`0x00000040` 即十进制 `64`（ERROR_NETNAME_DELETED）。它可能是 SMB 会话/服务问题，也可能是 Win11 22H2+ 打印 RPC 默认走 TCP 后，命名管道或端口链路不匹配。工具不把代码当作单一病因，而是按以下顺序诊断和处理：

1. 检查 Server、Workstation、RPCSS、RpcEptMapper/DcomLaunch、Spooler 与发现服务；能安全恢复的服务会被纠正并复检。
2. `rpc_endpoints` 检查 RpcEptMapper、DcomLaunch 是否自动运行以及本机 TCP 135 是否监听。服务缺失或 TCP 135 未监听不冒充已修复，提示 SFC/DISM 或系统排查。
3. `rpc_ports` 仅在活动专用网络且文件和打印机共享内置规则就绪后，添加/修复上述受限 RPC 入站规则。端口范围针对默认 RPC 动态端口段；若组策略自定义了 RPC 端口范围，需管理员按实际范围另行配置。
4. 默认保留现代 RPC over TCP，不自动启用旧协议。若旧打印服务器/旧驱动明确要求，再显式勾选“旧版兼容”，在两端按需应用并重新连接。
5. DNS/主机名解析、凭据、失效网络连接、第三方安全软件、路由器 AP 隔离、驱动或系统组件损坏仍按代码页步骤人工核对。命令行 `--repair-code 0x00000040` 只自动处理当前满足条件的关联项，不保证修复所有可能病因。

参考：[Microsoft Learn：Windows 11 RPC connection updates for print](https://learn.microsoft.com/en-us/troubleshoot/windows-client/printing/windows-11-rpc-connection-updates-for-print)。

## 错误代码速查

工具内收录 8 个常见代码，每个代码提供含义、常见原因、处理步骤及关联检查项：`0x0000011B`、`0x00000709`、`0x00000BC4`、`0x000007D1`、`0x0000007E`、`0x00000005`、`0x00000040`、`0x000006D9`。错误代码页的“修复相关项”只处理关联项目中可自动处理的部分；凭据、硬件与厂商驱动包按页面步骤核对。

## 命令行版

[PrinterShareDoctor-cli.exe](dist/PrinterShareDoctor-cli.exe) 是控制台程序，适合脚本、批处理和远程终端；[PrinterShareDoctor.exe](dist/PrinterShareDoctor.exe) 支持同样的参数，但作为图形程序，脚本中应使用 CLI 版以同步等待退出码。

```powershell
# 只读诊断并导出报告（发现问题退出码 2）
.\PrinterShareDoctor-cli.exe --diagnose --html report.html --json report.json

# 一键修复（需管理员终端）；默认启用 RPC 兼容、专用网络切换、RPC 端口规则与默认打印机选择
.\PrinterShareDoctor-cli.exe --fix

# 清理卡住的队列并允许来宾访问（显式启用默认关闭的选项）
.\PrinterShareDoctor-cli.exe --fix --clear-queue --guest

# 不修改 RPC 隐私兼容、不切网络、不添加 RPC 端口规则、不切换默认打印机
.\PrinterShareDoctor-cli.exe --fix --no-rpc-compat --no-private-network --no-rpc-ports --no-fix-default-printer

# 针对 0x00000040 自动处理当前适用的关联项；不会自动启用旧版兼容
.\PrinterShareDoctor-cli.exe --repair-code 0x00000040

# 旧打印服务器需要旧版 RPC/Point-and-Print 提示时才显式加入；请在受控专用网络两端评估
.\PrinterShareDoctor-cli.exe --repair-code 0x40 --legacy-compat

# 运行内置自检
.\PrinterShareDoctor-cli.exe --self-test
```

退出码：0 正常或问题已解决；2 仍存在需要处理的问题；1 参数、权限或运行错误。修复需要管理员终端；非管理员执行 `--fix` 会被拒绝，诊断仍可执行，部分项目会显示“未知”。

## 快照与回滚

自动修复、打印机共享修改、队列清理、打印服务重启、网络切换与回滚操作前会按需创建快照，默认保存在 %ProgramData%\PrinterShareDoctor\backups（不可写时自动回退到程序数据目录）。在“修复记录”中选择快照后撤销：

- **可自动回滚**：本次快照记录的 HKLM 注册表值以及默认打印机使用的 HKCU `Software\Microsoft\Windows NT\CurrentVersion\Windows` 的 `Device` 值（恢复原值或删除新增值）；服务启动类型与运行状态；打印机共享状态与共享名；队列文件（重新放回 spool\PRINTERS）；本次启用的内置共享/发现入站规则（恢复为启用前的禁用状态）；本工具新建或重新启用的受控 RPC 端口规则（删除本次新建规则，或把先前禁用的原规则恢复为禁用）。防火墙规则仅记录存在与启用状态，不恢复其他属性。
- **保留不自动回滚**：`print$` 共享的创建、凭据、用户自行安装的驱动，以及未被本工具修改的防火墙规则。界面在生成快照和回滚时均有说明。对同名但配置不符的自定义 RPC 规则，本工具既不覆盖也不纳入自动修复。

回滚只恢复快照中列出的状态，不保证回滚后的端口规则配置符合当时的网络策略；回滚期间打印服务可能短暂停止；手动修改或新打印作业可能被覆盖。需要保留当前状态时，先导出诊断报告，或在回滚前另行备份。

## 数据位置与环境变量

| 变量 | 说明 |
| --- | --- |
| PRINTER_SHARE_DOCTOR_HOME | 指定数据目录（日志、快照、自检临时文件）；缺省依次尝试 ProgramData、LocalAppData、程序目录下的 data |
| PRINTER_SHARE_DOCTOR_GUI_SAFE | 取值 auto（默认）、1 或 0。当进程加载了 GPP64/GamePP 等窗口覆盖模块时，auto 会让图形界面在执行后台系统命令期间临时最小化、结束后恢复；1 强制开启，0 关闭。适用于远程桌面、自动化或覆盖层冲突环境 |
| PRINTER_SHARE_DOCTOR_NO_AUTO_DIAG | 设为 1 时不自动执行首次诊断（界面测试用） |
| PRINTER_SHARE_DOCTOR_NO_ELEVATE | 设为 1 时跳过启动时的管理员重启（只读界面测试用） |

日志按天写入数据目录的 logs\app-YYYYMMDD.log，报告不自动上传，全部在本机生成。

## 构建

[build.ps1](build.ps1) 使用 Windows 自带的 .NET Framework 4.x csc.exe，无需 NuGet 或联网：

```powershell
.\build.ps1
```

输出：`dist\PrinterShareDoctor.exe`（WinExe）、`dist\PrinterShareDoctor-cli.exe`（控制台）与 [dist\PrinterShareDoctor-1.1.0.zip](dist/PrinterShareDoctor-1.1.0.zip)（两个可执行文件、README、逆向与融合说明及截图）。构建脚本运行 CLI 版的 `--self-test`，全部通过后生成压缩包。需要 .NET Framework 4.x 与 Windows 10/11 自带的 Windows PowerShell（用于打印机、SMB、防火墙与网络 cmdlet）。

## 项目结构

```text
printer-share-doctor/
├─ src/
│  ├─ Program.cs            入口、命令行解析、UAC 重启与控制台
│  ├─ MainForm.cs           主窗口、仪表盘、异步诊断/修复与总览
│  ├─ MainFormPages.cs      打印机与共享、故障代码、修复记录、使用说明
│  ├─ UiKit.cs              配色、圆角卡片、按钮与表格样式
│  ├─ Engine.cs             诊断与修复编排（最多 3 轮补充修复）
│  ├─ Checks.cs             服务、网络位置、防火墙规则检查
│  ├─ ChecksPrint.cs        共享、RPC/驱动策略、队列、打印机与事件检查
│  ├─ Advanced.cs           RPC 端点/端口规则、默认打印机、旧版兼容检查与受控规则工具
│  ├─ Printers.cs           打印机查询、共享、默认、清队列与连接
│  ├─ PrinterListView.cs    自绘打印机列表控件
│  ├─ BackupManager.cs      快照清单、备份与回滚
│  ├─ Catalog.cs            错误代码知识库
│  ├─ ReportBuilder.cs      HTML / JSON 报告
│  ├─ Infra.cs              PowerShell 桥、服务、注册表、日志、权限
│  ├─ Models.cs             数据模型与选项
│  ├─ SelfTests.cs          内置自检
│  └─ app.manifest          应用清单（DPI、长路径、通用控件）
├─ analysis/              逆向说明与自编辅助脚本（第三方样本、完整 IL 与批处理原文不随公开仓库分发）
├─ assets/                 图标与界面截图
├─ REVERSE_ENGINEERING.md  旧工具逆向结论、真假修复对照与安全边界
├─ build.ps1
├─ README.md
└─ dist/                   构建产物
```

## 与旧工具的关系

详细证据见 [REVERSE_ENGINEERING.md](REVERSE_ENGINEERING.md)。简要结论：

- 旧版“打印机共享错误修复工具”的真实动作是逐按钮调用 `reg add`、`netsh`、`sc`/`net` 命令，未校验退出码；其 0x709 写死默认打印机名，不能通用修复。其真实的 RPC 隐私值切换、共享/发现防火墙规则启用、Spooler 启停已由本工具原有检查与回滚体系覆盖。
- 旧版“Windows共享打印机报错修复工具”虽列出 12 个模块，但 `RunRepair` 实际只备份部分注册表、配置/启动 Spooler、写 RPC/Point-and-Print 值并启用共享规则，随后把列表行标成“已修复”。它没有真正清理队列、修复打印处理器/驱动、修复权限等。本工具只吸收其真实存在且可控的项目，并以真实复检决定成功与否。
- 旧批处理关闭防火墙、启用/清空 Guest、放宽 LM/NTLM/匿名与 SMB 签名、强制启用 SMB1、修改所有网络配置为专用等，会大幅削弱防护且互相矛盾，不纳入自动修复。
- 旧工具的内嵌 HTTP 上传服务、固定默认打印机名、不校验结果即报成功均未移植。

## 设计说明

- **PowerShell 桥**：脚本通过 -EncodedCommand 执行，结果以带随机 nonce 的帧协议回传：每条数据行前有行标记，正常结束后输出结束标记；仅解码帧内的逐字段 Base64 数据，避免中文、竖线、空字段和代码页问题。Write-Warning、Write-Host、普通输出等帧外噪声会被忽略并去重记录为 INFO 日志，不再误判为 Base64 错误；真正缺失结束标记、超时、非零退出或帧字段损坏会给出明确的中文错误。
- **修复编排**：每轮修复前先诊断，只处理“当前异常 + 可自动修复 + 对应选项已开启”的项目；修复后再检查并最多补充两轮，以覆盖前置条件（如内置共享规则就绪后才评估 RPC 端口规则）。
- **进程与权限**：修复需要管理员令牌；图形界面只读模式不执行任何系统修改。注册表仅写入工具明确列出的 DWORD 值，并在写入前记录原始值。
- **受控防火墙规则**：只创建独立命名的两条 RPC 规则；发现同名规则时校验方向、动作、配置、协议、端口、来源与程序，配置不符不覆盖；全部纳入快照。

## 验证情况

- 21 项内置自检覆盖：检查项注册（≥23）与唯一性、错误代码目录与关联（含 0x40 语义/原因/步骤）、代码归一化、共享名与 UNC 校验、HTML/JSON 转义、PowerShell 中文/竖线/空字段及噪声协议、脚本异常/退出/损坏帧、快照清单与真实防火墙规则备份记录、报告、新选项默认/标签/门控、托管规则安全约束（动态端口仅 spoolsv、135/动态仅 LocalSubnet、配置正确但禁用时不误报配置不符）、默认打印机安全候选、HKCU/HKLM 路径解析与回滚备份计数。
- 构建脚本运行全部自检通过（21/21），产出 GUI/CLI 两个可执行文件与发布包。
- 在当前 Windows 环境以普通权限完成只读诊断：23 项全部执行，成功导出 HTML 与 JSON 报告；结果依机器状态而异。另用构建产物直接核对系统内置规则与不存在规则的只读防火墙查询。
- 图形界面包含 8 个选项、23 项结果与新增错误码路线；截图为基础界面图，新增选项以实际运行界面、README 与 `--help` 为准。

## 已知边界

- 0x00000040 没有万能注册表修复。主机名解析、账号口令、失效连接、SMB 协商、第三方安全软件/路由器隔离、损坏驱动或系统文件需按诊断与实际错误日志进一步定位。
- RPC 端口规则只覆盖默认动态端口范围，并仅在活动专用网络、内置共享规则就绪时创建；自定义 RPC 端口、域策略/组策略覆盖、IPv6-only 或跨子网场景需管理员按实际网络设计配置。开放入站端口前应确认服务器只位于受信任本地子网。
- 工具不自动关闭防火墙、不启用 SMB1、不启用/清空 Guest 账号、不关闭 SMB 签名或降低 NTLM 限制，也不修改未知第三方打印机驱动或其安全策略。
- 打印机离线、缺纸、卡纸、耗材不足、硬件故障与厂商驱动兼容需现场或厂商处理；账号权限、DNS 与路由器客户端隔离由管理员处理。
- 未签名的构建产物可能触发下载来源/企业应用控制提示；自行部署需按组织规则签名或放行。
- 共享打印机服务器与客户端是两台电脑时，需在两端分别诊断和修复。
- 本次自动化验证包含自检、只读系统探测与报告导出，未在测试机上实际执行需管理员权限的系统修改；正式修复前建议保留快照，在目标机以管理员运行并在必要时人工复核。
- 若本机存在 GPU/游戏加速覆盖层（如 GPP64/GamePP）或远程桌面渲染冲突，图形界面可能异常；工具会在执行后台系统操作时自动临时最小化以降低风险，必要时直接使用命令行版。
