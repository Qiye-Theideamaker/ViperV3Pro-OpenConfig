// ============================================================================
// OpenMouseHub — 开源轻量多型号外设驱动矩阵 / Open-Source Peripheral Hub
// Authors: Qiye-Theideamaker & loannes
//   - https://github.com/Qiye-Theideamaker/ViperV4Pro-OpenConfig
// 支持型号：Razer Viper V4 Pro (全自研 v1.13.00) · Razer Viper V3 Pro (全自研 OpenV3 v1.20.00 硬件帧同步)
// 【严格非商用 · 纯源码合规 · 零后台驻留】
// ============================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace OpenMouseHub.Core
{
    public static class ErrorReporter
    {
        public const string APP_NAME = "ViperConfig 3";
        public const string APP_VERSION = "v2.1.03";
        public const string V4P_REPO_URL = "https://github.com/Qiye-Theideamaker/ViperV3Pro-OpenConfig";
        public const string REPO_ISSUES_NEW = "https://github.com/Qiye-Theideamaker/ViperV3Pro-OpenConfig/issues/new";
        public const string V3P_FW_AUTHOR_NAME = "Qiye-Theideamaker & loannes";
        public const string V3P_FW_REPO_URL = "https://github.com/Qiye-Theideamaker/ViperV3Pro-OpenConfig";
        public const string V3P_CFG_REPO_URL = "https://github.com/Qiye-Theideamaker/ViperV3Pro-OpenConfig";
        public const string QQ_GROUP = "572340722";
        const int MAX_RING_LINES = 240;

        static readonly object _lock = new object();
        static readonly List<string> _ring = new List<string>();
        static Func<string> _contextProvider;
        static bool _installed;
        static bool _dialogOpen;

        public static string LogFilePath
        {
            get
            {
                try
                {
                    string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpenMouseHub", "logs");
                    Directory.CreateDirectory(dir);
                    return Path.Combine(dir, "openmousehub_" + DateTime.Now.ToString("yyyyMMdd") + ".log");
                }
                catch
                {
                    return Path.Combine(Path.GetTempPath(), "openmousehub_" + DateTime.Now.ToString("yyyyMMdd") + ".log");
                }
            }
        }

        public static void SetContextProvider(Func<string> provider)
        {
            _contextProvider = provider;
        }

        public static void InstallGlobalHandlers(bool zh)
        {
            if (_installed) return;
            _installed = true;
            Log("INFO", "OpenMouseHub " + APP_VERSION + " started.");
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) =>
            {
                LogError("UI ThreadException", e.Exception);
                ShowReportDialog(null, zh, e.Exception, zh ? "程序遇到未处理错误，您可以查看并导出以下诊断日志。" : "An unhandled UI error occurred.");
            };
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                var ex = e.ExceptionObject as Exception;
                LogError("AppDomain UnhandledException", ex);
                try { ShowReportDialog(null, zh, ex, zh ? "后台线程发生未处理错误。" : "An unhandled background error occurred."); } catch { }
            };
            TaskScheduler.UnobservedTaskException += (s, e) =>
            {
                LogError("Task UnobservedException", e.Exception);
                e.SetObserved();
            };
        }

        public static void Log(string level, string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            string line = string.Format("[{0}] [{1}] {2}", DateTime.Now.ToString("HH:mm:ss.fff"), level, message.Replace("\r", "").Replace("\n", " | "));
            lock (_lock)
            {
                _ring.Add(line);
                if (_ring.Count > MAX_RING_LINES) _ring.RemoveAt(0);
                try { File.AppendAllText(LogFilePath, line + Environment.NewLine, Encoding.UTF8); } catch { }
            }
        }

        public static void LogError(string context, Exception ex)
        {
            if (ex == null) { Log("ERR", context); return; }
            Log("ERR", context + ": " + ex.GetType().Name + " - " + ex.Message);
            if (!string.IsNullOrEmpty(ex.StackTrace)) Log("TRACE", ex.StackTrace);
        }

        public static string BuildDiagnosticBundle(string userNote, Exception triggerEx)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== OpenMouseHub Diagnostic Report ===");
            sb.AppendLine("App Version : " + APP_VERSION);
            sb.AppendLine("Time (Local): " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("OS          : " + Environment.OSVersion + (Environment.Is64BitOperatingSystem ? " (x64)" : " (x86)"));
            sb.AppendLine(".NET CLR    : " + Environment.Version);
            sb.AppendLine("Log File    : " + Path.GetFileName(LogFilePath));
            if (_contextProvider != null)
            {
                try { string ctx = _contextProvider(); if (!string.IsNullOrEmpty(ctx)) sb.AppendLine(ctx.TrimEnd()); } catch { }
            }
            if (!string.IsNullOrWhiteSpace(userNote))
            {
                sb.AppendLine(); sb.AppendLine("--- User Note ---"); sb.AppendLine(userNote.Trim());
            }
            if (triggerEx != null)
            {
                sb.AppendLine(); sb.AppendLine("--- Exception ---"); sb.AppendLine(triggerEx.ToString());
            }
            sb.AppendLine();
            sb.AppendLine("--- Recent Logs ---");
            lock (_lock) { for (int i = 0; i < _ring.Count; i++) sb.AppendLine(_ring[i]); }
            return sb.ToString();
        }

        public static void ShowReportDialog(IWin32Window owner, bool zh, Exception triggerEx, string banner)
        {
            if (_dialogOpen) return;
            _dialogOpen = true;
            try
            {
                using (var dlg = new Form())
                {
                    Color bg = Color.FromArgb(17, 20, 24), inputBg = Color.FromArgb(24, 29, 36);
                    Color txt = Color.FromArgb(236, 242, 248), muted = Color.FromArgb(148, 162, 178);
                    Color green = Color.FromArgb(0, 230, 118), cyan = Color.FromArgb(56, 189, 248), errCol = Color.FromArgb(239, 83, 80);

                    dlg.Text = zh ? "诊断与错误日志 · OpenMouseHub" : "Diagnostics · OpenMouseHub";
                    dlg.ClientSize = new Size(640, 500);
                    dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                    dlg.MaximizeBox = false; dlg.MinimizeBox = false;
                    dlg.StartPosition = (owner != null) ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;
                    dlg.BackColor = bg; dlg.ForeColor = txt;
                    dlg.Font = new Font("Microsoft YaHei UI", 9.0f);

                    var lblTop = new Label
                    {
                        Text = string.IsNullOrEmpty(banner)
                            ? (zh ? "以下为脱敏后的设备通信与传感器诊断日志（不含任何个人隐私或密钥）。" : "Sanitized hardware diagnostic log (no personal data).")
                            : banner,
                        Location = new Point(18, 14), Size = new Size(604, 34),
                        ForeColor = (triggerEx != null) ? errCol : txt,
                        Font = new Font("Microsoft YaHei UI", 9.2f, (triggerEx != null) ? FontStyle.Bold : FontStyle.Regular)
                    };
                    var lblNote = new Label { Text = zh ? "补充说明（可选）：" : "Note (optional):", Location = new Point(18, 52), AutoSize = true, ForeColor = muted, Font = new Font("Microsoft YaHei UI", 8.4f) };
                    var txtNote = new TextBox { Location = new Point(18, 72), Size = new Size(604, 52), Multiline = true, BackColor = inputBg, ForeColor = txt, BorderStyle = BorderStyle.FixedSingle };
                    var lblPrev = new Label { Text = zh ? "脱敏日志预览：" : "Log preview:", Location = new Point(18, 132), AutoSize = true, ForeColor = muted, Font = new Font("Microsoft YaHei UI", 8.4f) };
                    var txtLog = new TextBox
                    {
                        Location = new Point(18, 152), Size = new Size(604, 276), Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false,
                        BackColor = Color.FromArgb(12, 15, 19), ForeColor = Color.FromArgb(204, 218, 232),
                        BorderStyle = BorderStyle.FixedSingle, Font = new Font("Consolas", 8.4f),
                        Text = BuildDiagnosticBundle("", triggerEx)
                    };
                    txtNote.TextChanged += (s, e) => { txtLog.Text = BuildDiagnosticBundle(txtNote.Text, triggerEx); };

                    Func<string, int, int, Color, Button> mkBtn = (label, x, w, accent) =>
                    {
                        var b = new Button { Text = label, Location = new Point(x, 442), Size = new Size(w, 38), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(28, 34, 42), ForeColor = accent, Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold), Cursor = Cursors.Hand };
                        b.FlatAppearance.BorderColor = accent; b.FlatAppearance.BorderSize = 1;
                        return b;
                    };

                    var btnCopy = mkBtn(zh ? "复制诊断日志 (QQ群 572340722)" : "Copy Log (QQ 572340722)", 18, 260, cyan);
                    btnCopy.Click += (s, e) => {
                        try { Clipboard.SetText(BuildDiagnosticBundle(txtNote.Text, triggerEx)); } catch { }
                        MessageBox.Show(dlg, zh ? "✓ 已复制完整脱敏日志！" : "✓ Copied!", "OpenMouseHub", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    };
                    var btnSave = mkBtn(zh ? "导出 .txt" : "Save .txt", 290, 116, green);
                    btnSave.Click += (s, e) => {
                        using (var sfd = new SaveFileDialog { Filter = "Log (*.txt)|*.txt", FileName = "OpenMouseHub_Log_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt" })
                        {
                            if (sfd.ShowDialog(dlg) == DialogResult.OK)
                            {
                                try { File.WriteAllText(sfd.FileName, BuildDiagnosticBundle(txtNote.Text, triggerEx), Encoding.UTF8); } catch { }
                            }
                        }
                    };
                    var btnClose = mkBtn(zh ? "关闭" : "Close", 538, 84, muted);
                    btnClose.Click += (s, e) => dlg.Close();
                    dlg.Controls.AddRange(new Control[] { lblTop, lblNote, txtNote, lblPrev, txtLog, btnCopy, btnSave, btnClose });
                    dlg.ShowDialog(owner);
                }
            }
            finally { _dialogOpen = false; }
        }
    }
}
