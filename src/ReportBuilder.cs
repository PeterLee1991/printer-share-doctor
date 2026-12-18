using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PrinterShareDoctor
{
    public static class ReportBuilder
    {
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        public static void SaveJson(string path, List<DiagnosticResult> results, FixOptions options)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"schema\": \"printer-share-doctor/report/v1\",");
            sb.AppendLine("  \"generatedAt\": \"" + TextUtil.JsonEscape(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")) + "\",");
            sb.AppendLine("  \"machine\": { \"name\": \"" + TextUtil.JsonEscape(Environment.MachineName) + "\", \"os\": \"" + TextUtil.JsonEscape(Environment.OSVersion.VersionString) + "\" },");
            sb.AppendLine("  \"administrator\": " + (Admin.IsAdmin() ? "true" : "false") + ",");
        sb.AppendLine("  \"options\": { \"compatRpc\": " + Bool(options.CompatRpc) + ", \"switchToPrivate\": " + Bool(options.SwitchToPrivate) + ", \"allowGuest\": " + Bool(options.AllowGuest) + ", \"clearQueue\": " + Bool(options.ClearQueue) + ", \"allowDriverInstall\": " + Bool(options.AllowDriverInstall) + ", \"allowRpcPorts\": " + Bool(options.AllowRpcPorts) + ", \"fixDefaultPrinter\": " + Bool(options.FixDefaultPrinter) + ", \"legacyCompat\": " + Bool(options.LegacyCompat) + " },");
            sb.AppendLine("  \"summary\": " + SummaryJson(results, options) + ",");
            sb.AppendLine("  \"checks\": [");
            for (int i = 0; i < results.Count; i++)
            {
                DiagnosticResult d = results[i];
                sb.Append("    { ");
                sb.Append("\"id\": \"" + TextUtil.JsonEscape(d.Id) + "\", ");
                sb.Append("\"category\": \"" + TextUtil.JsonEscape(d.Category) + "\", ");
                sb.Append("\"title\": \"" + TextUtil.JsonEscape(d.Title) + "\", ");
                sb.Append("\"state\": \"" + d.State + "\", ");
                sb.Append("\"stateLabel\": \"" + TextUtil.JsonEscape(TextUtil.StateLabel(d.State)) + "\", ");
                sb.Append("\"summary\": \"" + TextUtil.JsonEscape(d.Summary) + "\", ");
                sb.Append("\"advice\": \"" + TextUtil.JsonEscape(d.Advice) + "\", ");
                sb.Append("\"autoFixable\": " + Bool(d.AutoFixable) + ", ");
                sb.Append("\"fixableNow\": " + Bool(d.IsProblem && d.AutoFixable && options.IsEnabled(d.Option)) + ", ");
                sb.Append("\"option\": \"" + d.Option + "\"");
                sb.Append(" }");
                if (i < results.Count - 1) sb.Append(",");
                sb.AppendLine();
            }
            sb.AppendLine("  ]");
            sb.AppendLine("}");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            File.WriteAllText(path, sb.ToString(), Utf8);
        }

        private static string Bool(bool value) { return value ? "true" : "false"; }

        private static string SummaryJson(List<DiagnosticResult> results, FixOptions options)
        {
            int problems = 0, fixable = 0, info = 0, ok = 0, unknown = 0;
            foreach (DiagnosticResult d in results)
            {
                if (d.IsProblem)
                {
                    problems++;
                    if (d.AutoFixable && options.IsEnabled(d.Option)) fixable++;
                }
                else if (d.State == CheckState.Info) info++;
                else if (d.State == CheckState.Ok) ok++;
                else if (d.State == CheckState.Unknown) unknown++;
            }
            return "{ \"total\": " + results.Count + ", \"problems\": " + problems + ", \"fixableNow\": " + fixable + ", \"info\": " + info + ", \"ok\": " + ok + ", \"unknown\": " + unknown + " }";
        }

        public static void SaveHtml(string path, List<DiagnosticResult> results, FixOptions options)
        {
            string html = BuildHtml(results, options);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            File.WriteAllText(path, html, Utf8);
        }

        private static string BadgeColor(CheckState state)
        {
            switch (state)
            {
                case CheckState.Ok: return "#15803d";
                case CheckState.Info: return "#0369a1";
                case CheckState.Warning: return "#b45309";
                case CheckState.Error: return "#b91c1c";
                case CheckState.Unknown: return "#6d28d9";
                default: return "#475569";
            }
        }

        private static string BadgeBg(CheckState state)
        {
            switch (state)
            {
                case CheckState.Ok: return "#dcfce7";
                case CheckState.Info: return "#e0f2fe";
                case CheckState.Warning: return "#fef3c7";
                case CheckState.Error: return "#fee2e2";
                case CheckState.Unknown: return "#ede9fe";
                default: return "#e2e8f0";
            }
        }

        public static string BuildHtml(List<DiagnosticResult> results, FixOptions options)
        {
            int problems = 0, fixable = 0, info = 0, ok = 0;
            foreach (DiagnosticResult d in results)
            {
                if (d.IsProblem)
                {
                    problems++;
                    if (d.AutoFixable && options.IsEnabled(d.Option)) fixable++;
                }
                else if (d.State == CheckState.Info) info++;
                else if (d.State == CheckState.Ok) ok++;
            }
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("<!doctype html>");
            sb.AppendLine("<html lang=\"zh-CN\"><head><meta charset=\"utf-8\">");
            sb.AppendLine("<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">");
            sb.AppendLine("<title>打印机共享诊断报告 - " + TextUtil.HtmlEscape(Environment.MachineName) + "</title>");
            sb.AppendLine("<style>");
            sb.AppendLine("body{margin:0;background:#f1f5f9;color:#0f172a;font-family:'Microsoft YaHei UI','Segoe UI',Arial,sans-serif;line-height:1.6}");
            sb.AppendLine(".wrap{max-width:1120px;margin:0 auto;padding:28px 20px 48px}");
            sb.AppendLine(".hero{background:linear-gradient(135deg,#0f172a,#1e3a8a);color:#fff;border-radius:18px;padding:28px 32px}");
            sb.AppendLine(".hero h1{margin:0 0 6px;font-size:26px;letter-spacing:.5px}.hero p{margin:0;color:#cbd5e1;font-size:14px}");
            sb.AppendLine(".meta{display:flex;flex-wrap:wrap;gap:18px;margin-top:18px;font-size:13px;color:#e2e8f0}");
            sb.AppendLine(".stats{display:grid;grid-template-columns:repeat(4,1fr);gap:14px;margin:18px 0}");
            sb.AppendLine(".stat{background:#fff;border:1px solid #e2e8f0;border-radius:14px;padding:16px 18px}.stat b{display:block;font-size:28px;color:#0f172a}.stat span{font-size:13px;color:#64748b}");
            sb.AppendLine(".card{background:#fff;border:1px solid #e2e8f0;border-radius:14px;overflow:hidden}");
            sb.AppendLine("table{width:100%;border-collapse:collapse;font-size:13.5px}th{background:#f8fafc;color:#475569;text-align:left;padding:12px 14px;font-weight:600;border-bottom:1px solid #e2e8f0}");
            sb.AppendLine("td{padding:13px 14px;border-bottom:1px solid #f1f5f9;vertical-align:top}tr:last-child td{border-bottom:0}.badge{display:inline-block;padding:2px 9px;border-radius:999px;font-size:12px;font-weight:600;white-space:nowrap}");
            sb.AppendLine(".title{font-weight:600}.cat{color:#64748b;font-size:12px}.advice{color:#475569;margin-top:4px}.opt{display:inline-block;margin-top:6px;font-size:12px;color:#1d4ed8;background:#eff6ff;border-radius:6px;padding:1px 7px}");
            sb.AppendLine(".foot{margin-top:16px;color:#64748b;font-size:12px}.legend span{margin-right:14px}");
            sb.AppendLine("@media(max-width:760px){.stats{grid-template-columns:repeat(2,1fr)}th:nth-child(2),td:nth-child(2){display:none}.hero{padding:22px}}");
            sb.AppendLine("@media print{body{background:#fff}.wrap{max-width:none;padding:0}.hero{border-radius:0}}");
            sb.AppendLine("</style></head><body><div class=\"wrap\">");
            sb.AppendLine("<div class=\"hero\"><h1>Windows 打印机共享诊断报告</h1><p>PrinterShareDoctor · 本机自动诊断快照</p>");
            sb.AppendLine("<div class=\"meta\"><span>计算机：" + TextUtil.HtmlEscape(Environment.MachineName) + "</span><span>系统：" + TextUtil.HtmlEscape(Environment.OSVersion.VersionString) + "</span><span>时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "</span><span>权限：" + (Admin.IsAdmin() ? "管理员" : "普通用户（只读诊断）") + "</span></div></div>");
            sb.AppendLine("<div class=\"stats\">");
            sb.AppendLine("<div class=\"stat\"><b>" + results.Count + "</b><span>检查项目</span></div>");
            sb.AppendLine("<div class=\"stat\"><b style=\"color:#b45309\">" + problems + "</b><span>发现问题</span></div>");
            sb.AppendLine("<div class=\"stat\"><b style=\"color:#1d4ed8\">" + fixable + "</b><span>当前可自动修复</span></div>");
            sb.AppendLine("<div class=\"stat\"><b style=\"color:#15803d\">" + ok + "</b><span>正常 · 提示 " + info + "</span></div>");
            sb.AppendLine("</div>");
            sb.AppendLine("<div class=\"card\"><table><thead><tr><th style=\"width:74px\">状态</th><th style=\"width:112px\">分类</th><th>检查项与诊断</th></tr></thead><tbody>");
            foreach (DiagnosticResult d in results)
            {
                string color = BadgeColor(d.State);
                string bg = BadgeBg(d.State);
                sb.AppendLine("<tr><td><span class=\"badge\" style=\"color:" + color + ";background:" + bg + "\">" + TextUtil.HtmlEscape(TextUtil.StateLabel(d.State)) + "</span></td>");
                sb.AppendLine("<td class=\"cat\">" + TextUtil.HtmlEscape(d.Category) + "</td><td>");
                sb.AppendLine("<div class=\"title\">" + TextUtil.HtmlEscape(d.Title) + "</div>");
                sb.AppendLine("<div>" + TextUtil.HtmlEscape(d.Summary) + "</div>");
                if (!string.IsNullOrEmpty(d.Advice)) sb.AppendLine("<div class=\"advice\">建议：" + TextUtil.HtmlEscape(d.Advice) + "</div>");
                if (d.IsProblem && d.AutoFixable && d.Option != FixOption.None)
                    sb.AppendLine("<div class=\"opt\">需启用：" + TextUtil.HtmlEscape(FixOptions.OptionLabel(d.Option)) + "</div>");
                sb.AppendLine("</td></tr>");
            }
            sb.AppendLine("</tbody></table></div>");
            sb.AppendLine("<div class=\"foot\"><div class=\"legend\"><span>诊断选项：" + TextUtil.HtmlEscape(options.Describe()) + "</span></div>");
            sb.AppendLine("本报告反映诊断执行时的系统状态。自动修复前请阅读界面选项；RPC 兼容与来宾访问等设置会降低默认安全强度，按实际环境选择。</div>");
            sb.AppendLine("</div></body></html>");
            return sb.ToString();
        }
    }
}
