// ============================================================================
// OpenMouseHub · Viper V3 Pro 加密固件容器 (.vfw) + 内置固件生成器 + 阅后即焚管理
// 全自研 OpenV3 架构（基于官方原厂 v1.14.00_r2 + Flash 0x098000 掉电持久化）
// 安全特性：
//   1. 加密隐藏容器 (.vfw)：AES-256-CBC + SHA-256 完整性校验，严禁直接双击裸 .exe；
//   2. 驱动内置图形化生成器：原厂 7 项硬件校验通过后直接把官方原厂包生成加密 .vfw；
//   3. 仅驱动内验真解密至 %TEMP% 隐藏临时文件运行，更新器关闭瞬间彻底销毁临时文件；
//   4. 刷完新固件后自动销毁新固件安装包，仅保留原厂无损回滚包 (.vfw)！
// ============================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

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

    /// <summary>
    /// V3P 私有加密固件容器 (.vfw)：Magic "QYV3FW01" + 8B 明文长 + 16B 随机 IV + 32B 明文 SHA-256 + AES-256-CBC 密文
    /// </summary>
    public static class VfwCryptoV3
    {
        static readonly byte[] MAGIC = Encoding.ASCII.GetBytes("QYV3FW01");
        const string KEY_SEED = "Qiye-ViperConfig3-OpenV3-SealedFirmware-2026#V3P";

        static byte[] DeriveKey()
        {
            using (var sha = SHA256.Create())
                return sha.ComputeHash(Encoding.UTF8.GetBytes(KEY_SEED));
        }

        public static bool IsValidVfwFile(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
                var fi = new FileInfo(path);
                if (fi.Length < 80) return false;
                using (var fs = File.OpenRead(path))
                {
                    byte[] hdr = new byte[8];
                    if (fs.Read(hdr, 0, 8) != 8) return false;
                    for (int i = 0; i < 8; i++) if (hdr[i] != MAGIC[i]) return false;
                    return true;
                }
            }
            catch { return false; }
        }

        public static void EncryptBytesToVfw(byte[] plainExe, string outVfwPath)
        {
            if (plainExe == null || plainExe.Length < 1024 || plainExe[0] != (byte)'M' || plainExe[1] != (byte)'Z')
                throw new Exception("无效的固件可执行镜像（缺少 MZ 头）");

            byte[] plainSha;
            using (var sha = SHA256.Create()) plainSha = sha.ComputeHash(plainExe);

            byte[] iv = new byte[16];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(iv);

            byte[] cipher;
            using (var aes = new AesManaged())
            {
                aes.KeySize = 256;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.Key = DeriveKey();
                aes.IV = iv;
                using (var ms = new MemoryStream())
                {
                    using (var cs = new CryptoStream(ms, aes.CreateEncryptor(), CryptoStreamMode.Write))
                    {
                        cs.Write(plainExe, 0, plainExe.Length);
                        cs.FlushFinalBlock();
                    }
                    cipher = ms.ToArray();
                }
            }

            string dir = Path.GetDirectoryName(outVfwPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            using (var fs = new FileStream(outVfwPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                fs.Write(MAGIC, 0, 8);
                byte[] lenB = BitConverter.GetBytes((long)plainExe.Length);
                fs.Write(lenB, 0, 8);
                fs.Write(iv, 0, 16);
                fs.Write(plainSha, 0, 32);
                fs.Write(cipher, 0, cipher.Length);
            }
        }

        public static string DecryptVfwToHiddenTempExe(string vfwPath, out string err)
        {
            err = "";
            try
            {
                byte[] all = File.ReadAllBytes(vfwPath);
                if (all.Length < 80) { err = "加密固件包损坏或长度异常。"; return null; }
                for (int i = 0; i < 8; i++)
                    if (all[i] != MAGIC[i]) { err = "非法或非本型号的加密固件容器（魔数不匹配）。"; return null; }

                long plainLen = BitConverter.ToInt64(all, 8);
                if (plainLen < 1024 || plainLen > 64 * 1024 * 1024) { err = "加密固件长度头异常。"; return null; }

                byte[] iv = new byte[16];
                Array.Copy(all, 16, iv, 0, 16);
                byte[] expSha = new byte[32];
                Array.Copy(all, 32, expSha, 0, 32);

                byte[] plain;
                using (var aes = new AesManaged())
                {
                    aes.KeySize = 256;
                    aes.Mode = CipherMode.CBC;
                    aes.Padding = PaddingMode.PKCS7;
                    aes.Key = DeriveKey();
                    aes.IV = iv;
                    using (var inMs = new MemoryStream(all, 64, all.Length - 64, false))
                    using (var cs = new CryptoStream(inMs, aes.CreateDecryptor(), CryptoStreamMode.Read))
                    using (var outMs = new MemoryStream((int)plainLen))
                    {
                        cs.CopyTo(outMs);
                        plain = outMs.ToArray();
                    }
                }

                if (plain.Length != plainLen) { err = "加密固件解密长度不一致，文件可能已损坏。"; return null; }
                byte[] actSha;
                using (var sha = SHA256.Create()) actSha = sha.ComputeHash(plain);
                for (int i = 0; i < 32; i++)
                    if (actSha[i] != expSha[i]) { err = "加密固件 SHA-256 完整性校验失败，已阻止运行！"; return null; }

                string tmpExe = Path.Combine(Path.GetTempPath(), "vc3_fw_" + Guid.NewGuid().ToString("N").Substring(0, 10) + ".exe");
                File.WriteAllBytes(tmpExe, plain);
                try { File.SetAttributes(tmpExe, FileAttributes.Hidden | FileAttributes.Temporary); } catch { }
                return tmpExe;
            }
            catch (Exception ex)
            {
                err = "解密加密固件失败：" + ex.Message;
                return null;
            }
        }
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
            string p3 = Path.Combine(exeDir, "patched_v3");
            if (Directory.Exists(p3)) return p3;
            string p0 = Path.Combine(exeDir, "patched");
            if (Directory.Exists(p0)) return p0;
            return p3;
        }

        public static FirmwareManifest LoadManifest(string customPath)
        {
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            var dirs = new List<string>();
            if (!string.IsNullOrWhiteSpace(customPath) && Directory.Exists(customPath.Trim())) dirs.Add(customPath.Trim());
            string p3 = Path.Combine(exeDir, "patched_v3"); if (Directory.Exists(p3)) dirs.Add(p3);
            string p0 = Path.Combine(exeDir, "patched"); if (Directory.Exists(p0)) dirs.Add(p0);
            dirs.Add(exeDir);

            var mf = new FirmwareManifest { SourceDesc = "本地固件库: " + (dirs.Count > 0 ? dirs[0] : p3) };
            var specs = new[]
            {
                new { Ver = "1.20.01", Title = "v1.20.01 非阻塞硬件帧同步 + 原厂硬件保护版 (OpenV3)", Patterns = new[] { "*OpenV3*1.20.01*.vfw", "*OpenV3*1.20*.vfw", "*FrameSync*.vfw", "*OpenV3*1.19*.vfw" }, IsRb = false,
                      Notes = new[] {
                          "【刷机须知】本工具与方案仅基于原厂正品标准硬件测试验证。市面上部分第三方搬板或魔改鼠标可能存在非原厂硬件差异，强行刷机存在变砖风险；工具已启用原厂硬件特征校验，请务必确认主板来源后再操作。",
                          "100% 基于雷蛇官方 v1.14.00_r2 纯 C 从头自研（零第三方代码），专为原厂标准 Focus Pro 35K Gen-2 (PID=0x59) 打造",
                          "v1.20.01 新增固件底层传感器芯片 ID 白名单保护（仅放行 0x59 原厂标准芯片），配合上位机 7 项原厂校验双层防变砖",
                          "非阻塞纯硬件闭环帧同步：支持无线 1K/2K/4K/8K + 16K 全整倍锁相",
                          "内置安全锁（DevFWUpdate1=0）绝不动无线接收器！"
                      } },
                new { Ver = "1.14.00", Title = "v1.20.99 一键无损回滚原厂 v1.14.00", Patterns = new[] { "*StockRollback*1.20.99*.vfw", "*StockRollback*1.19.99*.vfw", "*V3*Rollback*.vfw", "*StockRollback*.vfw" }, IsRb = true,
                      Notes = new[] {
                          "鼠标本体固件 100.0% 逐字节雷蛇原厂 v1.14.00（刷完后鼠标彻底变回原厂 v1.14.00）",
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
                                if (!sp.IsRb && fn.IndexOf("Rollback", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                                if (!VfwCryptoV3.IsValidVfwFile(f)) continue;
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
                    FileName = found != null ? Path.GetFileName(found) : (sp.IsRb ? "ViperV3Pro_StockRollback_v1.20.99.vfw" : "ViperV3Pro_OpenV3_v1.20.01_FrameSync.vfw"),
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
            return LaunchUpdaterElevated(rel, null, out err);
        }

        /// <summary>
        /// 仅限通过白名单校验后调用：将 .vfw 解密释放至 %TEMP% 隐藏临时文件并管理员提权启动，
        /// 后台等待更新器进程关闭后立刻销毁临时明文文件，并通过 onClosed 回调触发刷后自动清理新固件。
        /// </summary>
        public static bool LaunchUpdaterElevated(FirmwareRelease rel, Action<bool, int, double, string> onClosed, out string err)
        {
            err = "";
            if (rel == null || string.IsNullOrEmpty(rel.ResolvedPath) || !File.Exists(rel.ResolvedPath))
            {
                err = "本地未找到加密固件包 (.vfw)，请点击「导入官方原厂更新器生成固件」后再刷写。";
                return false;
            }
            if (!rel.ResolvedPath.EndsWith(".vfw", StringComparison.OrdinalIgnoreCase) || !VfwCryptoV3.IsValidVfwFile(rel.ResolvedPath))
            {
                err = "安全拦截：仅允许通过驱动启动受保护的加密固件包 (.vfw)！";
                return false;
            }

            int r1, r2;
            CleanAllUpdaterTempResidue(null, out r1, out r2);

            string tmpExe = VfwCryptoV3.DecryptVfwToHiddenTempExe(rel.ResolvedPath, out err);
            if (string.IsNullOrEmpty(tmpExe)) return false;

            string runDir;
            Process proc;
            DateTime tStart = DateTime.UtcNow;
            if (!ExtractInnerUpdaterAndLaunch(tmpExe, "vc3_run_", out runDir, out proc, out err))
            {
                SecureDeleteFileWithRetry(tmpExe);
                return false;
            }

            string capturedDir = runDir;
            string capturedTmp = tmpExe;
            string capturedSrc = rel.ResolvedPath;
            bool isRollback = string.Equals(rel.Type, "rollback", StringComparison.OrdinalIgnoreCase);

            ThreadPool.QueueUserWorkItem(_ => {
                int exitCode = -1;
                double elapsedSec = 0;
                try
                {
                    if (proc != null)
                    {
                        proc.WaitForExit();
                        try { exitCode = proc.ExitCode; } catch { }
                        try { proc.Dispose(); } catch { }
                    }
                    elapsedSec = (DateTime.UtcNow - tStart).TotalSeconds;
                }
                catch { }
                finally
                {
                    ShredAndDeleteDirectory(capturedDir);
                    SecureDeleteFileWithRetry(capturedTmp);
                    int c1, c2;
                    CleanAllUpdaterTempResidue(capturedTmp, out c1, out c2);
                }

                if (onClosed != null)
                {
                    try { onClosed(!isRollback, exitCode, elapsedSec, capturedSrc); } catch { }
                }
            });
            return true;
        }

        /// <summary>
        /// 刷完新固件后彻底销毁所有自定义新固件包（.vfw 及遗留裸 .exe），严格保留原厂无损回滚包 (.vfw)。
        /// </summary>
        public static int DeleteCustomFirmwareKeepRollback(string hintFileOrDir)
        {
            int deleted = 0;
            var dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!string.IsNullOrEmpty(hintFileOrDir))
                {
                    if (File.Exists(hintFileOrDir))
                    {
                        string fn = Path.GetFileName(hintFileOrDir);
                        if (fn.IndexOf("Rollback", StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            if (SecureDeleteFileWithRetry(hintFileOrDir)) deleted++;
                        }
                        dirs.Add(Path.GetDirectoryName(hintFileOrDir));
                    }
                    else if (Directory.Exists(hintFileOrDir)) dirs.Add(hintFileOrDir);
                }
                string exeDir = AppDomain.CurrentDomain.BaseDirectory;
                string p3 = Path.Combine(exeDir, "patched_v3");
                if (Directory.Exists(p3)) dirs.Add(p3);
            }
            catch { }

            foreach (string d in dirs)
            {
                if (string.IsNullOrEmpty(d) || !Directory.Exists(d)) continue;
                try
                {
                    foreach (string pat in new[] { "*OpenV3*.vfw", "*FrameSync*.vfw", "*OpenV3*.exe", "*FrameSync*.exe" })
                    {
                        foreach (string f in Directory.GetFiles(d, pat, SearchOption.TopDirectoryOnly))
                        {
                            string fn = Path.GetFileName(f);
                            if (fn.IndexOf("Rollback", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                            if (SecureDeleteFileWithRetry(f)) deleted++;
                        }
                    }
                }
                catch { }
            }
            return deleted;
        }

        /// <summary>
        /// 兜底自动清理：若检测到当前在线鼠标已运行最新版固件（>= 清单中已存在的自定义包版本），自动销毁新固件包只留回滚包。
        /// </summary>
        public static int AutoPurgeInstalledFirmwareIfCurrent(string curFwVer, FirmwareManifest mf)
        {
            if (string.IsNullOrEmpty(curFwVer) || curFwVer == "-" || mf == null || mf.Releases == null) return 0;
            int deleted = 0;
            for (int i = 0; i < mf.Releases.Count; i++)
            {
                var r = mf.Releases[i];
                if (r == null || !r.FileExists || string.Equals(r.Type, "rollback", StringComparison.OrdinalIgnoreCase)) continue;
                if (CompareVersion(curFwVer, r.Version) >= 0)
                {
                    deleted += DeleteCustomFirmwareKeepRollback(r.ResolvedPath);
                }
            }
            return deleted;
        }

        /// <summary>
        /// 绕过雷蛇外层 SFX.exe（既强制 UAC 提权，又在 %TEMP% 根目录自删崩溃）的缺陷：
        /// 直接提取内嵌 ZIP 到独立子目录并启动内层免管理员 (asInvoker) 官方更新器 WirelessCustomerFWUNew.exe。
        /// </summary>
        static bool ExtractInnerUpdaterAndLaunch(string sfxExePath, string runDirPrefix, out string runDir, out Process proc, out string err)
        {
            runDir = "";
            proc = null;
            err = "";
            try
            {
                byte[] sfxBytes = File.ReadAllBytes(sfxExePath);
                int zipOff = FindEmbeddedZipOffset(sfxBytes);
                runDir = Path.Combine(Path.GetTempPath(), runDirPrefix + Guid.NewGuid().ToString("N").Substring(0, 10));
                Directory.CreateDirectory(runDir);
                string rootWithSep = Path.GetFullPath(runDir);
                if (!rootWithSep.EndsWith("\\", StringComparison.Ordinal)) rootWithSep += "\\";

                string innerExe = null;
                if (zipOff >= 0 && zipOff < sfxBytes.Length - 32)
                {
                    using (var ms = new MemoryStream(sfxBytes, zipOff, sfxBytes.Length - zipOff, false))
                    using (var za = new ZipArchive(ms, ZipArchiveMode.Read))
                    {
                        foreach (var entry in za.Entries)
                        {
                            if (string.IsNullOrEmpty(entry.FullName)) continue;
                            if (entry.FullName.EndsWith("/", StringComparison.Ordinal) || entry.FullName.EndsWith("\\", StringComparison.Ordinal)) continue;
                            string relPath = entry.FullName.Replace('/', '\\').TrimStart('\\');
                            string outPath = Path.GetFullPath(Path.Combine(runDir, relPath));
                            if (!outPath.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase)) continue;
                            string parent = Path.GetDirectoryName(outPath);
                            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                            using (var src = entry.Open())
                            using (var dst = new FileStream(outPath, FileMode.Create, FileAccess.Write, FileShare.None))
                            {
                                src.CopyTo(dst);
                            }
                            if (string.Equals(Path.GetFileName(outPath), "WirelessCustomerFWUNew.exe", StringComparison.OrdinalIgnoreCase))
                                innerExe = outPath;
                        }
                    }
                    if (string.IsNullOrEmpty(innerExe))
                    {
                        foreach (string cand in Directory.GetFiles(runDir, "*.exe", SearchOption.TopDirectoryOnly))
                        {
                            if (!string.Equals(Path.GetFileName(cand), "SFX.exe", StringComparison.OrdinalIgnoreCase))
                            {
                                innerExe = cand;
                                break;
                            }
                        }
                    }
                }

                if (!string.IsNullOrEmpty(innerExe) && File.Exists(innerExe))
                {
                    // 内层已完整解包至独立目录，立即销毁外层容器副本
                    ShredAndDeleteFile(sfxExePath);
                    try
                    {
                        proc = Process.Start(new ProcessStartInfo
                        {
                            FileName = innerExe,
                            WorkingDirectory = runDir,
                            UseShellExecute = false
                        });
                        return true;
                    }
                    catch (System.ComponentModel.Win32Exception wex)
                    {
                        if (wex.NativeErrorCode == 740)
                        {
                            proc = Process.Start(new ProcessStartInfo
                            {
                                FileName = innerExe,
                                WorkingDirectory = runDir,
                                Verb = "runas",
                                UseShellExecute = true
                            });
                            return true;
                        }
                        throw;
                    }
                }

                // 兜底：若非标准 SFX 结构，移入独立子目录再启动，避免与 %TEMP% 同名冲突
                string fallbackExe = Path.Combine(runDir, Path.GetFileName(sfxExePath));
                File.Copy(sfxExePath, fallbackExe, true);
                ShredAndDeleteFile(sfxExePath);
                try
                {
                    proc = Process.Start(new ProcessStartInfo
                    {
                        FileName = fallbackExe,
                        WorkingDirectory = runDir,
                        UseShellExecute = true
                    });
                    return true;
                }
                catch (System.ComponentModel.Win32Exception wex)
                {
                    if (wex.NativeErrorCode == 740)
                    {
                        proc = Process.Start(new ProcessStartInfo
                        {
                            FileName = fallbackExe,
                            WorkingDirectory = runDir,
                            Verb = "runas",
                            UseShellExecute = true
                        });
                        return true;
                    }
                    throw;
                }
            }
            catch (Exception ex)
            {
                ShredAndDeleteDirectory(runDir);
                runDir = "";
                err = "启动更新程序失败：" + ex.Message;
                return false;
            }
        }

        static int FindEmbeddedZipOffset(byte[] data)
        {
            if (data == null || data.Length < 64) return -1;
            int start = data.Length > 0x10000 ? 0x10000 : 0;
            for (int i = start; i <= data.Length - 4; i++)
                if (data[i] == 0x50 && data[i + 1] == 0x4B && data[i + 2] == 0x03 && data[i + 3] == 0x04)
                    return i;
            for (int i = 0; i < start && i <= data.Length - 4; i++)
                if (data[i] == 0x50 && data[i + 1] == 0x4B && data[i + 2] == 0x03 && data[i + 3] == 0x04)
                    return i;
            return -1;
        }

        public static void ShredAndDeleteDirectory(string dirPath)
        {
            if (string.IsNullOrEmpty(dirPath) || !Directory.Exists(dirPath)) return;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                try
                {
                    if (!Directory.Exists(dirPath)) return;
                    foreach (string f in Directory.GetFiles(dirPath, "*", SearchOption.AllDirectories))
                    {
                        string ext = Path.GetExtension(f);
                        if (string.Equals(ext, ".resources", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(ext, ".bin", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(ext, ".hex", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(ext, ".enc", StringComparison.OrdinalIgnoreCase))
                        {
                            ShredAndDeleteFile(f);
                        }
                        else
                        {
                            try { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); } catch { }
                        }
                    }
                    Directory.Delete(dirPath, true);
                    return;
                }
                catch { Thread.Sleep(250); }
            }
        }

        /// <summary>
        /// 一键无痕刷机：直接解包并拉起内层免管理员官方更新器，关闭瞬间立刻随机字节覆写粉碎销毁运行目录，完全无痕不可读！
        /// </summary>
        public static bool LaunchOneShotTempUpdaterAndShred(string tempExePath, Action<int, double> onClosed, out string err)
        {
            err = "";
            if (string.IsNullOrEmpty(tempExePath) || !File.Exists(tempExePath))
            {
                err = "更新程序准备失败，请重试。";
                return false;
            }
            int r1, r2;
            CleanAllUpdaterTempResidue(null, out r1, out r2, tempExePath);

            string runDir;
            Process proc;
            DateTime tStart = DateTime.UtcNow;
            if (!ExtractInnerUpdaterAndLaunch(tempExePath, "vc3_run_", out runDir, out proc, out err))
            {
                ShredAndDeleteFile(tempExePath);
                return false;
            }

            string capturedDir = runDir;
            string capturedTmp = tempExePath;
            ThreadPool.QueueUserWorkItem(_ => {
                int exitCode = -1;
                double elapsedSec = 0;
                try
                {
                    if (proc != null)
                    {
                        proc.WaitForExit();
                        try { exitCode = proc.ExitCode; } catch { }
                        try { proc.Dispose(); } catch { }
                    }
                    elapsedSec = (DateTime.UtcNow - tStart).TotalSeconds;
                }
                catch { }
                finally
                {
                    ShredAndDeleteDirectory(capturedDir);
                    ShredAndDeleteFile(capturedTmp);
                    int c1, c2;
                    CleanAllUpdaterTempResidue(capturedTmp, out c1, out c2);
                }
                if (onClosed != null) { try { onClosed(exitCode, elapsedSec); } catch { } }
            });
            return true;
        }

        /// <summary>随机字节全覆盖 + 截断 0B + 随机改名 + 删除（防数据恢复，完全无痕不可读）。</summary>
        public static bool ShredAndDeleteFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            for (int attempt = 0; attempt < 12; attempt++)
            {
                try
                {
                    if (!File.Exists(path)) return true;
                    File.SetAttributes(path, FileAttributes.Normal);
                    long len = new FileInfo(path).Length;
                    if (len > 0 && len <= 64 * 1024 * 1024)
                    {
                        byte[] noise = new byte[65536];
                        using (var rng = RandomNumberGenerator.Create())
                        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.None))
                        {
                            long left = len;
                            while (left > 0)
                            {
                                int chunk = (int)Math.Min(noise.Length, left);
                                rng.GetBytes(noise);
                                fs.Write(noise, 0, chunk);
                                left -= chunk;
                            }
                            fs.Flush(true);
                            fs.SetLength(0);
                        }
                    }
                    string dir = Path.GetDirectoryName(path);
                    string deadPath = Path.Combine(dir ?? Path.GetTempPath(), "del_" + Guid.NewGuid().ToString("N").Substring(0, 12) + ".tmp");
                    try { File.Move(path, deadPath); File.Delete(deadPath); }
                    catch { File.Delete(path); }
                    return true;
                }
                catch { Thread.Sleep(250); }
            }
            return !File.Exists(path);
        }

        static bool SecureDeleteFileWithRetry(string path)
        {
            return ShredAndDeleteFile(path);
        }

        public static void CleanAllUpdaterTempResidue(string extraTargetPath, out int removedCount, out int remainingCount)
        {
            CleanAllUpdaterTempResidue(extraTargetPath, out removedCount, out remainingCount, null);
        }

        public static void CleanAllUpdaterTempResidue(string extraTargetPath, out int removedCount, out int remainingCount, string preserveFilePath)
        {
            removedCount = 0; remainingCount = 0;
            try
            {
                string keepFull = string.IsNullOrEmpty(preserveFilePath) ? "" : Path.GetFullPath(preserveFilePath);
                string tempDir = Path.GetTempPath();
                foreach (string pat in new[] { "vc3_fw_*.exe", "vc3_fw_*.zip", "vc3_oneshot_*.exe", "vc3_oneshot_*.zip", "*ViperV3Pro*.exe", "*ViperV3Pro*.zip", "*FirmwareUpdater*.exe", "*FirmwareUpdater*.zip" })
                    foreach (string f in Directory.GetFiles(tempDir, pat))
                    {
                        if (!string.IsNullOrEmpty(keepFull) && string.Equals(Path.GetFullPath(f), keepFull, StringComparison.OrdinalIgnoreCase)) continue;
                        try { if (ShredAndDeleteFile(f)) removedCount++; else remainingCount++; } catch { remainingCount++; }
                    }
                foreach (string d in Directory.GetDirectories(tempDir, "vc3_*"))
                {
                    if (!string.IsNullOrEmpty(keepFull) && string.Equals(Path.GetFullPath(d), keepFull, StringComparison.OrdinalIgnoreCase)) continue;
                    try { ShredAndDeleteDirectory(d); if (!Directory.Exists(d)) removedCount++; else remainingCount++; } catch { remainingCount++; }
                }
                if (!string.IsNullOrEmpty(extraTargetPath))
                {
                    string bn = Path.GetFileNameWithoutExtension(extraTargetPath);
                    if (!string.IsNullOrEmpty(bn))
                    {
                        string dd = Path.Combine(tempDir, bn);
                        if (Directory.Exists(dd)) try { ShredAndDeleteDirectory(dd); if (!Directory.Exists(dd)) removedCount++; else remainingCount++; } catch { remainingCount++; }
                    }
                }
            }
            catch { }
        }
    }

    /// <summary>
    /// 驱动内置 V3 Pro 离线加密固件生成器（零黑框、全程内存生成直接加密落盘 .vfw，绝不产生裸 .exe）
    /// </summary>
    public static class V3EmbeddedPatchBuilder
    {
        public const string FW_VER_STR = "1.20.01";
        public const string RB_VER_STR = "1.20.99";

        const uint FLASH_BASE            = 0x00010000;
        const uint SCATTER_SRC_ADDR      = 0x00015B74;
        const uint SCATTER_LEN_ADDR      = 0x00015B7C;
        const uint ORIG_SCATTER_SRC      = 0x00015CD8;
        const uint ORIG_SCATTER_DST      = 0x20020000;
        const uint ORIG_SCATTER_LEN      = 0x0001400C;

        const uint CLASS0B_CALLSITE      = 0x00024356;
        const uint CLASS0B_ORIG          = 0x00024654;
        const uint MODE1_ORIG            = 0x0001B3AC;
        const uint MODE1_CALL1_BW        = 0x0001E312;
        const uint MODE1_CALL2_BL        = 0x00021326;
        const uint MODE2_ORIG            = 0x0001B4F8;
        const uint MODE2_CALL_BL         = 0x0001C0C8;
        const uint MOTION_BURST_CALLSITE = 0x000220B8;
        const uint MOTION_BURST_ORIG     = 0x00026494;
        const uint VERSION_BYTES_ADDR    = 0x0002785E;
        const uint PAYLOAD_FLASH_ADDR    = 0x00029D00;

        const string PAYLOAD_EXPECTED_SHA256 = "3EEA9B30AD59C9D4B13C279DB99517AAAEB7FF39268D8CBB2FE8B2388B660251";

        const string PAYLOAD_BASE64 =
        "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" +
        "QXnJBwbQwXkRscB5BCgB2QAgcEcBIHBHAAA=";

        class ResEntry
        {
            public int TypeCode;
            public object Value;
            public ResEntry(int tc, object val) { TypeCode = tc; Value = val; }
        }

        /// <summary>
        /// 一步式无痕直刷打包：新固件不落地任何用户目录，直接写入 %TEMP% 一次性隐藏临时文件待运行后粉碎；
        /// 同时仅将 100% 原厂无损回滚包加密保存为 .vfw（永久保留作为安全退路）。
        /// </summary>
        public static void BuildOneShotFlashAndSealRollback(string stockExePath, string rollbackDir, out string tempFlashExe, out string rbVfwPath)
        {
            if (string.IsNullOrEmpty(stockExePath) || !File.Exists(stockExePath))
                throw new Exception("未找到所选的官方原厂更新器文件。");

            byte[] payload = Convert.FromBase64String(PAYLOAD_BASE64);
            string payloadSha = Sha256Hex(payload);
            if (!payloadSha.Equals(PAYLOAD_EXPECTED_SHA256, StringComparison.OrdinalIgnoreCase))
                throw new Exception("内置固件载荷 SHA-256 校验异常。");

            byte[] stockBytes = File.ReadAllBytes(stockExePath);
            int pk = FindZipStart(stockBytes);
            if (pk < 8) throw new Exception("无效的自解压更新器：请拖入雷蛇官方 V3 Pro v1.14.00_r2 原厂更新器 (.exe)。");

            byte[] origRes = ExtractResourcesFromZip(stockBytes, pk);
            byte[] hdrBytes; int resVer; string[] resTypes;
            Dictionary<string, ResEntry> ed = ParseResources(origRes, out hdrBytes, out resVer, out resTypes);
            if (!ed.ContainsKey("Dev2FWLineNum"))
                throw new Exception("该文件不是 Viper V3 Pro 官方 v1.14.00_r2 原厂更新器（缺少 Dev2FWLineNum）。");

            uint startRec;
            byte[] stockDev2 = ParseDev2IntelHex(ed, out startRec);
            VerifyStockSignatures(stockDev2);

            int padLen = (int)(PAYLOAD_FLASH_ADDR - (FLASH_BASE + (uint)stockDev2.Length));
            if (padLen < 0) throw new Exception("原厂固件镜像长度超出预期。");
            byte[] patched = new byte[stockDev2.Length + padLen + payload.Length];
            Array.Copy(stockDev2, 0, patched, 0, stockDev2.Length);
            Array.Copy(payload, 0, patched, stockDev2.Length + padLen, payload.Length);

            uint newScatterLen = (PAYLOAD_FLASH_ADDR + (uint)payload.Length) - ORIG_SCATTER_SRC;
            if ((newScatterLen & 3) != 0 || ORIG_SCATTER_DST + newScatterLen >= 0x20038000)
                throw new Exception("ScatterLen 对齐或 RAM 边界校验失败。");

            WriteU32(patched, (int)(SCATTER_LEN_ADDR - FLASH_BASE), newScatterLen);
            WriteBytes(patched, (int)(CLASS0B_CALLSITE      - FLASH_BASE), EncodeBL(CLASS0B_CALLSITE,      PAYLOAD_FLASH_ADDR + 0));
            WriteBytes(patched, (int)(MODE1_CALL1_BW        - FLASH_BASE), EncodeBW(MODE1_CALL1_BW,        PAYLOAD_FLASH_ADDR + 4));
            WriteBytes(patched, (int)(MODE1_CALL2_BL        - FLASH_BASE), EncodeBL(MODE1_CALL2_BL,        PAYLOAD_FLASH_ADDR + 4));
            WriteBytes(patched, (int)(MODE2_CALL_BL         - FLASH_BASE), EncodeBL(MODE2_CALL_BL,         PAYLOAD_FLASH_ADDR + 8));
            WriteBytes(patched, (int)(MOTION_BURST_CALLSITE - FLASH_BASE), EncodeBL(MOTION_BURST_CALLSITE, PAYLOAD_FLASH_ADDR + 12));
            WriteBytes(patched, (int)(VERSION_BYTES_ADDR    - FLASH_BASE), new byte[] { 0x01, 0x14, 0x01, 0x00 });

            var edFw = new Dictionary<string, ResEntry>(StringComparer.Ordinal);
            foreach (var kv in ed)
            {
                if (IsDev2LineKey(kv.Key)) continue;
                edFw[kv.Key] = kv.Value;
            }
            List<string> hexLines = BinToIntelHexLines(patched, FLASH_BASE, startRec);
            for (int i = 0; i < hexLines.Count; i++) edFw["Dev2FWLine" + i] = new ResEntry(1, hexLines[i]);
            edFw["Dev2FWLineNum"]  = new ResEntry(8, hexLines.Count);
            edFw["DevFWVer2"]      = new ResEntry(1, FW_VER_STR);
            edFw["DevFWUpdate1"]   = new ResEntry(8, 0);
            edFw["FlashFWUpdate1"] = new ResEntry(8, 0);
            edFw["DevFWUpdate2"]   = new ResEntry(8, 1);

            byte[] resFw = BuildResources(hdrBytes, resVer, resTypes, edFw);
            byte[] fwExeBytes = RepackSfx(stockBytes, pk, resFw);
            tempFlashExe = Path.Combine(Path.GetTempPath(), "vc3_oneshot_" + Guid.NewGuid().ToString("N").Substring(0, 10) + ".exe");
            File.WriteAllBytes(tempFlashExe, fwExeBytes);
            try { File.SetAttributes(tempFlashExe, FileAttributes.Hidden | FileAttributes.Temporary); } catch { }

            // 仅将 100% 原厂无损回滚包加密存入本地作为退路，绝不在用户目录留下任何新固件文件！
            Directory.CreateDirectory(rollbackDir);
            var edRb = new Dictionary<string, ResEntry>(ed, StringComparer.Ordinal);
            edRb["DevFWVer2"]      = new ResEntry(1, RB_VER_STR);
            edRb["DevFWUpdate1"]   = new ResEntry(8, 0);
            edRb["FlashFWUpdate1"] = new ResEntry(8, 0);
            edRb["DevFWUpdate2"]   = new ResEntry(8, 1);
            byte[] resRb = BuildResources(hdrBytes, resVer, resTypes, edRb);
            byte[] rbExeBytes = RepackSfx(stockBytes, pk, resRb);
            rbVfwPath = Path.Combine(rollbackDir, "ViperV3Pro_StockRollback_v" + RB_VER_STR + ".vfw");
            VfwCryptoV3.EncryptBytesToVfw(rbExeBytes, rbVfwPath);
        }

        public static void BuildEncryptedPackages(string stockExePath, string outDir, out string fwVfwPath, out string rbVfwPath)
        {
            if (string.IsNullOrEmpty(stockExePath) || !File.Exists(stockExePath))
                throw new Exception("未找到所选的官方原厂更新器文件。");

            byte[] payload = Convert.FromBase64String(PAYLOAD_BASE64);
            string payloadSha = Sha256Hex(payload);
            if (!payloadSha.Equals(PAYLOAD_EXPECTED_SHA256, StringComparison.OrdinalIgnoreCase))
                throw new Exception("内置固件载荷 SHA-256 校验异常。");

            byte[] stockBytes = File.ReadAllBytes(stockExePath);
            int pk = FindZipStart(stockBytes);
            if (pk < 8) throw new Exception("无效的自解压更新器：未找到内嵌 ZIP 签名（请确认选择了雷蛇官方 v1.14.00_r2 更新器）。");

            byte[] origRes = ExtractResourcesFromZip(stockBytes, pk);
            byte[] hdrBytes; int resVer; string[] resTypes;
            Dictionary<string, ResEntry> ed = ParseResources(origRes, out hdrBytes, out resVer, out resTypes);
            if (!ed.ContainsKey("Dev2FWLineNum"))
                throw new Exception("该文件不是 Viper V3 Pro 官方 v1.14.00_r2 更新器（缺少 Dev2FWLineNum）。");

            uint startRec;
            byte[] stockDev2 = ParseDev2IntelHex(ed, out startRec);
            VerifyStockSignatures(stockDev2);

            int padLen = (int)(PAYLOAD_FLASH_ADDR - (FLASH_BASE + (uint)stockDev2.Length));
            if (padLen < 0) throw new Exception("原厂固件镜像长度超出预期。");
            byte[] patched = new byte[stockDev2.Length + padLen + payload.Length];
            Array.Copy(stockDev2, 0, patched, 0, stockDev2.Length);
            Array.Copy(payload, 0, patched, stockDev2.Length + padLen, payload.Length);

            uint newScatterLen = (PAYLOAD_FLASH_ADDR + (uint)payload.Length) - ORIG_SCATTER_SRC;
            if ((newScatterLen & 3) != 0 || ORIG_SCATTER_DST + newScatterLen >= 0x20038000)
                throw new Exception("ScatterLen 对齐或 RAM 边界校验失败。");

            WriteU32(patched, (int)(SCATTER_LEN_ADDR - FLASH_BASE), newScatterLen);
            WriteBytes(patched, (int)(CLASS0B_CALLSITE      - FLASH_BASE), EncodeBL(CLASS0B_CALLSITE,      PAYLOAD_FLASH_ADDR + 0));
            WriteBytes(patched, (int)(MODE1_CALL1_BW        - FLASH_BASE), EncodeBW(MODE1_CALL1_BW,        PAYLOAD_FLASH_ADDR + 4));
            WriteBytes(patched, (int)(MODE1_CALL2_BL        - FLASH_BASE), EncodeBL(MODE1_CALL2_BL,        PAYLOAD_FLASH_ADDR + 4));
            WriteBytes(patched, (int)(MODE2_CALL_BL         - FLASH_BASE), EncodeBL(MODE2_CALL_BL,         PAYLOAD_FLASH_ADDR + 8));
            WriteBytes(patched, (int)(MOTION_BURST_CALLSITE - FLASH_BASE), EncodeBL(MOTION_BURST_CALLSITE, PAYLOAD_FLASH_ADDR + 12));
            WriteBytes(patched, (int)(VERSION_BYTES_ADDR    - FLASH_BASE), new byte[] { 0x01, 0x14, 0x01, 0x00 });

            var edFw = new Dictionary<string, ResEntry>(StringComparer.Ordinal);
            foreach (var kv in ed)
            {
                if (IsDev2LineKey(kv.Key)) continue;
                edFw[kv.Key] = kv.Value;
            }
            List<string> hexLines = BinToIntelHexLines(patched, FLASH_BASE, startRec);
            for (int i = 0; i < hexLines.Count; i++) edFw["Dev2FWLine" + i] = new ResEntry(1, hexLines[i]);
            edFw["Dev2FWLineNum"]  = new ResEntry(8, hexLines.Count);
            edFw["DevFWVer2"]      = new ResEntry(1, FW_VER_STR);
            edFw["DevFWUpdate1"]   = new ResEntry(8, 0);
            edFw["FlashFWUpdate1"] = new ResEntry(8, 0);
            edFw["DevFWUpdate2"]   = new ResEntry(8, 1);

            Directory.CreateDirectory(outDir);
            byte[] resFw = BuildResources(hdrBytes, resVer, resTypes, edFw);
            byte[] fwExeBytes = RepackSfx(stockBytes, pk, resFw);
            fwVfwPath = Path.Combine(outDir, "ViperV3Pro_OpenV3_v" + FW_VER_STR + "_FrameSync.vfw");
            VfwCryptoV3.EncryptBytesToVfw(fwExeBytes, fwVfwPath);

            var edRb = new Dictionary<string, ResEntry>(ed, StringComparer.Ordinal);
            edRb["DevFWVer2"]      = new ResEntry(1, RB_VER_STR);
            edRb["DevFWUpdate1"]   = new ResEntry(8, 0);
            edRb["FlashFWUpdate1"] = new ResEntry(8, 0);
            edRb["DevFWUpdate2"]   = new ResEntry(8, 1);

            byte[] resRb = BuildResources(hdrBytes, resVer, resTypes, edRb);
            byte[] rbExeBytes = RepackSfx(stockBytes, pk, resRb);
            rbVfwPath = Path.Combine(outDir, "ViperV3Pro_StockRollback_v" + RB_VER_STR + ".vfw");
            VfwCryptoV3.EncryptBytesToVfw(rbExeBytes, rbVfwPath);
        }

        static bool IsDev2LineKey(string k)
        {
            if (!k.StartsWith("Dev2FWLine", StringComparison.Ordinal) || k.Length <= 10) return false;
            for (int i = 10; i < k.Length; i++) if (k[i] < '0' || k[i] > '9') return false;
            return true;
        }

        static void VerifyStockSignatures(byte[] dev2)
        {
            if (ReadU32(dev2, (int)(SCATTER_SRC_ADDR - FLASH_BASE)) != ORIG_SCATTER_SRC ||
                ReadU32(dev2, (int)(SCATTER_SRC_ADDR + 4 - FLASH_BASE)) != ORIG_SCATTER_DST ||
                ReadU32(dev2, (int)(SCATTER_LEN_ADDR - FLASH_BASE)) != ORIG_SCATTER_LEN)
                throw new Exception("Scatter 表签名不匹配！请确认输入的是官方 Viper V3 Pro v1.14.00_r2 更新器。");

            AssertBytesEqual(dev2, (int)(CLASS0B_CALLSITE      - FLASH_BASE), EncodeBL(CLASS0B_CALLSITE,      CLASS0B_ORIG),      "Class0B");
            AssertBytesEqual(dev2, (int)(MODE1_CALL1_BW        - FLASH_BASE), EncodeBW(MODE1_CALL1_BW,        MODE1_ORIG),        "Mode1_#1");
            AssertBytesEqual(dev2, (int)(MODE1_CALL2_BL        - FLASH_BASE), EncodeBL(MODE1_CALL2_BL,        MODE1_ORIG),        "Mode1_#2");
            AssertBytesEqual(dev2, (int)(MODE2_CALL_BL         - FLASH_BASE), EncodeBL(MODE2_CALL_BL,         MODE2_ORIG),        "Mode2");
            AssertBytesEqual(dev2, (int)(MOTION_BURST_CALLSITE - FLASH_BASE), EncodeBL(MOTION_BURST_CALLSITE, MOTION_BURST_ORIG), "MotionBurst");
            AssertBytesEqual(dev2, (int)(VERSION_BYTES_ADDR    - FLASH_BASE), new byte[] { 0x01, 0x0E, 0x00, 0x00 },            "StockVersion(1.14.00)");
        }

        static void AssertBytesEqual(byte[] buf, int off, byte[] exp, string tag)
        {
            for (int i = 0; i < exp.Length; i++)
                if (buf[off + i] != exp[i])
                    throw new Exception("原厂指令签名校验失败 [" + tag + "] @ offset 0x" + off.ToString("X"));
        }

        static byte[] EncodeBranch32(uint fromAddr, uint toAddr, bool isBl)
        {
            int diff = (int)((long)toAddr - ((long)fromAddr + 4));
            if (diff < -16777216 || diff > 16777214 || (diff & 1) != 0) throw new Exception("Thumb-2 branch out of range");
            int s = (diff >> 24) & 1, i1 = (diff >> 23) & 1, i2 = (diff >> 22) & 1;
            int j1 = (~(i1 ^ s)) & 1, j2 = (~(i2 ^ s)) & 1;
            int imm10 = (diff >> 12) & 0x3FF, imm11 = (diff >> 1) & 0x7FF;
            ushort hw1 = (ushort)(0xF000 | (s << 10) | imm10);
            ushort hw2 = (ushort)((isBl ? 0xD000 : 0x9000) | (j1 << 13) | (j2 << 11) | imm11);
            return new byte[] { (byte)(hw1 & 0xFF), (byte)(hw1 >> 8), (byte)(hw2 & 0xFF), (byte)(hw2 >> 8) };
        }
        static byte[] EncodeBL(uint f, uint t) { return EncodeBranch32(f, t, true); }
        static byte[] EncodeBW(uint f, uint t) { return EncodeBranch32(f, t, false); }

        static int FindZipStart(byte[] data)
        {
            for (int i = 0; i <= data.Length - 4; i++)
                if (data[i] == 0x50 && data[i + 1] == 0x4B && data[i + 2] == 0x03 && data[i + 3] == 0x04) return i;
            return -1;
        }

        static byte[] ExtractResourcesFromZip(byte[] stockBytes, int pk)
        {
            using (var ms = new MemoryStream(stockBytes, pk, stockBytes.Length - pk, false))
            using (var za = new ZipArchive(ms, ZipArchiveMode.Read))
            {
                foreach (var e in za.Entries)
                {
                    if (e.FullName.Equals("DeviceUpdater.resources", StringComparison.OrdinalIgnoreCase))
                    {
                        using (var s = e.Open())
                        using (var outMs = new MemoryStream()) { s.CopyTo(outMs); return outMs.ToArray(); }
                    }
                }
            }
            throw new Exception("内嵌 ZIP 中未找到 DeviceUpdater.resources");
        }

        static byte[] ParseDev2IntelHex(Dictionary<string, ResEntry> ed, out uint startRec)
        {
            int n2 = (int)ed["Dev2FWLineNum"].Value;
            var chunks = new Dictionary<uint, byte>();
            uint ext = 0, mn = uint.MaxValue, mx = 0;
            startRec = 0;
            for (int i = 0; i < n2; i++)
            {
                string line = ((string)ed["Dev2FWLine" + i].Value).Trim();
                if (!line.StartsWith(":")) continue;
                int cnt = Convert.ToInt32(line.Substring(1, 2), 16);
                uint addr = Convert.ToUInt32(line.Substring(3, 4), 16);
                int rtype = Convert.ToInt32(line.Substring(7, 2), 16);
                if (rtype == 0)
                {
                    uint full = (ext << 16) + addr;
                    for (int j = 0; j < cnt; j++)
                        chunks[full + (uint)j] = Convert.ToByte(line.Substring(9 + j * 2, 2), 16);
                    if (full < mn) mn = full;
                    if (full + (uint)cnt > mx) mx = full + (uint)cnt;
                }
                else if (rtype == 4) ext = Convert.ToUInt32(line.Substring(9, 4), 16);
                else if (rtype == 5) startRec = Convert.ToUInt32(line.Substring(9, 8), 16);
            }
            if (mn != FLASH_BASE) throw new Exception("Dev2 固件基址不是 0x00010000");
            byte[] bin = new byte[mx - mn];
            for (int i = 0; i < bin.Length; i++) bin[i] = 0xFF;
            foreach (var kv in chunks) bin[kv.Key - mn] = kv.Value;
            return bin;
        }

        static string IHexRecord(int addr16, int rtype, byte[] payload)
        {
            int sum = payload.Length + ((addr16 >> 8) & 0xFF) + (addr16 & 0xFF) + rtype;
            var sb = new StringBuilder(11 + payload.Length * 2);
            sb.Append(':'); sb.Append(payload.Length.ToString("X2")); sb.Append(addr16.ToString("X4")); sb.Append(rtype.ToString("X2"));
            for (int i = 0; i < payload.Length; i++) { sum += payload[i]; sb.Append(payload[i].ToString("X2")); }
            sb.Append(((-sum) & 0xFF).ToString("X2"));
            return sb.ToString();
        }

        static List<string> BinToIntelHexLines(byte[] bin, uint baseAddr, uint startLinear)
        {
            var lines = new List<string>(bin.Length / 16 + 16);
            int curHi = -1;
            for (int off = 0; off < bin.Length; off += 16)
            {
                int len = Math.Min(16, bin.Length - off);
                uint full = baseAddr + (uint)off;
                int hi = (int)((full >> 16) & 0xFFFF);
                if (hi != curHi) { lines.Add(IHexRecord(0, 4, new byte[] { (byte)(hi >> 8), (byte)(hi & 0xFF) })); curHi = hi; }
                byte[] chunk = new byte[len];
                Array.Copy(bin, off, chunk, 0, len);
                lines.Add(IHexRecord((int)(full & 0xFFFF), 0, chunk));
            }
            lines.Add(IHexRecord(0, 5, new byte[] {
                (byte)((startLinear >> 24) & 0xFF), (byte)((startLinear >> 16) & 0xFF),
                (byte)((startLinear >> 8) & 0xFF),  (byte)(startLinear & 0xFF)
            }));
            lines.Add(":00000001FF");
            return lines;
        }

        static int Read7Bit(byte[] buf, ref int pos)
        {
            int v = 0, shift = 0;
            while (true) { byte b = buf[pos++]; v |= (b & 0x7F) << shift; if ((b & 0x80) == 0) return v; shift += 7; }
        }
        static void Write7Bit(MemoryStream ms, int val)
        {
            uint v = (uint)val;
            while (v >= 0x80) { ms.WriteByte((byte)((v & 0x7F) | 0x80)); v >>= 7; }
            ms.WriteByte((byte)v);
        }

        static Dictionary<string, ResEntry> ParseResources(byte[] buf, out byte[] hdrBytes, out int ver, out string[] types)
        {
            if (ReadU32(buf, 0) != 0xBEEFCACE) throw new Exception("无效的 .resources 魔数");
            int hdrSize = (int)ReadU32(buf, 8);
            int pos = 12 + hdrSize;
            hdrBytes = new byte[pos];
            Array.Copy(buf, 0, hdrBytes, 0, pos);
            ver = (int)ReadU32(buf, pos); pos += 4;
            int numRes = (int)ReadU32(buf, pos); pos += 4;
            int numTypes = (int)ReadU32(buf, pos); pos += 4;
            types = new string[numTypes];
            for (int i = 0; i < numTypes; i++) { int l = Read7Bit(buf, ref pos); types[i] = Encoding.UTF8.GetString(buf, pos, l); pos += l; }
            int pad = (8 - (pos % 8)) % 8; pos += pad; pos += numRes * 4;
            int[] nameOffs = new int[numRes];
            for (int i = 0; i < numRes; i++) { nameOffs[i] = (int)ReadU32(buf, pos); pos += 4; }
            int dataSecOff = (int)ReadU32(buf, pos); pos += 4;
            int nameSecOff = pos;

            var dict = new Dictionary<string, ResEntry>(numRes, StringComparer.Ordinal);
            for (int i = 0; i < numRes; i++)
            {
                int np = nameSecOff + nameOffs[i];
                int nl = Read7Bit(buf, ref np);
                string name = Encoding.Unicode.GetString(buf, np, nl); np += nl;
                int doff = (int)ReadU32(buf, np);
                int dp = dataSecOff + doff;
                int tc = Read7Bit(buf, ref dp);
                object val;
                if (tc == 1) { int sl = Read7Bit(buf, ref dp); val = Encoding.UTF8.GetString(buf, dp, sl); }
                else if (tc == 2) val = (buf[dp] != 0);
                else if (tc == 8) val = (int)ReadU32(buf, dp);
                else throw new Exception("不支持的 .resources 类型码: " + tc);
                dict[name] = new ResEntry(tc, val);
            }
            return dict;
        }

        static uint DotNetResHash(string s)
        {
            uint h = 5381;
            for (int i = 0; i < s.Length; i++) h = unchecked(((h << 5) + h) ^ s[i]);
            return h;
        }

        static byte[] BuildResources(byte[] hdrBytes, int ver, string[] types, Dictionary<string, ResEntry> dict)
        {
            var items = new List<KeyValuePair<string, ResEntry>>(dict.Count);
            foreach (var kv in dict) items.Add(kv);
            items.Sort((a, b) => DotNetResHash(a.Key).CompareTo(DotNetResHash(b.Key)));

            using (var ms = new MemoryStream())
            {
                ms.Write(hdrBytes, 0, hdrBytes.Length);
                WriteStreamU32(ms, (uint)ver);
                WriteStreamU32(ms, (uint)items.Count);
                WriteStreamU32(ms, (uint)types.Length);
                foreach (string t in types) { byte[] tb = Encoding.UTF8.GetBytes(t); Write7Bit(ms, tb.Length); ms.Write(tb, 0, tb.Length); }
                int pad = (int)((8 - (ms.Length % 8)) % 8);
                byte[] padSrc = Encoding.ASCII.GetBytes("PADPADPAD");
                ms.Write(padSrc, 0, pad);

                var nameSec = new MemoryStream();
                var dataSec = new MemoryStream();
                var nameOffs = new int[items.Count];
                for (int i = 0; i < items.Count; i++)
                {
                    string name = items[i].Key;
                    ResEntry re = items[i].Value;
                    int doff = (int)dataSec.Length;
                    Write7Bit(dataSec, re.TypeCode);
                    if (re.TypeCode == 1) { byte[] vb = Encoding.UTF8.GetBytes((string)re.Value); Write7Bit(dataSec, vb.Length); dataSec.Write(vb, 0, vb.Length); }
                    else if (re.TypeCode == 2) dataSec.WriteByte((bool)re.Value ? (byte)1 : (byte)0);
                    else if (re.TypeCode == 8) WriteStreamU32(dataSec, unchecked((uint)(int)re.Value));

                    nameOffs[i] = (int)nameSec.Length;
                    byte[] nb = Encoding.Unicode.GetBytes(name);
                    Write7Bit(nameSec, nb.Length);
                    nameSec.Write(nb, 0, nb.Length);
                    WriteStreamU32(nameSec, (uint)doff);
                }

                for (int i = 0; i < items.Count; i++) WriteStreamU32(ms, DotNetResHash(items[i].Key));
                for (int i = 0; i < items.Count; i++) WriteStreamU32(ms, (uint)nameOffs[i]);
                byte[] nameBytes = nameSec.ToArray();
                byte[] dataBytes = dataSec.ToArray();
                uint dataSecOff = (uint)(ms.Length + 4 + nameBytes.Length);
                WriteStreamU32(ms, dataSecOff);
                ms.Write(nameBytes, 0, nameBytes.Length);
                ms.Write(dataBytes, 0, dataBytes.Length);
                return ms.ToArray();
            }
        }

        static byte[] RepackSfx(byte[] stockBytes, int pk, byte[] newResBytes)
        {
            byte[] sfxStub = new byte[pk];
            Array.Copy(stockBytes, 0, sfxStub, 0, pk);
            byte[] newZip;
            using (var inMs = new MemoryStream(stockBytes, pk, stockBytes.Length - pk, false))
            using (var inZip = new ZipArchive(inMs, ZipArchiveMode.Read))
            using (var outMs = new MemoryStream())
            {
                using (var outZip = new ZipArchive(outMs, ZipArchiveMode.Create, true))
                {
                    foreach (var entry in inZip.Entries)
                    {
                        var dst = outZip.CreateEntry(entry.FullName, CompressionLevel.Optimal);
                        dst.LastWriteTime = entry.LastWriteTime;
                        using (var ds = dst.Open())
                        {
                            if (entry.FullName.Equals("DeviceUpdater.resources", StringComparison.OrdinalIgnoreCase))
                                ds.Write(newResBytes, 0, newResBytes.Length);
                            else
                                using (var ss = entry.Open()) ss.CopyTo(ds);
                        }
                    }
                }
                newZip = outMs.ToArray();
            }

            int eLfanew = (int)ReadU32(sfxStub, 0x3C);
            ushort optMagic = BitConverter.ToUInt16(sfxStub, eLfanew + 24);
            int secDirOff = eLfanew + 24 + (optMagic == 0x10B ? 128 : 144);
            uint certOff = ReadU32(sfxStub, secDirOff);
            uint certSz = ReadU32(sfxStub, secDirOff + 4);
            ulong oldLen = BitConverter.ToUInt64(sfxStub, pk - 8);
            ulong expOld = certSz > 0 ? (ulong)(certOff - (uint)pk) : (ulong)(stockBytes.Length - pk);
            if (oldLen != expOld) throw new Exception("SFX ZIP 长度头校验失败");

            WriteBytes(sfxStub, pk - 8, BitConverter.GetBytes((ulong)newZip.Length));
            WriteU32(sfxStub, secDirOff, 0);
            WriteU32(sfxStub, secDirOff + 4, 0);

            byte[] full = new byte[sfxStub.Length + newZip.Length];
            Array.Copy(sfxStub, 0, full, 0, sfxStub.Length);
            Array.Copy(newZip, 0, full, sfxStub.Length, newZip.Length);
            uint ck = CalcPeChecksum(full, eLfanew + 0x58);
            WriteU32(full, eLfanew + 0x58, ck);
            return full;
        }

        static uint CalcPeChecksum(byte[] data, int ckOff)
        {
            ulong sum = 0;
            for (int i = 0; i < data.Length; i += 2)
            {
                if (i == ckOff || i == ckOff + 2) continue;
                ushort w = (i + 1 < data.Length) ? (ushort)(data[i] | (data[i + 1] << 8)) : data[i];
                sum += w; sum = (sum & 0xFFFF) + (sum >> 16);
            }
            sum = (sum & 0xFFFF) + (sum >> 16);
            return (uint)((sum + (ulong)data.Length) & 0xFFFFFFFF);
        }

        static uint ReadU32(byte[] b, int off) { return BitConverter.ToUInt32(b, off); }
        static void WriteU32(byte[] b, int off, uint v) { byte[] t = BitConverter.GetBytes(v); Array.Copy(t, 0, b, off, 4); }
        static void WriteBytes(byte[] b, int off, byte[] src) { Array.Copy(src, 0, b, off, src.Length); }
        static void WriteStreamU32(MemoryStream ms, uint v) { byte[] t = BitConverter.GetBytes(v); ms.Write(t, 0, 4); }
        static string Sha256Hex(byte[] data) { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", ""); }
    }
}
