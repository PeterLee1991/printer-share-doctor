using System;
using System.Collections.Generic;
using System.Text;

namespace PrinterShareDoctor
{
    public static class Catalog
    {
        private static readonly List<ErrorCodeInfo> codes = BuildCodes();

        public static List<ErrorCodeInfo> Codes { get { return codes; } }

        private static ErrorCodeInfo Item(string code, string title, string meaning, string[] causes, string[] steps, string[] related)
        {
            ErrorCodeInfo info = new ErrorCodeInfo();
            info.Code = code;
            info.Title = title;
            info.Meaning = meaning;
            info.Causes = causes;
            info.Steps = steps;
            info.RelatedChecks = related;
            return info;
        }

        private static List<ErrorCodeInfo> BuildCodes()
        {
            List<ErrorCodeInfo> list = new List<ErrorCodeInfo>();
            list.Add(Item("0x0000011B", "无法连接到共享打印机（RPC 认证不兼容）",
                "连接共享打印机时提示“Windows 无法连接到打印机”，常见于安装安全更新后的 Windows 10/11 混合环境。",
                new string[] {
                    "打印 RPC 的认证隐私级别要求不一致（RpcAuthnLevelPrivacyEnabled 常见为 1，而旧客户端/服务端不兼容）。",
                    "只有一端修改了 RPC 兼容设置，另一端仍为默认值。",
                    "Print Spooler 或 RPCSS 服务未正常运行。",
                    "防火墙拦截了共享打印机所需的 RPC 或 SMB 通信。"
                },
                new string[] {
                    "在共享打印机的服务器上运行本工具，启用 RPC 兼容模式并修复服务。",
                    "在出现错误的客户端上再次运行本工具并执行同样的修复。",
                    "重启两端的 Print Spooler 或直接重启电脑，然后重新添加 \\\\服务器\\共享名。",
                    "安装两端最新的 Windows 累积更新；仍失败时在服务器与客户端核对 RPC 认证策略是否被组策略覆盖。"
                },
                new string[] { "rpc_compat", "spooler", "rpc_service", "firewall_rules" }));
            list.Add(Item("0x00000709", "无法设置默认打印机或无法连接共享打印机",
                "常出现在连接/切换默认打印机时；与 RPC 认证、后台处理程序或损坏的打印机连接有关。",
                new string[] {
                    "RPC 认证级别兼容性问题（与 0x0000011B 同源）。",
                    "原默认打印机连接已失效，或存在重复/残留的网络打印机连接。",
                    "Print Spooler 未运行或队列卡死。",
                    "当前网络为公用网络，或共享/发现防火墙规则未启用。"
                },
                new string[] {
                    "执行 RPC 兼容模式修复并重启 Print Spooler。",
                    "启用专用网络与共享防火墙规则，确认能访问 \\\\服务器\\共享名。",
                    "在“设备和打印机”中移除失效的旧连接，再重新连接目标打印机。",
                    "在“打印机与共享”页将目标打印机设为默认。"
                },
                new string[] { "rpc_compat", "spooler", "queue", "network_profile", "firewall_rules" }));
            list.Add(Item("0x00000BC4", "找不到打印机或无法连接共享打印机（驱动受限）",
                "Windows 11/10 连接共享打印机时可能报此错误，常见于驱动自动下载失败、Point and Print 限制或 print$ 共享不可用。",
                new string[] {
                    "Point and Print 的 RestrictDriverInstallationToAdministrators 策略限制了驱动安装。",
                    "print$ 打印驱动共享缺失，或共享权限/路径不正确。",
                    "客户端没有匹配架构（x64/x86/ARM64）的打印机驱动。",
                    "Print Spooler、网络发现或共享防火墙规则未就绪。"
                },
                new string[] {
                    "执行一次共享修复（print$ 共享与读取权限、Print Spooler、共享防火墙规则）。",
                    "如客户端为普通用户且需要自动安装驱动，启用“允许安装打印驱动”选项后修复。",
                    "确认打印服务器上与客户端 CPU 架构匹配的驱动已安装。",
                    "重新连接打印机；仍失败时从厂商官网安装对应型号的完整驱动包。"
                },
                new string[] { "point_print_policy", "print_share", "print_share_acl", "spooler", "firewall_rules" }));
            list.Add(Item("0x000007D1", "打印驱动未安装或打印处理器不可用",
                "连接共享打印机时提示驱动未安装，或打印时提示打印处理器不可用。",
                new string[] {
                    "非管理员客户端无法从 print$ 下载并安装驱动。",
                    "print$ 共享权限不足或打印驱动共享缺失。",
                    "打印驱动包损坏、与系统架构不匹配或残留旧驱动。",
                    "Print Spooler 异常或队列文件损坏。"
                },
                new string[] {
                    "检查 print$ 共享及其 Everyone/Authenticated Users 读取权限。",
                    "需要普通用户自动安装驱动时，启用“允许安装打印驱动”并修复。",
                    "清空卡住的队列，重启打印服务。",
                    "在服务器与客户端安装同架构的厂商驱动，删除损坏的旧驱动包后重新连接。"
                },
                new string[] { "point_print_policy", "print_share", "print_share_acl", "spooler", "queue" }));
            list.Add(Item("0x0000007E", "后台处理程序崩溃或打印驱动异常",
                "打印时提示后台处理程序停止工作，或系统日志出现 spoolsv.exe 崩溃。",
                new string[] {
                    "第三方打印机驱动与当前 Windows 版本不兼容。",
                    "损坏或卡住的打印作业导致 Print Spooler 崩溃。",
                    "打印后台目录权限或磁盘空间异常。",
                    "系统组件损坏或恶意/冲突的打印处理器。"
                },
                new string[] {
                    "清空打印队列（工具会先备份队列文件），并重启 Print Spooler。",
                    "更新或卸载最近安装的打印机驱动，改用厂商最新驱动。",
                    "检查事件日志中 faulting module，定位故障驱动并移除。",
                    "运行系统文件检查（sfc /scannow）修复系统组件。"
                },
                new string[] { "spooler", "queue", "spool_folder", "printer_status" }));
            list.Add(Item("0x00000005", "拒绝访问（凭据或共享权限）",
                "连接共享打印机、下载驱动或打印时提示拒绝访问。",
                new string[] {
                    "客户端当前 Windows 账号在打印服务器上没有访问权限，或两端账号/密码不一致。",
                    "打印服务器禁用了来宾访问，而客户端尝试匿名连接。",
                    "print$ 驱动共享没有读取权限。",
                    "保存的网络凭据已过期或错误。"
                },
                new string[] {
                    "在客户端与服务器使用相同的账号和密码，或通过“Windows 凭据管理器”添加服务器凭据。",
                    "核对打印机的共享权限与服务器上的安全策略。",
                    "修复 print$ 共享权限与服务状态。",
                    "仅在无密码的受控局域网且确认需要时，启用“允许来宾访问”并重新连接。"
                },
                new string[] { "guest_auth", "server_service", "workstation_service", "print_share_acl", "print_share" }));
            list.Add(Item("0x00000040", "网络名不再可用",
                "错误码 0x00000040（十进制 64，ERROR_NETNAME_DELETED）：访问 \\\\服务器\\打印机 或提交打印任务时提示“网络名不再可用”。可能是 SMB 会话被断开，也可能是 Win11 22H2+ 打印 RPC 改用 TCP 后端口/协议不匹配；不等于打印机硬件损坏。",
                new string[] {
                    "打印服务器的 Server 服务（LanmanServer）未运行，或客户端的 Workstation 服务未运行。",
                    "网络断开、IP 地址变化、服务器名称无法解析，或旧网络连接/凭据已失效。",
                    "Win11 22H2+ 默认用 RPC over TCP 且禁用 Named Pipes；服务器未监听 TCP 135、动态端口 49152–65535 被防火墙拦截，或两端 RPC/Point and Print 策略不兼容。",
                    "网络位置为公用、文件共享规则未启用、第三方安全软件或路由器隔离。",
                    "队列作业卡住或 Server/Workstation/RPC 依赖服务异常；驱动或系统组件损坏也可能使连接中断。"
                },
                new string[] {
                    "先诊断并修复 Server、Workstation、RPCSS/RpcEptMapper/DCOM 与 Spooler，确认主机 A 记录可解析、TCP 445 可连接。",
                    "两端都更新到一致的修复版本；优先保留现代 RPC over TCP。仅在受信任的专用网络，允许本工具添加 TCP 135 与仅限 spoolsv.exe 的动态端口规则（仅 LocalSubnet），并在服务器防火墙核实对应端口可达。",
                    "现代设置仍失败且旧打印服务器/旧驱动明确要求时，才勾选“旧版兼容”，在两端按需应用 RPC Named Pipes 或 Point and Print 提示策略，并重启 Print Spooler；不要关闭整个防火墙或启用 SMB1。",
                    "用 \\\\服务器IP\\共享名 交叉验证是否名称解析问题；删除失效连接后重连。仍失败时查看 PrintService/Admin 事件，运行 SFC/DISM，更新或重装厂商驱动，并检查交换机/路由器是否开启 AP 隔离或安全软件是否拦截。"
                },
                new string[] { "server_service", "workstation_service", "rpc_service", "rpc_endpoints", "network_profile", "firewall_rules", "rpc_ports", "spooler", "queue", "legacy_rpc", "legacy_point_print", "discovery_services" }));
            list.Add(Item("0x000006D9", "无法共享打印机（依赖服务或防火墙问题）",
                "尝试启用打印机共享时失败，或共享后客户端无法连接，常见于后台处理程序依赖服务或防火墙异常。",
                new string[] {
                    "Print Spooler 依赖的 RPCSS/HTTP 服务异常，或该服务被禁用。",
                    "Windows 防火墙服务（MpsSvc）或基础筛选引擎（BFE）未运行。",
                    "文件和打印机共享防火墙规则未启用。",
                    "Server 服务未运行或网络为公用。"
                },
                new string[] {
                    "启动 RPCSS、BFE、MpsSvc 与 Print Spooler，并设置为自动启动。",
                    "将活动网络设为专用，启用文件与打印机共享和网络发现入站规则。",
                    "确认 Server 服务正在运行，然后重新共享打印机。",
                    "重启打印服务后再次尝试共享。"
                },
                new string[] { "spooler", "rpc_service", "firewall_service", "firewall_rules", "server_service", "network_profile" }));
            return list;
        }

        public static string NormalizeCode(string input)
        {
            if (input == null) return "";
            string s = input.Trim().ToLowerInvariant();
            if (s.StartsWith("0x")) s = s.Substring(2);
            s = s.Replace(" ", "").Replace("h", "");
            if (s.Length == 0 || s.Length > 8) return "";
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f');
                if (!hex) return "";
            }
            return "0x" + s.PadLeft(8, '0').ToUpperInvariant();
        }

        public static ErrorCodeInfo Find(string input)
        {
            string normalized = NormalizeCode(input);
            if (normalized.Length == 0) return null;
            foreach (ErrorCodeInfo info in codes) if (info.Code == normalized) return info;
            return null;
        }
    }
}
