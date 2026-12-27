// ============================================================================
// OpenMouseHub · Viper V3 Pro 页面构建与自适应布局
// 全套 V4 同款 SmoothSlider 滑轨 + 横向刷新率按钮(支持 2K+16K 帧同步) + 大白话帧同步开关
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
        CardPanel _cardAppTheme, _cardAppBg, _cardAppAlpha, _cardAppSys, _cardAppCredit;
        Label _lblUsbRateTitle, _lblScanRateTitle;
        Label _lblSleepTitle, _lblLowBatTitle, _lblDongleLedTitle;
        readonly Label[] _dpiLblX = new Label[5];
        readonly Label[] _dpiLblY = new Label[5];
        Label _lblLodLiftTitle, _lblLodLandTitle;

        // V3 Pro 性能页：第二行横向刷新率按钮 (4 颗: 原厂动态 / 13K / 16K / 20K) + 极简硬件帧同步开关与 Flash 状态卡
        readonly Button[] _scanBtns = new Button[4];
        ToggleSwitch _tglFrameSync;
        Label _lblFrameSyncTitle;
        Button _btnFlashClearQuick, _btnFlashRefreshQuick;
        Label _lblFlashStateBig, _lblFlashSubHint;

        // V3 Pro 传感页：3 条 V4 同款带刻度锚点的 SmoothSlider 滑轨
        SmoothSlider _sldDeadzone, _sldLanding, _sldHighDpi;
        Label _lblDzVal, _lblLandVal, _lblHighDpiVal;
        CheckBox _chkMotionSync;

        // Page 0 & Page 6 联动的 Windows「提高指针精确度」控件
        ToggleSwitch _tglWinEppPerf, _tglWinEppSys;
        Label _lblWinEppPerf, _lblWinEppSys;
        Button _btnForceOffEppPerf, _btnForceOffEppSys;

        // Page 6 设置页控件
        ToggleSwitch _tglAutoAccent;
        readonly ThemeSwatchButton[] _themeSwatches = new ThemeSwatchButton[8];
        readonly Button[] _fitModeBtns = new Button[3];
        Label _lblAppBgPath, _lblAppDimVal, _lblAppCardVal, _lblAppBorderAlphaVal, _lblAppCtlAlphaVal, _lblAppBorderVal, _lblAppZoomVal, _lblAppOffXVal, _lblAppOffYVal, _lblAppOffYTitle;
        SmoothSlider _sldAppDim, _sldAppCard, _sldAppBorderAlpha, _sldAppCtlAlpha, _sldAppBorder, _sldAppZoom, _sldAppOffX, _sldAppOffY;

        void RelayoutAllPages(int availW, int availH)
        {
            int w = Math.Max(480, availW);
            int gap = 16;
            float scale = _dpiScale > 0.5f ? _dpiScale : 1.0f;

            int minLeftW = Math.Max(490, (int)Math.Ceiling(490f * scale));
            int minRightW = Math.Max(400, (int)Math.Ceiling(400f * scale));
            bool singleCol = (w < minLeftW + gap + minRightW);
            int leftW = singleCol ? w : Math.Max(minLeftW, Math.Min(w - gap - minRightW, (int)(w * 0.56)));
            int rightX = singleCol ? 0 : (leftW + gap);
            int rightW = singleCol ? w : Math.Max(minRightW, w - rightX);

            // --- Page 0 左栏 Card 1：频率与刷新率中枢（双行大按钮） ---
            if (_cardFreqHub != null)
            {
                _cardFreqHub.Left = 0; _cardFreqHub.Top = 0; _cardFreqHub.Width = leftW;
                int freqTitleW;
                using (var fCardTitle = new Font("Microsoft YaHei UI", 10.0f, FontStyle.Bold))
                    freqTitleW = MeasureTextSize(_cardFreqHub.CardTitle, fCardTitle).Width + 36;
                if (_lblFpsCompare != null)
                {
                    int cmpH = Math.Max(22, MeasureTextSize("2000Hz + 16K", _lblFpsCompare.Font).Height + 4);
                    int cmpW = Math.Max(150, leftW - freqTitleW - 20);
                    _lblFpsCompare.SetBounds(leftW - cmpW - 16, Math.Max(8, (39 - cmpH) / 2), cmpW, cmpH);
                }

                int usbLblW = (_lblUsbRateTitle != null) ? MeasureTextSize(_lblUsbRateTitle.Text, _lblUsbRateTitle.Font).Width + 6 : 84;
                int scanLblW = (_lblScanRateTitle != null) ? MeasureTextSize(_lblScanRateTitle.Text, _lblScanRateTitle.Font).Width + 6 : 84;
                int rLblW = Math.Max(86, Math.Max(usbLblW, scanLblW));
                int rBtnH = Math.Max(34, (int)Math.Round(32f * scale));
                int rLeft = 16 + rLblW + 8;
                int rGap = 6;
                int rNormW = Math.Max(64, (leftW - rLeft - 16 - rGap * 3) / 4);
                int row1Top = 48, row2Top = 48 + rBtnH + 10;

                if (_lblUsbRateTitle != null) _lblUsbRateTitle.SetBounds(16, row1Top + Math.Max(0, (rBtnH - 20) / 2), rLblW, 20);
                if (_lblScanRateTitle != null) _lblScanRateTitle.SetBounds(16, row2Top + Math.Max(0, (rBtnH - 20) / 2), rLblW, 20);
                for (int i = 0; i < 4; i++)
                {
                    int bw = (i == 3) ? Math.Max(64, leftW - 16 - (rLeft + i * (rNormW + rGap))) : rNormW;
                    if (_rateBtns[i] != null) _rateBtns[i].SetBounds(rLeft + i * (rNormW + rGap), row1Top, bw, rBtnH);
                    if (_scanBtns[i] != null) _scanBtns[i].SetBounds(rLeft + i * (rNormW + rGap), row2Top, bw, rBtnH);
                }
                int hintTop = row2Top + rBtnH + 8;
                int hintH = (_lblFpsHint != null) ? Math.Max(18, MeasureTextSize("测试 Ag", _lblFpsHint.Font).Height + 4) : 20;
                if (_lblFpsHint != null) { _lblFpsHint.SetBounds(16, hintTop, Math.Max(200, leftW - 32), hintH); _lblFpsHint.AutoEllipsis = true; }
                _cardFreqHub.Height = hintTop + hintH + 12;
            }

            int leftY = (_cardFreqHub != null) ? (_cardFreqHub.Bottom + 14) : 0;

            // --- Page 0 左栏 Card 2：硬件帧同步开关 + Flash 掉电持久化 ---
            if (_cardFrameSync != null)
            {
                _cardFrameSync.Left = 0; _cardFrameSync.Top = leftY; _cardFrameSync.Width = leftW;
                int innerW = Math.Max(260, leftW - 32);
                int clrW = (_btnFlashClearQuick != null) ? Math.Max(104, MeasureTextSize(_btnFlashClearQuick.Text, _btnFlashClearQuick.Font).Width + 16) : 112;
                int refW = (_btnFlashRefreshQuick != null) ? Math.Max(76, MeasureTextSize(_btnFlashRefreshQuick.Text, _btnFlashRefreshQuick.Font).Width + 16) : 82;
                if (_tglFrameSync != null) _tglFrameSync.Location = new Point(16, 48);
                if (_btnFlashClearQuick != null) _btnFlashClearQuick.SetBounds(leftW - 16 - clrW, 46, clrW, 28);
                if (_btnFlashRefreshQuick != null) _btnFlashRefreshQuick.SetBounds(leftW - 16 - clrW - 6 - refW, 46, refW, 28);
                int titleL = (_tglFrameSync != null ? _tglFrameSync.Right + 10 : 16);
                int titleW = Math.Max(140, (_btnFlashRefreshQuick != null ? _btnFlashRefreshQuick.Left : leftW - 16) - titleL - 8);
                if (_lblFrameSyncTitle != null) _lblFrameSyncTitle.SetBounds(titleL, 50, titleW, 22);
                if (_lblFlashStateBig != null) _lblFlashStateBig.SetBounds(16, 82, innerW, 22);
                if (_lblFlashSubHint != null) _lblFlashSubHint.SetBounds(16, 106, innerW, 20);
                _cardFrameSync.Height = 136;
                leftY = _cardFrameSync.Bottom + 14;
            }

            // --- Page 0 左栏 Card 3：4 档一键手感组合预设 ---
            if (_cardPresetHub != null)
            {
                _cardPresetHub.Left = 0; _cardPresetHub.Top = leftY; _cardPresetHub.Width = leftW;
                int pCardW = Math.Max(200, (leftW - 32 - 12) / 2);
                int pCardH = Math.Max(78, (int)Math.Ceiling(76f * scale));
                _cardPresetHub.Height = 50 + 2 * pCardH + 24;
                for (int i = 0; i < 4; i++)
                {
                    if (_presetBtns[i] == null) continue;
                    int col = i % 2, row = i / 2;
                    _presetBtns[i].SetBounds(16 + col * (pCardW + 12), 50 + row * (pCardH + 10), pCardW, pCardH);
                }
                leftY = _cardPresetHub.Bottom + 14;
            }

            int rightY = singleCol ? leftY : 0;

            if (_cardDpi != null)
            {
                _cardDpi.Left = rightX; _cardDpi.Top = rightY; _cardDpi.Width = rightW;
                int btnH = Math.Max(26, (_btnAddStage != null ? MeasureTextSize(_btnAddStage.Text, _btnAddStage.Font).Height + 10 : 26));
                int delW = (_btnDelStage != null) ? Math.Max(72, MeasureTextSize(_btnDelStage.Text, _btnDelStage.Font).Width + 18) : 72;
                int addW = (_btnAddStage != null) ? Math.Max(72, MeasureTextSize(_btnAddStage.Text, _btnAddStage.Font).Width + 18) : 72;
                int chkTop = 48;
                if (_chkSplitXY != null) _chkSplitXY.Location = new Point(16, chkTop);
                if (_chkDpiStep1 != null && _chkSplitXY != null) _chkDpiStep1.Location = new Point(_chkSplitXY.Right + 12, chkTop);
                int btnTop = (rightW - 16 - delW - 8 - addW < (_chkDpiStep1 != null ? _chkDpiStep1.Right : 180) + 8) ? (chkTop + 28) : 45;
                if (_btnDelStage != null) _btnDelStage.SetBounds(rightW - 16 - delW, btnTop, delW, btnH);
                if (_btnAddStage != null) _btnAddStage.SetBounds(rightW - 16 - delW - 8 - addW, btnTop, addW, btnH);

                int rowsTop = Math.Max(80, Math.Max(_btnDelStage != null ? _btnDelStage.Bottom : 72, _chkSplitXY != null ? _chkSplitXY.Bottom : 72) + 8);
                int rowW = rightW - 28;
                int rowH = Math.Max(32, ((_dpiX[0] != null) ? _dpiX[0].Height : 24) + 8);
                int rowStep = rowH + 4;
                int radW = (_dpiRadios[0] != null) ? (MeasureTextSize(L("档位5", "S5"), _dpiRadios[0].Font).Width + 28) : 68;
                int lblW = (_dpiLblX[0] != null) ? (MeasureTextSize("X:", _dpiLblX[0].Font).Width + 4) : 22;
                int numW = Math.Max(74, Math.Min(138, (rowW - radW - lblW * 2 - 42) / 2));
                int xLx = 10 + radW + 6, xNx = xLx + lblW + 2, xLy = xNx + numW + 10, xNy = xLy + lblW + 2;
                for (int i = 0; i < 5; i++)
                {
                    if (_dpiRows[i] == null) continue;
                    _dpiRows[i].SetBounds(14, rowsTop + i * rowStep, rowW, rowH);
                    if (_dpiRadios[i] != null) { _dpiRadios[i].Width = radW; _dpiRadios[i].Top = Math.Max(2, (rowH - _dpiRadios[i].Height) / 2); }
                    if (_dpiLblX[i] != null) { _dpiLblX[i].Left = xLx; _dpiLblX[i].Top = Math.Max(2, (rowH - _dpiLblX[i].Height) / 2); }
                    if (_dpiX[i] != null) { _dpiX[i].Left = xNx; _dpiX[i].Width = numW; _dpiX[i].Top = Math.Max(2, (rowH - _dpiX[i].Height) / 2); }
                    if (_dpiLblY[i] != null) { _dpiLblY[i].Left = xLy; _dpiLblY[i].Top = Math.Max(2, (rowH - _dpiLblY[i].Height) / 2); }
                    if (_dpiY[i] != null) { _dpiY[i].Left = xNy; _dpiY[i].Width = numW; _dpiY[i].Top = Math.Max(2, (rowH - _dpiY[i].Height) / 2); }
                }
                _cardDpi.Height = rowsTop + 5 * rowStep + 10;
                rightY = _cardDpi.Bottom + 14;
            }

            if (_cardLod != null)
            {
                _cardLod.Left = rightX; _cardLod.Top = rightY; _cardLod.Width = rightW;
                if (_radLodSym != null) _radLodSym.Location = new Point(16, 48);
                if (_radLodAsym != null && _radLodSym != null) _radLodAsym.Location = new Point(_radLodSym.Right + 16, 48);
                int titleW = Math.Max(64, Math.Max(_lblLodLiftTitle != null ? MeasureTextSize(_lblLodLiftTitle.Text, _lblLodLiftTitle.Font).Width : 64, _lblLodLandTitle != null ? MeasureTextSize(_lblLodLandTitle.Text, _lblLodLandTitle.Font).Width : 64) + 8);
                Font lodValFont = (_lblLodLiftVal != null) ? _lblLodLiftVal.Font : Font;
                Size valSz = MeasureTextSize(L("26 级 (≈3.0mm)", "Lv.26 (~3.0mm)"), lodValFont);
                int valW = Math.Max(128, valSz.Width + 12), valH = Math.Max(22, valSz.Height + 4);
                int sldX = 16 + titleW + 6, valLeft = rightW - 16 - valW, sldW = Math.Max(80, valLeft - sldX - 8);
                int row1Y = 78, lodRowH = Math.Max(32, valH + 8), row2Y = row1Y + lodRowH + 4;
                if (_lblLodLiftTitle != null) _lblLodLiftTitle.SetBounds(16, row1Y + 5, titleW, 20);
                if (_lblLodLandTitle != null) _lblLodLandTitle.SetBounds(16, row2Y + 5, titleW, 20);
                if (_sldLodLift != null) _sldLodLift.SetBounds(sldX, row1Y, sldW, 30);
                if (_sldLodLand != null) _sldLodLand.SetBounds(sldX, row2Y, sldW, 30);
                if (_lblLodLiftVal != null) _lblLodLiftVal.SetBounds(valLeft, row1Y + 4, valW, valH);
                if (_lblLodLandVal != null) _lblLodLandVal.SetBounds(valLeft, row2Y + 4, valW, valH);
                if (_cmbLodPreset != null) { _cmbLodPreset.Top = row1Y + 2; _cmbLodPreset.Width = Math.Min(340, Math.Max(220, rightW - 32)); }
                _cardLod.Height = row2Y + lodRowH + 10;
                rightY = _cardLod.Bottom + 14;
            }

            if (_cardPwr != null)
            {
                _cardPwr.Left = rightX; _cardPwr.Top = rightY; _cardPwr.Width = rightW;
                int numH = (_numSleep != null) ? _numSleep.Height : 24, pwrRowY = 48, pwrNumW = 86;
                if (_lblSleepTitle != null && _numSleep != null) { _lblSleepTitle.Location = new Point(16, pwrRowY + 3); _numSleep.SetBounds(_lblSleepTitle.Right + 6, pwrRowY, pwrNumW, numH); }
                if (_lblLowBatTitle != null && _numLowBat != null && _numSleep != null) { _lblLowBatTitle.Location = new Point(_numSleep.Right + 14, pwrRowY + 3); _numLowBat.SetBounds(_lblLowBatTitle.Right + 6, pwrRowY, Math.Min(pwrNumW, Math.Max(64, rightW - 16 - _lblLowBatTitle.Right - 6)), numH); }
                int ledY = pwrRowY + numH + 10;
                if (_lblDongleLedTitle != null && _cmbDongleLed != null)
                {
                    _lblDongleLedTitle.Location = new Point(16, ledY + 4);
                    _cmbDongleLed.SetBounds(_lblDongleLedTitle.Right + 8, ledY, Math.Max(140, rightW - 16 - _lblDongleLedTitle.Right - 8), _cmbDongleLed.Height);
                    _cardPwr.Height = ledY + _cmbDongleLed.Height + 12;
                }
                rightY = _cardPwr.Bottom + 14;
            }

            if (_cardWinEpp != null)
            {
                _cardWinEpp.Left = rightX; _cardWinEpp.Top = rightY; _cardWinEpp.Width = rightW;
                int forceW = (_btnForceOffEppPerf != null) ? Math.Max(86, MeasureTextSize(_btnForceOffEppPerf.Text, _btnForceOffEppPerf.Font).Width + 18) : 86;
                if (_tglWinEppPerf != null) _tglWinEppPerf.Location = new Point(rightW - 60, 51);
                if (_btnForceOffEppPerf != null) _btnForceOffEppPerf.SetBounds(rightW - 68 - forceW, 48, forceW, 28);
                int eppTextRight = (_btnForceOffEppPerf != null && _btnForceOffEppPerf.Visible) ? (_btnForceOffEppPerf.Left - 8) : (rightW - 68);
                if (_lblWinEppPerf != null) _lblWinEppPerf.Size = new Size(Math.Max(140, eppTextRight - 16), 32);
                _cardWinEpp.Height = 88;
            }

            // --- Page 1：Focus Pro 35K 传感精调（3 条 V4 同款全宽 SmoothSlider 滑轨！） ---
            int p1Y = 0;
            if (_cardFeelAdv != null)
            {
                _cardFeelAdv.Top = p1Y; _cardFeelAdv.Width = w;
                if (_lblHookNotice != null) _lblHookNotice.Width = Math.Max(200, w - 380);
                if (_btnToggleDev != null) _btnToggleDev.Left = w - 348;
                if (_btnRestoreSensor != null) _btnRestoreSensor.Left = w - 206;
                if (_lblDzVal != null) _lblDzVal.Left = w - 290;
                if (_lblLandVal != null) _lblLandVal.Left = w - 290;
                if (_lblHighDpiVal != null) _lblHighDpiVal.Left = w - 290;
                if (_sldDeadzone != null) _sldDeadzone.Width = w - 32;
                if (_sldLanding != null) _sldLanding.Width = w - 32;
                if (_sldHighDpi != null) _sldHighDpi.Width = w - 32;
                int halfChk = Math.Max(260, (w - 32) / 2);
                if (_chkDisableRest != null) _chkDisableRest.Location = new Point(16, 316);
                if (_chkMotionSync != null) _chkMotionSync.Location = new Point(16 + Math.Min(330, halfChk), 316);
                if (_chkDownshift != null) _chkDownshift.Location = new Point(16, 344);
                _cardFeelAdv.Height = 378;
                p1Y = _cardFeelAdv.Bottom + 14;
            }
            if (_cardLiveCheck != null)
            {
                _cardLiveCheck.Left = 0; _cardLiveCheck.Top = p1Y; _cardLiveCheck.Width = w;
                int innerW = Math.Max(200, w - 32);
                int copyW = (_btnCopyLiveRegs != null) ? Math.Max(92, MeasureTextSize(_btnCopyLiveRegs.Text, _btnCopyLiveRegs.Font).Width + 20) : 96;
                if (_btnReadLiveRegs != null) _btnReadLiveRegs.SetBounds(16, 48, Math.Max(180, innerW - copyW - 10), 32);
                if (_btnCopyLiveRegs != null) _btnCopyLiveRegs.SetBounds(w - 16 - copyW, 48, copyW, 32);
                int colGap = 10, colW = (innerW - colGap) / 2;
                int hL = (_lblLiveRegsCol != null) ? Math.Max(74, TextRenderer.MeasureText(_lblLiveRegsCol.Text, _lblLiveRegsCol.Font, new Size(colW - 16, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 16) : 74;
                int hR = (_lblPersistRegsCol != null) ? Math.Max(74, TextRenderer.MeasureText(_lblPersistRegsCol.Text, _lblPersistRegsCol.Font, new Size(colW - 16, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 16) : 74;
                int colH = Math.Max(hL, hR);
                if (_lblLiveRegsCol != null) _lblLiveRegsCol.SetBounds(16, 88, colW, colH);
                if (_lblPersistRegsCol != null) _lblPersistRegsCol.SetBounds(16 + colW + colGap, 88, innerW - colW - colGap, colH);
                int curY = 88 + colH + 8;
                if (_lblAsyncSafetyHint != null) { int hh = Math.Max(28, TextRenderer.MeasureText(_lblAsyncSafetyHint.Text, _lblAsyncSafetyHint.Font, new Size(innerW, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 6); _lblAsyncSafetyHint.SetBounds(16, curY, innerW, hh); curY += hh; }
                _cardLiveCheck.Height = curY + 12;
                p1Y = _cardLiveCheck.Bottom + 14;
            }
            if (_cardTel != null) { _cardTel.Top = p1Y; _cardTel.Width = w; if (_cardTel.Visible) p1Y = _cardTel.Bottom + 14; }
            if (_cardDbg != null) { _cardDbg.Top = p1Y; _cardDbg.Width = w; }

            // Page 2..6
            if (_cardAngle != null) { _cardAngle.Width = w; if (_sldAngle != null) _sldAngle.Width = Math.Max(260, w - 252); if (_lblAngleVal != null) _lblAngleVal.Left = w - 224; if (_btnAngleZero != null) _btnAngleZero.Left = w - 134; }
            if (_cardDyn != null) { int dynH = Math.Max(400, availH - 156); _cardDyn.Size = new Size(w, dynH); if (_btnCurveFlat != null) _btnCurveFlat.Left = w - 134; if (_curveCanvas != null) _curveCanvas.Size = new Size(w - 32, Math.Max(260, dynH - 112)); }
            RelayoutKeysAndMacrosPage(w);
            if (_cardRaw != null) { _cardRaw.Width = w; if (_btnRawReset != null) _btnRawReset.Left = w - 118; if (_lblRawStats != null) _lblRawStats.Width = w - 32; if (_timingGraph != null) _timingGraph.Width = w - 32; }
            if (_cardMatcher != null) { _cardMatcher.Width = w; if (_btnOpenMatcher != null) _btnOpenMatcher.Left = w - _btnOpenMatcher.Width - 18; if (_lblMatcherHint != null) _lblMatcherHint.Width = Math.Max(200, w - 236); }
            if (_cardBtnsRo != null) { _cardBtnsRo.Width = w; if (_lvButtons != null) _lvButtons.Width = w - 32; }

            int p5Y = 0;
            if (_cardFwCredit != null) { _cardFwCredit.Top = p5Y; _cardFwCredit.Width = w; p5Y = _cardFwCredit.Bottom + 12; }
            if (_cardFwCur != null) { _cardFwCur.Top = p5Y; _cardFwCur.Width = w; if (_lblFwDongle != null) _lblFwDongle.Left = w - _lblFwDongle.Width - 16; if (_lblFwConnHint != null) _lblFwConnHint.Width = w - 32; p5Y = _cardFwCur.Bottom + 12; }
            if (_cardFwUpd != null)
            {
                _cardFwUpd.Top = p5Y; _cardFwUpd.Width = w;
                if (_txtManifestUrl != null) _txtManifestUrl.Width = Math.Max(220, w - 318);
                if (_btnCheckUpdate != null) _btnCheckUpdate.Left = w - 292;
                if (_btnOpenOfficial != null) _btnOpenOfficial.Left = w - 150;
                if (_lblFwCheckResult != null) _lblFwCheckResult.Width = w - 32;
                if (_cmbReleases != null) _cmbReleases.Width = Math.Max(220, Math.Min(540, w - 340));
                if (_lblFwSha != null) _lblFwSha.Left = w - _lblFwSha.Width - 16;
                if (_txtChangelog != null) _txtChangelog.Width = w - 32;
                int fwBtnGap = 10, fwBtnW = Math.Max(120, (w - 32 - fwBtnGap * 3) / 4);
                Button[] fwBtns = new[] { _btnDoUpdate, _btnDoRollback, _btnClearPersist, _btnCleanTemp };
                for (int bi = 0; bi < fwBtns.Length; bi++) if (fwBtns[bi] != null) { int left = 16 + bi * (fwBtnW + fwBtnGap); fwBtns[bi].SetBounds(left, 356, bi == 3 ? Math.Max(120, w - 16 - left) : fwBtnW, 38); }
                if (_lblFwFlashWarn != null) _lblFwFlashWarn.SetBounds(16, 402, w - 32, 32);
                _cardFwUpd.Height = 442;
            }

            if (_cardAppTheme != null)
            {
                _cardAppTheme.Width = w;
                int swW = Math.Max(96, (w - 32 - 36) / 4);
                for (int i = 0; i < 8; i++) if (_themeSwatches[i] != null) _themeSwatches[i].SetBounds(16 + (i % 4) * (swW + 12), 84 + (i / 4) * 48, swW, 40);
            }
            bool setSingleCol = (w < (int)(860 * Math.Min(1.3f, scale)));
            int setHalfW = setSingleCol ? w : (w - gap) / 2;
            int setMidY = (_cardAppTheme != null) ? (_cardAppTheme.Bottom + 14) : 186;
            if (_cardAppBg != null)
            {
                _cardAppBg.SetBounds(0, setMidY, setHalfW, 290);
                if (_lblAppBgPath != null) _lblAppBgPath.Width = Math.Max(120, setHalfW - 32);
                int fBtnW = Math.Max(78, (setHalfW - 32 - 12) / 3);
                for (int i = 0; i < 3; i++) if (_fitModeBtns[i] != null) _fitModeBtns[i].SetBounds(16 + i * (fBtnW + 6), 128, fBtnW, 30);
                if (_sldAppZoom != null) _sldAppZoom.Width = setHalfW - 32;
                if (_lblAppZoomVal != null) _lblAppZoomVal.Left = setHalfW - 110;
                int subHalf = Math.Max(90, (setHalfW - 32 - 14) / 2);
                if (_sldAppOffX != null) _sldAppOffX.Width = subHalf;
                if (_lblAppOffXVal != null) _lblAppOffXVal.Left = 16 + subHalf - 64;
                int rxOff = 16 + subHalf + 14;
                if (_lblAppOffYTitle != null) _lblAppOffYTitle.Left = rxOff;
                if (_sldAppOffY != null) { _sldAppOffY.Left = rxOff; _sldAppOffY.Width = subHalf; }
                if (_lblAppOffYVal != null) _lblAppOffYVal.Left = rxOff + subHalf - 64;
            }
            if (_cardAppAlpha != null)
            {
                int ax = setSingleCol ? 0 : (setHalfW + gap), ay = setSingleCol && _cardAppBg != null ? (_cardAppBg.Bottom + 14) : setMidY, aw = setSingleCol ? w : (w - ax);
                _cardAppAlpha.SetBounds(ax, ay, aw, 290);
                if (_sldAppDim != null) _sldAppDim.Width = aw - 32;
                if (_sldAppCard != null) _sldAppCard.Width = aw - 32;
                if (_sldAppBorderAlpha != null) _sldAppBorderAlpha.Width = aw - 32;
                if (_sldAppCtlAlpha != null) _sldAppCtlAlpha.Width = aw - 32;
                if (_sldAppBorder != null) _sldAppBorder.Width = aw - 32;
                if (_lblAppDimVal != null) _lblAppDimVal.Left = aw - 96;
                if (_lblAppCardVal != null) _lblAppCardVal.Left = aw - 96;
                if (_lblAppBorderAlphaVal != null) _lblAppBorderAlphaVal.Left = aw - 96;
                if (_lblAppCtlAlphaVal != null) _lblAppCtlAlphaVal.Left = aw - 96;
                if (_lblAppBorderVal != null) _lblAppBorderVal.Left = aw - 96;
            }
            int sysTop = Math.Max(_cardAppBg != null ? _cardAppBg.Bottom : 0, _cardAppAlpha != null ? _cardAppAlpha.Bottom : 0) + 14;
            if (_cardAppSys != null) { _cardAppSys.SetBounds(0, sysTop, w, 126); if (_tglWinEppSys != null) _tglWinEppSys.Left = w - 62; if (_btnForceOffEppSys != null) _btnForceOffEppSys.Left = w - 200; if (_lblWinEppSys != null) _lblWinEppSys.Width = Math.Max(220, w - 230); sysTop = _cardAppSys.Bottom + 14; }
            if (_cardAppCredit != null) { _cardAppCredit.SetBounds(0, sysTop, w, 102); }
        }

        void ApplyExpertModeVisibility()
        {
            bool exp = _expertMode;
            if (_btnToggleDev != null)
            {
                _btnToggleDev.Visible = exp;
                if (!exp) { _showDevRegs = false; if (_cardTel != null) _cardTel.Visible = false; if (_cardDbg != null) _cardDbg.Visible = false; }
            }
            DoResponsiveRelayout();
        }

        // ====================================================================
        // Page 0 · 性能总览（V4 同款横向双排按钮 + 支持 2K+16K / 2K+20K 硬件帧同步！）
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

            for (int i = 0; i < 4; i++)
            {
                int hz = _rateVals[i];
                var b = new Button { Text = hz + " Hz", Location = new Point(108 + i * 90, 48), Size = new Size(84, 34), FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI", 9.0f, FontStyle.Bold), Cursor = Cursors.Hand };
                b.Click += (s, e) => OnUsbRatePicked(hz);
                _rateBtns[i] = b; _cardFreqHub.Controls.Add(b);
            }
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                var b = new Button { Text = "", Location = new Point(108 + i * 90, 92), Size = new Size(84, 34), FlatStyle = FlatStyle.Flat, Font = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Bold), Cursor = Cursors.Hand };
                b.Click += (s, e) => OnScanButtonClicked(idx);
                _scanBtns[i] = b; _cardFreqHub.Controls.Add(b);
            }
            _lblFpsHint = new Label { Location = new Point(16, 132), Size = new Size(LEFT_COL_W - 32, 20), ForeColor = UiTheme.Dim, Font = new Font("Microsoft YaHei UI", 8.0f) };
            _cardFreqHub.Controls.Add(_lblFpsHint);
            p.Controls.Add(_cardFreqHub);

            // --- Card 2：硬件帧同步开关（V4 同款极简大白话）+ Flash 持久化状态 ---
            _cardFrameSync = new CardPanel { Location = new Point(0, 166), Size = new Size(LEFT_COL_W, 136), CardTitle = L("硬件帧同步 & 掉电持久化 (OpenV3 v1.20.00)", "Hardware Frame Sync & Flash Persist (OpenV3)"), CardSubtitle = "" };
            _tglFrameSync = new ToggleSwitch { Location = new Point(16, 48), Size = new Size(46, 24), Checked = false };
            _tglFrameSync.CheckedChanged += (s, e) => {
                if (_loadingUi) return;
                MarkDirty(true);
                SyncFrameSyncGuardUi();
                SetStatus(_tglFrameSync.Checked
                    ? L("已勾选「开启硬件帧同步」（无线 1K/2K/4K/8K + 16K 闭环锁相，传感页 MotionSync/休眠已自动锁定防冲突），点右下角「保存修改」生效！", "HW Frame Sync enabled (1K–8K + 16K lock) — click Save to persist to Flash!")
                    : L("已勾选「关闭硬件帧同步」（自由异步高刷模式），点右下角「保存修改」生效。", "HW Frame Sync disabled — click Save to apply."), UiTheme.Warn);
            };
            _lblFrameSyncTitle = new Label { Text = L("开启硬件帧同步（支持 2K+16K / 4K+16K / 8K+16K 自动锁相）", "Enable Hardware Frame Sync (Auto 1K–8K Lock)"), Location = new Point(72, 50), Size = new Size(280, 22), AutoEllipsis = true, ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold) };
            _btnFlashRefreshQuick = MakeMiniBtn(L("读遥测", "Sync Info"), new Point(LEFT_COL_W - 226, 46), 80); _btnFlashRefreshQuick.Height = 28;
            _btnFlashRefreshQuick.Click += (s, e) => RunSideBySideRegReadback();
            _btnFlashClearQuick = MakeMiniBtn(L("清槽恢复原厂", "Clear & Stock"), new Point(LEFT_COL_W - 138, 46), 122); _btnFlashClearQuick.Height = 28;
            _btnFlashClearQuick.BackColor = UiTheme.WarnSoft; _btnFlashClearQuick.ForeColor = UiTheme.Warn; _btnFlashClearQuick.FlatAppearance.BorderColor = UiTheme.Warn;
            _btnFlashClearQuick.Click += (s, e) => RestoreSensorBaseline();
            _lblFlashStateBig = new Label { Text = L("等待连接 Viper V3 Pro...", "Waiting for Viper V3 Pro..."), Location = new Point(16, 82), Size = new Size(LEFT_COL_W - 32, 22), AutoEllipsis = true, ForeColor = UiTheme.Muted, Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold) };
            _lblFlashSubHint = new Label { Text = L("像 V4 Pro 一样零参数全自动锁相：硬件定时捕获传感器帧脉冲，消除异步拍频抖动，断电重启自动生效。", "Zero-tuning hardware phase lock like V4 Pro; eliminates beat jitter and persists across reboots."), Location = new Point(16, 106), Size = new Size(LEFT_COL_W - 32, 20), AutoEllipsis = true, ForeColor = UiTheme.Dim, Font = new Font("Microsoft YaHei UI", 7.9f) };
            _cardFrameSync.Controls.AddRange(new Control[] { _tglFrameSync, _lblFrameSyncTitle, _btnFlashRefreshQuick, _btnFlashClearQuick, _lblFlashStateBig, _lblFlashSubHint });
            p.Controls.Add(_cardFrameSync);

            // --- Card 3：4 套一键手感组合预设（与 V4P 风格统一 · 仅组合死区与落地平滑，保留当前刷新率！） ---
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
                L("死区 32 + 平滑 2（保留当前刷新率）\n关 MotionSync · 保持原厂高DPI/降档无撕裂", "DZ 32 + Smooth 2 (keeps FPS)\nMSync OFF · Safe stock baseline"),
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

            // --- 右栏：DPI (35K) / LOD / 电源+单灯 / Windows 加速 ---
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
        // Page 1 · 手感精细调校（3 条 V4 同款带刻度锚点 SmoothSlider 滑轨！）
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

            // 1. 静止死区滑轨 (0 - 63 连续滑轨，与 V4 Pro 100% 逐刻度一致！)
            cAdv.Controls.Add(new Label { Text = L("静止死区", "Rest Deadzone"), Location = new Point(16, 78), AutoSize = true, ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 9.3f, FontStyle.Bold) });
            cAdv.Controls.Add(new Label { Text = L("越小越灵敏（微动即响应）；越大越能过滤手抖与鼠标垫底噪", "Lower = instant micro-aim; higher = filters jitter"), Location = new Point(96, 80), AutoSize = true, ForeColor = UiTheme.Muted, Font = new Font("Microsoft YaHei UI", 8.0f) });
            _lblDzVal = new Label { Location = new Point(CARD_W - 290, 78), Size = new Size(274, 20), ForeColor = UiTheme.Accent, Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleRight };
            _sldDeadzone = new SmoothSlider { Location = new Point(16, 100), Size = new Size(CARD_W - 32, 48), Minimum = 0, Maximum = 63, Accent = UiTheme.Accent, FormatBubble = (v) => DescribeDeadzone(v, _zh) };
            _sldDeadzone.Markers.Add(new SliderMarker(0, L("0 零门槛", "0 Off"), UiTheme.Accent));
            _sldDeadzone.Markers.Add(new SliderMarker(20, L("20 轻稳", "20"), UiTheme.Muted));
            _sldDeadzone.Markers.Add(new SliderMarker(32, L("32 V3P默认", "32 V3P"), UiTheme.Warn));
            _sldDeadzone.Markers.Add(new SliderMarker(40, L("40 V4P默认", "40 V4P"), UiTheme.Err));
            _sldDeadzone.Markers.Add(new SliderMarker(63, L("63 最大", "63"), UiTheme.Muted));
            _sldDeadzone.ValueChanged += (s, e) => { _lblDzVal.Text = DescribeDeadzone(_sldDeadzone.Value, _zh); SyncComboHighlightFromSliders(); if (!_loadingUi) MarkDirty(true); };

            // 2. 落地平滑滑轨 (0 - 32 连续滑轨，与 V4 Pro 100% 逐刻度一致！b0C:4D + b18:54 同字节直写)
            cAdv.Controls.Add(new Label { Text = L("落地平滑", "Landing Smooth"), Location = new Point(16, 156), AutoSize = true, ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 9.3f, FontStyle.Bold) });
            cAdv.Controls.Add(new Label { Text = L("控制抬鼠放回桌面时的阻尼过滤；越小越干脆，越大越柔和稳重", "Controls damping when landing the mouse; lower = crisper"), Location = new Point(96, 158), AutoSize = true, ForeColor = UiTheme.Muted, Font = new Font("Microsoft YaHei UI", 8.0f) });
            _lblLandVal = new Label { Location = new Point(CARD_W - 290, 156), Size = new Size(274, 20), ForeColor = UiTheme.Cyan, Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleRight };
            _sldLanding = new SmoothSlider { Location = new Point(16, 178), Size = new Size(CARD_W - 32, 48), Minimum = 0, Maximum = 32, Accent = UiTheme.Cyan, FormatBubble = (v) => DescribeLanding(v, _zh) };
            _sldLanding.Markers.Add(new SliderMarker(0, L("0 零平滑", "0 Off"), UiTheme.Cyan));
            _sldLanding.Markers.Add(new SliderMarker(2, L("2 V3P默认", "2 V3P"), UiTheme.Accent));
            _sldLanding.Markers.Add(new SliderMarker(8, L("8 轻柔", "8 Light"), UiTheme.Muted));
            _sldLanding.Markers.Add(new SliderMarker(16, L("16 偏柔", "16 Soft"), UiTheme.Warn));
            _sldLanding.Markers.Add(new SliderMarker(32, L("32 V4P默认", "32 V4P"), UiTheme.Err));
            _sldLanding.ValueChanged += (s, e) => { _lblLandVal.Text = DescribeLanding(_sldLanding.Value, _zh); SyncComboHighlightFromSliders(); if (!_loadingUi) MarkDirty(true); };

            // 3. 高 DPI 平滑滑轨 (V3 Pro 0x59 独有 · 建议保持原厂「轻度 0x80」防异常)
            cAdv.Controls.Add(new Label { Text = L("高 DPI 平滑", "High-DPI Smooth"), Location = new Point(16, 234), AutoSize = true, ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 9.3f, FontStyle.Bold) });
            cAdv.Controls.Add(new Label { Text = L("V3P (0x59) 独有滤波项；原厂默认「轻度 (0x80)」，建议保持原厂以防高频断点", "V3P (0x59) specific filter; stock default is Light (0x80), keep stock for stability"), Location = new Point(112, 236), AutoSize = true, ForeColor = UiTheme.Muted, Font = new Font("Microsoft YaHei UI", 8.0f) });
            _lblHighDpiVal = new Label { Location = new Point(CARD_W - 290, 234), Size = new Size(274, 20), ForeColor = UiTheme.Accent, Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleRight };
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

            // 3 个实机验证大白话开关
            _chkDisableRest = new CheckBox { Text = L("禁止传感器休眠（零唤醒延迟 · 推荐）", "Disable Sensor Rest (Zero wake lag)"), Location = new Point(16, 316), AutoSize = true, ForeColor = UiTheme.Text };
            _chkMotionSync  = new CheckBox { Text = L("动作同步 Motion Sync（平滑轨迹 · 略增半帧延迟，原厂默认开）", "Motion Sync (Smoother · slight latency, stock ON)"), Location = new Point(360, 316), AutoSize = true, ForeColor = UiTheme.Text };
            _chkDownshift   = new CheckBox { Text = L("关闭静置降档（实验项 b05:44 · 原厂关，开启可能引起断点）", "Disable Idle Downshift (Experimental b05:44 · keep OFF)"), Location = new Point(16, 344), AutoSize = true, ForeColor = UiTheme.Muted };
            _chkMotionSync.CheckedChanged += (s, e) => { if (!_loadingUi) MarkDirty(true); };
            _chkDownshift.CheckedChanged += (s, e) => {
                if (!_loadingUi)
                {
                    MarkDirty(true);
                    if (_chkDownshift.Checked)
                        SetStatus(L("⚠ 实验项：开启「关闭静置降档 (b05:44)」可能引起甩鼠断点撕裂，若异常按 Ctrl+Shift+R 或取消勾选即可！", "⚠ Experimental: b05:44 bit6 may cause tracking skips; uncheck or Ctrl+Shift+R to reset."), UiTheme.Warn);
                }
            };
            _chkDisableRest.CheckedChanged += (s, e) => { if (!_loadingUi) MarkDirty(true); };

            cAdv.Controls.AddRange(new Control[] {
                _lblHookNotice, _btnToggleDev, _btnRestoreSensor,
                _lblDzVal, _sldDeadzone, _lblLandVal, _sldLanding, _lblHighDpiVal, _sldHighDpi,
                _chkMotionSync, _chkDownshift, _chkDisableRest
            });
            p.Controls.Add(cAdv);

            // Card 2：实时寄存器核对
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
            _cardDbg.Controls.Add(new Label { Text = "Bank:", Location = new Point(16, 49), AutoSize = true, ForeColor = UiTheme.Muted });
            _numDbgBank = MakeNum(0, 31, 0, 1, new Point(62, 46), 60);
            _cardDbg.Controls.Add(new Label { Text = "Reg(Hex):", Location = new Point(136, 49), AutoSize = true, ForeColor = UiTheme.Muted });
            _numDbgReg = MakeNum(0, 0x7E, 0, 1, new Point(208, 46), 68); _numDbgReg.Hexadecimal = true;
            _cardDbg.Controls.Add(new Label { Text = "Val(Hex):", Location = new Point(290, 49), AutoSize = true, ForeColor = UiTheme.Muted });
            _numDbgVal = MakeNum(0, 0xFF, 0, 1, new Point(358, 46), 68); _numDbgVal.Hexadecimal = true;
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
                    MessageBox.Show(this, L("防砖拦截：禁止向 b06:62 写入 0x00！该操作会导致 Focus Pro 35K (0x59) 光学引擎停振、光标彻底不动。", "Safety Block: Writing 0x00 to b06:62 stalls the Focus Pro 35K optical engine!"), "OpenMouseHub", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (_transport.SpiWriteVerified(b, r, v)) { _lblDbgOut.ForeColor = UiTheme.Accent; _lblDbgOut.Text = string.Format("OK -> 0x{0:X2}", v); ReadSnapshotAndBind(); } else { _lblDbgOut.ForeColor = UiTheme.Err; _lblDbgOut.Text = "WRITE FAIL"; }
            };
            _cardDbg.Controls.AddRange(new Control[] { _numDbgBank, _numDbgReg, _numDbgVal, _btnDbgRead, _chkDbgUnlockWrite, _btnDbgWrite, _lblDbgOut });
            p.Controls.Add(_cardDbg);
        }

        // Page 2 / 4 / 5 / 6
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
            cDyn.Controls.Add(new Label { Text = L("模式:", "Mode:"), Location = new Point(220, 54), AutoSize = true, ForeColor = UiTheme.Muted });
            _cmbDynMode = new DarkComboBox { Location = new Point(268, 49), Width = 220 };
            _cmbDynMode.Items.AddRange(new object[] { L("0 · 经典 (Classic)", "0 · Classic"), L("1 · 自然 (Natural)", "1 · Natural"), L("2 · 阶跃 (Jump)", "2 · Jump"), L("3 · 自定义曲线 (Custom)", "3 · Custom") });
            _cmbDynMode.SelectedIndex = 3; _cmbDynMode.SelectedIndexChanged += (s, e) => _curveCanvas.Interactive = (_cmbDynMode.SelectedIndex == 3);
            cDyn.Controls.Add(new Label { Text = L("速度阈值:", "Threshold:"), Location = new Point(512, 54), AutoSize = true, ForeColor = UiTheme.Muted });
            _numDynThresh = MakeNum(0, 250, 50, 5, new Point(588, 50), 82);
            _btnCurveFlat = MakeMiniBtn(L("拉平 1.0x", "Flatten 1.0x"), new Point(CARD_W - 134, 48), 118);
            _btnCurveFlat.Click += (s, e) => { for (int i = 0; i < _curveCanvas.Nodes.Length; i++) _curveCanvas.Nodes[i] = 1.0f; _curveCanvas.Invalidate(); };
            _curveCanvas = new CurveCanvas { Location = new Point(16, 92), Size = new Size(CARD_W - 32, 366) };
            cDyn.Controls.AddRange(new Control[] { _chkDynEn, _cmbDynMode, _numDynThresh, _btnCurveFlat, _curveCanvas }); p.Controls.Add(cDyn);
        }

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

        void BuildPageFirmware(Panel p)
        {
            p.AutoScroll = true;
            _cardFwCredit = new CardPanel { Location = new Point(0, 0), Size = new Size(CARD_W, 134), CardTitle = L("【刷机须知】原厂硬件白名单保护与合规声明", "[Flashing Notice] Genuine Hardware Whitelist & Compliance"), CardSubtitle = L("仅基于原厂正品标准硬件测试验证 · 严禁商用 · 双层防变砖白名单拦截", "Genuine factory hardware only · Non-commercial · Dual-layer whitelist") };
            var lblNotice = new Label { Location = new Point(16, 46), Size = new Size(CARD_W - 224, 76), ForeColor = UiTheme.Warn, Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Text = L(ViperTransport.FLASH_DISCLAIMER_ZH + "\n\nOpenV3 v1.20.01 由 Qiye-Theideamaker & loannes 从头自研，内置上位机 7 项原厂特征白名单 + 固件 0x59 芯片 ID 硬件熔断。", ViperTransport.FLASH_DISCLAIMER_EN + "\n\nOpenV3 v1.20.01 by Qiye-Theideamaker & loannes. Enforces 7-point PC whitelist + 0x59 firmware fuse.") };
            var bCheck = MakeMiniBtn(L("原厂硬件白名单校验", "Verify Hardware"), new Point(CARD_W - 190, 46), 174); bCheck.Height = 32; bCheck.BackColor = UiTheme.CyanSoft; bCheck.ForeColor = UiTheme.Cyan; bCheck.FlatAppearance.BorderColor = UiTheme.Cyan; bCheck.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold); bCheck.Anchor = AnchorStyles.Top | AnchorStyles.Right; bCheck.Click += (s, e) => RunHardwareWhitelistCheckInteractive();
            var b1 = MakeMiniBtn(L("访问开源仓库", "Open GitHub Repo"), new Point(CARD_W - 190, 86), 174); b1.Height = 32; b1.BackColor = UiTheme.AccentSoft; b1.ForeColor = UiTheme.Accent; b1.FlatAppearance.BorderColor = UiTheme.Accent; b1.Anchor = AnchorStyles.Top | AnchorStyles.Right; b1.Click += (s, e) => { try { Process.Start(new ProcessStartInfo { FileName = ErrorReporter.V4P_REPO_URL, UseShellExecute = true }); } catch { } };
            _cardFwCredit.Controls.AddRange(new Control[] { lblNotice, bCheck, b1 }); p.Controls.Add(_cardFwCredit);

            var cCur = new CardPanel { Location = new Point(0, 146), Size = new Size(CARD_W, 122), CardTitle = L("当前设备实时固件版本", "Live Device Firmware"), CardSubtitle = L("支持原厂 v1.14.00 与全自研 OpenV3 v1.20.01 (硬件帧同步 + 白名单熔断)", "Supports stock v1.14.00 & OpenV3 v1.20.01 (Frame Sync + HW Whitelist)") };
            _cardFwCur = cCur;
            _lblFwCurBig = new Label { Location = new Point(16, 48), Size = new Size(640, 30), Font = new Font("Segoe UI", 14f, FontStyle.Bold), ForeColor = UiTheme.Accent };
            _lblFwDongle = new Label { Location = new Point(664, 54), Size = new Size(CARD_W - 680, 22), Font = new Font("Microsoft YaHei UI", 9.2f), ForeColor = UiTheme.Text, TextAlign = ContentAlignment.MiddleRight };
            _lblFwConnHint = new Label { Location = new Point(16, 86), Size = new Size(CARD_W - 32, 24), Font = new Font("Microsoft YaHei UI", 8.8f), ForeColor = UiTheme.Muted };
            cCur.Controls.AddRange(new Control[] { _lblFwCurBig, _lblFwDongle, _lblFwConnHint }); p.Controls.Add(cCur);

            var cUpd = new CardPanel { Location = new Point(0, 242), Size = new Size(CARD_W, 442), CardTitle = L("本地固件更新器扫描与一键回滚原厂", "Local Updater & Stock Rollback"), CardSubtitle = L("自动扫描 patched_v3\\ 与 patched\\ · 刷机必须用 USB 有线直连 (00C0)", "Scans patched_v3\\ · USB Wired (00C0) required") };
            _cardFwUpd = cUpd;
            cUpd.Controls.Add(new Label { Text = L("自定义扫描目录 (留空默认扫 patched_v3\\ 与 patched\\):", "Custom folder (blank = patched_v3\\):"), Location = new Point(16, 48), AutoSize = true, ForeColor = UiTheme.Muted });
            _txtManifestUrl = new TextBox { Location = new Point(16, 70), Size = new Size(CARD_W - 318, 28), BackColor = UiTheme.Input, ForeColor = UiTheme.Text, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Consolas", 9f) };
            _btnCheckUpdate = MakeMiniBtn(L("重新扫描", "Rescan"), new Point(CARD_W - 292, 68), 134); _btnCheckUpdate.BackColor = UiTheme.AccentSoft; _btnCheckUpdate.ForeColor = UiTheme.Accent; _btnCheckUpdate.FlatAppearance.BorderColor = UiTheme.Accent; _btnCheckUpdate.Click += (s, e) => CheckFirmwareUpdates(false);
            _btnOpenOfficial = MakeMiniBtn(L("雷蛇官方页", "Razer Support"), new Point(CARD_W - 150, 68), 134); _btnOpenOfficial.Click += (s, e) => { try { Process.Start(new ProcessStartInfo { FileName = "https://mysupport.razer.com/app/answers/detail/a_id/14169/", UseShellExecute = true }); } catch { } };
            _lblFwCheckResult = new Label { Location = new Point(16, 106), Size = new Size(CARD_W - 32, 22), Font = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Bold), ForeColor = UiTheme.Accent };
            cUpd.Controls.Add(new Label { Text = L("本地固件列表:", "Detected Releases:"), Location = new Point(16, 140), AutoSize = true, ForeColor = UiTheme.Muted });
            _cmbReleases = new DarkComboBox { Location = new Point(140, 136), Width = 540 }; _cmbReleases.SelectedIndexChanged += (s, e) => ShowSelectedReleaseDetails();
            _lblFwSha = new Label { Location = new Point(692, 140), Size = new Size(CARD_W - 708, 22), Font = new Font("Microsoft YaHei UI", 8.6f), ForeColor = UiTheme.Muted, TextAlign = ContentAlignment.MiddleRight };
            _txtChangelog = new TextBox { Location = new Point(16, 174), Size = new Size(CARD_W - 32, 168), Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = UiTheme.Bg, ForeColor = UiTheme.Text, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Microsoft YaHei UI", 9.1f) };
            UiTheme.ApplyDarkScrollbars(_txtChangelog);
            _btnDoUpdate = new Button { Text = L("启动所选固件更新器", "Launch Updater"), Location = new Point(16, 356), Size = new Size(240, 38), BackColor = UiTheme.Accent, ForeColor = Color.FromArgb(6, 18, 22), FlatStyle = FlatStyle.Flat, Font = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Bold), Cursor = Cursors.Hand }; _btnDoUpdate.FlatAppearance.BorderSize = 0; _btnDoUpdate.Click += (s, e) => RunSelectedFirmwareUpdate();
            _btnDoRollback = new Button { Text = L("一键回滚原厂 v1.14.00", "Rollback v1.14.00"), Location = new Point(266, 356), Size = new Size(240, 38), BackColor = UiTheme.WarnSoft, ForeColor = UiTheme.Warn, FlatStyle = FlatStyle.Flat, Font = new Font("Microsoft YaHei UI", 8.9f, FontStyle.Bold), Cursor = Cursors.Hand }; _btnDoRollback.FlatAppearance.BorderColor = UiTheme.Warn; _btnDoRollback.FlatAppearance.BorderSize = 1; _btnDoRollback.Click += (s, e) => RunRollbackToStock();
            _btnClearPersist = new Button { Text = L("恢复原厂传感基线", "Reset Sensor Stock"), Location = new Point(516, 356), Size = new Size(240, 38), BackColor = UiTheme.Card2, ForeColor = UiTheme.Cyan, FlatStyle = FlatStyle.Flat, Font = new Font("Microsoft YaHei UI", 8.9f, FontStyle.Bold), Cursor = Cursors.Hand }; _btnClearPersist.FlatAppearance.BorderColor = UiTheme.Cyan; _btnClearPersist.FlatAppearance.BorderSize = 1; _btnClearPersist.Click += (s, e) => RunClearPersistentSensor();
            _btnCleanTemp = new Button { Text = L("清理更新器残留", "Clean Temp"), Location = new Point(766, 356), Size = new Size(240, 38), BackColor = UiTheme.Input, ForeColor = UiTheme.Text, FlatStyle = FlatStyle.Flat, Font = new Font("Microsoft YaHei UI", 8.9f, FontStyle.Bold), Cursor = Cursors.Hand }; _btnCleanTemp.FlatAppearance.BorderColor = UiTheme.Border; _btnCleanTemp.FlatAppearance.BorderSize = 1; _btnCleanTemp.Click += (s, e) => { int r1, r2; FirmwareManager.CleanAllUpdaterTempResidue(null, out r1, out r2); SetStatus(string.Format(L("✓ 已清理 {0} 项残留", "✓ Cleaned {0}"), r1), UiTheme.Accent); };
            _lblFwFlashWarn = new Label { Location = new Point(16, 402), Size = new Size(CARD_W - 32, 32), ForeColor = UiTheme.Err, Font = new Font("Microsoft YaHei UI", 8.4f, FontStyle.Bold), Text = L("⚠ 刷机红线：拔掉无线接收器、仅插 USB 线 (00C0)；双设备界面只点右侧鼠标更新，严禁点左侧接收器！", "⚠ WARNING: Unplug dongle, USB (00C0) only, ONLY update right-side Mouse!") };
            cUpd.Controls.AddRange(new Control[] { _txtManifestUrl, _btnCheckUpdate, _btnOpenOfficial, _lblFwCheckResult, _cmbReleases, _lblFwSha, _txtChangelog, _btnDoUpdate, _btnDoRollback, _btnClearPersist, _btnCleanTemp, _lblFwFlashWarn });
            p.Controls.Add(cUpd);
        }

        void BuildPageAppearance(Panel p)
        {
            p.AutoScroll = true;
            _cardAppTheme = new CardPanel { Location = new Point(0, 0), Size = new Size(CARD_W, 186), CardTitle = L("主题色（全矩阵同步生效）", "Theme Color (Shared across Hub)"), CardSubtitle = "" };
            _tglAutoAccent = new ToggleSwitch { Location = new Point(16, 48), OnColor = UiTheme.Accent }; _tglAutoAccent.SetCheckedSilent(_prefs.AutoAccentFromBg);
            _tglAutoAccent.CheckedChanged += (s, e) => { _prefs.AutoAccentFromBg = _tglAutoAccent.Checked; RefreshAdaptiveAccentAndApply(true); };
            _cardAppTheme.Controls.Add(_tglAutoAccent);
            _cardAppTheme.Controls.Add(new Label { Text = L("跟随壁纸取色", "Match wallpaper"), Location = new Point(70, 50), AutoSize = true, ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 8.9f, FontStyle.Bold) });
            var btnCustomColor = MakeMiniBtn(L("自定义取色...", "Pick Color..."), new Point(CARD_W - 140, 44), 124); btnCustomColor.Height = 28; btnCustomColor.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnCustomColor.Click += (s, e) => { using (var cd = new ColorDialog { Color = UiTheme.Accent, FullOpen = true }) { if (cd.ShowDialog(this) != DialogResult.OK) return; _prefs.AutoAccentFromBg = false; _tglAutoAccent.SetCheckedSilent(false); _prefs.AccentRgb = cd.Color.ToArgb(); RefreshAdaptiveAccentAndApply(true); } };
            _cardAppTheme.Controls.Add(btnCustomColor);
            int swW = (CARD_W - 32 - 36) / 4;
            for (int i = 0; i < 8; i++) { int idx = i; var sw = new ThemeSwatchButton { Location = new Point(16 + (i % 4) * (swW + 12), 84 + (i / 4) * 48), Size = new Size(swW, 40), SwatchColor = UiTheme.PresetColors[i], SwatchName = _zh ? UiTheme.PresetNamesZh[i] : UiTheme.PresetNamesEn[i] }; sw.Click += (s, e) => { _prefs.AutoAccentFromBg = false; _tglAutoAccent.SetCheckedSilent(false); _prefs.AccentRgb = UiTheme.PresetColors[idx].ToArgb(); RefreshAdaptiveAccentAndApply(true); }; _themeSwatches[i] = sw; _cardAppTheme.Controls.Add(sw); }
            p.Controls.Add(_cardAppTheme);

            int setHalfW = (CARD_W - 16) / 2;
            _cardAppBg = new CardPanel { Location = new Point(0, 198), Size = new Size(setHalfW, 290), CardTitle = L("自定义壁纸与缩放构图", "Wallpaper & Zoom"), CardSubtitle = "" };
            var btnPickBg = MakeMiniBtn(L("选择壁纸", "Choose Image"), new Point(16, 48), 110); btnPickBg.Height = 30; btnPickBg.BackColor = UiTheme.AccentSoft; btnPickBg.ForeColor = UiTheme.Accent; btnPickBg.FlatAppearance.BorderColor = UiTheme.Accent; btnPickBg.Click += (s, e) => PickCustomWallpaper();
            var btnClearBg = MakeMiniBtn(L("清除", "Clear"), new Point(134, 48), 76); btnClearBg.Height = 30; btnClearBg.Click += (s, e) => ClearCustomWallpaper();
            var btnResetBgTransform = MakeMiniBtn(L("复位 100%", "Reset"), new Point(218, 48), 96); btnResetBgTransform.Height = 30; btnResetBgTransform.Click += (s, e) => { _prefs.BgZoomPct = 100; _prefs.BgOffsetX = 0; _prefs.BgOffsetY = 0; _sldAppZoom.SetValueImmediate(100); _sldAppOffX.SetValueImmediate(0); _sldAppOffY.SetValueImmediate(0); SyncAppearancePageUi(); RebuildWallpaperCache(); _prefs.Save(); };
            _lblAppBgPath = new Label { Location = new Point(16, 84), Size = new Size(setHalfW - 32, 18), ForeColor = UiTheme.Muted, Font = new Font("Microsoft YaHei UI", 8.0f), AutoEllipsis = true };
            _cardAppBg.Controls.AddRange(new Control[] { btnPickBg, btnClearBg, btnResetBgTransform, _lblAppBgPath });
            string[] fitLabels = { L("填充裁切", "Cover"), L("完整显示", "Contain"), L("拉伸铺满", "Stretch") };
            for (int i = 0; i < 3; i++) { int m = i; var fb = MakeMiniBtn(fitLabels[i], new Point(16 + i * 110, 128), 104); fb.Height = 30; fb.Click += (s, e) => { _prefs.BgFitMode = m; SyncAppearancePageUi(); RebuildWallpaperCache(); _prefs.Save(); }; _fitModeBtns[i] = fb; _cardAppBg.Controls.Add(fb); }
            _cardAppBg.Controls.Add(new Label { Text = L("图像缩放", "Zoom"), Location = new Point(16, 170), AutoSize = true, ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 8.5f) });
            _lblAppZoomVal = new Label { Location = new Point(setHalfW - 110, 170), Size = new Size(94, 18), TextAlign = ContentAlignment.MiddleRight, ForeColor = UiTheme.Accent, Font = new Font("Consolas", 9.0f, FontStyle.Bold) };
            _sldAppZoom = new SmoothSlider { Location = new Point(16, 190), Size = new Size(setHalfW - 32, 26), Minimum = 50, Maximum = 250, Compact = true, Accent = UiTheme.Accent }; _sldAppZoom.SetValueImmediate(_prefs.BgZoomPct); _sldAppZoom.ValueChanged += (s, e) => { _prefs.BgZoomPct = _sldAppZoom.Value; _lblAppZoomVal.Text = _prefs.BgZoomPct + "%"; RebuildWallpaperCache(); _prefs.Save(); };
            int subHalf = (setHalfW - 32 - 14) / 2;
            _cardAppBg.Controls.Add(new Label { Text = L("水平 (X)", "Pan X"), Location = new Point(16, 226), AutoSize = true, ForeColor = UiTheme.Muted, Font = new Font("Microsoft YaHei UI", 8.2f) });
            _lblAppOffXVal = new Label { Location = new Point(16 + subHalf - 64, 226), Size = new Size(64, 18), TextAlign = ContentAlignment.MiddleRight, ForeColor = UiTheme.Cyan, Font = new Font("Consolas", 8.4f, FontStyle.Bold) };
            _sldAppOffX = new SmoothSlider { Location = new Point(16, 246), Size = new Size(subHalf, 24), Minimum = -100, Maximum = 100, Compact = true, Accent = UiTheme.Cyan }; _sldAppOffX.SetValueImmediate(_prefs.BgOffsetX); _sldAppOffX.ValueChanged += (s, e) => { _prefs.BgOffsetX = _sldAppOffX.Value; _lblAppOffXVal.Text = (_prefs.BgOffsetX > 0 ? "+" : "") + _prefs.BgOffsetX + "%"; RebuildWallpaperCache(); _prefs.Save(); };
            int rxOff = 16 + subHalf + 14;
            _lblAppOffYTitle = new Label { Text = L("垂直 (Y)", "Pan Y"), Location = new Point(rxOff, 226), AutoSize = true, ForeColor = UiTheme.Muted, Font = new Font("Microsoft YaHei UI", 8.2f) };
            _lblAppOffYVal = new Label { Location = new Point(rxOff + subHalf - 64, 226), Size = new Size(64, 18), TextAlign = ContentAlignment.MiddleRight, ForeColor = UiTheme.Cyan, Font = new Font("Consolas", 8.4f, FontStyle.Bold) };
            _sldAppOffY = new SmoothSlider { Location = new Point(rxOff, 246), Size = new Size(subHalf, 24), Minimum = -100, Maximum = 100, Compact = true, Accent = UiTheme.Cyan }; _sldAppOffY.SetValueImmediate(_prefs.BgOffsetY); _sldAppOffY.ValueChanged += (s, e) => { _prefs.BgOffsetY = _sldAppOffY.Value; _lblAppOffYVal.Text = (_prefs.BgOffsetY > 0 ? "+" : "") + _prefs.BgOffsetY + "%"; RebuildWallpaperCache(); _prefs.Save(); };
            _cardAppBg.Controls.AddRange(new Control[] { _lblAppZoomVal, _sldAppZoom, _lblAppOffXVal, _sldAppOffX, _lblAppOffYTitle, _lblAppOffYVal, _sldAppOffY }); p.Controls.Add(_cardAppBg);

            int alphaX = setHalfW + 16, alphaW = CARD_W - alphaX;
            _cardAppAlpha = new CardPanel { Location = new Point(alphaX, 198), Size = new Size(alphaW, 290), CardTitle = L("透明度与边框调节", "Opacity & Borders"), CardSubtitle = "" };
            _cardAppAlpha.Controls.Add(new Label { Text = L("壁纸暗化遮罩", "Wallpaper Dimming"), Location = new Point(16, 48), AutoSize = true, ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 8.3f) });
            _lblAppDimVal = new Label { Location = new Point(alphaW - 96, 48), Size = new Size(80, 18), TextAlign = ContentAlignment.MiddleRight, ForeColor = UiTheme.Accent, Font = new Font("Consolas", 8.8f, FontStyle.Bold) };
            _sldAppDim = new SmoothSlider { Location = new Point(16, 66), Size = new Size(alphaW - 32, 22), Minimum = 60, Maximum = 240, Compact = true, Accent = UiTheme.Accent }; _sldAppDim.SetValueImmediate(_prefs.BgDimAlpha); _sldAppDim.ValueChanged += (s, e) => { _prefs.BgDimAlpha = _sldAppDim.Value; _lblAppDimVal.Text = (int)Math.Round(_prefs.BgDimAlpha * 100.0 / 255.0) + "%"; RebuildWallpaperCache(); _prefs.Save(); };
            _cardAppAlpha.Controls.Add(new Label { Text = L("卡片不透明度", "Card Opacity"), Location = new Point(16, 94), AutoSize = true, ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 8.3f) });
            _lblAppCardVal = new Label { Location = new Point(alphaW - 96, 94), Size = new Size(80, 18), TextAlign = ContentAlignment.MiddleRight, ForeColor = UiTheme.Cyan, Font = new Font("Consolas", 8.8f, FontStyle.Bold) };
            _sldAppCard = new SmoothSlider { Location = new Point(16, 112), Size = new Size(alphaW - 32, 22), Minimum = 80, Maximum = 255, Compact = true, Accent = UiTheme.Cyan }; _sldAppCard.SetValueImmediate(_prefs.CardAlpha); _sldAppCard.ValueChanged += (s, e) => { _prefs.CardAlpha = _sldAppCard.Value; _lblAppCardVal.Text = (int)Math.Round(_prefs.CardAlpha * 100.0 / 255.0) + "%"; UiTheme.CardOpacity = _prefs.CardAlpha; InvalidateAllPages(); _prefs.Save(); };
            _cardAppAlpha.Controls.Add(new Label { Text = L("边框透明度", "Border Opacity"), Location = new Point(16, 140), AutoSize = true, ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 8.3f) });
            _lblAppBorderAlphaVal = new Label { Location = new Point(alphaW - 96, 140), Size = new Size(80, 18), TextAlign = ContentAlignment.MiddleRight, ForeColor = UiTheme.Accent, Font = new Font("Consolas", 8.8f, FontStyle.Bold) };
            _sldAppBorderAlpha = new SmoothSlider { Location = new Point(16, 158), Size = new Size(alphaW - 32, 22), Minimum = 0, Maximum = 255, Compact = true, Accent = UiTheme.Accent }; _sldAppBorderAlpha.SetValueImmediate(_prefs.BorderAlpha); _sldAppBorderAlpha.ValueChanged += (s, e) => { _prefs.BorderAlpha = _sldAppBorderAlpha.Value; _lblAppBorderAlphaVal.Text = (int)Math.Round(_prefs.BorderAlpha * 100.0 / 255.0) + "%"; UiTheme.BorderAlpha = _prefs.BorderAlpha; Invalidate(); InvalidateAllPages(); _prefs.Save(); };
            _cardAppAlpha.Controls.Add(new Label { Text = L("控件不透明度", "Controls Opacity"), Location = new Point(16, 186), AutoSize = true, ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 8.3f) });
            _lblAppCtlAlphaVal = new Label { Location = new Point(alphaW - 96, 186), Size = new Size(80, 18), TextAlign = ContentAlignment.MiddleRight, ForeColor = UiTheme.Cyan, Font = new Font("Consolas", 8.8f, FontStyle.Bold) };
            _sldAppCtlAlpha = new SmoothSlider { Location = new Point(16, 204), Size = new Size(alphaW - 32, 22), Minimum = 90, Maximum = 255, Compact = true, Accent = UiTheme.Cyan }; _sldAppCtlAlpha.SetValueImmediate(_prefs.ControlAlpha); _sldAppCtlAlpha.ValueChanged += (s, e) => { _prefs.ControlAlpha = _sldAppCtlAlpha.Value; _lblAppCtlAlphaVal.Text = (int)Math.Round(_prefs.ControlAlpha * 100.0 / 255.0) + "%"; UiTheme.ControlAlpha = _prefs.ControlAlpha; InvalidateAllPages(); _prefs.Save(); };
            _cardAppAlpha.Controls.Add(new Label { Text = L("边框主题色强度", "Border Tint"), Location = new Point(16, 232), AutoSize = true, ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 8.3f) });
            _lblAppBorderVal = new Label { Location = new Point(alphaW - 96, 232), Size = new Size(80, 18), TextAlign = ContentAlignment.MiddleRight, ForeColor = UiTheme.Accent, Font = new Font("Consolas", 8.8f, FontStyle.Bold) };
            _sldAppBorder = new SmoothSlider { Location = new Point(16, 250), Size = new Size(alphaW - 32, 22), Minimum = 0, Maximum = 100, Compact = true, Accent = UiTheme.Accent }; _sldAppBorder.SetValueImmediate(_prefs.BorderTintPct); _sldAppBorder.ValueChanged += (s, e) => { _prefs.BorderTintPct = _sldAppBorder.Value; _lblAppBorderVal.Text = _prefs.BorderTintPct + "%"; RefreshAdaptiveAccentAndApply(true); };
            _cardAppAlpha.Controls.AddRange(new Control[] { _lblAppDimVal, _sldAppDim, _lblAppCardVal, _sldAppCard, _lblAppBorderAlphaVal, _sldAppBorderAlpha, _lblAppCtlAlphaVal, _sldAppCtlAlpha, _lblAppBorderVal, _sldAppBorder }); p.Controls.Add(_cardAppAlpha);

            _cardAppSys = new CardPanel { Location = new Point(0, 500), Size = new Size(CARD_W, 126), CardTitle = L("Windows 竞技设置与重置", "Windows Settings & Reset"), CardSubtitle = "" };
            _lblWinEppSys = new Label { Location = new Point(16, 48), Size = new Size(CARD_W - 230, 28), Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold), ForeColor = UiTheme.Text };
            _btnForceOffEppSys = MakeMiniBtn(L("强行关闭加速", "Force OFF"), new Point(CARD_W - 200, 46), 128); _btnForceOffEppSys.Height = 28; _btnForceOffEppSys.BackColor = UiTheme.ErrSoft; _btnForceOffEppSys.ForeColor = UiTheme.Err; _btnForceOffEppSys.FlatAppearance.BorderColor = UiTheme.Err; _btnForceOffEppSys.Click += (s, e) => SetWindowsPointerPrecision(false);
            _tglWinEppSys = new ToggleSwitch { Location = new Point(CARD_W - 62, 49), OnColor = UiTheme.Err }; _tglWinEppSys.CheckedChanged += (s, e) => { if (!_loadingUi) SetWindowsPointerPrecision(_tglWinEppSys.Checked); };
            var btnResetWin = MakeMiniBtn(L("重置窗口 (1220×770)", "Reset Window"), new Point(16, 84), 186); btnResetWin.Height = 28; btnResetWin.Click += (s, e) => { WindowState = FormWindowState.Normal; Size = new Size(1220, 770); _prefs.WinWidth = 1220; _prefs.WinHeight = 770; _prefs.Save(); DoResponsiveRelayout(); };
            _cardAppSys.Controls.AddRange(new Control[] { _lblWinEppSys, _btnForceOffEppSys, _tglWinEppSys, btnResetWin }); p.Controls.Add(_cardAppSys);

            _cardAppCredit = new CardPanel { Location = new Point(0, 640), Size = new Size(CARD_W, 102), CardTitle = L("关于 OpenMouseHub · 全自研开源矩阵", "About OpenMouseHub · Open-Source Matrix"), CardSubtitle = L("纯非盈利开源 · 严禁商用 · 零后台驻留", "Non-Commercial Open Source · Zero Resident") };
            _cardAppCredit.Controls.Add(new Label { Location = new Point(16, 46), Size = new Size(CARD_W - 220, 44), ForeColor = UiTheme.Muted, Font = new Font("Microsoft YaHei UI", 8.4f), Text = L("• Viper V4 Pro (v1.13.00) & Viper V3 Pro (OpenV3 v1.19.00 Flash 持久化)：Qiye-Theideamaker & loannes\n• 严禁商用倒卖，官方交流 QQ 群：572340722", "• Viper V4 Pro (v1.13.00) & Viper V3 Pro (OpenV3 v1.19.00): Qiye-Theideamaker & loannes\n• Strictly non-commercial · QQ Group: 572340722") });
            var btnAboutMore = MakeMiniBtn(L("查看致谢与原仓链接", "Credits & Repos"), new Point(CARD_W - 186, 52), 170); btnAboutMore.Height = 32; btnAboutMore.Anchor = AnchorStyles.Top | AnchorStyles.Right; btnAboutMore.ForeColor = UiTheme.Pink; btnAboutMore.FlatAppearance.BorderColor = UiTheme.Pink; btnAboutMore.Click += (s, e) => ShowSponsorDialog();
            _cardAppCredit.Controls.Add(btnAboutMore); p.Controls.Add(_cardAppCredit);
            SyncAppearancePageUi(); SyncWindowsEppUi();
        }
    }
}
