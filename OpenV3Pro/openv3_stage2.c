/*
 * OpenV3Pro Stage 2 (v1.19.02) - Pure Zero-Drop Flash-Persistent Firmware Payload
 * 基线：Razer Viper V3 Pro 官方原厂 v1.14.00_r2（100% 独立自研，零第三方代码）
 *
 * v1.19.02 核心修复（根治 v1.19.01 刷上即严重卡顿掉帧的两个叠加元凶）：
 *   1. mode2_hook 严格模式变更门控：
 *      主循环 0x2113c -> 0x1beec -> 0x1c0c8 高频调用 MODE2_ORIG(0x1b4f8)。
 *      现仅当 RAM_MODE_CUR 真正发生变化（切档/唤醒）或开机首次进入工作模式时重放一次；
 *      平时 99.9999% 主循环调用 0 次 SPI、0 微秒额外开销！
 *   2. 整段原子 RAM_SPI_BUSY=1 总线大锁（防跨 Bank 期间被 8K Motion Burst 撞车）：
 *      原厂 SPI_WRITE 每写完 1 字节就清 RAM_SPI_BUSY=0，导致跨 Bank 6/7/C/D/18 间隙
 *      被 TIMER3_IRQ 的 MOTION_BURST(0x26494) 抢占读错 Bank 0x16，触发 0x26548 10ms 硬复位！
 *      现改为 60ns 关中断原子抢锁 + 全程持锁 RAM_SPI_BUSY=1 直到彻底切回 Bank 0 后释放。
 *      期间 MOTION_BURST 在 0x26438 见 RAM_SPI_BUSY==1 直接礼貌返回 0（0x264ba->0x26568 干净退出）。
 *   3. 纯净零入侵：不挂 Motion Burst / TIMER3 / GPIOTE / PPI，平时游戏传感中断 100% 走原厂路径。
 */

#include <stdint.h>

/* === 官方 v1.14.00_r2 实证地址表 === */
#define RAM_DELTA            0x2000A328U

/* Flash 常驻函数（不加 RAM_DELTA） */
#define FN_NVMC_ERASE_PAGE   ((void (*)(uint32_t))(0x00013A78U | 1U))
#define FN_NVMC_WRITE_WORD   ((void (*)(uint32_t, uint32_t))(0x00013AA8U | 1U))

/* RAM 重定位函数（均加 RAM_DELTA | 1） */
#define FN_MODE1_ORIG        ((void (*)(void))((0x0001B3ACU + RAM_DELTA) | 1U))
#define FN_MODE2_ORIG        ((void (*)(uint32_t, uint32_t))((0x0001B4F8U + RAM_DELTA) | 1U))
#define FN_CLASS0B_ORIG      ((void (*)(void))((0x00024654U + RAM_DELTA) | 1U))
#define FN_GPIO_CLR          ((void (*)(uint32_t))((0x00021C9EU + RAM_DELTA) | 1U))
#define FN_GPIO_SET          ((void (*)(uint32_t))((0x00021FC0U + RAM_DELTA) | 1U))
#define FN_DELAY_US          ((void (*)(uint32_t))((0x00021FFCU + RAM_DELTA) | 1U))
#define FN_SPIM3_XFER        ((void (*)(uint32_t, uint32_t, uint32_t, uint32_t))((0x000267E8U + RAM_DELTA) | 1U))
#define FN_WDT_FEED          ((void (*)(void))((0x000277DCU + RAM_DELTA) | 1U))

/* 原厂 RAM 变量与 DMA 缓冲区（100% dev2_114.asm 实证） */
#define RAM_LINK_MODE        ((volatile uint8_t *)0x20000044U)  /* 1=RF(无线), 4=USB(有线) */
#define RAM_DPI_XY           ((volatile uint8_t *)0x200000FEU)  /* 4 bytes */
#define RAM_MODE_CUR         ((volatile uint8_t *)0x2000020AU)  /* 0..13 */
#define RAM_SPI_BUSY         ((volatile uint8_t *)0x2000021BU)  /* [0x20000219+2] */
#define RAM_SPI_RDFLAG       ((volatile uint8_t *)0x2000021CU)  /* [0x20000219+3] */
#define RAM_PKT_BUF          ((volatile uint8_t *)0x200004B8U)  /* 90B HID 报告缓冲 */
#define RAM_POLL_CODE        ((volatile uint8_t *)0x20000514U)  /* 1=8K,2=4K,4=2K,8=1K */
#define RAM_SPI_TXBUF        0x2000C000U
#define RAM_SPI_RXBUF        0x2000E000U

/* 空闲 Flash 持久化页（原厂零引用，实体机全 0xFF） */
#define PERSIST_FLASH_PAGE   0x00098000U

/* 独立空闲 RAM 状态块（原厂 RAM 代码结束于 ~0x20034800，此处绝对空闲） */
#define V3_STATE_MAGIC       0x51593332U  /* "QY32" */
typedef struct {
    uint32_t magic;
    uint8_t  applied_once;
    uint8_t  last_mode;
    uint16_t apply_count;
    uint8_t  lock_timeouts;
    uint8_t  reserved[3];
} v3_state_t;
#define V3_STATE             ((volatile v3_state_t *)0x20035000U)

static inline volatile v3_state_t *get_state(void) {
    volatile v3_state_t *st = V3_STATE;
    if (st->magic != V3_STATE_MAGIC) {
        st->magic         = V3_STATE_MAGIC;
        st->applied_once  = 0;
        st->last_mode     = 0xFF;
        st->apply_count   = 0;
        st->lock_timeouts = 0;
    }
    return st;
}

/* ============================================================================
 * 入口跳转表（固定在 Payload +0x00 / +0x04 / +0x08，每条严格 4 字节 B.W）
 * ============================================================================ */
void class0b_hook(void);
void mode1_hook(void);
void mode2_hook(uint32_t dpi_x, uint32_t dpi_y);

__attribute__((section(".text.entry"), naked, used))
void openv3_entry_table(void) {
    __asm__ volatile(
        "b.w class0b_hook\n\t"
        "b.w mode1_hook\n\t"
        "b.w mode2_hook\n\t"
    );
}

/* ============================================================================
 * 校验 16 字节持久化槽："QYV3" + XOR(0..14)^0xA5 == [15]
 * ============================================================================ */
static int validate_cfg(const volatile uint8_t *p) {
    if (p[0] != 'Q' || p[1] != 'Y' || p[2] != 'V' || p[3] != '3') return 0;
    uint8_t acc = 0xA5;
    for (uint32_t i = 0; i < 15; i++) acc ^= p[i];
    if (p[15] != acc) return 0;
    /* 额外防呆：若开启了 FPS 覆写(EnableMask bit0)，FpsMode 必须在合法集合 1..4 */
    if ((p[5] & 0x01U) && (p[7] < 1U || p[7] > 4U)) return 0;
    return 1;
}

/* ============================================================================
 * 原子整段 SPI 总线锁与底层读写（严格 1:1 复刻原厂 0x2660c/0x265c0 时序，
 * 但全程保持 RAM_SPI_BUSY=1，绝不在切 Bank 中途释放！）
 * ============================================================================ */
static int spi_lock_acquire(void) {
    for (uint32_t tries = 0; tries < 400; tries++) {
        __asm__ volatile("cpsid i" ::: "memory");
        if (*RAM_SPI_BUSY == 0U) {
            *RAM_SPI_BUSY = 1U;
            __asm__ volatile("cpsie i" ::: "memory");
            return 1;
        }
        __asm__ volatile("cpsie i" ::: "memory");
        FN_DELAY_US(1U);
    }
    volatile v3_state_t *st = get_state();
    if (st->lock_timeouts < 255U) st->lock_timeouts++;
    return 0;
}

static inline void spi_lock_release(void) {
    __asm__ volatile("dmb" ::: "memory");
    *RAM_SPI_BUSY = 0U;
}

static void locked_spi_write(uint8_t reg, uint8_t val) {
    volatile uint8_t *tx = (volatile uint8_t *)RAM_SPI_TXBUF;
    FN_GPIO_CLR(0x11U);
    tx[0] = (uint8_t)(reg | 0x80U);
    tx[1] = val;
    FN_SPIM3_XFER(RAM_SPI_TXBUF, 2U, RAM_SPI_RXBUF, 0U);
    FN_DELAY_US(1U);
    FN_GPIO_SET(0x11U);
    FN_DELAY_US(3U);
}

static uint8_t locked_spi_read(uint8_t reg) {
    volatile uint8_t *tx = (volatile uint8_t *)RAM_SPI_TXBUF;
    volatile uint8_t *rx = (volatile uint8_t *)RAM_SPI_RXBUF;
    *RAM_SPI_RDFLAG = 1U;
    FN_GPIO_CLR(0x11U);
    tx[0] = (uint8_t)(reg & 0x7FU);
    tx[1] = 0U;
    FN_SPIM3_XFER(RAM_SPI_TXBUF, 2U, RAM_SPI_RXBUF, 3U);
    FN_GPIO_SET(0x11U);
    return rx[2];
}

static void locked_unlock(int do_unlock) {
    if (!do_unlock) return;
    locked_spi_write(0x7FU, 0x07U);
    locked_spi_write(0x40U, 0x41U);
}

static void locked_lock_and_bank0(int do_lock) {
    if (do_lock) {
        locked_spi_write(0x7FU, 0x07U);
        locked_spi_write(0x40U, 0x40U);
    }
    locked_spi_write(0x7FU, 0x00U);
}

static void locked_mod_bit(uint8_t bank, uint8_t reg, uint8_t mask, int set_bit) {
    locked_spi_write(0x7FU, bank);
    uint8_t v = locked_spi_read(reg);
    v = set_bit ? (uint8_t)(v | mask) : (uint8_t)(v & (uint8_t)(~mask));
    locked_spi_write(reg, v);
}

/* ============================================================================
 * 重放 Flash 0x098000 持久化配置（仅在开机首次 / 模式真正切换 / 用户保存时调用！）
 * ============================================================================ */
static void apply_persistent_cfg(void) {
    /* 1. 避让低电量休眠/节能模式 Mode 0/1 */
    uint8_t cur_mode = *RAM_MODE_CUR;
    if (cur_mode < 2U) return;

    /* 2. 校验 Flash 0x098000 有效性与 EnableMask */
    const volatile uint8_t *cfg = (const volatile uint8_t *)PERSIST_FLASH_PAGE;
    if (!validate_cfg(cfg)) return;
    uint8_t mask  = cfg[5];
    uint8_t flags = cfg[6];
    if (mask == 0U) return;

    FN_WDT_FEED();

    /* 3. 原子抢占整段 SPI 总线锁，全程防 MOTION_BURST 撞 Bank！ */
    if (!spi_lock_acquire()) return;

    locked_unlock(1);

    /* bit0 (0x01): 传感器静态高刷（严格合法时基 b06:53=0x01, b06:62=0x01，绝不写 0x00！） */
    if (mask & 0x01U) {
        uint8_t fps_mode = cfg[7];
        uint8_t reg_0742 = 0U;
        if      (fps_mode == 1U) reg_0742 = 0x1AU; /* 13K */
        else if (fps_mode == 2U) reg_0742 = 0x14U; /* 16K */
        else if (fps_mode == 3U) reg_0742 = 0x11U; /* 20K */
        else if (fps_mode == 4U) reg_0742 = 0x25U; /* StockHigh */
        if (reg_0742 != 0U) {
            locked_spi_write(0x7FU, 0x06U);
            locked_spi_write(0x53U, 0x01U);
            locked_spi_write(0x62U, 0x01U);
            locked_spi_write(0x7FU, 0x07U);
            locked_spi_write(0x42U, reg_0742);
        }
    }

    /* bit1 (0x02): 静止死区 b06:6B */
    if (mask & 0x02U) {
        locked_spi_write(0x7FU, 0x06U);
        locked_spi_write(0x6BU, cfg[8]);
    }

    /* bit2 (0x04): 落地平滑 b0C:4D + b18:54 */
    if (mask & 0x04U) {
        uint8_t land = cfg[9];
        locked_spi_write(0x7FU, 0x0CU);
        locked_spi_write(0x4DU, land);
        locked_spi_write(0x7FU, 0x18U);
        locked_spi_write(0x54U, land);
    }

    /* bit3 (0x08): 高 DPI 滤波 b0D:4F */
    if (mask & 0x08U) {
        locked_spi_write(0x7FU, 0x0DU);
        locked_spi_write(0x4FU, cfg[10]);
    }

    /* bit4 (0x10): MotionSync b0D:48 bit0 */
    if (mask & 0x10U) {
        locked_mod_bit(0x0DU, 0x48U, 0x01U, (flags & 0x01U) != 0U);
    }

    /* bit5 (0x20): 关 CPI 静置降档 b05:44 bit6 */
    if (mask & 0x20U) {
        locked_mod_bit(0x05U, 0x44U, 0x40U, (flags & 0x02U) != 0U);
    }

    /* bit6 (0x40): 禁止传感器休眠 b00:40 bit7 */
    if (mask & 0x40U) {
        locked_mod_bit(0x00U, 0x40U, 0x80U, (flags & 0x04U) != 0U);
    }

    /* 4. 上锁 + 切回 Bank 0 + 释放总线大锁！ */
    locked_lock_and_bank0(1);
    spi_lock_release();

    volatile v3_state_t *st = get_state();
    st->last_mode = cur_mode;
    st->apply_count++;
}

/* ============================================================================
 * Hook 1: mode1_hook（仅切回报率 / 切有线无线时低频调用；原厂末尾会调 0x26178(1)）
 * ============================================================================ */
void mode1_hook(void) {
    FN_MODE1_ORIG();
    volatile v3_state_t *st = get_state();
    if (*RAM_MODE_CUR >= 2U) {
        st->applied_once = 1U;
        apply_persistent_cfg();
    }
}

/* ============================================================================
 * Hook 2: mode2_hook（主循环 0x1c0c8 高频调用 —— 严格模式变更门控！）
 * ============================================================================ */
void mode2_hook(uint32_t dpi_x, uint32_t dpi_y) {
    uint8_t old_mode = *RAM_MODE_CUR;
    FN_MODE2_ORIG(dpi_x, dpi_y);
    uint8_t new_mode = *RAM_MODE_CUR;

    volatile v3_state_t *st = get_state();
    if (new_mode != old_mode || (st->applied_once == 0U && new_mode >= 2U)) {
        if (new_mode >= 2U) {
            st->applied_once = 1U;
            apply_persistent_cfg();
        } else {
            /* 进入休眠 Mode 0/1，待唤醒切回 >=2 时自然满足 new_mode != old_mode 自动重放 */
            st->last_mode = new_mode;
        }
    }
}

/* ============================================================================
 * Hook 3: class0b_hook（OpenV3 Native Protocol v2, Class 0x0B, cmd 0x89）
 * ============================================================================ */
void class0b_hook(void) {
    volatile uint8_t *pkt = RAM_PKT_BUF;
    if (pkt[7] != 0x89U) {
        FN_CLASS0B_ORIG();
        return;
    }

    FN_WDT_FEED();
    uint8_t op = pkt[8];

    /* op=0: Ping + 运行态 + Flash 有效位 + apply_count 诊断计数 */
    if (op == 0U) {
        volatile v3_state_t *st = get_state();
        pkt[8]  = 'Q';
        pkt[9]  = 'Y';
        pkt[10] = '3';
        pkt[11] = 'P';
        pkt[12] = 2U;    /* ProtoVer = 2 (纯净 Flash 持久化，无未验证帧同步中断) */
        pkt[13] = 1U;    /* v1.19.02 */
        pkt[14] = 19U;
        pkt[15] = 2U;
        pkt[16] = *RAM_MODE_CUR;
        pkt[17] = *RAM_LINK_MODE;
        pkt[18] = *RAM_POLL_CODE;
        pkt[19] = *RAM_SPI_BUSY;
        pkt[20] = RAM_DPI_XY[0];
        pkt[21] = RAM_DPI_XY[1];
        pkt[22] = RAM_DPI_XY[2];
        pkt[23] = RAM_DPI_XY[3];
        pkt[24] = (uint8_t)validate_cfg((const volatile uint8_t *)PERSIST_FLASH_PAGE);
        pkt[25] = (uint8_t)(st->apply_count & 0xFFU);
        pkt[26] = (uint8_t)((st->apply_count >> 8) & 0xFFU);
        pkt[27] = st->lock_timeouts;
        return;
    }

    /* op=1: 单寄存器写 + 回读（整段锁保护） */
    if (op == 1U) {
        uint8_t bank = pkt[9], reg = pkt[10], val = pkt[11], unlock = pkt[12];
        if (!spi_lock_acquire()) { pkt[0] = 3U; pkt[8] = 0xBBU; return; }
        locked_unlock(unlock != 0U);
        locked_spi_write(0x7FU, bank);
        locked_spi_write(reg, val);
        uint8_t rb = locked_spi_read(reg);
        locked_lock_and_bank0(unlock != 0U);
        spi_lock_release();
        pkt[8]  = 0xAAU;
        pkt[12] = rb;
        return;
    }

    /* op=2: 单寄存器读（整段锁保护） */
    if (op == 2U) {
        uint8_t bank = pkt[9], reg = pkt[10], unlock = pkt[11];
        if (!spi_lock_acquire()) { pkt[0] = 3U; pkt[8] = 0xBBU; return; }
        locked_unlock(unlock != 0U);
        locked_spi_write(0x7FU, bank);
        uint8_t rb = locked_spi_read(reg);
        locked_lock_and_bank0(unlock != 0U);
        spi_lock_release();
        pkt[8]  = 0xAAU;
        pkt[11] = rb;
        return;
    }

    /* op=3: 单包 1..16 寄存器批量读（整段锁保护，零撞 Bank！） */
    if (op == 3U) {
        uint8_t cnt = pkt[9], unlock = pkt[10];
        if (cnt < 1U || cnt > 16U) { pkt[0] = 5U; return; }
        if (!spi_lock_acquire()) { pkt[0] = 3U; pkt[8] = 0xBBU; return; }
        locked_unlock(unlock != 0U);
        for (uint32_t i = 0; i < cnt; i++) {
            uint8_t b = pkt[11U + i * 2U];
            uint8_t r = pkt[12U + i * 2U];
            locked_spi_write(0x7FU, b);
            pkt[44U + i] = locked_spi_read(r);
        }
        locked_lock_and_bank0(unlock != 0U);
        spi_lock_release();
        pkt[8] = 0xAAU;
        return;
    }

    /* op=4: 读取 16B Flash 持久化槽 */
    if (op == 4U) {
        const volatile uint8_t *fl = (const volatile uint8_t *)PERSIST_FLASH_PAGE;
        for (uint32_t i = 0; i < 16U; i++) pkt[9U + i] = fl[i];
        pkt[25] = (uint8_t)validate_cfg(fl);
        pkt[8]  = 0xAAU;
        return;
    }

    /* op=5: 写入 16B Flash 持久化槽 + 立刻重刷原厂基线并重放新配置 */
    if (op == 5U) {
        if (!validate_cfg(&pkt[9])) { pkt[0] = 5U; return; }

        /* 先拷贝到栈上 4 字节对齐数组，避免直接读非对齐 PKT_BUF[9] */
        uint32_t words[4];
        for (uint32_t w = 0; w < 4U; w++) {
            uint32_t base = 9U + w * 4U;
            words[w] = (uint32_t)pkt[base]
                     | ((uint32_t)pkt[base + 1U] << 8)
                     | ((uint32_t)pkt[base + 2U] << 16)
                     | ((uint32_t)pkt[base + 3U] << 24);
        }

        FN_WDT_FEED();
        FN_NVMC_ERASE_PAGE(PERSIST_FLASH_PAGE);
        FN_WDT_FEED();
        for (uint32_t w = 0; w < 4U; w++) {
            FN_NVMC_WRITE_WORD(PERSIST_FLASH_PAGE + w * 4U, words[w]);
        }
        FN_WDT_FEED();

        /* 强制原厂重刷一遍当前模式清理上次残留，再立刻原子重放新 Flash 配置 */
        *RAM_MODE_CUR = 0xFFU;
        FN_MODE1_ORIG();
        volatile v3_state_t *st = get_state();
        st->applied_once = 1U;
        apply_persistent_cfg();

        const volatile uint8_t *fl = (const volatile uint8_t *)PERSIST_FLASH_PAGE;
        for (uint32_t i = 0; i < 16U; i++) pkt[9U + i] = fl[i];
        pkt[8] = 0xAAU;
        return;
    }

    /* op=6: 擦除 Flash 持久化槽 + 秒恢复 100% 纯原厂状态 */
    if (op == 6U) {
        FN_WDT_FEED();
        FN_NVMC_ERASE_PAGE(PERSIST_FLASH_PAGE);
        FN_WDT_FEED();
        *RAM_MODE_CUR = 0xFFU;
        FN_MODE1_ORIG();
        volatile v3_state_t *st = get_state();
        st->applied_once = 1U;
        st->last_mode    = *RAM_MODE_CUR;
        pkt[8] = 0xAAU;
        return;
    }

    pkt[0] = 5U; /* 不支持的 op */
}
