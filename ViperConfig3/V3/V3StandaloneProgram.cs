// ============================================================================
// ViperConfig 3 · Razer Viper V3 Pro 独立单型号离线控制台入口 (OpenV3 Native)
// 直接复用 OpenMouseHub.V3 最新全部特性（统一滑杆/安全预设/5 项防呆/非阻塞帧同步遥测）
// ============================================================================

using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using OpenMouseHub.Core;

namespace OpenMouseHub.V3
{
    static class V3StandaloneProgram
    {
        [STAThread]
        static int Main(string[] args)
        {
            UiTheme.EnablePerMonitorV2Dpi();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            UiTheme.EnsureAppDarkMode();

            bool selftest = false, preview = false, clearPersist = false, startInTray = false;
            bool zh = System.Globalization.CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a.Equals("--selftest", StringComparison.OrdinalIgnoreCase)) selftest = true;
                else if (a.Equals("--preview", StringComparison.OrdinalIgnoreCase)) preview = true;
                else if (a.Equals("--clear-persist", StringComparison.OrdinalIgnoreCase)) clearPersist = true;
                else if (a.Equals("--tray", StringComparison.OrdinalIgnoreCase) || a.Equals("--minimized", StringComparison.OrdinalIgnoreCase)) startInTray = true;
                else if (a.Equals("--en", StringComparison.OrdinalIgnoreCase)) zh = false;
                else if (a.Equals("--zh", StringComparison.OrdinalIgnoreCase)) zh = true;
            }

            if (selftest) return RunSelfTest(zh);
            if (clearPersist) return RunClearPersistCli(zh);

            ErrorReporter.InstallGlobalHandlers(zh);
            Application.AddMessageFilter(new WheelGuardFilter());
            int _c1, _c2; FirmwareManager.CleanAllUpdaterTempResidue(null, out _c1, out _c2);

            if (!preview && !RunStartupHardwareGateIfNeeded(zh))
                return 0;

            Application.Run(new V3MainForm(preview, zh, true, startInTray));
            return 0;
        }

        static bool RunStartupHardwareGateIfNeeded(bool zh)
        {
            UiPrefs prefs = UiPrefs.Load();
            UiTheme.ApplyAccent(System.Drawing.Color.FromArgb(prefs.AccentRgb), prefs.BorderTintPct);
            UiTheme.AnimationsEnabled = prefs.EnableUiAnimations;

            // 已有本机有效签名认证记录的老用户直接秒进主界面（0ms 不阻塞启动），
            // 换插新鼠标/异常鼠标由主界面后台异步读快照后的 CheckRuntimeNewDeviceGate() 自动拦截！
            if (prefs.HasAnyVerifiedDevice()) return true;

            using (var dlg = new HardwareGateDialog(
                "ViperConfig 3",
                "Razer Viper V3 Pro",
                "PID=0x00C0",
                zh ? ViperTransport.FLASH_DISCLAIMER_ZH : ViperTransport.FLASH_DISCLAIMER_EN,
                zh,
                false,
                "OpenMouseHub.app_icon.png",
                () => {
                    var wl = ViperTransport.VerifyGenuineHardwareForFlashing(zh);
                    return new HardwareGateCheckResult
                    {
                        Passed = wl.Passed,
                        HasWirelessDonglePlugged = wl.HasWirelessDonglePlugged,
                        DeviceHash = wl.DetectedDeviceHash,
                        Headline = wl.Headline,
                        ReportText = wl.BuildReportText(zh)
                    };
                }))
            {
                if (dlg.ShowDialog() == DialogResult.OK && !string.IsNullOrEmpty(dlg.VerifiedDeviceHash))
                {
                    prefs.AddVerifiedDevice(dlg.VerifiedDeviceHash);
                    prefs.Save();
                    return true;
                }
                return false;
            }
        }

        static int RunClearPersistCli(bool zh)
        {
            bool anyOk = false;
            try
            {
                foreach (var d in ViperTransport.Discover(zh))
                    using (var tr = new ViperTransport())
                        if (tr.Open(d) && tr.ClearPersistAndRestoreStock()) anyOk = true;
            }
            catch { }
            string msg = anyOk
                ? (zh ? "✓ 已在检测到的 Viper V3 Pro 上清空 Flash 持久槽并恢复原厂基线！建议拔线断电 5 秒重启。" : "✓ Cleared OpenV3 Flash persist! Power-cycle 5s.")
                : (zh ? "未检测到在线的 Viper V3 Pro，请连接或轻晃唤醒鼠标后重试。" : "No online Viper V3 Pro cleared.");
            Console.WriteLine(msg);
            MessageBox.Show(msg, "ViperConfig 3 --clear-persist", MessageBoxButtons.OK, anyOk ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            return anyOk ? 0 : 1;
        }

        static int RunSelfTest(bool zh)
        {
            try
            {
                if (!ViperTransport.IsSupportedV3Pid(0x00C0) || !ViperTransport.IsSupportedV3Pid(0x00C1) || !ViperTransport.IsSupportedV3Pid(0x00B3) || !ViperTransport.IsSupportedV3Pid(0x00A4))
                    throw new Exception("V3 PID matrix fail");
                if (ViperTransport.NormalizeDpi(50000) != 35000) throw new Exception("V3 35K clamp fail");
                // b05:44[6] 极性断言：原厂空槽应为 0x45 (bit6=1, 关降档)；DownshiftDisabled=true -> 0x45，false -> 0x05
                var tStock = new SensorTelemetry();
                ViperTransport.SyncTelemetryFromPersist(tStock, new OpenV3PersistConfig());
                if (tStock.CpiDownshift != 1 || tStock.Reg5_44 != 0x45)
                    throw new Exception("V3 stock empty persist must report CpiDownshift=1 (Disabled) and Reg5_44=0x45");
                var tOff = new SensorTelemetry();
                ViperTransport.SyncTelemetryFromPersist(tOff, new OpenV3PersistConfig { Valid = true, EnableMask = OpenV3PersistConfig.MASK_DOWNSHIFT, DownshiftDisabled = true });
                if (tOff.CpiDownshift != 1 || tOff.Reg5_44 != 0x45)
                    throw new Exception("V3 DownshiftDisabled=true must set bit6=1 (0x45)");
                var tOn = new SensorTelemetry();
                ViperTransport.SyncTelemetryFromPersist(tOn, new OpenV3PersistConfig { Valid = true, EnableMask = OpenV3PersistConfig.MASK_DOWNSHIFT, DownshiftDisabled = false });
                if (tOn.CpiDownshift != 0 || tOn.Reg5_44 != 0x05)
                    throw new Exception("V3 DownshiftDisabled=false must clear bit6=0 (0x05)");
                using (var f3 = new V3MainForm(true, zh, true))
                {
                    f3.CreateControl();
                    // 多缩放倍率 + 宽/窄窗口自适应布局压力自检
                    float[] testScales = new[] { 1.0f, 1.25f, 1.5f, 1.75f, 2.0f };
                    foreach (float sc in testScales)
                    {
                        UiTheme.DpiScale = sc;
                        f3.Size = new System.Drawing.Size((int)(960 * sc), (int)(660 * sc));
                        f3.RunLayoutAuditForScale(sc);
                    }
                    UiTheme.DpiScale = 1.0f;
                }
                Console.WriteLine("SELFTEST_PASS: ViperConfig 3 " + ErrorReporter.APP_VERSION + " standalone + multi-DPI layout audit passed.");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("SELFTEST_FAIL: " + ex);
                return 1;
            }
        }
    }
}
