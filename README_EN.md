# ViperV3Pro-OpenConfig

> **[Flashing Notice]** This tool and firmware are verified ONLY on genuine stock factory hardware. Some third-party re-shelled or modified mice may contain non-stock hardware differences that risk bricking if flashed; genuine hardware verification is enabled—please verify your PCB origin before proceeding.

**Open-source offline configuration tool (`ViperConfig 3 v2.1.03`) and clean-room firmware patch source (`OpenV3 v1.20.01` with non-blocking hardware frame sync & genuine hardware protection) for Razer Viper V3 Pro.**

[简体中文 README](./README.md) | [CHANGELOG](./CHANGELOG.md) | [LICENSE](./LICENSE)

> **Legal & Compliance Notice**
> - This repository publishes **source code only** (`0` GitHub Releases, zero Razer stock firmware binaries, zero prebuilt `.exe` files).
> - Independently developed from scratch on top of stock `v1.14.00_r2` by **Qiye-Theideamaker & loannes**. Strictly **non-commercial**; resale, paid flashing, or unauthorized redistribution is prohibited.
> - Sister project (Viper V4 Pro): [ViperV4Pro-OpenConfig](https://github.com/Qiye-Theideamaker/ViperV4Pro-OpenConfig)

## Highlights

- **Standalone `ViperConfig 3` (`.NET Framework 4.8`, x64 — Urgent Security & Fluid UI Update)**:
  - **Genuine Hardware Integrity Gate**: In response to reported bricking risks on non-standard modified units, enforces genuine hardware verification before flashing, stock rollback, patch generation, and first-time device onboarding, with clear user-friendly diagnostic codes (`HW-E01`–`HW-E04`).
  - **Fluid Spring UI & Responsive Polish**: Unified zero-leak spring motion engine (0% idle CPU) with sliding pill selectors, kinetic smooth scrolling, staggered card cascade, floating toast pill, dynamic DPI card sizing (1–5 stages without blank space), streamlined top bar, Per-Monitor V2 high-DPI scaling, system tray support, and non-admin Windows auto-start.
  - **Non-Admin Updater Launch & Monitoring**: Improved non-admin local updater launch and process exit monitoring to prevent silent early exits during flashing or rollback.
  - Zero background services, zero Razer Synapse dependency.
  - Full async HID queue supporting wired + HyperPolling wireless dongles (`0x00C0 / 0x00C1 / 0x00B3 / 0x00A4 / 0x00DE / 0x00DF`).
  - Continuous sensor tuning sliders: Motion Deadzone (`b06:6B`, `0–63`) and Landing Smoothness (`b0C:4D + b18:54`, `0–32`), plus 4 safe presets and 5 safety interlocks.
  - Instant recovery via `Ctrl + Shift + R` or `ViperConfig3.exe --clear-persist`.
- **Clean-room `OpenV3 v1.20.01` (`OpenV3Pro/`)**:
  - Built-in secondary hardware-consistency fuse that safely bypasses custom writes and falls back to stock flow if non-standard hardware characteristics are detected.
  - Fixed wired/wireless link-mode polarity inversion, eliminating wired-mode stutter and unlocking stable wireless high-polling hardware frame sync.
  - Zero-drop SPI architecture (`mode2_hook` strict change gating + atomic `RAM_SPI_BUSY` lock) verified stutter-free at 20K async.
  - Non-blocking hardware DPLL frame sync using verified-free peripherals (`GPIOTE[7] P1.00 -> PPI[12] -> TIMER4 CC[4/5]`) + single-pulse phase kick with zero-latency brake, supporting wireless `1K / 2K / 4K / 8K + 16K` lock.
  - True nRF52840 Flash persistence (`0x098000` with XOR checksum) and mouse-only flashing lock (`DevFWUpdate1=0`).

## Build From Source

```powershell
# Windows (ViperConfig3.exe)
cd ViperConfig3
.\build.ps1
```

```bash
# Local firmware patch generation (requires stock Razer Viper V3 Pro v1.14.00_r2 updater + arm-none-eabi-gcc)
python3 OpenV3Pro/build_v3p_stage3.py /path/to/RazerViperV3Pro_FirmwareUpdater_v1.14.00_r2.exe
```
