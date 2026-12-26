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
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        [STAThread]
        static int Main(string[] args)
        {
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            UiTheme.EnsureAppDarkMode();

            bool selftest = false, preview = false, clearPersist = false;
            bool zh = System.Globalization.CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a.Equals("--selftest", StringComparison.OrdinalIgnoreCase)) selftest = true;
                else if (a.Equals("--preview", StringComparison.OrdinalIgnoreCase)) preview = true;
                else if (a.Equals("--clear-persist", StringComparison.OrdinalIgnoreCase)) clearPersist = true;
                else if (a.Equals("--en", StringComparison.OrdinalIgnoreCase)) zh = false;
                else if (a.Equals("--zh", StringComparison.OrdinalIgnoreCase)) zh = true;
            }

            if (selftest) return RunSelfTest(zh);
            if (clearPersist) return RunClearPersistCli(zh);

            ErrorReporter.InstallGlobalHandlers(zh);
            Application.AddMessageFilter(new WheelGuardFilter());
            Application.Run(new V3MainForm(preview, zh, true));
            return 0;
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
                using (var f3 = new V3MainForm(true, zh, true)) { f3.CreateControl(); f3.Size = new System.Drawing.Size(960, 640); }
                Console.WriteLine("SELFTEST_PASS: ViperConfig 3 " + ErrorReporter.APP_VERSION + " standalone passed.");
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
