using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;

namespace PCUsageCheck
{
    public class MainForm : Form
    {
        [DllImport("kernel32.dll")]
        private static extern ulong GetTickCount64();

        private const int MaxEvents = 5000;
        private static readonly Color WarnColor = Color.FromArgb(180, 83, 9);
        private static readonly Color HintColor = Color.FromArgb(88, 94, 102);

        private DateTimePicker dtpStart, dtpEnd;
        private Button btnRefresh, btnExportCsv, btnExportHtml;
        private Label lblInfo;
        private ToolStripStatusLabel lblStatus;
        private StatusStrip statusStrip;
        private TabControl tabs;

        private TabPage tpTimeline, tpPower, tpLock, tpLogon, tpRecent, tpPrefetch, tpUserAssist, tpUsb;
        private Label hintTimeline, hintPower, hintLock, hintLogon, hintRecent, hintPrefetch, hintUserAssist, hintUsb;
        private DataGridView gridTimeline, gridPower, gridLock, gridLogon, gridRecent, gridPrefetch, gridUserAssist, gridUsb;
        private CheckBox chkTlPower, chkTlLock, chkTlLogon, chkLogonInteractive, chkLogonHideSystem;

        private EventCollectResult _power = new EventCollectResult();
        private EventCollectResult _lock = new EventCollectResult();
        private EventCollectResult _logon = new EventCollectResult();
        private DataTable _dtTimeline, _dtPower, _dtLock, _dtLogon, _dtRecent, _dtPrefetch, _dtUserAssist, _dtUsb;
        private bool _loading;

        public MainForm(int initialTab)
        {
            InitUi();
            if (initialTab > 0 && initialTab < tabs.TabPages.Count) tabs.SelectedIndex = initialTab;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            RefreshAll();
        }

        // ================= UI construction =================

        private void InitUi()
        {
            Text = "电脑使用痕迹检查工具";
            Font = new Font("Microsoft YaHei UI", 9F);
            ClientSize = new Size(1280, 770);
            MinimumSize = new Size(1120, 660);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(244, 246, 248);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            var root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 1;
            root.RowCount = 4;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 26F));
            Controls.Add(root);

            // ---- top toolbar ----
            var top = new FlowLayoutPanel();
            top.Dock = DockStyle.Fill;
            top.WrapContents = false;
            top.BackColor = Color.White;
            top.Padding = new Padding(8, 8, 6, 4);
            top.Margin = new Padding(0);
            root.Controls.Add(top, 0, 0);

            dtpStart = new DateTimePicker();
            dtpStart.Format = DateTimePickerFormat.Custom;
            dtpStart.CustomFormat = "yyyy-MM-dd HH:mm";
            dtpStart.Width = 138;
            dtpStart.Margin = new Padding(2, 4, 2, 3);
            dtpStart.Value = DateTime.Today.AddDays(-6);
            dtpEnd = new DateTimePicker();
            dtpEnd.Format = DateTimePickerFormat.Custom;
            dtpEnd.CustomFormat = "yyyy-MM-dd HH:mm";
            dtpEnd.Width = 138;
            dtpEnd.Margin = new Padding(2, 4, 8, 3);
            dtpEnd.Value = DateTime.Today.AddHours(23).AddMinutes(59);

            top.Controls.Add(MakeTopLabel("时间范围:"));
            top.Controls.Add(dtpStart);
            top.Controls.Add(MakeTopLabel("至"));
            top.Controls.Add(dtpEnd);

            top.Controls.Add(MakeButton("今天", 52, false, delegate { SetRangePreset(0); }));
            top.Controls.Add(MakeButton("近3天", 58, false, delegate { SetRangePreset(2); }));
            top.Controls.Add(MakeButton("近7天", 58, false, delegate { SetRangePreset(6); }));
            top.Controls.Add(MakeButton("近30天", 62, false, delegate { SetRangePreset(29); }));
            top.Controls.Add(MakeButton("全部", 52, false, delegate { SetRangePreset(-1); }));

            btnRefresh = MakeButton("刷新", 72, true, delegate { RefreshAll(); });
            btnRefresh.Margin = new Padding(14, 3, 4, 3);
            top.Controls.Add(btnRefresh);

            btnExportCsv = MakeButton("导出当前页 CSV", 118, false, delegate { ExportCsv(); });
            btnExportCsv.Margin = new Padding(14, 3, 4, 3);
            top.Controls.Add(btnExportCsv);

            btnExportHtml = MakeButton("导出完整报告 (HTML)", 152, false, delegate { ExportHtml(); });
            top.Controls.Add(btnExportHtml);

            // ---- info bar ----
            lblInfo = new Label();
            lblInfo.Dock = DockStyle.Fill;
            lblInfo.BackColor = Color.FromArgb(237, 241, 246);
            lblInfo.ForeColor = Color.FromArgb(45, 52, 62);
            lblInfo.TextAlign = ContentAlignment.MiddleLeft;
            lblInfo.Margin = new Padding(0);
            lblInfo.Text = "  正在读取系统信息…";
            root.Controls.Add(lblInfo, 0, 1);

            // ---- tabs ----
            tabs = new TabControl();
            tabs.Dock = DockStyle.Fill;
            tabs.Margin = new Padding(8, 6, 8, 4);
            tabs.Padding = new Point(16, 5);
            tabs.Font = new Font("Microsoft YaHei UI", 9F);
            root.Controls.Add(tabs, 0, 2);

            var tlOpts = new FlowLayoutPanel();
            tlOpts.WrapContents = false;
            tlOpts.Padding = new Padding(0, 1, 0, 2);
            chkTlPower = MakeCheck("开关机 / 电源", true, TimelineOptionChanged);
            chkTlLock = MakeCheck("锁屏 / 解锁", true, TimelineOptionChanged);
            chkTlLogon = MakeCheck("登录 / 远程", true, TimelineOptionChanged);
            tlOpts.Controls.Add(chkTlPower);
            tlOpts.Controls.Add(chkTlLock);
            tlOpts.Controls.Add(chkTlLogon);

            var lgOpts = new FlowLayoutPanel();
            lgOpts.WrapContents = false;
            lgOpts.Padding = new Padding(0, 1, 0, 2);
            chkLogonInteractive = MakeCheck("仅显示交互/远程登录（类型 2/7/10/11，过滤服务/网络账户）", true, LogonOptionsChanged);
            chkLogonHideSystem = MakeCheck("隐藏系统账户（SYSTEM、DWM-*、以 $ 结尾的计算机账户等）", true, LogonOptionsChanged);
            lgOpts.Controls.Add(chkLogonInteractive);
            lgOpts.Controls.Add(chkLogonHideSystem);

            tpTimeline = MakeTab("时间线", "把开机/关机、睡眠/唤醒、锁屏/解锁、交互登录/远程桌面/登录失败合并成一条时间线。用下方复选框过滤分类；点表头可排序，Ctrl+C 复制选中行，右键可复制整行。", tlOpts, out hintTimeline, out gridTimeline);
            tpPower = MakeTab("开关机/电源", "来源：Windows 日志 → 系统。6005 开机、6006 关机、6008 意外关机、1074 进程发起的关机/重启、41 异常断电/强制重启、12/13 内核启动/关闭、42/107 睡眠/唤醒。", null, out hintPower, out gridPower);
            tpLock = MakeTab("锁屏/解锁", "来源：Windows 日志 → 安全。4800 锁屏、4801 解锁（4802/4803 为屏幕保护程序启动/退出）。如果为空，多半是系统未开启“审核其他登录/注销事件”策略。", null, out hintLock, out gridLock);
            tpLogon = MakeTab("登录记录", "来源：Windows 日志 → 安全。4624 登录成功、4625 登录失败、4634 注销、4647 用户发起注销、4778 远程会话重连、4779 远程会话断开。类型 10 = 远程桌面(RDP)，重点关注来源 IP。", lgOpts, out hintLogon, out gridLogon);
            tpRecent = MakeTab("最近文件", "来源：各用户 Recent 目录下的 .lnk/.url 快捷方式（时间 = 快捷方式写入时间）。", null, out hintRecent, out gridRecent);
            tpPrefetch = MakeTab("运行记录 (Prefetch)", "来源：C:\\Windows\\Prefetch\\*.pf。程序名在文件名前半段；时间取 .pf 文件最后修改时间（约等于最后一次运行）。Windows 约保留最近 1024 个 .pf，清理过就查不到。", null, out hintPrefetch, out gridPrefetch);
            tpUserAssist = MakeTab("运行记录 (UserAssist)", "来源：注册表 HKCU\\…\\Explorer\\UserAssist（ROT13 解码）。记录通过资源管理器（双击、开始菜单）启动过的程序、运行次数和最后运行时间；命令行启动的程序不在此列。", null, out hintUserAssist, out gridUserAssist);
            tpUsb = MakeTab("USB 设备", "来源：注册表 USBSTOR（U 盘/移动硬盘）与 USB（键鼠/摄像头等）。时间为注册表键最后写入时间，近似为最近接入时间，仅供参考。", null, out hintUsb, out gridUsb);

            tabs.TabPages.AddRange(new TabPage[] { tpTimeline, tpPower, tpLock, tpLogon, tpRecent, tpPrefetch, tpUserAssist, tpUsb });

            // ---- status bar ----
            statusStrip = new StatusStrip();
            statusStrip.Dock = DockStyle.Fill;
            statusStrip.SizingGrip = false;
            statusStrip.BackColor = Color.FromArgb(237, 241, 246);
            lblStatus = new ToolStripStatusLabel("就绪");
            lblStatus.Spring = true;
            lblStatus.TextAlign = ContentAlignment.MiddleLeft;
            lblStatus.ForeColor = Color.FromArgb(45, 52, 62);
            statusStrip.Items.Add(lblStatus);
            root.Controls.Add(statusStrip, 0, 3);
        }

        private static Label MakeTopLabel(string text)
        {
            var l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.ForeColor = Color.FromArgb(45, 52, 62);
            l.Margin = new Padding(4, 9, 2, 0);
            return l;
        }

        private static Button MakeButton(string text, int width, bool primary, EventHandler onClick)
        {
            var b = new Button();
            b.Text = text;
            b.Width = width;
            b.Height = 28;
            b.Margin = new Padding(3, 3, 3, 3);
            b.FlatStyle = FlatStyle.Flat;
            b.UseVisualStyleBackColor = false;
            b.Cursor = Cursors.Hand;
            if (primary)
            {
                b.BackColor = Color.FromArgb(47, 111, 219);
                b.ForeColor = Color.White;
                b.FlatAppearance.BorderSize = 0;
            }
            else
            {
                b.BackColor = Color.FromArgb(244, 246, 249);
                b.ForeColor = Color.FromArgb(37, 44, 54);
                b.FlatAppearance.BorderColor = Color.FromArgb(200, 206, 214);
                b.FlatAppearance.BorderSize = 1;
            }
            b.Click += onClick;
            return b;
        }

        private static CheckBox MakeCheck(string text, bool isChecked, EventHandler onChanged)
        {
            var c = new CheckBox();
            c.Text = text;
            c.AutoSize = true;
            c.Checked = isChecked;
            c.ForeColor = Color.FromArgb(45, 52, 62);
            c.Margin = new Padding(0, 4, 18, 0);
            c.CheckedChanged += onChanged;
            return c;
        }

        private TabPage MakeTab(string title, string hintText, Control optionsBar, out Label hint, out DataGridView grid)
        {
            var page = new TabPage(title);
            page.BackColor = Color.White;
            page.Padding = new Padding(6, 4, 6, 6);

            grid = MakeGrid();
            grid.Dock = DockStyle.Fill;

            hint = new Label();
            hint.AutoSize = false;
            hint.Dock = DockStyle.Top;
            hint.Height = 52;
            hint.Padding = new Padding(2, 5, 2, 4);
            hint.ForeColor = HintColor;
            hint.BackColor = Color.White;
            hint.Text = hintText;

            page.Controls.Add(grid);
            if (optionsBar != null)
            {
                optionsBar.Dock = DockStyle.Top;
                optionsBar.BackColor = Color.White;
                page.Controls.Add(optionsBar);
            }
            page.Controls.Add(hint);
            return page;
        }

        private DataGridView MakeGrid()
        {
            var g = new DataGridView();
            g.ReadOnly = true;
            g.AllowUserToAddRows = false;
            g.AllowUserToDeleteRows = false;
            g.AllowUserToResizeRows = false;
            g.RowHeadersVisible = false;
            g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            g.MultiSelect = true;
            g.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            g.AutoGenerateColumns = true;
            g.BackgroundColor = Color.White;
            g.BorderStyle = BorderStyle.FixedSingle;
            g.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            g.GridColor = Color.FromArgb(228, 231, 236);
            g.EnableHeadersVisualStyles = false;
            g.ColumnHeadersHeight = 32;
            g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            g.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(238, 241, 245);
            g.ColumnHeadersDefaultCellStyle.ForeColor = Color.FromArgb(40, 44, 52);
            g.ColumnHeadersDefaultCellStyle.SelectionBackColor = Color.FromArgb(238, 241, 245);
            g.ColumnHeadersDefaultCellStyle.SelectionForeColor = Color.FromArgb(40, 44, 52);
            g.ColumnHeadersDefaultCellStyle.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            g.DefaultCellStyle.SelectionBackColor = Color.FromArgb(213, 228, 247);
            g.DefaultCellStyle.SelectionForeColor = Color.FromArgb(20, 20, 20);
            g.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(249, 250, 251);
            g.RowTemplate.Height = 27;
            g.ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableAlwaysIncludeHeaderText;
            g.CellToolTipTextNeeded += Grid_CellToolTipTextNeeded;
            g.DataBindingComplete += Grid_DataBindingComplete;
            var menu = new ContextMenuStrip();
            menu.Items.Add("复制选中行", null, delegate { CopySelected(g); });
            g.ContextMenuStrip = menu;
            return g;
        }

        // ================= grid helpers =================

        private void Grid_CellToolTipTextNeeded(object sender, DataGridViewCellToolTipTextNeededEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            var g = (DataGridView)sender;
            object v = g.Rows[e.RowIndex].Cells[e.ColumnIndex].Value;
            if (v == null) return;
            string s = Convert.ToString(v);
            if (s.Length == 0) return;
            e.ToolTipText = s.Length > 1500 ? s.Substring(0, 1500) : s;
        }

        private void Grid_DataBindingComplete(object sender, DataGridViewBindingCompleteEventArgs e)
        {
            var g = (DataGridView)sender;
            if (!g.Columns.Contains("Abnormal")) return;
            foreach (DataGridViewRow row in g.Rows)
            {
                object v = row.Cells["Abnormal"].Value;
                if (v != null && v != DBNull.Value && Convert.ToBoolean(v))
                {
                    row.DefaultCellStyle.ForeColor = Color.FromArgb(170, 30, 30);
                    row.DefaultCellStyle.BackColor = Color.FromArgb(253, 237, 235);
                    row.DefaultCellStyle.SelectionBackColor = Color.FromArgb(247, 205, 200);
                    row.DefaultCellStyle.SelectionForeColor = Color.FromArgb(110, 20, 20);
                }
            }
        }

        private static void CopySelected(DataGridView g)
        {
            try
            {
                var cols = new List<DataGridViewColumn>();
                foreach (DataGridViewColumn c in g.Columns) if (c.Visible) cols.Add(c);
                var sb = new StringBuilder();
                var headers = new List<string>();
                foreach (DataGridViewColumn c in cols) headers.Add(c.HeaderText);
                sb.AppendLine(string.Join("\t", headers.ToArray()));
                foreach (DataGridViewRow r in g.SelectedRows)
                {
                    var vals = new List<string>();
                    foreach (DataGridViewColumn c in cols)
                    {
                        string s = Convert.ToString(r.Cells[c.Index].Value) ?? "";
                        vals.Add(s.Replace("\t", " ").Replace("\r", " ").Replace("\n", " "));
                    }
                    sb.AppendLine(string.Join("\t", vals.ToArray()));
                }
                if (g.SelectedRows.Count == 0 && g.CurrentCell != null)
                    Clipboard.SetText(Convert.ToString(g.CurrentCell.Value) ?? "");
                else
                    Clipboard.SetText(sb.ToString());
            }
            catch { }
        }

        private static void Tune(DataGridView g, params object[] nameWeightPairs)
        {
            if (g.Columns.Contains("Abnormal")) g.Columns["Abnormal"].Visible = false;
            foreach (DataGridViewColumn c in g.Columns)
            {
                c.MinimumWidth = 48;
                c.SortMode = DataGridViewColumnSortMode.Automatic;
            }
            for (int i = 0; i + 1 < nameWeightPairs.Length; i += 2)
            {
                string name = (string)nameWeightPairs[i];
                float w = Convert.ToSingle(nameWeightPairs[i + 1]);
                if (g.Columns.Contains(name)) g.Columns[name].FillWeight = w;
            }
        }

        private static void SetHint(Label lbl, string text, bool warn)
        {
            lbl.Text = text;
            lbl.ForeColor = warn ? WarnColor : HintColor;
        }

        private string ComposeHint(string baseHint, string error, bool truncated)
        {
            string prefix = "";
            if (!string.IsNullOrEmpty(error)) prefix += "⚠ 读取失败：" + error + "。";
            if (truncated) prefix += "⚠ 结果超过 " + MaxEvents + " 条，已截断（仅显示时间范围内最早的 " + MaxEvents + " 条），请缩小时间范围。";
            if (prefix.Length > 0) return prefix + "  " + baseHint;
            return baseHint;
        }

        // ================= data loading =================

        private bool GetRange(out DateTime start, out DateTime end)
        {
            start = new DateTime(dtpStart.Value.Year, dtpStart.Value.Month, dtpStart.Value.Day, dtpStart.Value.Hour, dtpStart.Value.Minute, 0);
            end = new DateTime(dtpEnd.Value.Year, dtpEnd.Value.Month, dtpEnd.Value.Day, dtpEnd.Value.Hour, dtpEnd.Value.Minute, 59);
            if (end < start)
            {
                MessageBox.Show(this, "结束时间不能早于开始时间。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            return true;
        }

        private void SetRangePreset(int daysBack)
        {
            DateTime today = DateTime.Today;
            DateTime end = today.AddHours(23).AddMinutes(59);
            DateTime start = daysBack < 0 ? new DateTime(2000, 1, 1, 0, 0, 0) : today.AddDays(-daysBack);
            dtpStart.Value = start;
            dtpEnd.Value = end;
            RefreshAll();
        }

        private void RefreshAll()
        {
            DateTime start, end;
            if (!GetRange(out start, out end)) return;
            Cursor = Cursors.WaitCursor;
            _loading = true;
            try
            {
                lblStatus.Text = "正在读取系统日志与痕迹数据，请稍候…";
                statusStrip.Refresh();
                Application.DoEvents();

                _power = Evidence.CollectPowerEvents(start, end, MaxEvents);
                _lock = Evidence.CollectLockEvents(start, end, MaxEvents);
                _logon = Evidence.CollectLogonEvents(start, end, chkLogonInteractive.Checked, chkLogonHideSystem.Checked, MaxEvents);

                RebindPower();
                RebindLock();
                RebindLogon();
                RebuildTimeline();
                LoadRecent(start, end);
                LoadPrefetch(start, end);
                LoadUserAssist(start, end);
                LoadUsb(start, end);

                UpdateInfoBar();
                UpdateStatusBar();
            }
            catch (Exception ex)
            {
                lblStatus.Text = "刷新失败：" + ex.Message;
                MessageBox.Show(this, "刷新失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                _loading = false;
                Cursor = Cursors.Default;
            }
        }

        private void RebindPower()
        {
            _dtPower = TableBuilder.Power(_power.Items);
            gridPower.DataSource = _dtPower;
            Tune(gridPower, "时间", 135, "类别", 110, "事件ID", 55, "详情", 520);
            string baseHint = "来源：Windows 日志 → 系统。6005 开机、6006 关机、6008 意外关机、1074 进程发起的关机/重启、41 异常断电/强制重启、12/13 内核启动/关闭、42/107 睡眠/唤醒。";
            if (_power.Items.Count == 0 && string.IsNullOrEmpty(_power.Error)) baseHint = "当前时间范围内没有开关机/电源事件（如果电脑很久没重启，可点“全部”查看历史记录）。" + baseHint;
            SetHint(hintPower, ComposeHint(baseHint, _power.Error, _power.Truncated), _power.Error.Length > 0 || _power.Truncated);
        }

        private void RebindLock()
        {
            _dtLock = TableBuilder.Lock(_lock.Items);
            gridLock.DataSource = _dtLock;
            Tune(gridLock, "时间", 135, "事件", 85, "事件ID", 55, "用户", 120, "说明", 380);
            string baseHint = "来源：Windows 日志 → 安全。4800 锁屏、4801 解锁（4802/4803 为屏幕保护程序启动/退出）。如果为空，多半是系统未开启“审核其他登录/注销事件”策略。";
            SetHint(hintLock, ComposeHint(baseHint, _lock.Error, _lock.Truncated), _lock.Error.Length > 0 || _lock.Truncated);
        }

        private void RebindLogon()
        {
            _dtLogon = TableBuilder.Logon(_logon.Items);
            gridLogon.DataSource = _dtLogon;
            Tune(gridLogon, "时间", 135, "事件", 90, "用户", 115, "域", 95, "登录类型", 115, "来源(IP/工作站)", 145, "详情", 320);
            string baseHint = "来源：Windows 日志 → 安全。4624 登录成功、4625 登录失败、4634 注销、4647 用户发起注销、4778 远程会话重连、4779 远程会话断开。类型 10 = 远程桌面(RDP)，重点关注来源 IP。";
            SetHint(hintLogon, ComposeHint(baseHint, _logon.Error, _logon.Truncated), _logon.Error.Length > 0 || _logon.Truncated);
        }

        private void RebuildTimeline()
        {
            var items = new List<EventItem>();
            bool trunc = false;
            var errs = new List<string>();

            if (chkTlPower.Checked)
            {
                trunc |= _power.Truncated;
                if (_power.Error.Length > 0) errs.Add("开关机: " + _power.Error);
                foreach (EventItem it in _power.Items) if (it.Id != 12 && it.Id != 13) items.Add(it);
            }
            if (chkTlLock.Checked)
            {
                trunc |= _lock.Truncated;
                if (_lock.Error.Length > 0) errs.Add("锁屏: " + _lock.Error);
                foreach (EventItem it in _lock.Items) if (it.Id == 4800 || it.Id == 4801) items.Add(it);
            }
            if (chkTlLogon.Checked)
            {
                trunc |= _logon.Truncated;
                if (_logon.Error.Length > 0) errs.Add("登录: " + _logon.Error);
                foreach (EventItem it in _logon.Items)
                {
                    if (it.Id == 4624)
                    {
                        if (it.LogonTypeCode == "2" || it.LogonTypeCode == "10" || it.LogonTypeCode == "11") items.Add(it);
                    }
                    else if (it.Id == 4625 || it.Id == 4778 || it.Id == 4779) items.Add(it);
                }
            }
            items.Sort(delegate(EventItem a, EventItem b) { return b.Time.CompareTo(a.Time); });

            string baseHint = "把开机/关机、睡眠/唤醒、锁屏/解锁、交互登录/远程桌面/登录失败合并成一条时间线。用下方复选框过滤分类；点表头可排序，Ctrl+C 复制选中行，右键可复制整行。";
            if (items.Count == 0 && errs.Count == 0 && !trunc) baseHint = "当前时间范围内没有记录。" + baseHint;
            string errText = string.Join("；", errs.ToArray());
            SetHint(hintTimeline, ComposeHint(baseHint, errText, trunc), errText.Length > 0 || trunc);

            _dtTimeline = TableBuilder.Timeline(items);
            gridTimeline.DataSource = _dtTimeline;
            Tune(gridTimeline, "时间", 140, "类型", 105, "用户", 125, "详情", 540);
        }

        private void LoadRecent(DateTime start, DateTime end)
        {
            string err, info;
            List<RecentItem> items = Evidence.CollectRecent(start, end, out err, out info);
            _dtRecent = TableBuilder.Recent(items);
            gridRecent.DataSource = _dtRecent;
            Tune(gridRecent, "时间", 135, "用户", 80, "快捷方式", 185, "目标路径", 340, "参数", 80, "状态", 90);
            string baseHint = "来源：各用户 Recent 目录下的 .lnk/.url 快捷方式（时间 = 快捷方式写入时间）。" + info;
            string prefix = "";
            bool warn = false;
            if (Evidence.IsRecentTrackingOn() == false)
            {
                prefix = "⚠ 当前用户已关闭“显示最近使用的文件”(Start_TrackDocs=0)，列表可能为空；可在 设置 → 个性化 → 开始 中开启。";
                warn = true;
            }
            if (!string.IsNullOrEmpty(err)) { prefix = "⚠ 读取失败：" + err + "。"; warn = true; }
            if (items.Count == 0 && prefix.Length == 0) prefix = "当前时间范围内没有最近文件记录。";
            SetHint(hintRecent, (prefix.Length > 0 ? prefix + "  " : "") + baseHint, warn);
        }

        private void LoadPrefetch(DateTime start, DateTime end)
        {
            string err, info;
            List<PrefetchItem> items = Evidence.CollectPrefetch(start, end, out err, out info);
            _dtPrefetch = TableBuilder.Prefetch(items);
            gridPrefetch.DataSource = _dtPrefetch;
            Tune(gridPrefetch, "最后运行时间(约)", 150, "程序", 240, "文件名", 300, "大小(KB)", 80);
            string baseHint = "来源：C:\\Windows\\Prefetch\\*.pf。程序名在文件名前半段；时间取 .pf 文件最后修改时间（约等于最后一次运行）。Windows 约保留最近 1024 个 .pf，清理过就查不到。" + (info.Length > 0 ? "  " + info : "");
            if (items.Count == 0 && string.IsNullOrEmpty(err)) baseHint = "当前时间范围内没有 Prefetch 记录。" + baseHint;
            SetHint(hintPrefetch, ComposeHint(baseHint, err, false), err.Length > 0);
        }

        private void LoadUserAssist(DateTime start, DateTime end)
        {
            string err;
            List<UserAssistItem> all = Evidence.CollectUserAssist(out err);
            bool fullRange = start.Year <= 2005;
            var items = new List<UserAssistItem>();
            foreach (UserAssistItem it in all)
            {
                if (it.Time.HasValue)
                {
                    if (it.Time.Value < start || it.Time.Value > end) continue;
                }
                else if (!fullRange) continue;
                items.Add(it);
            }
            _dtUserAssist = TableBuilder.UserAssist(items);
            gridUserAssist.DataSource = _dtUserAssist;
            Tune(gridUserAssist, "最后运行时间", 150, "运行次数", 75, "程序 / 路径", 520);
            string baseHint = "来源：注册表 HKCU\\…\\Explorer\\UserAssist（ROT13 解码）。记录通过资源管理器（双击、开始菜单）启动过的程序、运行次数和最后运行时间；命令行启动的程序不在此列。当前范围内 " + items.Count + " 条（注册表共 " + all.Count + " 条）。";
            if (items.Count == 0 && string.IsNullOrEmpty(err)) baseHint = "当前时间范围内没有 UserAssist 记录。" + baseHint;
            SetHint(hintUserAssist, ComposeHint(baseHint, err, false), err.Length > 0);
        }

        private void LoadUsb(DateTime start, DateTime end)
        {
            string err;
            List<UsbItem> all = Evidence.CollectUsb(out err);
            bool fullRange = start.Year <= 2005;
            var items = new List<UsbItem>();
            foreach (UsbItem it in all)
            {
                if (it.Time.HasValue)
                {
                    if (it.Time.Value < start || it.Time.Value > end) continue;
                }
                else if (!fullRange) continue;
                items.Add(it);
            }
            _dtUsb = TableBuilder.Usb(items);
            gridUsb.DataSource = _dtUsb;
            Tune(gridUsb, "时间(近似)", 140, "类型", 130, "名称", 230, "型号", 190, "实例ID / 序列号", 260);
            string baseHint = "来源：注册表 USBSTOR（U 盘/移动硬盘）与 USB（键鼠/摄像头等）。时间为注册表键最后写入时间，近似为最近接入时间，仅供参考。当前范围内 " + items.Count + " 条（注册表共 " + all.Count + " 条）。";
            if (items.Count == 0 && string.IsNullOrEmpty(err)) baseHint = "当前时间范围内没有 USB 设备记录。" + baseHint;
            SetHint(hintUsb, ComposeHint(baseHint, err, false), err.Length > 0);
        }

        // ================= option handlers =================

        private void TimelineOptionChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            RebuildTimeline();
            UpdateStatusBar();
        }

        private void LogonOptionsChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            DateTime start, end;
            if (!GetRange(out start, out end)) return;
            Cursor = Cursors.WaitCursor;
            try
            {
                lblStatus.Text = "正在重新读取登录记录…";
                statusStrip.Refresh();
                Application.DoEvents();
                _logon = Evidence.CollectLogonEvents(start, end, chkLogonInteractive.Checked, chkLogonHideSystem.Checked, MaxEvents);
                RebindLogon();
                RebuildTimeline();
                UpdateStatusBar();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "读取登录记录失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { Cursor = Cursors.Default; }
        }

        // ================= info / status =================

        private static bool IsAdmin()
        {
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    var p = new WindowsPrincipal(id);
                    return p.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch { return false; }
        }

        private void UpdateInfoBar()
        {
            string user = "";
            try { using (WindowsIdentity id = WindowsIdentity.GetCurrent()) user = id.Name; } catch { }
            ulong ms = 0;
            try { ms = GetTickCount64(); } catch { }
            TimeSpan up = TimeSpan.FromMilliseconds((double)ms);
            DateTime boot = DateTime.Now - up;
            string upStr = string.Format("{0}天 {1}小时 {2}分钟", up.Days, up.Hours, up.Minutes);
            lblInfo.Text = string.Format("  计算机: {0}    当前用户: {1}    本次系统启动: {2}    已连续运行: {3}    管理员权限: {4}",
                Environment.MachineName, user, boot.ToString("yyyy-MM-dd HH:mm:ss"), upStr, IsAdmin() ? "是" : "否");
        }

        private static int N(DataTable t) { return t == null ? 0 : t.Rows.Count; }

        private void UpdateStatusBar()
        {
            lblStatus.Text = string.Format("就绪 ｜ 时间范围 {0} ~ {1} ｜ 时间线 {2} · 开关机 {3} · 锁屏 {4} · 登录 {5} · 最近文件 {6} · Prefetch {7} · UserAssist {8} · USB {9}",
                TableBuilder.Fmt(dtpStart.Value), TableBuilder.Fmt(dtpEnd.Value),
                N(_dtTimeline), N(_dtPower), N(_dtLock), N(_dtLogon), N(_dtRecent), N(_dtPrefetch), N(_dtUserAssist), N(_dtUsb));
        }

        // ================= export =================

        private DataTable CurrentTable()
        {
            switch (tabs.SelectedIndex)
            {
                case 0: return _dtTimeline;
                case 1: return _dtPower;
                case 2: return _dtLock;
                case 3: return _dtLogon;
                case 4: return _dtRecent;
                case 5: return _dtPrefetch;
                case 6: return _dtUserAssist;
                case 7: return _dtUsb;
                default: return null;
            }
        }

        private void ExportCsv()
        {
            DataTable dt = CurrentTable();
            if (dt == null || dt.Rows.Count == 0)
            {
                MessageBox.Show(this, "当前页没有数据可导出。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string tabName = tabs.SelectedTab.Text.Replace("/", "_").Replace(" ", "");
            using (var dlg = new SaveFileDialog())
            {
                dlg.Title = "导出当前页为 CSV";
                dlg.Filter = "CSV 文件 (*.csv)|*.csv";
                dlg.FileName = string.Format("使用痕迹_{0}_{1}.csv", tabName, DateTime.Now.ToString("yyyyMMdd_HHmm"));
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    ReportWriter.ExportCsv(dt, dlg.FileName);
                    lblStatus.Text = "已导出 CSV: " + dlg.FileName;
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "导出失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void ExportHtml()
        {
            using (var dlg = new SaveFileDialog())
            {
                dlg.Title = "导出完整 HTML 报告";
                dlg.Filter = "HTML 文件 (*.html)|*.html";
                dlg.FileName = "电脑使用痕迹报告_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".html";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var secs = new List<ReportSection>();
                    secs.Add(new ReportSection("时间线", hintTimeline.Text, _dtTimeline));
                    secs.Add(new ReportSection("开关机 / 电源", hintPower.Text, _dtPower));
                    secs.Add(new ReportSection("锁屏 / 解锁", hintLock.Text, _dtLock));
                    secs.Add(new ReportSection("登录记录", hintLogon.Text, _dtLogon));
                    secs.Add(new ReportSection("最近文件", hintRecent.Text, _dtRecent));
                    secs.Add(new ReportSection("运行记录 - Prefetch", hintPrefetch.Text, _dtPrefetch));
                    secs.Add(new ReportSection("运行记录 - UserAssist", hintUserAssist.Text, _dtUserAssist));
                    secs.Add(new ReportSection("USB 设备", hintUsb.Text, _dtUsb));
                    string meta = lblInfo.Text.Trim() + " ｜ 时间范围 " + TableBuilder.Fmt(dtpStart.Value) + " ~ " + TableBuilder.Fmt(dtpEnd.Value) + " ｜ 报告生成时间 " + TableBuilder.Fmt(DateTime.Now);
                    ReportWriter.ExportHtml(dlg.FileName, meta, secs);
                    lblStatus.Text = "已导出 HTML 报告: " + dlg.FileName;
                    if (MessageBox.Show(this, "报告已保存：\r\n" + dlg.FileName + "\r\n\r\n是否立即打开？", "导出完成", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                    {
                        try { Process.Start(dlg.FileName); } catch { }
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "导出失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }
    }
}
