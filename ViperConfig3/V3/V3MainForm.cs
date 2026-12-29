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
        bool _hasUnsavedChanges = false;
        int _currentTab = 0;
        bool _loadingUi = false;
        volatile bool _ioBusy = false;

        DarkComboBox _cmbDevices;
        Label _lblDeviceTitle, _lblFwBadge, _lblHookBadge, _lblBatBadge, _lblHeroKpi, _lblSafeHint, _lblStatus;
        PictureBox _pbCat;
        Button _btnRefresh, _btnImport, _btnExport, _btnLang, _btnApply, _btnUndo, _btnRedo, _btnSponsor;
        ToolTip _tips = new ToolTip();
        float _dpiScale = 1.0f;

        UiPrefs _prefs = new UiPrefs();
        Image _rawWallpaper;
        PageCanvasPanel _contentHost;
        Panel _titleBar, _heroBar, _dockBar, _botBar, _applyWrap, _winBtnHost, _dockBot;
        Control _dockTopControl;
        WindowCaptionButton _btnWinMin, _btnWinMax, _btnWinClose;
        System.Windows.Forms.Timer _resizeDebounceTimer, _hotplugTimer, _wakeRetryTimer;
        System.Windows.Forms.Timer _resizeThrottleTimer, _winBoundsAnimTimer, _fadeInTimer;
        bool _inSizeMove;
        bool _layoutPendingAllPages;
        float _dockIndicatorY = -1f, _dockIndicatorTargetY = -1f, _dockIndicatorVel = 0f;
        sealed class CascadeCardAnim { public Control Ctrl; public int BaseTop; public float Delay; public float Offset; public float Vel; }
        readonly List<CascadeCardAnim> _pageCascade = new List<CascadeCardAnim>();
        int _pageAnimTab = -1;
        float _pageAnimElapsed = 0f;
        readonly object _dockAnimKey = new object();
        readonly object _pageAnimKey = new object();
        FluidToastPill _toastPill;
        readonly Stopwatch _fadeAnimSw = new Stopwatch();
        readonly Stopwatch _winAnimSw = new Stopwatch();
        Rectangle _winAnimFrom, _winAnimTo;
        bool _runtimeGateShowing;
        int _hotplugRetryStep = 0;
        const int WM_DPICHANGED = 0x02E0;
        const int WM_ENTERSIZEMOVE = 0x0231;
        const int WM_EXITSIZEMOVE = 0x0232;
        readonly bool _startInTray;
        bool _forceRealExit;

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
        FluidPillBar _ratePillBar;
        FluidPillBar _scanPillBar;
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
        Button _btnCheckUpdate, _btnImportStockFw, _btnOpenOfficial, _btnDoUpdate, _btnDoRollback, _btnClearPersist, _btnCleanTemp;
        string _lastDevSignature = "";
        DarkComboBox _cmbReleases;
        FirmwareManifest _manifest;

        const int WM_INPUT = 0x00FF, WM_DEVICECHANGE = 0x0219, WM_NCHITTEST = 0x0084, WM_NCLBUTTONDOWN = 0x00A1, WM_GETMINMAXINFO = 0x0024;
        const int HTCAPTION = 2, HTLEFT = 10, HTRIGHT = 11, HTTOP = 12, HTTOPLEFT = 13, HTTOPRIGHT = 14, HTBOTTOM = 15, HTBOTTOMLEFT = 16, HTBOTTOMRIGHT = 17;
        const int DBT_DEVNODES_CHANGED = 0x0007, DBT_DEVICEARRIVAL = 0x8000, DBT_DEVICEREMOVECOMPLETE = 0x8004;

        [StructLayout(LayoutKind.Sequential)] struct RAWINPUTDEVICE { public ushort UsagePage, Usage; public uint Flags; public IntPtr Target; }
        [StructLayout(LayoutKind.Sequential)] struct POINTAPI { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct MINMAXINFO { public POINTAPI ptReserved, ptMaxSize, ptMaxPosition, ptMinTrackSize, ptMaxTrackSize; }
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] devs, uint num, uint size);
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        public V3MainForm(bool previewMode, bool startChinese, bool standaloneMode = false, bool startInTray = false)
        {
            _previewMode = previewMode;
            _standaloneMode = standaloneMode;
            _zh = startChinese;
            _startInTray = startInTray;
            _dpiScale = UiTheme.QueryWindowDpiScale(this);
            UiTheme.DpiScale = _dpiScale;
            AutoScaleMode = AutoScaleMode.None;
            Text = _standaloneMode ? "ViperConfig 3 · Razer Viper V3 Pro (OpenV3)" : "OpenMouseHub · Razer Viper V3 Pro (OpenV3)";
            try { var ic = Icon.ExtractAssociatedIcon(Application.ExecutablePath); if (ic != null) Icon = ic; } catch { }
            _prefs = UiPrefs.Load();
            UiTheme.AnimationsEnabled = _prefs.EnableUiAnimations;
            UiTheme.ApplyAccent(Color.FromArgb(_prefs.AccentRgb), _prefs.BorderTintPct);
            UiTheme.CardOpacity = _prefs.CardAlpha; UiTheme.BorderAlpha = _prefs.BorderAlpha; UiTheme.ControlAlpha = _prefs.ControlAlpha;
            FormBorderStyle = FormBorderStyle.None;
            Padding = new Padding(1);
            ApplyAdaptiveWindowBounds(false);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = UiTheme.Bg; ForeColor = UiTheme.Text; Font = new Font("Microsoft YaHei UI", 9.0f);
            DoubleBuffered = true; KeyPreview = true; AllowDrop = true;
            if (UiTheme.AnimationsEnabled && !_previewMode && !_startInTray) Opacity = 0.0;

            DragEnter += (s, e) => {
                if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                    if (files != null && files.Length > 0 && files[0].EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        e.Effect = DragDropEffects.Copy;
                }
            };
            DragDrop += (s, e) => {
                if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                    if (files != null && files.Length > 0 && files[0].EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        SwitchTab(5);
                        RunImportStockAndBuildVfw(files[0]);
                    }
                }
            };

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

            _resizeThrottleTimer = new System.Windows.Forms.Timer { Interval = 16 };
            _resizeThrottleTimer.Tick += (s, e) => { _resizeThrottleTimer.Stop(); if (IsDisposed || WindowState == FormWindowState.Minimized) return; DoResponsiveRelayout(_inSizeMove); };
            _resizeDebounceTimer = new System.Windows.Forms.Timer { Interval = 90 };
            _resizeDebounceTimer.Tick += (s, e) => { _resizeDebounceTimer.Stop(); if (IsDisposed || _inSizeMove) return; RebuildWallpaperCache(); if (_layoutPendingAllPages) DoResponsiveRelayout(false); };
            _winBoundsAnimTimer = new System.Windows.Forms.Timer { Interval = 16 };
            _winBoundsAnimTimer.Tick += (s, e) => StepWindowBoundsAnimation();

            Resize += (s, e) => {
                if (WindowState == FormWindowState.Minimized) return;
                bool isMax = (WindowState == FormWindowState.Maximized);
                Padding = isMax ? Padding.Empty : new Padding(1);
                if (_btnWinMax != null) { _btnWinMax.IsMaximized = isMax; _btnWinMax.Invalidate(); }
                if (_inSizeMove && _resizeThrottleTimer != null)
                {
                    if (!_resizeThrottleTimer.Enabled) _resizeThrottleTimer.Start();
                }
                else
                {
                    DoResponsiveRelayout(false);
                    Invalidate();
                }
                if (_rawWallpaper != null && _resizeDebounceTimer != null) { _resizeDebounceTimer.Stop(); _resizeDebounceTimer.Start(); }
            };

            Shown += (s, e) => {
                _dpiScale = UiTheme.QueryWindowDpiScale(this);
                UiTheme.DpiScale = _dpiScale;
                UiTheme.ApplyDarkWindowFrame(this);
                ApplyAdaptiveWindowBounds(false);
                LoadWallpaperFromPrefs(); RefreshAdaptiveAccentAndApply(false); SyncWindowsEppUi(); SyncTrayAndStartupUi(); SyncAnimAndVerifyUi(); DoResponsiveRelayout(false);
                if (UiTheme.AnimationsEnabled && !_previewMode && !_startInTray)
                {
                    _fadeAnimSw.Restart();
                    _fadeInTimer = new System.Windows.Forms.Timer { Interval = 15 };
                    _fadeInTimer.Tick += (fs, fe) => {
                        if (IsDisposed) { _fadeInTimer.Stop(); return; }
                        double t = _fadeAnimSw.ElapsedMilliseconds / 220.0;
                        if (t >= 1.0) { Opacity = 1.0; _fadeInTimer.Stop(); }
                        else
                        {
                            double ease = 1.0 - Math.Pow(1.0 - t, 3.0);
                            Opacity = Math.Max(0.05, Math.Min(1.0, ease));
                        }
                    };
                    _fadeInTimer.Start();
                }
                else
                {
                    Opacity = 1.0;
                }
                if (!_previewMode)
                {
                    WinStartupHelper.SyncPathIfEnabled("ViperConfig3", _prefs.StartMinimizedToTray);
                    System.Threading.ThreadPool.QueueUserWorkItem(_ => { int r1, r2; FirmwareManager.CleanAllUpdaterTempResidue(null, out r1, out r2); });
                }
                if (_previewMode) LoadPreviewData();
                else
                {
                    // 延迟 160ms 等首帧淡入动画丝滑走完再开始后台 USB 探测，彻底杜绝开屏卡顿！
                    var bootScan = new System.Windows.Forms.Timer { Interval = UiTheme.AnimationsEnabled ? 160 : 20 };
                    bootScan.Tick += (bs, be) => { bootScan.Stop(); bootScan.Dispose(); if (!IsDisposed) RefreshDevicesAsync(true); };
                    bootScan.Start();
                }
                if (_startInTray && !_previewMode)
                {
                    BeginInvoke((Action)(() => HideToTray(false)));
                }
            };
        }

        void ApplyAdaptiveWindowBounds(bool resetToDefault)
        {
            try
            {
                Rectangle wa = Screen.FromControl(this).WorkingArea;
                if (wa.Width < 400 || wa.Height < 300) wa = Screen.PrimaryScreen.WorkingArea;
                int minW = Math.Min(Math.Max(640, wa.Width - 24), UiTheme.S(760));
                int minH = Math.Min(Math.Max(460, wa.Height - 24), UiTheme.S(520));
                MinimumSize = new Size(minW, minH);

                int idealW = Math.Min((int)(wa.Width * 0.88), UiTheme.S(1200));
                int idealH = Math.Min((int)(wa.Height * 0.88), UiTheme.S(780));
                int targetW = resetToDefault ? idealW : _prefs.WinWidth;
                int targetH = resetToDefault ? idealH : _prefs.WinHeight;

                // 若之前保存的是 96-DPI 小尺寸，在高分屏自动放大避免界面显得过小
                if (!resetToDefault && _dpiScale >= 1.2f && targetW < UiTheme.S(980)) targetW = idealW;
                if (!resetToDefault && _dpiScale >= 1.2f && targetH < UiTheme.S(640)) targetH = idealH;

                targetW = Math.Max(minW, Math.Min(wa.Width - 16, targetW));
                targetH = Math.Max(minH, Math.Min(wa.Height - 16, targetH));
                Size = new Size(targetW, targetH);
            }
            catch
            {
                MinimumSize = new Size(UiTheme.S(760), UiTheme.S(520));
                Size = new Size(UiTheme.S(1160), UiTheme.S(760));
            }
        }

        public void RunLayoutAuditForScale(float scale)
        {
            _dpiScale = scale;
            UiTheme.DpiScale = scale;
            DoResponsiveRelayout();
            for (int p = 0; p < PAGE_COUNT; p++)
            {
                if (_pages[p] == null) continue;
                foreach (Control child in _pages[p].Controls)
                {
                    var card = child as CardPanel;
                    if (card == null || !card.Visible) continue;
                    foreach (Control c in card.Controls)
                    {
                        if (!c.Visible) continue;
                        if (c.Bottom > card.Height + 4)
                            throw new Exception(string.Format("Layout overflow at scale {0:0.00}x on page {1} card '{2}' control '{3}' (Bottom={4} > CardH={5})", scale, p, card.CardTitle, c.Name + "/" + c.Text, c.Bottom, card.Height));
                    }
                }
            }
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
            _toastPill = new FluidToastPill();
            _contentHost.Controls.Add(_toastPill);
            _toastPill.BringToFront();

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
            heroBar.Controls.AddRange(new Control[] { _lblDeviceTitle, _cmbDevices, _lblFwBadge, _lblBatBadge, _lblHookBadge, _lblHeroKpi, _btnRefresh, _btnImport, _btnExport, _btnLang, _lblSafeHint });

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
            dockBar.Paint += (s, e) => {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var p = new Pen(UiTheme.Border, 1f)) g.DrawLine(p, dockBar.Width - 1, 0, dockBar.Width - 1, dockBar.Height);
                if (_dockIndicatorY >= 0f && _navBtns[0] != null)
                {
                    float indH = Math.Max(UiTheme.Sf(18f), _navBtns[0].Height * 0.56f);
                    float indW = UiTheme.Sf(3.5f);
                    float indY = _dockIndicatorY + (_navBtns[0].Height - indH) * 0.5f;
                    using (var gp = UiTheme.RoundRect(new RectangleF(UiTheme.Sf(2.5f), indY, indW, indH), indW * 0.5f))
                    using (var br = new SolidBrush(UiTheme.Accent))
                        g.FillPath(br, gp);
                }
            };

            if (_standaloneMode)
            {
                var logoBadge = new Panel { Location = new Point(11, 10), Size = new Size(60, 48), BackColor = UiTheme.CyanSoft };
                logoBadge.Paint += (s, e) => {
                    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var p = new Pen(UiTheme.Cyan, 1.4f)) e.Graphics.DrawRectangle(p, 0, 0, logoBadge.Width - 1, logoBadge.Height - 1);
                    using (var f = new Font("Segoe UI", 14.5f, FontStyle.Bold))
                        TextRenderer.DrawText(e.Graphics, "V3", f, new Rectangle(0, 0, logoBadge.Width, logoBadge.Height), UiTheme.Cyan, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                };
                _dockTopControl = logoBadge;
                dockBar.Controls.Add(logoBadge);
            }
            else
            {
                var btnHubBack = new Button { Location = new Point(11, 10), Size = new Size(60, 48), FlatStyle = FlatStyle.Flat, BackColor = UiTheme.Card2, ForeColor = UiTheme.Cyan, Font = new Font("Microsoft YaHei UI", 8.2f, FontStyle.Bold), Cursor = Cursors.Hand, Text = L("⌂\n大厅", "⌂\nHub") };
                btnHubBack.FlatAppearance.BorderColor = UiTheme.Cyan; btnHubBack.FlatAppearance.BorderSize = 1;
                btnHubBack.Click += (s, e) => ReturnToHub();
                _dockTopControl = btnHubBack;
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
            _dockBot = dockBot;
            _btnSponsor = new Button { Location = new Point(8, 2), Size = new Size(66, 54), FlatStyle = FlatStyle.Flat, BackColor = UiTheme.PinkSoft, ForeColor = UiTheme.Pink, Font = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Bold), Cursor = Cursors.Hand, Text = L("♡\n关于", "♡\nAbout") };
            _btnSponsor.FlatAppearance.BorderColor = UiTheme.Pink; _btnSponsor.FlatAppearance.BorderSize = 1; _btnSponsor.Click += (s, e) => ShowSponsorDialog();
            _btnBugReport = new Button { Location = new Point(8, 62), Size = new Size(66, 28), FlatStyle = FlatStyle.Flat, BackColor = UiTheme.Card2, ForeColor = UiTheme.Muted, Font = new Font("Microsoft YaHei UI", 7.8f), Cursor = Cursors.Hand, Text = L("日志", "Logs") };
            _btnBugReport.FlatAppearance.BorderColor = UiTheme.Border; _btnBugReport.FlatAppearance.BorderSize = 1; _btnBugReport.Click += (s, e) => ErrorReporter.ShowReportDialog(this, _zh, null, null);
            dockBot.Controls.AddRange(new Control[] { _btnSponsor, _btnBugReport }); dockBar.Controls.Add(dockBot);

            _titleBar = new Panel { Dock = DockStyle.Top, Height = 32, BackColor = UiTheme.Side };
            _titleBar.Paint += (s, e) => {
                var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
                int th = _titleBar.Height;
                int dot = UiTheme.S(8);
                using (var br = new SolidBrush(_standaloneMode ? UiTheme.Cyan : UiTheme.Accent)) g.FillEllipse(br, UiTheme.S(14), (th - dot) / 2, dot, dot);
                string brand = _standaloneMode ? "ViperConfig 3" : "OpenMouseHub";
                int bx = UiTheme.S(28);
                int brandW = UiTheme.S(120);
                using (var f = new Font("Segoe UI", 8.8f, FontStyle.Bold))
                {
                    brandW = TextRenderer.MeasureText(g, brand, f, new Size(int.MaxValue, th), TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width + UiTheme.S(10);
                    TextRenderer.DrawText(g, brand, f, new Rectangle(bx, 0, brandW, th), UiTheme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                }
                int subX = bx + brandW;
                int subW = Math.Max(40, (_winBtnHost != null ? _winBtnHost.Left : _titleBar.Width) - subX - UiTheme.S(8));
                using (var fs = new Font("Segoe UI", 8.1f))
                    TextRenderer.DrawText(g, "·  Razer Viper V3 Pro  " + ErrorReporter.APP_VERSION + "  (OpenV3 Native)", fs, new Rectangle(subX, 0, subW, th), UiTheme.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                using (var p = new Pen(UiTheme.Border, 1f)) g.DrawLine(p, 0, th - 1, _titleBar.Width, th - 1);
            };
            _titleBar.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left && e.Clicks == 1) { ReleaseCapture(); SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero); } };
            _titleBar.DoubleClick += (s, e) => ToggleMaximizeWindow();

            var winBtnHost = new Panel { Dock = DockStyle.Right, Width = 132, BackColor = Color.Transparent };
            _winBtnHost = winBtnHost;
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

        // === 核心交互：回报率 + 横向 4 档流式滑行胶囊传感器刷新率 (原厂动态 / 13K / 16K / 20K) ===
        void HighlightRateAndScanButtons()
        {
            bool wired = (_snap != null && _snap.IsWired);
            int selRateIdx = -1;
            if (_ratePillBar != null)
            {
                for (int i = 0; i < 4; i++)
                {
                    int hz = _rateVals[i];
                    bool allowed = !wired || hz <= 1000;
                    if (_selectedRate == hz) selRateIdx = i;
                    string tip = allowed
                        ? string.Format(L("USB 回报率：{0} Hz", "Polling Rate: {0} Hz"), hz)
                        : L("V3 Pro 有线模式最高 1000 Hz，拔线插回 8K 无线接收器自动解锁 2K/4K/8K", "Wired maxes at 1000 Hz; switch to 8K wireless dongle for 2K/4K/8K");
                    _ratePillBar.SetItemState(i, hz + " Hz", allowed, UiTheme.Accent, UiTheme.AccentSoft, tip);
                }
                _ratePillBar.SetSelectedIndex(selRateIdx, !_loadingUi);
            }

            bool hookOn = _previewMode || (_snap != null && _snap.Connected && _snap.HookActive);
            string[] labels = { L("原厂动态", "Dynamic"), "13K", "16K", "20K" };
            int selScanIdx = -1;
            if (_scanPillBar != null)
            {
                for (int i = 0; i < 4; i++)
                {
                    int fm = _fpsModes[i];
                    bool sel = hookOn && (_selectedFpsMode == fm || (fm == 0 && _selectedFpsMode == 4));
                    if (sel) selScanIdx = i;
                    Color ac = (fm >= 2) ? UiTheme.Cyan : UiTheme.Accent;
                    Color acSoft = (fm >= 2) ? UiTheme.CyanSoft : UiTheme.AccentSoft;
                    string tip = hookOn
                        ? string.Format(L("传感器刷新率：{0}（写入 Flash 0x098000 掉电保留）", "Sensor Refresh: {0} (saved to Flash)"), labels[i])
                        : L("刷入 OpenV3 固件后自动解锁传感器刷新率切换", "Flash OpenV3 firmware to unlock sensor refresh rates");
                    _scanPillBar.SetItemState(i, labels[i], hookOn, ac, acSoft, tip);
                }
                _scanPillBar.SetSelectedIndex(selScanIdx, !_loadingUi);
            }
            if (_lblFpsHint != null)
            {
                _lblFpsHint.Text = wired
                    ? L("当前为 USB 有线连接 (0x00C0)：硬件最高 1000 Hz（2K/4K/8K 与硬件帧同步请拔线插回 8K 无线接收器自动解锁）。", "USB Wired (0x00C0): max 1000 Hz. Unplug USB & use 8K wireless dongle to unlock 2K/4K/8K & HW Frame Sync.")
                    : L("无线 8K 模式：16K 与 8K/4K/2K 完美整倍，20K 满血裸感；点右下角「保存修改」单包写入 Flash 永久生效！", "Wireless 8K: 16K (2x of 8K) or 20K max raw; click Save to persist to Flash!");
                _lblFpsHint.ForeColor = wired ? UiTheme.Warn : UiTheme.Dim;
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
                CheckRuntimeNewDeviceGate();
                if (IsDisposed || _forceRealExit) return;
                BindSnapshotToUi(); UpdateBadges(); CheckFirmwareUpdates(true);
                if (_snap.Connected)
                {
                    if (FirmwareManager.AutoPurgeInstalledFirmwareIfCurrent(_snap.FirmwareVersion, _manifest) > 0)
                        CheckFirmwareUpdates(true);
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
                _snap = sn; BindSnapshotToUi(); UpdateBadges(); CheckRuntimeNewDeviceGate();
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
            if (_currentTab == 1 && IsHandleCreated && !_inSizeMove) DoResponsiveRelayout(true);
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

            // ★ 像 V4P 一样仅组合死区与落地平滑：保留当前刷新率与帧同步状态，并保持原厂安全基线 (高DPI=0x80, 关降档=ON 即 b05:44[6]=1/0x45)！
            byte keepFps = (byte)_selectedFpsMode;
            byte baseMask = (byte)(OpenV3PersistConfig.MASK_DEADZONE | OpenV3PersistConfig.MASK_LANDING |
                                   OpenV3PersistConfig.MASK_HIGHDPI | OpenV3PersistConfig.MASK_MOTIONSYNC |
                                   OpenV3PersistConfig.MASK_DOWNSHIFT | OpenV3PersistConfig.MASK_NO_REST);
            if (keepFps != 0) baseMask |= OpenV3PersistConfig.MASK_FPS;
            bool keepFs = _snap.Sensor.FrameSyncSupported && _tglFrameSync != null && _tglFrameSync.Checked;

            OpenV3PersistConfig cfg = null;
            if (presetIdx == 1)
                cfg = new OpenV3PersistConfig { Valid = true, EnableMask = baseMask, FpsMode = keepFps, Deadzone = 32, LandingVal = 2, HighDpiVal = 0x80, MotionSyncOn = false, DownshiftDisabled = true, RestDisabled = true, FrameSyncOn = keepFs };
            else if (presetIdx == 2)
                cfg = new OpenV3PersistConfig { Valid = true, EnableMask = baseMask, FpsMode = keepFps, Deadzone = 0, LandingVal = 2, HighDpiVal = 0x80, MotionSyncOn = false, DownshiftDisabled = true, RestDisabled = true, FrameSyncOn = keepFs };
            else if (presetIdx == 3)
                cfg = new OpenV3PersistConfig { Valid = true, EnableMask = baseMask, FpsMode = keepFps, Deadzone = 0, LandingVal = 0, HighDpiVal = 0x80, MotionSyncOn = false, DownshiftDisabled = true, RestDisabled = true, FrameSyncOn = keepFs };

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
                bool hasRb = (_manifest.Rollback != null && _manifest.Rollback.FileExists);
                _lblFwCheckResult.Text = (found != null)
                    ? string.Format(L("✓ 本地更新包已就绪 (v{0})", "✓ Local firmware package ready (v{0})"), found.Version)
                    : (hasRb
                        ? L("✓ 原厂无损回滚已就绪。如需升级，将雷蛇官方原厂更新器直接拖入窗口即可。", "✓ Stock rollback ready. Drag official stock updater here to upgrade.")
                        : L("请将雷蛇官方原厂更新器 (v1.14.00_r2.exe) 直接拖入本窗口，或点击上方按钮选择文件一键更新。", "Drag official Razer stock updater (v1.14.00_r2.exe) here or click above to update."));
                _lblFwCheckResult.ForeColor = (found != null || hasRb) ? UiTheme.Accent : UiTheme.Warn;
                ShowSelectedReleaseDetails();
            }
            catch { }
        }
        void ShowSelectedReleaseDetails()
        {
            var rel = _cmbReleases.SelectedItem as FirmwareRelease;
            if (rel == null) return;
            var sb = new StringBuilder();
            sb.AppendLine("版本：" + rel.Title); sb.AppendLine("固件项：" + rel.FileName);
            sb.AppendLine("------------------------------------------------------------");
            for (int i = 0; i < rel.Notes.Count; i++) sb.AppendLine("  " + (i + 1) + ". " + rel.Notes[i]);
            _txtChangelog.Text = sb.ToString();
            _lblFwSha.Text = rel.FileExists ? L("✓ 已就绪", "✓ Ready") : L("拖入官方包即可更新", "Drag stock updater");
            _lblFwSha.ForeColor = rel.FileExists ? UiTheme.Accent : UiTheme.Warn;
        }
        void RunImportStockAndBuildVfw() { RunImportStockAndBuildVfw(null); }

        void RunImportStockAndBuildVfw(string droppedStockPath)
        {
            if (_previewMode)
            {
                SetStatus(L("离线预览模式下不执行刷机。", "Disabled in preview mode."), UiTheme.Warn);
                return;
            }
            string stockPath = droppedStockPath;
            if (string.IsNullOrEmpty(stockPath) || !File.Exists(stockPath))
            {
                using (var ofd = new OpenFileDialog
                {
                    Title = L("请选择或直接拖入雷蛇官网下载的 V3 Pro 原厂更新器 (v1.14.00_r2.exe)", "Select or Drag Official Razer V3 Pro Stock Updater (v1.14.00_r2.exe)"),
                    Filter = "Razer Stock Updater (*.exe)|*.exe|All Files (*.*)|*.*"
                })
                {
                    if (ofd.ShowDialog(this) != DialogResult.OK) return;
                    stockPath = ofd.FileName;
                }
            }
            string pickedStock = stockPath;
            RunBgIo(L("正在执行原厂正品硬件白名单校验...", "Verifying genuine V3 Pro hardware..."),
                () => ViperTransport.VerifyGenuineHardwareForFlashing(_zh),
                (res) => {
                    var wl = res as V3HardwareWhitelistResult;
                    if (wl == null || !wl.Passed)
                    {
                        SetStatus(L("⛔ 原厂硬件白名单校验未通过，已拒绝更新！", "⛔ Hardware whitelist failed — update blocked!"), UiTheme.Err);
                        MessageBox.Show(this,
                            wl != null ? wl.BuildReportText(_zh) : L("原厂硬件特征校验失败，已拒绝更新。", "Hardware check failed."),
                            L("⛔ 原厂硬件白名单拦截", "⛔ Hardware Whitelist Blocked"),
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }
                    if (wl.HasWirelessDonglePlugged)
                    {
                        MessageBox.Show(this, L("安全红线拦截：请先拔掉无线接收器，仅保留鼠标 USB 有线直连 (0x00C0) 后再更新固件。", "Unplug wireless dongle first before updating."), L("请先拔掉无线接收器", "Unplug Wireless Dongle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    string rbDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "patched_v3");
                    RunBgIo(L("硬件校验通过，正在准备固件更新程序...", "Hardware verified, preparing firmware updater..."),
                        () => {
                            string tmpFlash, rbPath;
                            V3EmbeddedPatchBuilder.BuildOneShotFlashAndSealRollback(pickedStock, rbDir, out tmpFlash, out rbPath);
                            return new string[] { tmpFlash, rbPath };
                        },
                        (bRes) => {
                            var arr = bRes as string[];
                            CheckFirmwareUpdates(true);
                            if (arr == null || arr.Length != 2) return;
                            string tmpFlashExe = arr[0];
                            string err;
                            if (FirmwareManager.LaunchOneShotTempUpdaterAndShred(tmpFlashExe, (exitCode, elapsedSec) => {
                                try
                                {
                                    ErrorReporter.Log("INFO", string.Format("V3 one-shot updater exited: code={0}, elapsed={1:F1}s", exitCode, elapsedSec));
                                    if (!IsDisposed && IsHandleCreated)
                                    {
                                        BeginInvoke((Action)(() => {
                                            CheckFirmwareUpdates(true);
                                            if (exitCode != 0 || elapsedSec < 2.5)
                                                SetStatus(string.Format(L("⚠ 更新程序提前退出（耗时 {0:F1}s，退出码 {1}），固件可能尚未写入，请重试。", "⚠ Updater exited early ({0:F1}s, code {1}). Firmware may not be flashed."), elapsedSec, exitCode), UiTheme.Warn);
                                            else
                                                SetStatus(L("✓ 固件更新流程已结束！请拔线将底部开关拨 OFF 断电 ≥ 5 秒后重启鼠标。", "✓ Firmware update finished! Power-cycle mouse OFF >= 5s."), UiTheme.Accent);
                                        }));
                                    }
                                }
                                catch { }
                            }, out err))
                            {
                                SetStatus(L("✓ 已启动固件更新程序，请按向导完成更新；完成后请拔线断电 ≥ 5 秒再开机。", "✓ Firmware updater launched. Power-cycle OFF >= 5s after completion."), UiTheme.Accent);
                            }
                            else
                            {
                                SetStatus("✗ " + err, UiTheme.Err);
                            }
                        });
                });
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
            if (!rel.FileExists)
            {
                RunImportStockAndBuildVfw();
                return;
            }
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
                    string targetVer = rel.Version;
                    if (FirmwareManager.LaunchUpdaterElevated(rel, (isCustomFw, exitCode, elapsedSec, srcPath) => {
                        if (!isCustomFw) return;
                        System.Threading.Thread.Sleep(1500);
                        bool upgraded = false;
                        try
                        {
                            var devs = ViperTransport.Discover(_zh);
                            for (int di = 0; di < devs.Count; di++)
                            {
                                using (var tr = new ViperTransport())
                                {
                                    if (!tr.Open(devs[di])) continue;
                                    byte[] o87;
                                    if (tr.MouseCmd(0, 0x87, new byte[4], 4, out o87))
                                    {
                                        string curV = string.Format("{0}.{1:D2}.{2:D2}", o87[0], o87[1], o87[2]);
                                        if (FirmwareManager.CompareVersion(curV, targetVer) >= 0) { upgraded = true; break; }
                                    }
                                }
                            }
                        }
                        catch { }
                        bool shouldPurge = upgraded || (exitCode == 0 && elapsedSec >= 12.0);
                        int purged = shouldPurge ? FirmwareManager.DeleteCustomFirmwareKeepRollback(srcPath) : 0;
                        try
                        {
                            if (!IsDisposed && IsHandleCreated)
                            {
                                BeginInvoke((Action)(() => {
                                    CheckFirmwareUpdates(true);
                                    SetStatus(L("✓ 固件更新程序已关闭，请拔线断电 ≥ 5 秒后重启鼠标并点「刷新」。", "✓ Updater closed. Power-cycle mouse OFF >= 5s and click Scan."), UiTheme.Accent);
                                }));
                            }
                        }
                        catch { }
                    }, out err))
                        SetStatus(L("✓ 已启动固件更新程序，刷完请拔线断电 ≥ 5 秒重启。", "✓ Firmware updater launched."), UiTheme.Accent);
                    else
                        SetStatus("✗ " + err, UiTheme.Err);
                });
        }
        void RunRollbackToStock()
        {
            if (_previewMode || _manifest == null || _manifest.Rollback == null || !_manifest.Rollback.FileExists) { SetStatus(L("本地尚未就绪原厂回滚包（完成一次更新后将自动保留原厂回滚支持）。", "Stock rollback not available yet."), UiTheme.Warn); return; }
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
                    if (MessageBox.Show(this, L("✓ 原厂硬件白名单校验通过！确认一键回滚至 100% 雷蛇原厂 v1.14.00 固件？\n\n将先清空 Flash 0x098000 持久槽，再启动原厂回滚程序（仅刷鼠标，不动接收器）。", "✓ Hardware whitelist passed! Rollback to 100% stock v1.14.00?"), L("一键回滚原厂", "Stock Rollback"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                    if (_snap.Connected && _snap.HookActive) try { _transport.ClearPersistAndRestoreStock(); } catch { }
                    string err;
                    if (FirmwareManager.LaunchUpdaterElevated(_manifest.Rollback, (isCustomFw, exitCode, elapsedSec, srcPath) => {
                        try
                        {
                            ErrorReporter.Log("INFO", string.Format("V3 rollback updater exited: code={0}, elapsed={1:F1}s", exitCode, elapsedSec));
                            if (!IsDisposed && IsHandleCreated)
                            {
                                BeginInvoke((Action)(() => {
                                    if (exitCode != 0 || elapsedSec < 2.5)
                                        SetStatus(string.Format(L("⚠ 回滚程序提前退出（耗时 {0:F1}s，退出码 {1}），请重试。", "⚠ Rollback updater exited early ({0:F1}s, code {1})."), elapsedSec, exitCode), UiTheme.Warn);
                                    else
                                        SetStatus(L("✓ 原厂回滚流程已结束！请拔线断电 ≥ 5 秒重启后再点「刷新」核对版本号。", "✓ Stock rollback finished! Power-cycle OFF >= 5s then click Scan."), UiTheme.Accent);
                                }));
                            }
                        }
                        catch { }
                    }, out err)) SetStatus(L("✓ 已启动原厂 v1.14.00 回滚程序，刷完请拔线断电 ≥ 5 秒重启。", "✓ Stock rollback launched."), UiTheme.Warn);
                    else SetStatus("✗ " + err, UiTheme.Err);
                });
        }
        void RunClearPersistentSensor() { RestoreSensorBaseline(); }
        void EmergencyClearPersistSlot() { RestoreSensorBaseline(); MessageBox.Show(this, L("✓ [Ctrl+Shift+R] 已触发清空 Flash 0x098000 持久槽并秒回原厂！", "✓ Clearing Flash 0x098000 & restoring stock!"), "OpenMouseHub", MessageBoxButtons.OK, MessageBoxIcon.Information); }
        void FinishPageSlideAnimation()
        {
            FluidMotion.Cancel(_pageAnimKey);
            if (_pageAnimTab >= 0 && _pageAnimTab < PAGE_COUNT && _pages[_pageAnimTab] != null && _pageCascade.Count > 0)
            {
                var p = _pages[_pageAnimTab];
                p.SuspendLayout();
                for (int i = 0; i < _pageCascade.Count; i++)
                {
                    var it = _pageCascade[i];
                    if (it.Ctrl != null && !it.Ctrl.IsDisposed) it.Ctrl.Top = it.BaseTop;
                }
                p.ResumeLayout(false);
            }
            _pageCascade.Clear();
            _pageAnimTab = -1;
            _pageAnimElapsed = 0f;
        }

        void StartPageCascadeAnimation(int idx)
        {
            FinishPageSlideAnimation();
            if (idx < 0 || idx >= PAGE_COUNT || _pages[idx] == null) return;
            var p = _pages[idx];
            var list = new List<Control>();
            foreach (Control c in p.Controls) if (c.Visible) list.Add(c);
            if (list.Count == 0) return;
            list.Sort((a, b) => a.Top != b.Top ? a.Top.CompareTo(b.Top) : a.Left.CompareTo(b.Left));

            int startOff = UiTheme.S(22);
            _pageAnimTab = idx;
            _pageAnimElapsed = 0f;
            p.SuspendLayout();
            for (int i = 0; i < list.Count; i++)
            {
                var c = list[i];
                var item = new CascadeCardAnim
                {
                    Ctrl = c,
                    BaseTop = c.Top,
                    Delay = Math.Min(i, 6) * 0.026f,
                    Offset = startOff,
                    Vel = 0f
                };
                c.Top = item.BaseTop + startOff;
                _pageCascade.Add(item);
            }
            p.ResumeLayout(false);

            FluidMotion.Run(_pageAnimKey, dt => {
                if (IsDisposed || _pageAnimTab != idx || _pages[idx] == null || !UiTheme.AnimationsEnabled)
                {
                    FinishPageSlideAnimation();
                    return false;
                }
                _pageAnimElapsed += dt;
                bool anyMoving = false;
                p.SuspendLayout();
                for (int i = 0; i < _pageCascade.Count; i++)
                {
                    var it = _pageCascade[i];
                    if (it.Ctrl == null || it.Ctrl.IsDisposed) continue;
                    if (_pageAnimElapsed < it.Delay) { anyMoving = true; continue; }
                    bool m = FluidMotion.StepSpring(ref it.Offset, ref it.Vel, 0f, 360f, 26f, dt, 0.35f, 1.8f);
                    int targetTop = it.BaseTop + (int)Math.Round(it.Offset);
                    if (it.Ctrl.Top != targetTop) it.Ctrl.Top = targetTop;
                    if (m) anyMoving = true;
                }
                p.ResumeLayout(false);
                if (!anyMoving) { FinishPageSlideAnimation(); return false; }
                return true;
            });
        }

        void AnimateResetWindowBounds()
        {
            WindowState = FormWindowState.Normal;
            Rectangle wa = Screen.FromControl(this).WorkingArea;
            if (wa.Width < 400 || wa.Height < 300) wa = Screen.PrimaryScreen.WorkingArea;
            int minW = Math.Min(Math.Max(640, wa.Width - 24), UiTheme.S(760));
            int minH = Math.Min(Math.Max(460, wa.Height - 24), UiTheme.S(520));
            int targetW = Math.Max(minW, Math.Min(wa.Width - 16, Math.Min((int)(wa.Width * 0.88), UiTheme.S(1200))));
            int targetH = Math.Max(minH, Math.Min(wa.Height - 16, Math.Min((int)(wa.Height * 0.88), UiTheme.S(780))));
            var targetRect = new Rectangle(wa.Left + (wa.Width - targetW) / 2, wa.Top + (wa.Height - targetH) / 2, targetW, targetH);

            if (!UiTheme.AnimationsEnabled || _previewMode || !IsHandleCreated)
            {
                Bounds = targetRect; _prefs.WinWidth = Width; _prefs.WinHeight = Height; _prefs.Save(); DoResponsiveRelayout(false); return;
            }
            _winAnimFrom = Bounds; _winAnimTo = targetRect; _winAnimSw.Restart(); _inSizeMove = true; _winBoundsAnimTimer.Start();
        }

        void StepWindowBoundsAnimation()
        {
            double t = _winAnimSw.ElapsedMilliseconds / 240.0;
            if (t >= 1.0 || !UiTheme.AnimationsEnabled)
            {
                _winBoundsAnimTimer.Stop(); _inSizeMove = false; Bounds = _winAnimTo;
                _prefs.WinWidth = Width; _prefs.WinHeight = Height; _prefs.Save();
                DoResponsiveRelayout(false);
                if (_rawWallpaper != null) RebuildWallpaperCache();
                return;
            }
            double ease = 1.0 - Math.Pow(1.0 - t, 3.0);
            Bounds = new Rectangle(
                _winAnimFrom.X + (int)Math.Round((_winAnimTo.X - _winAnimFrom.X) * ease),
                _winAnimFrom.Y + (int)Math.Round((_winAnimTo.Y - _winAnimFrom.Y) * ease),
                _winAnimFrom.Width + (int)Math.Round((_winAnimTo.Width - _winAnimFrom.Width) * ease),
                _winAnimFrom.Height + (int)Math.Round((_winAnimTo.Height - _winAnimFrom.Height) * ease));
            DoResponsiveRelayout(true);
        }

        void SyncAnimAndVerifyUi()
        {
            bool prev = _loadingUi; _loadingUi = true;
            try
            {
                if (_tglUiAnim != null) _tglUiAnim.SetCheckedSilent(_prefs == null || _prefs.EnableUiAnimations);
                if (_lblVerifiedDevInfo != null)
                {
                    int cnt = _prefs != null ? _prefs.VerifiedDeviceCount() : 0;
                    _lblVerifiedDevInfo.Text = string.Format(
                        L("新机原厂硬件验证保护：已认证 {0} 台正品设备（换新机将自动触发强制验证）",
                          "Genuine Hardware Gate: {0} verified mouse(s) remembered (new mouse triggers mandatory check)"), cnt);
                }
            }
            finally { _loadingUi = prev; }
        }

        void CheckRuntimeNewDeviceGate()
        {
            if (_previewMode || _runtimeGateShowing || _snap == null || !_snap.Connected) return;
            string fp = _snap.DeviceFingerprint;
            if (!string.IsNullOrEmpty(fp) && _prefs != null && _prefs.IsDeviceVerified(fp)) return;

            // ★ 解决无线切回左右脑互搏死循环：
            // 无线接收器下 00:82 可能不透传鼠标本体序列号或返回接收器自身序列号；
            // 若本机已通过有线原厂正品认证，无线模式改用只读原厂特征校验（0B:80==[01,04] + 物理芯片0x59），
            // 正品直接丝滑放行，仅拦截非原厂/异常硬件！有线模式下仍严格逐台核对 00:82 序列号。
            if (_snap.IsWireless && _prefs != null && _prefs.HasAnyVerifiedDevice())
            {
                bool chipBad = (_snap.HookActive && _snap.Sensor != null && _snap.Sensor.Valid &&
                    (_snap.Sensor.HwVerified == 2 || (_snap.Sensor.ProductId != 0 && _snap.Sensor.ProductId != 0x59)));
                if (!chipBad)
                {
                    // 只要有线认证过且当前无线小鼠非异常传感器，静默放行（并记住该无线序列号防下次重复查询）
                    if (!string.IsNullOrEmpty(fp))
                    {
                        _prefs.AddVerifiedDevice(fp);
                        _prefs.Save();
                    }
                    return;
                }
            }

            _runtimeGateShowing = true;
            try
            {
                using (var dlg = new HardwareGateDialog(
                    "ViperConfig 3",
                    "Razer Viper V3 Pro",
                    "PID=0x00C0",
                    _zh ? ViperTransport.FLASH_DISCLAIMER_ZH : ViperTransport.FLASH_DISCLAIMER_EN,
                    _zh,
                    true,
                    "OpenMouseHub.app_icon.png",
                    () => {
                        var wl = ViperTransport.VerifyGenuineHardwareForFlashing(_zh);
                        return new HardwareGateCheckResult
                        {
                            Passed = wl.Passed,
                            HasWirelessDonglePlugged = wl.HasWirelessDonglePlugged,
                            DeviceHash = wl.DetectedDeviceHash,
                            Headline = wl.Headline,
                            ReportText = wl.BuildReportText(_zh)
                        };
                    }))
                {
                    if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(dlg.VerifiedDeviceHash))
                    {
                        _prefs.AddVerifiedDevice(dlg.VerifiedDeviceHash);
                        _prefs.Save();
                        SyncAnimAndVerifyUi();
                        SetStatus(L("✓ 新接入鼠标已通过原厂正品硬件白名单验证！", "✓ New mouse verified against genuine hardware whitelist!"), UiTheme.Accent);
                    }
                    else
                    {
                        _forceRealExit = true;
                        Close();
                    }
                }
            }
            finally { _runtimeGateShowing = false; }
        }

        void SwitchTab(int idx)
        {
            if (idx < 0 || idx >= PAGE_COUNT) return;
            FinishPageSlideAnimation();
            if (_currentTab >= 0 && _currentTab < PAGE_COUNT && _pages[_currentTab] != null)
                _pages[_currentTab].CancelSmoothScroll();
            bool tabChanged = (_currentTab != idx);
            _currentTab = idx;
            for (int i = 0; i < PAGE_COUNT; i++) { _pages[i].Visible = (i == idx); _navBtns[i].IsActive = (i == idx); _navBtns[i].Invalidate(); }
            if (_navBtns[idx] != null)
            {
                _dockIndicatorTargetY = _navBtns[idx].Top;
                if (_dockIndicatorY < 0f || !UiTheme.AnimationsEnabled || !IsHandleCreated)
                {
                    FluidMotion.Cancel(_dockAnimKey);
                    _dockIndicatorY = _dockIndicatorTargetY;
                    _dockIndicatorVel = 0f;
                    if (_dockBar != null) _dockBar.Invalidate();
                }
                else
                {
                    FluidMotion.Run(_dockAnimKey, dt => {
                        if (IsDisposed || _dockBar == null || _dockBar.IsDisposed) return false;
                        bool m = FluidMotion.StepSpring(ref _dockIndicatorY, ref _dockIndicatorVel, _dockIndicatorTargetY, 390f, 26f, dt, 0.35f, 1.5f);
                        _dockBar.Invalidate();
                        return m;
                    });
                }
            }
            DoResponsiveRelayout(true);
            if (_layoutPendingAllPages) DoResponsiveRelayout(false);
            _btnApply.Visible = (idx <= 3);
            if (idx == 5 && _manifest == null) CheckFirmwareUpdates(true);
            EnsureLazyPageLoaded(idx);

            if (tabChanged && UiTheme.AnimationsEnabled && !_previewMode && IsHandleCreated && Visible)
            {
                StartPageCascadeAnimation(idx);
            }
        }
        public void SelectTabForCapture(int idx) { SwitchTab(idx); }
        void ApplyLanguage()
        {
            string[] cz = { "性能", "传感", "曲线", "按键", "实测", "固件", "设置" }, ce = { "Perf", "Sensor", "Curve", "Keys", "8K Lab", "FW", "Settings" };
            for (int i = 0; i < PAGE_COUNT; i++) { _navBtns[i].CaptionText = _zh ? cz[i] : ce[i]; _navBtns[i].Invalidate(); }
            _btnRefresh.Text = _zh ? "刷新" : "Scan"; _btnImport.Text = _zh ? "导入" : "Load"; _btnExport.Text = _zh ? "导出" : "Save"; _btnLang.Text = _zh ? "EN" : "中";
            _hasUnsavedChanges = !_hasUnsavedChanges; MarkDirty(!_hasUnsavedChanges); UpdateHistoryButtons(); UpdateHeroKpi();
        }
        void RebuildAllPagesForLanguage() { int cur = _currentTab; SuspendLayout(); try { for (int i = 0; i < PAGE_COUNT; i++) _pages[i].Controls.Clear(); BuildPagePerformance(_pages[0]); BuildPageSensor(_pages[1]); BuildPageDynamic(_pages[2]); BuildPageKeysAndMacros(_pages[3]); BuildPageLab(_pages[4]); BuildPageFirmware(_pages[5]); BuildPageAppearance(_pages[6]); ApplyLanguage(); BindSnapshotToUi(); UpdateBadges(); CheckFirmwareUpdates(true); SyncWindowsEppUi(); SyncTrayAndStartupUi(); SyncAnimAndVerifyUi(); RebuildTrayContextMenu(); SwitchTab(cur); DoResponsiveRelayout(false); } finally { ResumeLayout(true); } }
        Size MeasureTextSize(string text, Font font) { return string.IsNullOrEmpty(text) ? new Size(0, 16) : TextRenderer.MeasureText(text, font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine); }
        void SizeBadge(Label lbl) { if (lbl == null) return; Size sz = MeasureTextSize(lbl.Text, lbl.Font); int ph = UiTheme.S(8), pv = UiTheme.S(3); lbl.Padding = new Padding(ph, pv, ph, pv); lbl.Size = new Size(sz.Width + ph * 2 + UiTheme.S(10), Math.Max(UiTheme.S(24), sz.Height + pv * 2 + UiTheme.S(2))); }
        void RelayoutChrome()
        {
            int tbH = Math.Max(UiTheme.S(34), MeasureTextSize("ViperConfig 3", Font).Height + UiTheme.S(12));
            if (_titleBar != null) _titleBar.Height = tbH;
            int wbW = UiTheme.S(44);
            if (_winBtnHost != null) _winBtnHost.Width = wbW * 3;
            if (_btnWinMin != null) _btnWinMin.SetBounds(0, 0, wbW, tbH - 1);
            if (_btnWinMax != null) _btnWinMax.SetBounds(wbW, 0, wbW, tbH - 1);
            if (_btnWinClose != null) _btnWinClose.SetBounds(wbW * 2, 0, wbW, tbH - 1);

            int dockW = UiTheme.S(82);
            if (_dockBar != null)
            {
                _dockBar.Width = dockW;
                int padX = UiTheme.S(9);
                int itemW = Math.Max(UiTheme.S(54), dockW - padX * 2);
                int topH = UiTheme.S(46);
                int botH = UiTheme.S(94);
                if (_dockBot != null)
                {
                    _dockBot.Height = botH;
                    int sH = UiTheme.S(50), logH = UiTheme.S(28);
                    if (_btnSponsor != null) _btnSponsor.SetBounds(padX, UiTheme.S(4), itemW, sH);
                    if (_btnBugReport != null) _btnBugReport.SetBounds(padX, UiTheme.S(4) + sH + UiTheme.S(6), itemW, logH);
                }
                if (_dockTopControl != null) _dockTopControl.SetBounds(padX, UiTheme.S(10), itemW, topH);
                int navStartY = UiTheme.S(10) + topH + UiTheme.S(10);
                int availNavH = Math.Max(PAGE_COUNT * UiTheme.S(34), _dockBar.ClientSize.Height - navStartY - botH - UiTheme.S(6));
                int step = Math.Min(UiTheme.S(52), Math.Max(UiTheme.S(36), availNavH / PAGE_COUNT));
                int btnH = Math.Max(UiTheme.S(32), step - UiTheme.S(5));
                for (int i = 0; i < PAGE_COUNT; i++)
                    if (_navBtns[i] != null) _navBtns[i].SetBounds(padX, navStartY + i * step, itemW, btnH);
            }

            int botBarH = Math.Max(UiTheme.S(52), MeasureTextSize("应用当前页修改", _btnApply != null ? _btnApply.Font : Font).Height + UiTheme.S(26));
            if (_botBar != null) _botBar.Height = botBarH;
            int bH = Math.Max(UiTheme.S(34), botBarH - UiTheme.S(18));
            int bY = (botBarH - bH) / 2;
            int undoW = (_btnUndo != null) ? Math.Max(UiTheme.S(82), MeasureTextSize(_btnUndo.Text, _btnUndo.Font).Width + UiTheme.S(20)) : UiTheme.S(84);
            int redoW = (_btnRedo != null) ? Math.Max(UiTheme.S(82), MeasureTextSize(_btnRedo.Text, _btnRedo.Font).Width + UiTheme.S(20)) : UiTheme.S(84);
            int appW  = (_btnApply != null) ? Math.Max(UiTheme.S(168), MeasureTextSize("● 保存修改 (Ctrl+S)", _btnApply.Font).Width + UiTheme.S(28)) : UiTheme.S(176);
            int gap = UiTheme.S(8);
            int wrapW = gap + undoW + gap + redoW + gap + appW + UiTheme.S(14);
            if (_applyWrap != null) _applyWrap.Width = wrapW;
            if (_btnUndo != null) _btnUndo.SetBounds(gap, bY, undoW, bH);
            if (_btnRedo != null) _btnRedo.SetBounds(gap + undoW + gap, bY, redoW, bH);
            if (_btnApply != null) _btnApply.SetBounds(gap + undoW + gap + redoW + gap, bY, appW, bH);

            if (_contentHost != null) _contentHost.Padding = new Padding(UiTheme.S(18), UiTheme.S(14), UiTheme.S(18), UiTheme.S(10));
        }

        void RelayoutHeroBar()
        {
            if (_heroBar == null || IsDisposed) return; int heroW = _heroBar.ClientSize.Width; if (heroW < 300) return;
            SizeBadge(_lblFwBadge); SizeBadge(_lblBatBadge); SizeBadge(_lblHookBadge);
            int padX = UiTheme.S(16), topPad = UiTheme.S(10);
            int row1H = Math.Max(UiTheme.S(30), (_cmbDevices != null ? _cmbDevices.Height + UiTheme.S(2) : UiTheme.S(30)));
            int rightEdge = heroW - UiTheme.S(14);
            if (_pbCat != null)
            {
                int catSz = UiTheme.S(42);
                _pbCat.SetBounds(rightEdge - catSz, topPad, catSz, catSz);
                rightEdge = _pbCat.Left - UiTheme.S(8);
            }

            int btnGap = UiTheme.S(4);
            int langW = (_btnLang != null) ? Math.Max(UiTheme.S(38), MeasureTextSize(_btnLang.Text, _btnLang.Font).Width + UiTheme.S(14)) : UiTheme.S(38);
            int expW  = (_btnExport != null) ? Math.Max(UiTheme.S(48), MeasureTextSize(_btnExport.Text, _btnExport.Font).Width + UiTheme.S(16)) : UiTheme.S(48);
            int impW  = (_btnImport != null) ? Math.Max(UiTheme.S(48), MeasureTextSize(_btnImport.Text, _btnImport.Font).Width + UiTheme.S(16)) : UiTheme.S(48);
            int refW  = (_btnRefresh != null) ? Math.Max(UiTheme.S(48), MeasureTextSize(_btnRefresh.Text, _btnRefresh.Font).Width + UiTheme.S(16)) : UiTheme.S(48);
            int rightClusterW = langW + expW + impW + refW + btnGap * 3 + UiTheme.S(12);

            int x = padX;
            int badgesW = (_lblFwBadge != null ? _lblFwBadge.Width : 0) + (_lblBatBadge != null ? _lblBatBadge.Width : 0) + UiTheme.S(18);
            int titleW = (_lblDeviceTitle != null) ? MeasureTextSize(_lblDeviceTitle.Text, _lblDeviceTitle.Font).Width + UiTheme.S(10) : 0;
            bool compactHero = (rightEdge - padX < rightClusterW + badgesW + UiTheme.S(220));
            bool showTitle = !compactHero && (rightEdge - padX >= rightClusterW + badgesW + titleW + UiTheme.S(200));

            int curR = rightEdge;
            if (!compactHero)
            {
                if (_btnLang != null) { _btnLang.SetBounds(curR - langW, topPad, langW, row1H); curR = _btnLang.Left - btnGap; }
                if (_btnExport != null) { _btnExport.SetBounds(curR - expW, topPad, expW, row1H); curR = _btnExport.Left - btnGap; }
                if (_btnImport != null) { _btnImport.SetBounds(curR - impW, topPad, impW, row1H); curR = _btnImport.Left - btnGap; }
                if (_btnRefresh != null) { _btnRefresh.SetBounds(curR - refW, topPad, refW, row1H); curR = _btnRefresh.Left - UiTheme.S(10); }
            }

            if (_lblDeviceTitle != null)
            {
                _lblDeviceTitle.Visible = showTitle;
                if (showTitle) { _lblDeviceTitle.Location = new Point(x, topPad + Math.Max(0, (row1H - _lblDeviceTitle.Height) / 2)); x = _lblDeviceTitle.Right + UiTheme.S(8); }
            }
            int row1RightLimit = compactHero ? rightEdge : curR;
            int cmbW = Math.Max(UiTheme.S(150), Math.Min(UiTheme.S(290), row1RightLimit - x - badgesW));
            if (_cmbDevices != null) { _cmbDevices.SetBounds(x, topPad + Math.Max(0, (row1H - _cmbDevices.Height) / 2), cmbW, _cmbDevices.Height); x = _cmbDevices.Right + UiTheme.S(8); }
            if (_lblFwBadge != null) { _lblFwBadge.Location = new Point(x, topPad + Math.Max(0, (row1H - _lblFwBadge.Height) / 2)); x = _lblFwBadge.Right + UiTheme.S(6); }
            if (_lblBatBadge != null) { _lblBatBadge.Location = new Point(x, topPad + Math.Max(0, (row1H - _lblBatBadge.Height) / 2)); }

            int nextY = topPad + row1H + UiTheme.S(8);
            if (compactHero)
            {
                int bx = padX;
                if (_btnRefresh != null) { _btnRefresh.SetBounds(bx, nextY, refW, row1H); bx = _btnRefresh.Right + btnGap; }
                if (_btnImport != null) { _btnImport.SetBounds(bx, nextY, impW, row1H); bx = _btnImport.Right + btnGap; }
                if (_btnExport != null) { _btnExport.SetBounds(bx, nextY, expW, row1H); bx = _btnExport.Right + btnGap; }
                if (_btnLang != null) { _btnLang.SetBounds(bx, nextY, langW, row1H); }
                nextY += row1H + UiTheme.S(6);
            }

            int row2H = Math.Max(_lblHookBadge != null ? _lblHookBadge.Height : UiTheme.S(24), MeasureTextSize("KPI", _lblHeroKpi != null ? _lblHeroKpi.Font : Font).Height + UiTheme.S(4));
            if (_lblHookBadge != null) _lblHookBadge.Location = new Point(padX, nextY);
            if (_lblHeroKpi != null)
            {
                int kpiX = (_lblHookBadge != null ? _lblHookBadge.Right : padX) + UiTheme.S(10);
                _lblHeroKpi.SetBounds(kpiX, nextY, Math.Max(UiTheme.S(120), rightEdge - kpiX), row2H);
            }
            _heroBar.Height = nextY + row2H + UiTheme.S(10);
        }

        void DoResponsiveRelayout() { DoResponsiveRelayout(false); }

        void DoResponsiveRelayout(bool onlyCurrentPage)
        {
            if (_contentHost == null || IsDisposed) return;
            FinishPageSlideAnimation();
            UiTheme.DpiScale = _dpiScale > 0.5f ? _dpiScale : 1.0f;
            RelayoutChrome();
            RelayoutHeroBar();
            if (_navBtns[_currentTab] != null)
            {
                _dockIndicatorTargetY = _navBtns[_currentTab].Top;
                _dockIndicatorY = _dockIndicatorTargetY;
                _dockIndicatorVel = 0f;
            }
            if (_toastPill != null && _toastPill.Visible) _toastPill.UpdatePosition();
            int availW = _contentHost.ClientSize.Width - _contentHost.Padding.Horizontal - Math.Max(UiTheme.S(17), SystemInformation.VerticalScrollBarWidth) - UiTheme.S(8);
            int availH = _contentHost.ClientSize.Height - _contentHost.Padding.Vertical;
            if (availW > 240)
            {
                int targetPage = onlyCurrentPage ? _currentTab : -1;
                _layoutPendingAllPages = onlyCurrentPage;
                for (int i = 0; i < PAGE_COUNT; i++)
                {
                    if (targetPage >= 0 && i != targetPage) continue;
                    if (_pages[i] != null) { _pages[i].SuspendLayout(); if (!onlyCurrentPage) _pages[i].AutoScrollPosition = new Point(0, 0); }
                }
                try { RelayoutAllPages(availW, availH, targetPage); }
                finally
                {
                    for (int i = 0; i < PAGE_COUNT; i++)
                    {
                        if (targetPage >= 0 && i != targetPage) continue;
                        if (_pages[i] != null) { _pages[i].ResumeLayout(true); _pages[i].HideHorizontalScrollBar(); }
                    }
                }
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
        void UpdateDpiRowsVisible() { for (int i = 0; i < 5; i++) _dpiRows[i].Visible = (i < _stageCount); bool any = false; for (int i = 0; i < _stageCount; i++) if (_dpiRadios[i].Checked) any = true; if (!any) _dpiRadios[0].Checked = true; UpdateHeroKpi(); if (IsHandleCreated && !_inSizeMove) DoResponsiveRelayout(true); }
        void UpdateDpiSplitUi() { for (int i = 0; i < 5; i++) { _dpiY[i].Enabled = _chkSplitXY.Checked; if (!_chkSplitXY.Checked) _dpiY[i].Value = _dpiX[i].Value; } }
        void SetStatus(string msg, Color color)
        {
            _lblStatus.Text = msg;
            _lblStatus.ForeColor = color;
            if (!_previewMode && !_loadingUi && Visible && _toastPill != null && !string.IsNullOrEmpty(msg))
            {
                bool showToast = msg.StartsWith("✓") || msg.StartsWith("⚠") || msg.StartsWith("✗") || msg.StartsWith("⛔") || msg.StartsWith("⚡")
                              || msg.StartsWith("已选") || msg.StartsWith("已勾选") || msg.StartsWith("已切至");
                if (showToast) _toastPill.ShowToast(msg, color, 2400);
            }
        }
        void UpdateHistoryButtons() { _btnUndo.Enabled = _undoStack.Count > 0; _btnRedo.Enabled = _redoStack.Count > 0; }
        void PushHistory(string desc, DeviceSnapshot before, DeviceSnapshot after) { _undoStack.Push(new HistoryItem { Desc = desc, Before = before, After = after }); _redoStack.Clear(); UpdateHistoryButtons(); }
        void PerformUndo() { if (_undoStack.Count == 0 || _previewMode || !_snap.Connected) return; var it = _undoStack.Pop(); _redoStack.Push(it); RunBgIo(L("正在撤销...", "Undoing..."), () => { string s; _transport.ApplySnapshotDiff(_snap, it.Before, out s); _transport.RefreshSensorOnly(_snap); return s; }, (r) => { BindSnapshotToUi(); UpdateHistoryButtons(); }); }
        void PerformRedo() { if (_redoStack.Count == 0 || _previewMode || !_snap.Connected) return; var it = _redoStack.Pop(); _undoStack.Push(it); RunBgIo(L("正在重做...", "Redoing..."), () => { string s; _transport.ApplySnapshotDiff(_snap, it.After, out s); _transport.RefreshSensorOnly(_snap); return s; }, (r) => { BindSnapshotToUi(); UpdateHistoryButtons(); }); }
        void ExportProfile() { using (var sfd = new SaveFileDialog { Filter = "Viper V3 Profile (*.v3p)|*.v3p", FileName = "viper_v3_pro.v3p" }) { if (sfd.ShowDialog() != DialogResult.OK) return; File.WriteAllText(sfd.FileName, ViperTransport.SerializeProfile(_snap), Encoding.UTF8); SetStatus("✓ 已导出", UiTheme.Accent); } }
        void ImportProfile() { using (var ofd = new OpenFileDialog { Filter = "Viper V3 Profile (*.v3p)|*.v3p" }) { if (ofd.ShowDialog() != DialogResult.OK) return; try { var ld = ViperTransport.ParseProfile(File.ReadAllText(ofd.FileName, Encoding.UTF8)); ld.Connected = _snap.Connected; ld.Pid = _snap.Pid; ld.FirmwareVersion = _snap.FirmwareVersion; ld.HookActive = _snap.HookActive; ld.Sensor = _snap.Sensor; _snap = ld; BindSnapshotToUi(); SetStatus("✓ 已载入配置草稿", UiTheme.Accent); } catch (Exception ex) { SetStatus("导入失败：" + ex.Message, UiTheme.Err); } } }
        void ToggleRawInput(bool enable) { var rid = new RAWINPUTDEVICE[] { new RAWINPUTDEVICE { UsagePage = 0x01, Usage = 0x02, Flags = enable ? 0u : 1u, Target = enable ? Handle : IntPtr.Zero } }; RegisterRawInputDevices(rid, 1, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE))); _lastQpc = 0; if (_rawUiTimer != null) { if (enable) _rawUiTimer.Start(); else _rawUiTimer.Stop(); } }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_ENTERSIZEMOVE) { _inSizeMove = true; }
            else if (m.Msg == WM_EXITSIZEMOVE)
            {
                _inSizeMove = false;
                if (_resizeThrottleTimer != null) _resizeThrottleTimer.Stop();
                if (!IsDisposed) { DoResponsiveRelayout(false); if (_rawWallpaper != null) RebuildWallpaperCache(); Invalidate(); }
            }
            if (m.Msg == WM_DPICHANGED)
            {
                int newDpi = (int)(m.WParam.ToInt64() & 0xFFFF);
                if (newDpi >= 96 && newDpi <= 480)
                {
                    _dpiScale = newDpi / 96.0f;
                    UiTheme.DpiScale = _dpiScale;
                    if (m.LParam != IntPtr.Zero)
                    {
                        var rc = (RECT)Marshal.PtrToStructure(m.LParam, typeof(RECT));
                        int nw = Math.Max(UiTheme.S(760), rc.Right - rc.Left);
                        int nh = Math.Max(UiTheme.S(520), rc.Bottom - rc.Top);
                        Bounds = new Rectangle(rc.Left, rc.Top, nw, nh);
                    }
                    DoResponsiveRelayout();
                    Invalidate(true);
                }
                m.Result = IntPtr.Zero;
                return;
            }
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
        protected override void OnFormClosed(FormClosedEventArgs e) { try { FluidMotion.Cancel(_dockAnimKey); FluidMotion.Cancel(_pageAnimKey); _wakeRetryTimer.Stop(); _hotplugTimer.Stop(); _rawUiTimer.Stop(); ToggleRawInput(false); } catch { } _transport.Dispose(); base.OnFormClosed(e); }
    }
}
