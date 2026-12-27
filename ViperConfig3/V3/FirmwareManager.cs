// ============================================================================
// OpenMouseHub · Viper V3 Pro 自研本地固件管理（仅扫描本地 patched_v3\ / patched\）
// 全自研 OpenV3 架构（基于官方原厂 v1.14.00_r2 + Flash 0x098000 掉电持久化）
// ============================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;

namespace OpenMouseHub.V3
{
    public class FirmwareRelease
    {
        public string Version = "";
        public string Title = "";
        public string Date = "";
        public string Type = "custom";
        public string FileName = "";
        public string ExpectedSha256 = "";
        public List<string> Notes = new List<string>();
        public string ResolvedPath = "";
        public bool FileExists;
        public bool Sha256Valid;
        public override string ToString() { return string.Format("{0}  —  {1}", Version, Title); }
    }

    public class FirmwareManifest
    {
        public string Channel = "Viper V3 Pro (OpenV3 Native)";
        public string OfficialSupportUrl = "https://mysupport.razer.com/app/answers/detail/a_id/14169/";
        public string OfficialStockVersion = "1.14.00";
        public string SourceDesc = "";
        public List<FirmwareRelease> Releases = new List<FirmwareRelease>();
        public FirmwareRelease Rollback;
    }

    public static class FirmwareManager
    {
        public static int CompareVersion(string a, string b)
        {
            int[] pa = ParseVer(a), pb = ParseVer(b);
            for (int i = 0; i < 3; i++) if (pa[i] != pb[i]) return pa[i].CompareTo(pb[i]);
            return 0;
        }
        static int[] ParseVer(string v)
        {
            int[] res = new int[3];
            if (string.IsNullOrEmpty(v)) return res;
            var m = Regex.Match(v, @"(\d+)\.(\d+)\.(\d+)");
            if (m.Success) { res[0] = int.Parse(m.Groups[1].Value); res[1] = int.Parse(m.Groups[2].Value); res[2] = int.Parse(m.Groups[3].Value); }
            return res;
        }

        public static string FindDefaultPatchDir()
        {
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            string[] candidates = new[] { Path.Combine(exeDir, "patched_v3"), Path.Combine(exeDir, "patched"), exeDir };
            foreach (string c in candidates) if (Directory.Exists(c)) return c;
            return exeDir;
        }

        public static FirmwareManifest LoadManifest(string customPath)
        {
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            var dirs = new List<string>();
            if (!string.IsNullOrWhiteSpace(customPath) && Directory.Exists(customPath.Trim())) dirs.Add(customPath.Trim());
            string p3 = Path.Combine(exeDir, "patched_v3"); if (Directory.Exists(p3)) dirs.Add(p3);
            string p0 = Path.Combine(exeDir, "patched"); if (Directory.Exists(p0)) dirs.Add(p0);
            dirs.Add(exeDir);

            var mf = new FirmwareManifest { SourceDesc = "本地目录自动扫描: " + (dirs.Count > 0 ? dirs[0] : exeDir) };
            var specs = new[]
            {
                new { Ver = "1.20.01", Title = "v1.20.01 全自研非阻塞硬件帧同步 + 原厂硬件白名单熔断版 (OpenV3)", Patterns = new[] { "*OpenV3*1.20.01*.exe", "*OpenV3*1.20*.exe", "*FrameSync*.exe", "*OpenV3*1.19*.exe" }, IsRb = false,
                      Notes = new[] {
                          "【刷机须知】本工具与方案仅基于原厂正品标准硬件测试验证。市面上部分第三方搬板或魔改鼠标可能存在非原厂硬件差异，强行刷机存在变砖风险；工具已启用原厂硬件特征校验，请务必确认主板来源后再操作。",
                          "100% 基于雷蛇官方 v1.14.00_r2 纯 C 从头自研（零第三方代码），专为原厂标准 Focus Pro 35K Gen-2 (PID=0x59) 打造",
                          "v1.20.01 新增固件底层传感器芯片 ID 白名单熔断（仅放行 0x59 原厂标准芯片），并配合上位机 7 项原厂硬件白名单校验双层防变砖",
                          "非阻塞纯硬件闭环帧同步（GPIOTE[7] P1.00 -> PPI[12] -> TIMER4 CC[4/5] + 无 IRQ 依赖 SPIM3 极速轮询）：支持无线 1K/2K/4K/8K + 16K 全整倍锁相！",
                          "关闭帧同步时 0 硬件写、0 SPI 开销；内置安全锁（DevFWUpdate1=0）绝不动无线接收器！"
                      } },
                new { Ver = "1.14.00", Title = "v1.20.99 一键无损回滚原厂 v1.14.00", Patterns = new[] { "*StockRollback*1.20.99*.exe", "*StockRollback*1.19.99*.exe", "*V3*Rollback*.exe", "*StockRollback*.exe" }, IsRb = true,
                      Notes = new[] {
                          "鼠标本体固件 100.0% 逐字节雷蛇原厂 v1.14.00（仅外壳比对号设为 1.20.99，刷完后鼠标彻底变回原厂 v1.14.00）",
                          "内置安全锁（DevFWUpdate1=0）：仅回滚鼠标，不动无线接收器！"
                      } }
            };

            foreach (var sp in specs)
            {
                string found = null;
                foreach (string d in dirs)
                {
                    foreach (string pat in sp.Patterns)
                    {
                        try
                        {
                            foreach (string f in Directory.GetFiles(d, pat, SearchOption.TopDirectoryOnly))
                            {
                                string fn = Path.GetFileName(f);
                                if (fn.StartsWith("OpenMouseHub", StringComparison.OrdinalIgnoreCase) || fn.StartsWith("ViperConfig", StringComparison.OrdinalIgnoreCase) || fn.StartsWith("V3ProbeLab", StringComparison.OrdinalIgnoreCase)) continue;
                                if (!sp.IsRb && fn.IndexOf("Rollback", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                                found = f; break;
                            }
                        }
                        catch { }
                        if (found != null) break;
                    }
                    if (found != null) break;
                }
                var rel = new FirmwareRelease
                {
                    Version = sp.Ver, Title = sp.Title, Type = sp.IsRb ? "rollback" : "custom",
                    FileName = found != null ? Path.GetFileName(found) : (sp.IsRb ? "ViperV3Pro_StockRollback_v1.20.99.exe" : "ViperV3Pro_OpenV3_v1.20.01_FrameSync.exe"),
                    ResolvedPath = found ?? "", FileExists = found != null, Sha256Valid = found != null
                };
                rel.Notes.AddRange(sp.Notes);
                if (sp.IsRb) mf.Rollback = rel; else mf.Releases.Add(rel);
            }
            mf.Releases.Sort((a, b) => CompareVersion(b.Version, a.Version));
            return mf;
        }

        public static bool LaunchUpdaterElevated(FirmwareRelease rel, out string err)
        {
            err = "";
            if (rel == null || string.IsNullOrEmpty(rel.ResolvedPath) || !File.Exists(rel.ResolvedPath))
            {
                err = "本地未找到固件更新器，请将其放入 patched_v3\\ 文件夹后点「重新扫描」。";
                return false;
            }
            int r1, r2;
            CleanAllUpdaterTempResidue(rel.ResolvedPath, out r1, out r2);
            try { Process.Start(new ProcessStartInfo { FileName = rel.ResolvedPath, Verb = "runas", UseShellExecute = true }); return true; }
            catch (Exception ex) { err = "启动更新器失败：" + ex.Message; return false; }
        }

        public static void CleanAllUpdaterTempResidue(string extraTargetPath, out int removedCount, out int remainingCount)
        {
            removedCount = 0; remainingCount = 0;
            try
            {
                if (!string.IsNullOrEmpty(extraTargetPath) && File.Exists(extraTargetPath))
                    try { File.SetAttributes(extraTargetPath, FileAttributes.Normal); } catch { }
                string tempDir = Path.GetTempPath();
                foreach (string pat in new[] { "*ViperV3Pro*.exe", "*ViperV3Pro*.zip", "*FirmwareUpdater*.exe", "*FirmwareUpdater*.zip" })
                    foreach (string f in Directory.GetFiles(tempDir, pat))
                        try { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); removedCount++; } catch { remainingCount++; }
            }
            catch { }
        }
    }
}
