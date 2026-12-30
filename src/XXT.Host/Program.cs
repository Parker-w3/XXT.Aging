using System;
using System.Threading;
using System.Windows.Forms;
using XXT.Application;
using XXT.Domain;
using XXT.Infrastructure;
using XXT.UI.Forms;

namespace XXT.Host
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            System.Windows.Forms.Application.EnableVisualStyles();
            System.Windows.Forms.Application.SetCompatibleTextRenderingDefault(false);

            if (args != null && args.Length > 0 && string.Equals(args[0], "--snapshot", StringComparison.OrdinalIgnoreCase))
            {
                SnapshotRunner.Run();
                return 0;
            }
            if (args != null && args.Length > 0 && string.Equals(args[0], "--selftest", StringComparison.OrdinalIgnoreCase))
            {
                return SelfTestRunner.Run();
            }

            bool createdNew;
            using (var mutex = new Mutex(true, "XXT.Aging.TestSystem.SingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show(Localization.Tr("XXT 老化测试系统已在运行中。"), Localization.Tr("提示"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 0;
                }

                System.Windows.Forms.Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                System.Windows.Forms.Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
                {
                    Logger.Error("未处理的界面异常", e.Exception);
                    MessageBox.Show(Localization.Tr("程序发生异常：") + e.Exception.Message, Localization.T("XXT 老化测试系统"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                };
                AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
                {
                    Logger.Error("未处理的异常: " + e.ExceptionObject);
                };

                RunApplication();
            }
            return 0;
        }

        private static void RunApplication()
        {
            Logger.Info("XXT 老化测试系统启动。");
            var services = AppServices.Create();
            try { Localization.Language = services.Settings.Get("Language", "zh"); } catch { }
            try
            {
                while (true)
                {
                    using (var login = new LoginForm(services.Auth, services.Settings))
                    {
                        if (login.ShowDialog() != DialogResult.OK) break;
                        using (var main = new MainForm(services, login.AuthenticatedUser))
                        {
                            var result = main.ShowDialog();
                            if (result == DialogResult.Retry) continue;
                            break;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error("程序运行异常", ex);
                MessageBox.Show(Localization.Tr("程序运行异常：") + ex.Message, Localization.T("XXT 老化测试系统"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                services.Shutdown();
                Logger.Info("XXT 老化测试系统退出。");
            }
        }
    }
}
