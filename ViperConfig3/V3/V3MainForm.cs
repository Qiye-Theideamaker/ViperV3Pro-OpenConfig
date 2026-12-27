// ============================================================================
// OpenMouseHub · Viper V3 Pro 全自研异步主窗体 (OpenV3 v1.19.00 Flash 持久化)
// 核心工程特性：
//   1. 全异步后台串行 HID IO 队列 (_ioBusy 防并发抢总线，0 阻塞 UI，0 Application.DoEvents)
//   2. 默认快读模式 (跳过 33 个曲线/按键包，<0.3s 进界面)，切页自动后台懒加载
//   3. 单包 13ms 批量读 16 寄存器 + 单包写入 Flash 0x098000 并立即生效
//   4. 拖滑轨零重排 (UpdateHeroKpi/MarkDirty/UpdateSideBySideRegUi 零额外布局开销)
// ============================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using OpenMouseHub.Core;

namespace OpenMouseHub.V3
{
    public partial class V3MainForm : Form
    {
        static readonly Color C_BG      = UiTheme.Bg;
        static readonly Color C_SIDE    = UiTheme.Side;
        static readonly Color C_CARD    = UiTheme.Card;
        static readonly Color C_INPUT   = UiTheme.Input;
        static readonly Color C_ACCENT  = UiTheme.Accent;
        static readonly Color C_ACCENTD = UiTheme.AccentSoft;
        static readonly Color C_TEXT    = UiTheme.Text;
        static readonly Color C_MUTED   = UiTheme.Muted;
        static readonly Color C_WARN    = UiTheme.Warn;
        static readonly Color C_ERR     = UiTheme.Err;

        public Action OnReturnToHub;

        readonly ViperTransport _transport = new ViperTransport();
        DeviceSnapshot _snap = new DeviceSnapshot();
        readonly bool _previewMode;
        readonly bool _standaloneMode;
        bool _zh = true;
        bool _expertMode = true;
        bool _hasUnsavedChanges = false;
        int _currentTab = 0;
        bool _loadingUi = false;
        volatile bool _ioBusy = false;

        DarkComboBox _cmbDevices;
        Label _lblDeviceTitle, _lblFwBadge, _lblHookBadge, _lblBatBadge, _lblHeroKpi, _lblSafeHint, _lblStatus;
        PictureBox _pbCat;
        ModeSegmentedSwitch _modeSwitch;
        Button _btnRefresh, _btnImport, _btnExport, _btnLang, _btnApply, _btnUndo, _btnRedo, _btnSponsor;
        ToolTip _tips = new ToolTip();
        float _dpiScale = 1.0f;

        UiPrefs _prefs = new UiPrefs();
        Image _rawWallpaper;
        PageCanvasPanel _contentHost;
        Panel _titleBar, _heroBar, _dockBar, _botBar, _applyWrap;
        WindowCaptionButton _btnWinMin, _btnWinMax, _btnWinClose;
        System.Windows.Forms.Timer _resizeDebounceTimer, _hotplugTimer, _wakeRetryTimer;
        int _hotplugRetryStep = 0;

        string L(string zh, string en) { return _zh ? zh : en; }

        class HistoryItem { public string Desc; public DeviceSnapshot Before; public DeviceSnapshot After; }
        readonly Stack<HistoryItem> _undoStack = new Stack<HistoryItem>();
        readonly Stack<HistoryItem> _redoStack = new Stack<HistoryItem>();

        const int PAGE_COUNT = 7;
        readonly DockNavButton[] _navBtns = new DockNavButton[PAGE_COUNT];
        readonly PageCanvasPanel[] _pages = new PageCanvasPanel[PAGE_COUNT];

        // 性能页核心状态：回报率 (1K/2K/4K/8K) + 传感器刷新率 (0=原厂动态, 1=13K, 2=16K, 3=20K)
        readonly int[] _rateVals = new[] { 1000, 2000, 4000, 8000 };
        readonly int[] _fpsModes = new[] { 0, 1, 2, 3 };
        readonly Button[] _rateBtns = new Button[4];
        int _selectedRate = 1000;
        int _selectedFpsMode = 0;

        CheckBox _chkSplitXY, _chkDpiStep1;
        readonly RadioButton[] _dpiRadios = new RadioButton[5];
        readonly NumericUpDown[] _dpiX = new NumericUpDown[5];
        readonly NumericUpDown[] _dpiY = new NumericUpDown[5];
        readonly Panel[] _dpiRows = new Panel[5];
        int _stageCount = 1;
        Button _btnAddStage, _btnDelStage;
        RadioButton _radLodSym, _radLodAsym;
        DarkComboBox _cmbLodPreset, _cmbDongleLed;
        SmoothSlider _sldLodLift, _sldLodLand;
        Label _lblLodLiftVal, _lblLodLandVal;
        NumericUpDown _numSleep, _numLowBat;

        CardPanel _cardLiveCheck, _cardTel, _cardDbg;
        Button _btnReadLiveRegs, _btnCopyLiveRegs, _btnToggleDev, _btnRestoreSensor;
        Label _lblLiveRegsCol, _lblPersistRegsCol, _lblAsyncSafetyHint, _lblSensorRegs, _lblHookNotice, _lblFpsCompare, _lblFpsHint;
        bool _showDevRegs = false;
        readonly QuickPresetCard[] _presetBtns = new QuickPresetCard[4];
        CheckBox _chkDisableRest, _chkDownshift;
        NumericUpDown _numDbgBank, _numDbgReg, _numDbgVal;
        CheckBox _chkDbgUnlockWrite;
        Button _btnDbgRead, _btnDbgWrite;
        Label _lblDbgOut;

        SmoothSlider _sldAngle;
        Label _lblAngleVal;
        Button _btnAngleZero, _btnCurveFlat;
        CheckBox _chkDynEn;
        DarkComboBox _cmbDynMode;
        NumericUpDown _numDynThresh;
        CurveCanvas _curveCanvas;

        CheckBox _chkRawMeasure;
        Button _btnRawReset;
        Label _lblRawStats;
        TimingGraph _timingGraph;
        ListView _lvButtons;
        System.Windows.Forms.Timer _rawUiTimer;
        long _lastQpc = 0;
        readonly double[] _recentIntervalsRing = new double[400];
        int _recentIntervalsHead = 0, _recentIntervalsCount = 0;
        double _peakHz = 0;
        int _totalPackets = 0;

        Label _lblFwCurBig, _lblFwDongle, _lblFwConnHint, _lblFwCheckResult, _lblFwSha, _lblFwFlashWarn;
        TextBox _txtManifestUrl, _txtChangelog;
        Button _btnCheckUpdate, _btnOpenOfficial, _btnDoUpdate, _btnDoRollback, _btnClearPersist, _btnCleanTemp;
        string _lastDevSignature = "";
        DarkComboBox _cmbReleases;
        FirmwareManifest _manifest;

        const int WM_INPUT = 0x00FF, WM_DEVICECHANGE = 0x0219, WM_NCHITTEST = 0x0084, WM_NCLBUTTONDOWN = 0x00A1, WM_GETMINMAXINFO = 0x0024;
        const int HTCAPTION = 2, HTLEFT = 10, HTRIGHT = 11, HTTOP = 12, HTTOPLEFT = 13, HTTOPRIGHT = 14, HTBOTTOM = 15, HTBOTTOMLEFT = 16, HTBOTTOMRIGHT = 17;
        const int DBT_DEVNODES_CHANGED = 0x0007, DBT_DEVICEARRIVAL = 0x8000, DBT_DEVICEREMOVECOMPLETE = 0x8004;

        [StructLayout(LayoutKind.Sequential)] struct RAWINPUTDEVICE { public ushort UsagePage, Usage; public uint Flags; public IntPtr Target; }
        [StructLayout(LayoutKind.Sequential)] struct POINTAPI { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct MINMAXINFO { public POINTAPI ptReserved, ptMaxSize, ptMaxPosition, ptMinTrackSize, ptMaxTrackSize; }
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] devs, uint num, uint size);
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        public V3MainForm(bool previewMode, bool startChinese, bool standaloneMode = false)
        {
            _previewMode = previewMode;
            _standaloneMode = standaloneMode;
            _zh = startChinese;
            try { using (var g = CreateGraphics()) _dpiScale = Math.Max(1.0f, g.DpiX / 96.0f); } catch { _dpiScale = 1.0f; }
            AutoScaleMode = AutoScaleMode.None;
            Text = _standaloneMode ? "ViperConfig 3 · Razer Viper V3 Pro (OpenV3)" : "OpenMouseHub · Razer Viper V3 Pro (OpenV3)";
            try { var ic = Icon.ExtractAssociatedIcon(Application.ExecutablePath); if (ic != null) Icon = ic; } catch { }
            _prefs = UiPrefs.Load();
            UiTheme.ApplyAccent(Color.FromArgb(_prefs.AccentRgb), _prefs.BorderTintPct);
            UiTheme.CardOpacity = _prefs.CardAlpha; UiTheme.BorderAlpha = _prefs.BorderAlpha; UiTheme.ControlAlpha = _prefs.ControlAlpha;
            FormBorderStyle = FormBorderStyle.None;
            Padding = new Padding(1);
            Size = new Size(_prefs.WinWidth, _prefs.WinHeight);
            MinimumSize = new Size(960, 640);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = UiTheme.Bg; ForeColor = UiTheme.Text; Font = new Font("Microsoft YaHei UI", 9.0f);
            DoubleBuffered = true; KeyPreview = true;

            KeyDown += (s, e) => {
                if (e.Control && e.Shift && e.KeyCode == Keys.R) { EmergencyClearPersistSlot(); e.Handled = true; e.SuppressKeyPress = true; }
                else if (e.Control && e.KeyCode == Keys.Z) { PerformUndo(); e.Handled = true; }
                else if (e.Control && e.KeyCode == Keys.Y) { PerformRedo(); e.Handled = true; }
                else if (e.Control && e.KeyCode == Keys.S && _currentTab <= 3) { ApplyCurrentPage(); e.Handled = true; }
            };

            BuildLayout();
            ApplyLanguage();

            _rawUiTimer = new System.Windows.Forms.Timer { Interval = 120 };
            _rawUiTimer.Tick += (s, e) => RefreshTimingUi();

            // 轻量两段热插拔补扫（纯后台异步执行，零 UI 阻塞）
            _hotplugTimer = new System.Windows.Forms.Timer { Interval = 700 };
            _hotplugTimer.Tick += (s, e) => {
                _hotplugTimer.Stop();
                HandleUsbHotplugAsync();
                _hotplugRetryStep++;
                if (!_snap.Connected && _hotplugRetryStep == 1) { _hotplugTimer.Interval = 1600; _hotplugTimer.Start(); }
            };

            // 接收器在线待唤醒异步探测（1s 自动轮询，拔线切无线后秒速自动重连，绝不抢占正在进行的 IO）
            _wakeRetryTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            _wakeRetryTimer.Tick += (s, e) => {
                if (_previewMode || IsDisposed || _snap.Connected || _ioBusy || !_transport.IsOpen) { if (_snap.Connected) _wakeRetryTimer.Stop(); return; }
                RunBgIo(null, () => {
                    byte[] o;
                    return _transport.MouseCmd(0, 0x87, new byte[4], 4, out o);
                }, (res) => {
                    if (res is bool && (bool)res) { _wakeRetryTimer.Stop(); ReadSnapshotAndBindAsync(); }
                });
            };

            _resizeDebounceTimer = new System.Windows.Forms.Timer { Interval = 80 };
            _resizeDebounceTimer.Tick += (s, e) => { _resizeDebounceTimer.Stop(); RebuildWallpaperCache(); DoResponsiveRelayout(); };

            Resize += (s, e) => {
                if (WindowState == FormWindowState.Minimized) return;
                bool isMax = (WindowState == FormWindowState.Maximized);
                Padding = isMax ? Padding.Empty : new Padding(1);
                if (_btnWinMax != null) { _btnWinMax.IsMaximized = isMax; _btnWinMax.Invalidate(); }
                DoResponsiveRelayout(); Invalidate();
                if (_rawWallpaper != null && _resizeDebounceTimer != null) { _resizeDebounceTimer.Stop(); _resizeDebounceTimer.Start(); }
            };

            Shown += (s, e) => {
                UiTheme.ApplyDarkWindowFrame(this);
                LoadWallpaperFromPrefs(); RefreshAdaptiveAccentAndApply(false); SyncWindowsEppUi(); DoResponsiveRelayout();
                if (_previewMode) LoadPreviewData(); else RefreshDevicesAsync(true);
            };
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); UiTheme.ApplyDarkWindowFrame(this); }

        // === 统一后台串行异步 IO 队列（彻底杜绝卡顿与无线并发抢总线！） ===
        void RunBgIo(string busyText, Func<object> bgWork, Action<object> onUiDone)
        {
            if (_ioBusy) return;
            _ioBusy = true;
            if (!string.IsNullOrEmpty(busyText)) SetStatus(busyText, UiTheme.Muted);
            if (_btnRefresh != null) _btnRefresh.Enabled = false;
            if (_btnApply != null) _btnApply.Enabled = false;

            Task.Run(() => {
                object res = null;
                Exception err = null;
                try { res = bgWork(); }
                catch (Exception ex) { err = ex; ErrorReporter.LogError("V3 BgIo", ex); }

                if (IsDisposed || !IsHandleCreated) { _ioBusy = false; return; }
                try
                {
                    BeginInvoke((Action)(() => {
                        _ioBusy = false;
                        if (IsDisposed) return;
                        if (_btnRefresh != null) _btnRefresh.Enabled = true;
                        if (_btnApply != null) _btnApply.Enabled = true;
                        if (err != null) SetStatus("✗ " + err.Message, UiTheme.Err);
                        else if (onUiDone != null) onUiDone(res);
                    }));
                }
                catch { _ioBusy = false; }
            });
        }

        static string DescribeDeadzone(int v, bool zh)
        {
            if (v == 0) return zh ? "0 · 零门槛极限（微动即走）" : "0 · Zero Threshold (Instant)";
            if (v < 20) return string.Format(zh ? "{0} · 极敏低门槛" : "{0} · Ultra Sensitive", v);
            if (v < 32) return string.Format(zh ? "{0} · 轻稳跟手" : "{0} · Light Steady", v);
            if (v == 32) return zh ? "32 · V3P 原厂默认" : "32 · V3P Stock Default";
            if (v == 40) return zh ? "40 · V4P 原厂默认" : "40 · V4P Stock Default";
            if (v < 40) return string.Format(zh ? "{0} · 均衡偏稳" : "{0} · Balanced", v);
            if (v >= 60) return string.Format(zh ? "{0} · 最大抑制" : "{0} · Max Filter", v);
            return string.Format(zh ? "{0} · 重度死区" : "{0} · Heavy Filter", v);
        }

        static string DescribeLanding(int v, bool zh)
        {
            if (v == 0) return zh ? "0 · 零平滑极限（完全关闭）" : "0 · Zero Smooth (OFF)";
            if (v == 2) return zh ? "2 · V3P 原厂默认（极脆 · 推荐）" : "2 · V3P Stock Default (Crisp · Best)";
            if (v <= 3) return string.Format(zh ? "{0} · 极脆低阻尼（推荐）" : "{0} · Crisp Low-Damp (Best)", v);
            if (v <= 7) return string.Format(zh ? "{0} · 轻度平滑" : "{0} · Light Smooth", v);
            if (v <= 15) return string.Format(zh ? "{0} · 适中柔滑" : "{0} · Medium Smooth", v);
            if (v < 32) return string.Format(zh ? "{0} · 较强阻尼" : "{0} · Soft / Strong", v);
            return zh ? "32 · V4P 原厂默认（重阻尼）" : "32 · V4P Stock (Heavy)";
        }

        static string DescribeHighDpi(int lvl, bool zh)
        {
            switch (lvl)
            {
                case 0: return zh ? "全关（实验项 · 0x00）" : "OFF (Exp · 0x00)";
                case 1: return zh ? "轻度（V3P 原厂默认 · 推荐）" : "Light (V3P Stock · Best)";
                case 2: return zh ? "中度滤波 (0x81)" : "Medium (0x81)";
                default: return zh ? "重度滤波 (0x83)" : "Heavy (0x83)";
            }
        }

        void SyncComboHighlightFromSliders()
        {
            if (_loadingUi || !_snap.HookActive) return;
            int dz = _sldDeadzone != null ? _sldDeadzone.Value : -1;
            int ld = _sldLanding != null ? _sldLanding.Value : -1;
            var pc = _snap.Sensor != null ? _snap.Sensor.Persist : null;
            int match = -1;
            if (pc != null && (!pc.Valid || pc.EnableMask == 0) && dz == 32 && ld == 2) match = 0;
            else if (dz == 32 && ld == 2) match = 1;
            else if (dz == 0 && ld == 2) match = 2;
            else if (dz == 0 && ld == 0) match = 3;
            for (int i = 0; i < 4; i++)
            {
                if (_presetBtns[i] == null) continue;
                _presetBtns[i].IsActive = (i == match);
                _presetBtns[i].Invalidate();
            }
        }

        void BuildLayout()
        {
            _contentHost = new PageCanvasPanel { Dock = DockStyle.Fill, BackColor = UiTheme.Bg, Padding = new Padding(20, 16, 20, 12), IsWallpaperRoot = true };
            for (int i = 0; i < PAGE_COUNT; i++) { _pages[i] = new PageCanvasPanel { Dock = DockStyle.Fill, BackColor = UiTheme.Bg, AutoScroll = true, Visible = (i == 0) }; _contentHost.Controls.Add(_pages[i]); }

            var heroBar = new Panel { Dock = DockStyle.Top, Height = 84, BackColor = UiTheme.HeroMid };
            _heroBar = heroBar;
            heroBar.Paint += (s, e) => {
                var r = heroBar.ClientRectangle;
                if (r.Width > 0 && r.Height > 0) using (var lg = new LinearGradientBrush(r, UiTheme.HeroStart, UiTheme.HeroEnd, 0f)) e.Graphics.FillRectangle(lg, r);
                using (var p = new Pen(UiTheme.Border, 1f)) e.Graphics.DrawLine(p, 0, heroBar.Height - 1, heroBar.Width, heroBar.Height - 1);
            };

            _lblDeviceTitle = new Label { Text = "Razer Viper V3 Pro", Font = new Font("Segoe UI", 11.2f, FontStyle.Bold), ForeColor = UiTheme.Text, BackColor = Color.Transparent, AutoSize = true, Location = new Point(16, 12) };
            _cmbDevices = new DarkComboBox { Location = new Point(190, 13), Width = 240, DropDownWidth = 360 };
            _cmbDevices.SelectedIndexChanged += (s, e) => { RelayoutHeroBar(); if (!_loadingUi && !_previewMode) ConnectSelectedDeviceAsync(); };

            _lblFwBadge   = MakeBadge("固件 -",  new Point(438, 14), UiTheme.Card2, UiTheme.Text);
            _lblBatBadge  = MakeBadge("电量 -",  new Point(520, 14), UiTheme.Card2, UiTheme.Accent);
            _lblHookBadge = MakeBadge("状态 -",  new Point(16, 48),  UiTheme.Card2, UiTheme.Muted);
            _lblHeroKpi   = new Label { Location = new Point(160, 50), Size = new Size(496, 22), BackColor = Color.Transparent, ForeColor = UiTheme.Muted, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Microsoft YaHei UI", 8.5f) };

            _modeSwitch = new ModeSegmentedSwitch { Location = new Point(620, 12), Size = new Size(148, 28), ExpertMode = _expertMode };
            _modeSwitch.ModeChanged += (s, e) => { _expertMode = _modeSwitch.ExpertMode; ApplyExpertModeVisibility(); };
            _btnRefresh = MakeMiniBtn("刷新", new Point(774, 12), 46); _btnRefresh.Height = 28;
            _btnImport  = MakeMiniBtn("导入", new Point(824, 12), 46); _btnImport.Height = 28;
            _btnExport  = MakeMiniBtn("导出", new Point(874, 12), 46); _btnExport.Height = 28;
            _btnLang    = MakeMiniBtn("EN",   new Point(924, 12), 36); _btnLang.Height = 28;
            _btnRefresh.Click += (s, e) => { if (_previewMode) LoadPreviewData(); else RefreshDevicesAsync(false); };
            _btnImport.Click  += (s, e) => ImportProfile();
            _btnExport.Click  += (s, e) => ExportProfile();
            _btnLang.Click    += (s, e) => { _zh = !_zh; RebuildAllPagesForLanguage(); };
            _lblSafeHint = new Label { Location = new Point(620, 51), Size = new Size(340, 22), Visible = false };

            Image catAvatar = null;
            try { using (var s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("OpenMouseHub.app_icon.png")) if (s != null) catAvatar = Image.FromStream(s); } catch { }
            if (catAvatar != null)
            {
                _pbCat = new PictureBox { Image = catAvatar, SizeMode = PictureBoxSizeMode.Zoom, Location = new Point(972, 16), Size = new Size(50, 50), BackColor = Color.Transparent, Cursor = Cursors.Hand };
                _pbCat.Click += (s, e) => ShowSponsorDialog();
                heroBar.Controls.Add(_pbCat);
            }
            heroBar.Controls.AddRange(new Control[] { _lblDeviceTitle, _cmbDevices, _lblFwBadge, _lblBatBadge, _lblHookBadge, _lblHeroKpi, _modeSwitch, _btnRefresh, _btnImport, _btnExport, _btnLang, _lblSafeHint });

            var botBar = new Panel { Dock = DockStyle.Bottom, Height = 52, BackColor = UiTheme.Side };
            _botBar = botBar;
            botBar.Paint += (s, e) => { using (var p = new Pen(UiTheme.Border, 1f)) e.Graphics.DrawLine(p, 0, 0, botBar.Width, 0); };
            var applyWrap = new Panel { Dock = DockStyle.Right, Width = 382, BackColor = Color.Transparent };
            _applyWrap = applyWrap;
            _btnUndo = MakeMiniBtn("↩ 撤销", new Point(6, 9), 84); _btnUndo.Height = 34; _btnUndo.Enabled = false; _btnUndo.Click += (s, e) => PerformUndo();
            _btnRedo = MakeMiniBtn("↪ 重做", new Point(96, 9), 84); _btnRedo.Height = 34; _btnRedo.Enabled = false; _btnRedo.Click += (s, e) => PerformRedo();
            _btnApply = new Button { Text = "应用当前页修改", Location = new Point(188, 9), Size = new Size(176, 34), BackColor = UiTheme.Accent, ForeColor = Color.FromArgb(6, 18, 22), FlatStyle = FlatStyle.Flat, Font = new Font("Microsoft YaHei UI", 9.3f, FontStyle.Bold), Cursor = Cursors.Hand };
            _btnApply.FlatAppearance.BorderSize = 0; _btnApply.Click += (s, e) => ApplyCurrentPage();
            applyWrap.Controls.AddRange(new Control[] { _btnUndo, _btnRedo, _btnApply });
            _lblStatus = new Label { Dock = DockStyle.Fill, Padding = new Padding(18, 0, 10, 0), TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, ForeColor = UiTheme.Muted, Font = new Font("Microsoft YaHei UI", 8.9f) };
            botBar.Controls.Add(_lblStatus); botBar.Controls.Add(applyWrap);

            var mainArea = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Bg };
            mainArea.Controls.Add(_contentHost); mainArea.Controls.Add(botBar); mainArea.Controls.Add(heroBar);

            var dockBar = new Panel { Dock = DockStyle.Left, Width = 82, BackColor = UiTheme.Side };
            _dockBar = dockBar;
            dockBar.Paint += (s, e) => { using (var p = new Pen(UiTheme.Border, 1f)) e.Graphics.DrawLine(p, dockBar.Width - 1, 0, dockBar.Width - 1, dockBar.Height); };

            if (_standaloneMode)
            {
                var logoBadge = new Panel { Location = new Point(11, 10), Size = new Size(60, 48), BackColor = UiTheme.CyanSoft };
                logoBadge.Paint += (s, e) => {
                    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var p = new Pen(UiTheme.Cyan, 1.4f)) e.Graphics.DrawRectangle(p, 0, 0, logoBadge.Width - 1, logoBadge.Height - 1);
                    using (var f = new Font("Segoe UI", 14.5f, FontStyle.Bold))
                        TextRenderer.DrawText(e.Graphics, "V3", f, new Rectangle(0, 0, logoBadge.Width, logoBadge.Height), UiTheme.Cyan, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                };
                dockBar.Controls.Add(logoBadge);
            }
            else
            {
                var btnHubBack = new Button { Location = new Point(11, 10), Size = new Size(60, 48), FlatStyle = FlatStyle.Flat, BackColor = UiTheme.Card2, ForeColor = UiTheme.Cyan, Font = new Font("Microsoft YaHei UI", 8.2f, FontStyle.Bold), Cursor = Cursors.Hand, Text = L("⌂\n大厅", "⌂\nHub") };
                btnHubBack.FlatAppearance.BorderColor = UiTheme.Cyan; btnHubBack.FlatAppearance.BorderSize = 1;
                btnHubBack.Click += (s, e) => ReturnToHub();
                dockBar.Controls.Add(btnHubBack);
            }

            string[] glyphs = { "⚡", "◎", "∿", "⌘", "▤", "⇪", "⚙" };
            for (int i = 0; i < PAGE_COUNT; i++)
            {
                int idx = i;
                var nb = new DockNavButton { Location = new Point(11, 68 + i * 50), Size = new Size(60, 44), GlyphText = glyphs[i] };
                nb.Click += (s, e) => SwitchTab(idx);
                _navBtns[i] = nb; dockBar.Controls.Add(nb);
            }

            var dockBot = new Panel { Dock = DockStyle.Bottom, Height = 100, BackColor = Color.Transparent };
            _btnSponsor = new Button { Location = new Point(8, 2), Size = new Size(66, 54), FlatStyle = FlatStyle.Flat, BackColor = UiTheme.PinkSoft, ForeColor = UiTheme.Pink, Font = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Bold), Cursor = Cursors.Hand, Text = L("♡\n关于", "♡\nAbout") };
            _btnSponsor.FlatAppearance.BorderColor = UiTheme.Pink; _btnSponsor.FlatAppearance.BorderSize = 1; _btnSponsor.Click += (s, e) => ShowSponsorDialog();
            _btnBugReport = new Button { Location = new Point(8, 62), Size = new Size(66, 28), FlatStyle = FlatStyle.Flat, BackColor = UiTheme.Card2, ForeColor = UiTheme.Muted, Font = new Font("Microsoft YaHei UI", 7.8f), Cursor = Cursors.Hand, Text = L("日志", "Logs") };
            _btnBugReport.FlatAppearance.BorderColor = UiTheme.Border; _btnBugReport.FlatAppearance.BorderSize = 1; _btnBugReport.Click += (s, e) => ErrorReporter.ShowReportDialog(this, _zh, null, null);
            dockBot.Controls.AddRange(new Control[] { _btnSponsor, _btnBugReport }); dockBar.Controls.Add(dockBot);

            _titleBar = new Panel { Dock = DockStyle.Top, Height = 32, BackColor = UiTheme.Side };
            _titleBar.Paint += (s, e) => {
                var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var br = new SolidBrush(_standaloneMode ? UiTheme.Cyan : UiTheme.Accent)) g.FillEllipse(br, 14, 12, 8, 8);
                string brand = _standaloneMode ? "ViperConfig 3" : "OpenMouseHub";
                using (var f = new Font("Segoe UI", 8.8f, FontStyle.Bold)) TextRenderer.DrawText(g, brand, f, new Rectangle(28, 0, 120, 32), UiTheme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                using (var fs = new Font("Segoe UI", 8.1f)) TextRenderer.DrawText(g, "·  Razer Viper V3 Pro  " + ErrorReporter.APP_VERSION + "  (OpenV3 Native)", fs, new Rectangle(138, 0, 420, 32), UiTheme.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                using (var p = new Pen(UiTheme.Border, 1f)) g.DrawLine(p, 0, _titleBar.Height - 1, _titleBar.Width, _titleBar.Height - 1);
            };
            _titleBar.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left && e.Clicks == 1) { ReleaseCapture(); SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero); } };
            _titleBar.DoubleClick += (s, e) => ToggleMaximizeWindow();

            var winBtnHost = new Panel { Dock = DockStyle.Right, Width = 132, BackColor = Color.Transparent };
            _btnWinMin = new WindowCaptionButton { ButtonKind = 0, Location = new Point(0, 0), Size = new Size(44, 31) };
            _btnWinMax = new WindowCaptionButton { ButtonKind = 1, Location = new Point(44, 0), Size = new Size(44, 31) };
            _btnWinClose = new WindowCaptionButton { ButtonKind = 2, Location = new Point(88, 0), Size = new Size(44, 31) };
            _btnWinMin.Click += (s, e) => WindowState = FormWindowState.Minimized;
            _btnWinMax.Click += (s, e) => ToggleMaximizeWindow();
            _btnWinClose.Click += (s, e) => Close();
            winBtnHost.Controls.AddRange(new Control[] { _btnWinMin, _btnWinMax, _btnWinClose });
            _titleBar.Controls.Add(winBtnHost);

            Controls.Add(mainArea); Controls.Add(dockBar); Controls.Add(_titleBar);

            BuildPagePerformance(_pages[0]); BuildPageSensor(_pages[1]); BuildPageDynamic(_pages[2]);
            BuildPageKeysAndMacros(_pages[3]); BuildPageLab(_pages[4]); BuildPageFirmware(_pages[5]); BuildPageAppearance(_pages[6]);
            InitKeysAndMacrosLifecycle(); ApplyExpertModeVisibility(); SwitchTab(0);
        }

        void ReturnToHub()
        {
            try { _wakeRetryTimer.Stop(); _hotplugTimer.Stop(); _transport.Close(); } catch { }
            if (OnReturnToHub != null) { Hide(); OnReturnToHub(); }
            Close();
        }

        // === 核心交互：回报率 + 横向 4 档传感器刷新率 (原厂动态 / 13K / 16K / 20K) ===
        void HighlightRateAndScanButtons()
        {
            bool wired = (_snap != null && _snap.IsWired);
            for (int i = 0; i < 4; i++)
            {
                if (_rateBtns[i] == null) continue;
                int hz = _rateVals[i];
                bool allowed = !wired || hz <= 1000;
                bool sel = (_selectedRate == hz);
                _rateBtns[i].Enabled = allowed;
                _rateBtns[i].BackColor = sel ? UiTheme.AccentSoft : (allowed ? UiTheme.Bg : Color.FromArgb(13, 19, 31));
                _rateBtns[i].ForeColor = sel ? UiTheme.Accent : (allowed ? UiTheme.Muted : Color.FromArgb(62, 76, 98));
                _rateBtns[i].FlatAppearance.BorderColor = sel ? UiTheme.Accent : (allowed ? UiTheme.Border : Color.FromArgb(24, 32, 46));
                _rateBtns[i].FlatAppearance.BorderSize = sel ? 2 : 1;
            }

            bool hookOn = _previewMode || (_snap != null && _snap.Connected && _snap.HookActive);
            string[] labels = { L("原厂动态", "Dynamic"), "13K", "16K", "20K" };
            for (int i = 0; i < 4; i++)
            {
                if (_scanBtns[i] == null) continue;
                int fm = _fpsModes[i];
                bool sel = hookOn && (_selectedFpsMode == fm || (fm == 0 && _selectedFpsMode == 4));
                Color ac = (fm >= 2) ? UiTheme.Cyan : UiTheme.Accent;
                Color acSoft = (fm >= 2) ? UiTheme.CyanSoft : UiTheme.AccentSoft;
                _scanBtns[i].Text = labels[i];
                _scanBtns[i].Enabled = hookOn;
                _scanBtns[i].BackColor = sel ? acSoft : (hookOn ? UiTheme.Bg : Color.FromArgb(13, 19, 31));
                _scanBtns[i].ForeColor = sel ? ac : (hookOn ? UiTheme.Muted : Color.FromArgb(62, 76, 98));
                _scanBtns[i].FlatAppearance.BorderColor = sel ? ac : (hookOn ? UiTheme.Border : Color.FromArgb(24, 32, 46));
                _scanBtns[i].FlatAppearance.BorderSize = sel ? 2 : 1;
            }
            if (_lblFpsHint != null)
            {
                _lblFpsHint.Text = wired
                    ? L("USB 有线模式：回报率最高 1000 Hz；刷入 OpenV3 v1.19.00 后传感器刷新率写入 Flash 断电永久保存。", "USB Wired (max 1000 Hz); sensor refresh saved to Flash 0x098000.")
                    : L("无线 8K 模式：16K 与 8K/4K/2K 完美整倍，20K 满血裸感；点右下角「应用」单包写入 Flash 永久生效！", "Wireless 8K: 16K (2x of 8K) or 20K max raw; click Apply to persist to Flash!");
                _lblFpsHint.ForeColor = UiTheme.Dim;
            }
            if (_lblFpsCompare != null)
                _lblFpsCompare.Text = string.Format("{0} Hz + {1}", _selectedRate, ViperTransport.FpsModeLabel(_selectedFpsMode, _zh));
        }

        void OnUsbRatePicked(int hz)
        {
            if (_snap != null && _snap.IsWired && hz > 1000) { SetStatus(L("⚠ V3 Pro 有线最高 1000 Hz，2K–8K 请用无线接收器。", "⚠ Wired maxes at 1000 Hz."), UiTheme.Warn); return; }
            _selectedRate = hz; HighlightRateAndScanButtons(); UpdateHeroKpi();
            if (_selectedRate != _snap.PollingRateHz) { MarkDirty(true); SetStatus(string.Format(L("已选 {0} Hz，点右下角「应用」或 Ctrl+S 生效。", "Selected {0} Hz — click Apply."), hz), UiTheme.Warn); }
        }

        void OnScanButtonClicked(int btnIdx)
        {
            int newMode = _fpsModes[btnIdx];
            bool wasFsOn = (_tglFrameSync != null && _tglFrameSync.Checked);
            _selectedFpsMode = newMode;
            HighlightRateAndScanButtons();
            SyncFrameSyncGuardUi();
            UpdateHeroKpi();
            MarkDirty(true);
            if (wasFsOn && newMode != 2)
            {
                SetStatus(string.Format(L("已切至 {0} 异步模式（硬件帧同步已自动关闭并灰掉），点右下角「保存修改」生效。", "Switched to {0} Async (HW Frame Sync auto-disabled) — click Save."), ViperTransport.FpsModeLabel(newMode, _zh)), UiTheme.Warn);
            }
            else
            {
                SetStatus(string.Format(L("已选传感器刷新率：{0}，点右下角「保存修改」单包写入 Flash 永久生效。", "Selected {0} — click Save to persist to Flash."), ViperTransport.FpsModeLabel(newMode, _zh)), UiTheme.Warn);
            }
        }

        // === 连接、热插拔与懒加载（全部纯后台异步！） ===
        static string BuildDevSignature(List<DeviceEntry> devs)
        {
            if (devs == null || devs.Count == 0) return "";
            var sb = new StringBuilder();
            for (int i = 0; i < devs.Count; i++) sb.Append(devs[i].Pid.ToString("X4")).Append('|').Append(devs[i].Path).Append(';');
            return sb.ToString();
        }

        void HandleUsbHotplugAsync()
        {
            if (_previewMode || IsDisposed || _ioBusy) return;
            bool zh = _zh;
            RunBgIo(null, () => ViperTransport.Discover(zh), (res) => {
                var devs = res as List<DeviceEntry> ?? new List<DeviceEntry>();
                string sig = BuildDevSignature(devs);
                if (sig != _lastDevSignature || !_snap.Connected) ApplyDiscoveredDevices(devs);
            });
        }

        void RefreshDevicesAsync(bool autoSelect)
        {
            _wakeRetryTimer.Stop();
            bool zh = _zh;
            RunBgIo(L("正在后台扫描 Viper V3 Pro 有线/无线接口...", "Scanning Viper V3 Pro interfaces..."), () => ViperTransport.Discover(zh), (res) => {
                ApplyDiscoveredDevices(res as List<DeviceEntry> ?? new List<DeviceEntry>());
            });
        }

        void ApplyDiscoveredDevices(List<DeviceEntry> devs)
        {
            _loadingUi = true;
            _cmbDevices.Items.Clear();
            _lastDevSignature = BuildDevSignature(devs);
            foreach (var d in devs) _cmbDevices.Items.Add(d);
            if (devs.Count > 0) _cmbDevices.SelectedIndex = 0;
            _loadingUi = false;

            if (devs.Count == 0)
            {
                _transport.Close(); _snap = new DeviceSnapshot();
                BindSnapshotToUi(); UpdateBadges();
                SetStatus(L("未检测到 Viper V3 Pro 有线或无线接收器，插上后将自动识别。", "No Viper V3 Pro detected."), UiTheme.Warn);
                return;
            }
            ConnectSelectedDeviceAsync();
        }

        void ConnectSelectedDeviceAsync()
        {
            var dev = _cmbDevices.SelectedItem as DeviceEntry;
            if (dev == null) return;
            RunBgIo(L("正在极速读取 Viper V3 Pro 状态...", "Reading Viper V3 Pro fast snapshot..."), () => {
                if (!_transport.Open(dev)) return null;
                return _transport.ReadFastSnapshot(false, false);
            }, (res) => {
                var sn = res as DeviceSnapshot;
                if (sn == null) { SetStatus(L("无法打开设备 HID 接口", "Failed opening HID"), UiTheme.Err); return; }
                _snap = sn;
                BindSnapshotToUi(); UpdateBadges(); CheckFirmwareUpdates(true);
                if (_snap.Connected)
                {
                    _wakeRetryTimer.Stop();
                    SetStatus(string.Format(L("✓ 已连接 Viper V3 Pro ({0}) · FW v{1} · {2}", "✓ Connected ({0}) · FW v{1} · {2}"),
                        ViperTransport.PidFriendlyName(_snap.Pid, _zh), _snap.FirmwareVersion,
                        _snap.HookActive ? L("OpenV3 Flash 持久化已就绪", "OpenV3 Flash Ready") : L("原厂固件", "Stock FW")), UiTheme.Accent);
                }
                else if (_snap.ReceiverOnlyOnline)
                {
                    _wakeRetryTimer.Start();
                    SetStatus(L("⚡ 无线接收器已在线，请轻动一下鼠标自动秒连！", "⚡ Dongle online — move mouse to auto-connect!"), UiTheme.Warn);
                }
                else
                {
                    _wakeRetryTimer.Start();
                    SetStatus(L("等待鼠标唤醒中...", "Waiting for mouse wake..."), UiTheme.Warn);
                }
            });
        }

        void ReadSnapshotAndBindAsync()
        {
            if (_previewMode || !_transport.IsOpen) return;
            RunBgIo(L("正在刷新状态...", "Refreshing..."), () => _transport.ReadFastSnapshot(_currentTab == 2, _currentTab == 3 || _currentTab == 4), (res) => {
                var sn = res as DeviceSnapshot;
                if (sn == null) return;
                _snap = sn; BindSnapshotToUi(); UpdateBadges();
            });
        }

        void ReadSnapshotAndBind() { ReadSnapshotAndBindAsync(); } // 供内部旧调用点兼容转发
        void ConnectSelectedDevice() { ConnectSelectedDeviceAsync(); } // 供 KeysAndTools 兼容转发

        void EnsureLazyPageLoaded(int tabIdx)
        {
            if (_previewMode || !_snap.Connected || _ioBusy) return;
            if (tabIdx == 2 && !_snap.CustomCurveValid)
            {
                RunBgIo(L("按需加载 250 点自定义曲线...", "Loading 250-point curve..."), () => _transport.LoadCurveIntoSnapshot(_snap), (ok) => {
                    BindSnapshotToUi();
                    SetStatus(L("✓ 已加载动态灵敏度曲线", "✓ Curve loaded"), UiTheme.Accent);
                });
            }
            else if ((tabIdx == 3 || tabIdx == 4) && !_snap.ButtonsValid)
            {
                RunBgIo(L("按需加载板载 8 键映射...", "Loading onboard button map..."), () => _transport.LoadButtonsIntoSnapshot(_snap), (ok) => {
                    BindSnapshotToUi();
                    SetStatus(L("✓ 已加载板载按键配置", "✓ Buttons loaded"), UiTheme.Accent);
                });
            }
        }

        void LoadPreviewData()
        {
            _snap = new DeviceSnapshot
            {
                Connected = true, Pid = 0x00C1, FirmwareVersion = "1.19.00", DongleVersion = "1.14.00", HookActive = true,
                BatteryPercent = 92, Charging = 0, PollingRateHz = 8000, ActiveStage = 2,
                LodAsymmetric = true, LodLift = 11, LodLand = 3, SleepSeconds = 300, LowBatteryPercent = 15,
                HasDongleLed = true, DongleLedMode = 1, CustomCurveValid = true, ButtonsValid = true
            };
            _snap.Stages.Add(new DpiStage { Index = 1, X = 800, Y = 800 });
            _snap.Stages.Add(new DpiStage { Index = 2, X = 1600, Y = 1600 });
            for (int i = 0; i < 250; i++) _snap.CustomCurve[i] = 1.0f;
            _snap.ButtonIds = new byte[] { 1, 2, 3, 4, 5, 96, 9, 10 };
            for (int i = 0; i < 8; i++) { _snap.ButtonRecords[0, i] = ViperTransport.GetDefaultButtonRecord(_snap.ButtonIds[i]); _snap.ButtonRecords[1, i] = ViperTransport.GetDefaultButtonRecord(_snap.ButtonIds[i]); }
            _snap.Sensor = new SensorTelemetry
            {
                Valid = true, LiveSpiRead = true, ProtoVer = 3, CurMode = 11, ProductId = 0x59, Squal = 158, Shutter = 163,
                Reg6_53 = 0x01, Reg6_62 = 0x01, Reg7_42 = 0x14, Reg6_6B = 0x00, Reg0C_4D = 0x02, Reg18_54 = 0x02, Reg0D_48 = 0xFC, Reg0D_4F = 0x00, Reg5_44 = 0x45, Reg0_40 = 0x83,
                FpsMode = 2, MotionSync = 0, CpiDownshift = 1, LandingLevel = 0, DeadzoneRaw = 0, HighDpiPreset = 0, DisableRest = 1,
                Persist = new OpenV3PersistConfig { Valid = true, EnableMask = 0xFF, Flags = 0x0E, FpsMode = 2, Deadzone = 0, LandingVal = 0x02, HighDpiVal = 0x00 },
                FrameSync = new FrameSyncTelemetry { Valid = true, Enabled = true, Active = true, Locked = true, PNom = 0x14, CurP = 0x14, FtUs = 62, LastErrUs = 1, AdjCnt = 9, EdgeCnt = 600 }
            };
            _cmbDevices.Items.Clear(); _cmbDevices.Items.Add(L("Viper V3 Pro · 无线 8K (00C1) · 预览", "Viper V3 Pro · 8K Wireless · Preview"));
            _cmbDevices.SelectedIndex = 0;
            BindSnapshotToUi(); UpdateBadges(); CheckFirmwareUpdates(true);
            SetStatus(L("离线预览模式：OpenV3 v1.20.00 硬件帧同步 + Flash 持久化界面。", "Preview mode: OpenV3 v1.20.00 Frame Sync."), UiTheme.Accent);
        }

        void UpdateBadges()
        {
            bool hasDongle = !string.IsNullOrEmpty(_snap.DongleVersion) && _snap.DongleVersion != "-";
            bool hasFw = !string.IsNullOrEmpty(_snap.FirmwareVersion) && _snap.FirmwareVersion != "-";
            _lblFwBadge.Text = hasFw ? string.Format(L("固件 v{0}", "FW v{0}"), _snap.FirmwareVersion) : L("固件 -", "FW -");
            if (_snap.HookActive)
            {
                _lblHookBadge.Text = _snap.Sensor.FrameSyncSupported
                    ? L("OpenV3 硬件帧同步 + Flash 就绪", "OpenV3 SYNC + FLASH")
                    : (_snap.Sensor.FlashPersistSupported ? L("OpenV3 Flash 持久化就绪", "OpenV3 FLASH READY") : L("OpenV3 探针就绪", "OpenV3 PROBE"));
                _lblHookBadge.BackColor = UiTheme.AccentSoft; _lblHookBadge.ForeColor = UiTheme.Accent;
            }
            else if (_snap.ReceiverOnlyOnline) { _lblHookBadge.Text = L("接收器在线 · 晃动唤醒", "Dongle Online · Wake"); _lblHookBadge.BackColor = UiTheme.WarnSoft; _lblHookBadge.ForeColor = UiTheme.Warn; }
            else { _lblHookBadge.Text = _snap.Connected ? L("原厂固件", "Stock FW") : L("未连接", "Offline"); _lblHookBadge.BackColor = UiTheme.Card2; _lblHookBadge.ForeColor = UiTheme.Muted; }
            _lblBatBadge.Text = _snap.BatteryPercent >= 0 ? (_snap.Charging == 1 ? string.Format(L("电量 {0}% 充电中", "BAT {0}% CHG"), _snap.BatteryPercent) : string.Format(L("电量 {0}%", "BAT {0}%"), _snap.BatteryPercent)) : L("电量 -", "BAT -");
            SizeBadge(_lblFwBadge); SizeBadge(_lblBatBadge); SizeBadge(_lblHookBadge);
            RelayoutHeroBar();
            if (_lblFwCurBig != null)
            {
                _lblFwCurBig.Text = _snap.Connected ? string.Format(L("鼠标当前版本：v{0}", "Mouse FW: v{0}"), _snap.FirmwareVersion) : L("鼠标当前版本：未连接 / 待唤醒", "Mouse FW: Offline");
                _lblFwDongle.Text = hasDongle ? (L("接收器固件：v", "Dongle FW: v") + _snap.DongleVersion) : L("接收器固件：USB 有线", "Dongle FW: Wired");
                _lblFwConnHint.Text = _snap.Connected ? string.Format(L("通道：{0}  |  轮询率：{1} Hz", "Link: {0} | Poll: {1} Hz"), ViperTransport.PidFriendlyName(_snap.Pid, _zh), _snap.PollingRateHz) : L("请连接 Viper V3 Pro 后点「刷新」。", "Connect Viper V3 Pro.");
            }
            UpdateHeroKpi();
        }

        // ★ 拖滑轨零重排：只更新文字，绝不调用 RelayoutHeroBar()！
        void UpdateHeroKpi()
        {
            if (_lblHeroKpi == null) return;
            int activeIdx = 0; for (int i = 0; i < _stageCount && i < 5; i++) if (_dpiRadios[i] != null && _dpiRadios[i].Checked) { activeIdx = i; break; }
            int curDpi = (_dpiX[activeIdx] != null) ? (int)_dpiX[activeIdx].Value : 1600;
            string sensTxt = (_snap.Sensor != null && _snap.Sensor.Valid) ? _snap.Sensor.ModeSummary(_zh) : L("未连接", "Offline");
            int lift = _sldLodLift != null ? _sldLodLift.Value : _snap.LodLift, land = _sldLodLand != null ? _sldLodLand.Value : _snap.LodLand;
            _lblHeroKpi.Text = string.Format(L("DPI: {0} · 回报率: {1} Hz · 传感: {2} · LOD: {3}/{4}", "DPI: {0} · Poll: {1} Hz · {2} · LOD: {3}/{4}"), curDpi, _selectedRate, sensTxt, lift, land);
        }

        void BindSnapshotToUi()
        {
            _loadingUi = true;
            try
            {
                _selectedRate = _snap.PollingRateHz > 0 ? _snap.PollingRateHz : 1000;
                var t = _snap.Sensor;
                var pc = t.Persist ?? new OpenV3PersistConfig();
                bool hookOn = _snap.Connected && _snap.HookActive && t.Valid;

                _selectedFpsMode = (hookOn && pc.Valid && (pc.EnableMask & OpenV3PersistConfig.MASK_FPS) != 0) ? pc.FpsMode : (hookOn ? t.FpsMode : 0);
                // 若 Flash 里已开启帧同步，UI 刷新率锁定回 16K 保持表里一致
                if (hookOn && pc.Valid && pc.FrameSyncOn && !_snap.IsWired) _selectedFpsMode = 2;
                HighlightRateAndScanButtons();

                if (_tglFrameSync != null)
                {
                    _tglFrameSync.SetCheckedSilent(hookOn && t.FrameSyncSupported && !_snap.IsWired && _selectedFpsMode == 2 && pc.Valid && pc.FrameSyncOn);
                }
                if (_btnFlashClearQuick != null) _btnFlashClearQuick.Enabled = hookOn && t.FlashPersistSupported;
                if (_btnFlashRefreshQuick != null) _btnFlashRefreshQuick.Enabled = hookOn;

                // 4 套一键预设按钮与激活态判断（与 V4P 风格统一：纯死区+落地平滑）
                int activePreset = -1;
                if (hookOn)
                {
                    if (!pc.Valid || pc.EnableMask == 0) activePreset = 0;
                    else if (pc.Deadzone == 32 && pc.LandingVal == 2) activePreset = 1;
                    else if (pc.Deadzone == 0 && pc.LandingVal == 2) activePreset = 2;
                    else if (pc.Deadzone == 0 && pc.LandingVal == 0) activePreset = 3;
                }
                for (int i = 0; i < 4; i++)
                {
                    if (_presetBtns[i] == null) continue;
                    _presetBtns[i].Enabled = hookOn && t.FlashPersistSupported;
                    _presetBtns[i].IsActive = (i == activePreset);
                    _presetBtns[i].Invalidate();
                }

                // 传感页 3 条丝滑滑轨（死区 0..63 + 落地平滑 0..32 与 V4P 完全一致！）+ 3 个大白话开关
                if (_sldDeadzone != null) { _sldDeadzone.Enabled = hookOn; _sldDeadzone.SetValueImmediate(Math.Max(0, Math.Min(63, t.DeadzoneRaw))); _lblDzVal.Text = DescribeDeadzone(_sldDeadzone.Value, _zh); }
                if (_sldLanding != null) { _sldLanding.Enabled = hookOn; _sldLanding.SetValueImmediate(Math.Max(0, Math.Min(32, t.LandingRaw))); _lblLandVal.Text = DescribeLanding(_sldLanding.Value, _zh); }
                if (_sldHighDpi != null) { _sldHighDpi.Enabled = hookOn; _sldHighDpi.SetValueImmediate(Math.Max(0, Math.Min(3, t.HighDpiPreset))); _lblHighDpiVal.Text = DescribeHighDpi(_sldHighDpi.Value, _zh); }
                if (_chkMotionSync != null) { _chkMotionSync.Enabled = hookOn; _chkMotionSync.Checked = (t.MotionSync == 1); }
                if (_chkDownshift != null) { _chkDownshift.Enabled = hookOn; _chkDownshift.Checked = (t.CpiDownshift == 1); }
                if (_chkDisableRest != null) { _chkDisableRest.Enabled = hookOn; _chkDisableRest.Checked = (t.DisableRest == 1); }
                SyncFrameSyncGuardUi();
                if (_btnRestoreSensor != null) _btnRestoreSensor.Enabled = hookOn;
                if (_btnDbgRead != null) _btnDbgRead.Enabled = hookOn;
                if (_chkDbgUnlockWrite != null) _chkDbgUnlockWrite.Enabled = hookOn;
                if (_btnDbgWrite != null) _btnDbgWrite.Enabled = hookOn && _chkDbgUnlockWrite.Checked;

                if (_lblHookNotice != null)
                {
                    if (hookOn) { _lblHookNotice.Text = t.FrameSyncSupported ? L("✓ OpenV3 v1.20.00 已就绪：非阻塞硬件帧同步 + 全部滑轨单包落盘 Flash 0x098000", "✓ OpenV3 v1.20.00 ready: HW Frame Sync + Flash 0x098000 active") : (t.FlashPersistSupported ? L("✓ OpenV3 v1.19.x 已就绪（刷 v1.20.00 解锁硬件帧同步）", "✓ OpenV3 v1.19.x ready (flash v1.20.00 for Frame Sync)") : L("✓ OpenV3 探针已就绪", "✓ OpenV3 Probe ready")); _lblHookNotice.ForeColor = UiTheme.Accent; }
                    else { _lblHookNotice.Text = _snap.ReceiverOnlyOnline ? L("⚡ 无线接收器已在线，轻动一下鼠标即秒连！", "⚡ Move mouse to wake!") : L("未检测到已刷 OpenV3 固件的在线鼠标，滑轨暂时锁定", "Offline or stock FW — sliders locked"); _lblHookNotice.ForeColor = UiTheme.Warn; }
                }
                if (_lblSensorRegs != null) _lblSensorRegs.Text = hookOn ? t.FormatRawRegs() : "-";
                UpdateSideBySideRegUi();

                // DPI / LOD / Power / Curve / Buttons
                _stageCount = Math.Max(1, Math.Min(5, _snap.Stages.Count));
                bool split = false, anyFine = false;
                for (int i = 0; i < _snap.Stages.Count && i < 5; i++)
                {
                    _dpiX[i].Value = Math.Max(ViperTransport.DPI_MIN, Math.Min(ViperTransport.DPI_MAX, _snap.Stages[i].X));
                    _dpiY[i].Value = Math.Max(ViperTransport.DPI_MIN, Math.Min(ViperTransport.DPI_MAX, _snap.Stages[i].Y));
                    if (_snap.Stages[i].X != _snap.Stages[i].Y) split = true;
                    if ((_snap.Stages[i].X % 50) != 0 || (_snap.Stages[i].Y % 50) != 0) anyFine = true;
                    _dpiRadios[i].Checked = (_snap.ActiveStage == i + 1);
                }
                _chkSplitXY.Checked = split; if (_chkDpiStep1 != null && anyFine) _chkDpiStep1.Checked = true;
                UpdateDpiRowsVisible(); UpdateDpiSplitUi();
                _radLodAsym.Checked = _snap.LodAsymmetric; _radLodSym.Checked = !_snap.LodAsymmetric;
                _cmbLodPreset.SelectedIndex = Math.Max(0, Math.Min(2, _snap.LodPreset));
                _sldLodLift.SetValueImmediate(Math.Max(2, Math.Min(26, _snap.LodLift)));
                _sldLodLand.SetValueImmediate(Math.Max(1, Math.Min(_sldLodLift.Value - 1, _snap.LodLand)));
                _lblLodLiftVal.Text = string.Format(L("{0} 级 (≈{1:0.0}mm)", "Lv.{0} (~{1:0.0}mm)"), _sldLodLift.Value, 0.8 + (_sldLodLift.Value - 1) * 0.088);
                _lblLodLandVal.Text = string.Format(L("{0} 级 (≈{1:0.0}mm)", "Lv.{0} (~{1:0.0}mm)"), _sldLodLand.Value, 0.8 + (_sldLodLand.Value - 1) * 0.088);
                _numSleep.Value = Math.Max(0, Math.Min(65535, _snap.SleepSeconds));
                _numLowBat.Value = Math.Max(5, Math.Min(100, _snap.LowBatteryPercent));
                if (_cmbDongleLed != null) { _cmbDongleLed.Enabled = _snap.HasDongleLed; _cmbDongleLed.SelectedIndex = _snap.HasDongleLed ? Math.Max(0, Math.Min(3, (int)_snap.DongleLedMode)) : 1; }
                _sldAngle.SetValueImmediate(Math.Max(-44, Math.Min(44, _snap.RotationAngle))); _lblAngleVal.Text = (_sldAngle.Value > 0 ? "+" : "") + _sldAngle.Value + "°";
                _chkDynEn.Checked = _snap.DynEnabled; _cmbDynMode.SelectedIndex = Math.Max(0, Math.Min(3, _snap.DynMode)); _numDynThresh.Value = Math.Max(0, Math.Min(250, _snap.DynThreshold));
                _curveCanvas.LoadFrom250(_snap.CustomCurve); _curveCanvas.Interactive = (_cmbDynMode.SelectedIndex == 3);
                _lvButtons.Items.Clear();
                if (_snap.ButtonsValid)
                {
                    string[] names = _zh ? new[] { "左键", "右键", "中键", "后退侧键", "前进侧键", "DPI 键", "滚轮上", "滚轮下" } : new[] { "Left", "Right", "Middle", "Back", "Forward", "DPI", "Scroll Up", "Scroll Down" };
                    for (int i = 0; i < 8; i++) { var it = new ListViewItem(_snap.ButtonIds[i].ToString()); it.SubItems.Add(i < names.Length ? names[i] : "Btn"); it.SubItems.Add(BitConverter.ToString(_snap.ButtonRecords[0, i])); it.SubItems.Add(BitConverter.ToString(_snap.ButtonRecords[1, i])); _lvButtons.Items.Add(it); }
                }
            }
            finally { _loadingUi = false; }
            BindButtonsToUi(); UpdateHeroKpi();
        }

        // ★ 去掉无条件 DoResponsiveRelayout()，零卡顿！
        void UpdateSideBySideRegUi()
        {
            if (_lblLiveRegsCol == null || _lblPersistRegsCol == null) return;
            var t = _snap.Sensor;
            if (!_snap.Connected || !_snap.HookActive || !t.Valid)
            {
                _lblLiveRegsCol.Text = L("[传感器实时状态]\r\n等待连接鼠标读取", "[Sensor Live]\r\nWaiting for mouse");
                _lblPersistRegsCol.Text = L("[Flash 0x098000 持久槽]\r\n等待连接鼠标读取", "[Flash 0x098000 Slot]\r\nWaiting for mouse");
                _lblLiveRegsCol.ForeColor = _lblPersistRegsCol.ForeColor = UiTheme.Muted;
                return;
            }
            _lblLiveRegsCol.Text = string.Format(
                L("[实时寄存器 · PID 0x{0:X2} · Mode {1}]\r\n刷新率={2} (07:42={3:X2})  死区={4}  平滑={5} (0x{5:X2})\r\n高DPI=0x{6:X2}  MSync={7}  关降档={8}  SQUAL={9}",
                  "[Live Regs · PID 0x{0:X2} · Mode {1}]\r\nFPS={2} (07:42={3:X2})  DZ={4}  Smooth={5} (0x{5:X2})\r\nHDPI=0x{6:X2}  MSync={7}  NoDS={8}  SQUAL={9}"),
                t.ProductId, t.CurMode, ViperTransport.FpsModeLabel(t.FpsMode, _zh), t.Reg7_42, t.DeadzoneRaw, t.Reg0C_4D,
                t.Reg0D_4F, t.MotionSync == 1 ? "ON" : "OFF", t.CpiDownshift == 1 ? "ON" : "OFF", t.Squal);
            _lblLiveRegsCol.ForeColor = UiTheme.Accent;
            _lblPersistRegsCol.Text = (t.Persist ?? new OpenV3PersistConfig()).FormatSummary(_zh);
            _lblPersistRegsCol.ForeColor = (t.Persist != null && t.Persist.Valid) ? UiTheme.Cyan : UiTheme.Muted;
        }

        void RunSideBySideRegReadback()
        {
            if (_previewMode) { UpdateSideBySideRegUi(); return; }
            if (!_snap.Connected) { RefreshDevicesAsync(true); return; }
            if (!_snap.HookActive) return;
            RunBgIo(L("单包极速读回 16 个传感器寄存器与 Flash 槽...", "Reading 16 live regs & Flash slot..."), () => _transport.RefreshSensorOnly(_snap), (res) => {
                bool ok = (res is bool) && (bool)res;
                BindSnapshotToUi();
                SetStatus(ok ? L("✓ 单包读回成功（实时寄存器与 Flash 0x098000 已同步）！", "✓ Live registers & Flash slot refreshed!") : L("⚠ 读回失败，请轻动鼠标后重试", "⚠ Readback failed"), ok ? UiTheme.Accent : UiTheme.Warn);
            });
        }

        /// <summary>
        /// V3 Pro 全链路防呆联动（单一事实来源）：
        /// 1. 仅「无线 + 16K + OpenV3 v1.20.00+」允许开启硬件帧同步；有线 / 20K / 13K / 原厂动态全部直接灰掉并强制关闭；
        /// 2. 硬件帧同步开启期间，传感页 MotionSync 自动关并灰掉、禁止休眠 自动开并灰掉，彻底杜绝界面与底层状态打架。
        /// </summary>
        void SyncFrameSyncGuardUi()
        {
            var t = _snap != null ? _snap.Sensor : null;
            bool hookOn = _previewMode || (_snap != null && _snap.Connected && _snap.HookActive && t != null && t.Valid);
            bool fwCap = _previewMode || (t != null && t.FrameSyncSupported);
            bool wired = (_snap != null && _snap.IsWired);
            bool is16k = (_selectedFpsMode == 2);

            bool allowFs = hookOn && fwCap && !wired && is16k;
            if (_tglFrameSync != null)
            {
                if (!allowFs && _tglFrameSync.Checked) _tglFrameSync.SetCheckedSilent(false);
                _tglFrameSync.Enabled = allowFs;
            }
            bool fsOn = (_tglFrameSync != null && _tglFrameSync.Checked && allowFs);

            bool prevLoad = _loadingUi;
            _loadingUi = true;
            try
            {
                if (_chkMotionSync != null)
                {
                    if (fsOn)
                    {
                        _chkMotionSync.Checked = false;
                        _chkMotionSync.Enabled = false;
                        _chkMotionSync.Text = L("动作同步 Motion Sync（已由硬件帧同步接管，自动关闭防冲突）", "Motion Sync (Locked OFF by HW Frame Sync)");
                    }
                    else
                    {
                        _chkMotionSync.Enabled = hookOn;
                        _chkMotionSync.Text = L("动作同步 Motion Sync（平滑轨迹 · 略增半帧延迟，原厂默认开）", "Motion Sync (Smoother · slight latency, stock ON)");
                    }
                }
                if (_chkDisableRest != null)
                {
                    if (fsOn)
                    {
                        _chkDisableRest.Checked = true;
                        _chkDisableRest.Enabled = false;
                        _chkDisableRest.Text = L("禁止传感器休眠（已由硬件帧同步接管，保持唤醒）", "Disable Sensor Rest (Locked ON by HW Frame Sync)");
                    }
                    else
                    {
                        _chkDisableRest.Enabled = hookOn;
                        _chkDisableRest.Text = L("禁止传感器休眠（零唤醒延迟 · 推荐）", "Disable Sensor Rest (Zero wake lag)");
                    }
                }
            }
            finally { _loadingUi = prevLoad; }
            UpdateFrameSyncSummaryUi();
        }

        void UpdateFrameSyncSummaryUi()
        {
            if (_lblFlashStateBig == null) return;
            var t = _snap.Sensor;
            var pc = (t != null && t.Persist != null) ? t.Persist : new OpenV3PersistConfig();
            bool hookOn = _previewMode || (_snap.Connected && _snap.HookActive && t != null && t.Valid);
            if (!hookOn)
            {
                _lblFlashStateBig.Text = _snap.Connected
                    ? L("当前为原厂固件（前往「固件」页刷入 OpenV3 v1.20.00 解锁硬件帧同步）", "Stock FW — flash OpenV3 v1.20.00 in FW tab")
                    : L("等待连接 Viper V3 Pro...", "Waiting for mouse...");
                _lblFlashStateBig.ForeColor = UiTheme.Warn;
                return;
            }
            if (!_previewMode && t.HwVerified == 2)
            {
                _lblFlashStateBig.Text = string.Format(L("⛔ 固件硬件白名单拦截：传感器芯片 ID=0x{0:X2} 非原厂标准 (0x59)，已自动熔断保护", "⛔ HW Whitelist Fuse: Sensor ID 0x{0:X2} != 0x59 (Protection active)"), t.PingSensorPid);
                _lblFlashStateBig.ForeColor = UiTheme.Err;
                return;
            }
            if (!_previewMode && !t.FrameSyncSupported)
            {
                _lblFlashStateBig.Text = L("当前为 v1.19.x 固件（仅 Flash 持久化，刷入 v1.20.00 解锁硬件帧同步）", "v1.19.x FW — flash v1.20.00 to unlock Hardware Frame Sync");
                _lblFlashStateBig.ForeColor = UiTheme.Warn;
                return;
            }
            if (_snap.IsWired)
            {
                _lblFlashStateBig.Text = L("○ USB 有线模式不支持硬件帧同步（已灰掉），请拔线切 8K 无线接收器后开启", "○ USB Wired does not support HW Frame Sync (disabled) — switch to 8K wireless");
                _lblFlashStateBig.ForeColor = UiTheme.Muted;
                return;
            }
            if (_selectedFpsMode != 2)
            {
                string curLbl = ViperTransport.FpsModeLabel(_selectedFpsMode, _zh);
                _lblFlashStateBig.Text = string.Format(
                    L("○ 当前为「{0}」异步模式，不支持整倍锁相（已灰掉）· 点上方「16K」即可开启硬件帧同步",
                      "○ {0} is Async-only (disabled) — select 16K above to enable HW Frame Sync"), curLbl);
                _lblFlashStateBig.ForeColor = UiTheme.Muted;
                return;
            }
            bool wantSync = (_tglFrameSync != null && _tglFrameSync.Checked);
            var fs = t.FrameSync;
            if (wantSync)
            {
                if (fs != null && fs.Valid && fs.Active)
                {
                    _lblFlashStateBig.Text = string.Format(
                        L("✓ 硬件帧同步运行中 · {0} · 07:42=0x{1:X2} · 误差 {2:+0;-0;0}µs · 调节 {3} 次",
                          "✓ HW Frame Sync Active · {0} · 07:42=0x{1:X2} · Err {2:+0;-0;0}µs · Adj {3}"),
                        fs.Locked ? L("已锁相", "LOCKED") : L("跟踪中(移动鼠标即锁)", "TRACKING"), fs.CurP, fs.LastErrUs, fs.AdjCnt);
                    _lblFlashStateBig.ForeColor = UiTheme.Accent;
                }
                else
                {
                    _lblFlashStateBig.Text = L("✓ 硬件帧同步已开启（支持 1K/2K/4K/8K + 16K 全档整倍闭环锁相 · Flash 永久保存）", "✓ HW Frame Sync ON (1K/2K/4K/8K + 16K lock · saved to Flash)");
                    _lblFlashStateBig.ForeColor = UiTheme.Accent;
                }
            }
            else if (pc.Valid && pc.EnableMask != 0)
            {
                _lblFlashStateBig.Text = string.Format(L("○ 硬件帧同步已关闭（16K 自由异步）· Flash 已保存生效 · Mode {0}", "○ HW Frame Sync OFF (16K Async) · Flash Active · Mode {0}"), t.CurMode);
                _lblFlashStateBig.ForeColor = UiTheme.Cyan;
            }
            else
            {
                _lblFlashStateBig.Text = string.Format(L("○ 纯原厂动态态（Flash 为空）· 芯片 0x{0:X2} · Mode {1}", "○ Stock Dynamic (Flash Empty) · PID 0x{0:X2} · Mode {1}"), t.ProductId, t.CurMode);
                _lblFlashStateBig.ForeColor = UiTheme.Muted;
            }
        }

        OpenV3PersistConfig BuildPersistConfigFromUi()
        {
            var cfg = new OpenV3PersistConfig
            {
                Valid = true,
                EnableMask = OpenV3PersistConfig.MASK_DEADZONE | OpenV3PersistConfig.MASK_LANDING |
                             OpenV3PersistConfig.MASK_HIGHDPI | OpenV3PersistConfig.MASK_MOTIONSYNC |
                             OpenV3PersistConfig.MASK_DOWNSHIFT | OpenV3PersistConfig.MASK_NO_REST,
                FpsMode = (byte)_selectedFpsMode,
                Deadzone = (byte)Math.Max(0, Math.Min(63, _sldDeadzone.Value)),
                LandingVal = (byte)Math.Max(0, Math.Min(32, _sldLanding.Value)),
                HighDpiVal = ViperTransport.HighDpiSliderValues[Math.Max(0, Math.Min(3, _sldHighDpi.Value))],
                MotionSyncOn = _chkMotionSync.Checked,
                DownshiftDisabled = _chkDownshift.Checked,
                RestDisabled = _chkDisableRest.Checked
            };
            if (_selectedFpsMode != 0) cfg.EnableMask |= OpenV3PersistConfig.MASK_FPS;
            if (_tglFrameSync != null && _tglFrameSync.Checked) cfg.FrameSyncOn = true;
            return cfg;
        }

        void ApplyQuickPresetClick(int presetIdx)
        {
            string[] names = { L("① V3P 原厂均衡 (清槽)", "① V3P Stock Balanced"), L("② V3P 经典跟手", "② V3P Crisp Aim"), L("③ 零死区微平滑", "③ Zero-DZ Crisp"), L("④ 零阻尼极限裸感", "④ Zero-Damp Raw") };
            if (_previewMode) { SetStatus("✓ [预览] 已切换至 " + names[presetIdx], UiTheme.Accent); return; }
            if (!_snap.Connected || !_snap.HookActive || !_snap.Sensor.FlashPersistSupported) { SetStatus(L("请先连接已刷 OpenV3 v1.19.02 的 V3 Pro。", "Requires OpenV3 v1.19.02."), UiTheme.Warn); return; }

            // ★ 像 V4P 一样仅组合死区与落地平滑：保留当前刷新率与帧同步状态，并保持实测零撕裂的安全基线 (高DPI=0x80, 关降档=OFF)！
            byte keepFps = (byte)_selectedFpsMode;
            byte baseMask = (byte)(OpenV3PersistConfig.MASK_DEADZONE | OpenV3PersistConfig.MASK_LANDING |
                                   OpenV3PersistConfig.MASK_HIGHDPI | OpenV3PersistConfig.MASK_MOTIONSYNC |
                                   OpenV3PersistConfig.MASK_DOWNSHIFT | OpenV3PersistConfig.MASK_NO_REST);
            if (keepFps != 0) baseMask |= OpenV3PersistConfig.MASK_FPS;
            bool keepFs = _snap.Sensor.FrameSyncSupported && _tglFrameSync != null && _tglFrameSync.Checked;

            OpenV3PersistConfig cfg = null;
            if (presetIdx == 1)
                cfg = new OpenV3PersistConfig { Valid = true, EnableMask = baseMask, FpsMode = keepFps, Deadzone = 32, LandingVal = 2, HighDpiVal = 0x80, MotionSyncOn = false, DownshiftDisabled = false, RestDisabled = true, FrameSyncOn = keepFs };
            else if (presetIdx == 2)
                cfg = new OpenV3PersistConfig { Valid = true, EnableMask = baseMask, FpsMode = keepFps, Deadzone = 0, LandingVal = 2, HighDpiVal = 0x80, MotionSyncOn = false, DownshiftDisabled = false, RestDisabled = true, FrameSyncOn = keepFs };
            else if (presetIdx == 3)
                cfg = new OpenV3PersistConfig { Valid = true, EnableMask = baseMask, FpsMode = keepFps, Deadzone = 0, LandingVal = 0, HighDpiVal = 0x80, MotionSyncOn = false, DownshiftDisabled = false, RestDisabled = true, FrameSyncOn = keepFs };

            RunBgIo(L("单包写入 Flash 0x098000 并立即生效：", "Writing Flash 0x098000: ") + names[presetIdx] + "...", () => {
                bool ok = (presetIdx == 0) ? _transport.ClearPersistAndRestoreStock() : _transport.WritePersistConfig(cfg);
                if (ok) ViperTransport.SyncTelemetryFromPersist(_snap.Sensor, presetIdx == 0 ? new OpenV3PersistConfig() : cfg);
                return ok;
            }, (res) => {
                bool ok = (res is bool) && (bool)res;
                BindSnapshotToUi(); MarkDirty(false);
                SetStatus((ok ? "✓ 已永久保存至 Flash 并生效：" : "⚠ 写入失败，请轻动唤醒鼠标重试：") + names[presetIdx], ok ? UiTheme.Accent : UiTheme.Warn);
            });
        }

        void RestoreSensorBaseline()
        {
            if (_previewMode || !_snap.HookActive) return;
            RunBgIo(L("正在清空 Flash 0x098000 并恢复纯原厂基线...", "Clearing Flash & restoring stock..."), () => {
                bool ok = _transport.ClearPersistAndRestoreStock();
                if (ok) ViperTransport.SyncTelemetryFromPersist(_snap.Sensor, new OpenV3PersistConfig());
                return ok;
            }, (res) => {
                bool ok = (res is bool) && (bool)res;
                BindSnapshotToUi(); MarkDirty(false);
                SetStatus(ok ? L("✓ 已清空 Flash 持久槽并秒恢复纯原厂传感器参数！", "✓ Cleared Flash & restored stock!") : L("⚠ 清槽失败", "⚠ Clear failed"), ok ? UiTheme.Accent : UiTheme.Warn);
            });
        }

        void ApplyCurrentPage()
        {
            if (_previewMode) { SetStatus(L("离线预览模式下不会写入设备。", "Preview mode."), UiTheme.Warn); return; }
            if (!_snap.Connected) { SetStatus(L("设备未连接或正在休眠，请晃动鼠标后重试。", "Mouse offline/sleeping."), UiTheme.Err); return; }
            if (_currentTab == 3) { SaveSixButtonsToMouse(); return; }

            // 先在 UI 线程快照当前全部待写值
            var beforeSnap = _snap.Clone();
            int tab = _currentTab;
            int wantRate = _selectedRate;
            var wantStages = new List<DpiStage>(); int wantAct = 1;
            for (int i = 0; i < _stageCount; i++) { if (_dpiRadios[i].Checked) wantAct = i + 1; wantStages.Add(new DpiStage { Index = i + 1, X = (int)_dpiX[i].Value, Y = (int)_dpiY[i].Value, Extra = (i < _snap.Stages.Count) ? _snap.Stages[i].Extra : (ushort)0 }); }
            bool wantAsym = _radLodAsym.Checked; int wantLodPre = _cmbLodPreset.SelectedIndex, wantLift = _sldLodLift.Value, wantLand = _sldLodLand.Value;
            int wantSleep = (int)_numSleep.Value, wantLowBat = (int)_numLowBat.Value, wantLed = _cmbDongleLed.SelectedIndex;
            int wantAngle = _sldAngle.Value; bool wantDynEn = _chkDynEn.Checked; int wantDynMode = _cmbDynMode.SelectedIndex, wantDynTh = (int)_numDynThresh.Value;
            float[] wantCurve = (tab == 2 && wantDynMode == 3) ? _curveCanvas.ExportTo250() : null;
            OpenV3PersistConfig wantFlash = (_snap.HookActive && _snap.Sensor.FlashPersistSupported && (tab == 0 || tab == 1)) ? BuildPersistConfigFromUi() : null;

            RunBgIo(L("正在异步写入并校验...", "Applying & verifying..."), () => {
                var log = new List<string>(); bool allOk = true;
                if (tab == 0 || tab == 1)
                {
                    if (wantRate != _snap.PollingRateHz) { bool ok = _transport.SetPollingRate(wantRate); allOk &= ok; log.Add("回报率:" + (ok ? "OK" : "FAIL")); if (ok) _snap.PollingRateHz = wantRate; }
                    bool dpiDiff = (wantAct != _snap.ActiveStage) || (wantStages.Count != _snap.Stages.Count);
                    if (!dpiDiff) for (int i = 0; i < wantStages.Count; i++) if (wantStages[i].X != _snap.Stages[i].X || wantStages[i].Y != _snap.Stages[i].Y) { dpiDiff = true; break; }
                    if (dpiDiff) { bool dok = _transport.SetDpiStages(wantStages, wantAct); allOk &= dok; log.Add("DPI:" + (dok ? "OK" : "FAIL")); if (dok) { _snap.Stages = wantStages; _snap.ActiveStage = wantAct; } }
                    if ((wantAsym != _snap.LodAsymmetric) || (wantAsym ? (wantLift != _snap.LodLift || wantLand != _snap.LodLand) : (wantLodPre != _snap.LodPreset))) { bool lok = _transport.SetLod(wantAsym, wantLodPre, wantLift, wantLand); allOk &= lok; log.Add("LOD:" + (lok ? "OK" : "FAIL")); if (lok) { _snap.LodAsymmetric = wantAsym; _snap.LodPreset = wantLodPre; _snap.LodLift = wantLift; _snap.LodLand = wantLand; } }
                    if (wantSleep != _snap.SleepSeconds) { bool sok = _transport.SetSleepSeconds(wantSleep); allOk &= sok; log.Add("休眠:" + (sok ? "OK" : "FAIL")); if (sok) _snap.SleepSeconds = wantSleep; }
                    if (wantLowBat != _snap.LowBatteryPercent) { bool bok = _transport.SetLowBatteryPercent(wantLowBat); allOk &= bok; log.Add("低电:" + (bok ? "OK" : "FAIL")); if (bok) _snap.LowBatteryPercent = wantLowBat; }
                    if (_snap.HasDongleLed && wantLed >= 0 && wantLed != _snap.DongleLedMode) { bool ledOk = _transport.SetDongleLedMode((byte)wantLed); allOk &= ledOk; log.Add("LED:" + (ledOk ? "OK" : "FAIL")); if (ledOk) _snap.DongleLedMode = (byte)wantLed; }

                    if (wantFlash != null)
                    {
                        var curP = _snap.Sensor.Persist;
                        byte[] bNew = wantFlash.ToBytes16(), bOld = (curP != null && curP.Valid) ? curP.ToBytes16() : null;
                        bool fDiff = (bOld == null);
                        if (!fDiff) for (int i = 0; i < 16; i++) if (bNew[i] != bOld[i]) { fDiff = true; break; }
                        if (fDiff)
                        {
                            bool fok = _transport.WritePersistConfig(wantFlash);
                            allOk &= fok; log.Add("Flash持久槽:" + (fok ? "OK" : "FAIL"));
                            if (fok) ViperTransport.SyncTelemetryFromPersist(_snap.Sensor, wantFlash);
                        }
                    }
                }
                else if (tab == 2)
                {
                    if (wantAngle != _snap.RotationAngle) { bool ok = _transport.SetRotationAngle(wantAngle); allOk &= ok; log.Add("角度:" + (ok ? "OK" : "FAIL")); if (ok) _snap.RotationAngle = wantAngle; }
                    if (wantDynEn != _snap.DynEnabled || wantDynMode != _snap.DynMode || wantDynTh != _snap.DynThreshold) { bool ok = _transport.SetDynSensitivity(wantDynEn, wantDynMode, wantDynTh); allOk &= ok; log.Add("动态灵敏度:" + (ok ? "OK" : "FAIL")); if (ok) { _snap.DynEnabled = wantDynEn; _snap.DynMode = wantDynMode; _snap.DynThreshold = wantDynTh; } }
                    if (wantCurve != null) { bool ok = _transport.WriteCustomCurve(wantCurve); allOk &= ok; log.Add("曲线:" + (ok ? "OK" : "FAIL")); }
                }
                return new object[] { allOk, log };
            }, (res) => {
                var arr = res as object[];
                bool allOk = (bool)arr[0];
                var log = (List<string>)arr[1];
                BindSnapshotToUi(); MarkDirty(false);
                if (log.Count == 0) { SetStatus(L("没有待保存的修改。", "No changes."), UiTheme.Muted); return; }
                if (allOk) PushHistory(string.Join(" ", log), beforeSnap, _snap.Clone());
                SetStatus((allOk ? "✓ 已写入并读回校验：" : "⚠ 部分未通过：") + string.Join("  ", log), allOk ? UiTheme.Accent : UiTheme.Warn);
            });
        }

        void CheckFirmwareUpdates(bool silent)
        {
            try
            {
                _manifest = FirmwareManager.LoadManifest(_txtManifestUrl != null ? _txtManifestUrl.Text : "");
                _cmbReleases.Items.Clear(); foreach (var r in _manifest.Releases) _cmbReleases.Items.Add(r);
                if (_cmbReleases.Items.Count > 0) _cmbReleases.SelectedIndex = 0;
                FirmwareRelease found = null; foreach (var r in _manifest.Releases) if (r.FileExists) { found = r; break; }
                _lblFwCheckResult.Text = (found != null)
                    ? string.Format(L("✓ 已扫描到本地更新器（最新 v{0}）", "✓ Local updater found (v{0})"), found.Version)
                    : L("未在 patched_v3\\ 找到本地固件更新器。", "No local updater in patched_v3\\.");
                _lblFwCheckResult.ForeColor = (found != null) ? UiTheme.Accent : UiTheme.Warn;
                ShowSelectedReleaseDetails();
            }
            catch { }
        }
        void ShowSelectedReleaseDetails()
        {
            var rel = _cmbReleases.SelectedItem as FirmwareRelease;
            if (rel == null) return;
            var sb = new StringBuilder();
            sb.AppendLine("版本：" + rel.Title); sb.AppendLine("文件：" + rel.FileName);
            sb.AppendLine("------------------------------------------------------------");
            for (int i = 0; i < rel.Notes.Count; i++) sb.AppendLine("  " + (i + 1) + ". " + rel.Notes[i]);
            _txtChangelog.Text = sb.ToString();
            _lblFwSha.Text = rel.FileExists ? L("✓ 本地文件就绪", "✓ Local ready") : L("⚠ 本地未放置", "⚠ Missing");
            _lblFwSha.ForeColor = rel.FileExists ? UiTheme.Accent : UiTheme.Warn;
        }
        void RunHardwareWhitelistCheckInteractive()
        {
            if (_previewMode)
            {
                MessageBox.Show(this, L("离线预览模式下无法访问真实 USB 硬件。\n\n", "Preview mode cannot probe live USB hardware.\n\n") + (_zh ? ViperTransport.FLASH_DISCLAIMER_ZH : ViperTransport.FLASH_DISCLAIMER_EN), L("原厂硬件白名单校验", "Hardware Whitelist"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            RunBgIo(L("正在执行原厂正品 Viper V3 Pro 硬件白名单 7 项特征校验...", "Running 7-point genuine hardware whitelist check..."),
                () => ViperTransport.VerifyGenuineHardwareForFlashing(_zh),
                (res) => {
                    var wl = res as V3HardwareWhitelistResult;
                    if (wl == null) return;
                    SetStatus(wl.Headline, wl.Passed ? UiTheme.Accent : UiTheme.Err);
                    MessageBox.Show(this, wl.BuildReportText(_zh),
                        wl.Passed ? L("原厂硬件白名单校验通过", "Hardware Whitelist Passed") : L("原厂硬件白名单拦截警告", "Hardware Whitelist Blocked"),
                        MessageBoxButtons.OK, wl.Passed ? MessageBoxIcon.Information : MessageBoxIcon.Error);
                });
        }

        void RunSelectedFirmwareUpdate()
        {
            var rel = _cmbReleases.SelectedItem as FirmwareRelease; if (_previewMode || rel == null) return;
            RunBgIo(L("刷机前强制执行原厂正品硬件白名单校验...", "Verifying genuine V3 Pro hardware whitelist before flashing..."),
                () => ViperTransport.VerifyGenuineHardwareForFlashing(_zh),
                (res) => {
                    var wl = res as V3HardwareWhitelistResult;
                    if (wl == null || !wl.Passed)
                    {
                        SetStatus(L("⛔ 原厂硬件白名单校验未通过，已拒绝启动刷机！", "⛔ Hardware whitelist failed — flashing blocked!"), UiTheme.Err);
                        MessageBox.Show(this,
                            wl != null ? wl.BuildReportText(_zh) : L("原厂硬件特征校验失败，已拒绝启动刷机。", "Hardware verification failed."),
                            L("⛔ 原厂硬件白名单拦截（拒绝刷入）", "⛔ Hardware Whitelist Blocked"),
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }
                    if (wl.HasWirelessDonglePlugged)
                    {
                        SetStatus(L("⛔ 检测到无线接收器仍插在电脑上，请先拔掉接收器后再启动刷机！", "⛔ Unplug wireless dongle before flashing!"), UiTheme.Err);
                        MessageBox.Show(this,
                            L("安全红线拦截：检测到 8K 无线接收器仍插在电脑上！\n\n请先彻底拔掉无线接收器，仅保留鼠标 USB 有线直连 (0x00C0)，再点击启动更新器。", "Safety Block: Wireless dongle is still plugged in! Unplug it first and keep only USB cable (0x00C0) connected."),
                            L("请先拔掉无线接收器", "Unplug Wireless Dongle"),
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    string confirmMsg = string.Format(
                        L("✓ 原厂正品硬件白名单 7 项校验全部通过（固件 v{1} · 序列号 {2}）！\n\n确认启动 {0}？\n\n{3}\n\n提示：刷完后请拔线将鼠标底部开关拨 OFF 断电 ≥ 5 秒再开机。",
                          "✓ Genuine V3 Pro hardware whitelist passed (FW v{1} · SN {2})!\n\nLaunch {0}?\n\n{3}\n\nPower-cycle mouse (OFF >= 5s) after flashing."),
                        rel.Title, wl.DetectedFw, wl.DetectedSerialMasked, _zh ? ViperTransport.FLASH_DISCLAIMER_ZH : ViperTransport.FLASH_DISCLAIMER_EN);
                    if (MessageBox.Show(this, confirmMsg, L("确认刷写", "Confirm Flash"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                    string err;
                    if (FirmwareManager.LaunchUpdaterElevated(rel, out err)) SetStatus(L("✓ 已启动更新器，刷完断电重启后点刷新。", "✓ Updater launched."), UiTheme.Accent);
                    else SetStatus("✗ " + err, UiTheme.Err);
                });
        }
        void RunRollbackToStock()
        {
            if (_previewMode || _manifest == null || _manifest.Rollback == null || !_manifest.Rollback.FileExists) { SetStatus(L("本地 patched_v3\\ 未找到 v1.20.99 原厂回滚包。", "Stock rollback not found."), UiTheme.Warn); return; }
            RunBgIo(L("回滚前强制执行原厂正品硬件白名单校验...", "Verifying genuine V3 Pro hardware whitelist before rollback..."),
                () => ViperTransport.VerifyGenuineHardwareForFlashing(_zh),
                (res) => {
                    var wl = res as V3HardwareWhitelistResult;
                    if (wl == null || !wl.Passed)
                    {
                        SetStatus(L("⛔ 原厂硬件白名单校验未通过，已拒绝启动回滚包！", "⛔ Hardware whitelist failed — rollback blocked!"), UiTheme.Err);
                        MessageBox.Show(this,
                            wl != null ? wl.BuildReportText(_zh) : L("原厂硬件特征校验失败，已拒绝启动回滚包。", "Hardware verification failed."),
                            L("⛔ 原厂硬件白名单拦截（拒绝刷入）", "⛔ Hardware Whitelist Blocked"),
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }
                    if (wl.HasWirelessDonglePlugged)
                    {
                        MessageBox.Show(this, L("安全红线拦截：请先拔掉无线接收器，仅插 USB 有线直连后再回滚原厂固件。", "Unplug wireless dongle first before rolling back."), L("请先拔掉无线接收器", "Unplug Wireless Dongle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    if (MessageBox.Show(this, L("✓ 原厂硬件白名单校验通过！确认一键回滚至 100% 雷蛇原厂 v1.14.00 固件？\n\n将先清空 Flash 0x098000 持久槽，再启动原厂回滚包（仅刷鼠标，不动接收器）。", "✓ Hardware whitelist passed! Rollback to 100% stock v1.14.00?"), L("一键回滚原厂", "Stock Rollback"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                    if (_snap.Connected && _snap.HookActive) try { _transport.ClearPersistAndRestoreStock(); } catch { }
                    string err;
                    if (FirmwareManager.LaunchUpdaterElevated(_manifest.Rollback, out err)) SetStatus(L("✓ 已启动原厂 v1.14.00 回滚包。", "✓ Stock rollback launched."), UiTheme.Warn);
                    else SetStatus("✗ " + err, UiTheme.Err);
                });
        }
        void RunClearPersistentSensor() { RestoreSensorBaseline(); }
        void EmergencyClearPersistSlot() { RestoreSensorBaseline(); MessageBox.Show(this, L("✓ [Ctrl+Shift+R] 已触发清空 Flash 0x098000 持久槽并秒回原厂！", "✓ Clearing Flash 0x098000 & restoring stock!"), "OpenMouseHub", MessageBoxButtons.OK, MessageBoxIcon.Information); }
        void SwitchTab(int idx) { if (idx < 0 || idx >= PAGE_COUNT) return; _currentTab = idx; for (int i = 0; i < PAGE_COUNT; i++) { _pages[i].Visible = (i == idx); _navBtns[i].IsActive = (i == idx); _navBtns[i].Invalidate(); } _btnApply.Visible = (idx <= 3); if (idx == 5 && _manifest == null) CheckFirmwareUpdates(true); EnsureLazyPageLoaded(idx); }
        public void SelectTabForCapture(int idx) { SwitchTab(idx); }
        void ApplyLanguage()
        {
            string[] cz = { "性能", "传感", "曲线", "按键", "实测", "固件", "设置" }, ce = { "Perf", "Sensor", "Curve", "Keys", "8K Lab", "FW", "Settings" };
            for (int i = 0; i < PAGE_COUNT; i++) { _navBtns[i].CaptionText = _zh ? cz[i] : ce[i]; _navBtns[i].Invalidate(); }
            if (_modeSwitch != null) { _modeSwitch.LeftText = _zh ? "简洁" : "Simple"; _modeSwitch.RightText = _zh ? "专家" : "Expert"; _modeSwitch.Invalidate(); }
            _btnRefresh.Text = _zh ? "刷新" : "Scan"; _btnImport.Text = _zh ? "导入" : "Load"; _btnExport.Text = _zh ? "导出" : "Save"; _btnLang.Text = _zh ? "EN" : "中";
            _hasUnsavedChanges = !_hasUnsavedChanges; MarkDirty(!_hasUnsavedChanges); UpdateHistoryButtons(); UpdateHeroKpi();
        }
        void RebuildAllPagesForLanguage() { int cur = _currentTab; SuspendLayout(); try { for (int i = 0; i < PAGE_COUNT; i++) _pages[i].Controls.Clear(); BuildPagePerformance(_pages[0]); BuildPageSensor(_pages[1]); BuildPageDynamic(_pages[2]); BuildPageKeysAndMacros(_pages[3]); BuildPageLab(_pages[4]); BuildPageFirmware(_pages[5]); BuildPageAppearance(_pages[6]); ApplyLanguage(); BindSnapshotToUi(); UpdateBadges(); CheckFirmwareUpdates(true); SyncWindowsEppUi(); SwitchTab(cur); DoResponsiveRelayout(); } finally { ResumeLayout(true); } }
        Size MeasureTextSize(string text, Font font) { return string.IsNullOrEmpty(text) ? new Size(0, 16) : TextRenderer.MeasureText(text, font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine); }
        void SizeBadge(Label lbl) { if (lbl == null) return; Size sz = MeasureTextSize(lbl.Text, lbl.Font); lbl.Size = new Size(sz.Width + lbl.Padding.Horizontal + 10, Math.Max(24, sz.Height + lbl.Padding.Vertical + 2)); }
        void RelayoutHeroBar()
        {
            if (_heroBar == null || IsDisposed) return; int heroW = _heroBar.ClientSize.Width; if (heroW < 400) return;
            SizeBadge(_lblFwBadge); SizeBadge(_lblBatBadge); SizeBadge(_lblHookBadge);
            int topPad = 10, row1H = 30, rightEdge = heroW - 14;
            if (_pbCat != null) { _pbCat.SetBounds(rightEdge - 42, topPad, 42, 42); rightEdge = _pbCat.Left - 8; }
            int curR = rightEdge;
            if (_btnLang != null) { int w = 38; _btnLang.SetBounds(curR - w, topPad, w, row1H); curR = _btnLang.Left - 4; }
            if (_btnExport != null) { int w = 48; _btnExport.SetBounds(curR - w, topPad, w, row1H); curR = _btnExport.Left - 4; }
            if (_btnImport != null) { int w = 48; _btnImport.SetBounds(curR - w, topPad, w, row1H); curR = _btnImport.Left - 4; }
            if (_btnRefresh != null) { int w = 48; _btnRefresh.SetBounds(curR - w, topPad, w, row1H); curR = _btnRefresh.Left - 6; }
            if (_modeSwitch != null) { _modeSwitch.SetBounds(curR - 110, topPad, 110, row1H); curR = _modeSwitch.Left - 10; }
            int x = 16;
            if (_lblDeviceTitle != null) { _lblDeviceTitle.Visible = (curR > 420); if (_lblDeviceTitle.Visible) { _lblDeviceTitle.Location = new Point(x, topPad + 4); x = _lblDeviceTitle.Right + 8; } }
            int cmbW = Math.Max(160, Math.Min(280, curR - x - (_lblFwBadge.Width + _lblBatBadge.Width + 16)));
            if (_cmbDevices != null) { _cmbDevices.SetBounds(x, topPad + 2, cmbW, _cmbDevices.Height); x = _cmbDevices.Right + 8; }
            if (_lblFwBadge != null) { _lblFwBadge.Location = new Point(x, topPad + 3); x = _lblFwBadge.Right + 6; }
            if (_lblBatBadge != null) { _lblBatBadge.Location = new Point(x, topPad + 3); }
            int row2Top = topPad + row1H + 8;
            if (_lblHookBadge != null) _lblHookBadge.Location = new Point(16, row2Top);
            if (_lblHeroKpi != null) _lblHeroKpi.SetBounds(_lblHookBadge.Right + 10, row2Top + 2, Math.Max(200, rightEdge - _lblHookBadge.Right - 14), 22);
            _heroBar.Height = row2Top + 32;
        }
        void DoResponsiveRelayout()
        {
            if (_contentHost == null || IsDisposed) return; RelayoutHeroBar();
            int availW = _contentHost.ClientSize.Width - _contentHost.Padding.Horizontal - Math.Max(17, SystemInformation.VerticalScrollBarWidth) - 8;
            int availH = _contentHost.ClientSize.Height - _contentHost.Padding.Vertical;
            if (availW > 300)
            {
                for (int i = 0; i < PAGE_COUNT; i++) if (_pages[i] != null) { _pages[i].SuspendLayout(); _pages[i].AutoScrollPosition = new Point(0, 0); }
                try { RelayoutAllPages(availW, availH); }
                finally { for (int i = 0; i < PAGE_COUNT; i++) if (_pages[i] != null) { _pages[i].ResumeLayout(true); _pages[i].HideHorizontalScrollBar(); } }
            }
        }
        void LoadWallpaperFromPrefs() { if (_rawWallpaper != null) { _rawWallpaper.Dispose(); _rawWallpaper = null; } if (_prefs != null && !string.IsNullOrEmpty(_prefs.BgImagePath) && File.Exists(_prefs.BgImagePath)) try { using (var fs = new FileStream(_prefs.BgImagePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) using (var tmp = Image.FromStream(fs)) _rawWallpaper = new Bitmap(tmp); } catch { } UiTheme.CardOpacity = _prefs.CardAlpha; UiTheme.BorderAlpha = _prefs.BorderAlpha; UiTheme.ControlAlpha = _prefs.ControlAlpha; RebuildWallpaperCache(); }
        void RebuildWallpaperCache() { if (UiTheme.CachedWallpaper != null) { UiTheme.CachedWallpaper.Dispose(); UiTheme.CachedWallpaper = null; } if (_rawWallpaper != null && _contentHost != null && _contentHost.ClientSize.Width > 16) UiTheme.CachedWallpaper = UiTheme.BuildCoverWallpaper(_rawWallpaper, _contentHost.ClientSize, _prefs.BgDimAlpha, _prefs.BgFitMode, _prefs.BgZoomPct, _prefs.BgOffsetX, _prefs.BgOffsetY); InvalidateAllPages(); }
        void InvalidateAllPages() { if (_contentHost != null) _contentHost.Invalidate(true); for (int i = 0; i < PAGE_COUNT; i++) if (_pages[i] != null) _pages[i].Invalidate(true); }
        void PickCustomWallpaper() { using (var ofd = new OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp" }) { if (ofd.ShowDialog(this) != DialogResult.OK) return; _prefs.BgImagePath = ofd.FileName; LoadWallpaperFromPrefs(); RefreshAdaptiveAccentAndApply(true); } }
        void ClearCustomWallpaper() { _prefs.BgImagePath = ""; LoadWallpaperFromPrefs(); RefreshAdaptiveAccentAndApply(true); }
        void RefreshAdaptiveAccentAndApply(bool savePrefs) { Color target = (_prefs.AutoAccentFromBg && _rawWallpaper != null) ? UiTheme.ExtractAdaptiveAccent(_rawWallpaper) : Color.FromArgb(_prefs.AccentRgb); UiTheme.ApplyAccent(target, _prefs.BorderTintPct); if (_btnApply != null) _btnApply.BackColor = UiTheme.Accent; if (_sldDeadzone != null) _sldDeadzone.Accent = UiTheme.Accent; if (_sldHighDpi != null) _sldHighDpi.Accent = UiTheme.Accent; HighlightRateAndScanButtons(); UpdateBadges(); SyncAppearancePageUi(); Invalidate(); InvalidateAllPages(); if (savePrefs && _prefs != null) _prefs.Save(); }
        void ToggleMaximizeWindow() { WindowState = (WindowState == FormWindowState.Maximized) ? FormWindowState.Normal : FormWindowState.Maximized; }
        protected override void OnPaint(PaintEventArgs e) { base.OnPaint(e); if (WindowState != FormWindowState.Maximized && UiTheme.BorderAlpha > 0) using (var pen = new Pen(Color.FromArgb(UiTheme.BorderAlpha, UiTheme.Border), 1f)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1); }
        // ★ 拖滑轨零重绘：状态未变直接 return
        void MarkDirty(bool dirty) { if (_hasUnsavedChanges == dirty) return; _hasUnsavedChanges = dirty; if (_btnApply != null) _btnApply.Text = dirty ? (_zh ? "● 保存修改 (Ctrl+S)" : "● Save (Ctrl+S)") : (_zh ? "应用当前页修改" : "Apply Changes"); }
        void SyncAppearancePageUi() { if (_lblAppBgPath != null) _lblAppBgPath.Text = string.IsNullOrEmpty(_prefs.BgImagePath) ? L("默认深色背景", "Default Dark") : Path.GetFileName(_prefs.BgImagePath); for (int i = 0; i < 3; i++) if (_fitModeBtns[i] != null) { bool on = (_prefs.BgFitMode == i); _fitModeBtns[i].BackColor = on ? UiTheme.AccentSoft : UiTheme.Bg; _fitModeBtns[i].ForeColor = on ? UiTheme.Accent : UiTheme.Muted; } if (_lblAppZoomVal != null) _lblAppZoomVal.Text = _prefs.BgZoomPct + "%"; if (_lblAppOffXVal != null) _lblAppOffXVal.Text = _prefs.BgOffsetX + "%"; if (_lblAppOffYVal != null) _lblAppOffYVal.Text = _prefs.BgOffsetY + "%"; if (_lblAppDimVal != null) _lblAppDimVal.Text = (int)Math.Round(_prefs.BgDimAlpha * 100.0 / 255.0) + "%"; if (_lblAppCardVal != null) _lblAppCardVal.Text = (int)Math.Round(_prefs.CardAlpha * 100.0 / 255.0) + "%"; if (_lblAppBorderAlphaVal != null) _lblAppBorderAlphaVal.Text = (int)Math.Round(_prefs.BorderAlpha * 100.0 / 255.0) + "%"; if (_lblAppCtlAlphaVal != null) _lblAppCtlAlphaVal.Text = (int)Math.Round(_prefs.ControlAlpha * 100.0 / 255.0) + "%"; if (_lblAppBorderVal != null) _lblAppBorderVal.Text = _prefs.BorderTintPct + "%"; }
        void SyncWindowsEppUi() { bool en = false; bool ok = WinPointerPrecision.TryGetEnabled(out en); bool prev = _loadingUi; _loadingUi = true; try { if (_tglWinEppPerf != null) _tglWinEppPerf.SetCheckedSilent(en); if (_tglWinEppSys != null) _tglWinEppSys.SetCheckedSilent(en); if (_btnForceOffEppPerf != null) _btnForceOffEppPerf.Visible = en; if (_btnForceOffEppSys != null) _btnForceOffEppSys.Visible = en; string txt = !ok ? L("无法读取", "N/A") : (en ? L("⚠ 系统已开启鼠标加速，建议关闭！", "⚠ OS Accel ON!") : L("✓ 已关闭 Windows 鼠标加速 (1:1)", "✓ OS Accel OFF (1:1)")); Color fg = !ok ? UiTheme.Muted : (en ? UiTheme.Err : UiTheme.Accent); if (_lblWinEppPerf != null) { _lblWinEppPerf.Text = txt; _lblWinEppPerf.ForeColor = fg; } if (_lblWinEppSys != null) { _lblWinEppSys.Text = txt; _lblWinEppSys.ForeColor = fg; } } finally { _loadingUi = prev; } }
        void SetWindowsPointerPrecision(bool enable) { if (!_previewMode && WinPointerPrecision.SetEnabled(enable)) SyncWindowsEppUi(); }
        void ShowSponsorDialog()
        {
            using (var dlg = new Form { Text = L("关于 OpenMouseHub · OpenV3", "About OpenMouseHub"), ClientSize = new Size(490, 270), FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, StartPosition = FormStartPosition.CenterParent, BackColor = UiTheme.Bg, ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 9.0f) })
            {
                dlg.Controls.Add(new Label { Text = L("OpenMouseHub · 全自研开源外设矩阵", "OpenMouseHub · Open-Source Matrix"), Font = new Font("Microsoft YaHei UI", 11.2f, FontStyle.Bold), ForeColor = UiTheme.Accent, Location = new Point(20, 16), AutoSize = true });
                dlg.Controls.Add(new Label { Text = L("• Viper V3 Pro OpenV3 v1.20.01（非阻塞硬件帧同步 + 原厂硬件白名单熔断 + Flash 0x098000 持久化）\n  由 Qiye-Theideamaker & loannes 从头逆向自研。\n• 严格非盈利开源，严禁商用倒卖。QQ 交流群：572340722", "Independently built by Qiye-Theideamaker & loannes. Strictly non-commercial open source."), ForeColor = UiTheme.Muted, Location = new Point(20, 52), Size = new Size(450, 76) });
                var b1 = MakeMiniBtn(L("访问 GitHub 开源仓库", "Open GitHub Repository"), new Point(20, 140), 450); b1.Height = 36; b1.BackColor = UiTheme.AccentSoft; b1.ForeColor = UiTheme.Accent; b1.FlatAppearance.BorderColor = UiTheme.Accent; b1.Click += (s, e) => { try { Process.Start(new ProcessStartInfo { FileName = ErrorReporter.V4P_REPO_URL, UseShellExecute = true }); } catch { } };
                var b3 = MakeMiniBtn(L("关闭", "Close"), new Point(382, 220), 88); b3.Click += (s, e) => dlg.Close();
                dlg.Controls.AddRange(new Control[] { b1, b3 }); dlg.ShowDialog(this);
            }
        }
        void UpdateDpiRowsVisible() { for (int i = 0; i < 5; i++) _dpiRows[i].Visible = (i < _stageCount); bool any = false; for (int i = 0; i < _stageCount; i++) if (_dpiRadios[i].Checked) any = true; if (!any) _dpiRadios[0].Checked = true; UpdateHeroKpi(); }
        void UpdateDpiSplitUi() { for (int i = 0; i < 5; i++) { _dpiY[i].Enabled = _chkSplitXY.Checked; if (!_chkSplitXY.Checked) _dpiY[i].Value = _dpiX[i].Value; } }
        void SetStatus(string msg, Color color) { _lblStatus.Text = msg; _lblStatus.ForeColor = color; }
        void UpdateHistoryButtons() { _btnUndo.Enabled = _undoStack.Count > 0; _btnRedo.Enabled = _redoStack.Count > 0; }
        void PushHistory(string desc, DeviceSnapshot before, DeviceSnapshot after) { _undoStack.Push(new HistoryItem { Desc = desc, Before = before, After = after }); _redoStack.Clear(); UpdateHistoryButtons(); }
        void PerformUndo() { if (_undoStack.Count == 0 || _previewMode || !_snap.Connected) return; var it = _undoStack.Pop(); _redoStack.Push(it); RunBgIo(L("正在撤销...", "Undoing..."), () => { string s; _transport.ApplySnapshotDiff(_snap, it.Before, out s); _transport.RefreshSensorOnly(_snap); return s; }, (r) => { BindSnapshotToUi(); UpdateHistoryButtons(); }); }
        void PerformRedo() { if (_redoStack.Count == 0 || _previewMode || !_snap.Connected) return; var it = _redoStack.Pop(); _undoStack.Push(it); RunBgIo(L("正在重做...", "Redoing..."), () => { string s; _transport.ApplySnapshotDiff(_snap, it.After, out s); _transport.RefreshSensorOnly(_snap); return s; }, (r) => { BindSnapshotToUi(); UpdateHistoryButtons(); }); }
        void ExportProfile() { using (var sfd = new SaveFileDialog { Filter = "Viper V3 Profile (*.v3p)|*.v3p", FileName = "viper_v3_pro.v3p" }) { if (sfd.ShowDialog() != DialogResult.OK) return; File.WriteAllText(sfd.FileName, ViperTransport.SerializeProfile(_snap), Encoding.UTF8); SetStatus("✓ 已导出", UiTheme.Accent); } }
        void ImportProfile() { using (var ofd = new OpenFileDialog { Filter = "Viper V3 Profile (*.v3p)|*.v3p" }) { if (ofd.ShowDialog() != DialogResult.OK) return; try { var ld = ViperTransport.ParseProfile(File.ReadAllText(ofd.FileName, Encoding.UTF8)); ld.Connected = _snap.Connected; ld.Pid = _snap.Pid; ld.FirmwareVersion = _snap.FirmwareVersion; ld.HookActive = _snap.HookActive; ld.Sensor = _snap.Sensor; _snap = ld; BindSnapshotToUi(); SetStatus("✓ 已载入配置草稿", UiTheme.Accent); } catch (Exception ex) { SetStatus("导入失败：" + ex.Message, UiTheme.Err); } } }
        void ToggleRawInput(bool enable) { var rid = new RAWINPUTDEVICE[] { new RAWINPUTDEVICE { UsagePage = 0x01, Usage = 0x02, Flags = enable ? 0u : 1u, Target = enable ? Handle : IntPtr.Zero } }; RegisterRawInputDevices(rid, 1, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE))); _lastQpc = 0; if (_rawUiTimer != null) { if (enable) _rawUiTimer.Start(); else _rawUiTimer.Stop(); } }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_GETMINMAXINFO) { var mmi = (MINMAXINFO)Marshal.PtrToStructure(m.LParam, typeof(MINMAXINFO)); Screen scr = Screen.FromHandle(Handle); Rectangle wa = scr.WorkingArea, mb = scr.Bounds; mmi.ptMaxPosition.X = wa.Left - mb.Left; mmi.ptMaxPosition.Y = wa.Top - mb.Top; mmi.ptMaxSize.X = wa.Width; mmi.ptMaxSize.Y = wa.Height; mmi.ptMinTrackSize.X = MinimumSize.Width; mmi.ptMinTrackSize.Y = MinimumSize.Height; Marshal.StructureToPtr(mmi, m.LParam, true); m.Result = IntPtr.Zero; return; }
            if (m.Msg == WM_NCHITTEST && WindowState == FormWindowState.Normal) { base.WndProc(ref m); if ((int)m.Result == 1) { Point pt = PointToClient(new Point(m.LParam.ToInt32() & 0xFFFF, (m.LParam.ToInt32() >> 16) & 0xFFFF)); int g = 7; bool l = pt.X <= g, r = pt.X >= Width - g, t = pt.Y <= g, b = pt.Y >= Height - g; if (t && l) m.Result = (IntPtr)HTTOPLEFT; else if (t && r) m.Result = (IntPtr)HTTOPRIGHT; else if (b && l) m.Result = (IntPtr)HTBOTTOMLEFT; else if (b && r) m.Result = (IntPtr)HTBOTTOMRIGHT; else if (l) m.Result = (IntPtr)HTLEFT; else if (r) m.Result = (IntPtr)HTRIGHT; else if (t) m.Result = (IntPtr)HTTOP; else if (b) m.Result = (IntPtr)HTBOTTOM; } return; }
            if (m.Msg == WM_DEVICECHANGE) { int w = m.WParam.ToInt32(); if ((w == DBT_DEVNODES_CHANGED || w == DBT_DEVICEARRIVAL || w == DBT_DEVICEREMOVECOMPLETE) && _hotplugTimer != null && !_previewMode) { _hotplugRetryStep = 0; _hotplugTimer.Stop(); _hotplugTimer.Interval = 700; _hotplugTimer.Start(); } }
            if (m.Msg == WM_INPUT && _chkRawMeasure != null && _chkRawMeasure.Checked) { long now = Stopwatch.GetTimestamp(); if (_lastQpc != 0) { double us = (now - _lastQpc) * 1000000.0 / Stopwatch.Frequency; if (us > 30 && us < 20000) { _recentIntervalsRing[_recentIntervalsHead] = us; _recentIntervalsHead = (_recentIntervalsHead + 1) % _recentIntervalsRing.Length; if (_recentIntervalsCount < _recentIntervalsRing.Length) _recentIntervalsCount++; _totalPackets++; _timingGraph.AddSample(us); } } _lastQpc = now; }
            base.WndProc(ref m);
        }
        void RefreshTimingUi() { if (_currentTab == 4 && _chkMatchActive != null && _chkMatchActive.Checked) UpdateMatcherUi(); if (_currentTab != 4 || _recentIntervalsCount < 4) return; double sum = 0; int n = _recentIntervalsCount; for (int i = 0; i < n; i++) sum += _recentIntervalsRing[i]; double avg = sum / n, varSum = 0; for (int i = 0; i < n; i++) { double d = _recentIntervalsRing[i] - avg; varSum += d * d; } double std = Math.Sqrt(varSum / n), hz = avg > 0 ? 1000000.0 / avg : 0; if (hz > _peakHz && hz <= 9000) _peakHz = hz; _lblRawStats.Text = string.Format("Live: {0:F0} Hz | Peak: {1:F0} Hz | Avg: {2:F1} µs | Jitter: {3:F1} µs | N: {4}", hz, _peakHz, avg, std, _totalPackets); _timingGraph.Invalidate(); }
        Label MakeBadge(string txt, Point loc, Color bg, Color fg) { var lbl = new Label { Text = txt, Location = loc, AutoSize = false, UseMnemonic = false, BackColor = bg, ForeColor = fg, TextAlign = ContentAlignment.MiddleCenter, Padding = new Padding(8, 3, 8, 3), Font = new Font("Microsoft YaHei UI", 8.2f, FontStyle.Bold) }; SizeBadge(lbl); return lbl; }
        Button MakeMiniBtn(string txt, Point loc, int w) { var b = new Button { Text = txt, Location = loc, Size = new Size(w, 30), BackColor = UiTheme.Input, ForeColor = UiTheme.Text, FlatStyle = FlatStyle.Flat, Font = new Font("Microsoft YaHei UI", 8.5f), Cursor = Cursors.Hand }; b.FlatAppearance.BorderColor = UiTheme.Border; b.FlatAppearance.BorderSize = 1; return b; }
        NumericUpDown MakeNum(int min, int max, int val, int inc, Point loc, int w) { return new NumericUpDown { Minimum = min, Maximum = max, Value = Math.Max(min, Math.Min(max, val)), Increment = inc, Location = loc, Width = w, BackColor = UiTheme.Input, ForeColor = UiTheme.Text, BorderStyle = BorderStyle.FixedSingle }; }
        protected override void OnFormClosed(FormClosedEventArgs e) { try { _wakeRetryTimer.Stop(); _hotplugTimer.Stop(); _rawUiTimer.Stop(); ToggleRawInput(false); } catch { } _transport.Dispose(); base.OnFormClosed(e); }
    }
}
