# ViperV3Pro-OpenConfig

> **[Flashing Notice]** This tool and firmware are tested and verified solely on genuine factory Razer Viper V3 Pro hardware. Third-party PCB-swapped or modified mice may have non-standard hardware differences that carry bricking risks. Genuine hardware whitelist verification is enabled in the tool; please confirm your PCB origin before proceeding.

**Open-source offline configuration tool (`ViperConfig 3 v2.1.03`) and clean-room firmware patch source (`OpenV3 v1.20.01` with non-blocking hardware frame sync & genuine hardware whitelist) for Razer Viper V3 Pro.**

[简体中文 README](./README.md) | [CHANGELOG](./CHANGELOG.md) | [LICENSE](./LICENSE)

> **Legal & Compliance Notice**
> - This repository publishes **source code only** (`0` GitHub Releases, zero Razer stock firmware binaries, zero prebuilt `.exe` files).
> - Independently developed from scratch on top of stock `v1.14.00_r2` by **Qiye-Theideamaker & loannes**. Strictly **non-commercial**; resale, paid flashing, or unauthorized redistribution is prohibited.
> - Sister project (Viper V4 Pro): [ViperV4Pro-OpenConfig](https://github.com/Qiye-Theideamaker/ViperV4Pro-OpenConfig)

## Highlights

- **Standalone `ViperConfig 3` (`.NET Framework 4.8`, x64)**:
  - **7-Point Genuine Hardware Whitelist Verification**: Automatically verifies factory USB identity (`VID=0x1532 / PID=0x00C0 / bcdDevice=0x0100`), USB strings, stock firmware fingerprint (`00:87 & 00:81`), sensor signature (`0B:80 & 0B:8E`), Focus Pro 35K native protocol, factory serial (`00:82`), and sensor chip ID (`0x59`) before allowing flashing or patch generation.
  - Zero background services, zero Razer Synapse dependency.
  - Full async HID queue supporting wired + HyperPolling wireless dongles (`0x00C0 / 0x00C1 / 0x00B3 / 0x00A4 / 0x00DE / 0x00DF`).
  - Continuous sensor tuning sliders: Motion Deadzone (`b06:6B`, `0–63`) and Landing Smoothness (`b0C:4D + b18:54`, `0–32`), plus 4 safe presets and 5 safety interlocks.
  - Instant recovery via `Ctrl + Shift + R` or `ViperConfig3.exe --clear-persist`.
- **Clean-room `OpenV3 v1.20.00` (`OpenV3Pro/`)**:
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
