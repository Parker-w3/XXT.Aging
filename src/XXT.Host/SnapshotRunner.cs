using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using XXT.Application;
using XXT.Data;
using XXT.Domain;
using XXT.Infrastructure;
using XXT.UI.Dialogs;
using XXT.UI.Forms;

namespace XXT.Host
{
    /// <summary>
    /// 离线界面快照工具：用独立临时数据库初始化演示数据，逐页渲染界面并输出 PNG，
    /// 便于验收与回归对比。用法：XXT.Aging.exe --snapshot
    /// </summary>
    internal static class SnapshotRunner
    {
        public static void Run()
        {
            var exeDir = AppPaths.BaseDir;
            var outDir = Path.Combine(exeDir, "preview");
            var tempRoot = Path.Combine(Path.GetTempPath(), "xxt_snapshot_data");
            var log = new List<string>();
            var allLogs = new List<string>();
            Logger.LogWritten += delegate(string line) { try { lock (allLogs) allLogs.Add(line); } catch { } };
            try
            {
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
                Directory.CreateDirectory(tempRoot);
                Directory.CreateDirectory(outDir);
                AppPaths.BaseDir = tempRoot;

                var services = AppServices.Create();
                SeedRecords(services);
                SeedAlarms(services);

                string error;
                var admin = services.Auth.ValidateLogin("admin", "123456", out error);
                if (admin == null)
                {
                    File.WriteAllText(Path.Combine(outDir, "snapshot_log.txt"), "登录失败: " + error);
                    return;
                }

                // 登录页
                var login = new LoginForm(services.Auth, services.Settings)
                {
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(60, 60)
                };
                login.Show();
                System.Windows.Forms.Application.DoEvents();
                Capture(login, Path.Combine(outDir, "00_login.png"), log);
                login.Hide();

                // 主界面
                services.Engine.PreloadDemo();
                for (var i = 0; i < 6; i++) services.Engine.TickOnce();

                var main = new MainForm(services, admin)
                {
                    SuppressInitialFullscreen = true,
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(30, 30),
                    Size = new Size(1440, 900)
                };
                main.Show();
                System.Windows.Forms.Application.DoEvents();
                for (var i = 0; i < 4; i++)
                {
                    services.Engine.TickOnce();
                    System.Windows.Forms.Application.DoEvents();
                    Thread.Sleep(50);
                }
                Capture(main, Path.Combine(outDir, "01_dashboard.png"), log);

                var pages = new[]
                {
                    new[] { "recipes", "02_recipes.png" },
                    new[] { "devices", "03_devices.png" },
                    new[] { "reports", "04_reports.png" },
                    new[] { "alarms", "05_alarms.png" },
                    new[] { "debug", "06_debug.png" },
                    new[] { "users", "07_users.png" },
                    new[] { "settings", "08_settings.png" },
                    new[] { "dashboard", "09_dashboard_live.png" }
                };
                foreach (var page in pages)
                {
                    main.SelectPage(page[0]);
                    System.Windows.Forms.Application.DoEvents();
                    Thread.Sleep(180);
                    System.Windows.Forms.Application.DoEvents();
                    Capture(main, Path.Combine(outDir, page[1]), log);
                }

                // 通道布局验收：切换为 1 库位 × 2 行 × 4 列，验证界面按配置重排
                services.Settings.Set("CabinetCount", "1");
                services.Settings.Set("SlotRows", "2");
                services.Settings.Set("SlotCols", "4");
                services.Engine.ReloadLayout();
                services.Engine.PreloadDemo();
                for (var i = 0; i < 3; i++)
                {
                    services.Engine.TickOnce();
                    System.Windows.Forms.Application.DoEvents();
                    Thread.Sleep(60);
                }
                main.SelectPage("dashboard");
                System.Windows.Forms.Application.DoEvents();
                Thread.Sleep(150);
                System.Windows.Forms.Application.DoEvents();
                Capture(main, Path.Combine(outDir, "10_dashboard_layout_1x2x4.png"), log);

                // 弹窗外观验收
                using (var dlg = new RecipeEditDialog(services, null))
                {
                    dlg.Show();
                    System.Windows.Forms.Application.DoEvents();
                    Thread.Sleep(120);
                    System.Windows.Forms.Application.DoEvents();
                    Capture(dlg, Path.Combine(outDir, "11_dialog_recipe.png"), log);
                    dlg.Close();
                }
                // 23/24. 编辑已有 HUD 配方（步骤级限值/CAN 摘要）与步骤 CAN 指令弹窗
                try
                {
                    var hudForDialog = services.Recipes.GetAll(true).FirstOrDefault(r => (r.Name ?? string.Empty).Contains("HUD"));
                    if (hudForDialog != null)
                    {
                        using (var rdlg = new RecipeEditDialog(services, hudForDialog))
                        {
                            rdlg.Show();
                            System.Windows.Forms.Application.DoEvents();
                            Thread.Sleep(120);
                            System.Windows.Forms.Application.DoEvents();
                            Capture(rdlg, Path.Combine(outDir, "23_dialog_recipe_hud.png"), log);
                            rdlg.Close();
                        }
                        var stepCan = hudForDialog.Steps.FirstOrDefault(st => !string.IsNullOrEmpty(st.CanActionsJson) && st.CanActionsJson != "[]");
                        if (stepCan != null)
                        {
                            using (var cdlg = new CanActionsDialog(stepCan.CanActionsJson, "第 " + stepCan.Seq + " 步 · CAN 指令"))
                            {
                                cdlg.Show();
                                System.Windows.Forms.Application.DoEvents();
                                Thread.Sleep(120);
                                System.Windows.Forms.Application.DoEvents();
                                Capture(cdlg, Path.Combine(outDir, "24_dialog_can_actions.png"), log);
                                cdlg.Close();
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    log.Add("ERR 23_dialog_recipe_hud  " + ex.Message);
                }

                using (var udlg = new UserEditDialog(null))
                {
                    udlg.Show();
                    System.Windows.Forms.Application.DoEvents();
                    Thread.Sleep(120);
                    System.Windows.Forms.Application.DoEvents();
                    Capture(udlg, Path.Combine(outDir, "12_dialog_user.png"), log);
                    udlg.Close();
                }

                // 设备配置弹窗（Modbus TCP 示例设备）
                var modbusCfg = services.Devices.GetConfigs().FirstOrDefault(c => string.Equals(c.DriverType, "ModbusTcp", StringComparison.OrdinalIgnoreCase));
                using (var ddlg = new DeviceEditDialog(modbusCfg, services.Devices.DriverTypes))
                {
                    ddlg.Show();
                    System.Windows.Forms.Application.DoEvents();
                    Thread.Sleep(120);
                    System.Windows.Forms.Application.DoEvents();
                    Capture(ddlg, Path.Combine(outDir, "13_dialog_device.png"), log);
                    ddlg.Close();
                }

                // 新增设备弹窗（驱动类型下拉带备注 + 驱动说明随选择变化）
                using (var ndlg = new DeviceEditDialog(null, services.Devices.DriverTypes))
                {
                    ndlg.Show();
                    ndlg.SelectDriver("CanZlgCanFd");
                    System.Windows.Forms.Application.DoEvents();
                    Thread.Sleep(120);
                    System.Windows.Forms.Application.DoEvents();
                    Capture(ndlg, Path.Combine(outDir, "18_dialog_device_new.png"), log);
                    ndlg.Close();
                }

                // ---------- 库位分页 / 扫码上料 / 产品详情 验收快照 ----------
                // 恢复默认 2 库位 × 2 行 × 2 列
                services.Settings.Set("CabinetCount", "2");
                services.Settings.Set("SlotRows", "2");
                services.Settings.Set("SlotCols", "2");
                services.Engine.ReloadLayout();
                services.Engine.PreloadDemo();
                for (var i = 0; i < 3; i++)
                {
                    services.Engine.TickOnce();
                    System.Windows.Forms.Application.DoEvents();
                    Thread.Sleep(60);
                }
                main.SelectPage("dashboard");
                System.Windows.Forms.Application.DoEvents();
                Thread.Sleep(150);
                System.Windows.Forms.Application.DoEvents();

                // 14. 库位分页：切到库位 B 页（无滚动），并演示「无产品」「已禁用」两种位置状态的独立显示
                var dashboard = main.GetLoadedPage("dashboard") as XXT.UI.Pages.DashboardPage;
                if (dashboard != null)
                {
                    string stateMsg;
                    services.Engine.SetNoProduct(6, out stateMsg);
                    services.Engine.SetDisabled(7, out stateMsg);
                    services.Engine.TickOnce();
                    System.Windows.Forms.Application.DoEvents();
                    dashboard.ShowCabinetPage(1);
                    System.Windows.Forms.Application.DoEvents();
                    Thread.Sleep(150);
                    System.Windows.Forms.Application.DoEvents();
                    Capture(main, Path.Combine(outDir, "14_dashboard_page_b.png"), log);
                }

                // 15. 扫码上料：连续顺延模式，库位 B 连续上料 3 个 + 1 次重复条码拦截
                for (var i = 4; i < 8; i++) services.Engine.ResetChannel(i);
                services.Scan.SetMode(ScanMode.Sequential);
                string scanMsg;
                services.Scan.ScanPosition("B-01", "admin", out scanMsg);
                services.Scan.ScanProduct("SCAN2612250001", "admin", out scanMsg);
                services.Scan.ScanProduct("SCAN2612250001", "admin", out scanMsg);
                services.Scan.ScanProduct("SCAN2612250002", "admin", out scanMsg);
                services.Scan.ScanProduct("SCAN2612250003", "admin", out scanMsg);
                using (var scanDlg = new ScanDialog(services, "admin")
                {
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(260, 100)
                })
                {
                    scanDlg.Show();
                    System.Windows.Forms.Application.DoEvents();
                    Thread.Sleep(180);
                    System.Windows.Forms.Application.DoEvents();
                    Capture(scanDlg, Path.Combine(outDir, "15_dialog_scan.png"), log);
                    scanDlg.Close();
                }
                services.Engine.TickOnce();
                System.Windows.Forms.Application.DoEvents();
                if (dashboard != null)
                {
                    dashboard.ShowCabinetPage(1);
                    System.Windows.Forms.Application.DoEvents();
                    Thread.Sleep(150);
                    System.Windows.Forms.Application.DoEvents();
                    Capture(main, Path.Combine(outDir, "16_dashboard_scan_result.png"), log);
                }

                // 17. 产品详细数据弹窗（A1 运行中产品，含历史曲线与历史测试记录）
                try
                {
                    var a1Sn = services.Engine.GetChannelDetail(0).Channel.Sn;
                    var recordRepo = new SqliteRecordRepository(services.Db);
                    recordRepo.Add(new TestRecord
                    {
                        Sn = a1Sn,
                        Model = "XXT-65W",
                        RecipeName = "电源适配器高温老化",
                        Channel = "A1",
                        StartTime = DateTime.Now.AddDays(-1).AddHours(-2),
                        EndTime = DateTime.Now.AddDays(-1),
                        Result = TestResult.Fail,
                        MaxTemp = 71.2,
                        MinTemp = 61.0,
                        AvgTemp = 65.4,
                        DurationMinutes = 480,
                        Operator = "admin",
                        Remark = "上轮复测 · 峰值超限"
                    });
                }
                catch { }
                using (var detail = new ProductDetailDialog(services, 0)
                {
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(220, 80)
                })
                {
                    detail.Show();
                    System.Windows.Forms.Application.DoEvents();
                    Thread.Sleep(180);
                    System.Windows.Forms.Application.DoEvents();
                    Capture(detail, Path.Combine(outDir, "17_dialog_product_detail.png"), log);
                    detail.Close();
                }

                // 19. 产品数据 CSV 查看与勾选列绘图：启动演示通道产生采样，打开数据报表查看历史 CSV
                try
                {
                    services.Settings.Set("CabinetCount", "2");
                    services.Settings.Set("SlotRows", "2");
                    services.Settings.Set("SlotCols", "2");
                    services.Engine.ReloadLayout();
                    for (var i = 0; i < services.Engine.ChannelCount; i++) services.Engine.ResetChannel(i);
                    var enabledRecipes = services.Recipes.GetEnabled();
                    var csvRecipeId = enabledRecipes.Count > 0 ? enabledRecipes[0].Id : 0;
                    if (csvRecipeId > 0)
                    {
                        services.Engine.StartChannel(0, "CSVDEMO0001", csvRecipeId, "admin");
                        for (var i = 0; i < 12; i++)
                        {
                            Thread.Sleep(130);
                            services.Engine.TickOnce();
                            services.Engine.SampleProductDataNow();
                            System.Windows.Forms.Application.DoEvents();
                        }
                        main.SelectPage("reports");
                        System.Windows.Forms.Application.DoEvents();
                        Thread.Sleep(150);
                        System.Windows.Forms.Application.DoEvents();
                        var reportPage = main.GetLoadedPage("reports") as XXT.UI.Pages.ReportPage;
                        if (reportPage != null)
                        {
                            var csvDir = services.Settings.CsvDirectory;
                            var demoCsv = Directory.Exists(csvDir)
                                ? Directory.GetFiles(csvDir, "CSVDEMO0001*.csv").OrderByDescending(f => File.GetLastWriteTime(f)).FirstOrDefault()
                                : null;
                            if (!string.IsNullOrEmpty(demoCsv)) reportPage.LoadCsvFile(demoCsv, false);
                            reportPage.SelectCsvColumns("实测温度(℃)", "电池电压(V)", "产品温度(℃)");
                            reportPage.Refresh();
                            System.Windows.Forms.Application.DoEvents();
                            Thread.Sleep(150);
                            System.Windows.Forms.Application.DoEvents();
                            Capture(main, Path.Combine(outDir, "19_report_csv_view.png"), log);
                        }
                    }
                }
                catch (Exception ex)
                {
                    log.Add("ERR 19_report_csv_view  " + ex.Message);
                }

                // 20. 系统设置-数据维护：CSV 保存目录与采样间隔（滚动到卡片底部）
                try
                {
                    main.SelectPage("settings");
                    System.Windows.Forms.Application.DoEvents();
                    var settingsPage = main.GetLoadedPage("settings") as XXT.UI.Pages.SettingsPage;
                    var scroll = settingsPage == null ? null : settingsPage.Controls.Find("_scroll", true).FirstOrDefault() as Panel;
                    if (scroll != null)
                    {
                        scroll.AutoScrollPosition = new Point(0, scroll.DisplayRectangle.Height);
                        System.Windows.Forms.Application.DoEvents();
                        Thread.Sleep(150);
                        System.Windows.Forms.Application.DoEvents();
                        Capture(main, Path.Combine(outDir, "20_settings_data.png"), log);
                    }
                }
                catch (Exception ex)
                {
                    log.Add("ERR 20_settings_data  " + ex.Message);
                }

                // 21. MES 对接逻辑与交互记录：展示当前触发逻辑与最近一次扫码/校验调用记录
                try
                {
                    using (var mesDlg = new MesLogDialog(services)
                    {
                        StartPosition = FormStartPosition.Manual,
                        Location = new Point(180, 80)
                    })
                    {
                        mesDlg.Show();
                        System.Windows.Forms.Application.DoEvents();
                        Thread.Sleep(180);
                        System.Windows.Forms.Application.DoEvents();
                        Capture(mesDlg, Path.Combine(outDir, "21_mes_log.png"), log);
                        mesDlg.Close();
                    }
                }
                catch (Exception ex)
                {
                    log.Add("ERR 21_mes_log  " + ex.Message);
                }

                // 22. 通道悬浮气泡：展示条码、电源电压电流、CAN 回读与最近一次 CAN 交互留存等
                try
                {
                    for (var i = 0; i < services.Engine.ChannelCount; i++) services.Engine.ResetChannel(i);
                    var hudRecipe = services.Recipes.GetEnabled().FirstOrDefault(r => (r.Name ?? string.Empty).Contains("HUD"));
                    if (hudRecipe != null)
                    {
                        services.Engine.StartChannel(0, "HUDDEMO0001", hudRecipe.Id, "admin");
                        for (var i = 0; i < 8; i++)
                        {
                            services.Engine.TickOnce();
                            System.Windows.Forms.Application.DoEvents();
                            Thread.Sleep(60);
                        }
                        var bubbleDetail = services.Engine.GetChannelDetail(0);
                        if (bubbleDetail != null && bubbleDetail.Channel != null)
                        {
                            using (var bubble = new XXT.UI.ChannelHoverBubble())
                            {
                                bubble.UpdateData(bubbleDetail.Channel, bubbleDetail);
                                bubble.ShowAt(new Point(640, 380));
                                System.Windows.Forms.Application.DoEvents();
                                Thread.Sleep(120);
                                System.Windows.Forms.Application.DoEvents();
                                Capture(bubble, Path.Combine(outDir, "22_channel_bubble.png"), log);
                                bubble.Close();
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    log.Add("ERR 22_channel_bubble  " + ex.Message);
                }

                // 25. 暂停状态：库位按钮变为「继续本库位」，暂停卡片醒目显示，顶部运行通道计数包含暂停
                try
                {
                    services.Settings.Set("CabinetCount", "2");
                    services.Settings.Set("SlotRows", "2");
                    services.Settings.Set("SlotCols", "2");
                    services.Engine.ReloadLayout();
                    services.Engine.PreloadDemo();
                    for (var i = 0; i < 4; i++)
                    {
                        services.Engine.TickOnce();
                        System.Windows.Forms.Application.DoEvents();
                        Thread.Sleep(50);
                    }
                    int pausedSnapshotCount;
                    services.Engine.PauseCabinet(0, out pausedSnapshotCount);
                    services.Engine.TickOnce();
                    main.SelectPage("dashboard");
                    System.Windows.Forms.Application.DoEvents();
                    var dashPaused = main.GetLoadedPage("dashboard") as XXT.UI.Pages.DashboardPage;
                    if (dashPaused != null) dashPaused.ShowCabinetPage(0);
                    System.Windows.Forms.Application.DoEvents();
                    Thread.Sleep(160);
                    System.Windows.Forms.Application.DoEvents();
                    Capture(main, Path.Combine(outDir, "25_dashboard_paused.png"), log);
                }
                catch (Exception ex)
                {
                    log.Add("ERR 25_dashboard_paused  " + ex.Message);
                }

                // 26. 产能统计页（记录查询/导出独立页面）
                try
                {
                    main.SelectPage("capacity");
                    System.Windows.Forms.Application.DoEvents();
                    Thread.Sleep(180);
                    System.Windows.Forms.Application.DoEvents();
                    Capture(main, Path.Combine(outDir, "26_capacity_page.png"), log);
                }
                catch (Exception ex)
                {
                    log.Add("ERR 26_capacity_page  " + ex.Message);
                }

                // 27. 通道数量多（1 库位 4×8=32 路）：保持最小可读卡片尺寸并出现滚动条
                try
                {
                    services.Settings.Set("CabinetCount", "1");
                    services.Settings.Set("SlotRows", "4");
                    services.Settings.Set("SlotCols", "8");
                    services.Engine.ReloadLayout();
                    services.Engine.PreloadDemo();
                    for (var i = 0; i < 3; i++)
                    {
                        services.Engine.TickOnce();
                        System.Windows.Forms.Application.DoEvents();
                        Thread.Sleep(40);
                    }
                    main.SelectPage("dashboard");
                    System.Windows.Forms.Application.DoEvents();
                    Thread.Sleep(180);
                    System.Windows.Forms.Application.DoEvents();
                    Capture(main, Path.Combine(outDir, "27_dashboard_layout_4x8.png"), log);
                }
                catch (Exception ex)
                {
                    log.Add("ERR 27_dashboard_layout_4x8  " + ex.Message);
                }

                // 28. 英文界面：切换语言后主界面与导航
                try
                {
                    services.Settings.Set("CabinetCount", "2");
                    services.Settings.Set("SlotRows", "2");
                    services.Settings.Set("SlotCols", "2");
                    services.Engine.ReloadLayout();
                    services.Engine.PreloadDemo();
                    for (var i = 0; i < 3; i++)
                    {
                        services.Engine.TickOnce();
                        System.Windows.Forms.Application.DoEvents();
                        Thread.Sleep(40);
                    }
                    main.SelectPage("dashboard");
                    System.Windows.Forms.Application.DoEvents();
                    main.SetLanguage("en");
                    System.Windows.Forms.Application.DoEvents();
                    Thread.Sleep(200);
                    System.Windows.Forms.Application.DoEvents();
                    Capture(main, Path.Combine(outDir, "28_dashboard_en.png"), log);
                }
                catch (Exception ex)
                {
                    log.Add("ERR 28_dashboard_en  " + ex.Message);
                }

                // 29-32. 英文界面：登录页、配方编辑、产品详情、扫码窗口
                try
                {
                    using (var enLogin = new LoginForm(services.Auth, services.Settings))
                    {
                        enLogin.StartPosition = FormStartPosition.Manual;
                        enLogin.Location = new Point(60, 60);
                        enLogin.Show();
                        System.Windows.Forms.Application.DoEvents();
                        Thread.Sleep(100);
                        System.Windows.Forms.Application.DoEvents();
                        Capture(enLogin, Path.Combine(outDir, "29_login_en.png"), log);
                        enLogin.Hide();
                    }
                    var enRecipe = services.Recipes.GetAll(true).FirstOrDefault(r => (r.Name ?? string.Empty).Contains("HUD"));
                    using (var enRecipeDlg = new RecipeEditDialog(services, enRecipe))
                    {
                        enRecipeDlg.Show();
                        System.Windows.Forms.Application.DoEvents();
                        Thread.Sleep(120);
                        System.Windows.Forms.Application.DoEvents();
                        Capture(enRecipeDlg, Path.Combine(outDir, "30_dialog_recipe_en.png"), log);
                        enRecipeDlg.Close();
                    }
                    using (var enDetail = new ProductDetailDialog(services, 0))
                    {
                        enDetail.Show();
                        System.Windows.Forms.Application.DoEvents();
                        Thread.Sleep(120);
                        System.Windows.Forms.Application.DoEvents();
                        Capture(enDetail, Path.Combine(outDir, "31_dialog_product_en.png"), log);
                        enDetail.Close();
                    }
                    using (var enScan = new ScanDialog(services, "admin"))
                    {
                        enScan.Show();
                        System.Windows.Forms.Application.DoEvents();
                        Thread.Sleep(120);
                        System.Windows.Forms.Application.DoEvents();
                        Capture(enScan, Path.Combine(outDir, "32_dialog_scan_en.png"), log);
                        enScan.Close();
                    }
                }
                catch (Exception ex)
                {
                    log.Add("ERR 29-32 en dialogs  " + ex.Message);
                }

                // 33-41. 英文界面：全部功能页与弹窗 + 运行时文本审计
                var audit = new List<string>();
                try
                {
                    var enPages = new[]
                    {
                        new[] { "recipes", "33_recipes_en.png" },
                        new[] { "devices", "34_devices_en.png" },
                        new[] { "capacity", "35_capacity_en.png" },
                        new[] { "reports", "36_reports_en.png" },
                        new[] { "alarms", "37_alarms_en.png" },
                        new[] { "debug", "38_debug_en.png" },
                        new[] { "users", "39_users_en.png" },
                        new[] { "settings", "40_settings_en.png" }
                    };
                    foreach (var page in enPages)
                    {
                        main.SelectPage(page[0]);
                        System.Windows.Forms.Application.DoEvents();
                        Thread.Sleep(180);
                        System.Windows.Forms.Application.DoEvents();
                        Capture(main, Path.Combine(outDir, page[1]), log);
                        AuditControls(main, page[0], audit);
                    }
                    using (var d = new UserEditDialog(null))
                    {
                        d.Show(); System.Windows.Forms.Application.DoEvents(); Thread.Sleep(100); System.Windows.Forms.Application.DoEvents();
                        AuditControls(d, "UserEditDialog", audit);
                        Capture(d, Path.Combine(outDir, "41_dialog_user_en.png"), log);
                        d.Close();
                    }
                    using (var d = new DeviceEditDialog(null, services.Devices.DriverTypes))
                    {
                        d.Show(); System.Windows.Forms.Application.DoEvents(); Thread.Sleep(100); System.Windows.Forms.Application.DoEvents();
                        AuditControls(d, "DeviceEditDialog", audit);
                        Capture(d, Path.Combine(outDir, "42_dialog_device_en.png"), log);
                        d.Close();
                    }
                    var enHud = services.Recipes.GetAll(true).FirstOrDefault(r => (r.Name ?? string.Empty).Contains("HUD"));
                    if (enHud != null)
                    {
                        var stepCan = enHud.Steps.FirstOrDefault(st => !string.IsNullOrEmpty(st.CanActionsJson) && st.CanActionsJson != "[]");
                        if (stepCan != null)
                        {
                            using (var d = new CanActionsDialog(stepCan.CanActionsJson, Localization.Tr("第 " + stepCan.Seq + " 步 · CAN 指令")))
                            {
                                d.Show(); System.Windows.Forms.Application.DoEvents(); Thread.Sleep(100); System.Windows.Forms.Application.DoEvents();
                                AuditControls(d, "CanActionsDialog", audit);
                                Capture(d, Path.Combine(outDir, "43_dialog_can_actions_en.png"), log);
                                d.Close();
                            }
                            using (var d = new LimitsDialog(enHud, Localization.Tr("第 " + stepCan.Seq + " 步 · 判定限值")))
                            {
                                d.Show(); System.Windows.Forms.Application.DoEvents(); Thread.Sleep(100); System.Windows.Forms.Application.DoEvents();
                                AuditControls(d, "LimitsDialog", audit);
                                Capture(d, Path.Combine(outDir, "44_dialog_limits_en.png"), log);
                                d.Close();
                            }
                        }
                    }
                    // 运行日志英文残留审计
                    main.SelectPage("dashboard");
                    System.Windows.Forms.Application.DoEvents();
                    var logSnap = services.Engine.CurrentSnapshot();
                    if (logSnap != null && logSnap.RecentRunLogs != null)
                    {
                        foreach (var rl in logSnap.RecentRunLogs)
                        {
                            var tr = Localization.Tr(rl.Message ?? string.Empty);
                            if (HasCjk(tr)) audit.Add("LOG | " + tr);
                        }
                    }
                }
                catch (Exception ex)
                {
                    log.Add("ERR 33-44 en pages  " + ex.Message);
                }
                // 全量运行日志英文残留审计（含启动、设备打开、轮询、启停、MES 等全部日志）
                try
                {
                    lock (allLogs)
                    {
                        foreach (var raw in allLogs)
                        {
                            var tr = Localization.TrLogLine(raw);
                            if (HasCjk(tr)) audit.Add("RAWFLOG | " + tr);
                        }
                    }
                }
                catch { }
                try { File.WriteAllLines(Path.Combine(outDir, "en_audit.txt"), audit.Distinct().ToArray()); } catch { }

                main.SuppressCloseConfirm = true;
                main.Close();
                login.Close();
                services.Shutdown();

                log.Insert(0, "快照输出目录: " + outDir);
                File.WriteAllLines(Path.Combine(outDir, "snapshot_log.txt"), log.ToArray());
            }
            catch (Exception ex)
            {
                var text = new List<string> { "快照失败: " + ex };
                text.AddRange(log);
                try { File.WriteAllLines(Path.Combine(outDir, "snapshot_log.txt"), text.ToArray()); } catch { }
            }
            finally
            {
                try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true); } catch { }
            }
        }

        private static void SeedRecords(AppServices services)
        {
            var repo = new SqliteRecordRepository(services.Db);
            var rnd = new Random(20261225);
            var now = DateTime.Now;
            for (var i = 0; i < 32; i++)
            {
                var pass = i % 7 != 0 && i % 11 != 0;
                var isSecond = i % 2 == 1;
                var avg = isSecond ? 44.6 + rnd.NextDouble() * 0.8 : 64.4 + rnd.NextDouble() * 0.9;
                if (!pass) avg += isSecond ? 2.6 : 3.2;
                var start = now.Date.AddHours(8).AddMinutes(i * 13);
                if (start > now.AddMinutes(-30)) start = now.AddMinutes(-((40 - i) * 9));
                var minutes = isSecond ? 240 : 480;
                repo.Add(new TestRecord
                {
                    Sn = "XXT" + now.ToString("yyMMdd") + "A" + (i + 1).ToString("000"),
                    Model = isSecond ? "XXT-120W" : "XXT-65W",
                    RecipeName = isSecond ? "工业电源模块恒温老化" : "电源适配器高温老化",
                    Channel = "A" + (i % 4 + 1),
                    StartTime = start,
                    EndTime = start.AddMinutes(minutes + rnd.Next(-6, 6)),
                    Result = pass ? TestResult.Pass : TestResult.Fail,
                    MaxTemp = Math.Round(avg + 1.5, 1),
                    MinTemp = Math.Round(avg - 1.3, 1),
                    AvgTemp = Math.Round(avg, 1),
                    DurationMinutes = minutes,
                    Operator = i % 3 == 0 ? "admin" : "自动",
                    Remark = "演示压缩 ×120"
                });
            }
        }

        private static void SeedAlarms(AppServices services)
        {
            services.Alarms.Raise(AlarmLevel.Warning, "温箱 1#", "温度波动超出阈值：目标 65.0℃，实际 68.4℃");
            services.Alarms.Raise(AlarmLevel.Error, "通道 A3", "通道 A3（XXT261225A305）超温报警，已自动停止测试");
            var info = services.Alarms.Raise(AlarmLevel.Info, "MES", "模拟 MES 连接成功，工位 AGING-01 已上线");
            services.Alarms.Raise(AlarmLevel.Warning, "直流电源 1#", "输出电压偏差 0.35V，超出允许范围");
            services.Alarms.Acknowledge(info.Id, "admin");
        }

        private static bool HasCjk(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            foreach (var ch in text) if (ch >= 0x4e00 && ch <= 0x9fff) return true;
            return false;
        }

        private static void AuditControls(Control root, string prefix, List<string> audit)
        {
            if (root == null) return;
            try
            {
                if (!string.IsNullOrEmpty(root.Text) && HasCjk(root.Text)) audit.Add(prefix + " | Text | " + root.Text.Replace("\r\n", " / ").Replace("\n", " / "));
                var cb = root as ComboBox;
                if (cb != null) foreach (var it in cb.Items) { var s = it as string; if (s != null && HasCjk(s)) audit.Add(prefix + " | Combo | " + s); }
                var gv = root as DataGridView;
                if (gv != null)
                {
                    foreach (DataGridViewColumn col in gv.Columns)
                    {
                        if (HasCjk(col.HeaderText)) audit.Add(prefix + " | Header | " + col.HeaderText);
                        var cc = col as DataGridViewComboBoxColumn;
                        if (cc != null) foreach (var it in cc.Items) { var s = it as string; if (s != null && HasCjk(s)) audit.Add(prefix + " | ComboCol | " + s); }
                    }
                }
                foreach (Control c in root.Controls) AuditControls(c, prefix, audit);
            }
            catch { }
        }

        private static void Capture(Form form, string file, List<string> log)
        {
            try
            {
                form.Refresh();
                System.Windows.Forms.Application.DoEvents();
                using (var bitmap = new Bitmap(form.Width, form.Height))
                {
                    form.DrawToBitmap(bitmap, new Rectangle(0, 0, form.Width, form.Height));
                    bitmap.Save(file, ImageFormat.Png);
                }
                log.Add("OK  " + Path.GetFileName(file) + "  " + new FileInfo(file).Length / 1024 + " KB");
            }
            catch (Exception ex)
            {
                log.Add("ERR " + Path.GetFileName(file) + "  " + ex.Message);
            }
        }
    }
}
