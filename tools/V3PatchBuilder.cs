// ============================================================================
// ViperV3Pro-OpenConfig — 非盈利开源研究项目 / Non-Profit Research Project
// Original Authors: Qiye-Theideamaker & loannes
// Original Repo:    https://github.com/Qiye-Theideamaker/ViperV3Pro-OpenConfig
// Copyright (c) 2026 Qiye-Theideamaker & loannes. All Rights Reserved.
//
// 【刷机须知】本工具与方案仅基于原厂正品标准硬件测试验证。市面上部分第三方搬板或
// 魔改鼠标可能存在非原厂硬件差异，强行刷机存在变砖风险；工具已启用原厂硬件特征
// 校验，请务必确认主板来源后再操作。
//
// 【严禁商用 · 严禁转载 · 允许署名二次开发】
// 本工具为 Razer Viper V3 Pro 零依赖离线固件补丁生成器（v2.1.03 · 原厂硬件白名单版）：
//   - 仅内嵌由 OpenV3Pro/openv3_stage3.c 编译的 5,576 字节纯自研 Thumb-2 补丁载荷；
//   - 绝不含任何雷蛇原厂固件二进制数据（100% 版权合规）；
//   - 默认强制执行 7 项原厂正品 Viper V3 Pro 硬件白名单校验（VID/PID/bcdDevice/USB描述符/
//     固件指纹/0B:80&8E传感签名/35K协议栈/出厂序列号/0x59芯片ID），非原厂异常主板弹窗硬拦截；
//   - 玩家自备雷蛇官网原厂 ViperV3Pro_00C100C0_FirmwareUpdater_v1.14.00_r2.exe，
//     用 USB 线直连原厂正品鼠标（拔掉接收器）后运行，自动在 patched_v3\ 生成：
//       1) ViperV3Pro_OpenV3_v1.20.01_FrameSync.exe  (非阻塞硬件帧同步 + 0x59 芯片白名单熔断)
//       2) ViperV3Pro_StockRollback_v1.20.99.exe      (100% 逐字节原厂 v1.14.00 无损回滚包)
//   - 均内置只刷鼠标安全锁 (DevFWUpdate1=0, FlashFWUpdate1=0)，绝不动 8K 无线接收器！
// ============================================================================

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

class V3PatchBuilder
{
    const string FW_VER_STR = "1.20.01";
    const string RB_VER_STR = "1.20.99";

    const string FLASH_DISCLAIMER =
        "【刷机须知】本工具与方案仅基于原厂正品标准硬件测试验证。市面上部分第三方搬板或魔改鼠标可能存在非原厂硬件差异，强行刷机存在变砖风险；工具已启用原厂硬件特征校验，请务必确认主板来源后再操作。";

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

    // 由 OpenV3Pro/openv3_stage3.c 通过 clang + build_v3p_stage3.py 纯自研编译链接的 5,576B Thumb-2 载荷
    const string PAYLOAD_BASE64 =
        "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" +
        "QXnJBwbQwXkRscB5BCgB2QAgcEcBIHBHAAA=";

    // ======================== Win32 原生 HID 与弹窗 API（零第三方依赖） ========================
    const int REPORT_BYTES = 91;
    const int ARG_BYTES = 80;
    const byte MOUSE_TX = 0x1F;
    static readonly IntPtr INVALID_HANDLE = new IntPtr(-1);

    [StructLayout(LayoutKind.Sequential)] struct SP_DEVICE_INTERFACE_DATA { public uint cbSize; public Guid InterfaceClassGuid; public uint Flags; public IntPtr Reserved; }
    [StructLayout(LayoutKind.Sequential)] struct HIDD_ATTRIBUTES { public uint Size; public ushort VendorID, ProductID, VersionNumber; }
    [StructLayout(LayoutKind.Sequential)] struct HIDP_CAPS { public ushort Usage, UsagePage, InputLen, OutputLen, FeatureLen; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] Reserved; public ushort NumLink, NumInBtn, NumInVal, NumInIdx, NumOutBtn, NumOutVal, NumOutIdx, NumFeatBtn, NumFeatVal, NumFeatIdx; }

    [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid g);
    [DllImport("hid.dll")] static extern bool HidD_GetAttributes(IntPtr h, ref HIDD_ATTRIBUTES a);
    [DllImport("hid.dll", CharSet = CharSet.Unicode)] static extern bool HidD_GetManufacturerString(IntPtr h, StringBuilder buf, uint bufLenBytes);
    [DllImport("hid.dll", CharSet = CharSet.Unicode)] static extern bool HidD_GetProductString(IntPtr h, StringBuilder buf, uint bufLenBytes);
    [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(IntPtr h, out IntPtr p);
    [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr p);
    [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr p, out HIDP_CAPS c);
    [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_SetFeature(IntPtr h, byte[] b, int len);
    [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_GetFeature(IntPtr h, byte[] b, int len);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr SetupDiGetClassDevsW(ref Guid g, string e, IntPtr p, uint f);
    [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiEnumDeviceInterfaces(IntPtr info, IntPtr d, ref Guid g, uint idx, ref SP_DEVICE_INTERFACE_DATA data);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetupDiGetDeviceInterfaceDetailW(IntPtr info, ref SP_DEVICE_INTERFACE_DATA data, IntPtr detail, uint sz, out uint req, IntPtr d);
    [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr info);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateFileW(string name, uint acc, uint share, IntPtr sa, uint disp, uint flags, IntPtr tpl);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);

    static void ShowPopup(string title, string body, bool isError)
    {
        if (Console.IsOutputRedirected) return;
        try { MessageBoxW(IntPtr.Zero, body, title, isError ? 0x00000010u : 0x00000040u); } catch { }
    }

    class ResEntry
    {
        public int TypeCode;
        public object Value;
        public ResEntry(int tc, object val) { TypeCode = tc; Value = val; }
    }

    static int Main(string[] args)
    {
        bool interactive = !Console.IsOutputRedirected;
        string stockExe = null;
        string outDir = null;

        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            if (string.IsNullOrEmpty(stockExe) && File.Exists(a)) { stockExe = Path.GetFullPath(a); continue; }
            if (string.IsNullOrEmpty(outDir) && !a.StartsWith("--")) { outDir = Path.GetFullPath(a); continue; }
        }

        try
        {
            if (string.IsNullOrEmpty(stockExe))
            {
                string[] dirs = new string[] { Environment.CurrentDirectory, AppDomain.CurrentDomain.BaseDirectory };
                string[] pats = new string[] { "*ViperV3Pro*1.14.00*.exe", "*00C100C0*1.14.00*.exe", "*FirmwareUpdater*1.14.00*.exe" };
                foreach (string d in dirs)
                {
                    if (string.IsNullOrEmpty(d) || !Directory.Exists(d)) continue;
                    foreach (string p in pats)
                    {
                        string[] found = Directory.GetFiles(d, p);
                        if (found.Length > 0) { stockExe = found[0]; break; }
                    }
                    if (!string.IsNullOrEmpty(stockExe)) break;
                }
            }

            Console.WriteLine("==========================================================================");
            Console.WriteLine("  Razer Viper V3 Pro — OpenV3 v" + FW_VER_STR + " 离线本地固件补丁生成器");
            Console.WriteLine("  Authors: Qiye-Theideamaker & loannes (原厂硬件白名单校验 · 零原厂二进制)");
            Console.WriteLine("==========================================================================");
            Console.WriteLine();
            Console.WriteLine(FLASH_DISCLAIMER);
            Console.WriteLine();

            // [步骤 0] 强制原厂正品 Viper V3 Pro 硬件白名单校验（凡与正品对不上的主板一律弹窗拦截！）
            string wlReport;
            if (!VerifyGenuineV3ProHardware(out wlReport))
            {
                Console.Error.WriteLine(wlReport);
                ShowPopup("[拦截] 原厂硬件白名单未通过 - 拒绝生成刷机包", wlReport, true);
                if (interactive) { Console.WriteLine("\n按任意键退出..."); Console.ReadKey(true); }
                return 2;
            }
            Console.WriteLine(wlReport);

            if (string.IsNullOrEmpty(stockExe) || !File.Exists(stockExe))
            {
                string missMsg =
                    "未找到官方原厂更新器！请按以下步骤操作：\r\n" +
                    "  1) 从雷蛇官网下载官方原厂更新器：ViperV3Pro_00C100C0_FirmwareUpdater_v1.14.00_r2.exe\r\n" +
                    "  2) 把该原厂 .exe 放到与 V3PatchBuilder.exe 同一目录后双击运行，或直接拖到本程序图标上；\r\n" +
                    "  3) 程序将在同目录 patched_v3\\ 下自动生成 v" + FW_VER_STR + " 帧同步固件与 v" + RB_VER_STR + " 原厂回滚包。";
                Console.WriteLine(missMsg);
                ShowPopup("未找到官方原厂更新器", missMsg, false);
                if (interactive) { Console.WriteLine("\n按任意键退出..."); Console.ReadKey(true); }
                return 1;
            }

            if (string.IsNullOrEmpty(outDir))
                outDir = Path.Combine(Path.GetDirectoryName(stockExe), "patched_v3");
            Directory.CreateDirectory(outDir);

            Console.WriteLine("原厂更新器: " + stockExe);
            Console.WriteLine("输出目录  : " + outDir);

            byte[] payload = Convert.FromBase64String(PAYLOAD_BASE64);
            string payloadSha = Sha256Hex(payload);
            if (!payloadSha.Equals(PAYLOAD_EXPECTED_SHA256, StringComparison.OrdinalIgnoreCase))
                throw new Exception("内置自研补丁载荷完整性校验失败！");
            Console.WriteLine("[1/5] 自研 OpenV3 v" + FW_VER_STR + " 载荷校验通过 (" + payload.Length + " B, SHA256=" + payloadSha.Substring(0, 16) + "...)");

            byte[] stockBytes = File.ReadAllBytes(stockExe);
            int pk = FindZipStart(stockBytes);
            if (pk < 8) throw new Exception("无效的自解压更新器：未找到内嵌 ZIP 签名");

            byte[] origRes = ExtractResourcesFromZip(stockBytes, pk);
            byte[] hdrBytes; int resVer; string[] resTypes;
            Dictionary<string, ResEntry> ed = ParseResources(origRes, out hdrBytes, out resVer, out resTypes);

            if (!ed.ContainsKey("Dev2FWLineNum"))
                throw new Exception("该更新器不是 Viper V3 Pro 官方 v1.14.00_r2 更新器（缺少 Dev2FWLineNum）");

            uint startRec;
            byte[] stockDev2 = ParseDev2IntelHex(ed, out startRec);
            VerifyStockSignatures(stockDev2);
            Console.WriteLine("[2/5] 官方 v1.14.00_r2 鼠标固件签名校验通过 (" + stockDev2.Length + " B, 5 个 Hook 位点 100% 匹配)");

            int padLen = (int)(PAYLOAD_FLASH_ADDR - (FLASH_BASE + (uint)stockDev2.Length));
            if (padLen < 0) throw new Exception("原厂固件镜像长度超出预期");
            byte[] patched = new byte[stockDev2.Length + padLen + payload.Length];
            Array.Copy(stockDev2, 0, patched, 0, stockDev2.Length);
            Array.Copy(payload, 0, patched, stockDev2.Length + padLen, payload.Length);

            uint newScatterLen = (PAYLOAD_FLASH_ADDR + (uint)payload.Length) - ORIG_SCATTER_SRC;
            if ((newScatterLen & 3) != 0 || ORIG_SCATTER_DST + newScatterLen >= 0x20038000)
                throw new Exception("ScatterLen 对齐或 RAM 边界校验失败");

            WriteU32(patched, (int)(SCATTER_LEN_ADDR - FLASH_BASE), newScatterLen);
            WriteBytes(patched, (int)(CLASS0B_CALLSITE      - FLASH_BASE), EncodeBL(CLASS0B_CALLSITE,      PAYLOAD_FLASH_ADDR + 0));
            WriteBytes(patched, (int)(MODE1_CALL1_BW        - FLASH_BASE), EncodeBW(MODE1_CALL1_BW,        PAYLOAD_FLASH_ADDR + 4));
            WriteBytes(patched, (int)(MODE1_CALL2_BL        - FLASH_BASE), EncodeBL(MODE1_CALL2_BL,        PAYLOAD_FLASH_ADDR + 4));
            WriteBytes(patched, (int)(MODE2_CALL_BL         - FLASH_BASE), EncodeBL(MODE2_CALL_BL,         PAYLOAD_FLASH_ADDR + 8));
            WriteBytes(patched, (int)(MOTION_BURST_CALLSITE - FLASH_BASE), EncodeBL(MOTION_BURST_CALLSITE, PAYLOAD_FLASH_ADDR + 12));
            WriteBytes(patched, (int)(VERSION_BYTES_ADDR    - FLASH_BASE), new byte[] { 0x01, 0x14, 0x01, 0x00 }); // v1.20.01
            Console.WriteLine("[3/5] 已注入 5 处实证 Hook、硬件帧同步与 0x59 芯片白名单熔断 (RAM 止于 0x" + (ORIG_SCATTER_DST + newScatterLen).ToString("X8") + ")");

            // 生成 OpenV3 v1.20.01 帧同步更新器（带只刷鼠标安全锁）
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
            edFw["DevFWUpdate1"]   = new ResEntry(8, 0); // 只刷鼠标安全锁：严禁改动接收器
            edFw["FlashFWUpdate1"] = new ResEntry(8, 0);
            edFw["DevFWUpdate2"]   = new ResEntry(8, 1);

            byte[] resFw = BuildResources(hdrBytes, resVer, resTypes, edFw);
            string fwVfwPath = Path.Combine(outDir, "ViperV3Pro_OpenV3_v" + FW_VER_STR + "_FrameSync.vfw");
            byte[] fwExeBytes = RepackSfx(stockBytes, pk, resFw);
            EncryptToVfw(fwExeBytes, fwVfwPath);
            Console.WriteLine("[4/5] 已生成加密帧同步固件 (.vfw): " + Path.GetFileName(fwVfwPath));
            Console.WriteLine("      大小=" + new FileInfo(fwVfwPath).Length + " B  SHA256=" + Sha256Hex(File.ReadAllBytes(fwVfwPath)));

            // 生成 v1.20.99 100% 原厂无损回滚包（加密 .vfw，同样带只刷鼠标安全锁）
            var edRb = new Dictionary<string, ResEntry>(ed, StringComparer.Ordinal);
            edRb["DevFWVer2"]      = new ResEntry(1, RB_VER_STR);
            edRb["DevFWUpdate1"]   = new ResEntry(8, 0);
            edRb["FlashFWUpdate1"] = new ResEntry(8, 0);
            edRb["DevFWUpdate2"]   = new ResEntry(8, 1);

            byte[] resRb = BuildResources(hdrBytes, resVer, resTypes, edRb);
            string rbVfwPath = Path.Combine(outDir, "ViperV3Pro_StockRollback_v" + RB_VER_STR + ".vfw");
            byte[] rbExeBytes = RepackSfx(stockBytes, pk, resRb);
            EncryptToVfw(rbExeBytes, rbVfwPath);
            Console.WriteLine("[5/5] 已生成加密原厂回滚包 (.vfw): " + Path.GetFileName(rbVfwPath));
            Console.WriteLine("      大小=" + new FileInfo(rbVfwPath).Length + " B  SHA256=" + Sha256Hex(File.ReadAllBytes(rbVfwPath)));

            Console.WriteLine();
            Console.WriteLine("[OK] 全部生成完成！安全使用提示：");
            Console.WriteLine("  1) 生成的 .vfw 加密固件包仅支持在 ViperConfig3.exe「固件」页内验真启动（无法直接双击）；");
            Console.WriteLine("  2) 刷机时彻底退出雷云、拔掉无线接收器、仅插 USB 线直连原厂正品鼠标；");
            Console.WriteLine("  3) 刷完新固件后驱动将自动清理新固件包并永久保留原厂回滚包；刷完请拔线开关拨 OFF 断电 >= 5 秒再开机。");
            if (interactive) { Console.WriteLine("\n按任意键退出..."); Console.ReadKey(true); }
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("\n[错误] " + ex.Message);
            ShowPopup("V3PatchBuilder 错误", ex.Message + "\r\n\r\n" + FLASH_DISCLAIMER, true);
            if (interactive) { Console.WriteLine("\n按任意键退出..."); Console.ReadKey(true); }
            return 1;
        }
    }

    // ======================== 7 项原厂正品 Viper V3 Pro 硬件白名单校验 ========================
    static byte PacketXor(byte[] p) { byte x = 0; for (int i = 3; i < 89; i++) x ^= p[i]; return x; }

    static bool HidMouseCmd(string devPath, byte cls, byte cmd, byte[] args, int len, out byte[] outBuf)
    {
        outBuf = new byte[ARG_BYTES];
        IntPtr h = CreateFileW(devPath, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (h == INVALID_HANDLE) return false;
        try
        {
            byte[] t = new byte[REPORT_BYTES];
            byte[] r = new byte[REPORT_BYTES];
            if (args != null && len > 0) Array.Copy(args, 0, t, 9, Math.Min(len, ARG_BYTES));
            t[2] = MOUSE_TX; t[6] = (byte)len; t[7] = cls; t[8] = cmd;
            t[89] = PacketXor(t);

            for (int attempt = 0; attempt < 3; attempt++)
            {
                if (!HidD_SetFeature(h, t, REPORT_BYTES)) return false;
                Thread.Sleep(attempt == 0 ? 8 : 18);
                int lastSt = -1;
                for (int poll = 0; poll < 10; poll++)
                {
                    Array.Clear(r, 0, r.Length);
                    if (!HidD_GetFeature(h, r, REPORT_BYTES)) return false;
                    if (r[0] == 0 && r[2] == t[2] && r[7] == t[7] && r[8] == t[8] && r[89] == PacketXor(r))
                    {
                        lastSt = r[1];
                        if (r[1] == 2) { Array.Copy(r, 9, outBuf, 0, ARG_BYTES); return true; }
                        if (r[1] != 0 && r[1] != 1) break;
                    }
                    Thread.Sleep(8);
                }
                if (lastSt != 0 && lastSt != 1) break;
            }
            return false;
        }
        finally { CloseHandle(h); }
    }

    static bool IsPlausibleStockSerial(string sn)
    {
        if (string.IsNullOrEmpty(sn) || sn.Length < 10 || sn.Length > 22) return false;
        char first = sn[0]; bool allSame = true;
        for (int i = 0; i < sn.Length; i++)
        {
            char c = sn[i];
            if (!((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_')) return false;
            if (c != first) allSame = false;
        }
        return !allSame;
    }

    static string MaskSerial(string sn)
    {
        if (string.IsNullOrEmpty(sn)) return "-";
        if (sn.Length <= 6) return sn;
        return sn.Substring(0, 4) + new string('*', sn.Length - 6) + sn.Substring(sn.Length - 2);
    }

    static int ScorePath(string path, ushort up, ushort u)
    {
        int s = 0; string p = (path ?? "").ToUpperInvariant();
        if (p.Contains("MI_00")) s += 40; else if (p.Contains("MI_01")) s += 25; else if (p.Contains("MI_02")) s += 15;
        if (up == 0x01 && u == 0x02) s += 30; else if (up >= 0xFF00) s += 20;
        return s;
    }

    static bool VerifyGenuineV3ProHardware(out string report)
    {
        var checks = new List<string>();
        var fails = new List<string>();
        bool hasDongle = false;
        var otherPids = new HashSet<ushort>();
        var cands = new List<Tuple<string, ushort, string, string, int>>();

        Guid g; HidD_GetHidGuid(out g);
        IntPtr info = SetupDiGetClassDevsW(ref g, null, IntPtr.Zero, 0x12);
        if (info != INVALID_HANDLE)
        {
            try
            {
                for (uint i = 0; ; i++)
                {
                    var iface = new SP_DEVICE_INTERFACE_DATA { cbSize = (uint)Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA)) };
                    if (!SetupDiEnumDeviceInterfaces(info, IntPtr.Zero, ref g, i, ref iface)) break;
                    uint req;
                    SetupDiGetDeviceInterfaceDetailW(info, ref iface, IntPtr.Zero, 0, out req, IntPtr.Zero);
                    if (req < 6 || req > 65536) continue;
                    IntPtr mem = Marshal.AllocHGlobal((int)req);
                    try
                    {
                        Marshal.WriteInt32(mem, IntPtr.Size == 8 ? 8 : 6);
                        uint dummy;
                        if (!SetupDiGetDeviceInterfaceDetailW(info, ref iface, mem, req, out dummy, IntPtr.Zero)) continue;
                        string path = Marshal.PtrToStringUni(new IntPtr(mem.ToInt64() + 4));
                        if (!path.ToUpperInvariant().Contains("VID_1532")) continue;
                        IntPtr h = CreateFileW(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                        if (h == INVALID_HANDLE) continue;
                        try
                        {
                            var attr = new HIDD_ATTRIBUTES { Size = (uint)Marshal.SizeOf(typeof(HIDD_ATTRIBUTES)) };
                            IntPtr pp;
                            if (!HidD_GetAttributes(h, ref attr) || attr.VendorID != 0x1532) continue;
                            if (attr.ProductID == 0x00C1 || attr.ProductID == 0x00B3 || attr.ProductID == 0x00A4 || attr.ProductID == 0x00DF) hasDongle = true;
                            if (attr.ProductID != 0x00C0) { otherPids.Add(attr.ProductID); continue; }
                            if (!HidD_GetPreparsedData(h, out pp)) continue;
                            HIDP_CAPS caps;
                            bool ok = HidP_GetCaps(pp, out caps) == 0x00110000 && caps.FeatureLen == REPORT_BYTES;
                            HidD_FreePreparsedData(pp);
                            if (!ok) continue;

                            var mfgSb = new StringBuilder(128);
                            var prodSb = new StringBuilder(128);
                            string mfg = HidD_GetManufacturerString(h, mfgSb, 256) ? mfgSb.ToString().Trim() : "";
                            string prod = HidD_GetProductString(h, prodSb, 256) ? prodSb.ToString().Trim() : "";
                            cands.Add(Tuple.Create(path, attr.VersionNumber, mfg, prod, ScorePath(path, caps.UsagePage, caps.Usage)));
                        }
                        finally { CloseHandle(h); }
                    }
                    finally { Marshal.FreeHGlobal(mem); }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(info); }
        }

        if (cands.Count == 0)
        {
            var sb0 = new StringBuilder();
            sb0.AppendLine("[拦截] 原厂硬件白名单拦截：未检测到原厂正品 Viper V3 Pro USB 有线直连 (PID=0x00C0)！");
            sb0.AppendLine();
            if (hasDongle)
                sb0.AppendLine("  [X] 检测到无线接收器在线，但未用 USB 线直连标准版 V3 Pro (0x00C0)。请先拔掉无线接收器并插线直连鼠标后再运行！");
            else if (otherPids.Count > 0)
            {
                var ps = new List<string>(); foreach (ushort p in otherPids) ps.Add("0x" + p.ToString("X4"));
                sb0.AppendLine("  [X] 检测到非白名单设备 PID (" + string.Join(", ", ps) + ")，与原厂标准版 V3 Pro (0x00C0) 不符，已强制拒绝！");
            }
            else
                sb0.AppendLine("  [X] 请用 USB 线直连原厂正品 Razer Viper V3 Pro 并彻底退出雷云后重新运行（确保通过硬件校验）。");
            sb0.AppendLine();
            sb0.AppendLine(FLASH_DISCLAIMER);
            report = sb0.ToString();
            return false;
        }

        cands.Sort((a, b) => b.Item5.CompareTo(a.Item5));
        Tuple<string, ushort, string, string, int> picked = cands[0];
        for (int i = 0; i < cands.Count; i++)
        {
            byte[] tmp;
            if (HidMouseCmd(cands[i].Item1, 0, 0x87, new byte[4], 4, out tmp)) { picked = cands[i]; break; }
        }

        // 1. USB 硬件身份
        bool ok1 = (picked.Item2 != 0x0000 && picked.Item2 != 0xFFFF);
        checks.Add(string.Format("  {0} [1/7] USB 硬件身份: VID=0x1532 PID=0x00C0 bcdDevice=0x{1:X4} FeatureLen=91", ok1 ? "[OK]" : "[FAIL]", picked.Item2));
        if (!ok1) fails.Add("USB 硬件版本号 bcdDevice=0x" + picked.Item2.ToString("X4") + " 异常（无效硬件修订号）");

        // 2. USB 描述符（兼容部分 Windows 复合 HID 接口 Manufacturer 返回空，要求产品名必含 Razer + Viper V3 Pro 且非空厂商名必含 Razer）
        bool ok2 = (string.IsNullOrWhiteSpace(picked.Item3) || picked.Item3.IndexOf("Razer", StringComparison.OrdinalIgnoreCase) >= 0)
                && picked.Item4.IndexOf("Razer", StringComparison.OrdinalIgnoreCase) >= 0
                && picked.Item4.IndexOf("Viper V3 Pro", StringComparison.OrdinalIgnoreCase) >= 0;
        checks.Add(string.Format("  {0} [2/7] USB 描述符: 厂商=\"{1}\" 产品=\"{2}\"", ok2 ? "[OK]" : "[FAIL]", string.IsNullOrEmpty(picked.Item3) ? "(空)" : picked.Item3, picked.Item4));
        if (!ok2) fails.Add("USB 厂商/产品名称与原厂正品标准 (Razer / Viper V3 Pro) 不符");

        // 3. 固件指纹 (00:87 + 00:81)
        byte[] o87, o81;
        bool has87 = HidMouseCmd(picked.Item1, 0, 0x87, new byte[4], 4, out o87);
        bool has81 = HidMouseCmd(picked.Item1, 0, 0x81, new byte[2], 2, out o81);
        string fwStr = has87 ? string.Format("{0}.{1:D2}.{2:D2}", o87[0], o87[1], o87[2]) : "无响应";
        bool ok3 = has87 && has81 && o87[0] == 1 && (o87[1] <= 15 || (o87[1] >= 18 && o87[1] <= 25)) && o81[0] == o87[0] && o81[1] == o87[1];
        checks.Add(string.Format("  {0} [3/7] 固件版本指纹 (00:87/00:81): v{1}", ok3 ? "[OK]" : "[FAIL]", fwStr));
        if (!ok3) fails.Add("固件版本指纹异常 (v" + fwStr + ")，非原厂正品 V3 Pro 标准固件家族");

        // 4. 原厂传感器声明与能力指纹 (0B:80 + 0B:8E，重试防抖)
        byte[] o80 = new byte[2];
        bool ok80 = false;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            byte[] tmp80;
            if (HidMouseCmd(picked.Item1, 11, 0x80, new byte[2], 2, out tmp80))
            {
                o80 = tmp80;
                if (o80[0] == 0x01 && o80[1] == 0x04) { ok80 = true; break; }
            }
            if (attempt < 2) Thread.Sleep(20);
        }
        byte[] o8e = new byte[6];
        bool ok8e = false;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            byte[] tmp8e;
            if (HidMouseCmd(picked.Item1, 11, 0x8E, new byte[6], 6, out tmp8e))
            {
                o8e = tmp8e;
                if (o8e[0] == 0x04 && o8e[1] == 0x00 && o8e[2] == 0x00 && o8e[3] == 0x00 && o8e[4] == 0x08 && o8e[5] == 0x12)
                { ok8e = true; break; }
            }
            if (attempt < 2) Thread.Sleep(20);
        }
        bool ok4 = ok80 && ok8e;
        checks.Add(string.Format("  {0} [4/7] 原厂传感签名 (0B:80/0B:8E): 80=[{1:X2},{2:X2}] 8E=[{3:X2}..{4:X2},{5:X2}]", ok4 ? "[OK]" : "[FAIL]", o80[0], o80[1], o8e[0], o8e[4], o8e[5]));
        if (!ok4) fails.Add("原厂传感器声明/能力指纹 (0B:80 / 0B:8E) 与正品 V3 Pro 标准不符，疑似非原厂硬件！");

        // 5. 35K 原生协议栈 (04:86 + 0B:8B + 0B:90 + 0B:94)
        byte[] dpiReq = new byte[80]; dpiReq[0] = 1;
        byte[] oDpi, oLod, oDyn, oRot;
        bool ok5 = HidMouseCmd(picked.Item1, 4, 0x86, dpiReq, 80, out oDpi) && oDpi[0] == 1 && oDpi[2] >= 1 && oDpi[2] <= 5
                && HidMouseCmd(picked.Item1, 11, 0x8B, new byte[] { 0, 4, 0, 0 }, 4, out oLod)
                && HidMouseCmd(picked.Item1, 11, 0x90, new byte[] { 0, 0 }, 2, out oDyn)
                && HidMouseCmd(picked.Item1, 11, 0x94, new byte[] { 0, 0, 0 }, 3, out oRot);
        checks.Add(string.Format("  {0} [5/7] Focus Pro 35K 原生协议栈 (DPI/LOD/动态灵敏度/旋转角): {1}", ok5 ? "[OK]" : "[FAIL]", ok5 ? "完整通过" : "不完整"));
        if (!ok5) fails.Add("Focus Pro 35K Gen-2 原生协议特征不完整，非标准正品主板！");

        // 6. 出厂序列号指纹 (00:82，重试防抖)
        string sn = "";
        bool hasSn = false;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            byte[] oSn;
            if (HidMouseCmd(picked.Item1, 0, 0x82, new byte[22], 22, out oSn))
            {
                int l = 0; while (l < 22 && oSn[l] != 0) l++;
                string cand = Encoding.ASCII.GetString(oSn, 0, l).Trim();
                hasSn = true;
                sn = cand;
                if (IsPlausibleStockSerial(cand)) break;
            }
            if (attempt < 2) Thread.Sleep(20);
        }
        bool ok6 = hasSn && IsPlausibleStockSerial(sn);
        checks.Add(string.Format("  {0} [6/7] 原厂出厂序列号指纹 (00:82): {1}", ok6 ? "[OK]" : "[FAIL]", ok6 ? MaskSerial(sn) : "(缺失/异常)"));
        if (!ok6) fails.Add("原厂出厂序列号 (00:82) 缺失或格式异常，不符合原厂正品工厂区特征！");

        // 7. 物理传感器芯片 ID（若已运行 OpenV3 固件）
        byte[] oPing;
        if (HidMouseCmd(picked.Item1, 11, 0x89, new byte[22], 22, out oPing) && oPing[0] == 'Q' && oPing[1] == 'Y' && oPing[2] == '3' && oPing[3] == 'P')
        {
            byte[] oSpi;
            byte chipPid = 0;
            bool spiOk = HidMouseCmd(picked.Item1, 11, 0x89, new byte[] { 2, 0, 0x00, 1 }, 4, out oSpi) && oSpi[0] == 0xAA;
            if (spiOk) chipPid = oSpi[3]; else if (oPing[21] != 0) { chipPid = oPing[21]; spiOk = true; }
            bool ok7 = spiOk && chipPid == 0x59 && oPing[20] != 2;
            checks.Add(string.Format("  {0} [7/7] 传感器物理芯片 ID (b00:00): 0x{1:X2} (原厂白名单: 0x59)", ok7 ? "[OK]" : "[FAIL]", chipPid));
            if (!ok7) fails.Add(string.Format("实测光学传感器芯片 ID=0x{0:X2} 非原厂标准 0x59，已强制拦截！", chipPid));
        }
        else
        {
            checks.Add("  [OK] [7/7] 传感器物理芯片校验: 原厂未刷机态（v" + FW_VER_STR + " 固件已内置 0x59 芯片白名单二次熔断）");
        }

        if (hasDongle)
            fails.Add("检测到无线接收器仍插在电脑上！请先拔掉无线接收器，仅保留鼠标 USB 有线直连后再操作。");

        var sb = new StringBuilder();
        if (fails.Count == 0)
        {
            sb.AppendLine("[PASS] 原厂正品 Viper V3 Pro 硬件白名单 7 项校验全部通过！");
            foreach (string c in checks) sb.AppendLine(c);
            report = sb.ToString();
            return true;
        }
        sb.AppendLine("[拦截] 原厂硬件白名单校验未通过，已拦截操作以防变砖！");
        sb.AppendLine();
        foreach (string c in checks) sb.AppendLine(c);
        sb.AppendLine();
        sb.AppendLine("【拦截原因】");
        foreach (string f in fails) sb.AppendLine("  [X] " + f);
        sb.AppendLine();
        sb.AppendLine(FLASH_DISCLAIMER);
        report = sb.ToString();
        return false;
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
        if (diff < -16777216 || diff > 16777214 || (diff & 1) != 0)
            throw new Exception("Thumb-2 branch out of range");
        int s  = (diff >> 24) & 1;
        int i1 = (diff >> 23) & 1;
        int i2 = (diff >> 22) & 1;
        int j1 = (~(i1 ^ s)) & 1;
        int j2 = (~(i2 ^ s)) & 1;
        int imm10 = (diff >> 12) & 0x3FF;
        int imm11 = (diff >> 1) & 0x7FF;
        ushort hw1 = (ushort)(0xF000 | (s << 10) | imm10);
        ushort hw2 = (ushort)((isBl ? 0xD000 : 0x9000) | (j1 << 13) | (j2 << 11) | imm11);
        return new byte[] { (byte)(hw1 & 0xFF), (byte)(hw1 >> 8), (byte)(hw2 & 0xFF), (byte)(hw2 >> 8) };
    }
    static byte[] EncodeBL(uint f, uint t) { return EncodeBranch32(f, t, true); }
    static byte[] EncodeBW(uint f, uint t) { return EncodeBranch32(f, t, false); }

    static int FindZipStart(byte[] data)
    {
        for (int i = 0; i <= data.Length - 4; i++)
            if (data[i] == 0x50 && data[i + 1] == 0x4B && data[i + 2] == 0x03 && data[i + 3] == 0x04)
                return i;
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
                    using (var outMs = new MemoryStream())
                    {
                        s.CopyTo(outMs);
                        return outMs.ToArray();
                    }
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
            else if (rtype == 4)
                ext = Convert.ToUInt32(line.Substring(9, 4), 16);
            else if (rtype == 5)
                startRec = Convert.ToUInt32(line.Substring(9, 8), 16);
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
        sb.Append(':');
        sb.Append(payload.Length.ToString("X2"));
        sb.Append(addr16.ToString("X4"));
        sb.Append(rtype.ToString("X2"));
        for (int i = 0; i < payload.Length; i++)
        {
            sum += payload[i];
            sb.Append(payload[i].ToString("X2"));
        }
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
            if (hi != curHi)
            {
                lines.Add(IHexRecord(0, 4, new byte[] { (byte)(hi >> 8), (byte)(hi & 0xFF) }));
                curHi = hi;
            }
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

    // ======================== .NET .resources 编解码（与原厂 100% 字节对齐） ========================
    static int Read7Bit(byte[] buf, ref int pos)
    {
        int v = 0, shift = 0;
        while (true)
        {
            byte b = buf[pos++];
            v |= (b & 0x7F) << shift;
            if ((b & 0x80) == 0) return v;
            shift += 7;
        }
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
        for (int i = 0; i < numTypes; i++)
        {
            int l = Read7Bit(buf, ref pos);
            types[i] = Encoding.UTF8.GetString(buf, pos, l);
            pos += l;
        }
        int pad = (8 - (pos % 8)) % 8;
        pos += pad;
        pos += numRes * 4;
        int[] nameOffs = new int[numRes];
        for (int i = 0; i < numRes; i++) { nameOffs[i] = (int)ReadU32(buf, pos); pos += 4; }
        int dataSecOff = (int)ReadU32(buf, pos); pos += 4;
        int nameSecOff = pos;

        var dict = new Dictionary<string, ResEntry>(numRes, StringComparer.Ordinal);
        for (int i = 0; i < numRes; i++)
        {
            int np = nameSecOff + nameOffs[i];
            int nl = Read7Bit(buf, ref np);
            string name = Encoding.Unicode.GetString(buf, np, nl);
            np += nl;
            int doff = (int)ReadU32(buf, np);

            int dp = dataSecOff + doff;
            int tc = Read7Bit(buf, ref dp);
            object val;
            if (tc == 1)
            {
                int sl = Read7Bit(buf, ref dp);
                val = Encoding.UTF8.GetString(buf, dp, sl);
            }
            else if (tc == 2) val = (buf[dp] != 0);
            else if (tc == 8) val = (int)ReadU32(buf, dp);
            else throw new Exception("Unsupported resource typeCode " + tc + " for " + name);
            dict[name] = new ResEntry(tc, val);
        }
        return dict;
    }

    static uint DotNetResHash(string name)
    {
        uint h = 5381;
        for (int i = 0; i < name.Length; i++) h = unchecked(((h << 5) + h) ^ name[i]);
        return h;
    }

    static byte[] BuildResources(byte[] hdrBytes, int ver, string[] types, Dictionary<string, ResEntry> ed)
    {
        var items = new List<KeyValuePair<string, ResEntry>>(ed);
        items.Sort((a, b) =>
        {
            int ha = unchecked((int)DotNetResHash(a.Key));
            int hb = unchecked((int)DotNetResHash(b.Key));
            int c = ha.CompareTo(hb);
            return c != 0 ? c : StringComparer.Ordinal.Compare(a.Key, b.Key);
        });

        using (var ms = new MemoryStream())
        {
            ms.Write(hdrBytes, 0, hdrBytes.Length);
            WriteStreamU32(ms, (uint)ver);
            WriteStreamU32(ms, (uint)items.Count);
            WriteStreamU32(ms, (uint)types.Length);
            foreach (string t in types)
            {
                byte[] tb = Encoding.UTF8.GetBytes(t);
                Write7Bit(ms, tb.Length);
                ms.Write(tb, 0, tb.Length);
            }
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
                if (re.TypeCode == 1)
                {
                    byte[] vb = Encoding.UTF8.GetBytes((string)re.Value);
                    Write7Bit(dataSec, vb.Length);
                    dataSec.Write(vb, 0, vb.Length);
                }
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
        uint certSz  = ReadU32(sfxStub, secDirOff + 4);
        ulong oldLen = BitConverter.ToUInt64(sfxStub, pk - 8);
        ulong expOld = certSz > 0 ? (ulong)(certOff - (uint)pk) : (ulong)(stockBytes.Length - pk);
        if (oldLen != expOld)
            throw new Exception("SFX ZIP 长度头校验失败: " + oldLen + " vs " + expOld);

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
            sum += w;
            sum = (sum & 0xFFFF) + (sum >> 16);
        }
        sum = (sum & 0xFFFF) + (sum >> 16);
        return (uint)((sum + (ulong)data.Length) & 0xFFFFFFFF);
    }

    static uint ReadU32(byte[] b, int off) { return BitConverter.ToUInt32(b, off); }
    static void WriteU32(byte[] b, int off, uint v) { byte[] t = BitConverter.GetBytes(v); Array.Copy(t, 0, b, off, 4); }
    static void WriteBytes(byte[] b, int off, byte[] src) { Array.Copy(src, 0, b, off, src.Length); }
    static void WriteStreamU32(MemoryStream ms, uint v) { byte[] t = BitConverter.GetBytes(v); ms.Write(t, 0, 4); }
    static string Sha256Hex(byte[] data) { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", ""); }

    static void EncryptToVfw(byte[] plainExe, string outVfwPath)
    {
        byte[] magic = Encoding.ASCII.GetBytes("QYV3FW01");
        byte[] key;
        using (var sha = SHA256.Create()) key = sha.ComputeHash(Encoding.UTF8.GetBytes("Qiye-ViperConfig3-OpenV3-SealedFirmware-2026#V3P"));
        byte[] plainSha;
        using (var sha = SHA256.Create()) plainSha = sha.ComputeHash(plainExe);
        byte[] iv = new byte[16];
        using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(iv);
        byte[] cipher;
        using (var aes = new AesManaged())
        {
            aes.KeySize = 256; aes.Mode = CipherMode.CBC; aes.Padding = PaddingMode.PKCS7;
            aes.Key = key; aes.IV = iv;
            using (var ms = new MemoryStream())
            {
                using (var cs = new CryptoStream(ms, aes.CreateEncryptor(), CryptoStreamMode.Write))
                { cs.Write(plainExe, 0, plainExe.Length); cs.FlushFinalBlock(); }
                cipher = ms.ToArray();
            }
        }
        using (var fs = new FileStream(outVfwPath, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            fs.Write(magic, 0, 8);
            byte[] lb = BitConverter.GetBytes((long)plainExe.Length);
            fs.Write(lb, 0, 8);
            fs.Write(iv, 0, 16);
            fs.Write(plainSha, 0, 32);
            fs.Write(cipher, 0, cipher.Length);
        }
    }
}
