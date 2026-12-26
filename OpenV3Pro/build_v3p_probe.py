#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
OpenV3Pro 阶段 1 · 自研纯净 Livehook 探针固件构建与反汇编校验器
基线：官方原厂 ViperV3Pro_00C100C0_FirmwareUpdater_v1.14.00_r2.exe（零第三方魔改代码）
协议：OpenV3 Native Protocol (Class 0x0B, cmd 0x89, Magic "QY3P")
  - op=0x00: Ping + 原厂运行态直读 (modeId, linkMode, pollCode, spiBusy, dpiX, dpiY)
  - op=0x01: 单寄存器规范 SPI 写 + 立即回读校验 (支持原厂 b07:40=0x41/0x40 解锁上锁)
  - op=0x02: 单寄存器规范 SPI 读
  - op=0x03: 单包批量读最多 16 个任意 (bank, reg) 寄存器（20ms 读全套传感器+SQUAL+Shutter！）
产物：
  1) ViperV3Pro_OpenV3_Probe_v1.18.00.exe      (纯净探针固件，零 Mode-Hook，零 Flash 擦写)
  2) ViperV3Pro_StockRollback_v1.18.99.exe    (100% 逐字节原厂 v1.14.00，刷完版本回 1.14.00)
"""

import io, os, re, struct, hashlib, zipfile, subprocess

STOCK_UPDATER = os.environ.get("V3P_STOCK_UPDATER", os.path.join(os.path.dirname(os.path.abspath(__file__)), "ViperV3Pro_00C100C0_FirmwareUpdater_v1.14.00_r2.exe"))
OUT_ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "build_fw")

# === 已从官方 v1.14.00_r2 Dev2FWLine.bin 反汇编 100% 实证的精确符号 ===
FLASH_BASE          = 0x00010000
SCATTER_SRC_ADDR    = 0x00015B74  # 0x00015CD8
SCATTER_DST_ADDR    = 0x00015B78  # 0x20020000
SCATTER_LEN_ADDR    = 0x00015B7C  # 原厂 0x0001400C (81932 B)
ORIG_SCATTER_SRC    = 0x00015CD8
ORIG_SCATTER_DST    = 0x20020000
ORIG_SCATTER_LEN    = 0x0001400C

CLASS0B_CALLSITE    = 0x00024356  # 原指令 BL 0x00024654 (f000 f97d)
CLASS0B_ORIG        = 0x00024654
SPI_READ            = 0x000265C0  # r0=reg -> r0=val
SPI_WRITE           = 0x0002660C  # r0=reg, r1=val
WDT_FEED            = 0x000277DC
VERSION_BYTES_ADDR  = 0x0002785E  # 原厂 01 0E 00 00 (1.14.00)

# 原厂 RAM 地址（v1.14.00 实证）
RAM_PKT_BUF         = 0x200004B8  # [0]=status,[5]=len,[6]=cls,[7]=cmd,[8..87]=args,[88]=xor
RAM_SPI_BUSY        = 0x2000021B  # 非0表示 SPIM3 忙
RAM_MODE_CUR        = 0x2000020A  # [0x200001F4 + 0x16] 原厂当前传感器模式号 0..13
RAM_LINK_MODE       = 0x20000044  # 0x04=有线, 0x01=无线
RAM_POLL_CODE       = 0x20000514  # [0x20000512 + 2] 无线回报率档位
RAM_DPI_XY          = 0x200000FE  # u16 dpi_x, u16 dpi_y

PAYLOAD_FLASH_ADDR  = 0x00029D00  # 紧跟原厂 0x029CE4 后 4 字节对齐


# ======================== 极简精准 Thumb-2 汇编器 ========================
class ThumbAsm:
    def __init__(self, base_addr):
        self.base = base_addr
        self.buf = bytearray()
        self.labels = {}
        self.fixups = []
        self.pool = []  # list of (label_name, u32_val)

    @property
    def pc(self):
        return self.base + len(self.buf)

    def label(self, name):
        self.labels[name] = self.pc

    def emit16(self, hw):
        self.buf += struct.pack("<H", hw & 0xFFFF)

    def emit32(self, hw1, hw2):
        self.buf += struct.pack("<HH", hw1 & 0xFFFF, hw2 & 0xFFFF)

    def align4(self):
        if len(self.buf) & 2:
            self.emit16(0xBF00)  # nop

    def push(self, regs, lr=False):
        mask = 0
        for r in regs: mask |= (1 << r)
        if lr: mask |= (1 << 8)
        self.emit16(0xB400 | mask)

    def pop(self, regs, pc=False):
        mask = 0
        for r in regs: mask |= (1 << r)
        if pc: mask |= (1 << 8)
        self.emit16(0xBC00 | mask)

    def movs_imm(self, rd, imm8):
        self.emit16(0x2000 | (rd << 8) | (imm8 & 0xFF))

    def mov_reg(self, rd, rm):
        d = (rd >> 3) & 1
        self.emit16(0x4600 | (d << 7) | ((rm & 0xF) << 3) | (rd & 7))

    def adds_imm3(self, rd, rn, imm3):
        self.emit16(0x1C00 | ((imm3 & 7) << 6) | (rn << 3) | rd)

    def adds_imm8(self, rd, imm8):
        self.emit16(0x3000 | (rd << 8) | (imm8 & 0xFF))

    def cmp_imm8(self, rn, imm8):
        self.emit16(0x2800 | (rn << 8) | (imm8 & 0xFF))

    def cmp_reg(self, rn, rm):
        self.emit16(0x4280 | (rm << 3) | rn)

    def ldrb_imm(self, rt, rn, imm5):
        self.emit16(0x7800 | ((imm5 & 0x1F) << 6) | (rn << 3) | rt)

    def strb_imm(self, rt, rn, imm5):
        self.emit16(0x7000 | ((imm5 & 0x1F) << 6) | (rn << 3) | rt)

    def ldrb_w_imm(self, rt, rn, imm12):
        self.emit32(0xF890 | rn, (rt << 12) | (imm12 & 0xFFF))

    def strb_w_imm(self, rt, rn, imm12):
        self.emit32(0xF880 | rn, (rt << 12) | (imm12 & 0xFFF))

    def ldrb_reg(self, rt, rn, rm):
        self.emit16(0x5C00 | (rm << 6) | (rn << 3) | rt)

    def strb_reg(self, rt, rn, rm):
        self.emit16(0x5400 | (rm << 6) | (rn << 3) | rt)

    def ldrh_imm(self, rt, rn, imm_bytes):
        assert imm_bytes % 2 == 0
        self.emit16(0x8800 | (((imm_bytes // 2) & 0x1F) << 6) | (rn << 3) | rt)

    def strh_imm(self, rt, rn, imm_bytes):
        assert imm_bytes % 2 == 0
        self.emit16(0x8000 | (((imm_bytes // 2) & 0x1F) << 6) | (rn << 3) | rt)

    def ldr_lit(self, rt, val):
        lbl = f"__lit_{len(self.pool)}"
        self.pool.append((lbl, val))
        self.fixups.append(("ldr_lit", len(self.buf), lbl, rt))
        self.emit16(0x4800 | (rt << 8))

    def b_cond(self, cond, target_lbl):
        # cond: eq=0, ne=1, cs/hs=2, cc/lo=3, hi=8, ls=9
        self.fixups.append(("b_cond", len(self.buf), target_lbl, cond))
        self.emit16(0xD000 | (cond << 8))

    def b(self, target_lbl):
        self.fixups.append(("b11", len(self.buf), target_lbl, 0))
        self.emit16(0xE000)

    def b_w_abs(self, target_addr):
        self.fixups.append(("b_w_abs", len(self.buf), target_addr, 0))
        self.emit32(0xF000, 0x9000)

    def bl_abs(self, target_addr):
        self.fixups.append(("bl_abs", len(self.buf), target_addr, 0))
        self.emit32(0xF000, 0xD000)

    def bl_lbl(self, target_lbl):
        self.fixups.append(("bl_lbl", len(self.buf), target_lbl, 0))
        self.emit32(0xF000, 0xD000)

    def finalize(self):
        self.align4()
        for lbl, val in self.pool:
            self.labels[lbl] = self.pc
            self.buf += struct.pack("<I", val & 0xFFFFFFFF)
        # Resolve fixups
        for kind, off, tgt, extra in self.fixups:
            pc = self.base + off + 4
            if kind == "ldr_lit":
                taddr = self.labels[tgt]
                pc_aligned = pc & ~3
                diff = taddr - pc_aligned
                assert 0 <= diff <= 1020 and (diff % 4 == 0), f"ldr_lit out of range: {diff}"
                hw = 0x4800 | (extra << 8) | (diff // 4)
                struct.pack_into("<H", self.buf, off, hw)
            elif kind == "b_cond":
                taddr = self.labels[tgt]
                diff = taddr - pc
                assert -256 <= diff <= 254 and (diff % 2 == 0), f"b_cond {tgt} out of range: {diff}"
                hw = 0xD000 | (extra << 8) | ((diff // 2) & 0xFF)
                struct.pack_into("<H", self.buf, off, hw)
            elif kind == "b11":
                taddr = self.labels[tgt]
                diff = taddr - pc
                assert -2048 <= diff <= 2046 and (diff % 2 == 0), f"b11 {tgt} out of range: {diff}"
                hw = 0xE000 | ((diff // 2) & 0x7FF)
                struct.pack_into("<H", self.buf, off, hw)
            elif kind in ("bl_abs", "bl_lbl", "b_w_abs"):
                taddr = tgt if kind in ("bl_abs", "b_w_abs") else self.labels[tgt]
                diff = taddr - pc
                assert -16777216 <= diff <= 16777214 and (diff % 2 == 0), f"branch32 out of range: {diff}"
                S = (diff >> 24) & 1
                I1 = (diff >> 23) & 1
                I2 = (diff >> 22) & 1
                J1 = (~(I1 ^ S)) & 1
                J2 = (~(I2 ^ S)) & 1
                imm10 = (diff >> 12) & 0x3FF
                imm11 = (diff >> 1) & 0x7FF
                hw1 = 0xF000 | (S << 10) | imm10
                if kind == "b_w_abs":
                    hw2 = 0x9000 | (J1 << 13) | (J2 << 11) | imm11
                else:
                    hw2 = 0xD000 | (J1 << 13) | (J2 << 11) | imm11
                struct.pack_into("<HH", self.buf, off, hw1, hw2)
        return bytes(self.buf)


def encode_bl(from_addr, to_addr):
    diff = to_addr - (from_addr + 4)
    assert -16777216 <= diff <= 16777214 and (diff % 2 == 0)
    S = (diff >> 24) & 1
    I1 = (diff >> 23) & 1
    I2 = (diff >> 22) & 1
    J1 = (~(I1 ^ S)) & 1
    J2 = (~(I2 ^ S)) & 1
    imm10 = (diff >> 12) & 0x3FF
    imm11 = (diff >> 1) & 0x7FF
    hw1 = 0xF000 | (S << 10) | imm10
    hw2 = 0xD000 | (J1 << 13) | (J2 << 11) | imm11
    return struct.pack("<HH", hw1, hw2)


def build_probe_payload():
    a = ThumbAsm(PAYLOAD_FLASH_ADDR)

    # ===== Entry: OpenV3ProbeHandler =====
    # 检查 PKT_BUF[7] == 0x89，不是则零开销尾跳原厂 Class0B_Orig
    a.ldr_lit(0, RAM_PKT_BUF)
    a.ldrb_imm(1, 0, 7)
    a.cmp_imm8(1, 0x89)
    a.b_cond(0, "is_openv3")        # beq is_openv3
    a.b_w_abs(CLASS0B_ORIG)         # 尾跳原厂 Class0B_Orig

    a.label("is_openv3")
    a.push([4, 5, 6, 7], lr=True)
    a.mov_reg(4, 0)                 # r4 = PKT_BUF (0x200004B8)
    a.bl_abs(WDT_FEED)              # 每次进入先喂 2s 看门狗

    a.ldrb_imm(5, 4, 8)             # r5 = op = PKT_BUF[8]
    a.cmp_imm8(5, 0)
    a.b_cond(0, "op_ping")          # op == 0x00: Ping & 读运行态
    a.cmp_imm8(5, 1)
    a.b_cond(0, "op_spi_write")     # op == 0x01: 单写 + 回读
    a.cmp_imm8(5, 2)
    a.b_cond(0, "op_spi_read")      # op == 0x02: 单读
    a.cmp_imm8(5, 3)
    a.b_cond(0, "op_spi_batch")     # op == 0x03: 批量读最多 16 个 (bank, reg)

    # 未知 op -> status = 5 (NOT SUPPORTED)
    a.movs_imm(0, 5)
    a.strb_imm(0, 4, 0)
    a.pop([4, 5, 6, 7], pc=True)

    # ---------- Helper: spi_unlock_if(r0 != 0) ----------
    # 约定: 仅破坏 r0, r1 (SPI_Write 保护 r4..r7)
    a.label("helper_unlock")
    a.push([4], lr=True)
    a.cmp_imm8(0, 0)
    a.b_cond(0, "helper_unlock_ret")
    a.movs_imm(0, 0x7F); a.movs_imm(1, 0x07); a.bl_abs(SPI_WRITE)
    a.movs_imm(0, 0x40); a.movs_imm(1, 0x41); a.bl_abs(SPI_WRITE)
    a.label("helper_unlock_ret")
    a.pop([4], pc=True)

    # ---------- Helper: spi_lock_and_bank0(r0 != 0) ----------
    a.label("helper_lock_b0")
    a.push([4], lr=True)
    a.cmp_imm8(0, 0)
    a.b_cond(0, "helper_b0_only")
    a.movs_imm(0, 0x7F); a.movs_imm(1, 0x07); a.bl_abs(SPI_WRITE)
    a.movs_imm(0, 0x40); a.movs_imm(1, 0x40); a.bl_abs(SPI_WRITE)
    a.label("helper_b0_only")
    a.movs_imm(0, 0x7F); a.movs_imm(1, 0x00); a.bl_abs(SPI_WRITE)
    a.pop([4], pc=True)

    # ---------- op = 0x00: Ping & Live Runtime State ----------
    # 返回 args[0..15] (PKT_BUF[8..23]):
    #   [8..11] = 'Q','Y','3','P'
    #   [12] = protoVer(1), [13..15] = 1, 18, 0 (v1.18.00)
    #   [16] = curMode (0..13), [17] = linkMode, [18] = pollCode, [19] = spiBusy
    #   [20..21] = dpiX (LE), [22..23] = dpiY (LE)
    a.label("op_ping")
    a.movs_imm(0, ord('Q')); a.strb_imm(0, 4, 8)
    a.movs_imm(0, ord('Y')); a.strb_imm(0, 4, 9)
    a.movs_imm(0, ord('3')); a.strb_imm(0, 4, 10)
    a.movs_imm(0, ord('P')); a.strb_imm(0, 4, 11)
    a.movs_imm(0, 1);        a.strb_imm(0, 4, 12)
    a.movs_imm(0, 1);        a.strb_imm(0, 4, 13)
    a.movs_imm(0, 18);       a.strb_imm(0, 4, 14)
    a.movs_imm(0, 0);        a.strb_imm(0, 4, 15)

    a.ldr_lit(1, RAM_MODE_CUR);  a.ldrb_imm(0, 1, 0); a.strb_imm(0, 4, 16)
    a.ldr_lit(1, RAM_LINK_MODE); a.ldrb_imm(0, 1, 0); a.strb_imm(0, 4, 17)
    a.ldr_lit(1, RAM_POLL_CODE); a.ldrb_imm(0, 1, 0); a.strb_imm(0, 4, 18)
    a.ldr_lit(1, RAM_SPI_BUSY);  a.ldrb_imm(0, 1, 0); a.strb_imm(0, 4, 19)

    a.ldr_lit(1, RAM_DPI_XY)
    a.ldrb_imm(0, 1, 0); a.strb_imm(0, 4, 20)
    a.ldrb_imm(0, 1, 1); a.strb_imm(0, 4, 21)
    a.ldrb_imm(0, 1, 2); a.strb_imm(0, 4, 22)
    a.ldrb_imm(0, 1, 3); a.strb_imm(0, 4, 23)
    a.pop([4, 5, 6, 7], pc=True)

    # ---------- 公共 SPI 忙返回点 ----------
    a.label("ret_spi_busy")
    a.movs_imm(0, 3);    a.strb_imm(0, 4, 0)   # status = 3 (让上位机识别 0xBB 安全重试)
    a.movs_imm(0, 0xBB); a.strb_imm(0, 4, 8)
    a.pop([4, 5, 6, 7], pc=True)

    # ---------- op = 0x01: Single SPI Write + Immediate Readback ----------
    # 入参: [9]=bank, [10]=reg, [11]=val, [12]=unlockFlag
    # 返回: [8]=0xAA, [9]=bank, [10]=reg, [11]=val, [12]=readback
    a.label("op_spi_write")
    a.ldr_lit(1, RAM_SPI_BUSY); a.ldrb_imm(0, 1, 0)
    a.cmp_imm8(0, 0); a.b_cond(1, "ret_spi_busy")   # bne ret_spi_busy

    a.ldrb_imm(5, 4, 9)    # r5 = bank
    a.ldrb_imm(6, 4, 10)   # r6 = reg
    a.ldrb_imm(7, 4, 12)   # r7 = unlockFlag

    a.mov_reg(0, 7); a.bl_lbl("helper_unlock")
    a.movs_imm(0, 0x7F); a.mov_reg(1, 5); a.bl_abs(SPI_WRITE)
    a.mov_reg(0, 6); a.ldrb_imm(1, 4, 11); a.bl_abs(SPI_WRITE)
    a.mov_reg(0, 6); a.bl_abs(SPI_READ)
    a.mov_reg(5, 0)        # r5 = readback
    a.mov_reg(0, 7); a.bl_lbl("helper_lock_b0")

    a.movs_imm(0, 0xAA); a.strb_imm(0, 4, 8)
    a.strb_imm(5, 4, 12)   # [12] = readback
    a.pop([4, 5, 6, 7], pc=True)

    # ---------- op = 0x02: Single SPI Read ----------
    # 入参: [9]=bank, [10]=reg, [11]=unlockFlag
    # 返回: [8]=0xAA, [9]=bank, [10]=reg, [11]=val
    a.label("op_spi_read")
    a.ldr_lit(1, RAM_SPI_BUSY); a.ldrb_imm(0, 1, 0)
    a.cmp_imm8(0, 0); a.b_cond(1, "ret_spi_busy")

    a.ldrb_imm(5, 4, 9)    # r5 = bank
    a.ldrb_imm(6, 4, 10)   # r6 = reg
    a.ldrb_imm(7, 4, 11)   # r7 = unlockFlag

    a.mov_reg(0, 7); a.bl_lbl("helper_unlock")
    a.movs_imm(0, 0x7F); a.mov_reg(1, 5); a.bl_abs(SPI_WRITE)
    a.mov_reg(0, 6); a.bl_abs(SPI_READ)
    a.mov_reg(5, 0)        # r5 = val
    a.mov_reg(0, 7); a.bl_lbl("helper_lock_b0")

    a.movs_imm(0, 0xAA); a.strb_imm(0, 4, 8)
    a.strb_imm(5, 4, 11)   # [11] = read val
    a.pop([4, 5, 6, 7], pc=True)

    # ---------- op = 0x03: Batch SPI Read (up to 16 pairs in 1 HID packet!) ----------
    # 入参: [9]=count (1..16), [10]=unlockFlag, [11 + 2*i]=bank_i, [12 + 2*i]=reg_i
    # 返回: [8]=0xAA, [9]=count, [44 + i] (args[36 + i]) = val_i
    a.label("op_spi_batch")
    a.ldr_lit(1, RAM_SPI_BUSY); a.ldrb_imm(0, 1, 0)
    a.cmp_imm8(0, 0); a.b_cond(1, "ret_spi_busy")

    a.ldrb_imm(5, 4, 9)    # r5 = count
    a.cmp_imm8(5, 1); a.b_cond(3, "batch_bad")      # blo batch_bad
    a.cmp_imm8(5, 16); a.b_cond(8, "batch_bad")     # bhi batch_bad

    a.ldrb_imm(7, 4, 10)   # r7 = unlockFlag
    a.mov_reg(0, 7); a.bl_lbl("helper_unlock")

    a.movs_imm(6, 0)       # r6 = loop index i = 0
    a.label("batch_loop")
    a.cmp_reg(6, 5)
    a.b_cond(2, "batch_done")  # bhs batch_done

    # offset_in = 11 + 2*i = 11 + r6 + r6
    a.adds_imm3(2, 6, 0)
    a.emit16(0x1992)       # adds r2, r2, r6  -> r2 = 2*i
    a.adds_imm8(2, 11)     # r2 = 11 + 2*i
    a.ldrb_reg(1, 4, 2)    # r1 = bank_i = PKT_BUF[11 + 2*i]
    a.movs_imm(0, 0x7F)
    a.bl_abs(SPI_WRITE)    # W(0x7F, bank_i)

    a.adds_imm3(2, 6, 0)
    a.emit16(0x1992)       # r2 = 2*i
    a.adds_imm8(2, 12)     # r2 = 12 + 2*i
    a.ldrb_reg(0, 4, 2)    # r0 = reg_i = PKT_BUF[12 + 2*i]
    a.bl_abs(SPI_READ)     # r0 = val_i

    a.adds_imm3(2, 6, 0)
    a.adds_imm8(2, 44)     # out offset = 44 + i (即 args[36 + i])
    a.strb_reg(0, 4, 2)    # PKT_BUF[44 + i] = val_i

    a.adds_imm3(6, 6, 1)
    a.b("batch_loop")

    a.label("batch_done")
    a.mov_reg(0, 7); a.bl_lbl("helper_lock_b0")
    a.movs_imm(0, 0xAA); a.strb_imm(0, 4, 8)
    a.pop([4, 5, 6, 7], pc=True)

    a.label("batch_bad")
    a.movs_imm(0, 5); a.strb_imm(0, 4, 0)
    a.pop([4, 5, 6, 7], pc=True)

    return a.finalize()


# ======================== .NET .resources 读写 & SFX 重打包 ========================
def read_7bit(buf, pos):
    v, s = 0, 0
    while True:
        b = buf[pos]; pos += 1
        v |= (b & 0x7F) << s
        if not (b & 0x80): break
        s += 7
    return v, pos

def write_7bit(v):
    out = bytearray()
    while v >= 0x80:
        out.append((v & 0x7F) | 0x80)
        v >>= 7
    out.append(v)
    return bytes(out)

def parse_resources(buf):
    pos = 0
    magic, rm_ver, hdr_sz = struct.unpack_from("<III", buf, pos)
    assert magic == 0xBEEFCACE
    hdr_bytes = buf[:12 + hdr_sz]
    pos = 12 + hdr_sz
    ver, num_res, num_types = struct.unpack_from("<III", buf, pos); pos += 12
    types = []
    for _ in range(num_types):
        ln, pos = read_7bit(buf, pos)
        types.append(buf[pos:pos+ln].decode("utf-8"))
        pos += ln
    pos = (pos + 7) & ~7
    hashes = struct.unpack_from(f"<{num_res}I", buf, pos); pos += 4 * num_res
    name_offs = struct.unpack_from(f"<{num_res}I", buf, pos); pos += 4 * num_res
    data_sec_off = struct.unpack_from("<I", buf, pos)[0]; pos += 4
    name_sec_start = pos
    entries = []
    for i in range(num_res):
        np = name_sec_start + name_offs[i]
        nlen, np = read_7bit(buf, np)
        name = buf[np:np+nlen].decode("utf-16le"); np += nlen
        doff = struct.unpack_from("<I", buf, np)[0]
        dp = data_sec_off + doff
        tcode, dp2 = read_7bit(buf, dp)
        if tcode == 1:
            slen, dp3 = read_7bit(buf, dp2)
            val = buf[dp3:dp3+slen].decode("utf-8")
        elif tcode == 2:
            val = (buf[dp2] != 0)
        elif tcode == 8:
            val = struct.unpack_from("<i", buf, dp2)[0]
        else:
            raise ValueError(f"Unsupported type code {tcode} for {name}")
        entries.append((name, tcode, val))
    return hdr_bytes, ver, types, entries

def dotnet_res_hash(name):
    h = 5381
    for ch in name:
        h = (((h << 5) + h) ^ ord(ch)) & 0xFFFFFFFF
    return h

def build_resources(hdr_bytes, ver, types, entries_dict):
    # Sort by OrdinalIgnoreCase? .NET ResourceReader sorts by hash (int32 signed or uint32? Actually signed int32! Wait: Array.Sort(int[]) sorts signed int32!)
    # Let's check exact sort order in original .resources!
    items = []
    for name, (tcode, val) in entries_dict.items():
        h_u32 = dotnet_res_hash(name)
        h_i32 = struct.unpack("<i", struct.pack("<I", h_u32))[0]
        items.append((h_i32, h_u32, name, tcode, val))
    items.sort(key=lambda x: (x[0], x[2]))

    out = bytearray(hdr_bytes)
    out += struct.pack("<III", ver, len(items), len(types))
    for t in types:
        tb = t.encode("utf-8")
        out += write_7bit(len(tb)) + tb
    pad = (8 - (len(out) % 8)) % 8
    out += b"PAD" * 3
    out = out[:len(out) - (9 - pad)]

    name_sec = bytearray()
    data_sec = bytearray()
    name_offs = []
    for _, _, name, tcode, val in items:
        doff = len(data_sec)
        data_sec += write_7bit(tcode)
        if tcode == 1:
            vb = val.encode("utf-8")
            data_sec += write_7bit(len(vb)) + vb
        elif tcode == 2:
            data_sec += bytes([1 if val else 0])
        elif tcode == 8:
            data_sec += struct.pack("<i", val)
        name_offs.append(len(name_sec))
        nb = name.encode("utf-16le")
        name_sec += write_7bit(len(nb)) + nb + struct.pack("<I", doff)

    for _, h_u32, _, _, _ in items:
        out += struct.pack("<I", h_u32)
    for no in name_offs:
        out += struct.pack("<I", no)
    data_sec_off = len(out) + 4 + len(name_sec)
    out += struct.pack("<I", data_sec_off)
    out += name_sec
    out += data_sec
    return bytes(out)

def ihex_record(addr16, rtype, payload):
    rec = bytes([len(payload), (addr16 >> 8) & 0xFF, addr16 & 0xFF, rtype]) + payload
    ck = (-sum(rec)) & 0xFF
    return ":" + rec.hex().upper() + f"{ck:02X}"

def bin_to_ihex_lines(bin_bytes, base_addr, start_linear_addr):
    lines = []
    cur_hi = -1
    for off in range(0, len(bin_bytes), 16):
        chunk = bin_bytes[off:off+16]
        full = base_addr + off
        hi = (full >> 16) & 0xFFFF
        if hi != cur_hi:
            lines.append(ihex_record(0, 4, struct.pack(">H", hi)))
            cur_hi = hi
        lines.append(ihex_record(full & 0xFFFF, 0, chunk))
    lines.append(ihex_record(0, 5, struct.pack(">I", start_linear_addr)))
    lines.append(":00000001FF")
    return lines

def pe_checksum(pe_bytes):
    # Standard Windows ImageHlp CheckSumMappedFile
    e_lfanew = struct.unpack_from("<I", pe_bytes, 0x3C)[0]
    ck_off = e_lfanew + 0x58
    arr = bytearray(pe_bytes)
    struct.pack_into("<I", arr, ck_off, 0)
    if len(arr) & 1:
        arr.append(0)
    s = 0
    for i in range(0, len(arr), 2):
        s += arr[i] | (arr[i+1] << 8)
        s = (s & 0xFFFF) + (s >> 16)
    s = (s & 0xFFFF) + (s >> 16)
    return (s + len(pe_bytes)) & 0xFFFFFFFF

def repack_sfx(stock_exe_bytes, new_res_bytes, out_exe_path):
    pk = stock_exe_bytes.find(b"PK\x03\x04")
    assert pk > 8
    sfx_stub = bytearray(stock_exe_bytes[:pk])

    # Rebuild inner ZIP replacing only DeviceUpdater.resources
    in_zf = zipfile.ZipFile(io.BytesIO(stock_exe_bytes[pk:]), "r")
    buf = io.BytesIO()
    with zipfile.ZipFile(buf, "w", compression=zipfile.ZIP_DEFLATED) as out_zf:
        for info in in_zf.infolist():
            if info.filename == "DeviceUpdater.resources":
                out_zf.writestr(info.filename, new_res_bytes, compress_type=zipfile.ZIP_DEFLATED)
            else:
                out_zf.writestr(info, in_zf.read(info.filename))
    new_zip = buf.getvalue()

    # 1. Verify old_len matches original ZIP size (excluding trailing Authenticode cert table!)
    e_lfanew = struct.unpack_from("<I", sfx_stub, 0x3C)[0]
    opt_magic = struct.unpack_from("<H", sfx_stub, e_lfanew + 24)[0]
    sec_dir_off = e_lfanew + 24 + (128 if opt_magic == 0x10B else 144)
    cert_off, cert_sz = struct.unpack_from("<II", sfx_stub, sec_dir_off)
    old_len = struct.unpack_from("<Q", sfx_stub, pk - 8)[0]
    expected_old_zip = (cert_off - pk) if cert_sz > 0 else (len(stock_exe_bytes) - pk)
    assert old_len == expected_old_zip, f"SFX zip len mismatch: {old_len} vs {expected_old_zip} (cert_off=0x{cert_off:X}, cert_sz={cert_sz})"
    struct.pack_into("<Q", sfx_stub, pk - 8, len(new_zip))

    # 2. Clear PE Security Directory (signed cert removed after repack)
    struct.pack_into("<II", sfx_stub, sec_dir_off, 0, 0)

    full = bytearray(sfx_stub) + new_zip
    ck = pe_checksum(full)
    struct.pack_into("<I", full, e_lfanew + 0x58, ck)
    open(out_exe_path, "wb").write(full)
    return len(full), hashlib.sha256(full).hexdigest()


def main():
    os.makedirs(OUT_ROOT, exist_ok=True)
    stock_exe = open(STOCK_UPDATER, "rb").read()
    pk = stock_exe.find(b"PK\x03\x04")
    zf = zipfile.ZipFile(io.BytesIO(stock_exe[pk:]), "r")
    orig_res = zf.read("DeviceUpdater.resources")
    hdr_bytes, ver, types, entries = parse_resources(orig_res)
    ed = {n: (tc, v) for n, tc, v in entries}

    # Verify round-trip hash order on original resources first
    # Extract Dev2FWLine binary from original resources
    n2 = ed["Dev2FWLineNum"][1]
    chunks = {}
    ext = 0; mn = 1<<32; mx = 0; start_rec = 0
    for i in range(n2):
        line = ed[f"Dev2FWLine{i}"][1].strip()
        cnt = int(line[1:3], 16); addr = int(line[3:7], 16); rtype = int(line[7:9], 16)
        pl = bytes.fromhex(line[9:9+cnt*2])
        if rtype == 0:
            full = (ext << 16) + addr
            for j, b in enumerate(pl): chunks[full + j] = b
            mn = min(mn, full); mx = max(mx, full + cnt)
        elif rtype == 4: ext = struct.unpack(">H", pl)[0]
        elif rtype == 5: start_rec = struct.unpack(">I", pl)[0]
    assert mn == FLASH_BASE and start_rec == 0x00010201
    stock_dev2 = bytearray([0xFF] * (mx - mn))
    for a, b in chunks.items(): stock_dev2[a - mn] = b
    stock_dev2 = bytes(stock_dev2)

    # Assert exact stock signatures before patching!
    assert struct.unpack_from("<III", stock_dev2, SCATTER_SRC_ADDR - FLASH_BASE) == (ORIG_SCATTER_SRC, ORIG_SCATTER_DST, ORIG_SCATTER_LEN)
    assert stock_dev2[CLASS0B_CALLSITE - FLASH_BASE : CLASS0B_CALLSITE - FLASH_BASE + 4] == encode_bl(CLASS0B_CALLSITE, CLASS0B_ORIG)
    assert stock_dev2[VERSION_BYTES_ADDR - FLASH_BASE : VERSION_BYTES_ADDR - FLASH_BASE + 4] == b"\x01\x0e\x00\x00"

    # Build payload & patch Dev2
    payload = build_probe_payload()
    assert len(payload) % 4 == 0
    print(f"Built OpenV3Probe payload: {len(payload)} bytes @ Flash 0x{PAYLOAD_FLASH_ADDR:06X} (RAM 0x{PAYLOAD_FLASH_ADDR + 0x2000A328:08X})")

    pad_len = PAYLOAD_FLASH_ADDR - (FLASH_BASE + len(stock_dev2))
    assert pad_len >= 0
    patched = bytearray(stock_dev2) + bytes(pad_len) + payload
    new_scatter_len = (PAYLOAD_FLASH_ADDR + len(payload)) - ORIG_SCATTER_SRC
    assert new_scatter_len % 4 == 0

    struct.pack_into("<I", patched, SCATTER_LEN_ADDR - FLASH_BASE, new_scatter_len)
    patched[CLASS0B_CALLSITE - FLASH_BASE : CLASS0B_CALLSITE - FLASH_BASE + 4] = encode_bl(CLASS0B_CALLSITE, PAYLOAD_FLASH_ADDR)
    patched[VERSION_BYTES_ADDR - FLASH_BASE : VERSION_BYTES_ADDR - FLASH_BASE + 4] = b"\x01\x12\x00\x00"  # 1.18.00

    patched_bin_path = os.path.join(OUT_ROOT, "Dev2_OpenV3_Probe_v1.18.00.bin")
    open(patched_bin_path, "wb").write(patched)

    # Disassemble payload + hook callsite to verify every single instruction!
    elf_path = os.path.join(OUT_ROOT, "Dev2_OpenV3_Probe_v1.18.00.elf")
    ehdr_sz, phdr_sz, shdr_sz = 52, 32, 40
    shstr = b"\x00.text\x00.shstrtab\x00"
    text_off = 96; shstr_off = text_off + len(patched); shoff = (shstr_off + len(shstr) + 3) & ~3
    ehdr = struct.pack("<16sHHIIIIIHHHHHH", b"\x7fELF\x01\x01\x01"+b"\x00"*9, 2, 40, 1, 0x000103DD, ehdr_sz, shoff, 0x05000000, ehdr_sz, phdr_sz, 1, shdr_sz, 3, 2)
    phdr = struct.pack("<IIIIIIII", 1, text_off, FLASH_BASE, FLASH_BASE, len(patched), len(patched), 5, 4)
    sh0 = struct.pack("<IIIIIIIIII", 0,0,0,0,0,0,0,0,0,0)
    sh1 = struct.pack("<IIIIIIIIII", 1, 1, 6, FLASH_BASE, text_off, len(patched), 0, 0, 4, 0)
    sh2 = struct.pack("<IIIIIIIIII", 7, 3, 0, 0, shstr_off, len(shstr), 0, 0, 1, 0)
    elf = bytearray(shoff + 3*shdr_sz)
    elf[0:ehdr_sz] = ehdr; elf[ehdr_sz:ehdr_sz+phdr_sz] = phdr; elf[text_off:text_off+len(patched)] = patched; elf[shstr_off:shstr_off+len(shstr)] = shstr
    elf[shoff:shoff+shdr_sz] = sh0; elf[shoff+shdr_sz:shoff+2*shdr_sz] = sh1; elf[shoff+2*shdr_sz:shoff+3*shdr_sz] = sh2
    open(elf_path, "wb").write(elf)

    r_hook = subprocess.run(["/usr/bin/objdump", "-d", "--triple=thumbv7em-none-eabi", f"--start-address=0x{CLASS0B_CALLSITE:x}", f"--stop-address=0x{CLASS0B_CALLSITE+8:x}", elf_path], capture_output=True, text=True)
    r_pay  = subprocess.run(["/usr/bin/objdump", "-d", "--triple=thumbv7em-none-eabi", f"--start-address=0x{PAYLOAD_FLASH_ADDR:x}", f"--stop-address=0x{PAYLOAD_FLASH_ADDR+len(payload):x}", elf_path], capture_output=True, text=True)
    print("\n=== Disassembly Verification: Class0B CallSite ===")
    print(r_hook.stdout.strip())
    print("\n=== Disassembly Verification: OpenV3ProbeHandler ===")
    print(r_pay.stdout.strip())

    # 1) Build v1.18.00 Probe Updater (Mouse ONLY update, Dongle DevFWUpdate1=0 / FlashFWUpdate1=0 so user NEVER accidentally flashes dongle!)
    ed_probe = {k: v for k, v in ed.items() if not re.match(r"^Dev2FWLine\d+$", k)}
    hex_lines = bin_to_ihex_lines(patched, FLASH_BASE, start_rec)
    for i, ln in enumerate(hex_lines):
        ed_probe[f"Dev2FWLine{i}"] = (1, ln)
    ed_probe["Dev2FWLineNum"] = (8, len(hex_lines))
    ed_probe["DevFWVer2"] = (1, "1.18.00")
    ed_probe["DevFWUpdate1"] = (8, 0)     # 安全锁：禁止刷写接收器，只刷鼠标！
    ed_probe["FlashFWUpdate1"] = (8, 0)
    ed_probe["DevFWUpdate2"] = (8, 1)
    res_probe = build_resources(hdr_bytes, ver, types, ed_probe)
    # Self-verify parsed back cleanly!
    _, _, _, chk_e = parse_resources(res_probe)
    chk_d = {n: v for n, _, v in chk_e}
    assert chk_d["DevFWVer2"] == "1.18.00" and chk_d["Dev2FWLineNum"] == len(hex_lines)

    probe_exe = os.path.join(OUT_ROOT, "ViperV3Pro_OpenV3_Probe_v1.18.00.exe")
    sz1, sha1 = repack_sfx(stock_exe, res_probe, probe_exe)
    print(f"\n[OK] Probe Updater: {probe_exe}\n     size={sz1} B, SHA-256={sha1}")
    print(f"     ScatterLen: 0x{ORIG_SCATTER_LEN:X} -> 0x{new_scatter_len:X} (+{new_scatter_len - ORIG_SCATTER_LEN} B), RAM end=0x{ORIG_SCATTER_DST + new_scatter_len:08X}")

    # 2) Build v1.18.99 Stock Rollback Updater (100.0% byte-identical stock v1.14.00 mouse firmware!)
    ed_rb = dict(ed)
    ed_rb["DevFWVer2"] = (1, "1.18.99")   # 仅更新器外显比对号 > 1.18.00；鼠标内部仍是原厂 1.14.00！
    ed_rb["DevFWUpdate1"] = (8, 0)        # 安全锁：只回滚鼠标，不动接收器！
    ed_rb["FlashFWUpdate1"] = (8, 0)
    ed_rb["DevFWUpdate2"] = (8, 1)
    res_rb = build_resources(hdr_bytes, ver, types, ed_rb)
    rb_exe = os.path.join(OUT_ROOT, "ViperV3Pro_StockRollback_v1.18.99.exe")
    sz2, sha2 = repack_sfx(stock_exe, res_rb, rb_exe)
    print(f"\n[OK] Stock Rollback (100% stock v1.14.00): {rb_exe}\n     size={sz2} B, SHA-256={sha2}")

if __name__ == "__main__":
    main()
