// ============================================================================
// ViperV3Pro-OpenConfig — 非盈利开源研究项目 / Non-Profit Research Project
// Original Authors: Qiye-Theideamaker & loannes
// Original Repo:    https://github.com/Qiye-Theideamaker/ViperV3Pro-OpenConfig
// Copyright (c) 2026 Qiye-Theideamaker & loannes. All Rights Reserved.
//
// 【严禁商用 · 严禁转载 · 允许署名二次开发】
// 本工具为 Razer Viper V3 Pro 零依赖离线固件补丁生成器（对标 V4 PatchBuilderV7）：
//   - 仅内嵌由 OpenV3Pro/openv3_stage3.c 编译的 4,988 字节纯自研 Thumb-2 补丁载荷；
//   - 绝不含任何雷蛇原厂固件二进制数据（100% 版权合规）；
//   - 玩家自备雷蛇官网原厂 ViperV3Pro_00C100C0_FirmwareUpdater_v1.14.00_r2.exe，
//     拖到 V3PatchBuilder.exe 上或放同目录双击运行，1 秒在 patched_v3\ 自动生成：
//       1) ViperV3Pro_OpenV3_v1.20.00_FrameSync.exe  (全自研非阻塞硬件帧同步 + Flash 持久化)
//       2) ViperV3Pro_StockRollback_v1.20.99.exe      (100% 逐字节原厂 v1.14.00 无损回滚包)
//   - 均内置只刷鼠标安全锁 (DevFWUpdate1=0, FlashFWUpdate1=0)，绝不动 8K 无线接收器！
// ============================================================================

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

class V3PatchBuilder
{
    const string FW_VER_STR = "1.20.00";
    const string RB_VER_STR = "1.20.99";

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

    const string PAYLOAD_EXPECTED_SHA256 = "EAE70042CFDFBD57ADCEB59B03AB93AD35F7C7342A069197A83EA301EEA97A81";

    // 由 OpenV3Pro/openv3_stage3.c 通过 clang + build_v3p_stage3.py 纯自研编译链接的 4,988B Thumb-2 载荷
    const string PAYLOAD_BASE64 =
        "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";

    class ResEntry
    {
        public int TypeCode;
        public object Value;
        public ResEntry(int tc, object val) { TypeCode = tc; Value = val; }
    }

    static int Main(string[] args)
    {
        bool interactive = !Console.IsOutputRedirected;
        try
        {
            string stockExe = null;
            string outDir = null;
            if (args.Length >= 1 && File.Exists(args[0])) stockExe = Path.GetFullPath(args[0]);
            if (args.Length >= 2) outDir = Path.GetFullPath(args[1]);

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
            Console.WriteLine("  Authors: Qiye-Theideamaker & loannes (零雷蛇原厂二进制 · 仅自研补丁)");
            Console.WriteLine("==========================================================================");

            if (string.IsNullOrEmpty(stockExe) || !File.Exists(stockExe))
            {
                Console.WriteLine();
                Console.WriteLine("未找到官方原厂更新器！请按以下步骤操作：");
                Console.WriteLine("  1) 从雷蛇官网下载官方原厂更新器：ViperV3Pro_00C100C0_FirmwareUpdater_v1.14.00_r2.exe");
                Console.WriteLine("  2) 把该原厂 .exe 放到与 V3PatchBuilder.exe 同一目录后双击运行，或直接拖到本程序图标上；");
                Console.WriteLine("  3) 程序将在同目录 patched_v3\\ 下自动生成 v" + FW_VER_STR + " 帧同步固件与 v" + RB_VER_STR + " 原厂回滚包。");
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
            WriteBytes(patched, (int)(VERSION_BYTES_ADDR    - FLASH_BASE), new byte[] { 0x01, 0x14, 0x00, 0x00 }); // v1.20.00
            Console.WriteLine("[3/5] 已注入 5 处实证 Hook 与非阻塞硬件帧同步载荷 (RAM 止于 0x" + (ORIG_SCATTER_DST + newScatterLen).ToString("X8") + ")");

            // 生成 OpenV3 v1.20.00 帧同步更新器（带只刷鼠标安全锁）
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
            string fwExePath = Path.Combine(outDir, "ViperV3Pro_OpenV3_v" + FW_VER_STR + "_FrameSync.exe");
            byte[] fwExeBytes = RepackSfx(stockBytes, pk, resFw);
            File.WriteAllBytes(fwExePath, fwExeBytes);
            Console.WriteLine("[4/5] 已生成帧同步固件: " + Path.GetFileName(fwExePath));
            Console.WriteLine("      大小=" + fwExeBytes.Length + " B  SHA256=" + Sha256Hex(fwExeBytes));

            // 生成 v1.20.99 100% 原厂无损回滚包（同样带只刷鼠标安全锁）
            var edRb = new Dictionary<string, ResEntry>(ed, StringComparer.Ordinal);
            edRb["DevFWVer2"]      = new ResEntry(1, RB_VER_STR);
            edRb["DevFWUpdate1"]   = new ResEntry(8, 0);
            edRb["FlashFWUpdate1"] = new ResEntry(8, 0);
            edRb["DevFWUpdate2"]   = new ResEntry(8, 1);

            byte[] resRb = BuildResources(hdrBytes, resVer, resTypes, edRb);
            string rbExePath = Path.Combine(outDir, "ViperV3Pro_StockRollback_v" + RB_VER_STR + ".exe");
            byte[] rbExeBytes = RepackSfx(stockBytes, pk, resRb);
            File.WriteAllBytes(rbExePath, rbExeBytes);
            Console.WriteLine("[5/5] 已生成原厂回滚包: " + Path.GetFileName(rbExePath));
            Console.WriteLine("      大小=" + rbExeBytes.Length + " B  SHA256=" + Sha256Hex(rbExeBytes));

            Console.WriteLine();
            Console.WriteLine("✓ 全部生成完成！刷机安全提示：");
            Console.WriteLine("  1) 彻底退出雷云、拔掉无线接收器、仅插 USB 线直连鼠标，运行上面生成的 .exe；");
            Console.WriteLine("  2) 刷完后务必：拔掉 USB 线 -> 底部开关拨 OFF 断电 >= 5 秒 -> 再拨 ON！");
            Console.WriteLine("  3) 把 patched_v3 文件夹留在 ViperConfig3.exe 同级目录，即可在驱动「固件」页直接一键管理。");
            if (interactive) { Console.WriteLine("\n按任意键退出..."); Console.ReadKey(true); }
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("\n[错误] " + ex.Message);
            if (interactive) { Console.WriteLine("\n按任意键退出..."); Console.ReadKey(true); }
            return 1;
        }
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
        pos += numRes * 4; // hashes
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
}
