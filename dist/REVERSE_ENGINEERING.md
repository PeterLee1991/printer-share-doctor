# 旧打印机共享修复工具逆向与融合说明

本文记录 PrinterShareDoctor 1.1.0 对工作区内三个旧修复样本的静态分析结论、实际吸收范围及未移植项目。分析目的仅为理解旧工具真正修改了什么、哪些能力可以纳入可备份/可回滚/可复检的实现；golden rule：**旧界面的模块名称、日志与“已修复”文案不是成功证据**。

## 1. 证据与范围

| 证据 | 位置 | 说明 |
| --- | --- | --- |
| 旧工具 A 样本 | 本地 `analysis/samples/legacy_a_PrinterSharingConfig.exe`（未分发） | 244,224 字节；SHA-256 `6D0BE1FE5E23783620BFE05097E5801721F4298C090E022911D6BBB87C2B3096` |
| 旧工具 B 样本 | 本地 `analysis/samples/legacy_b_PrintRepairTool.exe`（未分发） | 418,816 字节；SHA-256 `E57326A0C145249AFF4DB814E73B85584D2EECB80B251C31C750994BEEEDCA02` |
| A 的标注 IL | 本地 `analysis/il/legacy_a_PrinterSharingConfig.annotated.il`（未分发） | 按钮点击、`ExecuteCommand`、命令行文本与调用顺序 |
| B 的标注 IL | 本地 `analysis/il/legacy_b_PrintRepairTool.annotated.il`（未分发） | `RunRepair`、注册表备份、服务与共享方法 |
| 批处理文本 | 本地 `analysis/legacy_bat_utf8.txt`（未分发） | 用户提供的旧批处理转 UTF-8 后的文本，20,050 字节；SHA-256 `7B330A557D3066F7BD3C2C6EB217FE05F2AF2DDD08F4FB41E6B3A8AB42D295CA` |

分析以字节码/脚本中的实际调用与参数为准，不执行旧 EXE 或批处理。以下行号均指仓库 `analysis` 中的文本证据。哈希、大小用于区分本次分析对象，不是对文件来源或安全性的认证。

> **公开仓库说明**：为便于发布与避免再分发未获授权的第三方程序，公开仓库只包含本报告、分析方法和自编辅助脚本。旧工具 EXE、完整 IL/资源、旧批处理原文保存在本地取证目录，不随仓库或发布包分发。下文 `analysis/...` 为本地取证路径，读者可用相同样本按 [analysis/README.md](analysis/README.md) 的方法复现。

## 2. 旧工具 A：真实行为

类型名 `PrinterSharingConfig.MainForm`。按钮调用 `ExecuteCommand(string)`；该函数在标注 IL 第 505–590 行，多个按钮调用点从约第 241 行开始。实际是拼接 `cmd /c` 风格的 `reg`、`netsh`、`sc`/`net` 命令，未以退出码决定状态或回滚。

| 界面能力 | 实际写入/操作 | 融合判断 |
| --- | --- | --- |
| 修复 0x11B | `reg add HKLM\SYSTEM\CurrentControlSet\Control\Print /v RpcAuthnLevelPrivacyEnabled /d 0 /f` | 值有效但无备份/回滚/复检；已由 `rpc_compat` 以受控选项与快照覆盖 |
| 修复 0x709 | 把 `HKCU\...\Windows NT\CurrentVersion\Windows` 的 `Device` 写为写死的占位打印机名 | 不能对应用户实际设备；不移植。改为有候选校验、备份真实 `Device` 值的新 `default_printer` |
| 修复 0x00BCD | `netsh advfirewall firewall set rule group="文件和打印机共享" new enable=yes`，对网络发现做同样操作，然后 `net stop/start spooler` | 对所有适用配置批量启用，范围过宽；已由 `firewall_rules` 限定活动专用配置并复检 |
| 开关所有防火墙 | `netsh advfirewall set allprofiles state on/off` | 关闭防火墙不可接受为自动修复；不移植。工具只管理两条独立受限 RPC 规则 |
| 启用/禁用打印服务 | `sc config spooler start=auto` 与 `net start/stop spooler`，或设为 disabled | 已有 `spooler` 的启动类型/状态检查、备份、恢复与复检，无需照搬无校验命令 |
| 启用 Guest | `net user guest /active:yes` | 扩大账号攻击面，不移植；现有“允许来宾访问”只控制显式勾选的网络来宾注册表策略，不启用系统 Guest、不清空密码 |
| 单独启用共享/发现规则 | `netsh ... set rule group=... new enable=yes` | 无回滚与网络范围控制；保留现有专用网络门控并纳入新托管规则备份 |

结论：A 是命令拼接薄封装，没有独立诊断、结果复检或事务概念；其中真正有价值的最小修改已由新版原有能力覆盖，0x709 的硬编码修复不可用。

## 3. 旧工具 B：模块列表与真实实现不一致

界面列出约 12 个模块（Spooler、RPC 加固、默认打印机 709、驱动/连接、Point and Print、RPC 端口、访问权限、打印处理器、找不到打印机、队列、SMB 组件、防火墙），但 `RunRepair(bool)` 仅位于标注 IL 第 1735–1985 行。它检查 Spooler、默认打印机、解析主机与共享主机后，执行固定步骤，并把表格各行的状态/日志设成“已修复”或“已检测”；没有按行调用对应的专项修复。

### 3.1 `RunRepair` 真正执行的内容

1. 调用 `BackupRegistry()`（IL 第 2033 行起）：`reg export` 备份 `HKLM\SYSTEM\CurrentControlSet\Control\Print` 与 `HKLM\Software\Policies\Microsoft\Windows NT\Printers\PointAndPrint`。备份范围是注册表子树，未形成覆盖后续每类修改的细粒度回滚。
2. 配置并启动 Spooler：`sc config Spooler start= auto`（参数拼接形式）及 `sc start Spooler`。
3. 写 `Control\Print\RpcAuthnLevelPrivacyEnabled=0`。
4. 写 Point-and-Print（`PointAndPrint` 策略键）的 `NoWarningNoElevationOnInstall=1`、`UpdatePromptSettings=2`、`RestrictDriverInstallationToAdministrators=0`。
5. `netsh advfirewall firewall set rule group="文件和打印机共享" new enable=Yes`。
6. 不因每个子步骤的退出码分别复检或回滚；随后把模块列表统一标为已修复。

其他方法：`RestartSpooler()` 约在第 1988 行，`BackupRegistry()` 在第 2033 行，`ShareSelectedPrinter()` 在第 2164 行。后者调用 `Set-Printer -Name ... -Shared $true -ShareName ...` 并启用共享防火墙规则；没有配置 `print$` 驱动共享或 ACL。旧版还包含与修复无关的内嵌 HTTP 文件上传服务（端口 5000，无鉴权），未移植；其绑定范围未作为本次修复能力验证。

### 3.2 为什么不能照搬“12 个模块”

- 队列：`RunRepair` 未真正调用队列清理；新版已有备份、停服务、删队列文件、恢复服务及文件级回滚。
- 打印处理器/驱动/访问权限：旧版展示与最终“已修复”状态，不等于完成修复；新版只对真实可验证的 `print$`、ACL、RPC 策略、Spooler 等实施更改。驱动包与账号权限不伪造修复。
- 默认打印机：旧版只是检测/提示，真正自动写入见 A 的硬编码；新版只替换异常默认，选择健康本地物理打印机，并备份 HKCU `Device`。
- RPC 端口：旧版的“RPC 端口”模块未在 `RunRepair` 中实际创建防火墙规则；新版新增两条范围受控的规则与回滚。

## 4. 批处理：确实执行，但大量高影响修改不宜自动照搬

旧 WqlSoft 风格批处理的文本证据为本地解码后的 `analysis/legacy_bat_utf8.txt`（第三方原文，未分发）。它比 B 的实际动作多，但混合了相互冲突和降低系统安全基线的修改，例如：

- 第 65–66 行：`net user guest /active:yes` 并尝试清空 Guest 密码；还有宽松匿名/LM/NTLM 相关写入（如第 72–73 行 `LimitBlankPasswordUse=0`）。
- 第 105 行起：写 `RpcUseNamedPipeProtocol=1` 等旧 RPC 策略；部分策略与其他段落冲突。
- 第 131–141 行：把 Standard/Public/Domain 三个防火墙配置的 `EnableFirewall` 写成 0，同时批量放行旧规则/服务。
- 第 206 行：关闭网络共享向导；第 247、273 行：用 DISM 启用 `SMB1Protocol`。其他段落还包括关闭 SMB 签名、延用 NTLM、将全部 NetworkList 配置改为专用、启动已淘汰的 Browser/NetBT 等。

这些改动不等于“共享修复必需”，会显著扩大攻击面，且失败后的系统状态难以预测。新版不照搬，不修改未列明的服务、网络配置、安全协议或组策略。

## 5. 1.1.0 的实际融合与新增

| 旧样本出现的能力 | 1.1.0 的落地方式 | 默认行为 |
| --- | --- | --- |
| A/B 的 RPC 隐私值 | 原有 `rpc_compat`，快照原始值并复检 | 开，可用 `--no-rpc-compat` 关闭 |
| A 的防火墙组规则 | 原有 `firewall_rules`，只处理活动专用网络适用的原有规则 | 随“网络切为专用”与修复流程执行 |
| B 的 RPC Named Pipes 策略 | 新增 `legacy_rpc`：`RpcUseNamedPipeProtocol=1`、`RpcProtocols=7`，已有 `ForceKerberosForRpc` 非 0 时写 0；登记备份并重启 Spooler | **关**；仅 `--legacy-compat` 或勾选旧版兼容 |
| B 的 Point-and-Print 提示策略 | 新增 `legacy_point_print`：`NoWarningNoElevationOnInstall=1`、`UpdatePromptSettings=2`；登记备份并重启 Spooler | **关**；同上 |
| B 允许驱动安装 | 原有 `point_print_policy` 单独控制 `RestrictDriverInstallationToAdministrators=0`；与新兼容项互不代替 | 关；`--allow-driver-install` |
| A 写死默认打印机 | 新增 `default_printer`：当前默认缺失/异常时从健康本地物理打印机选择；快照记录 HKCU `Device`，通过系统 API 设置并复检 | 开，可用 `--no-fix-default-printer` 关闭；不覆盖健康默认 |
| B 列出的 RPC 动态端口 | 新增 `rpc_ports`：只对活动专用网络且内置共享规则就绪时，创建/启用 135 与 49152–65535 两条规则；后者程序限定 spoolsv.exe；两者 RemoteAddress=LocalSubnet；记录创建或原启用状态供回滚 | 开，可用 `--no-rpc-ports` 关闭 |
| A 的 Guest 账号/清密码、关闭防火墙；批处理的 SMB1/签名/NTLM/匿名 | 未移植，也不以其他名称伪装实现 | 不提供自动降级开关 |
| A/B 不校验结果即标示成功 | 每项修复后重新诊断；快照保存修改前状态；失败会进入结果/错误而非虚标 | 始终启用真实复检 |

另新增 `rpc_endpoints` 只读核心探测：检查 RpcEptMapper、DcomLaunch 和本机 TCP 135 监听。两个服务处于非自动/未运行且非缺失时，可备份并恢复为自动启动；服务缺失或 135 未监听属于系统组件/配置问题，不伪造修复。该项与 `rpc_ports`、默认打印机、旧版兼容等使总检查数从 18 增至 23；其中 20 项具备自动修复逻辑。

旧版兼容没有自动打开“允许驱动安装”；它没有移植 Guest 账号启用、清密码、关闭防火墙、启用 SMB1 或任何 LM/NTLM 降级。New-NetFirewallRule 使用独立的 `PrinterShareDoctor-PrintRpc-*` 名称，避免持有接口/本地化组名差异，也避免改动其他防火墙规则。

## 6. 0x00000040 专项路线及证据等级

- **代码事实（已确认）**：0x40 即十进制 64，Win32 名称 ERROR_NETNAME_DELETED。新版目录补充含义、五类原因、四步路线并关联服务、端点、端口、队列、策略与旧版兼容项。
- **厂商文档（已核对）**：Microsoft Learn《Windows 11 RPC connection updates for print》说明 Win11 22H2+ 打印 RPC 默认使用 RPC over TCP、默认禁 RPC over Named Pipes，需 TCP 135 与服务器动态端口范围可达；可通过 RPC 策略控制 Named Pipes/TCP/指定端口。Named Pipes 不是推荐默认修复，且部分场景还涉及 RPC 认证隐私与 SMB 来宾策略。
- **工具有限保证**：`rpc_ports` 面向默认动态端口段 49152–65535 和受信任本地子网；自定义端口范围、跨子网、IPv6-only、组策略覆盖或第三方防火墙阻断不保证自动解决。`rpc_endpoints` 与 `rpc_ports` 是实际探测/受控修改，但共享服务、DNS、凭据、驱动损坏等其他 0x40 病因仍需人工定位。
- **未声称已完成的事项**：本次未在真实故障双机环境验证“修复后 0x40 消失”。已完成的是源码、静态协议验证、21 项自检、只读系统检查与报告；管理员级系统修改需在目标机运行后以复检和实际重连结果为准。

参考文档：<https://learn.microsoft.com/en-us/troubleshoot/windows-client/printing/windows-11-rpc-connection-updates-for-print>