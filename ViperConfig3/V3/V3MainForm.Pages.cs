// ============================================================================
// ViperConfig 3 · Razer Viper V3 Pro 自由响应式流式页面引擎 (Per-Monitor V2)
// 零硬编码 Y 坐标、全自绘控件 DPI 度量、窄窗/高缩放自动折行与单双列无缝切换
// ============================================================================

using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using OpenMouseHub.Core;

namespace OpenMouseHub.V3
{
    public partial class V3MainForm
    {
        const int CARD_W = 1040;
        const int LEFT_COL_W = 592;
        const int RIGHT_COL_X = 608;
        const int RIGHT_COL_W = CARD_W - RIGHT_COL_X;

        CardPanel _cardFreqHub, _cardPresetHub, _cardFrameSync, _cardDpi, _cardLod, _cardPwr, _cardWinEpp;
        CardPanel _cardFeelAdv, _cardAngle, _cardDyn, _cardRaw, _cardBtnsRo, _cardFwCredit, _cardFwCur, _cardFwUpd;
        CardPanel _cardAppTheme, _cardAppBg, _cardAppAlpha, _cardAppTray, _cardAppSys, _cardAppCredit;
        Label _lblUsbRateTitle, _lblScanRateTitle;
        Label _lblSleepTitle, _lblLowBatTitle, _lblDongleLedTitle;
        readonly Label[] _dpiLblX = new Label[5];
        readonly Label[] _dpiLblY = new Label[5];
        Label _lblLodLiftTitle, _lblLodLandTitle;

        // Page 0：刷新率与硬件帧同步
        ToggleSwitch _tglFrameSync;
        Label _lblFrameSyncTitle;
        Button _btnFlashClearQuick, _btnFlashRefreshQuick;
        Label _lblFlashStateBig, _lblFlashSubHint;

        // Page 1：传感页滑轨 + 全部标签引用（供自由流式排版）
        SmoothSlider _sldDeadzone, _sldLanding, _sldHighDpi;
        Label _lblDzTitle, _lblDzDesc, _lblDzVal;
        Label _lblLandTitle, _lblLandDesc, _lblLandVal;
        Label _lblHighDpiTitle, _lblHighDpiDesc, _lblHighDpiVal;
        CheckBox _chkMotionSync;
        Label _lblDbgBank, _lblDbgReg, _lblDbgVal;

        // Page 2：曲线页动态标签
        Label _lblDynModeTitle, _lblDynThreshTitle;

        // Page 5：固件页白名单与本地更新器控件引用
        Label _lblFwCreditNotice, _lblFwDirTitle, _lblFwListTitle;
        Button _btnFwVerifyHw, _btnFwOpenRepo;

        // Page 0 & Page 6 联动的 Windows「提高指针精确度」控件
        ToggleSwitch _tglWinEppPerf, _tglWinEppSys;
        Label _lblWinEppPerf, _lblWinEppSys;
        Button _btnForceOffEppPerf, _btnForceOffEppSys;

        // Page 6：外观设置页全控件引用
        ToggleSwitch _tglAutoAccent;
        Label _lblAutoAccentTitle;
        Button _btnCustomColor, _btnPickBg, _btnClearBg, _btnResetBgTransform, _btnResetWin, _btnAboutMore;
        readonly ThemeSwatchButton[] _themeSwatches = new ThemeSwatchButton[8];
        readonly Button[] _fitModeBtns = new Button[3];
        Label _lblAppBgPath, _lblAppZoomTitle, _lblAppOffXTitle, _lblAppOffYTitle;
        Label _lblAppDimTitle, _lblAppCardTitle, _lblAppBorderAlphaTitle, _lblAppCtlAlphaTitle, _lblAppBorderTitle;
        Label _lblAppDimVal, _lblAppCardVal, _lblAppBorderAlphaVal, _lblAppCtlAlphaVal, _lblAppBorderVal, _lblAppZoomVal, _lblAppOffXVal, _lblAppOffYVal;
        Label _lblAppCreditText;
        SmoothSlider _sldAppDim, _sldAppCard, _sldAppBorderAlpha, _sldAppCtlAlpha, _sldAppBorder, _sldAppZoom, _sldAppOffX, _sldAppOffY;

        // Page 6 右下角系统托盘与 Windows 开机自启控件 + 动画开关与新机验证状态
        ToggleSwitch _tglMinToTray, _tglStartWithWin, _tglStartInTray, _tglUiAnim;
        Label _lblMinToTrayTitle, _lblStartWithWinTitle, _lblStartInTrayTitle, _lblTrayHint, _lblUiAnimTitle, _lblVerifiedDevInfo;
        Button _btnTrayNow, _btnResetVerifiedDevs;

        int MeasureWrappedHeight(string text, Font font, int width, int minH)
        {
            if (string.IsNullOrEmpty(text)) return minH;
            int w = Math.Max(60, width);
            int h = TextRenderer.MeasureText(text, font, new Size(w, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + UiTheme.S(4);
            return Math.Max(minH, h);
        }

        void RelayoutAllPages(int availW, int availH, int onlyPage = -1)
        {
            int w = Math.Max(UiTheme.S(420), availW);
            int pad = UiTheme.S(16);
            int gap = UiTheme.S(14);
            int innerFullW = Math.Max(UiTheme.S(260), w - pad * 2);

            // ================================================================
            // Page 0：宽屏双栏瀑布流 / 窄屏或高缩放自动折叠单列
            // ================================================================
            if (onlyPage < 0 || onlyPage == 0)
            {
            int minLeftW = UiTheme.S(480);
            int minRightW = UiTheme.S(390);
            bool singleCol = (w < minLeftW + gap + minRightW);
            int leftW = singleCol ? w : Math.Max(minLeftW, Math.Min(w - gap - minRightW, (int)(w * 0.56)));
            int rightX = singleCol ? 0 : (leftW + gap);
            int rightW = singleCol ? w : Math.Max(minRightW, w - rightX);

            int leftY = 0;

            // --- Page 0 左栏 Card 1：频率与响应中枢 ---
            if (_cardFreqHub != null)
            {
                _cardFreqHub.Left = 0; _cardFreqHub.Top = leftY; _cardFreqHub.Width = leftW;
                int hdrH = _cardFreqHub.HeaderHeight;
                int freqTitleW;
                using (var fCardTitle = new Font("Microsoft YaHei UI", 10.0f, FontStyle.Bold))
                    freqTitleW = MeasureTextSize(_cardFreqHub.CardTitle, fCardTitle).Width + UiTheme.S(36);
                if (_lblFpsCompare != null)
                {
                    int cmpH = Math.Max(UiTheme.S(22), MeasureTextSize("2000Hz + 16K", _lblFpsCompare.Font).Height + UiTheme.S(4));
                    int cmpW = Math.Max(UiTheme.S(110), leftW - freqTitleW - UiTheme.S(20));
                    _lblFpsCompare.Visible = (leftW - freqTitleW > UiTheme.S(130));
                    _lblFpsCompare.SetBounds(leftW - cmpW - pad, Math.Max(2, (hdrH - cmpH) / 2), cmpW, cmpH);
                }

                int cy = _cardFreqHub.ContentTop;
                int usbLblW = (_lblUsbRateTitle != null) ? MeasureTextSize(_lblUsbRateTitle.Text, _lblUsbRateTitle.Font).Width + UiTheme.S(6) : UiTheme.S(84);
                int scanLblW = (_lblScanRateTitle != null) ? MeasureTextSize(_lblScanRateTitle.Text, _lblScanRateTitle.Font).Width + UiTheme.S(6) : UiTheme.S(84);
                int rLblW = Math.Max(UiTheme.S(82), Math.Max(usbLblW, scanLblW));
                int rBtnH = Math.Max(UiTheme.S(36), MeasureTextSize("8000 Hz", UiTheme.FontPillBold).Height + UiTheme.S(14));
                bool stackLabelAbove = (leftW - pad * 2 - rLblW - UiTheme.S(8) < UiTheme.S(270));
                int rLeft = stackLabelAbove ? pad : (pad + rLblW + UiTheme.S(8));
                int rowAvailW = Math.Max(UiTheme.S(220), leftW - rLeft - pad);
                int lblH = Math.Max(UiTheme.S(20), MeasureTextSize("回报率", Font).Height + UiTheme.S(2));

                if (stackLabelAbove)
                {
                    if (_lblUsbRateTitle != null) _lblUsbRateTitle.SetBounds(pad, cy, leftW - pad * 2, lblH);
                    cy += lblH + UiTheme.S(4);
                }
                else if (_lblUsbRateTitle != null) _lblUsbRateTitle.SetBounds(pad, cy + Math.Max(0, (rBtnH - lblH) / 2), rLblW, lblH);

                if (_ratePillBar != null) _ratePillBar.SetBounds(rLeft, cy, rowAvailW, rBtnH);
                cy += rBtnH + UiTheme.S(10);

                if (stackLabelAbove)
                {
                    if (_lblScanRateTitle != null) _lblScanRateTitle.SetBounds(pad, cy, leftW - pad * 2, lblH);
                    cy += lblH + UiTheme.S(4);
                }
                else if (_lblScanRateTitle != null) _lblScanRateTitle.SetBounds(pad, cy + Math.Max(0, (rBtnH - lblH) / 2), rLblW, lblH);

                if (_scanPillBar != null) _scanPillBar.SetBounds(rLeft, cy, rowAvailW, rBtnH);
                cy += rBtnH + UiTheme.S(8);

                if (_lblFpsHint != null)
                {
                    int hintH = MeasureWrappedHeight(_lblFpsHint.Text, _lblFpsHint.Font, leftW - pad * 2, UiTheme.S(20));
                    _lblFpsHint.SetBounds(pad, cy, Math.Max(UiTheme.S(180), leftW - pad * 2), hintH);
                    cy += hintH;
                }
                _cardFreqHub.Height = cy + UiTheme.S(12);
                leftY = _cardFreqHub.Bottom + gap;
            }

            // --- Page 0 左栏 Card 2：硬件帧同步开关 + Flash 掉电持久化 ---
            if (_cardFrameSync != null)
            {
                _cardFrameSync.Left = 0; _cardFrameSync.Top = leftY; _cardFrameSync.Width = leftW;
                int cy = _cardFrameSync.ContentTop;
                int innerW = Math.Max(UiTheme.S(220), leftW - pad * 2);
                int btnH = Math.Max(UiTheme.S(28), MeasureTextSize("清槽恢复原厂", Font).Height + UiTheme.S(10));
                int tglW = UiTheme.S(46), tglH = UiTheme.S(24);
                int clrW = (_btnFlashClearQuick != null) ? Math.Max(UiTheme.S(104), MeasureTextSize(_btnFlashClearQuick.Text, _btnFlashClearQuick.Font).Width + UiTheme.S(18)) : UiTheme.S(112);
                int refW = (_btnFlashRefreshQuick != null) ? Math.Max(UiTheme.S(74), MeasureTextSize(_btnFlashRefreshQuick.Text, _btnFlashRefreshQuick.Font).Width + UiTheme.S(16)) : UiTheme.S(82);
                int titleMinW = UiTheme.S(170);
                bool wrapBtns = (innerW < tglW + UiTheme.S(10) + titleMinW + UiTheme.S(10) + refW + UiTheme.S(6) + clrW);

                if (_tglFrameSync != null) _tglFrameSync.SetBounds(pad, cy + Math.Max(0, (btnH - tglH) / 2), tglW, tglH);
                int titleL = pad + tglW + UiTheme.S(10);
                if (!wrapBtns)
                {
                    if (_btnFlashClearQuick != null) _btnFlashClearQuick.SetBounds(leftW - pad - clrW, cy, clrW, btnH);
                    if (_btnFlashRefreshQuick != null) _btnFlashRefreshQuick.SetBounds(leftW - pad - clrW - UiTheme.S(6) - refW, cy, refW, btnH);
                    int titleW = Math.Max(UiTheme.S(120), (_btnFlashRefreshQuick != null ? _btnFlashRefreshQuick.Left : leftW - pad) - titleL - UiTheme.S(8));
                    int th = MeasureWrappedHeight(_lblFrameSyncTitle != null ? _lblFrameSyncTitle.Text : "", _lblFrameSyncTitle != null ? _lblFrameSyncTitle.Font : Font, titleW, btnH);
                    if (_lblFrameSyncTitle != null) _lblFrameSyncTitle.SetBounds(titleL, cy, titleW, th);
                    cy += Math.Max(btnH, th) + UiTheme.S(8);
                }
                else
                {
                    int titleW = Math.Max(UiTheme.S(120), leftW - pad - titleL);
                    int th = MeasureWrappedHeight(_lblFrameSyncTitle != null ? _lblFrameSyncTitle.Text : "", _lblFrameSyncTitle != null ? _lblFrameSyncTitle.Font : Font, titleW, tglH);
                    if (_lblFrameSyncTitle != null) _lblFrameSyncTitle.SetBounds(titleL, cy, titleW, th);
                    cy += Math.Max(tglH, th) + UiTheme.S(6);
                    if (_btnFlashRefreshQuick != null) _btnFlashRefreshQuick.SetBounds(pad, cy, refW, btnH);
                    if (_btnFlashClearQuick != null) _btnFlashClearQuick.SetBounds(pad + refW + UiTheme.S(8), cy, clrW, btnH);
                    cy += btnH + UiTheme.S(8);
                }

                if (_lblFlashStateBig != null)
                {
                    int sh = MeasureWrappedHeight(_lblFlashStateBig.Text, _lblFlashStateBig.Font, innerW, UiTheme.S(22));
                    _lblFlashStateBig.SetBounds(pad, cy, innerW, sh);
                    cy += sh + UiTheme.S(4);
                }
                if (_lblFlashSubHint != null)
                {
                    int hh = MeasureWrappedHeight(_lblFlashSubHint.Text, _lblFlashSubHint.Font, innerW, UiTheme.S(20));
                    _lblFlashSubHint.SetBounds(pad, cy, innerW, hh);
                    cy += hh;
                }
                _cardFrameSync.Height = cy + UiTheme.S(12);
                leftY = _cardFrameSync.Bottom + gap;
            }

            // --- Page 0 左栏 Card 3：4 档一键手感组合预设（宽屏 2×2 / 窄屏自动 1×4） ---
            if (_cardPresetHub != null)
            {
                _cardPresetHub.Left = 0; _cardPresetHub.Top = leftY; _cardPresetHub.Width = leftW;
                int cy = _cardPresetHub.ContentTop;
                int innerW = Math.Max(UiTheme.S(200), leftW - pad * 2);
                int pGap = UiTheme.S(10);
                bool oneColPreset = (innerW < UiTheme.S(430));
                int cols = oneColPreset ? 1 : 2;
                int pCardW = oneColPreset ? innerW : (innerW - pGap) / 2;
                int pCardH = UiTheme.S(78);
                for (int i = 0; i < 4; i++)
                    if (_presetBtns[i] != null) pCardH = Math.Max(pCardH, _presetBtns[i].MeasureRecommendedHeight(pCardW));

                for (int i = 0; i < 4; i++)
                {
                    if (_presetBtns[i] == null) continue;
                    int col = i % cols, row = i / cols;
                    _presetBtns[i].SetBounds(pad + col * (pCardW + pGap), cy + row * (pCardH + pGap), pCardW, pCardH);
                }
                int rows = oneColPreset ? 4 : 2;
                _cardPresetHub.Height = cy + rows * pCardH + (rows - 1) * pGap + UiTheme.S(12);
                leftY = _cardPresetHub.Bottom + gap;
            }

            // --- Page 0 右栏（单列时自动接在左栏下方） ---
            int rightY = singleCol ? leftY : 0;

            if (_cardDpi != null)
            {
                _cardDpi.Left = rightX; _cardDpi.Top = rightY; _cardDpi.Width = rightW;
                int cy = _cardDpi.ContentTop;
                int btnH = Math.Max(UiTheme.S(26), (_btnAddStage != null ? MeasureTextSize(_btnAddStage.Text, _btnAddStage.Font).Height + UiTheme.S(10) : UiTheme.S(26)));
                int delW = (_btnDelStage != null) ? Math.Max(UiTheme.S(70), MeasureTextSize(_btnDelStage.Text, _btnDelStage.Font).Width + UiTheme.S(18)) : UiTheme.S(72);
                int addW = (_btnAddStage != null) ? Math.Max(UiTheme.S(70), MeasureTextSize(_btnAddStage.Text, _btnAddStage.Font).Width + UiTheme.S(18)) : UiTheme.S(72);
                if (_chkSplitXY != null) _chkSplitXY.Location = new Point(pad, cy + UiTheme.S(2));
                if (_chkDpiStep1 != null && _chkSplitXY != null) _chkDpiStep1.Location = new Point(_chkSplitXY.Right + UiTheme.S(12), cy + UiTheme.S(2));
                int chkRight = (_chkDpiStep1 != null) ? _chkDpiStep1.Right : UiTheme.S(180);
                int btnTop = (rightW - pad - delW - UiTheme.S(8) - addW < chkRight + UiTheme.S(8))
                    ? (cy + Math.Max(UiTheme.S(24), _chkSplitXY != null ? _chkSplitXY.Height : UiTheme.S(22)) + UiTheme.S(6))
                    : cy;
                if (_btnDelStage != null) _btnDelStage.SetBounds(rightW - pad - delW, btnTop, delW, btnH);
                if (_btnAddStage != null) _btnAddStage.SetBounds(rightW - pad - delW - UiTheme.S(8) - addW, btnTop, addW, btnH);

                cy = Math.Max(_btnDelStage != null ? _btnDelStage.Bottom : cy + btnH, _chkSplitXY != null ? _chkSplitXY.Bottom : cy + UiTheme.S(24)) + UiTheme.S(8);
                int rowW = rightW - pad * 2 + UiTheme.S(4);
                int numH = (_dpiX[0] != null) ? _dpiX[0].Height : UiTheme.S(24);
                int radH = (_dpiRadios[0] != null) ? _dpiRadios[0].Height : UiTheme.S(22);
                int rowH = Math.Max(UiTheme.S(34), Math.Max(numH, radH) + UiTheme.S(8));
                int rowStep = rowH + UiTheme.S(4);
                int radW = (_dpiRadios[0] != null) ? (MeasureTextSize(L("档位5", "S5"), _dpiRadios[0].Font).Width + UiTheme.S(28)) : UiTheme.S(68);
                int lblW = (_dpiLblX[0] != null) ? (MeasureTextSize("X:", _dpiLblX[0].Font).Width + UiTheme.S(4)) : UiTheme.S(22);
                int numW = Math.Max(UiTheme.S(70), Math.Min(UiTheme.S(142), (rowW - radW - lblW * 2 - UiTheme.S(38)) / 2));
                int xLx = UiTheme.S(8) + radW + UiTheme.S(6), xNx = xLx + lblW + UiTheme.S(2), xLy = xNx + numW + UiTheme.S(10), xNy = xLy + lblW + UiTheme.S(2);
                for (int i = 0; i < 5; i++)
                {
                    if (_dpiRows[i] == null) continue;
                    _dpiRows[i].SetBounds(pad - UiTheme.S(2), cy + i * rowStep, rowW, rowH);
                    if (_dpiRadios[i] != null) _dpiRadios[i].SetBounds(UiTheme.S(8), Math.Max(2, (rowH - radH) / 2), radW, radH);
                    if (_dpiLblX[i] != null) { _dpiLblX[i].Left = xLx; _dpiLblX[i].Top = Math.Max(2, (rowH - _dpiLblX[i].Height) / 2); }
                    if (_dpiX[i] != null) { _dpiX[i].Left = xNx; _dpiX[i].Width = numW; _dpiX[i].Top = Math.Max(2, (rowH - numH) / 2); }
                    if (_dpiLblY[i] != null) { _dpiLblY[i].Left = xLy; _dpiLblY[i].Top = Math.Max(2, (rowH - _dpiLblY[i].Height) / 2); }
                    if (_dpiY[i] != null) { _dpiY[i].Left = xNy; _dpiY[i].Width = numW; _dpiY[i].Top = Math.Max(2, (rowH - numH) / 2); }
                }
                int activeStages = Math.Max(1, Math.Min(5, _stageCount));
                _cardDpi.Height = cy + activeStages * rowStep + UiTheme.S(10);
                rightY = _cardDpi.Bottom + gap;
            }

            if (_cardLod != null)
            {
                _cardLod.Left = rightX; _cardLod.Top = rightY; _cardLod.Width = rightW;
                int cy = _cardLod.ContentTop;
                if (_radLodSym != null) _radLodSym.Location = new Point(pad, cy);
                if (_radLodAsym != null && _radLodSym != null) _radLodAsym.Location = new Point(_radLodSym.Right + UiTheme.S(16), cy);
                cy += Math.Max(UiTheme.S(24), _radLodSym != null ? _radLodSym.Height : UiTheme.S(22)) + UiTheme.S(8);

                int titleW = Math.Max(UiTheme.S(64), Math.Max(_lblLodLiftTitle != null ? MeasureTextSize(_lblLodLiftTitle.Text, _lblLodLiftTitle.Font).Width : UiTheme.S(64), _lblLodLandTitle != null ? MeasureTextSize(_lblLodLandTitle.Text, _lblLodLandTitle.Font).Width : UiTheme.S(64)) + UiTheme.S(8));
                Font lodValFont = (_lblLodLiftVal != null) ? _lblLodLiftVal.Font : Font;
                Size valSz = MeasureTextSize(L("26 级 (≈3.0mm)", "Lv.26 (~3.0mm)"), lodValFont);
                int valW = Math.Max(UiTheme.S(120), valSz.Width + UiTheme.S(12));
                int valH = Math.Max(UiTheme.S(22), valSz.Height + UiTheme.S(4));
                int sldH = SmoothSlider.RecommendedHeight(true);
                int lodRowH = Math.Max(sldH, valH) + UiTheme.S(4);
                int sldX = pad + titleW + UiTheme.S(6), valLeft = rightW - pad - valW, sldW = Math.Max(UiTheme.S(76), valLeft - sldX - UiTheme.S(8));

                if (_cmbLodPreset != null) { _cmbLodPreset.Location = new Point(pad, cy); _cmbLodPreset.Width = Math.Min(UiTheme.S(340), Math.Max(UiTheme.S(200), rightW - pad * 2)); }
                if (_lblLodLiftTitle != null) _lblLodLiftTitle.SetBounds(pad, cy + (lodRowH - valH) / 2, titleW, valH);
                if (_sldLodLift != null) _sldLodLift.SetBounds(sldX, cy + (lodRowH - sldH) / 2, sldW, sldH);
                if (_lblLodLiftVal != null) _lblLodLiftVal.SetBounds(valLeft, cy + (lodRowH - valH) / 2, valW, valH);
                cy += lodRowH + UiTheme.S(4);

                if (_lblLodLandTitle != null) _lblLodLandTitle.SetBounds(pad, cy + (lodRowH - valH) / 2, titleW, valH);
                if (_sldLodLand != null) _sldLodLand.SetBounds(sldX, cy + (lodRowH - sldH) / 2, sldW, sldH);
                if (_lblLodLandVal != null) _lblLodLandVal.SetBounds(valLeft, cy + (lodRowH - valH) / 2, valW, valH);
                cy += lodRowH;

                _cardLod.Height = cy + UiTheme.S(10);
                rightY = _cardLod.Bottom + gap;
            }

            if (_cardPwr != null)
            {
                _cardPwr.Left = rightX; _cardPwr.Top = rightY; _cardPwr.Width = rightW;
                int cy = _cardPwr.ContentTop;
                int numH = (_numSleep != null) ? _numSleep.Height : UiTheme.S(24);
                int pwrNumW = UiTheme.S(84);
                if (_lblSleepTitle != null && _numSleep != null)
                {
                    _lblSleepTitle.Location = new Point(pad, cy + Math.Max(0, (numH - _lblSleepTitle.Height) / 2));
                    _numSleep.SetBounds(_lblSleepTitle.Right + UiTheme.S(6), cy, pwrNumW, numH);
                }
                if (_lblLowBatTitle != null && _numLowBat != null && _numSleep != null)
                {
                    int needRight = _numSleep.Right + UiTheme.S(14) + _lblLowBatTitle.Width + UiTheme.S(6) + pwrNumW;
                    if (needRight > rightW - pad)
                    {
                        cy += numH + UiTheme.S(8);
                        _lblLowBatTitle.Location = new Point(pad, cy + Math.Max(0, (numH - _lblLowBatTitle.Height) / 2));
                        _numLowBat.SetBounds(_lblLowBatTitle.Right + UiTheme.S(6), cy, pwrNumW, numH);
                    }
                    else
                    {
                        _lblLowBatTitle.Location = new Point(_numSleep.Right + UiTheme.S(14), cy + Math.Max(0, (numH - _lblLowBatTitle.Height) / 2));
                        _numLowBat.SetBounds(_lblLowBatTitle.Right + UiTheme.S(6), cy, pwrNumW, numH);
                    }
                }
                cy += numH + UiTheme.S(10);
                if (_lblDongleLedTitle != null && _cmbDongleLed != null)
                {
                    _lblDongleLedTitle.Location = new Point(pad, cy + Math.Max(0, (_cmbDongleLed.Height - _lblDongleLedTitle.Height) / 2));
                    _cmbDongleLed.SetBounds(_lblDongleLedTitle.Right + UiTheme.S(8), cy, Math.Max(UiTheme.S(140), rightW - pad - _lblDongleLedTitle.Right - UiTheme.S(8)), _cmbDongleLed.Height);
                    cy += _cmbDongleLed.Height;
                }
                _cardPwr.Height = cy + UiTheme.S(12);
                rightY = _cardPwr.Bottom + gap;
            }

            if (_cardWinEpp != null)
            {
                _cardWinEpp.Left = rightX; _cardWinEpp.Top = rightY; _cardWinEpp.Width = rightW;
                int cy = _cardWinEpp.ContentTop;
                int tglW = UiTheme.S(46), tglH = UiTheme.S(24);
                int btnH = Math.Max(UiTheme.S(28), MeasureTextSize("强行关闭", Font).Height + UiTheme.S(10));
                int forceW = (_btnForceOffEppPerf != null) ? Math.Max(UiTheme.S(84), MeasureTextSize(_btnForceOffEppPerf.Text, _btnForceOffEppPerf.Font).Width + UiTheme.S(18)) : UiTheme.S(86);
                if (_tglWinEppPerf != null) _tglWinEppPerf.SetBounds(rightW - pad - tglW, cy + Math.Max(0, (btnH - tglH) / 2), tglW, tglH);
                if (_btnForceOffEppPerf != null) _btnForceOffEppPerf.SetBounds(rightW - pad - tglW - UiTheme.S(8) - forceW, cy, forceW, btnH);
                int eppRight = (_btnForceOffEppPerf != null && _btnForceOffEppPerf.Visible) ? (_btnForceOffEppPerf.Left - UiTheme.S(8)) : (rightW - pad - tglW - UiTheme.S(8));
                int eppW = Math.Max(UiTheme.S(120), eppRight - pad);
                int eppH = (_lblWinEppPerf != null) ? MeasureWrappedHeight(_lblWinEppPerf.Text, _lblWinEppPerf.Font, eppW, btnH) : btnH;
                if (_lblWinEppPerf != null) _lblWinEppPerf.SetBounds(pad, cy, eppW, eppH);
                _cardWinEpp.Height = cy + Math.Max(btnH, eppH) + UiTheme.S(12);
            }
            } // end Page 0

            // ================================================================
            // Page 1：手感精细调校（全流式 curY 累加 · 零遮盖零切字！）
            // ================================================================
            if (onlyPage < 0 || onlyPage == 1)
            {
            int p1Y = 0;
            if (_cardFeelAdv != null)
            {
                _cardFeelAdv.Left = 0; _cardFeelAdv.Top = p1Y; _cardFeelAdv.Width = w;
                int cy = _cardFeelAdv.ContentTop;
                int btnH = Math.Max(UiTheme.S(28), MeasureTextSize("一键恢复 V3P 原厂基线", Font).Height + UiTheme.S(10));
                int rstW = (_btnRestoreSensor != null) ? Math.Max(UiTheme.S(168), MeasureTextSize(_btnRestoreSensor.Text, _btnRestoreSensor.Font).Width + UiTheme.S(22)) : UiTheme.S(186);
                int devW = (_btnToggleDev != null) ? Math.Max(UiTheme.S(124), MeasureTextSize(_btnToggleDev.Text, _btnToggleDev.Font).Width + UiTheme.S(22)) : 0;
                int btnsTotalW = rstW + (devW > 0 ? devW + UiTheme.S(8) : 0);

                if (innerFullW >= btnsTotalW + UiTheme.S(240))
                {
                    int noticeW = innerFullW - btnsTotalW - UiTheme.S(12);
                    int nh = (_lblHookNotice != null) ? MeasureWrappedHeight(_lblHookNotice.Text, _lblHookNotice.Font, noticeW, btnH) : btnH;
                    if (_lblHookNotice != null) _lblHookNotice.SetBounds(pad, cy, noticeW, nh);
                    if (_btnRestoreSensor != null) _btnRestoreSensor.SetBounds(w - pad - rstW, cy, rstW, btnH);
                    if (_btnToggleDev != null) _btnToggleDev.SetBounds(w - pad - rstW - UiTheme.S(8) - devW, cy, devW, btnH);
                    cy += Math.Max(btnH, nh) + UiTheme.S(10);
                }
                else
                {
                    if (_lblHookNotice != null)
                    {
                        int nh = MeasureWrappedHeight(_lblHookNotice.Text, _lblHookNotice.Font, innerFullW, UiTheme.S(20));
                        _lblHookNotice.SetBounds(pad, cy, innerFullW, nh);
                        cy += nh + UiTheme.S(6);
                    }
                    int bx = pad;
                    if (_btnToggleDev != null) { _btnToggleDev.SetBounds(bx, cy, devW, btnH); bx = _btnToggleDev.Right + UiTheme.S(8); }
                    if (_btnRestoreSensor != null) _btnRestoreSensor.SetBounds(bx, cy, rstW, btnH);
                    cy += btnH + UiTheme.S(10);
                }

                int sldFullH = SmoothSlider.RecommendedHeight(false);
                Action<Label, Label, Label, SmoothSlider> placeSliderBlock = (lblTitle, lblDesc, lblVal, sld) => {
                    int valW = (lblVal != null) ? Math.Max(UiTheme.S(180), MeasureTextSize(lblVal.Text + "   ", lblVal.Font).Width + UiTheme.S(12)) : UiTheme.S(200);
                    valW = Math.Min(valW, innerFullW / 2);
                    int tH = (lblTitle != null) ? Math.Max(UiTheme.S(20), MeasureTextSize(lblTitle.Text, lblTitle.Font).Height + UiTheme.S(2)) : UiTheme.S(20);
                    int tW = (lblTitle != null) ? MeasureTextSize(lblTitle.Text, lblTitle.Font).Width + UiTheme.S(8) : UiTheme.S(80);
                    if (lblTitle != null) lblTitle.SetBounds(pad, cy, tW, tH);
                    if (lblVal != null) lblVal.SetBounds(w - pad - valW, cy, valW, tH);
                    int descAvail = (w - pad - valW) - (pad + tW + UiTheme.S(8));
                    int descNeed = (lblDesc != null) ? MeasureTextSize(lblDesc.Text, lblDesc.Font).Width + UiTheme.S(6) : 0;
                    if (lblDesc != null)
                    {
                        if (descAvail >= descNeed)
                        {
                            lblDesc.SetBounds(pad + tW + UiTheme.S(6), cy + Math.Max(0, (tH - lblDesc.Height) / 2), descAvail, tH);
                            cy += tH + UiTheme.S(4);
                        }
                        else
                        {
                            cy += tH + UiTheme.S(2);
                            int dh = MeasureWrappedHeight(lblDesc.Text, lblDesc.Font, innerFullW, UiTheme.S(18));
                            lblDesc.SetBounds(pad, cy, innerFullW, dh);
                            cy += dh + UiTheme.S(3);
                        }
                    }
                    else cy += tH + UiTheme.S(4);

                    if (sld != null)
                    {
                        sld.SetBounds(pad, cy, innerFullW, sldFullH);
                        cy += sldFullH + UiTheme.S(10);
                    }
                };

                placeSliderBlock(_lblDzTitle, _lblDzDesc, _lblDzVal, _sldDeadzone);
                placeSliderBlock(_lblLandTitle, _lblLandDesc, _lblLandVal, _sldLanding);
                placeSliderBlock(_lblHighDpiTitle, _lblHighDpiDesc, _lblHighDpiVal, _sldHighDpi);

                // 3 个复选框按实测宽度自动横排或折行
                int chkH = Math.Max(UiTheme.S(22), (_chkDisableRest != null ? _chkDisableRest.Height : UiTheme.S(20)) + UiTheme.S(2));
                int wRest = (_chkDisableRest != null) ? MeasureTextSize(_chkDisableRest.Text, _chkDisableRest.Font).Width + UiTheme.S(28) : UiTheme.S(240);
                int wMs   = (_chkMotionSync != null) ? MeasureTextSize(_chkMotionSync.Text, _chkMotionSync.Font).Width + UiTheme.S(28) : UiTheme.S(280);
                if (_chkDisableRest != null) _chkDisableRest.Location = new Point(pad, cy);
                if (_chkMotionSync != null)
                {
                    if (wRest + UiTheme.S(20) + wMs <= innerFullW)
                    {
                        _chkMotionSync.Location = new Point(pad + wRest + UiTheme.S(20), cy);
                        cy += chkH + UiTheme.S(6);
                    }
                    else
                    {
                        cy += chkH + UiTheme.S(6);
                        _chkMotionSync.Location = new Point(pad, cy);
                        cy += chkH + UiTheme.S(6);
                    }
                }
                else cy += chkH + UiTheme.S(6);
                if (_chkDownshift != null)
                {
                    _chkDownshift.Location = new Point(pad, cy);
                    cy += chkH;
                }
                _cardFeelAdv.Height = cy + UiTheme.S(12);
                p1Y = _cardFeelAdv.Bottom + gap;
            }

            if (_cardLiveCheck != null)
            {
                _cardLiveCheck.Left = 0; _cardLiveCheck.Top = p1Y; _cardLiveCheck.Width = w;
                int cy = _cardLiveCheck.ContentTop;
                int btnH = Math.Max(UiTheme.S(32), MeasureTextSize("读回当前传感器实时状态", Font).Height + UiTheme.S(12));
                int copyW = (_btnCopyLiveRegs != null) ? Math.Max(UiTheme.S(92), MeasureTextSize(_btnCopyLiveRegs.Text, _btnCopyLiveRegs.Font).Width + UiTheme.S(22)) : UiTheme.S(96);
                if (_btnReadLiveRegs != null) _btnReadLiveRegs.SetBounds(pad, cy, Math.Max(UiTheme.S(160), innerFullW - copyW - UiTheme.S(10)), btnH);
                if (_btnCopyLiveRegs != null) _btnCopyLiveRegs.SetBounds(w - pad - copyW, cy, copyW, btnH);
                cy += btnH + UiTheme.S(8);

                bool stackCols = (innerFullW < UiTheme.S(560));
                if (!stackCols)
                {
                    int colGap = UiTheme.S(10), colW = (innerFullW - colGap) / 2;
                    int hL = (_lblLiveRegsCol != null) ? Math.Max(UiTheme.S(74), MeasureWrappedHeight(_lblLiveRegsCol.Text, _lblLiveRegsCol.Font, colW - UiTheme.S(16), UiTheme.S(60)) + UiTheme.S(14)) : UiTheme.S(74);
                    int hR = (_lblPersistRegsCol != null) ? Math.Max(UiTheme.S(74), MeasureWrappedHeight(_lblPersistRegsCol.Text, _lblPersistRegsCol.Font, colW - UiTheme.S(16), UiTheme.S(60)) + UiTheme.S(14)) : UiTheme.S(74);
                    int colH = Math.Max(hL, hR);
                    if (_lblLiveRegsCol != null) _lblLiveRegsCol.SetBounds(pad, cy, colW, colH);
                    if (_lblPersistRegsCol != null) _lblPersistRegsCol.SetBounds(pad + colW + colGap, cy, innerFullW - colW - colGap, colH);
                    cy += colH + UiTheme.S(8);
                }
                else
                {
                    if (_lblLiveRegsCol != null)
                    {
                        int hL = Math.Max(UiTheme.S(68), MeasureWrappedHeight(_lblLiveRegsCol.Text, _lblLiveRegsCol.Font, innerFullW - UiTheme.S(16), UiTheme.S(54)) + UiTheme.S(14));
                        _lblLiveRegsCol.SetBounds(pad, cy, innerFullW, hL);
                        cy += hL + UiTheme.S(8);
                    }
                    if (_lblPersistRegsCol != null)
                    {
                        int hR = Math.Max(UiTheme.S(68), MeasureWrappedHeight(_lblPersistRegsCol.Text, _lblPersistRegsCol.Font, innerFullW - UiTheme.S(16), UiTheme.S(54)) + UiTheme.S(14));
                        _lblPersistRegsCol.SetBounds(pad, cy, innerFullW, hR);
                        cy += hR + UiTheme.S(8);
                    }
                }
                if (_lblAsyncSafetyHint != null)
                {
                    int hh = MeasureWrappedHeight(_lblAsyncSafetyHint.Text, _lblAsyncSafetyHint.Font, innerFullW, UiTheme.S(28)) + UiTheme.S(6);
                    _lblAsyncSafetyHint.SetBounds(pad, cy, innerFullW, hh);
                    cy += hh;
                }
                _cardLiveCheck.Height = cy + UiTheme.S(16);
                p1Y = _cardLiveCheck.Bottom + gap;
            }

            if (_cardTel != null)
            {
                _cardTel.Left = 0; _cardTel.Top = p1Y; _cardTel.Width = w;
                int cy = _cardTel.ContentTop;
                if (_lblSensorRegs != null)
                {
                    int rh = MeasureWrappedHeight(_lblSensorRegs.Text, _lblSensorRegs.Font, innerFullW, UiTheme.S(22));
                    _lblSensorRegs.SetBounds(pad, cy, innerFullW, rh);
                    cy += rh;
                }
                _cardTel.Height = cy + UiTheme.S(12);
                if (_cardTel.Visible) p1Y = _cardTel.Bottom + gap;
            }

            if (_cardDbg != null)
            {
                _cardDbg.Left = 0; _cardDbg.Top = p1Y; _cardDbg.Width = w;
                int cy = _cardDbg.ContentTop;
                int ctlH = Math.Max(UiTheme.S(28), (_numDbgBank != null ? _numDbgBank.Height + UiTheme.S(4) : UiTheme.S(28)));
                int x = pad;
                Action<Control, int> flowDbg = (ctl, cw) => {
                    if (ctl == null) return;
                    if (x + cw > w - pad && x > pad) { x = pad; cy += ctlH + UiTheme.S(8); }
                    ctl.SetBounds(x, cy + Math.Max(0, (ctlH - ctl.Height) / 2), cw, ctl.Height);
                    x += cw + UiTheme.S(8);
                };
                if (_lblDbgBank != null) flowDbg(_lblDbgBank, _lblDbgBank.Width);
                if (_numDbgBank != null) flowDbg(_numDbgBank, UiTheme.S(60));
                if (_lblDbgReg != null) flowDbg(_lblDbgReg, _lblDbgReg.Width);
                if (_numDbgReg != null) flowDbg(_numDbgReg, UiTheme.S(68));
                if (_lblDbgVal != null) flowDbg(_lblDbgVal, _lblDbgVal.Width);
                if (_numDbgVal != null) flowDbg(_numDbgVal, UiTheme.S(68));
                if (_btnDbgRead != null) { _btnDbgRead.Height = ctlH; flowDbg(_btnDbgRead, UiTheme.S(70)); }
                if (_chkDbgUnlockWrite != null) flowDbg(_chkDbgUnlockWrite, MeasureTextSize(_chkDbgUnlockWrite.Text, _chkDbgUnlockWrite.Font).Width + UiTheme.S(24));
                if (_btnDbgWrite != null) { _btnDbgWrite.Height = ctlH; flowDbg(_btnDbgWrite, UiTheme.S(70)); }
                if (_lblDbgOut != null) { _lblDbgOut.Height = ctlH; flowDbg(_lblDbgOut, UiTheme.S(180)); }
                _cardDbg.Height = cy + ctlH + UiTheme.S(12);
            }
            } // end Page 1

            // ================================================================
            // Page 2：旋转角度与动态灵敏度曲线（全流式）
            // ================================================================
            if (onlyPage < 0 || onlyPage == 2)
            {
            int p2Y = 0;
            if (_cardAngle != null)
            {
                _cardAngle.Left = 0; _cardAngle.Top = p2Y; _cardAngle.Width = w;
                int cy = _cardAngle.ContentTop;
                int sldH = SmoothSlider.RecommendedHeight(false);
                int zeroW = (_btnAngleZero != null) ? Math.Max(UiTheme.S(104), MeasureTextSize(_btnAngleZero.Text, _btnAngleZero.Font).Width + UiTheme.S(20)) : UiTheme.S(112);
                int valW = UiTheme.S(78);
                int btnH = Math.Max(UiTheme.S(30), MeasureTextSize("归零 0°", Font).Height + UiTheme.S(10));
                int sldW = Math.Max(UiTheme.S(180), innerFullW - zeroW - valW - UiTheme.S(20));
                if (_sldAngle != null) _sldAngle.SetBounds(pad, cy, sldW, sldH);
                if (_lblAngleVal != null) _lblAngleVal.SetBounds(pad + sldW + UiTheme.S(10), cy + Math.Max(0, (sldH - UiTheme.S(32)) / 2), valW, UiTheme.S(32));
                if (_btnAngleZero != null) _btnAngleZero.SetBounds(w - pad - zeroW, cy + Math.Max(0, (sldH - btnH) / 2), zeroW, btnH);
                _cardAngle.Height = cy + sldH + UiTheme.S(10);
                p2Y = _cardAngle.Bottom + gap;
            }
            if (_cardDyn != null)
            {
                _cardDyn.Left = 0; _cardDyn.Top = p2Y; _cardDyn.Width = w;
                int cy = _cardDyn.ContentTop;
                int rowH = Math.Max(UiTheme.S(30), _cmbDynMode != null ? _cmbDynMode.Height + UiTheme.S(2) : UiTheme.S(30));
                int x = pad;
                Action<Control, int> flowDyn = (ctl, cw) => {
                    if (ctl == null) return;
                    if (x + cw > w - pad && x > pad) { x = pad; cy += rowH + UiTheme.S(8); }
                    ctl.SetBounds(x, cy + Math.Max(0, (rowH - ctl.Height) / 2), cw, ctl.Height);
                    x += cw + UiTheme.S(10);
                };
                if (_chkDynEn != null) flowDyn(_chkDynEn, MeasureTextSize(_chkDynEn.Text, _chkDynEn.Font).Width + UiTheme.S(26));
                if (_lblDynModeTitle != null) flowDyn(_lblDynModeTitle, _lblDynModeTitle.Width);
                if (_cmbDynMode != null) flowDyn(_cmbDynMode, UiTheme.S(210));
                if (_lblDynThreshTitle != null) flowDyn(_lblDynThreshTitle, _lblDynThreshTitle.Width);
                if (_numDynThresh != null) flowDyn(_numDynThresh, UiTheme.S(82));
                if (_btnCurveFlat != null)
                {
                    int fw = Math.Max(UiTheme.S(104), MeasureTextSize(_btnCurveFlat.Text, _btnCurveFlat.Font).Width + UiTheme.S(20));
                    _btnCurveFlat.Height = rowH;
                    if (w - pad - fw >= x) _btnCurveFlat.SetBounds(w - pad - fw, cy, fw, rowH);
                    else { cy += rowH + UiTheme.S(8); _btnCurveFlat.SetBounds(pad, cy, fw, rowH); }
                }
                cy += rowH + UiTheme.S(10);
                int canvasH = Math.Max(UiTheme.S(260), availH - p2Y - cy - UiTheme.S(22));
                if (_curveCanvas != null) _curveCanvas.SetBounds(pad, cy, innerFullW, canvasH);
                _cardDyn.Height = cy + canvasH + UiTheme.S(14);
            }
            } // end Page 2

            // ================================================================
            // Page 3：6 键板载 + 软件宏
            // ================================================================
            if (onlyPage < 0 || onlyPage == 3)
                RelayoutKeysAndMacrosPage(w);

            // ================================================================
            // Page 4：实测 + 灵敏度配对 + 按键诊断表（全流式）
            // ================================================================
            if (onlyPage < 0 || onlyPage == 4)
            {
            int p4Y = 0;
            if (_cardRaw != null)
            {
                _cardRaw.Left = 0; _cardRaw.Top = p4Y; _cardRaw.Width = w;
                int cy = _cardRaw.ContentTop;
                int btnH = Math.Max(UiTheme.S(28), MeasureTextSize("清空统计", Font).Height + UiTheme.S(10));
                int rstW = (_btnRawReset != null) ? Math.Max(UiTheme.S(92), MeasureTextSize(_btnRawReset.Text, _btnRawReset.Font).Width + UiTheme.S(20)) : UiTheme.S(100);
                if (_chkRawMeasure != null) _chkRawMeasure.Location = new Point(pad, cy + UiTheme.S(3));
                if (_btnRawReset != null) _btnRawReset.SetBounds(w - pad - rstW, cy, rstW, btnH);
                cy += Math.Max(btnH, _chkRawMeasure != null ? _chkRawMeasure.Height + UiTheme.S(4) : btnH) + UiTheme.S(6);
                if (_lblRawStats != null)
                {
                    int sh = MeasureWrappedHeight(_lblRawStats.Text, _lblRawStats.Font, innerFullW, UiTheme.S(22));
                    _lblRawStats.SetBounds(pad, cy, innerFullW, sh);
                    cy += sh + UiTheme.S(8);
                }
                int graphH = UiTheme.S(168);
                if (_timingGraph != null) { _timingGraph.SetBounds(pad, cy, innerFullW, graphH); cy += graphH; }
                _cardRaw.Height = cy + UiTheme.S(12);
                p4Y = _cardRaw.Bottom + gap;
            }
            if (_cardMatcher != null)
            {
                _cardMatcher.Left = 0; _cardMatcher.Top = p4Y; _cardMatcher.Width = w;
                int cy = _cardMatcher.ContentTop;
                int btnW = (_btnOpenMatcher != null) ? Math.Max(UiTheme.S(172), MeasureTextSize(_btnOpenMatcher.Text, _btnOpenMatcher.Font).Width + UiTheme.S(24)) : UiTheme.S(184);
                int btnH = Math.Max(UiTheme.S(40), MeasureTextSize("打开", Font).Height + UiTheme.S(18));
                if (innerFullW >= btnW + UiTheme.S(220))
                {
                    int hw = innerFullW - btnW - UiTheme.S(14);
                    int hh = (_lblMatcherHint != null) ? MeasureWrappedHeight(_lblMatcherHint.Text, _lblMatcherHint.Font, hw, btnH) : btnH;
                    if (_lblMatcherHint != null) _lblMatcherHint.SetBounds(pad, cy, hw, hh);
                    if (_btnOpenMatcher != null) _btnOpenMatcher.SetBounds(w - pad - btnW, cy + Math.Max(0, (hh - btnH) / 2), btnW, btnH);
                    cy += Math.Max(btnH, hh);
                }
                else
                {
                    if (_lblMatcherHint != null)
                    {
                        int hh = MeasureWrappedHeight(_lblMatcherHint.Text, _lblMatcherHint.Font, innerFullW, UiTheme.S(36));
                        _lblMatcherHint.SetBounds(pad, cy, innerFullW, hh);
                        cy += hh + UiTheme.S(8);
                    }
                    if (_btnOpenMatcher != null) { _btnOpenMatcher.SetBounds(pad, cy, btnW, btnH); cy += btnH; }
                }
                _cardMatcher.Height = cy + UiTheme.S(12);
                p4Y = _cardMatcher.Bottom + gap;
            }
            if (_cardBtnsRo != null)
            {
                _cardBtnsRo.Left = 0; _cardBtnsRo.Top = p4Y; _cardBtnsRo.Width = w;
                int cy = _cardBtnsRo.ContentTop;
                int lvH = UiTheme.S(156);
                if (_lvButtons != null) { _lvButtons.SetBounds(pad, cy, innerFullW, lvH); cy += lvH; }
                _cardBtnsRo.Height = cy + UiTheme.S(12);
            }
            } // end Page 4

            // ================================================================
            // Page 5：固件管理与原厂白名单保护（全流式 · 2×2/4×1 自适应按钮）
            // ================================================================
            if (onlyPage < 0 || onlyPage == 5)
            {
            int p5Y = 0;
            if (_cardFwCredit != null)
            {
                _cardFwCredit.Left = 0; _cardFwCredit.Top = p5Y; _cardFwCredit.Width = w;
                int cy = _cardFwCredit.ContentTop;
                int btnH = Math.Max(UiTheme.S(32), MeasureTextSize("原厂硬件白名单校验", Font).Height + UiTheme.S(12));
                int bw1 = (_btnFwVerifyHw != null) ? Math.Max(UiTheme.S(168), MeasureTextSize(_btnFwVerifyHw.Text, _btnFwVerifyHw.Font).Width + UiTheme.S(24)) : UiTheme.S(174);
                int bw2 = (_btnFwOpenRepo != null) ? Math.Max(UiTheme.S(168), MeasureTextSize(_btnFwOpenRepo.Text, _btnFwOpenRepo.Font).Width + UiTheme.S(24)) : UiTheme.S(174);
                int sideW = Math.Max(bw1, bw2);
                if (innerFullW >= sideW + UiTheme.S(280))
                {
                    int txtW = innerFullW - sideW - UiTheme.S(16);
                    int th = (_lblFwCreditNotice != null) ? MeasureWrappedHeight(_lblFwCreditNotice.Text, _lblFwCreditNotice.Font, txtW, btnH * 2 + UiTheme.S(8)) : (btnH * 2 + UiTheme.S(8));
                    if (_lblFwCreditNotice != null) _lblFwCreditNotice.SetBounds(pad, cy, txtW, th);
                    if (_btnFwVerifyHw != null) _btnFwVerifyHw.SetBounds(w - pad - sideW, cy, sideW, btnH);
                    if (_btnFwOpenRepo != null) _btnFwOpenRepo.SetBounds(w - pad - sideW, cy + btnH + UiTheme.S(8), sideW, btnH);
                    cy += Math.Max(th, btnH * 2 + UiTheme.S(8));
                }
                else
                {
                    if (_lblFwCreditNotice != null)
                    {
                        int th = MeasureWrappedHeight(_lblFwCreditNotice.Text, _lblFwCreditNotice.Font, innerFullW, UiTheme.S(48));
                        _lblFwCreditNotice.SetBounds(pad, cy, innerFullW, th);
                        cy += th + UiTheme.S(8);
                    }
                    if (_btnFwVerifyHw != null) _btnFwVerifyHw.SetBounds(pad, cy, bw1, btnH);
                    if (_btnFwOpenRepo != null) _btnFwOpenRepo.SetBounds(pad + bw1 + UiTheme.S(8), cy, bw2, btnH);
                    cy += btnH;
                }
                _cardFwCredit.Height = cy + UiTheme.S(12);
                p5Y = _cardFwCredit.Bottom + gap;
            }

            if (_cardFwCur != null)
            {
                _cardFwCur.Left = 0; _cardFwCur.Top = p5Y; _cardFwCur.Width = w;
                int cy = _cardFwCur.ContentTop;
                int bigH = (_lblFwCurBig != null) ? Math.Max(UiTheme.S(30), MeasureTextSize("v1.20.01", _lblFwCurBig.Font).Height + UiTheme.S(4)) : UiTheme.S(30);
                int dongleW = (_lblFwDongle != null) ? Math.Max(UiTheme.S(160), MeasureTextSize(_lblFwDongle.Text + "  ", _lblFwDongle.Font).Width + UiTheme.S(10)) : UiTheme.S(180);
                if (innerFullW >= dongleW + UiTheme.S(260))
                {
                    if (_lblFwCurBig != null) _lblFwCurBig.SetBounds(pad, cy, innerFullW - dongleW - UiTheme.S(10), bigH);
                    if (_lblFwDongle != null) _lblFwDongle.SetBounds(w - pad - dongleW, cy + Math.Max(0, (bigH - UiTheme.S(24)) / 2), dongleW, UiTheme.S(24));
                    cy += bigH + UiTheme.S(6);
                }
                else
                {
                    if (_lblFwCurBig != null) { _lblFwCurBig.SetBounds(pad, cy, innerFullW, bigH); cy += bigH + UiTheme.S(4); }
                    if (_lblFwDongle != null) { _lblFwDongle.SetBounds(pad, cy, innerFullW, UiTheme.S(22)); cy += UiTheme.S(24); }
                }
                if (_lblFwConnHint != null)
                {
                    int ch = MeasureWrappedHeight(_lblFwConnHint.Text, _lblFwConnHint.Font, innerFullW, UiTheme.S(22));
                    _lblFwConnHint.SetBounds(pad, cy, innerFullW, ch);
                    cy += ch;
                }
                _cardFwCur.Height = cy + UiTheme.S(12);
                p5Y = _cardFwCur.Bottom + gap;
            }

            if (_cardFwUpd != null)
            {
                _cardFwUpd.Left = 0; _cardFwUpd.Top = p5Y; _cardFwUpd.Width = w;
                int cy = _cardFwUpd.ContentTop;
                if (_lblFwDirTitle != null)
                {
                    int dh = MeasureWrappedHeight(_lblFwDirTitle.Text, _lblFwDirTitle.Font, innerFullW, UiTheme.S(20));
                    _lblFwDirTitle.SetBounds(pad, cy, innerFullW, dh);
                    cy += dh + UiTheme.S(4);
                }
                int btnH = Math.Max(UiTheme.S(30), MeasureTextSize("重新扫描", Font).Height + UiTheme.S(10));
                int wChk = (_btnCheckUpdate != null) ? Math.Max(UiTheme.S(94), MeasureTextSize(_btnCheckUpdate.Text, _btnCheckUpdate.Font).Width + UiTheme.S(20)) : UiTheme.S(100);
                int wImp = (_btnImportStockFw != null) ? Math.Max(UiTheme.S(160), MeasureTextSize(_btnImportStockFw.Text, _btnImportStockFw.Font).Width + UiTheme.S(22)) : UiTheme.S(172);
                int wOff = (_btnOpenOfficial != null) ? Math.Max(UiTheme.S(98), MeasureTextSize(_btnOpenOfficial.Text, _btnOpenOfficial.Font).Width + UiTheme.S(20)) : UiTheme.S(106);
                int txtH = (_txtManifestUrl != null) ? Math.Max(btnH, _txtManifestUrl.Height) : btnH;
                if (innerFullW >= wChk + wImp + wOff + UiTheme.S(210))
                {
                    int tw = innerFullW - wChk - wImp - wOff - UiTheme.S(24);
                    if (_txtManifestUrl != null) _txtManifestUrl.SetBounds(pad, cy + Math.Max(0, (btnH - _txtManifestUrl.Height) / 2), tw, _txtManifestUrl.Height);
                    if (_btnCheckUpdate != null) _btnCheckUpdate.SetBounds(pad + tw + UiTheme.S(8), cy, wChk, btnH);
                    if (_btnImportStockFw != null) _btnImportStockFw.SetBounds(pad + tw + UiTheme.S(8) + wChk + UiTheme.S(8), cy, wImp, btnH);
                    if (_btnOpenOfficial != null) _btnOpenOfficial.SetBounds(w - pad - wOff, cy, wOff, btnH);
                    cy += Math.Max(btnH, txtH) + UiTheme.S(8);
                }
                else
                {
                    if (_txtManifestUrl != null) { _txtManifestUrl.SetBounds(pad, cy, innerFullW, _txtManifestUrl.Height); cy += _txtManifestUrl.Height + UiTheme.S(6); }
                    if (_btnImportStockFw != null) _btnImportStockFw.SetBounds(pad, cy, Math.Min(innerFullW, wImp), btnH);
                    if (_btnCheckUpdate != null && pad + wImp + UiTheme.S(8) + wChk <= w - pad)
                    {
                        _btnCheckUpdate.SetBounds(pad + wImp + UiTheme.S(8), cy, wChk, btnH);
                        if (_btnOpenOfficial != null && pad + wImp + wChk + UiTheme.S(16) + wOff <= w - pad)
                            _btnOpenOfficial.SetBounds(pad + wImp + wChk + UiTheme.S(16), cy, wOff, btnH);
                        else if (_btnOpenOfficial != null)
                        {
                            cy += btnH + UiTheme.S(6);
                            _btnOpenOfficial.SetBounds(pad, cy, wOff, btnH);
                        }
                    }
                    else
                    {
                        cy += btnH + UiTheme.S(6);
                        if (_btnCheckUpdate != null) _btnCheckUpdate.SetBounds(pad, cy, wChk, btnH);
                        if (_btnOpenOfficial != null) _btnOpenOfficial.SetBounds(pad + wChk + UiTheme.S(8), cy, wOff, btnH);
                    }
                    cy += btnH + UiTheme.S(8);
                }

                if (_lblFwCheckResult != null)
                {
                    int rh = MeasureWrappedHeight(_lblFwCheckResult.Text, _lblFwCheckResult.Font, innerFullW, UiTheme.S(22));
                    _lblFwCheckResult.SetBounds(pad, cy, innerFullW, rh);
                    cy += rh + UiTheme.S(8);
                }

                int listTitleW = (_lblFwListTitle != null) ? MeasureTextSize(_lblFwListTitle.Text, _lblFwListTitle.Font).Width + UiTheme.S(8) : UiTheme.S(100);
                int shaW = (_lblFwSha != null) ? Math.Max(UiTheme.S(120), MeasureTextSize("✓ 本地文件就绪  ", _lblFwSha.Font).Width + UiTheme.S(10)) : UiTheme.S(130);
                int cmbH = (_cmbReleases != null) ? _cmbReleases.Height : UiTheme.S(28);
                if (innerFullW >= listTitleW + shaW + UiTheme.S(200))
                {
                    if (_lblFwListTitle != null) _lblFwListTitle.SetBounds(pad, cy + Math.Max(0, (cmbH - _lblFwListTitle.Height) / 2), listTitleW, _lblFwListTitle.Height);
                    int cw = innerFullW - listTitleW - shaW - UiTheme.S(16);
                    if (_cmbReleases != null) _cmbReleases.SetBounds(pad + listTitleW + UiTheme.S(6), cy, cw, cmbH);
                    if (_lblFwSha != null) _lblFwSha.SetBounds(w - pad - shaW, cy + Math.Max(0, (cmbH - UiTheme.S(22)) / 2), shaW, UiTheme.S(22));
                    cy += cmbH + UiTheme.S(10);
                }
                else
                {
                    if (_lblFwListTitle != null) { _lblFwListTitle.SetBounds(pad, cy, innerFullW, UiTheme.S(20)); cy += UiTheme.S(22); }
                    if (_cmbReleases != null) { _cmbReleases.SetBounds(pad, cy, innerFullW, cmbH); cy += cmbH + UiTheme.S(4); }
                    if (_lblFwSha != null) { _lblFwSha.SetBounds(pad, cy, innerFullW, UiTheme.S(20)); cy += UiTheme.S(24); }
                }

                int logH = UiTheme.S(162);
                if (_txtChangelog != null) { _txtChangelog.SetBounds(pad, cy, innerFullW, logH); cy += logH + UiTheme.S(12); }

                Button[] fwBtns = new[] { _btnDoUpdate, _btnDoRollback, _btnClearPersist, _btnCleanTemp };
                int fwBtnH = Math.Max(UiTheme.S(38), MeasureTextSize("启动所选固件更新器", Font).Height + UiTheme.S(16));
                int fwBtnGap = UiTheme.S(10);
                bool twoByTwo = (innerFullW < UiTheme.S(620));
                if (!twoByTwo)
                {
                    int fwBtnW = (innerFullW - fwBtnGap * 3) / 4;
                    for (int bi = 0; bi < 4; bi++)
                        if (fwBtns[bi] != null)
                        {
                            int bx = pad + bi * (fwBtnW + fwBtnGap);
                            int bw = (bi == 3) ? (w - pad - bx) : fwBtnW;
                            fwBtns[bi].SetBounds(bx, cy, bw, fwBtnH);
                        }
                    cy += fwBtnH + UiTheme.S(10);
                }
                else
                {
                    int fwBtnW = (innerFullW - fwBtnGap) / 2;
                    for (int bi = 0; bi < 4; bi++)
                        if (fwBtns[bi] != null)
                            fwBtns[bi].SetBounds(pad + (bi % 2) * (fwBtnW + fwBtnGap), cy + (bi / 2) * (fwBtnH + fwBtnGap), fwBtnW, fwBtnH);
                    cy += fwBtnH * 2 + fwBtnGap + UiTheme.S(10);
                }

                if (_lblFwFlashWarn != null)
                {
                    int wh = MeasureWrappedHeight(_lblFwFlashWarn.Text, _lblFwFlashWarn.Font, innerFullW, UiTheme.S(24));
                    _lblFwFlashWarn.SetBounds(pad, cy, innerFullW, wh);
                    cy += wh;
                }
                _cardFwUpd.Height = cy + UiTheme.S(12);
            }
            } // end Page 5

            // ================================================================
            // Page 6：外观与系统设置（全流式 · 宽双列/窄单列）
            // ================================================================
            if (onlyPage < 0 || onlyPage == 6)
            {
            int p6Y = 0;
            if (_cardAppTheme != null)
            {
                _cardAppTheme.Left = 0; _cardAppTheme.Top = p6Y; _cardAppTheme.Width = w;
                int cy = _cardAppTheme.ContentTop;
                int tglW = UiTheme.S(46), tglH = UiTheme.S(24);
                int btnH = Math.Max(UiTheme.S(28), MeasureTextSize("自定义取色...", Font).Height + UiTheme.S(10));
                int ccW = (_btnCustomColor != null) ? Math.Max(UiTheme.S(118), MeasureTextSize(_btnCustomColor.Text, _btnCustomColor.Font).Width + UiTheme.S(22)) : UiTheme.S(124);
                if (_tglAutoAccent != null) _tglAutoAccent.SetBounds(pad, cy + Math.Max(0, (btnH - tglH) / 2), tglW, tglH);
                if (_lblAutoAccentTitle != null) _lblAutoAccentTitle.Location = new Point(pad + tglW + UiTheme.S(10), cy + Math.Max(0, (btnH - _lblAutoAccentTitle.Height) / 2));
                if (_btnCustomColor != null) _btnCustomColor.SetBounds(w - pad - ccW, cy, ccW, btnH);
                cy += btnH + UiTheme.S(10);

                int swCols = (innerFullW < UiTheme.S(480)) ? 2 : 4;
                int swGap = UiTheme.S(10);
                int swW = (innerFullW - swGap * (swCols - 1)) / swCols;
                int swH = UiTheme.S(40);
                for (int i = 0; i < 8; i++)
                    if (_themeSwatches[i] != null)
                        _themeSwatches[i].SetBounds(pad + (i % swCols) * (swW + swGap), cy + (i / swCols) * (swH + UiTheme.S(8)), swW, swH);
                int swRows = (8 + swCols - 1) / swCols;
                _cardAppTheme.Height = cy + swRows * swH + (swRows - 1) * UiTheme.S(8) + UiTheme.S(12);
                p6Y = _cardAppTheme.Bottom + gap;
            }

            bool setSingleCol = (w < UiTheme.S(780));
            int setHalfW = setSingleCol ? w : (w - gap) / 2;
            int bgH = 0, alH = 0;

            if (_cardAppBg != null)
            {
                _cardAppBg.Left = 0; _cardAppBg.Top = p6Y; _cardAppBg.Width = setHalfW;
                int innerW = Math.Max(UiTheme.S(180), setHalfW - pad * 2);
                int cy = _cardAppBg.ContentTop;
                int btnH = Math.Max(UiTheme.S(30), MeasureTextSize("选择壁纸", Font).Height + UiTheme.S(10));
                int w1 = (_btnPickBg != null) ? Math.Max(UiTheme.S(96), MeasureTextSize(_btnPickBg.Text, _btnPickBg.Font).Width + UiTheme.S(18)) : UiTheme.S(104);
                int w2 = (_btnClearBg != null) ? Math.Max(UiTheme.S(64), MeasureTextSize(_btnClearBg.Text, _btnClearBg.Font).Width + UiTheme.S(18)) : UiTheme.S(72);
                int w3 = (_btnResetBgTransform != null) ? Math.Max(UiTheme.S(86), MeasureTextSize(_btnResetBgTransform.Text, _btnResetBgTransform.Font).Width + UiTheme.S(18)) : UiTheme.S(92);
                int bx = pad;
                if (_btnPickBg != null) { _btnPickBg.SetBounds(bx, cy, w1, btnH); bx = _btnPickBg.Right + UiTheme.S(8); }
                if (_btnClearBg != null) { _btnClearBg.SetBounds(bx, cy, w2, btnH); bx = _btnClearBg.Right + UiTheme.S(8); }
                if (_btnResetBgTransform != null)
                {
                    if (bx + w3 > setHalfW - pad) { cy += btnH + UiTheme.S(6); bx = pad; }
                    _btnResetBgTransform.SetBounds(bx, cy, w3, btnH);
                }
                cy += btnH + UiTheme.S(8);
                if (_lblAppBgPath != null)
                {
                    int ph = Math.Max(UiTheme.S(18), MeasureTextSize("Bg", _lblAppBgPath.Font).Height + UiTheme.S(2));
                    _lblAppBgPath.SetBounds(pad, cy, innerW, ph);
                    cy += ph + UiTheme.S(10);
                }
                int fGap = UiTheme.S(6);
                int fBtnW = Math.Max(UiTheme.S(64), (innerW - fGap * 2) / 3);
                for (int i = 0; i < 3; i++)
                    if (_fitModeBtns[i] != null) _fitModeBtns[i].SetBounds(pad + i * (fBtnW + fGap), cy, fBtnW, btnH);
                cy += btnH + UiTheme.S(12);

                int sldH = SmoothSlider.RecommendedHeight(true);
                int lblH = Math.Max(UiTheme.S(18), MeasureTextSize("图像缩放", Font).Height + UiTheme.S(2));
                if (_lblAppZoomTitle != null) _lblAppZoomTitle.Location = new Point(pad, cy);
                if (_lblAppZoomVal != null) _lblAppZoomVal.SetBounds(setHalfW - pad - UiTheme.S(90), cy, UiTheme.S(90), lblH);
                cy += lblH + UiTheme.S(2);
                if (_sldAppZoom != null) { _sldAppZoom.SetBounds(pad, cy, innerW, sldH); cy += sldH + UiTheme.S(10); }

                int subHalf = Math.Max(UiTheme.S(80), (innerW - UiTheme.S(14)) / 2);
                int rxOff = pad + subHalf + UiTheme.S(14);
                if (_lblAppOffXTitle != null) _lblAppOffXTitle.Location = new Point(pad, cy);
                if (_lblAppOffXVal != null) _lblAppOffXVal.SetBounds(pad + subHalf - UiTheme.S(64), cy, UiTheme.S(64), lblH);
                if (_lblAppOffYTitle != null) _lblAppOffYTitle.Location = new Point(rxOff, cy);
                if (_lblAppOffYVal != null) _lblAppOffYVal.SetBounds(rxOff + subHalf - UiTheme.S(64), cy, UiTheme.S(64), lblH);
                cy += lblH + UiTheme.S(2);
                if (_sldAppOffX != null) _sldAppOffX.SetBounds(pad, cy, subHalf, sldH);
                if (_sldAppOffY != null) _sldAppOffY.SetBounds(rxOff, cy, subHalf, sldH);
                cy += sldH;
                bgH = cy + UiTheme.S(12);
                _cardAppBg.Height = bgH;
            }

            if (_cardAppAlpha != null)
            {
                int ax = setSingleCol ? 0 : (setHalfW + gap);
                int ay = setSingleCol && _cardAppBg != null ? (_cardAppBg.Bottom + gap) : p6Y;
                int aw = setSingleCol ? w : (w - ax);
                _cardAppAlpha.Left = ax; _cardAppAlpha.Top = ay; _cardAppAlpha.Width = aw;
                int innerW = Math.Max(UiTheme.S(180), aw - pad * 2);
                int cy = _cardAppAlpha.ContentTop;
                int sldH = Math.Max(UiTheme.S(22), SmoothSlider.RecommendedHeight(true) - UiTheme.S(4));
                int lblH = Math.Max(UiTheme.S(18), MeasureTextSize("透明度", Font).Height + UiTheme.S(2));
                Action<Label, Label, SmoothSlider> placeAlpha = (lt, lv, sl) => {
                    if (lt != null) lt.Location = new Point(pad, cy);
                    if (lv != null) lv.SetBounds(aw - pad - UiTheme.S(80), cy, UiTheme.S(80), lblH);
                    cy += lblH + UiTheme.S(2);
                    if (sl != null) { sl.SetBounds(pad, cy, innerW, sldH); cy += sldH + UiTheme.S(6); }
                };
                placeAlpha(_lblAppDimTitle, _lblAppDimVal, _sldAppDim);
                placeAlpha(_lblAppCardTitle, _lblAppCardVal, _sldAppCard);
                placeAlpha(_lblAppBorderAlphaTitle, _lblAppBorderAlphaVal, _sldAppBorderAlpha);
                placeAlpha(_lblAppCtlAlphaTitle, _lblAppCtlAlphaVal, _sldAppCtlAlpha);
                placeAlpha(_lblAppBorderTitle, _lblAppBorderVal, _sldAppBorder);
                alH = cy + UiTheme.S(8);
                _cardAppAlpha.Height = alH;
            }

            if (!setSingleCol && _cardAppBg != null && _cardAppAlpha != null)
            {
                int unifiedH = Math.Max(bgH, alH);
                _cardAppBg.Height = unifiedH;
                _cardAppAlpha.Height = unifiedH;
            }

            int sysTop = Math.Max(_cardAppBg != null ? _cardAppBg.Bottom : p6Y, _cardAppAlpha != null ? _cardAppAlpha.Bottom : p6Y) + gap;
            if (_cardAppTray != null)
            {
                _cardAppTray.Left = 0; _cardAppTray.Top = sysTop; _cardAppTray.Width = w;
                int cy = _cardAppTray.ContentTop;
                int tglW = UiTheme.S(46), tglH = UiTheme.S(24);
                int btnH = Math.Max(UiTheme.S(28), MeasureTextSize("立即收进托盘", Font).Height + UiTheme.S(10));
                int trayNowW = (_btnTrayNow != null) ? Math.Max(UiTheme.S(112), MeasureTextSize(_btnTrayNow.Text, _btnTrayNow.Font).Width + UiTheme.S(22)) : UiTheme.S(120);

                if (_tglMinToTray != null) _tglMinToTray.SetBounds(pad, cy + Math.Max(0, (btnH - tglH) / 2), tglW, tglH);
                int row1TxtW = Math.Max(UiTheme.S(160), w - pad * 2 - tglW - UiTheme.S(10) - trayNowW - UiTheme.S(10));
                int row1H = (_lblMinToTrayTitle != null) ? MeasureWrappedHeight(_lblMinToTrayTitle.Text, _lblMinToTrayTitle.Font, row1TxtW, btnH) : btnH;
                if (_lblMinToTrayTitle != null) _lblMinToTrayTitle.SetBounds(pad + tglW + UiTheme.S(10), cy, row1TxtW, row1H);
                if (_btnTrayNow != null) _btnTrayNow.SetBounds(w - pad - trayNowW, cy + Math.Max(0, (row1H - btnH) / 2), trayNowW, btnH);
                cy += Math.Max(btnH, row1H) + UiTheme.S(10);

                if (_tglStartWithWin != null) _tglStartWithWin.SetBounds(pad, cy, tglW, tglH);
                int fullRowTxtW = Math.Max(UiTheme.S(180), w - pad * 2 - tglW - UiTheme.S(10));
                int row2H = (_lblStartWithWinTitle != null) ? MeasureWrappedHeight(_lblStartWithWinTitle.Text, _lblStartWithWinTitle.Font, fullRowTxtW, tglH) : tglH;
                if (_lblStartWithWinTitle != null) _lblStartWithWinTitle.SetBounds(pad + tglW + UiTheme.S(10), cy, fullRowTxtW, row2H);
                cy += Math.Max(tglH, row2H) + UiTheme.S(10);

                if (_tglStartInTray != null) _tglStartInTray.SetBounds(pad, cy, tglW, tglH);
                int row3H = (_lblStartInTrayTitle != null) ? MeasureWrappedHeight(_lblStartInTrayTitle.Text, _lblStartInTrayTitle.Font, fullRowTxtW, tglH) : tglH;
                if (_lblStartInTrayTitle != null) _lblStartInTrayTitle.SetBounds(pad + tglW + UiTheme.S(10), cy, fullRowTxtW, row3H);
                cy += Math.Max(tglH, row3H) + UiTheme.S(8);

                if (_lblTrayHint != null)
                {
                    int hh = MeasureWrappedHeight(_lblTrayHint.Text, _lblTrayHint.Font, innerFullW, UiTheme.S(18));
                    _lblTrayHint.SetBounds(pad, cy, innerFullW, hh);
                    cy += hh;
                }
                _cardAppTray.Height = cy + UiTheme.S(12);
                sysTop = _cardAppTray.Bottom + gap;
            }

            if (_cardAppSys != null)
            {
                _cardAppSys.Left = 0; _cardAppSys.Top = sysTop; _cardAppSys.Width = w;
                int cy = _cardAppSys.ContentTop;
                int tglW = UiTheme.S(46), tglH = UiTheme.S(24);
                int btnH = Math.Max(UiTheme.S(28), MeasureTextSize("强行关闭加速", Font).Height + UiTheme.S(10));
                int forceW = (_btnForceOffEppSys != null) ? Math.Max(UiTheme.S(116), MeasureTextSize(_btnForceOffEppSys.Text, _btnForceOffEppSys.Font).Width + UiTheme.S(22)) : UiTheme.S(124);
                if (_tglWinEppSys != null) _tglWinEppSys.SetBounds(w - pad - tglW, cy + Math.Max(0, (btnH - tglH) / 2), tglW, tglH);
                if (_btnForceOffEppSys != null) _btnForceOffEppSys.SetBounds(w - pad - tglW - UiTheme.S(10) - forceW, cy, forceW, btnH);
                int txtW = Math.Max(UiTheme.S(160), (_btnForceOffEppSys != null && _btnForceOffEppSys.Visible ? _btnForceOffEppSys.Left : (w - pad - tglW)) - pad - UiTheme.S(10));
                int txtH = (_lblWinEppSys != null) ? MeasureWrappedHeight(_lblWinEppSys.Text, _lblWinEppSys.Font, txtW, btnH) : btnH;
                if (_lblWinEppSys != null) _lblWinEppSys.SetBounds(pad, cy, txtW, txtH);
                cy += Math.Max(btnH, txtH) + UiTheme.S(10);

                if (_tglUiAnim != null) _tglUiAnim.SetBounds(pad, cy + Math.Max(0, (btnH - tglH) / 2), tglW, tglH);
                int animTxtW = Math.Max(UiTheme.S(180), w - pad * 2 - tglW - UiTheme.S(10));
                int animTxtH = (_lblUiAnimTitle != null) ? MeasureWrappedHeight(_lblUiAnimTitle.Text, _lblUiAnimTitle.Font, animTxtW, btnH) : btnH;
                if (_lblUiAnimTitle != null) _lblUiAnimTitle.SetBounds(pad + tglW + UiTheme.S(10), cy, animTxtW, animTxtH);
                cy += Math.Max(btnH, animTxtH) + UiTheme.S(10);

                int rvW = (_btnResetVerifiedDevs != null) ? Math.Max(UiTheme.S(142), MeasureTextSize(_btnResetVerifiedDevs.Text, _btnResetVerifiedDevs.Font).Width + UiTheme.S(22)) : UiTheme.S(156);
                if (innerFullW >= rvW + UiTheme.S(240))
                {
                    int vw = innerFullW - rvW - UiTheme.S(10);
                    int vh = (_lblVerifiedDevInfo != null) ? MeasureWrappedHeight(_lblVerifiedDevInfo.Text, _lblVerifiedDevInfo.Font, vw, btnH) : btnH;
                    if (_lblVerifiedDevInfo != null) _lblVerifiedDevInfo.SetBounds(pad, cy, vw, vh);
                    if (_btnResetVerifiedDevs != null) _btnResetVerifiedDevs.SetBounds(w - pad - rvW, cy + Math.Max(0, (vh - btnH) / 2), rvW, btnH);
                    cy += Math.Max(btnH, vh) + UiTheme.S(10);
                }
                else
                {
                    if (_lblVerifiedDevInfo != null)
                    {
                        int vh = MeasureWrappedHeight(_lblVerifiedDevInfo.Text, _lblVerifiedDevInfo.Font, innerFullW, UiTheme.S(22));
                        _lblVerifiedDevInfo.SetBounds(pad, cy, innerFullW, vh);
                        cy += vh + UiTheme.S(6);
                    }
                    if (_btnResetVerifiedDevs != null) { _btnResetVerifiedDevs.SetBounds(pad, cy, rvW, btnH); cy += btnH + UiTheme.S(10); }
                }

                if (_btnResetWin != null)
                {
                    int rw = Math.Max(UiTheme.S(172), MeasureTextSize(_btnResetWin.Text, _btnResetWin.Font).Width + UiTheme.S(24));
                    _btnResetWin.SetBounds(pad, cy, rw, btnH);
                    cy += btnH;
                }
                _cardAppSys.Height = cy + UiTheme.S(12);
                sysTop = _cardAppSys.Bottom + gap;
            }

            if (_cardAppCredit != null)
            {
                _cardAppCredit.Left = 0; _cardAppCredit.Top = sysTop; _cardAppCredit.Width = w;
                int cy = _cardAppCredit.ContentTop;
                int btnH = Math.Max(UiTheme.S(32), MeasureTextSize("查看致谢与原仓链接", Font).Height + UiTheme.S(12));
                int btnW = (_btnAboutMore != null) ? Math.Max(UiTheme.S(164), MeasureTextSize(_btnAboutMore.Text, _btnAboutMore.Font).Width + UiTheme.S(24)) : UiTheme.S(172);
                if (innerFullW >= btnW + UiTheme.S(260))
                {
                    int tw = innerFullW - btnW - UiTheme.S(14);
                    int th = (_lblAppCreditText != null) ? MeasureWrappedHeight(_lblAppCreditText.Text, _lblAppCreditText.Font, tw, btnH) : btnH;
                    if (_lblAppCreditText != null) _lblAppCreditText.SetBounds(pad, cy, tw, th);
                    if (_btnAboutMore != null) _btnAboutMore.SetBounds(w - pad - btnW, cy + Math.Max(0, (th - btnH) / 2), btnW, btnH);
                    cy += Math.Max(th, btnH);
                }
                else
                {
                    if (_lblAppCreditText != null)
                    {
                        int th = MeasureWrappedHeight(_lblAppCreditText.Text, _lblAppCreditText.Font, innerFullW, UiTheme.S(36));
                        _lblAppCreditText.SetBounds(pad, cy, innerFullW, th);
                        cy += th + UiTheme.S(8);
                    }
                    if (_btnAboutMore != null) { _btnAboutMore.SetBounds(pad, cy, btnW, btnH); cy += btnH; }
                }
                _cardAppCredit.Height = cy + UiTheme.S(12);
            }
            } // end Page 6
        }

        void ApplyExpertModeVisibility()
        {
            if (_btnToggleDev != null) _btnToggleDev.Visible = true;
            DoResponsiveRelayout();
        }

        // ====================================================================
        // Page 0 · 性能总览
        // ====================================================================
        void BuildPagePerformance(Panel p)
        {
            p.AutoScroll = true;

            _cardFreqHub = new CardPanel { Location = new Point(0, 0), Size = new Size(LEFT_COL_W, 152), CardTitle = L("频率与响应中枢", "Frequency & Response Hub"), CardSubtitle = "" };
            _lblFpsCompare = new Label { Location = new Point(LEFT_COL_W - 290, 12), Size = new Size(274, 20), ForeColor = UiTheme.Cyan, Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleRight };
            _cardFreqHub.Controls.Add(_lblFpsCompare);

            _lblUsbRateTitle = new Label { Text = L("回报率", "Polling Rate"), Location = new Point(16, 54), Size = new Size(86, 20), ForeColor = UiTheme.Muted, Font = new Font("Microsoft YaHei UI", 8.3f, FontStyle.Bold) };
            _lblScanRateTitle = new Label { Text = L("传感器刷新率", "Sensor Refresh"), Location = new Point(16, 98), Size = new Size(86, 20), ForeColor = UiTheme.Muted, Font = new Font("Microsoft YaHei UI", 8.3f, FontStyle.Bold) };
            _cardFreqHub.Controls.AddRange(new Control[] { _lblUsbRateTitle, _lblScanRateTitle });

            _ratePillBar = new FluidPillBar { Location = new Point(108, 48), Size = new Size(354, 36) };
            _ratePillBar.AttachToolTip(_tips);
            _ratePillBar.SetItems(new[] { "1000 Hz", "2000 Hz", "4000 Hz", "8000 Hz" });
            _ratePillBar.ItemClicked += (idx) => { if (idx >= 0 && idx < _rateVals.Length) OnUsbRatePicked(_rateVals[idx]); };
            _cardFreqHub.Controls.Add(_ratePillBar);

            _scanPillBar = new FluidPillBar { Location = new Point(108, 92), Size = new Size(354, 36) };
            _scanPillBar.AttachToolTip(_tips);
            _scanPillBar.SetItems(new[] { L("原厂动态", "Dynamic"), "13K", "16K", "20K" });
            _scanPillBar.ItemClicked += (idx) => { if (idx >= 0 && idx < 4) OnScanButtonClicked(idx); };
            _cardFreqHub.Controls.Add(_scanPillBar);
            _lblFpsHint = new Label { Location = new Point(16, 132), Size = new Size(LEFT_COL_W - 32, 20), ForeColor = UiTheme.Dim, Font = new Font("Microsoft YaHei UI", 8.0f) };
            _cardFreqHub.Controls.Add(_lblFpsHint);
            p.Controls.Add(_cardFreqHub);

            _cardFrameSync = new CardPanel { Location = new Point(0, 166), Size = new Size(LEFT_COL_W, 136), CardTitle = L("硬件帧同步 & 掉电持久化 (OpenV3 v1.20.01)", "Hardware Frame Sync & Flash Persist (OpenV3)"), CardSubtitle = "" };
            _tglFrameSync = new ToggleSwitch { Location = new Point(16, 48), Size = new Size(46, 24), Checked = false };
            _tglFrameSync.CheckedChanged += (s, e) => {
                if (_loadingUi) return;
                MarkDirty(true);
                SyncFrameSyncGuardUi();
                SetStatus(_tglFrameSync.Checked
                    ? L("已勾选「开启硬件帧同步」（无线 1K/2K/4K/8K + 16K 闭环锁相，传感页 MotionSync/休眠已自动锁定防冲突），点右下角「保存修改」生效！", "HW Frame Sync enabled (1K–8K + 16K lock) — click Save to persist to Flash!")
                    : L("已勾选「关闭硬件帧同步」（自由异步高刷模式），点右下角「保存修改」生效。", "HW Frame Sync disabled — click Save to apply."), UiTheme.Warn);
            };
            _lblFrameSyncTitle = new Label { Text = L("开启硬件帧同步（支持 2K+16K / 4K+16K / 8K+16K 自动锁相）", "Enable Hardware Frame Sync (Auto 1K–8K Lock)"), Location = new Point(72, 50), Size = new Size(280, 22), ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold) };
            _btnFlashRefreshQuick = MakeMiniBtn(L("读遥测", "Sync Info"), new Point(LEFT_COL_W - 226, 46), 80); _btnFlashRefreshQuick.Height = 28;
            _btnFlashRefreshQuick.Click += (s, e) => RunSideBySideRegReadback();
            _btnFlashClearQuick = MakeMiniBtn(L("清槽恢复原厂", "Clear & Stock"), new Point(LEFT_COL_W - 138, 46), 122); _btnFlashClearQuick.Height = 28;
            _btnFlashClearQuick.BackColor = UiTheme.WarnSoft; _btnFlashClearQuick.ForeColor = UiTheme.Warn; _btnFlashClearQuick.FlatAppearance.BorderColor = UiTheme.Warn;
            _btnFlashClearQuick.Click += (s, e) => RestoreSensorBaseline();
            _lblFlashStateBig = new Label { Text = L("等待连接 Viper V3 Pro...", "Waiting for Viper V3 Pro..."), Location = new Point(16, 82), Size = new Size(LEFT_COL_W - 32, 22), ForeColor = UiTheme.Muted, Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold) };
            _lblFlashSubHint = new Label { Text = L("像 V4 Pro 一样零参数全自动锁相：硬件定时捕获传感器帧脉冲，消除异步拍频抖动，断电重启自动生效。", "Zero-tuning hardware phase lock like V4 Pro; eliminates beat jitter and persists across reboots."), Location = new Point(16, 106), Size = new Size(LEFT_COL_W - 32, 20), ForeColor = UiTheme.Dim, Font = new Font("Microsoft YaHei UI", 7.9f) };
            _cardFrameSync.Controls.AddRange(new Control[] { _tglFrameSync, _lblFrameSyncTitle, _btnFlashRefreshQuick, _btnFlashClearQuick, _lblFlashStateBig, _lblFlashSubHint });
            p.Controls.Add(_cardFrameSync);

            _cardPresetHub = new CardPanel
            {
                Location = new Point(0, 316), Size = new Size(LEFT_COL_W, 218),
                CardTitle = L("一键手感组合预设", "One-Click Feel Presets"),
                CardSubtitle = L("仅组合死区与落地平滑（保留当前刷新率）· 写入 Flash 断电保留", "Combines Deadzone & Landing (keeps refresh rate) · Flash persistent")
            };
            string[] pTitles = {
                L("① V3P 原厂均衡 (清槽)", "① V3P Stock Balanced"),
                L("② V3P 经典跟手", "② V3P Crisp Aim"),
                L("③ 零死区微平滑", "③ Zero-DZ Crisp"),
                L("④ 零阻尼极限裸感", "④ Zero-Damp Raw")
            };
            string[] pBadges = { L("原厂", "Stock"), L("推荐", "Best"), L("进阶", "Crisp"), L("极限", "Raw") };
            string[] pSubs = {
                L("清空 Flash 槽 · 死区 32 + 平滑 2\n100% 恢复雷蛇出厂 Focus Pro 35K 调教", "Clear Flash · DZ 32 + Smooth 2\nPure factory Focus Pro 35K feel"),
                L("死区 32 + 平滑 2（保留当前刷新率）\n关 MotionSync · 保持原厂高DPI/关降档", "DZ 32 + Smooth 2 (keeps FPS)\nMSync OFF · Stock High-DPI / Downshift OFF"),
                L("死区 0 + 平滑 2（与 V4P 预设③对齐）\n零起手门槛 · V3P 经典极脆抬放防抖", "DZ 0 + Smooth 2 (matches V4P #3)\nInstant start · Micro landing guard"),
                L("死区 0 + 平滑 0（与 V4P 预设④对齐）\n死区与落地平滑全关 · 纯粹原始手感", "DZ 0 + Smooth 0 (matches V4P #4)\nAll landing/DZ damping OFF · Pure raw")
            };
            Color[] pCols = { UiTheme.Muted, UiTheme.Accent, UiTheme.Cyan, UiTheme.Warn };
            int pCardW = (LEFT_COL_W - 32 - 12) / 2, pCardH = 74;
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                var card = new QuickPresetCard
                {
                    Location = new Point(16 + (i % 2) * (pCardW + 12), 50 + (i / 2) * (pCardH + 10)), Size = new Size(pCardW, pCardH),
                    TitleText = pTitles[i], BadgeText = pBadges[i], ActiveTagText = L("生效中", "ACTIVE"), SubText = pSubs[i], Accent = pCols[i], Enabled = false
                };
                card.Click += (s, e) => ApplyQuickPresetClick(idx);
                _presetBtns[i] = card; _cardPresetHub.Controls.Add(card);
            }
            p.Controls.Add(_cardPresetHub);

            var cDpi = new CardPanel { Location = new Point(RIGHT_COL_X, 0), Size = new Size(RIGHT_COL_W, 272), CardTitle = L("板载 DPI 档位", "Onboard DPI Stages"), CardSubtitle = L("100 – 35,000 · Focus Pro 35K · 1-DPI 步进", "100 – 35,000 · 1-DPI Step") };
            _cardDpi = cDpi;
            _chkSplitXY = new CheckBox { Text = L("独立 X/Y", "Split X/Y"), Location = new Point(16, 48), AutoSize = true, ForeColor = UiTheme.Muted };
            _chkSplitXY.CheckedChanged += (s, e) => UpdateDpiSplitUi();
            _chkDpiStep1 = new CheckBox { Text = L("1 步进", "1-Step"), Location = new Point(108, 48), AutoSize = true, ForeColor = UiTheme.Accent, Font = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Bold) };
            _chkDpiStep1.CheckedChanged += (s, e) => { int inc = _chkDpiStep1.Checked ? 1 : 50; for (int k = 0; k < 5; k++) { if (_dpiX[k] != null) _dpiX[k].Increment = inc; if (_dpiY[k] != null) _dpiY[k].Increment = inc; } };
            _btnAddStage = MakeMiniBtn(L("+ 增档", "+ Add"), new Point(RIGHT_COL_W - 166, 44), 72); _btnAddStage.Height = 26;
            _btnDelStage = MakeMiniBtn(L("- 删档", "- Del"), new Point(RIGHT_COL_W - 88, 44), 72); _btnDelStage.Height = 26;
            _btnAddStage.Click += (s, e) => { if (_stageCount < 5) { _stageCount++; UpdateDpiRowsVisible(); } };
            _btnDelStage.Click += (s, e) => { if (_stageCount > 1) { _stageCount--; UpdateDpiRowsVisible(); } };
            cDpi.Controls.AddRange(new Control[] { _chkSplitXY, _chkDpiStep1, _btnAddStage, _btnDelStage });
            int[] defDpi = new[] { 400, 800, 1600, 3200, 6400 };
            for (int i = 0; i < 5; i++)
            {
                int idx = i;
                var row = new Panel { Location = new Point(14, 80 + i * 36), Size = new Size(RIGHT_COL_W - 28, 32), BackColor = UiTheme.Bg };
                var rad = new RadioButton { Text = L("档位", "S") + (i + 1), Location = new Point(10, 6), Width = 66, ForeColor = UiTheme.Text, Checked = (i == 0) };
                rad.CheckedChanged += (s, e) => { if (rad.Checked) { for (int j = 0; j < 5; j++) if (j != idx) _dpiRadios[j].Checked = false; UpdateHeroKpi(); } };
                var lx = new Label { Text = "X:", Location = new Point(84, 7), AutoSize = true, ForeColor = UiTheme.Muted };
                var nx = MakeNum(100, ViperTransport.DPI_MAX, defDpi[i], 50, new Point(106, 4), 104);
                var ly = new Label { Text = "Y:", Location = new Point(226, 7), AutoSize = true, ForeColor = UiTheme.Muted };
                var ny = MakeNum(100, ViperTransport.DPI_MAX, defDpi[i], 50, new Point(248, 4), 104);
                nx.ValueChanged += (s, e) => { if (!_loadingUi && !_chkSplitXY.Checked) ny.Value = nx.Value; UpdateHeroKpi(); if (!_loadingUi) MarkDirty(true); };
                row.Controls.AddRange(new Control[] { rad, lx, nx, ly, ny });
                _dpiRadios[i] = rad; _dpiLblX[i] = lx; _dpiLblY[i] = ly; _dpiX[i] = nx; _dpiY[i] = ny; _dpiRows[i] = row;
                cDpi.Controls.Add(row);
            }
            p.Controls.Add(cDpi);

            var cLod = new CardPanel { Location = new Point(RIGHT_COL_X, 286), Size = new Size(RIGHT_COL_W, 148), CardTitle = L("抬起落地高度 (LOD)", "Lift-Off & Landing (LOD)"), CardSubtitle = L("26 级非对称精调", "26-level Asym") };
            _cardLod = cLod;
            _radLodSym = new RadioButton { Text = L("对称 3 档", "Symmetric"), Location = new Point(16, 48), AutoSize = true, ForeColor = UiTheme.Text };
            _radLodAsym = new RadioButton { Text = L("非对称 26 级", "Asymmetric"), Location = new Point(126, 48), AutoSize = true, ForeColor = UiTheme.Text, Checked = true };
            _cmbLodPreset = new DarkComboBox { Location = new Point(16, 86), Width = 240 };
            _cmbLodPreset.Items.AddRange(new object[] { L("低 (~1mm)", "Low (~1mm)"), L("中 (~2mm)", "Med (~2mm)"), L("高 (~3mm)", "High (~3mm)") });
            _cmbLodPreset.SelectedIndex = 1;
            _lblLodLiftTitle = new Label { Text = L("抬升断开", "Lift-Off"), Location = new Point(16, 82), Size = new Size(64, 20), ForeColor = UiTheme.Muted };
            _sldLodLift = new SmoothSlider { Location = new Point(82, 76), Size = new Size(206, 30), Minimum = 2, Maximum = 26, Compact = true, Accent = UiTheme.Accent }; _sldLodLift.SetValueImmediate(11);
            _lblLodLiftVal = new Label { Text = "11", Location = new Point(294, 82), Size = new Size(124, 20), ForeColor = UiTheme.Accent, Font = new Font("Microsoft YaHei UI", 8.4f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleRight };
            _lblLodLandTitle = new Label { Text = L("落回恢复", "Landing"), Location = new Point(16, 114), Size = new Size(64, 20), ForeColor = UiTheme.Muted };
            _sldLodLand = new SmoothSlider { Location = new Point(82, 108), Size = new Size(206, 30), Minimum = 1, Maximum = 25, Compact = true, Accent = UiTheme.Cyan }; _sldLodLand.SetValueImmediate(3);
            _lblLodLandVal = new Label { Text = "3", Location = new Point(294, 114), Size = new Size(124, 20), ForeColor = UiTheme.Cyan, Font = new Font("Microsoft YaHei UI", 8.4f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleRight };
            Action updateLodLabels = () => {
                _lblLodLiftVal.Text = string.Format(L("{0} 级 (≈{1:0.0}mm)", "Lv.{0} (~{1:0.0}mm)"), _sldLodLift.Value, 0.8 + (_sldLodLift.Value - 1) * 0.088);
                _lblLodLandVal.Text = string.Format(L("{0} 级 (≈{1:0.0}mm)", "Lv.{0} (~{1:0.0}mm)"), _sldLodLand.Value, 0.8 + (_sldLodLand.Value - 1) * 0.088);
                UpdateHeroKpi();
            };
            _sldLodLift.ValueChanged += (s, e) => { if (_sldLodLand.Value >= _sldLodLift.Value) _sldLodLand.Value = _sldLodLift.Value - 1; updateLodLabels(); if (!_loadingUi) MarkDirty(true); };
            _sldLodLand.ValueChanged += (s, e) => { if (_sldLodLand.Value >= _sldLodLift.Value) _sldLodLift.Value = Math.Min(26, _sldLodLand.Value + 1); updateLodLabels(); if (!_loadingUi) MarkDirty(true); };
            updateLodLabels();
            Action syncLodVis = () => { bool a = _radLodAsym.Checked; _cmbLodPreset.Visible = !a; _lblLodLiftTitle.Visible = _sldLodLift.Visible = _lblLodLiftVal.Visible = _lblLodLandTitle.Visible = _sldLodLand.Visible = _lblLodLandVal.Visible = a; };
            _radLodSym.CheckedChanged += (s, e) => syncLodVis(); _radLodAsym.CheckedChanged += (s, e) => syncLodVis(); syncLodVis();
            cLod.Controls.AddRange(new Control[] { _radLodSym, _radLodAsym, _cmbLodPreset, _lblLodLiftTitle, _sldLodLift, _lblLodLiftVal, _lblLodLandTitle, _sldLodLand, _lblLodLandVal });
            p.Controls.Add(cLod);

            var cPwr = new CardPanel { Location = new Point(RIGHT_COL_X, 448), Size = new Size(RIGHT_COL_W, 120), CardTitle = L("电源与接收器灯效", "Power & Dongle LED"), CardSubtitle = L("V3 Pro 单 LED 指示灯", "Single Dongle LED") };
            _cardPwr = cPwr;
            _lblSleepTitle = new Label { Text = L("休眠(秒):", "Sleep(s):"), Location = new Point(16, 51), AutoSize = true, ForeColor = UiTheme.Muted };
            _numSleep = MakeNum(0, 65535, 300, 60, new Point(84, 48), 86);
            _lblLowBatTitle = new Label { Text = L("低电(%):", "LowBat(%):"), Location = new Point(190, 51), AutoSize = true, ForeColor = UiTheme.Muted };
            _numLowBat = MakeNum(5, 100, 15, 5, new Point(260, 48), 80);
            _lblDongleLedTitle = new Label { Text = L("接收器灯:", "Dongle LED:"), Location = new Point(16, 86), AutoSize = true, ForeColor = UiTheme.Muted };
            _cmbDongleLed = new DarkComboBox { Location = new Point(92, 82), Width = RIGHT_COL_W - 108 };
            _cmbDongleLed.Items.AddRange(new object[] { L("0 · 默认 / 关闭", "0 · Default / Off"), L("1 · 连接状态", "1 · Connection"), L("2 · 电池电量", "2 · Battery"), L("3 · 仅低电警示", "3 · Low Battery") });
            _cmbDongleLed.SelectedIndex = 1; _cmbDongleLed.SelectedIndexChanged += (s, e) => { if (!_loadingUi) MarkDirty(true); };
            cPwr.Controls.AddRange(new Control[] { _lblSleepTitle, _numSleep, _lblLowBatTitle, _numLowBat, _lblDongleLedTitle, _cmbDongleLed });
            p.Controls.Add(cPwr);

            _cardWinEpp = new CardPanel { Location = new Point(RIGHT_COL_X, 580), Size = new Size(RIGHT_COL_W, 88), CardTitle = L("Windows 提高指针精确度", "Windows Pointer Precision"), CardSubtitle = L("建议强行关闭 · 1:1 原始定位", "Strongly recommend OFF") };
            _lblWinEppPerf = new Label { Location = new Point(16, 48), Size = new Size(RIGHT_COL_W - 176, 32), Font = new Font("Microsoft YaHei UI", 8.2f, FontStyle.Bold), ForeColor = UiTheme.Muted };
            _btnForceOffEppPerf = MakeMiniBtn(L("强行关闭", "Force OFF"), new Point(RIGHT_COL_W - 154, 48), 86); _btnForceOffEppPerf.Height = 28;
            _btnForceOffEppPerf.BackColor = UiTheme.ErrSoft; _btnForceOffEppPerf.ForeColor = UiTheme.Err; _btnForceOffEppPerf.FlatAppearance.BorderColor = UiTheme.Err;
            _btnForceOffEppPerf.Click += (s, e) => SetWindowsPointerPrecision(false);
            _tglWinEppPerf = new ToggleSwitch { Location = new Point(RIGHT_COL_W - 60, 51), OnColor = UiTheme.Err };
            _tglWinEppPerf.CheckedChanged += (s, e) => { if (!_loadingUi) SetWindowsPointerPrecision(_tglWinEppPerf.Checked); };
            _cardWinEpp.Controls.AddRange(new Control[] { _lblWinEppPerf, _btnForceOffEppPerf, _tglWinEppPerf });
            p.Controls.Add(_cardWinEpp);
        }

        // ====================================================================
        // Page 1 · 手感精细调校
        // ====================================================================
        void BuildPageSensor(Panel p)
        {
            p.AutoScroll = true;

            var cAdv = new CardPanel
            {
                Location = new Point(0, 0), Size = new Size(CARD_W, 382),
                CardTitle = L("手感精细调校（与 V4P 同刻度区间 · 板载掉电持久化）", "Fine Feel Tuning (V3P/V4P Unified Scale · Flash Persist)"),
                CardSubtitle = L("点击下方预设刻度文字可直接吸附，改完点右下角「应用」单包写入 Flash 0x098000 掉电永久保存", "Click any preset marker to snap · Click Apply to save permanently to Flash")
            };
            _cardFeelAdv = cAdv;

            _lblHookNotice = new Label { Location = new Point(16, 48), Size = new Size(CARD_W - 380, 20), ForeColor = UiTheme.Warn, UseMnemonic = false, Font = new Font("Microsoft YaHei UI", 8.4f) };
            _btnToggleDev = MakeMiniBtn(L("高级 / 寄存器 ▾", "Dev Regs ▾"), new Point(CARD_W - 348, 44), 132); _btnToggleDev.Height = 28; _btnToggleDev.ForeColor = UiTheme.Muted;
            _btnToggleDev.Click += (s, e) => {
                _showDevRegs = !_showDevRegs;
                if (_cardTel != null) _cardTel.Visible = _showDevRegs;
                if (_cardDbg != null) _cardDbg.Visible = _showDevRegs;
                _btnToggleDev.Text = _showDevRegs ? L("收起寄存器 ▴", "Hide Regs ▴") : L("高级 / 寄存器 ▾", "Dev Regs ▾");
                DoResponsiveRelayout();
            };
            _btnRestoreSensor = MakeMiniBtn(L("一键恢复 V3P 原厂基线", "Restore V3P Baseline"), new Point(CARD_W - 206, 44), 190); _btnRestoreSensor.Height = 28;
            _btnRestoreSensor.BackColor = UiTheme.WarnSoft; _btnRestoreSensor.ForeColor = UiTheme.Warn; _btnRestoreSensor.FlatAppearance.BorderColor = UiTheme.Warn;
            _btnRestoreSensor.Click += (s, e) => RestoreSensorBaseline();

            _lblDzTitle = new Label { Text = L("静止死区", "Rest Deadzone"), Location = new Point(16, 78), ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 9.3f, FontStyle.Bold) };
            _lblDzDesc  = new Label { Text = L("越小越灵敏（微动即响应）；越大越能过滤手抖与鼠标垫底噪", "Lower = instant micro-aim; higher = filters jitter"), Location = new Point(96, 80), ForeColor = UiTheme.Muted, Font = new Font("Microsoft YaHei UI", 8.0f) };
            _lblDzVal   = new Label { Location = new Point(CARD_W - 290, 78), Size = new Size(274, 20), ForeColor = UiTheme.Accent, Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleRight };
            _sldDeadzone = new SmoothSlider { Location = new Point(16, 100), Size = new Size(CARD_W - 32, 48), Minimum = 0, Maximum = 63, Accent = UiTheme.Accent, FormatBubble = (v) => DescribeDeadzone(v, _zh) };
            _sldDeadzone.Markers.Add(new SliderMarker(0, L("0 零门槛", "0 Off"), UiTheme.Accent));
            _sldDeadzone.Markers.Add(new SliderMarker(20, L("20 轻稳", "20"), UiTheme.Muted));
            _sldDeadzone.Markers.Add(new SliderMarker(32, L("32 V3P默认", "32 V3P"), UiTheme.Warn));
            _sldDeadzone.Markers.Add(new SliderMarker(40, L("40 V4P默认", "40 V4P"), UiTheme.Err));
            _sldDeadzone.Markers.Add(new SliderMarker(63, L("63 最大", "63"), UiTheme.Muted));
            _sldDeadzone.ValueChanged += (s, e) => { _lblDzVal.Text = DescribeDeadzone(_sldDeadzone.Value, _zh); SyncComboHighlightFromSliders(); if (!_loadingUi) MarkDirty(true); };

            _lblLandTitle = new Label { Text = L("落地平滑", "Landing Smooth"), Location = new Point(16, 156), ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 9.3f, FontStyle.Bold) };
            _lblLandDesc  = new Label { Text = L("控制抬鼠放回桌面时的阻尼过滤；越小越干脆，越大越柔和稳重", "Controls damping when landing the mouse; lower = crisper"), Location = new Point(96, 158), ForeColor = UiTheme.Muted, Font = new Font("Microsoft YaHei UI", 8.0f) };
            _lblLandVal   = new Label { Location = new Point(CARD_W - 290, 156), Size = new Size(274, 20), ForeColor = UiTheme.Cyan, Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleRight };
            _sldLanding = new SmoothSlider { Location = new Point(16, 178), Size = new Size(CARD_W - 32, 48), Minimum = 0, Maximum = 32, Accent = UiTheme.Cyan, FormatBubble = (v) => DescribeLanding(v, _zh) };
            _sldLanding.Markers.Add(new SliderMarker(0, L("0 零平滑", "0 Off"), UiTheme.Cyan));
            _sldLanding.Markers.Add(new SliderMarker(2, L("2 V3P默认", "2 V3P"), UiTheme.Accent));
            _sldLanding.Markers.Add(new SliderMarker(8, L("8 轻柔", "8 Light"), UiTheme.Muted));
            _sldLanding.Markers.Add(new SliderMarker(16, L("16 偏柔", "16 Soft"), UiTheme.Warn));
            _sldLanding.Markers.Add(new SliderMarker(32, L("32 V4P默认", "32 V4P"), UiTheme.Err));
            _sldLanding.ValueChanged += (s, e) => { _lblLandVal.Text = DescribeLanding(_sldLanding.Value, _zh); SyncComboHighlightFromSliders(); if (!_loadingUi) MarkDirty(true); };

            _lblHighDpiTitle = new Label { Text = L("高 DPI 平滑", "High-DPI Smooth"), Location = new Point(16, 234), ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 9.3f, FontStyle.Bold) };
            _lblHighDpiDesc  = new Label { Text = L("V3P (0x59) 独有滤波项；原厂默认「轻度 (0x80)」，建议保持原厂以防高频断点", "V3P (0x59) specific filter; stock default is Light (0x80), keep stock for stability"), Location = new Point(112, 236), ForeColor = UiTheme.Muted, Font = new Font("Microsoft YaHei UI", 8.0f) };
            _lblHighDpiVal   = new Label { Location = new Point(CARD_W - 290, 234), Size = new Size(274, 20), ForeColor = UiTheme.Accent, Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleRight };
            _sldHighDpi = new SmoothSlider { Location = new Point(16, 256), Size = new Size(CARD_W - 32, 48), Minimum = 0, Maximum = 3, Accent = UiTheme.Accent, FormatBubble = (v) => DescribeHighDpi(v, _zh) };
            _sldHighDpi.Markers.Add(new SliderMarker(0, L("全关 (实验)", "OFF (Exp)"), UiTheme.Warn));
            _sldHighDpi.Markers.Add(new SliderMarker(1, L("轻度 (V3P原厂·推荐)", "Light (Stock·Best)"), UiTheme.Accent));
            _sldHighDpi.Markers.Add(new SliderMarker(2, L("中度", "Medium"), UiTheme.Muted));
            _sldHighDpi.Markers.Add(new SliderMarker(3, L("重度", "Heavy"), UiTheme.Err));
            _sldHighDpi.ValueChanged += (s, e) => {
                _lblHighDpiVal.Text = DescribeHighDpi(_sldHighDpi.Value, _zh);
                if (!_loadingUi)
                {
                    MarkDirty(true);
                    if (_sldHighDpi.Value == 0)
                        SetStatus(L("⚠ 实验项：关闭高 DPI 滤波 (0x00) 在部分环境下可能引起断点；若异常按 Ctrl+Shift+R 秒恢复原厂！", "⚠ Experimental: High-DPI OFF (0x00) may cause skips; press Ctrl+Shift+R to reset."), UiTheme.Warn);
                }
            };

            _chkDisableRest = new CheckBox { Text = L("禁止传感器休眠（零唤醒延迟 · 推荐）", "Disable Sensor Rest (Zero wake lag)"), Location = new Point(16, 316), AutoSize = true, ForeColor = UiTheme.Text };
            _chkMotionSync  = new CheckBox { Text = L("动作同步 Motion Sync（平滑轨迹 · 略增半帧延迟，原厂默认开）", "Motion Sync (Smoother · slight latency, stock ON)"), Location = new Point(360, 316), AutoSize = true, ForeColor = UiTheme.Text };
            _chkDownshift   = new CheckBox { Text = L("关闭低速 CPI 降档（b05:44[6]=1 · 原厂默认已关，建议保持勾选）", "Disable Low-Speed CPI Downshift (b05:44[6]=1 · Stock ON, recommended)"), Location = new Point(16, 344), AutoSize = true, ForeColor = UiTheme.Text };
            _chkMotionSync.CheckedChanged += (s, e) => { if (!_loadingUi) MarkDirty(true); };
            _chkDownshift.CheckedChanged += (s, e) => {
                if (!_loadingUi)
                {
                    MarkDirty(true);
                    if (!_chkDownshift.Checked)
                        SetStatus(L("提示：取消勾选将开启低速 CPI 降档（b05:44[6] 清位为 0），高 DPI 慢速微动可能变粘；建议保持勾选与原厂一致。", "Note: unchecking enables low-speed CPI downshift (b05:44[6]=0); keeping it checked matches stock."), UiTheme.Warn);
                }
            };
            _chkDisableRest.CheckedChanged += (s, e) => { if (!_loadingUi) MarkDirty(true); };

            cAdv.Controls.AddRange(new Control[] {
                _lblHookNotice, _btnToggleDev, _btnRestoreSensor,
                _lblDzTitle, _lblDzDesc, _lblDzVal, _sldDeadzone,
                _lblLandTitle, _lblLandDesc, _lblLandVal, _sldLanding,
                _lblHighDpiTitle, _lblHighDpiDesc, _lblHighDpiVal, _sldHighDpi,
                _chkMotionSync, _chkDownshift, _chkDisableRest
            });
            p.Controls.Add(cAdv);

            _cardLiveCheck = new CardPanel
            {
                Location = new Point(0, 396), Size = new Size(CARD_W, 206),
                CardTitle = L("实时硬件状态核对", "Live Hardware Register Check"),
                CardSubtitle = L("一键读回传感器当前真实参数与无线帧同步锁相状态", "Read live Focus Pro 35K registers & wireless Frame Sync status")
            };
            _btnReadLiveRegs = MakeMiniBtn(L("🔍 读回当前传感器实时状态", "🔍 Read Live Sensor State"), new Point(16, 48), CARD_W - 138); _btnReadLiveRegs.Height = 32;
            _btnReadLiveRegs.BackColor = UiTheme.CyanSoft; _btnReadLiveRegs.ForeColor = UiTheme.Cyan; _btnReadLiveRegs.FlatAppearance.BorderColor = UiTheme.Cyan;
            _btnReadLiveRegs.Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold);
            _btnReadLiveRegs.Click += (s, e) => RunSideBySideRegReadback();
            _btnCopyLiveRegs = MakeMiniBtn(L("复制核对", "Copy"), new Point(CARD_W - 112, 48), 96); _btnCopyLiveRegs.Height = 32;
            _btnCopyLiveRegs.Click += (s, e) => { try { Clipboard.SetText(_lblLiveRegsCol.Text + "\r\n---\r\n" + _lblPersistRegsCol.Text); SetStatus(L("✓ 已复制实时核对结果", "✓ Copied"), UiTheme.Accent); } catch { } };
            _lblLiveRegsCol = new Label { Location = new Point(16, 88), Size = new Size((CARD_W - 42) / 2, 74), BackColor = UiTheme.Bg, ForeColor = UiTheme.Muted, Padding = new Padding(8, 6, 8, 6), Font = new Font("Consolas", 8.4f, FontStyle.Bold) };
            _lblPersistRegsCol = new Label { Location = new Point(26 + (CARD_W - 42) / 2, 88), Size = new Size((CARD_W - 42) / 2, 74), BackColor = UiTheme.Bg, ForeColor = UiTheme.Muted, Padding = new Padding(8, 6, 8, 6), Font = new Font("Consolas", 8.4f, FontStyle.Bold) };
            _lblAsyncSafetyHint = new Label { Location = new Point(16, 170), Size = new Size(CARD_W - 32, 28), ForeColor = UiTheme.Warn, Font = new Font("Microsoft YaHei UI", 8.0f), Text = L("安全自救：如手感异常，随时按 Ctrl+Shift+R 一键清空 Flash 0x098000 持久槽并秒恢复原厂寄存器（无需重启）。", "Recovery: Press Ctrl+Shift+R anytime to clear Flash 0x098000 & restore stock registers immediately.") };
            _cardLiveCheck.Controls.AddRange(new Control[] { _btnReadLiveRegs, _btnCopyLiveRegs, _lblLiveRegsCol, _lblPersistRegsCol, _lblAsyncSafetyHint });
            p.Controls.Add(_cardLiveCheck);

            _cardTel = new CardPanel { Location = new Point(0, 616), Size = new Size(CARD_W, 74), Visible = false, CardTitle = L("原始 SPI 快照摘要（仅开发者）", "Raw SPI Summary (Dev)"), CardSubtitle = "" };
            _lblSensorRegs = new Label { Location = new Point(16, 44), Size = new Size(CARD_W - 32, 22), Font = new Font("Consolas", 8.3f), ForeColor = UiTheme.Muted };
            _cardTel.Controls.Add(_lblSensorRegs); p.Controls.Add(_cardTel);

            _cardDbg = new CardPanel { Location = new Point(0, 702), Size = new Size(CARD_W, 82), Visible = false, CardTitle = L("SPI 寄存器调试器（仅开发者）", "SPI Debugger (Dev)"), CardSubtitle = "" };
            _lblDbgBank = new Label { Text = "Bank:", Location = new Point(16, 49), AutoSize = true, ForeColor = UiTheme.Muted };
            _numDbgBank = MakeNum(0, 31, 0, 1, new Point(62, 46), 60);
            _lblDbgReg  = new Label { Text = "Reg(Hex):", Location = new Point(136, 49), AutoSize = true, ForeColor = UiTheme.Muted };
            _numDbgReg  = MakeNum(0, 0x7E, 0, 1, new Point(208, 46), 68); _numDbgReg.Hexadecimal = true;
            _lblDbgVal  = new Label { Text = "Val(Hex):", Location = new Point(290, 49), AutoSize = true, ForeColor = UiTheme.Muted };
            _numDbgVal  = MakeNum(0, 0xFF, 0, 1, new Point(358, 46), 68); _numDbgVal.Hexadecimal = true;
            _btnDbgRead = MakeMiniBtn(L("读取", "Read"), new Point(442, 44), 68);
            _chkDbgUnlockWrite = new CheckBox { Text = L("解锁写入", "Unlock"), Location = new Point(524, 48), AutoSize = true, ForeColor = UiTheme.Warn };
            _btnDbgWrite = MakeMiniBtn(L("写入", "Write"), new Point(614, 44), 68); _btnDbgWrite.Enabled = false;
            _chkDbgUnlockWrite.CheckedChanged += (s, e) => _btnDbgWrite.Enabled = _chkDbgUnlockWrite.Checked && _snap.HookActive;
            _lblDbgOut = new Label { Location = new Point(698, 48), Size = new Size(220, 22), Font = new Font("Consolas", 9.0f), ForeColor = UiTheme.Accent };
            _btnDbgRead.Click += (s, e) => { byte v; if (_transport.SpiRead((byte)_numDbgBank.Value, (byte)_numDbgReg.Value, out v)) { _numDbgVal.Value = v; _lblDbgOut.ForeColor = UiTheme.Accent; _lblDbgOut.Text = string.Format("= 0x{0:X2}", v); } else { _lblDbgOut.ForeColor = UiTheme.Err; _lblDbgOut.Text = "READ FAIL"; } };
            _btnDbgWrite.Click += (s, e) => {
                byte b = (byte)_numDbgBank.Value, r = (byte)_numDbgReg.Value, v = (byte)_numDbgVal.Value;
                if (b == 6 && r == 0x62 && v == 0x00)
                {
                    _lblDbgOut.ForeColor = UiTheme.Err;
                    _lblDbgOut.Text = L("已拦截: 禁写 06:62=00", "BLOCKED 06:62=00");
                    MessageBox.Show(this, L("防砖拦截：禁止向 b06:62 写入 0x00！该操作会导致 Focus Pro 35K (0x59) 光学引擎停振、光标彻底不动。", "Safety Block: Writing 0x00 to b06:62 stalls the Focus Pro 35K optical engine!"), "ViperConfig 3", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (_transport.SpiWriteVerified(b, r, v)) { _lblDbgOut.ForeColor = UiTheme.Accent; _lblDbgOut.Text = string.Format("OK -> 0x{0:X2}", v); ReadSnapshotAndBind(); } else { _lblDbgOut.ForeColor = UiTheme.Err; _lblDbgOut.Text = "WRITE FAIL"; }
            };
            _cardDbg.Controls.AddRange(new Control[] { _lblDbgBank, _numDbgBank, _lblDbgReg, _numDbgReg, _lblDbgVal, _numDbgVal, _btnDbgRead, _chkDbgUnlockWrite, _btnDbgWrite, _lblDbgOut });
            p.Controls.Add(_cardDbg);
        }

        // ====================================================================
        // Page 2 · 旋转角度与动态灵敏度曲线
        // ====================================================================
        void BuildPageDynamic(Panel p)
        {
            p.AutoScroll = true;
            var cAng = new CardPanel { Location = new Point(0, 0), Size = new Size(CARD_W, 114), CardTitle = L("传感器旋转角度微调 (-44° ~ +44°)", "Sensor Rotation Angle (-44° to +44°)"), CardSubtitle = L("校正握鼠斜角，让横拉鼠标水平直线精准", "Compensate wrist tilt") };
            _cardAngle = cAng;
            _sldAngle = new SmoothSlider { Location = new Point(16, 52), Size = new Size(CARD_W - 252, 48), Minimum = -44, Maximum = 44, Accent = UiTheme.Accent, FormatBubble = (v) => (v > 0 ? "+" : "") + v + "°" };
            _sldAngle.Markers.Add(new SliderMarker(-44, "-44°", UiTheme.Muted)); _sldAngle.Markers.Add(new SliderMarker(-15, "-15°", UiTheme.Muted)); _sldAngle.Markers.Add(new SliderMarker(0, L("0° 水平", "0°"), UiTheme.Accent)); _sldAngle.Markers.Add(new SliderMarker(15, "+15°", UiTheme.Muted)); _sldAngle.Markers.Add(new SliderMarker(44, "+44°", UiTheme.Muted));
            _sldAngle.SetValueImmediate(0);
            _lblAngleVal = new Label { Text = "0°", Location = new Point(CARD_W - 224, 56), Size = new Size(80, 28), Font = new Font("Segoe UI", 14.5f, FontStyle.Bold), ForeColor = UiTheme.Accent, TextAlign = ContentAlignment.MiddleCenter };
            _btnAngleZero = MakeMiniBtn(L("归零 0°", "Reset 0°"), new Point(CARD_W - 134, 56), 118);
            _sldAngle.ValueChanged += (s, e) => { _lblAngleVal.Text = (_sldAngle.Value > 0 ? "+" : "") + _sldAngle.Value + "°"; if (!_loadingUi) MarkDirty(true); };
            _btnAngleZero.Click += (s, e) => { _sldAngle.Value = 0; };
            cAng.Controls.AddRange(new Control[] { _sldAngle, _lblAngleVal, _btnAngleZero }); p.Controls.Add(cAng);

            var cDyn = new CardPanel { Location = new Point(0, 128), Size = new Size(CARD_W, 474), CardTitle = L("板载动态灵敏度与 250 点自定义曲线", "Dynamic Sensitivity & 250-Point Curve"), CardSubtitle = L("拖拽控制点自由塑形（横轴：手速，纵轴：倍率 0.1x – 5.0x）", "Drag handles to sculpt curve") };
            _cardDyn = cDyn;
            _chkDynEn = new CheckBox { Text = L("启用板载动态灵敏度", "Enable Dynamic Sensitivity"), Location = new Point(16, 52), AutoSize = true, ForeColor = UiTheme.Text };
            _lblDynModeTitle = new Label { Text = L("模式:", "Mode:"), Location = new Point(220, 54), AutoSize = true, ForeColor = UiTheme.Muted };
            _cmbDynMode = new DarkComboBox { Location = new Point(268, 49), Width = 220 };
            _cmbDynMode.Items.AddRange(new object[] { L("0 · 经典 (Classic)", "0 · Classic"), L("1 · 自然 (Natural)", "1 · Natural"), L("2 · 阶跃 (Jump)", "2 · Jump"), L("3 · 自定义曲线 (Custom)", "3 · Custom") });
            _cmbDynMode.SelectedIndex = 3; _cmbDynMode.SelectedIndexChanged += (s, e) => _curveCanvas.Interactive = (_cmbDynMode.SelectedIndex == 3);
            _lblDynThreshTitle = new Label { Text = L("速度阈值:", "Threshold:"), Location = new Point(512, 54), AutoSize = true, ForeColor = UiTheme.Muted };
            _numDynThresh = MakeNum(0, 250, 50, 5, new Point(588, 50), 82);
            _btnCurveFlat = MakeMiniBtn(L("拉平 1.0x", "Flatten 1.0x"), new Point(CARD_W - 134, 48), 118);
            _btnCurveFlat.Click += (s, e) => { for (int i = 0; i < _curveCanvas.Nodes.Length; i++) _curveCanvas.Nodes[i] = 1.0f; _curveCanvas.Invalidate(); };
            _curveCanvas = new CurveCanvas { Location = new Point(16, 92), Size = new Size(CARD_W - 32, 366) };
            cDyn.Controls.AddRange(new Control[] { _chkDynEn, _lblDynModeTitle, _cmbDynMode, _lblDynThreshTitle, _numDynThresh, _btnCurveFlat, _curveCanvas }); p.Controls.Add(cDyn);
        }

        // ====================================================================
        // Page 4 · 实测与诊断
        // ====================================================================
        void BuildPageLab(Panel p)
        {
            p.AutoScroll = true;
            var cRaw = new CardPanel { Location = new Point(0, 0), Size = new Size(CARD_W, 290), CardTitle = L("实时 Raw Input 8K 轮询率与抖动监测", "Live Raw Input 8K Monitor"), CardSubtitle = L("仅勾选时采样，关闭后 0% 后台开销", "Zero overhead when idle") };
            _cardRaw = cRaw;
            _chkRawMeasure = new CheckBox { Text = L("开启实时 8K 帧率与抖动测试（持续画圆移动鼠标）", "Start Live 8K Monitor"), Location = new Point(16, 50), AutoSize = true, ForeColor = UiTheme.Accent, Font = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Bold) };
            _chkRawMeasure.CheckedChanged += (s, e) => ToggleRawInput(_chkRawMeasure.Checked);
            _btnRawReset = MakeMiniBtn(L("清空统计", "Reset"), new Point(CARD_W - 118, 46), 102);
            _btnRawReset.Click += (s, e) => { _recentIntervalsHead = 0; _recentIntervalsCount = 0; _peakHz = 0; _totalPackets = 0; _timingGraph.ClearSamples(); _lblRawStats.Text = L("统计已清空...", "Cleared..."); };
            _lblRawStats = new Label { Location = new Point(16, 82), Size = new Size(CARD_W - 32, 22), Font = new Font("Consolas", 9.4f, FontStyle.Bold), ForeColor = UiTheme.Text, Text = L("待机中", "Idle") };
            _timingGraph = new TimingGraph { Location = new Point(16, 112), Size = new Size(CARD_W - 32, 162) };
            cRaw.Controls.AddRange(new Control[] { _chkRawMeasure, _btnRawReset, _lblRawStats, _timingGraph }); p.Controls.Add(cRaw);
            BuildSensitivityMatcherCard(p, 304);
            var cBtn = new CardPanel { Location = new Point(0, 444), Size = new Size(CARD_W, 210), CardTitle = L("板载 8 槽按键原始记录（诊断视图）", "Onboard Button Map (Diagnostic)"), CardSubtitle = "" };
            _cardBtnsRo = cBtn;
            _lvButtons = new ListView { Location = new Point(16, 52), Size = new Size(CARD_W - 32, 144), View = View.Details, FullRowSelect = true, GridLines = true, BackColor = UiTheme.Bg, ForeColor = UiTheme.Text, BorderStyle = BorderStyle.FixedSingle };
            _lvButtons.Columns.Add("ID", 52); _lvButtons.Columns.Add(L("按键名称", "Button"), 160); _lvButtons.Columns.Add(L("标准层 7B", "Layer 0"), 360); _lvButtons.Columns.Add(L("Hypershift 层 7B", "Layer 1"), 360);
            cBtn.Controls.Add(_lvButtons); p.Controls.Add(cBtn);
        }

        // ====================================================================
        // Page 5 · 固件管理与原厂硬件白名单
        // ====================================================================
        void BuildPageFirmware(Panel p)
        {
            p.AutoScroll = true;
            _cardFwCredit = new CardPanel { Location = new Point(0, 0), Size = new Size(CARD_W, 134), CardTitle = L("【刷机须知】原厂硬件白名单保护与合规声明", "[Flashing Notice] Genuine Hardware Whitelist & Compliance"), CardSubtitle = L("仅基于原厂正品标准硬件测试验证 · 严禁商用 · 双层防变砖白名单拦截", "Genuine factory hardware only · Non-commercial · Dual-layer whitelist") };
            _lblFwCreditNotice = new Label { Location = new Point(16, 46), Size = new Size(CARD_W - 224, 76), ForeColor = UiTheme.Warn, Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold), Text = L(ViperTransport.FLASH_DISCLAIMER_ZH + "\n\nOpenV3 v1.20.01 由 Qiye-Theideamaker & loannes 从头自研，内置上位机 7 项原厂特征白名单 + 固件 0x59 芯片 ID 硬件熔断。", ViperTransport.FLASH_DISCLAIMER_EN + "\n\nOpenV3 v1.20.01 by Qiye-Theideamaker & loannes. Enforces 7-point PC whitelist + 0x59 firmware fuse.") };
            _btnFwVerifyHw = MakeMiniBtn(L("原厂硬件白名单校验", "Verify Hardware"), new Point(CARD_W - 190, 46), 174); _btnFwVerifyHw.Height = 32; _btnFwVerifyHw.BackColor = UiTheme.CyanSoft; _btnFwVerifyHw.ForeColor = UiTheme.Cyan; _btnFwVerifyHw.FlatAppearance.BorderColor = UiTheme.Cyan; _btnFwVerifyHw.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold); _btnFwVerifyHw.Click += (s, e) => RunHardwareWhitelistCheckInteractive();
            _btnFwOpenRepo = MakeMiniBtn(L("访问开源仓库", "Open GitHub Repo"), new Point(CARD_W - 190, 86), 174); _btnFwOpenRepo.Height = 32; _btnFwOpenRepo.BackColor = UiTheme.AccentSoft; _btnFwOpenRepo.ForeColor = UiTheme.Accent; _btnFwOpenRepo.FlatAppearance.BorderColor = UiTheme.Accent; _btnFwOpenRepo.Click += (s, e) => { try { Process.Start(new ProcessStartInfo { FileName = ErrorReporter.V4P_REPO_URL, UseShellExecute = true }); } catch { } };
            _cardFwCredit.Controls.AddRange(new Control[] { _lblFwCreditNotice, _btnFwVerifyHw, _btnFwOpenRepo }); p.Controls.Add(_cardFwCredit);

            var cCur = new CardPanel { Location = new Point(0, 146), Size = new Size(CARD_W, 122), CardTitle = L("当前设备实时固件版本", "Live Device Firmware"), CardSubtitle = L("支持原厂 v1.14.00 与全自研 OpenV3 v1.20.01 (硬件帧同步 + 白名单熔断)", "Supports stock v1.14.00 & OpenV3 v1.20.01 (Frame Sync + HW Whitelist)") };
            _cardFwCur = cCur;
            _lblFwCurBig = new Label { Location = new Point(16, 48), Size = new Size(640, 30), Font = new Font("Segoe UI", 14f, FontStyle.Bold), ForeColor = UiTheme.Accent };
            _lblFwDongle = new Label { Location = new Point(664, 54), Size = new Size(CARD_W - 680, 22), Font = new Font("Microsoft YaHei UI", 9.2f), ForeColor = UiTheme.Text, TextAlign = ContentAlignment.MiddleRight };
            _lblFwConnHint = new Label { Location = new Point(16, 86), Size = new Size(CARD_W - 32, 24), Font = new Font("Microsoft YaHei UI", 8.8f), ForeColor = UiTheme.Muted };
            cCur.Controls.AddRange(new Control[] { _lblFwCurBig, _lblFwDongle, _lblFwConnHint }); p.Controls.Add(cCur);

            var cUpd = new CardPanel { Location = new Point(0, 242), Size = new Size(CARD_W, 442), CardTitle = L("一键固件更新与回滚原厂", "One-Click Firmware Update & Stock Rollback"), CardSubtitle = L("将雷蛇官网原厂更新器直接拖入窗口即可一键完成升级，随时可无损回滚原厂", "Drag official stock updater here to upgrade, or rollback to stock anytime") };
            _cardFwUpd = cUpd;
            _lblFwDirTitle = new Label { Text = L("将雷蛇官网原厂更新器 (v1.14.00_r2.exe) 直接拖入本窗口，或点击右侧按钮选择文件开始更新：", "Drag official Razer updater (v1.14.00_r2.exe) onto this window, or click the button to start:"), Location = new Point(16, 48), ForeColor = UiTheme.Cyan, Font = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Bold) };
            _txtManifestUrl = new TextBox { Location = new Point(16, 70), Size = new Size(CARD_W - 498, 28), BackColor = UiTheme.Input, ForeColor = UiTheme.Text, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Consolas", 9f) };
            _btnCheckUpdate = MakeMiniBtn(L("重新扫描", "Rescan"), new Point(CARD_W - 472, 68), 104); _btnCheckUpdate.BackColor = UiTheme.AccentSoft; _btnCheckUpdate.ForeColor = UiTheme.Accent; _btnCheckUpdate.FlatAppearance.BorderColor = UiTheme.Accent; _btnCheckUpdate.Click += (s, e) => CheckFirmwareUpdates(false);
            _btnImportStockFw = MakeMiniBtn(L("选择官方包一键更新", "Update from Stock"), new Point(CARD_W - 360, 68), 192); _btnImportStockFw.BackColor = UiTheme.Accent; _btnImportStockFw.ForeColor = Color.FromArgb(6, 18, 22); _btnImportStockFw.FlatAppearance.BorderSize = 0; _btnImportStockFw.Font = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Bold); _btnImportStockFw.Click += (s, e) => RunImportStockAndBuildVfw();
            _btnOpenOfficial = MakeMiniBtn(L("雷蛇官方页", "Razer Support"), new Point(CARD_W - 156, 68), 140); _btnOpenOfficial.Click += (s, e) => { try { Process.Start(new ProcessStartInfo { FileName = "https://mysupport.razer.com/app/answers/detail/a_id/14169/", UseShellExecute = true }); } catch { } };
            _lblFwCheckResult = new Label { Location = new Point(16, 106), Size = new Size(CARD_W - 32, 22), Font = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Bold), ForeColor = UiTheme.Accent };
            _lblFwListTitle = new Label { Text = L("加密固件列表:", "Sealed Releases:"), Location = new Point(16, 140), AutoSize = true, ForeColor = UiTheme.Muted };
            _cmbReleases = new DarkComboBox { Location = new Point(140, 136), Width = 540 }; _cmbReleases.SelectedIndexChanged += (s, e) => ShowSelectedReleaseDetails();
            _lblFwSha = new Label { Location = new Point(692, 140), Size = new Size(CARD_W - 708, 22), Font = new Font("Microsoft YaHei UI", 8.6f), ForeColor = UiTheme.Muted, TextAlign = ContentAlignment.MiddleRight };
            _txtChangelog = new TextBox { Location = new Point(16, 174), Size = new Size(CARD_W - 32, 168), Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = UiTheme.Bg, ForeColor = UiTheme.Text, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Microsoft YaHei UI", 9.1f) };
            UiTheme.ApplyDarkScrollbars(_txtChangelog);
            _btnDoUpdate = new Button { Text = L("启动所选固件更新器", "Launch Updater"), Location = new Point(16, 356), Size = new Size(240, 38), BackColor = UiTheme.Accent, ForeColor = Color.FromArgb(6, 18, 22), FlatStyle = FlatStyle.Flat, Font = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Bold), Cursor = Cursors.Hand }; _btnDoUpdate.FlatAppearance.BorderSize = 0; _btnDoUpdate.Click += (s, e) => RunSelectedFirmwareUpdate();
            _btnDoRollback = new Button { Text = L("一键回滚原厂 v1.14.00", "Rollback v1.14.00"), Location = new Point(266, 356), Size = new Size(240, 38), BackColor = UiTheme.WarnSoft, ForeColor = UiTheme.Warn, FlatStyle = FlatStyle.Flat, Font = new Font("Microsoft YaHei UI", 8.9f, FontStyle.Bold), Cursor = Cursors.Hand }; _btnDoRollback.FlatAppearance.BorderColor = UiTheme.Warn; _btnDoRollback.FlatAppearance.BorderSize = 1; _btnDoRollback.Click += (s, e) => RunRollbackToStock();
            _btnClearPersist = new Button { Text = L("恢复原厂传感基线", "Reset Sensor Stock"), Location = new Point(516, 356), Size = new Size(240, 38), BackColor = UiTheme.Card2, ForeColor = UiTheme.Cyan, FlatStyle = FlatStyle.Flat, Font = new Font("Microsoft YaHei UI", 8.9f, FontStyle.Bold), Cursor = Cursors.Hand }; _btnClearPersist.FlatAppearance.BorderColor = UiTheme.Cyan; _btnClearPersist.FlatAppearance.BorderSize = 1; _btnClearPersist.Click += (s, e) => RunClearPersistentSensor();
            _btnCleanTemp = new Button { Text = L("清理更新器残留", "Clean Temp"), Location = new Point(766, 356), Size = new Size(240, 38), BackColor = UiTheme.Input, ForeColor = UiTheme.Text, FlatStyle = FlatStyle.Flat, Font = new Font("Microsoft YaHei UI", 8.9f, FontStyle.Bold), Cursor = Cursors.Hand }; _btnCleanTemp.FlatAppearance.BorderColor = UiTheme.Border; _btnCleanTemp.FlatAppearance.BorderSize = 1; _btnCleanTemp.Click += (s, e) => { int r1, r2; FirmwareManager.CleanAllUpdaterTempResidue(null, out r1, out r2); SetStatus(string.Format(L("✓ 已清理 {0} 项残留", "✓ Cleaned {0}"), r1), UiTheme.Accent); };
            _lblFwFlashWarn = new Label { Location = new Point(16, 402), Size = new Size(CARD_W - 32, 32), ForeColor = UiTheme.Err, Font = new Font("Microsoft YaHei UI", 8.4f, FontStyle.Bold), Text = L("⚠ 刷机红线：拔掉无线接收器、仅插 USB 线 (00C0)；双设备界面只点右侧鼠标更新，严禁点左侧接收器！", "⚠ WARNING: Unplug dongle, USB (00C0) only, ONLY update right-side Mouse!") };
            cUpd.Controls.AddRange(new Control[] { _lblFwDirTitle, _txtManifestUrl, _btnCheckUpdate, _btnImportStockFw, _btnOpenOfficial, _lblFwCheckResult, _lblFwListTitle, _cmbReleases, _lblFwSha, _txtChangelog, _btnDoUpdate, _btnDoRollback, _btnClearPersist, _btnCleanTemp, _lblFwFlashWarn });
            p.Controls.Add(cUpd);
        }

        // ====================================================================
        // Page 6 · 外观与系统设置
        // ====================================================================
        void BuildPageAppearance(Panel p)
        {
            p.AutoScroll = true;
            _cardAppTheme = new CardPanel { Location = new Point(0, 0), Size = new Size(CARD_W, 186), CardTitle = L("主题色（全矩阵同步生效）", "Theme Color (Shared across Hub)"), CardSubtitle = "" };
            _tglAutoAccent = new ToggleSwitch { Location = new Point(16, 48), OnColor = UiTheme.Accent }; _tglAutoAccent.SetCheckedSilent(_prefs.AutoAccentFromBg);
            _tglAutoAccent.CheckedChanged += (s, e) => { _prefs.AutoAccentFromBg = _tglAutoAccent.Checked; RefreshAdaptiveAccentAndApply(true); };
            _lblAutoAccentTitle = new Label { Text = L("跟随壁纸取色", "Match wallpaper"), Location = new Point(70, 50), AutoSize = true, ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 8.9f, FontStyle.Bold) };
            _btnCustomColor = MakeMiniBtn(L("自定义取色...", "Pick Color..."), new Point(CARD_W - 140, 44), 124); _btnCustomColor.Height = 28;
            _btnCustomColor.Click += (s, e) => { using (var cd = new ColorDialog { Color = UiTheme.Accent, FullOpen = true }) { if (cd.ShowDialog(this) != DialogResult.OK) return; _prefs.AutoAccentFromBg = false; _tglAutoAccent.SetCheckedSilent(false); _prefs.AccentRgb = cd.Color.ToArgb(); RefreshAdaptiveAccentAndApply(true); } };
            _cardAppTheme.Controls.AddRange(new Control[] { _tglAutoAccent, _lblAutoAccentTitle, _btnCustomColor });
            int swW = (CARD_W - 32 - 36) / 4;
            for (int i = 0; i < 8; i++) { int idx = i; var sw = new ThemeSwatchButton { Location = new Point(16 + (i % 4) * (swW + 12), 84 + (i / 4) * 48), Size = new Size(swW, 40), SwatchColor = UiTheme.PresetColors[i], SwatchName = _zh ? UiTheme.PresetNamesZh[i] : UiTheme.PresetNamesEn[i] }; sw.Click += (s, e) => { _prefs.AutoAccentFromBg = false; _tglAutoAccent.SetCheckedSilent(false); _prefs.AccentRgb = UiTheme.PresetColors[idx].ToArgb(); RefreshAdaptiveAccentAndApply(true); }; _themeSwatches[i] = sw; _cardAppTheme.Controls.Add(sw); }
            p.Controls.Add(_cardAppTheme);

            int setHalfW = (CARD_W - 16) / 2;
            _cardAppBg = new CardPanel { Location = new Point(0, 198), Size = new Size(setHalfW, 290), CardTitle = L("自定义壁纸与缩放构图", "Wallpaper & Zoom"), CardSubtitle = "" };
            _btnPickBg = MakeMiniBtn(L("选择壁纸", "Choose Image"), new Point(16, 48), 110); _btnPickBg.Height = 30; _btnPickBg.BackColor = UiTheme.AccentSoft; _btnPickBg.ForeColor = UiTheme.Accent; _btnPickBg.FlatAppearance.BorderColor = UiTheme.Accent; _btnPickBg.Click += (s, e) => PickCustomWallpaper();
            _btnClearBg = MakeMiniBtn(L("清除", "Clear"), new Point(134, 48), 76); _btnClearBg.Height = 30; _btnClearBg.Click += (s, e) => ClearCustomWallpaper();
            _btnResetBgTransform = MakeMiniBtn(L("复位 100%", "Reset"), new Point(218, 48), 96); _btnResetBgTransform.Height = 30; _btnResetBgTransform.Click += (s, e) => { _prefs.BgZoomPct = 100; _prefs.BgOffsetX = 0; _prefs.BgOffsetY = 0; _sldAppZoom.SetValueImmediate(100); _sldAppOffX.SetValueImmediate(0); _sldAppOffY.SetValueImmediate(0); SyncAppearancePageUi(); RebuildWallpaperCache(); _prefs.Save(); };
            _lblAppBgPath = new Label { Location = new Point(16, 84), Size = new Size(setHalfW - 32, 18), ForeColor = UiTheme.Muted, Font = new Font("Microsoft YaHei UI", 8.0f), AutoEllipsis = true };
            _cardAppBg.Controls.AddRange(new Control[] { _btnPickBg, _btnClearBg, _btnResetBgTransform, _lblAppBgPath });
            string[] fitLabels = { L("填充裁切", "Cover"), L("完整显示", "Contain"), L("拉伸铺满", "Stretch") };
            for (int i = 0; i < 3; i++) { int m = i; var fb = MakeMiniBtn(fitLabels[i], new Point(16 + i * 110, 128), 104); fb.Height = 30; fb.Click += (s, e) => { _prefs.BgFitMode = m; SyncAppearancePageUi(); RebuildWallpaperCache(); _prefs.Save(); }; _fitModeBtns[i] = fb; _cardAppBg.Controls.Add(fb); }
            _lblAppZoomTitle = new Label { Text = L("图像缩放", "Zoom"), Location = new Point(16, 170), AutoSize = true, ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 8.5f) };
            _lblAppZoomVal = new Label { Location = new Point(setHalfW - 110, 170), Size = new Size(94, 18), TextAlign = ContentAlignment.MiddleRight, ForeColor = UiTheme.Accent, Font = new Font("Consolas", 9.0f, FontStyle.Bold) };
            _sldAppZoom = new SmoothSlider { Location = new Point(16, 190), Size = new Size(setHalfW - 32, 26), Minimum = 50, Maximum = 250, Compact = true, Accent = UiTheme.Accent }; _sldAppZoom.SetValueImmediate(_prefs.BgZoomPct); _sldAppZoom.ValueChanged += (s, e) => { _prefs.BgZoomPct = _sldAppZoom.Value; _lblAppZoomVal.Text = _prefs.BgZoomPct + "%"; RebuildWallpaperCache(); _prefs.Save(); };
            int subHalf = (setHalfW - 32 - 14) / 2;
            _lblAppOffXTitle = new Label { Text = L("水平 (X)", "Pan X"), Location = new Point(16, 226), AutoSize = true, ForeColor = UiTheme.Muted, Font = new Font("Microsoft YaHei UI", 8.2f) };
            _lblAppOffXVal = new Label { Location = new Point(16 + subHalf - 64, 226), Size = new Size(64, 18), TextAlign = ContentAlignment.MiddleRight, ForeColor = UiTheme.Cyan, Font = new Font("Consolas", 8.4f, FontStyle.Bold) };
            _sldAppOffX = new SmoothSlider { Location = new Point(16, 246), Size = new Size(subHalf, 24), Minimum = -100, Maximum = 100, Compact = true, Accent = UiTheme.Cyan }; _sldAppOffX.SetValueImmediate(_prefs.BgOffsetX); _sldAppOffX.ValueChanged += (s, e) => { _prefs.BgOffsetX = _sldAppOffX.Value; _lblAppOffXVal.Text = (_prefs.BgOffsetX > 0 ? "+" : "") + _prefs.BgOffsetX + "%"; RebuildWallpaperCache(); _prefs.Save(); };
            int rxOff = 16 + subHalf + 14;
            _lblAppOffYTitle = new Label { Text = L("垂直 (Y)", "Pan Y"), Location = new Point(rxOff, 226), AutoSize = true, ForeColor = UiTheme.Muted, Font = new Font("Microsoft YaHei UI", 8.2f) };
            _lblAppOffYVal = new Label { Location = new Point(rxOff + subHalf - 64, 226), Size = new Size(64, 18), TextAlign = ContentAlignment.MiddleRight, ForeColor = UiTheme.Cyan, Font = new Font("Consolas", 8.4f, FontStyle.Bold) };
            _sldAppOffY = new SmoothSlider { Location = new Point(rxOff, 246), Size = new Size(subHalf, 24), Minimum = -100, Maximum = 100, Compact = true, Accent = UiTheme.Cyan }; _sldAppOffY.SetValueImmediate(_prefs.BgOffsetY); _sldAppOffY.ValueChanged += (s, e) => { _prefs.BgOffsetY = _sldAppOffY.Value; _lblAppOffYVal.Text = (_prefs.BgOffsetY > 0 ? "+" : "") + _prefs.BgOffsetY + "%"; RebuildWallpaperCache(); _prefs.Save(); };
            _cardAppBg.Controls.AddRange(new Control[] { _lblAppZoomTitle, _lblAppZoomVal, _sldAppZoom, _lblAppOffXTitle, _lblAppOffXVal, _sldAppOffX, _lblAppOffYTitle, _lblAppOffYVal, _sldAppOffY }); p.Controls.Add(_cardAppBg);

            int alphaX = setHalfW + 16, alphaW = CARD_W - alphaX;
            _cardAppAlpha = new CardPanel { Location = new Point(alphaX, 198), Size = new Size(alphaW, 290), CardTitle = L("透明度与边框调节", "Opacity & Borders"), CardSubtitle = "" };
            _lblAppDimTitle = new Label { Text = L("壁纸暗化遮罩", "Wallpaper Dimming"), Location = new Point(16, 48), AutoSize = true, ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 8.3f) };
            _lblAppDimVal = new Label { Location = new Point(alphaW - 96, 48), Size = new Size(80, 18), TextAlign = ContentAlignment.MiddleRight, ForeColor = UiTheme.Accent, Font = new Font("Consolas", 8.8f, FontStyle.Bold) };
            _sldAppDim = new SmoothSlider { Location = new Point(16, 66), Size = new Size(alphaW - 32, 22), Minimum = 60, Maximum = 240, Compact = true, Accent = UiTheme.Accent }; _sldAppDim.SetValueImmediate(_prefs.BgDimAlpha); _sldAppDim.ValueChanged += (s, e) => { _prefs.BgDimAlpha = _sldAppDim.Value; _lblAppDimVal.Text = (int)Math.Round(_prefs.BgDimAlpha * 100.0 / 255.0) + "%"; RebuildWallpaperCache(); _prefs.Save(); };
            _lblAppCardTitle = new Label { Text = L("卡片不透明度", "Card Opacity"), Location = new Point(16, 94), AutoSize = true, ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 8.3f) };
            _lblAppCardVal = new Label { Location = new Point(alphaW - 96, 94), Size = new Size(80, 18), TextAlign = ContentAlignment.MiddleRight, ForeColor = UiTheme.Cyan, Font = new Font("Consolas", 8.8f, FontStyle.Bold) };
            _sldAppCard = new SmoothSlider { Location = new Point(16, 112), Size = new Size(alphaW - 32, 22), Minimum = 80, Maximum = 255, Compact = true, Accent = UiTheme.Cyan }; _sldAppCard.SetValueImmediate(_prefs.CardAlpha); _sldAppCard.ValueChanged += (s, e) => { _prefs.CardAlpha = _sldAppCard.Value; _lblAppCardVal.Text = (int)Math.Round(_prefs.CardAlpha * 100.0 / 255.0) + "%"; UiTheme.CardOpacity = _prefs.CardAlpha; InvalidateAllPages(); _prefs.Save(); };
            _lblAppBorderAlphaTitle = new Label { Text = L("边框透明度", "Border Opacity"), Location = new Point(16, 140), AutoSize = true, ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 8.3f) };
            _lblAppBorderAlphaVal = new Label { Location = new Point(alphaW - 96, 140), Size = new Size(80, 18), TextAlign = ContentAlignment.MiddleRight, ForeColor = UiTheme.Accent, Font = new Font("Consolas", 8.8f, FontStyle.Bold) };
            _sldAppBorderAlpha = new SmoothSlider { Location = new Point(16, 158), Size = new Size(alphaW - 32, 22), Minimum = 0, Maximum = 255, Compact = true, Accent = UiTheme.Accent }; _sldAppBorderAlpha.SetValueImmediate(_prefs.BorderAlpha); _sldAppBorderAlpha.ValueChanged += (s, e) => { _prefs.BorderAlpha = _sldAppBorderAlpha.Value; _lblAppBorderAlphaVal.Text = (int)Math.Round(_prefs.BorderAlpha * 100.0 / 255.0) + "%"; UiTheme.BorderAlpha = _prefs.BorderAlpha; Invalidate(); InvalidateAllPages(); _prefs.Save(); };
            _lblAppCtlAlphaTitle = new Label { Text = L("控件不透明度", "Controls Opacity"), Location = new Point(16, 186), AutoSize = true, ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 8.3f) };
            _lblAppCtlAlphaVal = new Label { Location = new Point(alphaW - 96, 186), Size = new Size(80, 18), TextAlign = ContentAlignment.MiddleRight, ForeColor = UiTheme.Cyan, Font = new Font("Consolas", 8.8f, FontStyle.Bold) };
            _sldAppCtlAlpha = new SmoothSlider { Location = new Point(16, 204), Size = new Size(alphaW - 32, 22), Minimum = 90, Maximum = 255, Compact = true, Accent = UiTheme.Cyan }; _sldAppCtlAlpha.SetValueImmediate(_prefs.ControlAlpha); _sldAppCtlAlpha.ValueChanged += (s, e) => { _prefs.ControlAlpha = _sldAppCtlAlpha.Value; _lblAppCtlAlphaVal.Text = (int)Math.Round(_prefs.ControlAlpha * 100.0 / 255.0) + "%"; UiTheme.ControlAlpha = _prefs.ControlAlpha; InvalidateAllPages(); _prefs.Save(); };
            _lblAppBorderTitle = new Label { Text = L("边框主题色强度", "Border Tint"), Location = new Point(16, 232), AutoSize = true, ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 8.3f) };
            _lblAppBorderVal = new Label { Location = new Point(alphaW - 96, 232), Size = new Size(80, 18), TextAlign = ContentAlignment.MiddleRight, ForeColor = UiTheme.Accent, Font = new Font("Consolas", 8.8f, FontStyle.Bold) };
            _sldAppBorder = new SmoothSlider { Location = new Point(16, 250), Size = new Size(alphaW - 32, 22), Minimum = 0, Maximum = 100, Compact = true, Accent = UiTheme.Accent }; _sldAppBorder.SetValueImmediate(_prefs.BorderTintPct); _sldAppBorder.ValueChanged += (s, e) => { _prefs.BorderTintPct = _sldAppBorder.Value; _lblAppBorderVal.Text = _prefs.BorderTintPct + "%"; RefreshAdaptiveAccentAndApply(true); };
            _cardAppAlpha.Controls.AddRange(new Control[] { _lblAppDimTitle, _lblAppDimVal, _sldAppDim, _lblAppCardTitle, _lblAppCardVal, _sldAppCard, _lblAppBorderAlphaTitle, _lblAppBorderAlphaVal, _sldAppBorderAlpha, _lblAppCtlAlphaTitle, _lblAppCtlAlphaVal, _sldAppCtlAlpha, _lblAppBorderTitle, _lblAppBorderVal, _sldAppBorder }); p.Controls.Add(_cardAppAlpha);

            _cardAppTray = new CardPanel
            {
                Location = new Point(0, 500), Size = new Size(CARD_W, 178),
                CardTitle = L("右下角系统托盘与开机自启", "System Tray & Windows Auto-Start"),
                CardSubtitle = L("粉色小猫头托盘图标 · 0% 待机 CPU · 免管理员权限", "Tray icon · 0% idle CPU · No admin required")
            };
            _tglMinToTray = new ToggleSwitch { Location = new Point(16, 48), OnColor = UiTheme.Accent };
            _tglMinToTray.CheckedChanged += (s, e) => {
                if (_loadingUi) return;
                _prefs.MinimizeToTray = _tglMinToTray.Checked;
                _prefs.Save();
                SyncTrayAndStartupUi();
                SetStatus(_prefs.MinimizeToTray
                    ? L("✓ 已开启：最小化或点右上角 × 将收进右下角任务栏托盘（右键托盘图标可彻底退出）", "✓ Enabled: Minimize or Close hides to system tray (right-click tray icon to exit)")
                    : L("✓ 已关闭：点击右上角 × 将直接退出程序", "✓ Disabled: Close button exits the app directly"), UiTheme.Accent);
            };
            _lblMinToTrayTitle = new Label
            {
                Text = L("最小化 / 点击右上角 × 时收进右下角任务栏托盘（不退出，单击或双击托盘图标恢复）", "Minimize / Close to system tray instead of exiting (click tray icon to restore)"),
                Location = new Point(72, 50), ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Bold)
            };
            _btnTrayNow = MakeMiniBtn(L("立即收进托盘", "Hide to Tray"), new Point(CARD_W - 140, 46), 124);
            _btnTrayNow.Height = 28;
            _btnTrayNow.BackColor = UiTheme.CyanSoft; _btnTrayNow.ForeColor = UiTheme.Cyan; _btnTrayNow.FlatAppearance.BorderColor = UiTheme.Cyan;
            _btnTrayNow.Click += (s, e) => HideToTray(true);

            _tglStartWithWin = new ToggleSwitch { Location = new Point(16, 86), OnColor = UiTheme.Accent };
            _tglStartWithWin.CheckedChanged += (s, e) => {
                if (_loadingUi) return;
                SetWindowsAutoStart(_tglStartWithWin.Checked);
            };
            _lblStartWithWinTitle = new Label
            {
                Text = L("Windows 开机自动启动（写入当前用户 HKCU\\...\\Run，移动 .exe 后启动自动更新路径）", "Start automatically with Windows (HKCU Run, auto-updates path if .exe moved)"),
                Location = new Point(72, 88), ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Bold)
            };

            _tglStartInTray = new ToggleSwitch { Location = new Point(16, 120), OnColor = UiTheme.Cyan };
            _tglStartInTray.CheckedChanged += (s, e) => {
                if (_loadingUi) return;
                _prefs.StartMinimizedToTray = _tglStartInTray.Checked;
                _prefs.Save();
                if (!_previewMode && WinStartupHelper.IsEnabled("ViperConfig3"))
                {
                    string err;
                    WinStartupHelper.SetEnabled("ViperConfig3", true, _prefs.StartMinimizedToTray, out err);
                }
                SetStatus(_prefs.StartMinimizedToTray
                    ? L("✓ 开机自启时将静默收进右下角托盘（--tray），不弹出窗口打扰桌面", "✓ Auto-start will launch silently in system tray (--tray)")
                    : L("✓ 开机自启时将直接显示主窗口", "✓ Auto-start will show the main window"), UiTheme.Cyan);
            };
            _lblStartInTrayTitle = new Label
            {
                Text = L("开机自启时静默收进右下角托盘（--tray 参数，默认推荐开启）", "Start silently minimized to system tray on Windows boot (--tray, recommended)"),
                Location = new Point(72, 122), ForeColor = UiTheme.Muted, Font = new Font("Microsoft YaHei UI", 8.4f)
            };
            _lblTrayHint = new Label
            {
                Text = L("提示：本工具绝不拦截 Windows 关机/重启；板载参数已写入鼠标 Flash，不开机自启同样生效（仅需软件宏或随手微调时建议开启托盘/自启）。",
                         "Tip: Never blocks Windows shutdown. Onboard mouse settings persist in Flash even without auto-start."),
                Location = new Point(16, 150), ForeColor = UiTheme.Dim, Font = new Font("Microsoft YaHei UI", 7.9f)
            };
            _cardAppTray.Controls.AddRange(new Control[] {
                _tglMinToTray, _lblMinToTrayTitle, _btnTrayNow,
                _tglStartWithWin, _lblStartWithWinTitle,
                _tglStartInTray, _lblStartInTrayTitle, _lblTrayHint
            });
            p.Controls.Add(_cardAppTray);

            _cardAppSys = new CardPanel { Location = new Point(0, 692), Size = new Size(CARD_W, 126), CardTitle = L("Windows 竞技设置与窗口适配", "Windows Settings & Window Reset"), CardSubtitle = "" };
            _lblWinEppSys = new Label { Location = new Point(16, 48), Size = new Size(CARD_W - 230, 28), Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold), ForeColor = UiTheme.Text };
            _btnForceOffEppSys = MakeMiniBtn(L("强行关闭加速", "Force OFF"), new Point(CARD_W - 200, 46), 128); _btnForceOffEppSys.Height = 28; _btnForceOffEppSys.BackColor = UiTheme.ErrSoft; _btnForceOffEppSys.ForeColor = UiTheme.Err; _btnForceOffEppSys.FlatAppearance.BorderColor = UiTheme.Err; _btnForceOffEppSys.Click += (s, e) => SetWindowsPointerPrecision(false);
            _tglWinEppSys = new ToggleSwitch { Location = new Point(CARD_W - 62, 49), OnColor = UiTheme.Err }; _tglWinEppSys.CheckedChanged += (s, e) => { if (!_loadingUi) SetWindowsPointerPrecision(_tglWinEppSys.Checked); };
            _tglUiAnim = new ToggleSwitch { Location = new Point(16, 84), OnColor = UiTheme.Accent };
            _tglUiAnim.SetCheckedSilent(_prefs.EnableUiAnimations);
            _tglUiAnim.CheckedChanged += (s, e) => {
                if (_loadingUi) return;
                _prefs.EnableUiAnimations = _tglUiAnim.Checked;
                UiTheme.AnimationsEnabled = _prefs.EnableUiAnimations;
                _prefs.Save();
                SetStatus(_prefs.EnableUiAnimations
                    ? L("✓ 已开启界面丝滑动画与平滑缩放（静止自动停表，待机 0% CPU）", "✓ Smooth UI animations & scaling enabled (0% idle CPU)")
                    : L("✓ 已关闭界面动画效果（切页与控件切换改为瞬时无动画模式）", "✓ UI animations disabled (instant response mode)"), UiTheme.Accent);
            };
            _lblUiAnimTitle = new Label
            {
                Text = L("界面丝滑动画与平滑缩放（切页滑入 / 导航流光指示条 / 控件 60fps 缓动 / 平滑缩放重置）", "Smooth UI Animations & Scaling (page transitions, dock indicator, 60fps easing)"),
                Location = new Point(72, 86), ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Bold)
            };
            _lblVerifiedDevInfo = new Label { Location = new Point(16, 120), ForeColor = UiTheme.Muted, Font = new Font("Microsoft YaHei UI", 8.4f), Text = "" };
            _btnResetVerifiedDevs = MakeMiniBtn(L("清除新机认证记录", "Reset Verified Gate"), new Point(CARD_W - 180, 118), 164); _btnResetVerifiedDevs.Height = 28;
            _btnResetVerifiedDevs.BackColor = UiTheme.WarnSoft; _btnResetVerifiedDevs.ForeColor = UiTheme.Warn; _btnResetVerifiedDevs.FlatAppearance.BorderColor = UiTheme.Warn;
            _btnResetVerifiedDevs.Click += (s, e) => {
                if (MessageBox.Show(this,
                    L("确认清除本机已通过的原厂设备认证记录？\n\n清除后，下次点开驱动（或重新插拔鼠标）将再次触发「新机强制原厂硬件验证」弹窗。",
                      "Clear verified genuine mouse records?\n\nNext launch will trigger the mandatory genuine hardware verification gate again."),
                    L("重置新机认证记录", "Reset Hardware Verification Gate"),
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                _prefs.ClearVerifiedDevices(); _prefs.Save(); SyncAnimAndVerifyUi();
                SetStatus(L("✓ 已清除原厂设备认证记录，下次启动驱动将强制重新验证新机。", "✓ Cleared verified records; next launch will require hardware verification."), UiTheme.Warn);
            };
            _btnResetWin = MakeMiniBtn(L("自适应重置窗口尺寸", "Reset Adaptive Window"), new Point(16, 156), 196); _btnResetWin.Height = 28; _btnResetWin.Click += (s, e) => AnimateResetWindowBounds();
            _cardAppSys.Controls.AddRange(new Control[] { _lblWinEppSys, _btnForceOffEppSys, _tglWinEppSys, _tglUiAnim, _lblUiAnimTitle, _lblVerifiedDevInfo, _btnResetVerifiedDevs, _btnResetWin }); p.Controls.Add(_cardAppSys);

            _cardAppCredit = new CardPanel { Location = new Point(0, 640), Size = new Size(CARD_W, 102), CardTitle = L("关于 ViperConfig 3 · 全自研开源独立驱动", "About ViperConfig 3 · Open-Source Driver"), CardSubtitle = L("纯非盈利开源 · 严禁商用 · 零后台驻留", "Non-Commercial Open Source · Zero Resident") };
            _lblAppCreditText = new Label { Location = new Point(16, 46), Size = new Size(CARD_W - 220, 44), ForeColor = UiTheme.Muted, Font = new Font("Microsoft YaHei UI", 8.4f), Text = L("• Viper V3 Pro (OpenV3 v1.20.01 硬件帧同步 + 原厂硬件白名单)：Qiye-Theideamaker & loannes\n• 严禁商用倒卖，官方交流 QQ 群：572340722", "• Viper V3 Pro (OpenV3 v1.20.01 Frame Sync + HW Whitelist): Qiye-Theideamaker & loannes\n• Strictly non-commercial · QQ Group: 572340722") };
            _btnAboutMore = MakeMiniBtn(L("查看致谢与原仓链接", "Credits & Repos"), new Point(CARD_W - 186, 52), 170); _btnAboutMore.Height = 32; _btnAboutMore.ForeColor = UiTheme.Pink; _btnAboutMore.FlatAppearance.BorderColor = UiTheme.Pink; _btnAboutMore.Click += (s, e) => ShowSponsorDialog();
            _cardAppCredit.Controls.AddRange(new Control[] { _lblAppCreditText, _btnAboutMore }); p.Controls.Add(_cardAppCredit);
            SyncAppearancePageUi(); SyncTrayAndStartupUi(); SyncAnimAndVerifyUi(); SyncWindowsEppUi();
        }
    }
}
