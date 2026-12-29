// ============================================================================
// OpenMouseHub · Viper V3 Pro 全自研协议层 (OpenV3 Native Protocol v2)
// 100% 基于官方原厂 v1.14.00_r2 从头自研，零第三方魔改代码依赖：
//   - 私有通道：Class 0x0B, cmd 0x89, Magic "QY3P"
//   - 真正掉电持久化：nRF52840 空闲 Flash 页 0x098000 (16B "QYV3" + XOR^0xA5)
//   - 单包 13ms 批量读 16 个 Focus Pro 35K Gen-2 (PID=0x59) 寄存器 (op=0x03)
//   - 单包落盘 Flash 并立即生效 (op=0x05) / 一键清槽秒回原厂 (op=0x06)
//   - 持久 HID 句柄 + 精准 0xBB/BUSY 重试 + 曲线/按键按需懒加载
// ============================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using OpenMouseHub.Core;

namespace OpenMouseHub.V3
{
    public class DeviceEntry
    {
        public ushort Pid;
        public string Path;
        public string InstanceId;
        public string DisplayName;
        public bool IsWired { get { return Pid == 0x00C0 || Pid == 0x00DE; } }
        public bool IsWireless { get { return !IsWired; } }
        public override string ToString() { return DisplayName; }
    }

    public class DpiStage
    {
        public int Index;
        public int X;
        public int Y;
        public ushort Extra;
        public DpiStage Clone() { return new DpiStage { Index = Index, X = X, Y = Y, Extra = Extra }; }
    }

    /// <summary>
    /// 存于 nRF52840 空闲 Flash 页 0x098000 的 16 字节真正掉电持久化配置块
    /// </summary>
    public class OpenV3PersistConfig
    {
        public const byte MASK_FPS        = 0x01;
        public const byte MASK_DEADZONE   = 0x02;
        public const byte MASK_LANDING    = 0x04;
        public const byte MASK_HIGHDPI    = 0x08;
        public const byte MASK_MOTIONSYNC = 0x10;
        public const byte MASK_DOWNSHIFT  = 0x20;
        public const byte MASK_NO_REST    = 0x40;
        public const byte MASK_FRAMESYNC  = 0x80;

        public const byte FLAG_MOTIONSYNC   = 0x01;
        public const byte FLAG_NO_DOWNSHIFT = 0x02;
        public const byte FLAG_NO_REST      = 0x04;
        public const byte FLAG_FRAMESYNC    = 0x08;

        public bool Valid;
        public byte FormatVer = 1;
        public byte EnableMask;
        public byte Flags;
        public byte FpsMode;       // 0=原厂动态, 1=13K(0x1A), 2=16K(0x14), 3=20K(0x11/0x10), 4=原厂高帧(0x25)
        public byte Deadzone = 32;      // 0..63 (b06:6B，与 V4P 完全一致)
        public byte LandingVal = 0x02;  // 0..32 连续微调 (b0C:4D + b18:54，与 V4P 完全一致；0x02=V3P原厂，0x20=V4P默认)
        public byte HighDpiVal = 0x80;  // 0x00 / 0x80(原厂) / 0x81 / 0x83

        public bool MotionSyncOn       { get { return (Flags & FLAG_MOTIONSYNC) != 0; } set { if (value) Flags |= FLAG_MOTIONSYNC; else Flags = (byte)(Flags & ~FLAG_MOTIONSYNC); } }
        public bool DownshiftDisabled  { get { return (Flags & FLAG_NO_DOWNSHIFT) != 0; } set { if (value) Flags |= FLAG_NO_DOWNSHIFT; else Flags = (byte)(Flags & ~FLAG_NO_DOWNSHIFT); } }
        public bool RestDisabled       { get { return (Flags & FLAG_NO_REST) != 0; } set { if (value) Flags |= FLAG_NO_REST; else Flags = (byte)(Flags & ~FLAG_NO_REST); } }
        public bool FrameSyncOn        { get { return (EnableMask & MASK_FRAMESYNC) != 0 && (Flags & FLAG_FRAMESYNC) != 0; } set { if (value) { EnableMask |= MASK_FRAMESYNC; Flags |= FLAG_FRAMESYNC; } else { Flags = (byte)(Flags & ~FLAG_FRAMESYNC); } } }

        public byte[] ToBytes16()
        {
            byte[] b = new byte[16];
            b[0] = (byte)'Q'; b[1] = (byte)'Y'; b[2] = (byte)'V'; b[3] = (byte)'3';
            b[4] = FormatVer;
            b[5] = EnableMask;
            b[6] = Flags;
            b[7] = FpsMode;
            b[8] = Deadzone;
            b[9] = LandingVal;
            b[10] = HighDpiVal;
            byte acc = 0xA5;
            for (int i = 0; i < 15; i++) acc ^= b[i];
            b[15] = acc;
            return b;
        }

        public static OpenV3PersistConfig FromBytes16(byte[] b, int off)
        {
            var c = new OpenV3PersistConfig();
            if (b == null || b.Length < off + 16) return c;
            if (b[off] != (byte)'Q' || b[off + 1] != (byte)'Y' || b[off + 2] != (byte)'V' || b[off + 3] != (byte)'3') return c;
            byte acc = 0xA5;
            for (int i = 0; i < 15; i++) acc ^= b[off + i];
            if (b[off + 15] != acc) return c;
            c.Valid = true;
            c.FormatVer = b[off + 4];
            c.EnableMask = b[off + 5];
            c.Flags = b[off + 6];
            c.FpsMode = b[off + 7];
            c.Deadzone = b[off + 8];
            c.LandingVal = b[off + 9];
            c.HighDpiVal = b[off + 10];
            return c;
        }

        public OpenV3PersistConfig Clone() { return (OpenV3PersistConfig)MemberwiseClone(); }

        public string FormatSummary(bool zh)
        {
            if (!Valid || EnableMask == 0)
                return zh ? "Flash 0x098000 未写入（当前纯原厂态）" : "Flash 0x098000 empty (Stock)";
            return string.Format(
                zh ? "✓ Flash 0x098000 已激活 (mask=0x{0:X2})\r\n刷新率={1}  帧同步={2}  死区={3}  平滑={4} (0x{4:X2})\r\n高DPI=0x{5:X2}  MSync={6}  关降档={7}  禁休眠={8}"
                   : "✓ Flash 0x098000 Active (mask=0x{0:X2})\r\nFPS={1}  Sync={2}  DZ={3}  Smooth={4} (0x{4:X2})\r\nHDPI=0x{5:X2}  MSync={6}  NoDS={7}  NoRest={8}",
                EnableMask, ViperTransport.FpsModeLabel(FpsMode, zh), FrameSyncOn ? "ON" : "OFF", Deadzone, LandingVal, HighDpiVal,
                MotionSyncOn ? "ON" : "OFF", DownshiftDisabled ? "ON" : "OFF", RestDisabled ? "ON" : "OFF");
        }
    }

    public class FrameSyncTelemetry
    {
        public bool Valid;
        public bool Enabled;
        public bool Active;
        public bool Locked;
        public byte PNom;
        public byte CurP;
        public byte FtUs;
        public sbyte LastErrUs;
        public uint AdjCnt;
        public uint EdgeCnt;
        public FrameSyncTelemetry Clone() { return (FrameSyncTelemetry)MemberwiseClone(); }
    }

    public class SensorTelemetry
    {
        public bool Valid;
        public bool LiveSpiRead;
        public byte ProtoVer;
        public byte CurMode;       // 原厂 0..13 模式号 (0/1=低电量节能, 2..13=活动态)
        public byte LinkMode;      // 1=无线, 4=有线（实机日志实证）
        public byte PollCode;
        public byte HwVerified;    // v1.20.01+: 0=未检, 1=原厂0x59通过, 2=非原厂硬件熔断拦截
        public byte PingSensorPid; // v1.20.01+: Ping 上报的传感器芯片 ID
        public bool FlashPersistSupported { get { return ProtoVer >= 2; } }
        public bool FrameSyncSupported    { get { return ProtoVer >= 3; } }
        public FrameSyncTelemetry FrameSync = new FrameSyncTelemetry();

        // 16 寄存器单包批量读结果 (Focus Pro 35K Gen-2, PID=0x59)
        public byte ProductId;
        public byte Squal;
        public ushort Shutter;
        public byte Reg0_40;
        public byte Reg0_5B;
        public byte Reg5_44;
        public byte Reg6_53;
        public byte Reg6_62;
        public byte Reg6_6B;
        public byte Reg7_42;
        public byte Reg7_43;
        public byte Reg0C_4D;
        public byte Reg18_54;
        public byte Reg0D_48;
        public byte Reg0D_4F;

        public int FpsMode = 0;          // 0=原厂动态, 1=13K, 2=16K, 3=20K, 4=原厂高帧
        public int MotionSync = -1;      // 0=Off, 1=On
        public int CpiDownshift = -1;    // 1=Disabled(b05:44[6]=1/原厂默认0x45 关降档), 0=Enabled(0x05 开降档)
        public int LandingRaw = 2;       // 0..255 原始寄存器字节值（UI 滑杆对齐 V4P 0..32 连续精调）
        public int LandingLevel = 0;     // 兼容旧测试：0=6.25ms(0x02), 1=12.5ms(0x10), 2=50ms(0x27), 3=450ms(0x90)
        public int DeadzoneRaw = 32;     // 0..63 (与 V4P 完全一致)
        public int HighDpiPreset = 1;    // 0=Off(0x00), 1=Light(0x80), 2=Med(0x81), 3=Heavy(0x83)
        public int DisableRest = 0;      // 0=Off, 1=On

        public OpenV3PersistConfig Persist = new OpenV3PersistConfig();

        public SensorTelemetry Clone()
        {
            var c = (SensorTelemetry)MemberwiseClone();
            c.Persist = Persist != null ? Persist.Clone() : new OpenV3PersistConfig();
            c.FrameSync = FrameSync != null ? FrameSync.Clone() : new FrameSyncTelemetry();
            return c;
        }

        public string FormatRawRegs()
        {
            if (!Valid || !LiveSpiRead) return "-";
            return string.Format(
                "PID={0:X2} Mode={1} SQUAL={2} Sh={3} | 07:42={4:X2} 06:53={5:X2} 06:62={6:X2} | 06:6B={7:X2} 0C:4D={8:X2} 18:54={9:X2} | 0D:48={10:X2} 0D:4F={11:X2} 05:44={12:X2} 00:40={13:X2}",
                ProductId, CurMode, Squal, Shutter, Reg7_42, Reg6_53, Reg6_62, Reg6_6B, Reg0C_4D, Reg18_54, Reg0D_48, Reg0D_4F, Reg5_44, Reg0_40);
        }

        public string ModeSummary(bool zh)
        {
            if (!Valid) return zh ? "原厂固件态" : "Stock Mode";
            string f = ViperTransport.FpsModeLabel(FpsMode, zh);
            if (Persist != null && Persist.Valid && Persist.FrameSyncOn)
                return f + (zh ? " · 帧同步" : " · FrameSync");
            if (Persist != null && Persist.Valid && Persist.EnableMask != 0)
                return f + (zh ? " · Flash持久" : " · Flash Saved");
            return f + (zh ? " · 原厂" : " · Stock");
        }
    }

    public class DeviceSnapshot
    {
        public bool Connected;
        public bool ReceiverOnlyOnline;
        public ushort Pid;
        public string FirmwareVersion = "-";
        public string DongleVersion = "-";
        public string DeviceFingerprint = "";
        public bool HookActive;
        public int BatteryPercent = -1;
        public int Charging = -1;
        public int PollingRateHz = 1000;
        public int ActiveStage = 1;
        public List<DpiStage> Stages = new List<DpiStage>();
        public byte[] RawStageTable = new byte[38];

        public bool LodAsymmetric;
        public int LodPreset = 1;
        public int LodLift = 11;
        public int LodLand = 3;

        public int SleepSeconds = 300;
        public int LowBatteryPercent = 15;
        public bool HasDongleLed;
        public byte DongleLedMode;

        public bool DynEnabled;
        public int DynMode = 3;
        public int DynThreshold = 50;
        public int RotationAngle;
        public float[] CustomCurve = new float[250];
        public bool CustomCurveValid;

        public byte[] ButtonIds = new byte[8];
        public byte[,][] ButtonRecords = new byte[2, 8][];
        public bool ButtonsValid;

        public SensorTelemetry Sensor = new SensorTelemetry();

        public bool IsWired { get { return Pid == 0x00C0 || Pid == 0x00DE; } }
        public bool IsWireless { get { return !IsWired; } }

        public DeviceSnapshot() { for (int i = 0; i < CustomCurve.Length; i++) CustomCurve[i] = 1.0f; }

        public DeviceSnapshot Clone()
        {
            var c = new DeviceSnapshot
            {
                Connected = Connected, ReceiverOnlyOnline = ReceiverOnlyOnline, Pid = Pid,
                FirmwareVersion = FirmwareVersion, DongleVersion = DongleVersion,
                DeviceFingerprint = DeviceFingerprint,
                HookActive = HookActive, BatteryPercent = BatteryPercent, Charging = Charging,
                PollingRateHz = PollingRateHz, ActiveStage = ActiveStage,
                LodAsymmetric = LodAsymmetric, LodPreset = LodPreset, LodLift = LodLift, LodLand = LodLand,
                SleepSeconds = SleepSeconds, LowBatteryPercent = LowBatteryPercent,
                HasDongleLed = HasDongleLed, DongleLedMode = DongleLedMode,
                DynEnabled = DynEnabled, DynMode = DynMode, DynThreshold = DynThreshold,
                RotationAngle = RotationAngle, CustomCurveValid = CustomCurveValid, ButtonsValid = ButtonsValid,
                Sensor = Sensor != null ? Sensor.Clone() : new SensorTelemetry()
            };
            foreach (var st in Stages) c.Stages.Add(st.Clone());
            Array.Copy(RawStageTable, c.RawStageTable, RawStageTable.Length);
            Array.Copy(CustomCurve, c.CustomCurve, CustomCurve.Length);
            Array.Copy(ButtonIds, c.ButtonIds, 8);
            for (int l = 0; l < 2; l++)
                for (int i = 0; i < 8; i++)
                    if (ButtonRecords[l, i] != null) c.ButtonRecords[l, i] = (byte[])ButtonRecords[l, i].Clone();
            return c;
        }
    }

    /// <summary>
    /// 原厂正品 Viper V3 Pro 硬件白名单校验结果（刷机前强制拦截非原厂/异常搬板）
    /// </summary>
    public class V3HardwareWhitelistResult
    {
        public bool Passed;
        public bool HasWired00C0;
        public bool HasWirelessDonglePlugged;
        public string DetectedFw = "-";
        public string DetectedProduct = "-";
        public string DetectedManufacturer = "-";
        public string DetectedSerialMasked = "-";
        public string DetectedDeviceHash = "";
        public byte DetectedSensorPid;
        public string Headline = "";
        public List<string> Checks = new List<string>();
        public List<string> Failures = new List<string>();

        public string BuildReportText(bool zh)
        {
            var sb = new StringBuilder();
            sb.AppendLine(Headline);
            sb.AppendLine();
            for (int i = 0; i < Checks.Count; i++) sb.AppendLine(Checks[i]);
            if (Failures.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine(zh ? "【拦截原因】" : "[Block Reasons]");
                for (int i = 0; i < Failures.Count; i++) sb.AppendLine("  ✗ " + Failures[i]);
            }
            sb.AppendLine();
            sb.AppendLine(zh ? ViperTransport.FLASH_DISCLAIMER_ZH : ViperTransport.FLASH_DISCLAIMER_EN);
            return sb.ToString();
        }
    }

    public class ViperTransport : IDisposable
    {
        public const string FLASH_DISCLAIMER_ZH = "【刷机须知】本工具与方案仅基于原厂正品标准硬件测试验证。市面上部分第三方搬板或魔改鼠标可能存在非原厂硬件差异，强行刷机存在变砖风险；工具已启用原厂硬件特征校验，请务必确认主板来源后再操作。";
        public const string FLASH_DISCLAIMER_EN = "[Flashing Notice] This tool and firmware are tested and verified solely on genuine factory Razer Viper V3 Pro hardware. Third-party PCB-swapped or modified mice may have non-standard hardware differences that carry bricking risks. Genuine hardware whitelist verification is enforced; please verify your PCB origin before flashing.";

        public const int REPORT_BYTES = 91;
        public const int ARG_BYTES = 80;
        public const byte MOUSE_TX = 0x1F;
        public const byte RECEIVER_TX = 0xFF;
        public const byte CMD_OPENV3 = 0x89;
        public const int CURVE_POINTS = 250;
        public const int DPI_MIN = 100;
        public const int DPI_MAX = 35000;

        public static readonly ushort[] SupportedPids = new ushort[] { 0x00C0, 0x00C1, 0x00B3, 0x00A4, 0x00DE, 0x00DF };
        public static readonly byte[] LandingSliderValues = new byte[] { 0x02, 0x10, 0x27, 0x90 };
        public static readonly byte[] HighDpiSliderValues = new byte[] { 0x00, 0x80, 0x81, 0x83 };

        // 16 寄存器单包批量读表（与固件 op=0x03 精确对齐）
        static readonly byte[,] Batch16Regs = new byte[,] {
            { 0, 0x00 }, { 0, 0x07 }, { 0, 0x0B }, { 0, 0x0C },
            { 0, 0x40 }, { 0, 0x5B }, { 5, 0x44 }, { 6, 0x53 },
            { 6, 0x62 }, { 6, 0x6B }, { 7, 0x42 }, { 7, 0x43 },
            { 12, 0x4D }, { 24, 0x54 }, { 13, 0x48 }, { 13, 0x4F }
        };

        public static bool IsSupportedV3Pid(ushort pid)
        {
            for (int i = 0; i < SupportedPids.Length; i++) if (SupportedPids[i] == pid) return true;
            return false;
        }
        public static bool IsWiredPid(ushort pid) { return pid == 0x00C0 || pid == 0x00DE; }

        public static string PidFriendlyName(ushort pid, bool zh)
        {
            switch (pid)
            {
                case 0x00C0: return zh ? "USB 有线 (00C0 · 1K)" : "USB Wired (00C0 · 1K)";
                case 0x00C1: return zh ? "原配 8K 无线接收器 (00C1)" : "8K Wireless Dongle (00C1)";
                case 0x00B3: return zh ? "独立 HyperPolling 8K 接收器 (00B3)" : "HyperPolling 8K Dongle (00B3)";
                case 0x00A4: return zh ? "Mouse Dock Pro 底座 (00A4)" : "Mouse Dock Pro (00A4)";
                case 0x00DE: return zh ? "V3 Pro SE 有线 (00DE)" : "V3 Pro SE Wired (00DE)";
                case 0x00DF: return zh ? "V3 Pro SE 无线 (00DF)" : "V3 Pro SE Wireless (00DF)";
                default: return string.Format("0x{0:X4}", pid);
            }
        }

        public static string FpsModeLabel(int mode, bool zh)
        {
            switch (mode)
            {
                case 1: return "13K";
                case 2: return "16K";
                case 3: return "20K";
                case 4: return zh ? "原厂高帧" : "Stock High";
                default: return zh ? "原厂动态" : "Stock Dynamic";
            }
        }

        public static int InferFpsModeFromLiveRegs(byte b6_53, byte b6_62, byte b7_42)
        {
            if (b6_53 == 0x01 && b6_62 == 0x01)
            {
                if (b7_42 <= 0x12) return 3; // 20K (0x11)
                if (b7_42 <= 0x17) return 2; // 16K (0x14)
                if (b7_42 <= 0x1E) return 1; // 13K (0x1A)
                if (b7_42 == 0x25) return 4; // 原厂高帧 (0x25)
            }
            return 0;
        }

        public static void SyncTelemetryFromPersist(SensorTelemetry t, OpenV3PersistConfig pc)
        {
            if (t == null) return;
            t.Persist = pc ?? new OpenV3PersistConfig();
            t.Valid = true;
            if (pc != null && pc.Valid)
            {
                t.FpsMode       = ((pc.EnableMask & OpenV3PersistConfig.MASK_FPS) != 0) ? pc.FpsMode : 0;
                t.DeadzoneRaw   = pc.Deadzone;
                t.LandingRaw    = pc.LandingVal;
                t.LandingLevel  = MatchLandingSliderLevel(pc.LandingVal, pc.LandingVal);
                t.HighDpiPreset = MatchHighDpiLevel(pc.HighDpiVal);
                t.MotionSync    = pc.MotionSyncOn ? 1 : 0;
                t.CpiDownshift  = pc.DownshiftDisabled ? 1 : 0;
                t.DisableRest   = pc.RestDisabled ? 1 : 0;
                t.Reg5_44       = (byte)(pc.DownshiftDisabled ? 0x45 : 0x05);
                if (t.FpsMode == 3) { t.Reg6_53 = 1; t.Reg6_62 = 1; t.Reg7_42 = 0x11; }
                else if (t.FpsMode == 2) { t.Reg6_53 = 1; t.Reg6_62 = 1; t.Reg7_42 = 0x14; }
                else if (t.FpsMode == 1) { t.Reg6_53 = 1; t.Reg6_62 = 1; t.Reg7_42 = 0x1A; }
                t.Reg6_6B = pc.Deadzone; t.Reg0C_4D = pc.LandingVal; t.Reg18_54 = pc.LandingVal; t.Reg0D_4F = pc.HighDpiVal;
            }
            else
            {
                t.FpsMode = 0; t.DeadzoneRaw = 0x20; t.LandingRaw = 2; t.LandingLevel = 0; t.HighDpiPreset = 1;
                t.MotionSync = 1; t.CpiDownshift = 1; t.DisableRest = 1;
                t.Reg5_44 = 0x45; t.Reg6_6B = 0x20; t.Reg0C_4D = 0x02; t.Reg18_54 = 0x02; t.Reg0D_4F = 0x80;
            }
        }

        public static int MatchLandingSliderLevel(byte reg0c4d, byte reg1854)
        {
            byte v = reg0c4d;
            if (v <= 0x06) return 0; // 6.25ms
            if (v <= 0x18) return 1; // 12.5ms
            if (v <= 0x40) return 2; // 50ms
            return 3;                // 450ms (0x90)
        }

        public static int MatchHighDpiLevel(byte reg0d4f)
        {
            if (reg0d4f == 0x00) return 0;
            if (reg0d4f == 0x80) return 1;
            if (reg0d4f == 0x81) return 2;
            return 3;
        }

        public static int NormalizeDpi(int dpi)
        {
            if (dpi < DPI_MIN) return DPI_MIN;
            if (dpi > DPI_MAX) return DPI_MAX;
            return dpi;
        }
        public static byte HzToCode(int hz)
        {
            switch (hz) { case 8000: return 1; case 4000: return 2; case 2000: return 4; case 1000: return 8; case 500: return 16; case 250: return 32; case 125: return 64; default: return 0; }
        }
        public static int CodeToHz(byte code)
        {
            switch (code) { case 1: return 8000; case 2: return 4000; case 4: return 2000; case 8: return 1000; case 16: return 500; case 32: return 250; case 64: return 125; default: return 0; }
        }
        public static byte HzToWiredCode(int hz) { switch (hz) { case 1000: return 1; case 500: return 2; case 125: return 8; default: return 0; } }
        public static int WiredCodeToHz(byte code) { switch (code) { case 1: return 1000; case 2: return 500; case 8: return 125; default: return 0; } }
        public static byte PacketXor(byte[] p) { byte x = 0; for (int i = 3; i < 89; i++) x ^= p[i]; return x; }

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

        static readonly IntPtr INVALID_HANDLE = new IntPtr(-1);
        readonly object _lock = new object();
        string _devicePath;
        public ushort ActivePid { get; private set; }
        public bool IsOpen { get { lock (_lock) return !string.IsNullOrEmpty(_devicePath); } }

        static int InterfacePriorityScore(string path, ushort usagePage, ushort usage)
        {
            int score = 0;
            string up = (path ?? "").ToUpperInvariant();
            if (up.Contains("MI_00")) score += 40;
            else if (up.Contains("MI_01")) score += 25;
            else if (up.Contains("MI_02")) score += 15;
            if (usagePage == 0x01 && usage == 0x02) score += 30;
            else if (usagePage >= 0xFF00) score += 20;
            else if (usagePage == 0x01 && usage == 0x06) score += 10;
            return score;
        }

        public static List<DeviceEntry> Discover(bool zh = true)
        {
            var rawList = new List<Tuple<DeviceEntry, int, ushort, ushort>>();
            Guid g; HidD_GetHidGuid(out g);
            IntPtr info = SetupDiGetClassDevsW(ref g, null, IntPtr.Zero, 0x12);
            if (info == INVALID_HANDLE) return new List<DeviceEntry>();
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
                            if (HidD_GetAttributes(h, ref attr) && attr.VendorID == 0x1532 && IsSupportedV3Pid(attr.ProductID) && HidD_GetPreparsedData(h, out pp))
                            {
                                HIDP_CAPS caps;
                                // ★ 不再按 UsagePage 误杀无线 8K 接收器的控制接口：保留全部 FeatureLen == 91 接口，后续用实探两级优选！
                                bool ok = HidP_GetCaps(pp, out caps) == 0x00110000 && caps.FeatureLen == REPORT_BYTES;
                                HidD_FreePreparsedData(pp);
                                if (ok)
                                {
                                    string[] parts = path.Split('#');
                                    var entry = new DeviceEntry
                                    {
                                        Pid = attr.ProductID,
                                        Path = path,
                                        InstanceId = parts.Length > 2 ? parts[2] : path,
                                        DisplayName = "Viper V3 Pro · " + PidFriendlyName(attr.ProductID, zh)
                                    };
                                    int score = InterfacePriorityScore(path, caps.UsagePage, caps.Usage);
                                    rawList.Add(Tuple.Create(entry, score, caps.UsagePage, caps.Usage));
                                    ErrorReporter.Log("INFO", string.Format("V3 Discover cand PID=0x{0:X4} UP=0x{1:X4} U=0x{2:X4} score={3} path={4}",
                                        attr.ProductID, caps.UsagePage, caps.Usage, score, parts.Length > 1 ? parts[1] : path));
                                }
                            }
                        }
                        finally { CloseHandle(h); }
                    }
                    finally { Marshal.FreeHGlobal(mem); }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(info); }

            var result = new List<DeviceEntry>();
            var grouped = new Dictionary<ushort, List<Tuple<DeviceEntry, int, ushort, ushort>>>();
            foreach (var item in rawList)
            {
                ushort pid = item.Item1.Pid;
                if (!grouped.ContainsKey(pid)) grouped[pid] = new List<Tuple<DeviceEntry, int, ushort, ushort>>();
                grouped[pid].Add(item);
            }
            foreach (var kv in grouped)
            {
                kv.Value.Sort((a, b) => b.Item2.CompareTo(a.Item2));
                DeviceEntry bestMouse = null, bestReceiver = null;
                if (kv.Value.Count == 1)
                {
                    bestMouse = kv.Value[0].Item1;
                }
                else
                {
                    // 第一级优选：谁能直接打通鼠标 0x00:0x87 就立刻选谁
                    foreach (var cand in kv.Value)
                    {
                        using (var probe = new ViperTransport())
                        {
                            if (!probe.Open(cand.Item1)) continue;
                            byte[] o;
                            if (probe.MouseCmd(0, 0x87, new byte[4], 4, out o))
                            {
                                bestMouse = cand.Item1;
                                ErrorReporter.Log("INFO", string.Format("V3 Discover picked MOUSE-OK PID=0x{0:X4} UP=0x{1:X4} U=0x{2:X4}", kv.Key, cand.Item3, cand.Item4));
                                break;
                            }
                            if (bestReceiver == null && !cand.Item1.IsWired && probe.ReceiverCmd(0, 0x87, new byte[4], 4, out o))
                            {
                                bestReceiver = cand.Item1;
                                ErrorReporter.Log("INFO", string.Format("V3 Discover cand DONGLE-OK PID=0x{0:X4} UP=0x{1:X4} U=0x{2:X4}", kv.Key, cand.Item3, cand.Item4));
                            }
                        }
                    }
                }
                result.Add(bestMouse ?? bestReceiver ?? kv.Value[0].Item1);
            }
            result.Sort((a, b) => a.Pid.CompareTo(b.Pid));
            return result;
        }

        public bool Open(DeviceEntry dev)
        {
            lock (_lock)
            {
                Close();
                if (dev == null || string.IsNullOrEmpty(dev.Path)) return false;
                // 与 V4 Pro 一致采用按需短连接句柄，彻底避免无线拔插/唤醒后句柄僵死
                IntPtr probe = CreateFileW(dev.Path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                if (probe == INVALID_HANDLE) return false;
                CloseHandle(probe);
                _devicePath = dev.Path; ActivePid = dev.Pid;
                return true;
            }
        }
        public void Close()
        {
            lock (_lock)
            {
                _devicePath = null; ActivePid = 0;
            }
        }
        public void Dispose() { Close(); }

        public bool Exchange(byte txid, byte cls, byte cmd, byte[] args, int len, out byte[] outBuf, out int status)
        {
            outBuf = new byte[ARG_BYTES]; status = -1;
            lock (_lock)
            {
                if (string.IsNullOrEmpty(_devicePath)) return false;
                IntPtr h = CreateFileW(_devicePath, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                if (h == INVALID_HANDLE) return false;
                try
                {
                    byte[] t = new byte[REPORT_BYTES];
                    byte[] r = new byte[REPORT_BYTES];
                    if (args != null && len > 0) Array.Copy(args, 0, t, 9, Math.Min(len, ARG_BYTES));
                    t[2] = txid; t[6] = (byte)len; t[7] = cls; t[8] = cmd;
                    t[89] = PacketXor(t);

                    bool isOpenV3 = (cls == 11 && cmd == CMD_OPENV3);
                    bool isFlashWrite = isOpenV3 && len >= 1 && (t[9] == 5 || t[9] == 6);
                    bool wireless = !IsWiredPid(ActivePid);
                    int maxAttempts = isFlashWrite ? 2 : (wireless ? 4 : 3);
                    int maxPolls = isFlashWrite ? 35 : (wireless ? 24 : 10);
                    int pollSleepMs = isFlashWrite ? 16 : (wireless ? 12 : 6);

                    for (int attempt = 0; attempt < maxAttempts; attempt++)
                    {
                        bool retry = false;
                        if (!HidD_SetFeature(h, t, REPORT_BYTES)) return false;
                        if (isFlashWrite) Thread.Sleep(105);
                        else if (wireless) Thread.Sleep(attempt == 0 ? 18 : 30);
                        else Thread.Sleep(attempt == 0 ? 6 : 15);

                        int lastSt = -1;
                        int unalignedMisses = 0;
                        for (int poll = 0; poll < maxPolls; poll++)
                        {
                            Array.Clear(r, 0, r.Length);
                            if (!HidD_GetFeature(h, r, REPORT_BYTES)) return false;
                            if (r[0] == 0 && r[2] == t[2] && r[7] == t[7] && r[8] == t[8] && r[89] == PacketXor(r))
                            {
                                lastSt = r[1]; status = r[1]; unalignedMisses = 0;
                                if (isOpenV3 && r[1] == 3 && r[9] == 0xBB) { retry = true; break; }
                                if (r[1] == 2) { Array.Copy(r, 9, outBuf, 0, ARG_BYTES); return true; }
                                // 0x04(无响应) / 0x03(失败) / 0x05(不支持) 立即跳出；0x00/0x01(BUSY) 说明接收器正在空口收发，继续耐心等完！
                                if (r[1] != 0 && r[1] != 1) break;
                            }
                            else if (lastSt == -1)
                            {
                                // ★ 智能快退避：连续 4 次 poll 都没收到匹配头 (st=-1)，说明 8K 无线空口瞬间冲突/未接管，
                                // 立刻跳出重发 SetFeature，彻底告别 600ms×4 = 3 秒死等！
                                unalignedMisses++;
                                if (!isFlashWrite && unalignedMisses >= 4) { retry = true; break; }
                            }
                            if (poll + 1 < maxPolls) Thread.Sleep(pollSleepMs);
                        }
                        if (retry || lastSt == 0 || lastSt == 1 || (wireless && lastSt == 4)) continue;
                        break;
                    }
                    return false;
                }
                finally { CloseHandle(h); }
            }
        }

        public bool MouseCmd(byte cls, byte cmd, byte[] args, int len, out byte[] outBuf) { int st; return Exchange(MOUSE_TX, cls, cmd, args, len, out outBuf, out st); }
        public bool ReceiverCmd(byte cls, byte cmd, byte[] args, int len, out byte[] outBuf) { int st; return Exchange(RECEIVER_TX, cls, cmd, args, len, out outBuf, out st); }

        // === OpenV3 Native Protocol v2/v3 (Class 0x0B, cmd 0x89, Magic "QY3P") ===
        public bool PingOpenV3(SensorTelemetry t)
        {
            byte[] o; int st;
            if (!Exchange(MOUSE_TX, 11, CMD_OPENV3, new byte[22], 22, out o, out st))
            {
                ErrorReporter.Log("WARN", string.Format("V3 PingOpenV3 failed PID=0x{0:X4} st={1}", ActivePid, st));
                return false;
            }
            if (o[0] != (byte)'Q' || o[1] != (byte)'Y' || o[2] != (byte)'3' || o[3] != (byte)'P')
            {
                ErrorReporter.Log("WARN", string.Format("V3 PingOpenV3 bad magic PID=0x{0:X4} {1:X2}-{2:X2}-{3:X2}-{4:X2}", ActivePid, o[0], o[1], o[2], o[3]));
                return false;
            }
            int applyCnt = o[17] | (o[18] << 8);
            int lockTo = o[19];
            byte hwVer = o[20], pingPid = o[21];
            ErrorReporter.Log("INFO", string.Format("V3 PingOpenV3 OK: proto=v{0} fw={1}.{2}.{3} mode={4} link={5} pollCode={6} flashValid={7} applyCnt={8} lockTO={9} hwVer={10} sensorPid=0x{11:X2}",
                o[4], o[5], o[6], o[7], o[8], o[9], o[10], o[16], applyCnt, lockTo, hwVer, pingPid));
            if (t != null)
            {
                t.ProtoVer = o[4];
                t.CurMode = o[8];
                t.LinkMode = o[9];
                t.PollCode = o[10];
                t.HwVerified = hwVer;
                t.PingSensorPid = pingPid;
            }
            return true;
        }

        static bool IsPlausibleStockSerial(string sn)
        {
            if (string.IsNullOrEmpty(sn) || sn.Length < 10 || sn.Length > 22) return false;
            char first = sn[0];
            bool allSame = true;
            for (int i = 0; i < sn.Length; i++)
            {
                char c = sn[i];
                bool ok = (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_';
                if (!ok) return false;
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

        public static string ComputeDeviceFingerprint(string rawSerial)
        {
            if (string.IsNullOrEmpty(rawSerial)) return "";
            byte[] data = Encoding.UTF8.GetBytes("V3P|" + rawSerial.Trim().ToUpperInvariant());
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                byte[] h = sha.ComputeHash(data);
                return "V3P:" + BitConverter.ToString(h, 0, 8).Replace("-", "");
            }
        }

        public string ReadDeviceFingerprint()
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                byte[] oSn;
                if (MouseCmd(0, 0x82, new byte[22], 22, out oSn))
                {
                    int n = 0;
                    while (n < 22 && oSn[n] != 0) n++;
                    string raw = Encoding.ASCII.GetString(oSn, 0, n).Trim();
                    if (IsPlausibleStockSerial(raw)) return ComputeDeviceFingerprint(raw);
                }
                if (attempt < 2) Thread.Sleep(25);
            }
            return "";
        }

        /// <summary>轻量只读探测当前在线 V3 Pro（有线/无线）出厂序列号脱敏指纹，供启动门槛识别换新机。</summary>
        public static bool ProbeConnectedDeviceFingerprint(out string devHash, out bool hasMouseOnline)
        {
            devHash = "";
            hasMouseOnline = false;
            try
            {
                var devs = Discover(true);
                if (devs == null || devs.Count == 0) return false;
                for (int i = 0; i < devs.Count; i++)
                {
                    using (var tr = new ViperTransport())
                    {
                        if (!tr.Open(devs[i])) continue;
                        byte[] o;
                        if (!tr.MouseCmd(0, 0x87, new byte[4], 4, out o)) continue;
                        hasMouseOnline = true;
                        string fp = tr.ReadDeviceFingerprint();
                        if (!string.IsNullOrEmpty(fp)) { devHash = fp; return true; }
                    }
                }
            }
            catch { }
            return false;
        }

        /// <summary>
        /// 刷机前原厂正品 Viper V3 Pro 硬件白名单硬校验（仅放行通过全部原厂特征的 USB 有线标准主板 0x00C0）
        /// 全部校验指令均源自原厂 v1.14.00_r2 反汇编实证，100% 只读零副作用。
        /// </summary>
        public static V3HardwareWhitelistResult VerifyGenuineHardwareForFlashing(bool zh = true)
        {
            var res = new V3HardwareWhitelistResult();
            Guid g; HidD_GetHidGuid(out g);
            IntPtr info = SetupDiGetClassDevsW(ref g, null, IntPtr.Zero, 0x12);

            var wiredCands = new List<Tuple<string, ushort, string, string, int>>();
            var otherRazerPids = new HashSet<ushort>();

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
                                if (attr.ProductID == 0x00C1 || attr.ProductID == 0x00B3 || attr.ProductID == 0x00A4 || attr.ProductID == 0x00DF)
                                    res.HasWirelessDonglePlugged = true;
                                if (attr.ProductID != 0x00C0)
                                {
                                    otherRazerPids.Add(attr.ProductID);
                                    continue;
                                }
                                if (!HidD_GetPreparsedData(h, out pp)) continue;
                                HIDP_CAPS caps;
                                bool ok = HidP_GetCaps(pp, out caps) == 0x00110000 && caps.FeatureLen == REPORT_BYTES;
                                HidD_FreePreparsedData(pp);
                                if (!ok) continue;

                                var mfgSb = new StringBuilder(128);
                                var prodSb = new StringBuilder(128);
                                string mfg = HidD_GetManufacturerString(h, mfgSb, 256) ? mfgSb.ToString().Trim() : "";
                                string prod = HidD_GetProductString(h, prodSb, 256) ? prodSb.ToString().Trim() : "";
                                int score = InterfacePriorityScore(path, caps.UsagePage, caps.Usage);
                                wiredCands.Add(Tuple.Create(path, attr.VersionNumber, mfg, prod, score));
                            }
                            finally { CloseHandle(h); }
                        }
                        finally { Marshal.FreeHGlobal(mem); }
                    }
                }
                finally { SetupDiDestroyDeviceInfoList(info); }
            }

            if (wiredCands.Count == 0)
            {
                res.Headline = zh ? "⛔ 原厂硬件校验拦截：请使用 USB 有线直连鼠标" : "⛔ Hardware Verification Blocked: Wired USB connection required";
                if (res.HasWirelessDonglePlugged)
                    res.Failures.Add(zh ? "当前仅检测到无线接收器。刷写前请先拔掉无线接收器，并用 USB 数据线直连鼠标本体后重试。（诊断码：HW-E01）" : "Only wireless dongle detected. Unplug the wireless dongle and connect the mouse directly via USB cable. (Code: HW-E01)");
                else if (otherRazerPids.Count > 0)
                    res.Failures.Add(zh ? "当前接入的设备与本驱动支持的原厂 Viper V3 Pro 标准有线型号不匹配，已拦截操作。（诊断码：HW-E01）" : "Connected device does not match standard wired Viper V3 Pro. Operation blocked. (Code: HW-E01)");
                else
                    res.Failures.Add(zh ? "未检测到 USB 有线直连的 Viper V3 Pro。请确认数据线已插稳，且已完全退出雷云（Synapse）等占用软件后重试。（诊断码：HW-E01）" : "No wired Viper V3 Pro detected. Check USB cable and fully exit Razer Synapse before retrying. (Code: HW-E01)");
                return res;
            }

            wiredCands.Sort((a, b) => b.Item5.CompareTo(a.Item5));
            Tuple<string, ushort, string, string, int> picked = wiredCands[0];
            using (var tr = new ViperTransport())
            {
                // 优选能打通 00:87 的接口
                for (int i = 0; i < wiredCands.Count; i++)
                {
                    var c = wiredCands[i];
                    if (tr.Open(new DeviceEntry { Pid = 0x00C0, Path = c.Item1 }))
                    {
                        byte[] probeOut;
                        if (tr.MouseCmd(0, 0x87, new byte[4], 4, out probeOut)) { picked = c; break; }
                    }
                }
                res.HasWired00C0 = true;
                res.DetectedManufacturer = string.IsNullOrEmpty(picked.Item3) ? "(空)" : picked.Item3;
                res.DetectedProduct = string.IsNullOrEmpty(picked.Item4) ? "(空)" : picked.Item4;

                // 1. USB 硬件身份（内部强验，对外仅展示清晰状态，不泄露底层校验协议与特征值）
                bool usbVerOk = (picked.Item2 != 0x0000 && picked.Item2 != 0xFFFF);

                // 2. USB 描述符白名单
                bool prodOk = picked.Item4.IndexOf("Razer", StringComparison.OrdinalIgnoreCase) >= 0
                           && picked.Item4.IndexOf("Viper V3 Pro", StringComparison.OrdinalIgnoreCase) >= 0;
                bool mfgOk = string.IsNullOrWhiteSpace(picked.Item3)
                          || picked.Item3.IndexOf("Razer", StringComparison.OrdinalIgnoreCase) >= 0;
                bool descOk = prodOk && mfgOk;

                if (!tr.Open(new DeviceEntry { Pid = 0x00C0, Path = picked.Item1 }))
                {
                    res.Failures.Add(zh ? "无法与鼠标建立控制通信，请完全退出雷云（Synapse）或其他外设软件后重试。（诊断码：HW-E02）" : "Unable to communicate with mouse. Exit Razer Synapse or conflicting software and retry. (Code: HW-E02)");
                    res.Headline = zh ? "⛔ 原厂硬件校验拦截：设备通信受阻" : "⛔ Hardware Verification Blocked: Device Busy";
                    return res;
                }

                // 3. 原厂固件版本双校验
                byte[] o87, o81;
                bool ok87 = tr.MouseCmd(0, 0x87, new byte[4], 4, out o87);
                bool ok81 = tr.MouseCmd(0, 0x81, new byte[2], 2, out o81);
                bool verRangeOk = ok87 && o87[0] == 1 && (o87[1] <= 15 || (o87[1] >= 18 && o87[1] <= 25));
                bool verMatchOk = ok87 && ok81 && o81[0] == o87[0] && o81[1] == o87[1];
                res.DetectedFw = ok87 ? string.Format("{0}.{1:D2}.{2:D2}", o87[0], o87[1], o87[2]) : (zh ? "无响应" : "No response");
                bool check3 = verRangeOk && verMatchOk;

                // 4. 原厂传感器硬件类型声明与能力指纹
                byte[] o80 = new byte[2];
                bool ok80 = false;
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    byte[] tmp80;
                    if (tr.MouseCmd(11, 0x80, new byte[2], 2, out tmp80))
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
                    if (tr.MouseCmd(11, 0x8E, new byte[6], 6, out tmp8e))
                    {
                        o8e = tmp8e;
                        if (o8e[0] == 0x04 && o8e[1] == 0x00 && o8e[2] == 0x00 && o8e[3] == 0x00 && o8e[4] == 0x08 && o8e[5] == 0x12)
                        { ok8e = true; break; }
                    }
                    if (attempt < 2) Thread.Sleep(20);
                }
                bool check4 = ok80 && ok8e;

                // 5. Focus Pro 35K Gen-2 原生协议栈校验
                byte[] dpiReq = new byte[80]; dpiReq[0] = 1;
                byte[] oDpi, oLod, oDyn, oRot;
                bool okDpi = tr.MouseCmd(4, 0x86, dpiReq, 80, out oDpi) && oDpi[0] == 1 && oDpi[2] >= 1 && oDpi[2] <= 5;
                bool okLod = tr.MouseCmd(11, 0x8B, new byte[] { 0, 4, 0, 0 }, 4, out oLod);
                bool okDyn = tr.MouseCmd(11, 0x90, new byte[] { 0, 0 }, 2, out oDyn);
                bool okRot = tr.MouseCmd(11, 0x94, new byte[] { 0, 0, 0 }, 3, out oRot);
                bool check5 = okDpi && okLod && okDyn && okRot;

                // 6. 原厂工厂区序列号校验
                string snRaw = "";
                bool okSnCmd = false;
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    byte[] oSn;
                    if (tr.MouseCmd(0, 0x82, new byte[22], 22, out oSn))
                    {
                        int lenSn = 0;
                        while (lenSn < 22 && oSn[lenSn] != 0) lenSn++;
                        string candSn = Encoding.ASCII.GetString(oSn, 0, lenSn).Trim();
                        okSnCmd = true;
                        snRaw = candSn;
                        if (IsPlausibleStockSerial(candSn)) break;
                    }
                    if (attempt < 2) Thread.Sleep(20);
                }
                bool snOk = okSnCmd && IsPlausibleStockSerial(snRaw);
                res.DetectedSerialMasked = snOk ? MaskSerial(snRaw) : (zh ? "(异常)" : "(Invalid)");
                res.DetectedDeviceHash = snOk ? ComputeDeviceFingerprint(snRaw) : "";

                // 7. 物理传感器校验（已刷 OpenV3 时强检）
                var tel = new SensorTelemetry();
                bool isOpenV3 = tr.PingOpenV3(tel);
                bool chipOk = true;
                if (isOpenV3)
                {
                    byte pidByte = 0;
                    bool spiOk = tr.SpiRead(0, 0x00, out pidByte);
                    if (!spiOk && tel.PingSensorPid != 0) { pidByte = tel.PingSensorPid; spiOk = true; }
                    res.DetectedSensorPid = pidByte;
                    chipOk = spiOk && pidByte == 0x59 && tel.HwVerified != 2;
                }

                // 汇总为面向用户的 4 维状态反馈（清晰可排查，但不暴露内部命令号、寄存器与具体阈值）
                bool connOk = usbVerOk && descOk;
                bool hwIntegrityOk = check4 && check5 && snOk && chipOk;
                res.Checks.Add(string.Format("{0} {1}{2}",
                    connOk ? "✓" : "✗",
                    zh ? "连接与设备身份：USB 有线直连 · Razer Viper V3 Pro" : "Connection & Device: Wired USB · Razer Viper V3 Pro",
                    res.HasWirelessDonglePlugged ? (zh ? " [⚠ 检测到无线接收器仍在连接，刷写前请先拔掉]" : " [⚠ Wireless dongle still plugged — unplug before flashing]") : ""));
                res.Checks.Add(string.Format("{0} {1}: {2}",
                    snOk ? "✓" : "✗",
                    zh ? "出厂序列号核验" : "Factory Serial",
                    snOk ? res.DetectedSerialMasked : (zh ? "未通过" : "Failed")));
                res.Checks.Add(string.Format("{0} {1}: v{2}",
                    check3 ? "✓" : "✗",
                    zh ? "当前固件状态" : "Firmware Status",
                    res.DetectedFw));
                res.Checks.Add(string.Format("{0} {1}: {2}",
                    hwIntegrityOk ? "✓" : "✗",
                    zh ? "主板与传感器完整性校验" : "PCB & Sensor Integrity",
                    hwIntegrityOk ? (zh ? "通过" : "Passed") : (zh ? "未通过" : "Failed")));

                if (!ok87 && !okDpi && !okSnCmd)
                {
                    res.Failures.Add(zh ? "鼠标未响应控制指令，请唤醒鼠标、完全退出雷云（Synapse）并重新插拔 USB 线后重试。（诊断码：HW-E02）" : "Mouse did not respond. Wake mouse, exit Razer Synapse, replug USB cable and retry. (Code: HW-E02)");
                }
                else
                {
                    if (!connOk)
                        res.Failures.Add(zh ? "当前连接的设备身份与原厂 Viper V3 Pro 有线标准不一致，请确认使用原装线直连正品设备。（诊断码：HW-E01）" : "Connected device identity does not match standard wired Viper V3 Pro. (Code: HW-E01)");
                    if (!check3)
                        res.Failures.Add(zh ? "当前固件状态异常或版本不在支持范围内，请重插 USB 线并退出雷云后重试。（诊断码：HW-E03）" : "Firmware state or version is out of supported range. Replug USB and exit Synapse, then retry. (Code: HW-E03)");
                    if (!hwIntegrityOk)
                        res.Failures.Add(zh ? "检测到主板、序列号或传感器特征与原厂标准硬件不一致（常见于第三方搬板/魔改鼠标），为防变砖已自动拦截。（诊断码：HW-E04）" : "PCB, serial, or sensor hardware signature does not match genuine stock hardware (common on re-shelled/modified units). Blocked to prevent bricking. (Code: HW-E04)");
                }
            }

            res.Passed = (res.Failures.Count == 0);
            res.Headline = res.Passed
                ? (zh ? "✅ 原厂正品 Viper V3 Pro 硬件校验已通过！" : "✅ Genuine Razer Viper V3 Pro hardware verification passed!")
                : (zh ? "⛔ 原厂硬件校验未通过，已拦截刷机以防变砖！" : "⛔ Hardware verification FAILED — flashing blocked!");
            ErrorReporter.Log(res.Passed ? "INFO" : "WARN", "V3 Hardware Check: " + (res.Passed ? "PASS" : "BLOCKED") + " | FW=" + res.DetectedFw + " | Fails=" + res.Failures.Count);
            return res;
        }

        public bool SpiRead(byte bank, byte reg, out byte val)
        {
            val = 0; byte[] o; int st;
            bool ok = Exchange(MOUSE_TX, 11, CMD_OPENV3, new byte[] { 2, bank, reg, 1 }, 4, out o, out st) && o[0] == 0xAA;
            if (ok) val = o[3];
            return ok;
        }

        public bool SpiWriteVerified(byte bank, byte reg, byte val)
        {
            byte[] o; int st;
            return Exchange(MOUSE_TX, 11, CMD_OPENV3, new byte[] { 1, bank, reg, val, 1 }, 5, out o, out st) && o[0] == 0xAA && o[4] == val;
        }

        public bool ReadPersistConfig(out OpenV3PersistConfig cfg)
        {
            cfg = new OpenV3PersistConfig();
            byte[] o; int st;
            if (!Exchange(MOUSE_TX, 11, CMD_OPENV3, new byte[20] { 4, 0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0 }, 20, out o, out st) || o[0] != 0xAA) return false;
            cfg = OpenV3PersistConfig.FromBytes16(o, 1);
            return true;
        }

        /// <summary>单包写入 16B 配置到 nRF52840 空闲 Flash 页 0x098000 并立即生效到传感器！</summary>
        public bool WritePersistConfig(OpenV3PersistConfig cfg)
        {
            if (cfg == null) return false;
            byte[] raw16 = cfg.ToBytes16();
            byte[] req = new byte[18];
            req[0] = 5;
            Array.Copy(raw16, 0, req, 1, 16);
            byte[] o; int st;
            if (!Exchange(MOUSE_TX, 11, CMD_OPENV3, req, 18, out o, out st) || o[0] != 0xAA) return false;
            for (int i = 0; i < 16; i++) if (o[1 + i] != raw16[i]) return false;
            return true;
        }

        /// <summary>单包清空 Flash 0x098000 持久化槽并立刻恢复当前档位纯原厂传感器参数！</summary>
        public bool ClearPersistAndRestoreStock()
        {
            byte[] o; int st;
            return Exchange(MOUSE_TX, 11, CMD_OPENV3, new byte[] { 6, 0, 0, 0 }, 4, out o, out st) && o[0] == 0xAA;
        }

        /// <summary>读取自研硬件闭环帧同步实时遥测 (op=0x07, 16B 短包)</summary>
        public bool ReadFrameSyncTelemetry(SensorTelemetry t)
        {
            if (t == null || !t.FrameSyncSupported) return false;
            byte[] o; int st;
            if (!Exchange(MOUSE_TX, 11, CMD_OPENV3, new byte[16] { 7, 0,0,0,0,0,0,0,0,0,0,0,0,0,0,0 }, 16, out o, out st) || o[0] != 0xAA) return false;
            var fs = t.FrameSync ?? (t.FrameSync = new FrameSyncTelemetry());
            fs.Valid     = true;
            fs.Enabled   = o[1] != 0;
            fs.Active    = o[2] != 0;
            fs.Locked    = o[3] != 0;
            fs.PNom      = o[4];
            fs.CurP      = o[5];
            fs.FtUs      = o[6];
            fs.LastErrUs = unchecked((sbyte)o[7]);
            fs.AdjCnt    = BitConverter.ToUInt32(o, 8);
            fs.EdgeCnt   = BitConverter.ToUInt32(o, 12);
            return true;
        }

        bool TryBatchReadSlice(int offset, int count, byte[] dst16)
        {
            byte[] req = new byte[52];
            req[0] = 3; req[1] = (byte)count; req[2] = 1;
            for (int i = 0; i < count; i++)
            {
                req[3 + i * 2] = Batch16Regs[offset + i, 0];
                req[4 + i * 2] = Batch16Regs[offset + i, 1];
            }
            byte[] o; int st;
            int wireLen = 36 + count; // 16->52, 8->44
            if (!Exchange(MOUSE_TX, 11, CMD_OPENV3, req, wireLen, out o, out st) || o[0] != 0xAA)
            {
                ErrorReporter.Log("WARN", string.Format("V3 BatchRead(off={0},cnt={1}) failed PID=0x{2:X4} st={3}", offset, count, ActivePid, st));
                return false;
            }
            for (int i = 0; i < count; i++) dst16[offset + i] = o[36 + i];
            return true;
        }

        /// <summary>极速批量读 16 个 Focus Pro 35K 寄存器（无线自动支持 8+8 分包降级与 Flash 状态兜底！）</summary>
        public bool ReadLiveSensorRegisters(SensorTelemetry t)
        {
            if (t == null) return false;
            if (!PingOpenV3(t)) { t.Valid = false; return false; }

            byte[] vals = new byte[16];
            bool spiOk = TryBatchReadSlice(0, 16, vals);
            if (!spiOk && !IsWiredPid(ActivePid))
            {
                // 无线空口抖动兜底：拆成 2 个短包 (8+8) 重试
                spiOk = TryBatchReadSlice(0, 8, vals) && TryBatchReadSlice(8, 8, vals);
            }

            bool persistOk = false;
            if (t.FlashPersistSupported)
            {
                OpenV3PersistConfig pcfg;
                if (ReadPersistConfig(out pcfg)) { t.Persist = pcfg; persistOk = true; }
            }
            if (t.FrameSyncSupported)
            {
                ReadFrameSyncTelemetry(t);
            }

            t.LiveSpiRead = spiOk;
            if (spiOk)
            {
                t.Valid     = true;
                t.ProductId = vals[0];
                t.Squal     = vals[1];
                t.Shutter   = (ushort)(vals[2] | (vals[3] << 8));
                t.Reg0_40   = vals[4];
                t.Reg0_5B   = vals[5];
                t.Reg5_44   = vals[6];
                t.Reg6_53   = vals[7];
                t.Reg6_62   = vals[8];
                t.Reg6_6B   = vals[9];
                t.Reg7_42   = vals[10];
                t.Reg7_43   = vals[11];
                t.Reg0C_4D  = vals[12];
                t.Reg18_54  = vals[13];
                t.Reg0D_48  = vals[14];
                t.Reg0D_4F  = vals[15];

                t.FpsMode       = InferFpsModeFromLiveRegs(t.Reg6_53, t.Reg6_62, t.Reg7_42);
                t.MotionSync    = (t.Reg0D_48 & 0x01);
                t.CpiDownshift  = ((t.Reg5_44 & 0x40) != 0) ? 1 : 0;
                t.LandingRaw    = t.Reg0C_4D;
                t.LandingLevel  = MatchLandingSliderLevel(t.Reg0C_4D, t.Reg18_54);
                t.DeadzoneRaw   = (t.Reg6_6B & 0x3F);
                t.HighDpiPreset = MatchHighDpiLevel(t.Reg0D_4F);
                t.DisableRest   = ((t.Reg0_40 & 0x80) != 0) ? 1 : 0;
                return true;
            }

            // ★ 兜底：只要 PingOpenV3 已确认是自研 OpenV3 固件，绝不因无线单次批量 SPI 抖动就锁暗所有功能按钮！
            t.Valid = true;
            if (persistOk && t.Persist != null && t.Persist.Valid)
            {
                t.FpsMode       = ((t.Persist.EnableMask & OpenV3PersistConfig.MASK_FPS) != 0) ? t.Persist.FpsMode : 0;
                t.DeadzoneRaw   = t.Persist.Deadzone;
                t.LandingRaw    = t.Persist.LandingVal;
                t.LandingLevel  = MatchLandingSliderLevel(t.Persist.LandingVal, t.Persist.LandingVal);
                t.HighDpiPreset = MatchHighDpiLevel(t.Persist.HighDpiVal);
                t.MotionSync    = t.Persist.MotionSyncOn ? 1 : 0;
                t.CpiDownshift  = t.Persist.DownshiftDisabled ? 1 : 0;
                t.DisableRest   = t.Persist.RestDisabled ? 1 : 0;
            }
            return true;
        }

        public bool RefreshSensorOnly(DeviceSnapshot snap)
        {
            if (snap == null || !snap.Connected) return false;
            bool ok = ReadLiveSensorRegisters(snap.Sensor);
            if (ok) snap.HookActive = true;
            return ok;
        }

        /// <summary>设备大厅极速摘要扫描（仅 2~3 包 &lt; 60ms）</summary>
        public bool ReadHubSummary(out string fwVer, out int batteryPct, out bool hookActive, out bool receiverOnly)
        {
            fwVer = "-"; batteryPct = -1; hookActive = false; receiverOnly = false;
            byte[] o;
            if (!MouseCmd(0, 0x87, new byte[4], 4, out o))
            {
                if (!IsWiredPid(ActivePid) && ReceiverCmd(0, 0x87, new byte[4], 4, out o)) receiverOnly = true;
                return false;
            }
            fwVer = string.Format("{0}.{1:D2}.{2:D2}", o[0], o[1], o[2]);
            if (MouseCmd(7, 0x80, new byte[2], 2, out o)) batteryPct = (o[1] * 100 + 127) / 255;
            hookActive = PingOpenV3(null);
            return true;
        }

        public bool LoadCurveIntoSnapshot(DeviceSnapshot snap)
        {
            if (snap == null || !snap.Connected) return false;
            byte[] o; bool curveOk = true, anyNonZero = false;
            for (int start = 0; start < CURVE_POINTS; start += 16)
            {
                int chunk = Math.Min(16, CURVE_POINTS - start);
                byte[] req = new byte[69]; req[0] = 0; req[1] = 3; req[2] = CURVE_POINTS; req[3] = (byte)start; req[4] = (byte)chunk;
                if (!MouseCmd(11, 0x93, req, 5 + chunk * 4, out o)) { curveOk = false; break; }
                for (int i = 0; i < chunk; i++)
                {
                    float fv = BitConverter.ToSingle(o, 5 + i * 4);
                    if (float.IsNaN(fv) || float.IsInfinity(fv)) { curveOk = false; break; }
                    if (fv >= 0.10f && fv <= 5.00f) anyNonZero = true;
                    snap.CustomCurve[start + i] = fv;
                }
                if (!curveOk) break;
            }
            if (!curveOk || !anyNonZero) { for (int i = 0; i < CURVE_POINTS; i++) snap.CustomCurve[i] = 1.0f; snap.CustomCurveValid = false; return false; }
            snap.CustomCurveValid = true; return true;
        }

        public bool LoadButtonsIntoSnapshot(DeviceSnapshot snap)
        {
            if (snap == null || !snap.Connected) return false;
            byte[] o;
            if (MouseCmd(2, 0x84, new byte[80], 80, out o) && o[0] == 8)
            {
                Array.Copy(o, 1, snap.ButtonIds, 0, 8);
                bool mapOk = true;
                for (int layer = 0; layer < 2 && mapOk; layer++)
                    for (int i = 0; i < 8; i++)
                    {
                        byte[] ba = new byte[80]; ba[0] = 1; ba[1] = snap.ButtonIds[i]; ba[2] = (byte)layer;
                        if (!MouseCmd(2, 0x8C, ba, 80, out o)) { mapOk = false; break; }
                        byte[] rec = new byte[7]; Array.Copy(o, 3, rec, 0, 7);
                        snap.ButtonRecords[layer, i] = rec;
                    }
                snap.ButtonsValid = mapOk; return mapOk;
            }
            return false;
        }

        public DeviceSnapshot ReadFullSnapshot() { return ReadFastSnapshot(true, true); }

        public DeviceSnapshot ReadFastSnapshot(bool loadCurve, bool loadButtons)
        {
            var snap = new DeviceSnapshot { Pid = ActivePid };
            byte[] o;
            bool mouseAlive = MouseCmd(0, 0x87, new byte[4], 4, out o);
            if (!mouseAlive && !IsWiredPid(ActivePid)) { Thread.Sleep(45); mouseAlive = MouseCmd(0, 0x87, new byte[4], 4, out o); }
            if (!mouseAlive)
            {
                if (!IsWiredPid(ActivePid))
                {
                    if (ReceiverCmd(0, 0x87, new byte[4], 4, out o)) { snap.ReceiverOnlyOnline = true; snap.DongleVersion = string.Format("{0}.{1:D2}.{2:D2}", o[0], o[1], o[2]); }
                    TryReadDongleLed(snap);
                }
                return snap;
            }
            snap.Connected = true;
            snap.FirmwareVersion = string.Format("{0}.{1:D2}.{2:D2}", o[0], o[1], o[2]);
            snap.DeviceFingerprint = ReadDeviceFingerprint();
            if (!IsWiredPid(ActivePid))
            {
                if (ReceiverCmd(0, 0x87, new byte[4], 4, out o)) snap.DongleVersion = string.Format("{0}.{1:D2}.{2:D2}", o[0], o[1], o[2]);
                TryReadDongleLed(snap);
            }
            if (MouseCmd(7, 0x80, new byte[2], 2, out o)) snap.BatteryPercent = (o[1] * 100 + 127) / 255;
            if (MouseCmd(7, 0x84, new byte[2], 2, out o)) snap.Charging = o[1] != 0 ? 1 : 0;
            snap.PollingRateHz = ReadPollingRateHz();

            byte[] dpiReq = new byte[80]; dpiReq[0] = 1;
            if (MouseCmd(4, 0x86, dpiReq, 80, out o) && o[0] == 1 && o[2] >= 1 && o[2] <= 5)
            {
                snap.ActiveStage = o[1]; int cnt = o[2];
                snap.RawStageTable = new byte[38]; Array.Copy(o, 0, snap.RawStageTable, 0, Math.Min(38, 3 + 7 * cnt));
                for (int i = 0; i < cnt; i++) { int off = 3 + 7 * i; snap.Stages.Add(new DpiStage { Index = o[off], X = (o[off + 1] << 8) | o[off + 2], Y = (o[off + 3] << 8) | o[off + 4], Extra = (ushort)((o[off + 5] << 8) | o[off + 6]) }); }
            }
            if (MouseCmd(11, 0x8B, new byte[] { 0, 4, 0, 0 }, 4, out o)) { snap.LodAsymmetric = (o[2] == 4); if (!snap.LodAsymmetric && o[3] <= 2) snap.LodPreset = o[3]; }
            if (MouseCmd(11, 0x85, new byte[] { 0, 4, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, 11, out o) && o[3] <= 25 && o[4] <= 25) { snap.LodLift = o[3] + 1; snap.LodLand = o[4] + 1; }
            if (MouseCmd(7, 0x83, new byte[2], 2, out o)) snap.SleepSeconds = (o[0] << 8) | o[1];
            if (MouseCmd(7, 0x81, new byte[1], 1, out o)) snap.LowBatteryPercent = (o[0] * 100 + 127) / 255;
            if (MouseCmd(11, 0x90, new byte[] { 0, 0 }, 2, out o)) snap.DynEnabled = (o[1] != 0);
            if (MouseCmd(11, 0x91, new byte[] { 0, 0 }, 2, out o) && o[1] <= 3) snap.DynMode = o[1];
            if (MouseCmd(11, 0x92, new byte[] { 0, (byte)snap.DynMode, 0 }, 3, out o)) snap.DynThreshold = o[2];
            if (MouseCmd(11, 0x94, new byte[] { 0, 0, 0 }, 3, out o)) snap.RotationAngle = (o[1] != 0) ? (sbyte)o[2] : 0;

            if (loadCurve) LoadCurveIntoSnapshot(snap);
            if (loadButtons) LoadButtonsIntoSnapshot(snap);

            bool hookOk = ReadLiveSensorRegisters(snap.Sensor);
            if (!hookOk && !IsWiredPid(ActivePid))
            {
                Thread.Sleep(60);
                hookOk = ReadLiveSensorRegisters(snap.Sensor);
            }
            if (hookOk) snap.HookActive = true;
            ErrorReporter.Log("INFO", string.Format("V3 Snapshot PID=0x{0:X4} FW={1} Dongle={2} Poll={3} Hook={4} LiveSpi={5} PersistValid={6}",
                snap.Pid, snap.FirmwareVersion ?? "-", snap.DongleVersion ?? "-", snap.PollingRateHz, snap.HookActive, snap.Sensor.LiveSpiRead, snap.Sensor.Persist != null && snap.Sensor.Persist.Valid));
            return snap;
        }

        void TryReadDongleLed(DeviceSnapshot snap) { byte[] o; if (ReceiverCmd(7, 0x90, new byte[1], 1, out o) && o[0] <= 3) { snap.HasDongleLed = true; snap.DongleLedMode = o[0]; } }
        public bool SetDongleLedMode(byte mode) { if (mode > 3) return false; byte[] o; return ReceiverCmd(7, 0x10, new byte[] { mode }, 1, out o) && ReceiverCmd(7, 0x90, new byte[1], 1, out o) && o[0] == mode; }

        public int ReadPollingRateHz()
        {
            byte[] o;
            if (IsWiredPid(ActivePid)) { if (MouseCmd(0, 0x85, new byte[1], 1, out o)) { int hz = WiredCodeToHz(o[0]); if (hz > 0) return hz; } return 1000; }
            int liveHz = 0, profHz = 0;
            if (MouseCmd(0, 0xC0, new byte[] { 0, 0 }, 2, out o)) liveHz = CodeToHz(o[1]);
            if (liveHz > 0) return liveHz;
            if (MouseCmd(0, 0xC0, new byte[] { 1, 0 }, 2, out o)) profHz = CodeToHz(o[1]);
            return profHz > 0 ? profHz : 1000;
        }

        public bool SetPollingRate(int hz)
        {
            byte[] o; int st;
            if (IsWiredPid(ActivePid))
            {
                byte wcode = HzToWiredCode(hz); if (wcode == 0) return false;
                if (!Exchange(MOUSE_TX, 0, 0x05, new byte[] { wcode }, 1, out o, out st)) return false;
                Thread.Sleep(50); return MouseCmd(0, 0x85, new byte[1], 1, out o) && o[0] == wcode;
            }
            byte code = HzToCode(hz); if (code == 0) return false;
            Exchange(MOUSE_TX, 0, 0x40, new byte[] { 1, code }, 2, out o, out st);
            if (ActivePid == 0x00B3 || ActivePid == 0x00A4) Exchange(RECEIVER_TX, 0, 0x40, new byte[] { 1, code }, 2, out o, out st);
            for (int i = 0; i < 8; i++) { Thread.Sleep(140); if (ReadPollingRateHz() == hz) return true; }
            return false;
        }

        public bool SetDpiStages(List<DpiStage> stages, int activeStage)
        {
            if (stages == null || stages.Count < 1 || stages.Count > 5) return false;
            if (activeStage < 1 || activeStage > stages.Count) activeStage = 1;
            byte[] req = new byte[80]; req[0] = 1; req[1] = (byte)activeStage; req[2] = (byte)stages.Count;
            for (int i = 0; i < stages.Count; i++)
            {
                int off = 3 + 7 * i, x = NormalizeDpi(stages[i].X), y = NormalizeDpi(stages[i].Y);
                req[off] = (byte)(i + 1); req[off + 1] = (byte)(x >> 8); req[off + 2] = (byte)(x & 0xFF);
                req[off + 3] = (byte)(y >> 8); req[off + 4] = (byte)(y & 0xFF);
                req[off + 5] = (byte)(stages[i].Extra >> 8); req[off + 6] = (byte)(stages[i].Extra & 0xFF);
            }
            byte[] o;
            if (!MouseCmd(4, 0x06, req, 80, out o)) return false;
            byte[] rd = new byte[80]; rd[0] = 1;
            return MouseCmd(4, 0x86, rd, 80, out o) && o[1] == activeStage && o[2] == stages.Count;
        }

        public bool SetLod(bool asymmetric, int preset, int lift, int land)
        {
            byte[] o; int st;
            if (!asymmetric)
            {
                if (preset < 0 || preset > 2) preset = 1;
                if (!Exchange(MOUSE_TX, 11, 0x03, new byte[] { 0, 4, 1 }, 3, out o, out st)) return false;
                if (!Exchange(MOUSE_TX, 11, 0x0B, new byte[] { 0, 4, 1, (byte)preset }, 4, out o, out st)) return false;
                Thread.Sleep(40); return Exchange(MOUSE_TX, 11, 0x8B, new byte[] { 0, 4, 0, 0 }, 4, out o, out st) && o[2] == 1 && o[3] == preset;
            }
            if (lift < 2) lift = 2; if (lift > 26) lift = 26;
            if (land < 1) land = 1; if (land >= lift) land = lift - 1;
            if (!Exchange(MOUSE_TX, 11, 0x03, new byte[] { 0, 4, 1 }, 3, out o, out st)) return false;
            if (!Exchange(MOUSE_TX, 11, 0x0B, new byte[] { 0, 4, 4, 0 }, 4, out o, out st)) return false;
            if (!Exchange(MOUSE_TX, 11, 0x05, new byte[] { 0, 4, (byte)(lift - 1), (byte)(land - 1) }, 4, out o, out st)) return false;
            Thread.Sleep(40); return Exchange(MOUSE_TX, 11, 0x85, new byte[] { 0, 4, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, 11, out o, out st) && o[3] == (lift - 1) && o[4] == (land - 1);
        }

        public bool SetSleepSeconds(int sec) { sec = Math.Max(0, Math.Min(65535, sec)); byte[] o; return MouseCmd(7, 0x03, new byte[] { (byte)(sec >> 8), (byte)(sec & 0xFF) }, 2, out o); }
        public bool SetLowBatteryPercent(int pct) { pct = Math.Max(5, Math.Min(100, pct)); byte raw = (byte)Math.Round(pct * 255.0 / 100.0); byte[] o; return MouseCmd(7, 0x01, new byte[] { raw }, 1, out o); }
        public bool SetDynSensitivity(bool enabled, int mode, int threshold)
        {
            mode = Math.Max(0, Math.Min(3, mode)); threshold = Math.Max(0, Math.Min(250, threshold)); byte[] o;
            if (!MouseCmd(11, 0x10, new byte[] { 1, (byte)(enabled ? 1 : 0) }, 2, out o)) return false;
            if (!MouseCmd(11, 0x11, new byte[] { 1, (byte)mode }, 2, out o)) return false;
            if (!MouseCmd(11, 0x12, new byte[] { 1, (byte)mode, (byte)threshold }, 3, out o)) return false;
            return MouseCmd(11, 0x12, new byte[] { 0, (byte)mode, (byte)threshold }, 3, out o);
        }
        public bool SetRotationAngle(int deg) { deg = Math.Max(-44, Math.Min(44, deg)); byte[] o; return MouseCmd(11, 0x14, new byte[] { 1, (byte)(deg != 0 ? 1 : 0), unchecked((byte)(sbyte)deg) }, 3, out o); }
        public bool WriteCustomCurve(float[] pts)
        {
            if (pts == null || pts.Length != CURVE_POINTS) return false;
            byte[] o; int prevMode = 3;
            if (MouseCmd(11, 0x91, new byte[] { 0, 0 }, 2, out o)) prevMode = o[1];
            if (!MouseCmd(11, 0x11, new byte[] { 0, 3 }, 2, out o)) return false;
            bool ok = true;
            for (int start = 0; start < CURVE_POINTS; start += 16)
            {
                int chunk = Math.Min(16, CURVE_POINTS - start);
                byte[] req = new byte[69]; req[0] = 1; req[1] = 3; req[2] = CURVE_POINTS; req[3] = (byte)start; req[4] = (byte)chunk;
                for (int i = 0; i < chunk; i++) Array.Copy(BitConverter.GetBytes(Math.Max(0.10f, Math.Min(5.00f, pts[start + i]))), 0, req, 5 + i * 4, 4);
                if (!MouseCmd(11, 0x13, req, 5 + chunk * 4, out o)) { ok = false; break; }
            }
            if (prevMode != 3) MouseCmd(11, 0x11, new byte[] { 0, (byte)prevMode }, 2, out o);
            return ok;
        }

        // === 按键映射与宏编码支持（兼容 MainForm.KeysAndTools.cs） ===
        public static readonly byte[] SixButtonIds = new byte[] { 0x01, 0x02, 0x03, 0x04, 0x05, 0x60 };

        public static bool IsDpiButtonRecord(byte[] rec)
        {
            return rec != null && rec.Length >= 3 && rec[0] == 0x06;
        }

        public static bool HasLeftClickBinding(byte[] ids, byte[][] recs)
        {
            if (recs == null) return false;
            for (int i = 0; i < recs.Length; i++)
            {
                var r = recs[i];
                if (r != null && r.Length >= 3 && r[0] == 0x01 && r[2] == 0x01) return true;
            }
            return false;
        }

        public static byte[] GetDefaultButtonRecord(byte btnId)
        {
            switch (btnId)
            {
                case 0x01: return new byte[] { 0x01, 0x01, 0x01, 0, 0, 0, 0 };
                case 0x02: return new byte[] { 0x01, 0x01, 0x02, 0, 0, 0, 0 };
                case 0x03: return new byte[] { 0x01, 0x01, 0x03, 0, 0, 0, 0 };
                case 0x04: return new byte[] { 0x01, 0x01, 0x04, 0, 0, 0, 0 };
                case 0x05: return new byte[] { 0x01, 0x01, 0x05, 0, 0, 0, 0 };
                case 0x60: return new byte[] { 0x06, 0x01, 0x01, 0, 0, 0, 0 };
                case 0x09: return new byte[] { 0x01, 0x01, 0x09, 0, 0, 0, 0 };
                case 0x0A: return new byte[] { 0x01, 0x01, 0x0A, 0, 0, 0, 0 };
                default: return new byte[] { 0x00, 0x00, 0x00, 0, 0, 0, 0 };
            }
        }
        public static byte[] MakeMouseButtonRecord(byte mouseCode) { return new byte[] { 0x01, 0x01, mouseCode, 0, 0, 0, 0 }; }
        public static byte[] MakeKeyboardButtonRecord(byte modMask, byte hidKey) { return new byte[] { 0x02, 0x02, modMask, hidKey, 0, 0, 0 }; }
        public static byte[] MakeDisabledButtonRecord() { return new byte[] { 0x00, 0x00, 0x00, 0, 0, 0, 0 }; }
        public static byte[] MakeDpiButtonRecord(byte dpiFunc) { return new byte[] { 0x06, 0x01, dpiFunc, 0, 0, 0, 0 }; }

        public bool SetButtonRecord(byte btnId, byte layer, byte[] rec7, bool persistent)
        {
            if (rec7 == null || rec7.Length != 7) return false;
            byte[] args = new byte[10]; args[0] = (byte)(persistent ? 1 : 0); args[1] = btnId; args[2] = layer;
            Array.Copy(rec7, 0, args, 3, 7);
            byte[] o; return MouseCmd(2, 0x0C, args, 10, out o);
        }

        public bool SetSixButtons(byte[][] recs, bool zh, out string err)
        {
            err = "";
            if (recs == null || recs.Length < 6) { err = zh ? "6 键数据不完整" : "Invalid 6-button records"; return false; }
            var map = new Dictionary<byte, byte[]>();
            for (int i = 0; i < 6; i++) map[SixButtonIds[i]] = recs[i];
            return SetSixButtons(map, zh, out err);
        }

        public bool SetSixButtons(Dictionary<byte, byte[]> records, bool zh, out string err)
        {
            err = "";
            if (records == null || records.Count == 0) return true;
            foreach (var kv in records)
                if (!SetButtonRecord(kv.Key, 0, kv.Value, true)) { err = string.Format("按键 0x{0:X2} 写入失败", kv.Key); return false; }
            return true;
        }

        public bool ApplySnapshotDiff(DeviceSnapshot cur, DeviceSnapshot target, out string summary)
        {
            var ops = new List<string>(); bool allOk = true;
            if (target.PollingRateHz > 0 && target.PollingRateHz != cur.PollingRateHz) { bool ok = SetPollingRate(target.PollingRateHz); allOk &= ok; ops.Add("Poll:" + (ok ? "OK" : "FAIL")); }
            if (target.Stages != null && target.Stages.Count > 0) { bool ok = SetDpiStages(target.Stages, target.ActiveStage); allOk &= ok; ops.Add("DPI:" + (ok ? "OK" : "FAIL")); }
            if (target.LodAsymmetric != cur.LodAsymmetric || target.LodLift != cur.LodLift || target.LodLand != cur.LodLand || target.LodPreset != cur.LodPreset) { bool ok = SetLod(target.LodAsymmetric, target.LodPreset, target.LodLift, target.LodLand); allOk &= ok; ops.Add("LOD:" + (ok ? "OK" : "FAIL")); }
            if (target.SleepSeconds != cur.SleepSeconds) { allOk &= SetSleepSeconds(target.SleepSeconds); ops.Add("Sleep"); }
            if (target.LowBatteryPercent != cur.LowBatteryPercent) { allOk &= SetLowBatteryPercent(target.LowBatteryPercent); ops.Add("LowBat"); }
            if (target.RotationAngle != cur.RotationAngle) { allOk &= SetRotationAngle(target.RotationAngle); ops.Add("Angle"); }
            if (target.Sensor != null && target.Sensor.Persist != null && target.Sensor.Persist.Valid)
            {
                bool ok = WritePersistConfig(target.Sensor.Persist); allOk &= ok; ops.Add("Flash:" + (ok ? "OK" : "FAIL"));
            }
            summary = ops.Count > 0 ? string.Join(" ", ops) : "No change";
            return allOk;
        }

        public static string SerializeProfile(DeviceSnapshot s)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# OpenMouseHub Viper V3 Pro Profile (OpenV3 v2)");
            sb.AppendLine("PollingRate=" + s.PollingRateHz);
            sb.AppendLine("ActiveStage=" + s.ActiveStage);
            sb.AppendLine("StageCount=" + s.Stages.Count);
            for (int i = 0; i < s.Stages.Count; i++) sb.AppendFormat("Stage{0}={1},{2}\r\n", i + 1, s.Stages[i].X, s.Stages[i].Y);
            sb.AppendLine("LodAsym=" + (s.LodAsymmetric ? 1 : 0));
            sb.AppendLine("LodPreset=" + s.LodPreset);
            sb.AppendLine("LodLift=" + s.LodLift);
            sb.AppendLine("LodLand=" + s.LodLand);
            sb.AppendLine("SleepSec=" + s.SleepSeconds);
            sb.AppendLine("LowBat=" + s.LowBatteryPercent);
            sb.AppendLine("Rotation=" + s.RotationAngle);
            sb.AppendLine("DynEn=" + (s.DynEnabled ? 1 : 0));
            sb.AppendLine("DynMode=" + s.DynMode);
            sb.AppendLine("DynThresh=" + s.DynThreshold);
            if (s.Sensor != null && s.Sensor.Persist != null && s.Sensor.Persist.Valid)
                sb.AppendLine("Flash16=" + BitConverter.ToString(s.Sensor.Persist.ToBytes16()).Replace("-", ""));
            return sb.ToString();
        }

        public static DeviceSnapshot ParseProfile(string txt)
        {
            var s = new DeviceSnapshot();
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in (txt ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = raw.Trim(); if (line.StartsWith("#") || !line.Contains("=")) continue;
                int eq = line.IndexOf('='); map[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }
            int v;
            if (map.ContainsKey("PollingRate") && int.TryParse(map["PollingRate"], out v)) s.PollingRateHz = v;
            if (map.ContainsKey("ActiveStage") && int.TryParse(map["ActiveStage"], out v)) s.ActiveStage = v;
            int sc = 1; if (map.ContainsKey("StageCount")) int.TryParse(map["StageCount"], out sc);
            for (int i = 1; i <= Math.Max(1, Math.Min(5, sc)); i++)
            {
                string k = "Stage" + i;
                if (map.ContainsKey(k))
                {
                    string[] p = map[k].Split(',');
                    int x = 1600, y = 1600;
                    if (p.Length >= 1) int.TryParse(p[0], out x);
                    if (p.Length >= 2) int.TryParse(p[1], out y); else y = x;
                    s.Stages.Add(new DpiStage { Index = i, X = NormalizeDpi(x), Y = NormalizeDpi(y) });
                }
            }
            if (s.Stages.Count == 0) s.Stages.Add(new DpiStage { Index = 1, X = 1600, Y = 1600 });
            if (map.ContainsKey("LodAsym")) s.LodAsymmetric = (map["LodAsym"] == "1");
            if (map.ContainsKey("LodPreset") && int.TryParse(map["LodPreset"], out v)) s.LodPreset = v;
            if (map.ContainsKey("LodLift") && int.TryParse(map["LodLift"], out v)) s.LodLift = v;
            if (map.ContainsKey("LodLand") && int.TryParse(map["LodLand"], out v)) s.LodLand = v;
            if (map.ContainsKey("SleepSec") && int.TryParse(map["SleepSec"], out v)) s.SleepSeconds = v;
            if (map.ContainsKey("LowBat") && int.TryParse(map["LowBat"], out v)) s.LowBatteryPercent = v;
            if (map.ContainsKey("Rotation") && int.TryParse(map["Rotation"], out v)) s.RotationAngle = v;
            if (map.ContainsKey("DynEn")) s.DynEnabled = (map["DynEn"] == "1");
            if (map.ContainsKey("DynMode") && int.TryParse(map["DynMode"], out v)) s.DynMode = v;
            if (map.ContainsKey("DynThresh") && int.TryParse(map["DynThresh"], out v)) s.DynThreshold = v;
            if (map.ContainsKey("Flash16") && map["Flash16"].Length == 32)
            {
                byte[] b16 = new byte[16];
                for (int i = 0; i < 16; i++) b16[i] = byte.Parse(map["Flash16"].Substring(i * 2, 2), NumberStyles.HexNumber);
                s.Sensor.Persist = OpenV3PersistConfig.FromBytes16(b16, 0);
            }
            return s;
        }
    }
}
