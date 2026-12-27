# ViperV3Pro-OpenConfig

> **【刷机须知】** 本工具与方案仅基于原厂正品标准硬件测试验证。市面上部分第三方搬板或魔改鼠标可能存在非原厂硬件差异，强行刷机存在变砖风险；工具已启用原厂硬件特征校验，请务必确认主板来源后再操作。

**Razer Viper V3 Pro 开源离线驱动 (`ViperConfig 3 v2.1.03`) 与全自研非阻塞硬件帧同步固件源码 (`OpenV3 v1.20.01`)**

[English README](./README_EN.md) | [更新日志 (CHANGELOG)](./CHANGELOG.md) | [许可协议 (LICENSE)](./LICENSE)

> **版权与合规声明**
> - 本仓库**仅公开纯文本源代码**，**不提供**任何雷蛇官方固件二进制文件、成品固件更新器或预编译可执行文件（GitHub 保持 `0` Release）。
> - 本项目由 **Qiye-Theideamaker & loannes** 基于原厂 `v1.14.00_r2` 独立逆向与纯 C 自研，**严禁任何形式的商用、倒卖、加壳贩卖或付费代刷**。
> - 姐妹项目（Viper V4 Pro）：[ViperV4Pro-OpenConfig](https://github.com/Qiye-Theideamaker/ViperV4Pro-OpenConfig)

---

## 核心特性

### 1. `ViperConfig 3`（v2.1.03）— 极轻离线绿色驱动
- **原厂正品硬件白名单校验（刷前强拦截）**：刷入固件、一键回滚原厂以及运行 `V3PatchBuilder.exe` 前，自动执行 7 项原厂标准硬件特征白名单校验（USB `VID=0x1532 / PID=0x00C0 / bcdDevice=0x0100`、USB 厂商/产品描述符、原厂固件版本指纹 `00:87 & 00:81`、原厂传感签名 `0B:80 & 0B:8E`、Focus Pro 35K Gen-2 原生协议栈、工厂出厂序列号指纹 `00:82` 以及物理传感器芯片 ID `0x59`），凡与原厂正品特征不符的异常主板一律弹窗拦截、拒绝刷入；
- **零雷云、零后台驻留**：基于纯 C# WinForms (`.NET Framework 4.8`) 构建，Windows 10/11 原生免安装运行；
- **全异步 HID 串行 IO 队列**：支持有线与 8K HyperPolling 无线接收器全系 PID（`0x00C0 / 0x00C1 / 0x00B3 / 0x00A4 / 0x00DE / 0x00DF`），支持浅休眠热唤醒自动秒连；
- **连续传感精调滑杆**：
  - **静止死区 (`b06:6B`)**：`0 ~ 63` 连续 64 档（5 刻度：`0 零门槛 / 20 轻稳 / 32 V3P默认 / 40 V4P默认 / 63 最大`）；
  - **落地平滑 (`b0C:4D + b18:54`)**：`0 ~ 32` 连续 33 档（5 刻度：`0 零平滑 / 2 V3P默认 / 8 轻柔 / 16 偏柔 / 32 V4P默认`）；
  - **4 套一键手感预设**：仅组合「死区 + 落地平滑」，自动保留当前刷新率与帧同步状态，锁定零撕裂安全基线（`b0D:4F = 0x80`、关降档 = OFF）；
- **5 项全链路智能防呆**：
  1. 选原厂动态 / 13K / 20K 时，硬件帧同步开关自动置灰；
  2. USB 有线模式下，硬件帧同步开关自动置灰；
  3. 开启硬件帧同步期间，传感页 `Motion Sync` 自动锁关、`禁止休眠` 自动锁开防冲突；
  4. 高风险实验项勾选时状态栏自动提示自救方式；
  5. 开发者 SPI 调试器硬拦截 `b06:62 = 0x00` 防止传感器停振；
- **一键急救与清槽**：内置 `Ctrl + Shift + R` 与命令行 `ViperConfig3.exe --clear-persist`，无需重刷固件即可 1 秒清空 Flash 持久槽并恢复原厂态。

### 2. `OpenV3 v1.20.01` — 全自研零掉帧固件与非阻塞硬件帧同步源码 (`OpenV3Pro/`)
- **100% 基于原厂 `v1.14.00_r2` 从头纯 C 编写，零第三方闭源补丁代码**；
- **固件底层芯片 ID 白名单熔断（二次物理防变砖）**：`apply_persistent_cfg()` 与所有写操作前先在原子锁内校验传感器 Bank 0 物理芯片 ID（白名单仅放行原厂标准 Focus Pro 35K Gen-2 `0x59`），非原厂芯片一律零写入并自动旁路退回原厂流；
- **零掉帧实机底座**：`mode2_hook` 严格模式变更门控（主循环平时 0 SPI 开销）+ `60 ns` 原子整段 `RAM_SPI_BUSY` 总线大锁，彻底避免与 8K `MOTION_BURST` 抢占 SPI 总线，实测 20K 异步 0 卡顿、0 断点、0 撕裂；
- **非阻塞硬件闭环帧同步 (DPLL)**：
  - 经完整反汇编核验，选用 100% 空闲的高编号硬件通道 **`GPIOTE[7] (P1.00 下降沿) → PPI[12] → TIMER4 CC[4/5]`** 捕获传感器帧同步脉冲相位；
  - 采用无 `SPIM3_IRQ` 依赖的非阻塞 `SPIM3` 极速轮询 + **单脉冲踢相零延迟刹车 DPLL**，原生支持无线 **`1K / 2K / 4K / 8K + 16K (07:42=0x14)`** 全整倍锁相；
  - 随附主机闭环物理仿真测试 `OpenV3Pro/sim_stage3_pll.c`（10 场景全覆盖）；
- **真板载 Flash 掉电持久化 + 只刷鼠标安全锁**：写入 nRF52840 空闲 Flash 页 `0x098000`（带 XOR 校验），且默认锁定 `DevFWUpdate1=0` 绝不改动无线接收器。

---

## 目录结构

```text
ViperV3Pro-OpenConfig/
├── ViperConfig3/             # 纯 Viper V3 Pro 独立离线驱动源码 (.NET 4.8)
│   ├── ViperConfig3.csproj   # 独立编译工程文件
│   ├── build.ps1             # Windows 一键编译脚本（支持 dotnet / csc.exe）
│   ├── Core/                 # 主题引擎、异步控件、宏引擎、诊断日志
│   └── V3/                   # Focus Pro 35K Gen-2 协议、Flash 持久槽、UI 页面与独立入口
├── OpenV3Pro/                # 全自研 OpenV3 固件补丁与本地构建纯源码
│   ├── openv3_stage2.c       # 零掉帧 Flash 持久化底座 (v1.19.02)
│   ├── openv3_stage3.c       # 非阻塞硬件闭环帧同步固件源码 (v1.20.00)
│   ├── sim_stage3_pll.c      # 10 场景锁相环闭环物理仿真测试
│   ├── build_v3p_stage2.py   # Stage 2 本地补丁构建脚本
│   ├── build_v3p_stage3.py   # Stage 3 本地补丁与原厂回滚包构建脚本
│   └── build_v3p_probe.py    # 硬件通道与固件探针脚本
├── tools/                    # Windows 零依赖一键补丁生成器源码（对标 V4 PatchBuilderV7）
│   ├── V3PatchBuilder.cs     # 拖拽官方 v1.14.00_r2 更新器 1 秒生成 v1.20.00 与 v1.20.99 回滚包
│   └── V3PatchBuilder.csproj # .NET 4.8 x64 单文件编译工程
├── README.md / README_EN.md
├── CHANGELOG.md
└── LICENSE
```

---

## 从源码编译

### 编译 `ViperConfig3.exe`（Windows）
```powershell
cd ViperConfig3
.\build.ps1
```
或使用 `.NET SDK`：
```bash
dotnet build ViperConfig3/ViperConfig3.csproj -c Release
```

### 本地生成 `OpenV3 v1.20.01` 补丁固件
方式一（Windows 推荐，零依赖）：编译或使用 `V3PatchBuilder.exe`，**用 USB 线直连原厂正品 V3 Pro（拔掉无线接收器）**后，把从雷蛇官网下载的官方原厂 `ViperV3Pro_00C100C0_FirmwareUpdater_v1.14.00_r2.exe` 拖到 `V3PatchBuilder.exe` 图标上（或放同目录双击运行），通过 7 项原厂硬件白名单校验后自动在 `patched_v3\` 目录生成 `ViperV3Pro_OpenV3_v1.20.01_FrameSync.exe` 与 `ViperV3Pro_StockRollback_v1.20.99.exe`。

方式二（开发者从 C 源码全量重编）：安装 `clang` 与 Python 3 后在本地运行：
```bash
python3 OpenV3Pro/build_v3p_stage3.py /path/to/ViperV3Pro_00C100C0_FirmwareUpdater_v1.14.00_r2.exe
```
> 刷机后请务必：**拔掉 USB 线 → 底部开关拨 `OFF` 断电 ≥ 5 秒 → 再拨 `ON`**，使传感器电容彻底冷复位。

---

## 官方交流与防倒卖渠道

- **官方热修复与作者本人答疑 QQ 群**：`572340722`
- **官方纯净发布包（零原厂固件、零黑箱工具，含 SHA-256 校验与图文排错指南）**：
  - 夸克网盘：https://pan.quark.cn/s/b36444717d24
  - 蓝奏云：https://wwbhv.lanzouc.com/b002wjtlej （提取码：`e6dk`）
- 任何在第三方平台付费倒卖本源码、压缩包或提供付费代刷的行为均属侵权，请核对官方 `SHA256SUMS.txt` 并远离倒卖商。
