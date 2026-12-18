using System;
using System.Collections.Generic;

namespace PrinterShareDoctor
{
    public static class AppInfo
    {
        public const string Name = "PrinterShareDoctor";
        public const string DisplayName = "打印共享医生";
        public const string Version = "1.1.0";
    }

    public enum CheckState
    {
        Ok,
        Info,
        Warning,
        Error,
        Unknown,
        Skipped
    }

    public enum FixOption
    {
        None,
        CompatRpc,
        SwitchToPrivate,
        AllowGuest,
        ClearQueue,
        AllowDriverInstall,
        FixRpcPorts,
        FixDefaultPrinter,
        LegacyCompat
    }

    public class DiagnosticResult
    {
        public string Id;
        public string Category;
        public string Title;
        public CheckState State;
        public string Summary;
        public string Advice;
        public bool AutoFixable;
        public FixOption Option;
        public string Evidence;

        public bool IsProblem
        {
            get { return State == CheckState.Warning || State == CheckState.Error; }
        }

        public DiagnosticResult Clone()
        {
            DiagnosticResult copy = new DiagnosticResult();
            copy.Id = Id;
            copy.Category = Category;
            copy.Title = Title;
            copy.State = State;
            copy.Summary = Summary;
            copy.Advice = Advice;
            copy.AutoFixable = AutoFixable;
            copy.Option = Option;
            copy.Evidence = Evidence;
            return copy;
        }
    }

    public class FixOptions
    {
        public bool CompatRpc = true;
        public bool SwitchToPrivate = true;
        public bool AllowGuest = false;
        public bool ClearQueue = false;
        public bool AllowDriverInstall = false;
        public bool AllowRpcPorts = true;
        public bool FixDefaultPrinter = true;
        public bool LegacyCompat = false;

        public bool IsEnabled(FixOption option)
        {
            switch (option)
            {
                case FixOption.CompatRpc: return CompatRpc;
                case FixOption.SwitchToPrivate: return SwitchToPrivate;
                case FixOption.AllowGuest: return AllowGuest;
                case FixOption.ClearQueue: return ClearQueue;
                case FixOption.AllowDriverInstall: return AllowDriverInstall;
                case FixOption.FixRpcPorts: return AllowRpcPorts;
                case FixOption.FixDefaultPrinter: return FixDefaultPrinter;
                case FixOption.LegacyCompat: return LegacyCompat;
                default: return true;
            }
        }

        public string Describe()
        {
            return "RPC兼容=" + (CompatRpc ? "开" : "关")
                + "; 切换专用网络=" + (SwitchToPrivate ? "开" : "关")
                + "; 来宾访问=" + (AllowGuest ? "开" : "关")
                + "; 清空队列=" + (ClearQueue ? "开" : "关")
                + "; 驱动安装策略=" + (AllowDriverInstall ? "开" : "关")
                + "; RPC端口规则=" + (AllowRpcPorts ? "开" : "关")
                + "; 自动选择默认打印机=" + (FixDefaultPrinter ? "开" : "关")
                + "; 旧版兼容=" + (LegacyCompat ? "开" : "关");
        }

        public static string OptionLabel(FixOption option)
        {
            switch (option)
            {
                case FixOption.CompatRpc: return "RPC 兼容模式";
                case FixOption.SwitchToPrivate: return "切换为专用网络";
                case FixOption.AllowGuest: return "允许来宾访问";
                case FixOption.ClearQueue: return "清空打印队列";
                case FixOption.AllowDriverInstall: return "允许安装打印驱动";
                case FixOption.FixRpcPorts: return "添加专用网络 RPC 端口规则";
                case FixOption.FixDefaultPrinter: return "自动选择默认打印机";
                case FixOption.LegacyCompat: return "旧版兼容（降低安全限制）";
                default: return "";
            }
        }
    }

    public class FixOutcome
    {
        public bool Changed;
        public bool Skipped;
        public string Message;

        public static FixOutcome ChangedNow(string message)
        {
            FixOutcome o = new FixOutcome();
            o.Changed = true;
            o.Message = message;
            return o;
        }

        public static FixOutcome NoChange(string message)
        {
            FixOutcome o = new FixOutcome();
            o.Message = message;
            return o;
        }

        public static FixOutcome Skip(string message)
        {
            FixOutcome o = new FixOutcome();
            o.Skipped = true;
            o.Message = message;
            return o;
        }
    }

    public class FixItemResult
    {
        public string Id;
        public string Title;
        public CheckState Before;
        public CheckState After;
        public bool Attempted;
        public bool Changed;
        public bool Skipped;
        public bool Success;
        public string Message;
    }

    public class FixReport
    {
        public List<FixItemResult> Items = new List<FixItemResult>();
        public List<DiagnosticResult> Before = new List<DiagnosticResult>();
        public List<DiagnosticResult> After = new List<DiagnosticResult>();
        public FixOptions Options = new FixOptions();
        public string SnapshotDir;
        public bool Admin;

        public int ChangedCount
        {
            get
            {
                int n = 0;
                foreach (FixItemResult i in Items) if (i.Changed) n++;
                return n;
            }
        }

        public int RemainingProblems
        {
            get
            {
                int n = 0;
                foreach (DiagnosticResult d in After) if (d.IsProblem) n++;
                return n;
            }
        }
    }

    public class ServiceInfo
    {
        public string Name;
        public bool Installed;
        public int StartType;
        public string Status;
        public bool Running;
    }

    public class NetworkProfileInfo
    {
        public string Name;
        public int InterfaceIndex;
        public string Alias;
        public string Connectivity;
        public string Category;
        public bool VirtualLike;
        public bool Active;
    }

    public class PrinterInfo
    {
        public string Name;
        public string ShareName;
        public string PortName;
        public string DriverName;
        public string Status;
        public int JobCount;
        public bool Shared;
        public bool IsDefault;
    }

    public class ErrorCodeInfo
    {
        public string Code;
        public string Title;
        public string Meaning;
        public string[] Causes;
        public string[] Steps;
        public string[] RelatedChecks;

        public override string ToString()
        {
            return Code + "  " + Title;
        }
    }

    public class CheckProgress
    {
        public int Index;
        public int Total;
        public string Title;
    }
}
