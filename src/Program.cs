using System;
using System.IO;
using System.Windows.Forms;

namespace PCUsageCheck
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            // 自检模式：PCUsageCheck.exe --selftest <输出目录>（不显示界面，仅用于验证数据读取与导出）
            if (args != null && args.Length >= 2 && args[0] == "--selftest")
            {
                try { SelfTest.Run(args[1]); }
                catch (Exception ex)
                {
                    try { File.WriteAllText(Path.Combine(args[1], "selftest_error.txt"), ex.ToString()); } catch { }
                }
                return;
            }

            int tab = 0;
            if (args != null && args.Length >= 2 && args[0] == "--tab") int.TryParse(args[1], out tab);

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs e)
            {
                MessageBox.Show("程序发生错误：" + e.Exception.Message, "电脑使用痕迹检查", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            try { Application.Run(new MainForm(tab)); }
            catch (Exception ex)
            {
                MessageBox.Show("程序启动失败：" + ex.Message, "电脑使用痕迹检查", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
