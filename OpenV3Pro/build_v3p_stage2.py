#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
OpenV3Pro 阶段 2 · 纯净零掉帧 Flash 掉电持久化固件构建与校验器 (v1.19.02)
基线：官方原厂 ViperV3Pro_00C100C0_FirmwareUpdater_v1.14.00_r2.exe（零第三方代码）
构建链：本机 clang (--target=thumbv7em-none-eabi -mcpu=cortex-m4 -Os) 编译 openv3_stage2.c
       -> 纯 Python 零依赖 ELF 静态链接器重定位到 Flash 0x029D00 (RAM 0x20034028)
       -> 仅注入 4 个已真机验证的 Hook 点 (Class0B, Mode1#1, Mode1#2, Mode2)，不碰 Motion Burst！
       -> 全量 objdump 反汇编验真（0 Unknowns + 核对 4 个 Hook 目标）
       -> 输出全自研 v1.19.02 固件更新器 + 100% 逐字节原厂 v1.19.99 回滚包（均带只刷鼠标安全锁）
"""

import io, os, re, struct, subprocess, zipfile, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from build_v3p_probe import (
    STOCK_UPDATER, FLASH_BASE, SCATTER_SRC_ADDR, SCATTER_DST_ADDR, SCATTER_LEN_ADDR,
    ORIG_SCATTER_SRC, ORIG_SCATTER_DST, ORIG_SCATTER_LEN,
    CLASS0B_CALLSITE, CLASS0B_ORIG, VERSION_BYTES_ADDR,
    PAYLOAD_FLASH_ADDR, encode_bl, parse_resources, build_resources,
    bin_to_ihex_lines, repack_sfx
)

C_SRC    = os.path.join(os.path.dirname(os.path.abspath(__file__)), "openv3_stage2.c")
OUT_ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "build_fw_stage2")

# === 官方 v1.14.00_r2 实证符号 ===
MODE1_ORIG     = 0x0001B3AC
MODE1_CALL1_BW = 0x0001E312   # 原指令 b.w 0x1b3ac
MODE1_CALL2_BL = 0x00021326   # 原指令 bl  0x1b3ac
MODE2_ORIG     = 0x0001B4F8
MODE2_CALL_BL  = 0x0001C0C8   # 原指令 bl  0x1b4f8

# ARM ELF relocation types
R_ARM_NONE            = 0
R_ARM_ABS32           = 2
R_ARM_THM_CALL        = 10
R_ARM_THM_JUMP24      = 30
R_ARM_THM_MOVW_ABS_NC = 47
R_ARM_THM_MOVT_ABS    = 48
R_ARM_THM_JUMP11      = 102


def encode_bw(from_addr: int, to_addr: int) -> bytes:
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
    hw2 = 0x9000 | (J1 << 13) | (J2 << 11) | imm11
    return struct.pack("<HH", hw1, hw2)


def compile_and_link_c_payload(c_path: str, base_flash_addr: int) -> bytes:
    os.makedirs(OUT_ROOT, exist_ok=True)
    obj_path = os.path.join(OUT_ROOT, "openv3_stage2.o")
    cmd = [
        "clang", "--target=thumbv7em-none-eabi", "-mcpu=cortex-m4", "-mthumb",
        "-Os", "-ffreestanding", "-fno-builtin", "-fno-stack-protector",
        "-fno-exceptions", "-fno-unwind-tables", "-fno-asynchronous-unwind-tables",
        "-ffunction-sections", "-fdata-sections", "-Wall", "-Wextra", "-Werror",
        "-c", c_path, "-o", obj_path
    ]
    r = subprocess.run(cmd, capture_output=True, text=True)
    if r.stderr.strip():
        print("[clang stderr]", r.stderr.strip())
    assert r.returncode == 0, f"clang compile failed: {r.returncode}"

    elf = open(obj_path, "rb").read()
    assert elf[:4] == b"\x7fELF" and elf[4] == 1 and elf[5] == 1
    e_shoff, = struct.unpack_from("<I", elf, 32)
    e_shentsize, e_shnum, e_shstrndx = struct.unpack_from("<HHH", elf, 46)

    shdrs = []
    for i in range(e_shnum):
        off = e_shoff + i * e_shentsize
        sh = struct.unpack_from("<IIIIIIIIII", elf, off)
        shdrs.append({
            "idx": i, "name_off": sh[0], "type": sh[1], "flags": sh[2],
            "addr": sh[3], "offset": sh[4], "size": sh[5], "link": sh[6],
            "info": sh[7], "align": max(1, sh[8]), "entsize": sh[9]
        })
    shstr = elf[shdrs[e_shstrndx]["offset"] : shdrs[e_shstrndx]["offset"] + shdrs[e_shstrndx]["size"]]
    for sh in shdrs:
        end = shstr.index(b"\x00", sh["name_off"])
        sh["name"] = shstr[sh["name_off"]:end].decode("ascii", errors="ignore")

    symtab_sh = [s for s in shdrs if s["type"] == 2][0]
    strtab_sh = shdrs[symtab_sh["link"]]
    strtab = elf[strtab_sh["offset"] : strtab_sh["offset"] + strtab_sh["size"]]
    syms = []
    for off in range(0, symtab_sh["size"], symtab_sh["entsize"]):
        st_name, st_value, st_size, st_info, st_other, st_shndx = struct.unpack_from("<IIIBBH", elf, symtab_sh["offset"] + off)
        end = strtab.index(b"\x00", st_name)
        nm = strtab[st_name:end].decode("ascii", errors="ignore")
        syms.append({
            "name": nm, "value": st_value, "size": st_size,
            "bind": st_info >> 4, "type": st_info & 0xF, "shndx": st_shndx
        })

    alloc_secs = [s for s in shdrs if (s["flags"] & 2) and s["size"] > 0 and not s["name"].startswith(".ARM.")]
    def sec_order(s):
        if s["name"] == ".text.entry": return (0, s["name"])
        if s["name"].startswith(".text"): return (1, s["name"])
        if s["name"].startswith(".rodata"): return (2, s["name"])
        return (3, s["name"])
    alloc_secs.sort(key=sec_order)
    assert alloc_secs[0]["name"] == ".text.entry", f"First section must be .text.entry, got {alloc_secs[0]['name']}"

    buf = bytearray()
    sec_vaddr = {}
    sec_off = {}
    DELTA = 0x2000A328
    for s in alloc_secs:
        al = max(4, s["align"])
        while len(buf) % al != 0:
            buf.append(0)
        sec_off[s["idx"]] = len(buf)
        sec_vaddr[s["idx"]] = base_flash_addr + len(buf)
        if s["type"] == 8:
            buf += bytes(s["size"])
        else:
            buf += elf[s["offset"] : s["offset"] + s["size"]]
    while len(buf) % 4 != 0:
        buf.append(0)

    rel_count = 0
    for s in shdrs:
        if s["type"] != 9:
            continue
        tgt_sec = s["info"]
        if tgt_sec not in sec_off:
            continue
        for off in range(0, s["size"], s["entsize"]):
            r_offset, r_info = struct.unpack_from("<II", elf, s["offset"] + off)
            r_sym = r_info >> 8
            r_type = r_info & 0xFF
            sym = syms[r_sym]
            assert sym["shndx"] in sec_vaddr, f"Unresolved external symbol: {sym['name']} (shndx={sym['shndx']})"
            S_flash = sec_vaddr[sym["shndx"]] + sym["value"]
            S_ram   = S_flash + DELTA
            P_off   = sec_off[tgt_sec] + r_offset
            P_flash = base_flash_addr + P_off

            if r_type in (R_ARM_THM_CALL, R_ARM_THM_JUMP24):
                hw1, hw2 = struct.unpack_from("<HH", buf, P_off)
                is_bl = (r_type == R_ARM_THM_CALL)
                assert is_bl == ((hw2 & 0x4000) != 0), f"Mismatch reloc/opcode at 0x{P_flash:x}: r_type={r_type} hw2=0x{hw2:04x}"
                S0 = (hw1 >> 10) & 1
                J1 = (hw2 >> 13) & 1; J2 = (hw2 >> 11) & 1
                I1 = (~(J1 ^ S0)) & 1; I2 = (~(J2 ^ S0)) & 1
                imm = (S0 << 24) | (I1 << 23) | (I2 << 22) | ((hw1 & 0x3FF) << 12) | ((hw2 & 0x7FF) << 1)
                if S0: imm -= (1 << 25)
                target = (S_flash & ~1) + imm + 4
                buf[P_off:P_off+4] = encode_bl(P_flash, target) if is_bl else encode_bw(P_flash, target)
                rel_count += 1
            elif r_type == R_ARM_ABS32:
                addend, = struct.unpack_from("<I", buf, P_off)
                struct.pack_into("<I", buf, P_off, (S_ram + addend) & 0xFFFFFFFF)
                rel_count += 1
            elif r_type in (R_ARM_THM_MOVW_ABS_NC, R_ARM_THM_MOVT_ABS):
                hw1, hw2 = struct.unpack_from("<HH", buf, P_off)
                imm4 = hw1 & 0xF; i_b = (hw1 >> 10) & 1; imm3 = (hw2 >> 12) & 0x7; imm8 = hw2 & 0xFF
                addend = (imm4 << 12) | (i_b << 11) | (imm3 << 8) | imm8
                val = (S_ram + addend) & 0xFFFFFFFF
                imm16 = (val >> 16) if r_type == R_ARM_THM_MOVT_ABS else (val & 0xFFFF)
                n_imm4 = (imm16 >> 12) & 0xF
                n_i    = (imm16 >> 11) & 1
                n_imm3 = (imm16 >> 8) & 0x7
                n_imm8 = imm16 & 0xFF
                nhw1 = (hw1 & 0xFBF0) | (n_i << 10) | n_imm4
                nhw2 = (hw2 & 0x8F00) | (n_imm3 << 12) | n_imm8
                struct.pack_into("<HH", buf, P_off, nhw1, nhw2)
                rel_count += 1
            elif r_type == R_ARM_THM_JUMP11:
                hw1, = struct.unpack_from("<H", buf, P_off)
                imm = (hw1 & 0x7FF) << 1
                if imm & 0x800: imm -= 0x1000
                target = (S_flash & ~1) + imm + 4
                diff = target - (P_flash + 4)
                assert -2048 <= diff <= 2046 and (diff % 2 == 0)
                struct.pack_into("<H", buf, P_off, 0xE000 | ((diff >> 1) & 0x7FF))
                rel_count += 1
            elif r_type == R_ARM_NONE:
                pass
            else:
                raise RuntimeError(f"Unsupported ARM reloc type {r_type} at 0x{P_flash:x} sym={sym['name']}")

    print(f"[LINK OK] {len(alloc_secs)} sections, {rel_count} relocations, total payload = {len(buf)} bytes @ 0x{base_flash_addr:06X}")
    for nm in ("openv3_entry_table", "class0b_hook", "mode1_hook", "mode2_hook", "apply_persistent_cfg"):
        matches = [x for x in syms if x["name"] == nm and x["shndx"] in sec_vaddr]
        if matches:
            fa = sec_vaddr[matches[0]["shndx"]] + (matches[0]["value"] & ~1)
            print(f"          sym {nm:22s}: Flash=0x{fa:06X}  RAM=0x{fa+DELTA:08X}")
    return bytes(buf)


def main():
    os.makedirs(OUT_ROOT, exist_ok=True)
    stock_path = sys.argv[1] if len(sys.argv) > 1 else STOCK_UPDATER
    assert os.path.isfile(stock_path), f"请先从雷蛇官网下载官方原厂更新器并传参或放至同目录: {stock_path}"
    stock_exe = open(stock_path, "rb").read()
    pk = stock_exe.find(b"PK\x03\x04")
    zf = zipfile.ZipFile(io.BytesIO(stock_exe[pk:]), "r")
    orig_res = zf.read("DeviceUpdater.resources")
    hdr_bytes, ver, types, entries = parse_resources(orig_res)
    ed = {n: (tc, v) for n, tc, v in entries}

    n2 = ed["Dev2FWLineNum"][1]
    chunks = {}; ext = 0; mn = 1 << 32; mx = 0; start_rec = 0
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
    stock_dev2 = bytearray([0xFF] * (mx - mn))
    for a_i, b_i in chunks.items(): stock_dev2[a_i - mn] = b_i
    stock_dev2 = bytes(stock_dev2)

    # 严格断言原厂特征（绝不盲打）
    assert struct.unpack_from("<III", stock_dev2, SCATTER_SRC_ADDR - FLASH_BASE) == (ORIG_SCATTER_SRC, ORIG_SCATTER_DST, ORIG_SCATTER_LEN)
    assert stock_dev2[CLASS0B_CALLSITE - FLASH_BASE : CLASS0B_CALLSITE - FLASH_BASE + 4] == encode_bl(CLASS0B_CALLSITE, CLASS0B_ORIG)
    assert stock_dev2[MODE1_CALL1_BW - FLASH_BASE : MODE1_CALL1_BW - FLASH_BASE + 4] == encode_bw(MODE1_CALL1_BW, MODE1_ORIG)
    assert stock_dev2[MODE1_CALL2_BL - FLASH_BASE : MODE1_CALL2_BL - FLASH_BASE + 4] == encode_bl(MODE1_CALL2_BL, MODE1_ORIG)
    assert stock_dev2[MODE2_CALL_BL - FLASH_BASE : MODE2_CALL_BL - FLASH_BASE + 4] == encode_bl(MODE2_CALL_BL, MODE2_ORIG)
    assert stock_dev2[VERSION_BYTES_ADDR - FLASH_BASE : VERSION_BYTES_ADDR - FLASH_BASE + 4] == b"\x01\x0e\x00\x00"

    payload = compile_and_link_c_payload(C_SRC, PAYLOAD_FLASH_ADDR)
    assert len(payload) % 4 == 0 and len(payload) < 0x1200  # 远小于 0x20035000 状态区！

    pad_len = PAYLOAD_FLASH_ADDR - (FLASH_BASE + len(stock_dev2))
    patched = bytearray(stock_dev2) + bytes(pad_len) + payload
    new_scatter_len = (PAYLOAD_FLASH_ADDR + len(payload)) - ORIG_SCATTER_SRC
    assert new_scatter_len % 4 == 0
    ram_end = ORIG_SCATTER_DST + new_scatter_len
    assert ram_end < 0x20035000, f"RAM overlap with V3_STATE! ram_end=0x{ram_end:08X}"

    struct.pack_into("<I", patched, SCATTER_LEN_ADDR - FLASH_BASE, new_scatter_len)
    patched[CLASS0B_CALLSITE - FLASH_BASE : CLASS0B_CALLSITE - FLASH_BASE + 4] = encode_bl(CLASS0B_CALLSITE, PAYLOAD_FLASH_ADDR + 0)
    patched[MODE1_CALL1_BW   - FLASH_BASE : MODE1_CALL1_BW   - FLASH_BASE + 4] = encode_bw(MODE1_CALL1_BW,   PAYLOAD_FLASH_ADDR + 4)
    patched[MODE1_CALL2_BL   - FLASH_BASE : MODE1_CALL2_BL   - FLASH_BASE + 4] = encode_bl(MODE1_CALL2_BL,   PAYLOAD_FLASH_ADDR + 4)
    patched[MODE2_CALL_BL    - FLASH_BASE : MODE2_CALL_BL    - FLASH_BASE + 4] = encode_bl(MODE2_CALL_BL,    PAYLOAD_FLASH_ADDR + 8)
    patched[VERSION_BYTES_ADDR - FLASH_BASE : VERSION_BYTES_ADDR - FLASH_BASE + 4] = b"\x01\x13\x02\x00"  # v1.19.02

    patched_bin = os.path.join(OUT_ROOT, "Dev2_OpenV3_v1.19.02.bin")
    open(patched_bin, "wb").write(patched)

    # ELF + objdump 逐条指令验真！
    elf_path = os.path.join(OUT_ROOT, "Dev2_OpenV3_v1.19.02.elf")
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

    print("\n=== Hook Sites Verification ===")
    for nm, a0 in [("Class0B", CLASS0B_CALLSITE), ("Mode1_#1", MODE1_CALL1_BW), ("Mode1_#2", MODE1_CALL2_BL), ("Mode2", MODE2_CALL_BL)]:
        r = subprocess.run(["/usr/bin/objdump", "-d", "--triple=thumbv7em-none-eabi", f"--start-address=0x{a0:x}", f"--stop-address=0x{a0+4:x}", elf_path], capture_output=True, text=True)
        print(f"Hook [{nm:8s}]:", [ln.strip() for ln in r.stdout.splitlines() if f"{a0:x}:" in ln][0])

    r_pay = subprocess.run(["/usr/bin/objdump", "-d", "--triple=thumbv7em-none-eabi", f"--start-address=0x{PAYLOAD_FLASH_ADDR:x}", f"--stop-address=0x{PAYLOAD_FLASH_ADDR+len(payload):x}", elf_path], capture_output=True, text=True)
    asm_out = os.path.join(OUT_ROOT, "payload_v1.19.02.asm")
    open(asm_out, "w").write(r_pay.stdout)
    pay_lines = [ln for ln in r_pay.stdout.splitlines() if re.match(r"^\s+[0-9a-f]+:", ln)]
    unknowns = [ln for ln in pay_lines if "<unknown>" in ln]
    print(f"Payload disasm: {len(pay_lines)} insns, {len(unknowns)} unknowns -> {asm_out}")
    for ln in pay_lines[:6]:
        print(" ", ln)
    assert len(unknowns) == 0, f"Found <unknown> instructions: {unknowns}"

    # 1) 构建 v1.19.02 纯净零掉帧持久化更新器（鼠标单刷安全锁！）
    ed_fw = {k: v for k, v in ed.items() if not re.match(r"^Dev2FWLine\d+$", k)}
    hex_lines = bin_to_ihex_lines(patched, FLASH_BASE, start_rec)
    for i, ln in enumerate(hex_lines): ed_fw[f"Dev2FWLine{i}"] = (1, ln)
    ed_fw["Dev2FWLineNum"] = (8, len(hex_lines))
    ed_fw["DevFWVer2"] = (1, "1.19.02")
    ed_fw["DevFWUpdate1"] = (8, 0)
    ed_fw["FlashFWUpdate1"] = (8, 0)
    ed_fw["DevFWUpdate2"] = (8, 1)
    res_fw = build_resources(hdr_bytes, ver, types, ed_fw)
    fw_exe = os.path.join(OUT_ROOT, "ViperV3Pro_OpenV3_v1.19.02_FlashPersist.exe")
    sz1, sha1 = repack_sfx(stock_exe, res_fw, fw_exe)
    print(f"\n[OK] OpenV3 v1.19.02: {fw_exe}\n     size={sz1} B, SHA-256={sha1}")
    print(f"     ScatterLen: 0x{ORIG_SCATTER_LEN:X} -> 0x{new_scatter_len:X} (+{new_scatter_len-ORIG_SCATTER_LEN} B), RAM end=0x{ram_end:08X} (< 0x20035000)")

    # 2) 构建 v1.19.99 纯原厂回滚包（100% 逐字节原厂 v1.14.00）
    ed_rb = dict(ed)
    ed_rb["DevFWVer2"] = (1, "1.19.99")
    ed_rb["DevFWUpdate1"] = (8, 0)
    ed_rb["FlashFWUpdate1"] = (8, 0)
    ed_rb["DevFWUpdate2"] = (8, 1)
    res_rb = build_resources(hdr_bytes, ver, types, ed_rb)
    rb_exe = os.path.join(OUT_ROOT, "ViperV3Pro_StockRollback_v1.19.99.exe")
    sz2, sha2 = repack_sfx(stock_exe, res_rb, rb_exe)
    print(f"\n[OK] Stock Rollback v1.19.99 (100% stock v1.14.00): {rb_exe}\n     size={sz2} B, SHA-256={sha2}")


if __name__ == "__main__":
    main()
