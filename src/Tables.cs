using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Net;
using System.Text;

namespace PCUsageCheck
{
    public static class TableBuilder
    {
        public const string TimeFmt = "yyyy-MM-dd HH:mm:ss";

        public static string Fmt(DateTime t)
        {
            return t.ToString(TimeFmt);
        }

        private static void AddAbnormal(DataTable dt)
        {
            DataColumn c = dt.Columns.Add("Abnormal", typeof(bool));
            c.DefaultValue = false;
        }

        public static DataTable Power(List<EventItem> items)
        {
            var dt = new DataTable();
            dt.Columns.Add("时间", typeof(string));
            dt.Columns.Add("类别", typeof(string));
            dt.Columns.Add("事件ID", typeof(int));
            dt.Columns.Add("详情", typeof(string));
            AddAbnormal(dt);
            foreach (EventItem it in items)
                dt.Rows.Add(Fmt(it.Time), it.Category, it.Id, it.Detail, it.Abnormal);
            return dt;
        }

        public static DataTable Lock(List<EventItem> items)
        {
            var dt = new DataTable();
            dt.Columns.Add("时间", typeof(string));
            dt.Columns.Add("事件", typeof(string));
            dt.Columns.Add("事件ID", typeof(int));
            dt.Columns.Add("用户", typeof(string));
            dt.Columns.Add("说明", typeof(string));
            AddAbnormal(dt);
            foreach (EventItem it in items)
                dt.Rows.Add(Fmt(it.Time), it.Category, it.Id, it.User, it.Detail, it.Abnormal);
            return dt;
        }

        public static DataTable Logon(List<EventItem> items)
        {
            var dt = new DataTable();
            dt.Columns.Add("时间", typeof(string));
            dt.Columns.Add("事件", typeof(string));
            dt.Columns.Add("用户", typeof(string));
            dt.Columns.Add("域", typeof(string));
            dt.Columns.Add("登录类型", typeof(string));
            dt.Columns.Add("来源(IP/工作站)", typeof(string));
            dt.Columns.Add("详情", typeof(string));
            AddAbnormal(dt);
            foreach (EventItem it in items)
                dt.Rows.Add(Fmt(it.Time), it.Category, it.User, it.Domain, it.LogonType, it.SourceAddr, it.Detail, it.Abnormal);
            return dt;
        }

        public static DataTable Timeline(List<EventItem> items)
        {
            var dt = new DataTable();
            dt.Columns.Add("时间", typeof(string));
            dt.Columns.Add("类型", typeof(string));
            dt.Columns.Add("用户", typeof(string));
            dt.Columns.Add("详情", typeof(string));
            AddAbnormal(dt);
            foreach (EventItem it in items)
            {
                string detail = it.Detail ?? "";
                if (!string.IsNullOrEmpty(it.LogonType)) detail = it.LogonType + " ｜ " + detail;
                if (!string.IsNullOrEmpty(it.SourceAddr)) detail += " ｜ 来源: " + it.SourceAddr;
                dt.Rows.Add(Fmt(it.Time), it.Category, it.User, detail, it.Abnormal);
            }
            return dt;
        }

        public static DataTable Recent(List<RecentItem> items)
        {
            var dt = new DataTable();
            dt.Columns.Add("时间", typeof(string));
            dt.Columns.Add("用户", typeof(string));
            dt.Columns.Add("快捷方式", typeof(string));
            dt.Columns.Add("目标路径", typeof(string));
            dt.Columns.Add("参数", typeof(string));
            dt.Columns.Add("状态", typeof(string));
            foreach (RecentItem it in items)
                dt.Rows.Add(Fmt(it.Time), it.User, it.Name, it.Target, it.Args, it.Status);
            return dt;
        }

        public static DataTable Prefetch(List<PrefetchItem> items)
        {
            var dt = new DataTable();
            dt.Columns.Add("最后运行时间(约)", typeof(string));
            dt.Columns.Add("程序", typeof(string));
            dt.Columns.Add("文件名", typeof(string));
            dt.Columns.Add("大小(KB)", typeof(long));
            foreach (PrefetchItem it in items)
                dt.Rows.Add(Fmt(it.Time), it.Program, it.FileName, it.SizeKB);
            return dt;
        }

        public static DataTable UserAssist(List<UserAssistItem> items)
        {
            var dt = new DataTable();
            dt.Columns.Add("最后运行时间", typeof(string));
            dt.Columns.Add("运行次数", typeof(int));
            dt.Columns.Add("程序 / 路径", typeof(string));
            foreach (UserAssistItem it in items)
                dt.Rows.Add(it.Time.HasValue ? Fmt(it.Time.Value) : "", it.Count, it.Name);
            return dt;
        }

        public static DataTable Usb(List<UsbItem> items)
        {
            var dt = new DataTable();
            dt.Columns.Add("时间(近似)", typeof(string));
            dt.Columns.Add("类型", typeof(string));
            dt.Columns.Add("名称", typeof(string));
            dt.Columns.Add("型号", typeof(string));
            dt.Columns.Add("实例ID / 序列号", typeof(string));
            foreach (UsbItem it in items)
                dt.Rows.Add(it.Time.HasValue ? Fmt(it.Time.Value) : "", it.Type, it.Name, it.Model, it.Instance);
            return dt;
        }
    }

    public class ReportSection
    {
        public string Title = "";
        public string Hint = "";
        public DataTable Table;
        public ReportSection() { }
        public ReportSection(string title, string hint, DataTable table) { Title = title; Hint = hint; Table = table; }
    }

    public static class ReportWriter
    {
        private static string CsvCell(object v)
        {
            string s = v == null ? "" : Convert.ToString(v);
            if (s.IndexOfAny(new char[] { ',', '"', '\r', '\n' }) >= 0)
                return "\"" + s.Replace("\"", "\"\"") + "\"";
            return s;
        }

        public static void ExportCsv(DataTable table, string path)
        {
            var sb = new StringBuilder();
            bool first = true;
            foreach (DataColumn c in table.Columns)
            {
                if (c.ColumnName == "Abnormal") continue;
                if (!first) sb.Append(',');
                sb.Append(CsvCell(c.ColumnName));
                first = false;
            }
            sb.Append("\r\n");
            foreach (DataRow r in table.Rows)
            {
                first = true;
                foreach (DataColumn c in table.Columns)
                {
                    if (c.ColumnName == "Abnormal") continue;
                    if (!first) sb.Append(',');
                    sb.Append(CsvCell(r[c]));
                    first = false;
                }
                sb.Append("\r\n");
            }
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }

        public static int TableRowCount(DataTable t)
        {
            return t == null ? 0 : t.Rows.Count;
        }

        public static void ExportHtml(string path, string metaLine, List<ReportSection> sections)
        {
            var sb = new StringBuilder();
            sb.Append("<!DOCTYPE html><html lang=\"zh-CN\"><head><meta charset=\"utf-8\"><title>电脑使用痕迹检查报告</title>");
            sb.Append("<style>");
            sb.Append("body{font-family:'Microsoft YaHei','Segoe UI',sans-serif;font-size:13px;color:#222;margin:24px;background:#fff;}");
            sb.Append("h1{font-size:20px;margin:0 0 6px 0;}h2{font-size:15px;margin:26px 0 6px 0;padding-left:8px;border-left:4px solid #2f6fdb;}");
            sb.Append(".meta{color:#555;background:#f4f6f9;border:1px solid #dde3ea;padding:8px 12px;border-radius:4px;margin-bottom:8px;line-height:1.7;}");
            sb.Append(".hint{color:#666;margin:4px 0 8px 0;line-height:1.6;}.cnt{color:#2f6fdb;font-weight:bold;}");
            sb.Append("table{border-collapse:collapse;width:100%;table-layout:fixed;}");
            sb.Append("th,td{border:1px solid #d9dee5;padding:4px 6px;text-align:left;vertical-align:top;word-break:break-all;font-size:12px;}");
            sb.Append("th{background:#eef1f5;}tr.bad td{color:#b22222;background:#fdeeed;}");
            sb.Append("</style></head><body>");
            sb.Append("<h1>电脑使用痕迹检查报告</h1>");
            sb.Append("<div class=\"meta\">").Append(WebUtility.HtmlEncode(metaLine)).Append("</div>");
            foreach (ReportSection sec in sections)
            {
                int n = TableRowCount(sec.Table);
                sb.Append("<h2>").Append(WebUtility.HtmlEncode(sec.Title)).Append(" <span class=\"cnt\">（").Append(n).Append(" 条）</span></h2>");
                if (!string.IsNullOrEmpty(sec.Hint))
                    sb.Append("<div class=\"hint\">").Append(WebUtility.HtmlEncode(sec.Hint)).Append("</div>");
                if (sec.Table == null || sec.Table.Rows.Count == 0)
                {
                    sb.Append("<div class=\"hint\">（无记录）</div>");
                    continue;
                }
                sb.Append("<table><thead><tr>");
                foreach (DataColumn c in sec.Table.Columns)
                {
                    if (c.ColumnName == "Abnormal") continue;
                    sb.Append("<th>").Append(WebUtility.HtmlEncode(c.ColumnName)).Append("</th>");
                }
                sb.Append("</tr></thead><tbody>");
                bool hasAbn = sec.Table.Columns.Contains("Abnormal");
                foreach (DataRow r in sec.Table.Rows)
                {
                    bool bad = hasAbn && r["Abnormal"] != DBNull.Value && Convert.ToBoolean(r["Abnormal"]);
                    sb.Append(bad ? "<tr class=\"bad\">" : "<tr>");
                    foreach (DataColumn c in sec.Table.Columns)
                    {
                        if (c.ColumnName == "Abnormal") continue;
                        sb.Append("<td>").Append(WebUtility.HtmlEncode(r[c] == null ? "" : Convert.ToString(r[c]))).Append("</td>");
                    }
                    sb.Append("</tr>");
                }
                sb.Append("</tbody></table>");
            }
            sb.Append("<div class=\"hint\" style=\"margin-top:24px;\">说明：本报告由本机日志与注册表痕迹自动汇总，部分数据（如 Prefetch 时间、USB 注册表时间）为近似值；清理日志或关闭相关记录开关会导致查不到记录。</div>");
            sb.Append("</body></html>");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }
    }
}
