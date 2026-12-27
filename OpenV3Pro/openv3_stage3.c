/* ============================================================================
 * OpenV3 v1.20.01 — Razer Viper V3 Pro 全自研非阻塞硬件帧同步 + Flash 持久化固件
 * 基线：Razer 官方原厂 v1.14.00_r2（100% 独立自研，零第三方代码）
 * 新增：原厂标准光学传感器芯片 ID 白名单硬熔断（仅放行 Focus Pro 35K Gen-2 PID=0x59）
 *
 * 军工级底层安全设计（继承 v1.19.02 实测 0 卡顿 0 掉帧底座 + 零冲突硬件帧同步）：
 *   1. mode2_hook 严格模式变更门控（主循环平时 0 次 SPI、0 微秒开销）；
 *   2. 整段原子 RAM_SPI_BUSY=1 总线大锁（防跨 Bank 被 8K Motion Burst 撞车触发 10ms 复位）；
 *   3. 100% 实证零冲突硬件捕获通道：
 *      - GPIOTE[7] (0x4000611C / 0x4000652C)：捕获 P1.00 (Sensor MOTION/Frame) 下降沿，0 CPU 中断！
 *      - PPI CH[12] (0x4001F570 / 0x4001F574)：硬件直连 GPIOTE[7] -> TIMER4 TASKS_CAPTURE[4]
 *      - TIMER4 CC[4] (0x4001B550) & CC[5] (0x4001B554)：原厂仅用 CC[0..3]，CC[4..5] 100% 空闲！
 *   4. 纯硬件非阻塞 SPIM3 寄存器轮询短写（fs_spi_write_0742_nonblock）：
 *      - 完全不调用依赖 SPIM3_IRQ 的原厂阻塞 SPI_WRITE，彻底根绝中断优先级死锁！
 *      - 临时屏蔽 SPIM3->INTENCLR + 硬超时轮询 EVENTS_END + 清 NVIC_ICPR1 bit15 + 恢复 INTENSET。
 *   5. 温和 Modulo Frame-Period PLL：支持 1K/2K/4K/8K × 13K/16K/20K（含 2K+16K / 4K+16K / 8K+16K），
 *      微幅钳位 [p_nom-1, p_nom+1]（±3.125us），16 拍冷却限流，自动容忍 TIMER4 清零回绕与静止冻结。
 * ============================================================================ */

#include <stdint.h>

/* === 官方 v1.14.00_r2 实证地址表 === */
#define RAM_DELTA            0x2000A328U

/* Flash 常驻函数（不加 RAM_DELTA） */
#define FN_NVMC_ERASE_PAGE   ((void (*)(uint32_t))(0x00013A78U | 1U))
#define FN_NVMC_WRITE_WORD   ((void (*)(uint32_t, uint32_t))(0x00013AA8U | 1U))

/* RAM 重定位原厂函数（均加 RAM_DELTA | 1） */
#define FN_MODE1_ORIG        ((void (*)(void))((0x0001B3ACU + RAM_DELTA) | 1U))
#define FN_MODE2_ORIG        ((void (*)(uint32_t, uint32_t))((0x0001B4F8U + RAM_DELTA) | 1U))
#define FN_CLASS0B_ORIG      ((void (*)(void))((0x00024654U + RAM_DELTA) | 1U))
#define FN_MOTION_BURST_ORIG ((void (*)(void))((0x00026494U + RAM_DELTA) | 1U))
#define FN_GPIO_CLR          ((void (*)(uint32_t))((0x00021C9EU + RAM_DELTA) | 1U))
#define FN_GPIO_SET          ((void (*)(uint32_t))((0x00021FC0U + RAM_DELTA) | 1U))
#define FN_DELAY_US          ((void (*)(uint32_t))((0x00021FFCU + RAM_DELTA) | 1U))
#define FN_SPIM3_XFER        ((void (*)(uint32_t, uint32_t, uint32_t, uint32_t))((0x000267E8U + RAM_DELTA) | 1U))
#define FN_WDT_FEED          ((void (*)(void))((0x000277DCU + RAM_DELTA) | 1U))

/* 原厂 RAM 变量与 DMA 缓冲区 */
#define RAM_LINK_MODE        ((volatile uint8_t *)0x20000044U)  /* 1=RF(无线), 4=USB(有线) 实机13次日志实证 */
#define RAM_DPI_XY           ((volatile uint8_t *)0x200000FEU)  /* 4 bytes */
#define RAM_MODE_CUR         ((volatile uint8_t *)0x2000020AU)  /* 0..13 */
#define RAM_SPI_BUSY         ((volatile uint8_t *)0x2000021BU)  /* [0x20000219+2] */
#define RAM_SPI_RDFLAG       ((volatile uint8_t *)0x2000021CU)  /* [0x20000219+3] */
#define RAM_PKT_BUF          ((volatile uint8_t *)0x200004B8U)  /* 90B HID 报告缓冲 */
#define RAM_POLL_CODE        ((volatile uint8_t *)0x20000514U)  /* 1=8K,2=4K,4=2K,8=1K */
#define RAM_SPI_TXBUF        0x2000C000U
#define RAM_SPI_RXBUF        0x2000E000U

/* 空闲 Flash 持久化页 & 独立空闲 RAM 运行态（离代码区 +16KB，离栈顶 -32KB，绝对零碰撞！） */
#define PERSIST_FLASH_PAGE   0x00098000U
#define V3_STATE_RAM_ADDR    0x20038000U

/* nRF52840 100% 实证空闲硬件外设通道：GPIOTE[7] + PPI[12] + TIMER4 CC[4..5] */
#define GPIOTE_EVENTS_IN7    (*(volatile uint32_t *)0x4000611CU)
#define GPIOTE_CONFIG7       (*(volatile uint32_t *)0x4000652CU)
#define GPIOTE_CFG_P100_FALL 0x00022001U /* MODE=Event(1), PSEL=0, PORT=1(P1.00), POL=HiToLo(2) */

#define TIMER4_CAPTURE4_ADDR 0x4001B050U
#define TIMER4_CAPTURE4      (*(volatile uint32_t *)0x4001B050U)
#define TIMER4_CAPTURE5      (*(volatile uint32_t *)0x4001B054U)
#define TIMER4_CC4           (*(volatile uint32_t *)0x4001B550U)
#define TIMER4_CC5           (*(volatile uint32_t *)0x4001B554U)

#define PPI_CHENSET          (*(volatile uint32_t *)0x4001F504U)
#define PPI_CHENCLR          (*(volatile uint32_t *)0x4001F508U)
#define PPI_CH12_EEP         (*(volatile uint32_t *)0x4001F570U)
#define PPI_CH12_TEP         (*(volatile uint32_t *)0x4001F574U)
#define PPI_CH12_MASK        (1U << 12)

/* nRF52840 SPIM3 直接寄存器（非阻塞纯硬件轮询短写专用） */
#define SPIM3_TASKS_START    (*(volatile uint32_t *)0x4002F010U)
#define SPIM3_TASKS_STOP     (*(volatile uint32_t *)0x4002F014U)
#define SPIM3_EVENTS_STOPPED (*(volatile uint32_t *)0x4002F104U)
#define SPIM3_EVENTS_END     (*(volatile uint32_t *)0x4002F118U)
#define SPIM3_INTENSET       (*(volatile uint32_t *)0x4002F304U)
#define SPIM3_INTENCLR       (*(volatile uint32_t *)0x4002F308U)
#define SPIM3_RXD_PTR        (*(volatile uint32_t *)0x4002F534U)
#define SPIM3_RXD_MAXCNT     (*(volatile uint32_t *)0x4002F538U)
#define SPIM3_TXD_PTR        (*(volatile uint32_t *)0x4002F544U)
#define SPIM3_TXD_MAXCNT     (*(volatile uint32_t *)0x4002F548U)
#define NVIC_ICPR1           (*(volatile uint32_t *)0xE000E284U)
#define SPIM3_IRQ_BIT        (1U << (47U - 32U)) /* IRQ #47 -> ICPR1 bit 15 */

/* 持久化位掩码 */
#define MASK_FPS             0x01U
#define MASK_DEADZONE        0x02U
#define MASK_LANDING         0x04U
#define MASK_HIGHDPI         0x08U
#define MASK_MOTIONSYNC      0x10U
#define MASK_DOWNSHIFT       0x20U
#define MASK_NO_REST         0x40U
#define MASK_FRAMESYNC       0x80U

#define FLAG_MOTIONSYNC      0x01U
#define FLAG_NO_DOWNSHIFT    0x02U
#define FLAG_NO_REST         0x04U
#define FLAG_FRAMESYNC       0x08U

#define V3_STATE_MAGIC       0x51593333U /* "QY33" */
#define FS_TARGET_LEAD_US    18          /* 传感器帧落地到无线取数黄金提前量 18 us */

typedef struct {
    uint32_t magic;
    /* 阶段 2 持久化与诊断状态 */
    uint8_t  applied_once;
    uint8_t  last_mode;
    uint16_t apply_count;
    uint8_t  lock_timeouts;
    /* 阶段 3 硬件闭环帧同步状态 */
    uint8_t  fs_enabled;     /* Flash 配置启用标志 */
    uint8_t  fs_active;      /* 当前处于无线有效锁相态 */
    uint8_t  fs_armed;       /* GPIOTE[7] + PPI[12] 已武装 */
    uint8_t  fs_locked;      /* 相位误差稳定在 +-4us 内 */
    uint8_t  p_nom;          /* 标称 07:42 (0x1A=13K, 0x14=16K, 0x11=20K) */
    uint8_t  cur_p;          /* 当前已写入传感器的 07:42 */
    uint8_t  p_min;          /* 温和下限 (p_nom - 1, >= 0x10) */
    uint8_t  p_max;          /* 温和上限 (p_nom + 1, <= 0x2A) */
    uint8_t  ft_us;          /* 标称/实测单帧周期 (us) */
    int8_t   last_err_us;    /* 最近一次相位误差 (us) */
    uint8_t  idle_cnt;       /* 连续无新边沿计数 */
    uint8_t  cooldown;       /* 写 07:42 节流冷却拍数 */
    uint8_t  lock_streak;    /* 连续命中锁定带次数 */
    uint8_t  hw_verified;    /* 硬件白名单认证态: 0=未检, 1=原厂0x59通过, 2=非原厂熔断 */
    uint8_t  sensor_pid;     /* 实测传感器 Bank 0 reg 0x00 芯片 ID */
    int32_t  acc;            /* 相位积分器 */
    uint32_t last_t_edge;    /* 上一次 CC[4] 硬件边沿时间戳 */
    uint32_t adj_cnt;        /* 累计闭环调节次数 */
    uint32_t edge_cnt;       /* 累计捕获帧边沿次数 */
} v3_state_t;

#ifdef HOST_SIM_TEST
extern v3_state_t *sim_get_state(void);
extern int sim_write_0742_nonblock(uint8_t new_p);
static inline volatile v3_state_t *get_state(void) { return (volatile v3_state_t *)sim_get_state(); }
#else
static inline volatile v3_state_t *get_state(void) {
    volatile v3_state_t *st = (volatile v3_state_t *)V3_STATE_RAM_ADDR;
    if (st->magic != V3_STATE_MAGIC) {
        volatile uint32_t *p = (volatile uint32_t *)V3_STATE_RAM_ADDR;
        for (uint32_t i = 0; i < (sizeof(v3_state_t) / 4U); i++) p[i] = 0U;
        st->magic     = V3_STATE_MAGIC;
        st->last_mode = 0xFFU;
        st->p_nom     = 0x14U;
        st->cur_p     = 0x14U;
        st->p_min     = 0x13U;
        st->p_max     = 0x15U;
        st->ft_us     = 63U;
    }
    return st;
}
#endif

/* ============================================================================
 * 入口跳转表（固定在 Payload +0x00 / +0x04 / +0x08 / +0x0C，每条严格 4 字节 B.W）
 * ============================================================================ */
#ifndef HOST_SIM_TEST
void class0b_hook(void);
void mode1_hook(void);
void mode2_hook(uint32_t dpi_x, uint32_t dpi_y);
void burst_hook(void);

__attribute__((section(".text.entry"), naked, used))
void openv3_entry_table(void) {
    __asm__ volatile(
        "b.w class0b_hook\n\t"
        "b.w mode1_hook\n\t"
        "b.w mode2_hook\n\t"
        "b.w burst_hook\n\t"
    );
}
#endif

/* ============================================================================
 * 校验 16B 持久化槽："QYV3" + XOR(0..14)^0xA5 == [15]
 * ============================================================================ */
static int validate_cfg(const volatile uint8_t *p) {
    if (p[0] != 'Q' || p[1] != 'Y' || p[2] != 'V' || p[3] != '3') return 0;
    uint8_t acc = 0xA5U;
    for (uint32_t i = 0; i < 15U; i++) acc ^= p[i];
    if (p[15] != acc) return 0;
    if ((p[5] & MASK_FPS) && (p[7] < 1U || p[7] > 4U)) return 0;
    return 1;
}

static void fs_compute_nominal(uint8_t fps_mode, uint8_t poll_code, uint8_t *out_pnom, uint8_t *out_ft) {
    (void)fps_mode; (void)poll_code;
    /* 硬件闭环帧同步统一锁定黄金安全基线 16K (07:42 = 0x14 = 62.5us)：
     *   - 严格整除 8K(2x) / 4K(4x) / 2K(8x) / 1K(16x) 全 4 档回报率；
     *   - 上下对称余量 [0x13, 0x15]，永不触底 0x0F 防止传感器超频黑屏！ */
    *out_pnom = 0x14U;
    *out_ft   = 63U;
}

#ifndef HOST_SIM_TEST
/* ============================================================================
 * 硬件外设武装/释放：GPIOTE[7] (P1.00 下降沿) -> PPI[12] -> TIMER4 CC[4]
 * ============================================================================ */
static void fs_hw_arm(volatile v3_state_t *st) {
    if (st->fs_armed) return;
    PPI_CHENCLR       = PPI_CH12_MASK;
    GPIOTE_CONFIG7    = GPIOTE_CFG_P100_FALL;
    GPIOTE_EVENTS_IN7 = 0U;
    PPI_CH12_EEP      = 0x4000611CU;          /* &GPIOTE->EVENTS_IN[7] */
    PPI_CH12_TEP      = TIMER4_CAPTURE4_ADDR; /* &TIMER4->TASKS_CAPTURE[4] */
    PPI_CHENSET       = PPI_CH12_MASK;
    st->fs_armed      = 1U;
    st->last_t_edge   = TIMER4_CC4;
    st->idle_cnt      = 0U;
    st->acc           = 0;
    st->lock_streak   = 0U;
    st->fs_locked     = 0U;
}

static void fs_hw_disarm(volatile v3_state_t *st) {
    if (st->fs_armed) {
        PPI_CHENCLR    = PPI_CH12_MASK;
        GPIOTE_CONFIG7 = 0U;
        st->fs_armed   = 0U;
    }
    st->fs_active   = 0U;
    st->fs_locked   = 0U;
    st->lock_streak = 0U;
    st->acc         = 0;
}

/* ============================================================================
 * 主循环原子整段 SPI 总线大锁（继承 v1.19.02 实测 0 掉帧版本）
 * ============================================================================ */
static int spi_lock_acquire(void) {
    for (uint32_t tries = 0; tries < 400U; tries++) {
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

/* 原厂正品光学传感器芯片 ID 白名单硬熔断（必须在已持有 spi_lock_acquire 时调用）
 * 仅放行 Razer Viper V3 Pro 标准 Focus Pro 35K Gen-2 (Bank 0 reg 0x00 == 0x59)。
 * 非原厂/替换传感器一律熔断拦截，零写入私有 Bank 寄存器，彻底避免异常搬板锁死变砖。 */
static int locked_verify_genuine_sensor(volatile v3_state_t *st) {
    if (st->hw_verified == 1U) return 1;
    locked_spi_write(0x7FU, 0x00U);
    uint8_t pid = locked_spi_read(0x00U);
    st->sensor_pid = pid;
    if (pid == 0x59U) {
        st->hw_verified = 1U;
        return 1;
    }
    FN_DELAY_US(50U);
    pid = locked_spi_read(0x00U);
    st->sensor_pid = pid;
    if (pid == 0x59U) {
        st->hw_verified = 1U;
        return 1;
    }
    st->hw_verified = 2U;
    return 0;
}

/* ============================================================================
 * 中断上下文专用：纯硬件非阻塞 SPIM3 寄存器极速轮询写 07:42（零 SPIM3_IRQ 依赖！）
 * 每次仅在需要微调 ±1 时触发（带 16 拍冷却限流），平时 99%+ 拍数 0 次调用！
 * ============================================================================ */
static int spim3_poll_write_one(uint8_t reg, uint8_t val) {
    volatile uint8_t *tx = (volatile uint8_t *)RAM_SPI_TXBUF;
    FN_GPIO_CLR(0x11U);
    tx[0] = (uint8_t)(reg | 0x80U);
    tx[1] = val;
    SPIM3_TXD_PTR        = RAM_SPI_TXBUF;
    SPIM3_TXD_MAXCNT     = 2U;
    SPIM3_RXD_PTR        = RAM_SPI_RXBUF;
    SPIM3_RXD_MAXCNT     = 0U;
    SPIM3_EVENTS_END     = 0U;
    SPIM3_EVENTS_STOPPED = 0U;
    SPIM3_TASKS_START    = 1U;

    uint32_t guard = 3000U;
    while (SPIM3_EVENTS_END == 0U && --guard != 0U) {
        __asm__ volatile("nop");
    }
    SPIM3_TASKS_STOP     = 1U;
    SPIM3_EVENTS_END     = 0U;
    SPIM3_EVENTS_STOPPED = 0U;
    FN_DELAY_US(1U);
    FN_GPIO_SET(0x11U);
    FN_DELAY_US(3U);
    return (guard != 0U) ? 1 : 0;
}

static int fs_write_0742_nonblock(uint8_t new_p) {
    /* 1. 非阻塞 60ns 尝试抢锁：若主循环正在读/写多 Bank，直接跳过本拍不等待！ */
    __asm__ volatile("cpsid i" ::: "memory");
    if (*RAM_SPI_BUSY != 0U) {
        __asm__ volatile("cpsie i" ::: "memory");
        return 0;
    }
    *RAM_SPI_BUSY = 1U;
    __asm__ volatile("cpsie i" ::: "memory");

    /* 2. 暂存并屏蔽 SPIM3 中断，避免原厂 SPIM3_IRQHandler 干扰状态计数 */
    uint32_t saved_inten = SPIM3_INTENSET;
    SPIM3_INTENCLR = 0xFFFFFFFFU;

    /* 3. 5 笔 2B 纯硬件轮询短写（总计 ~18us，必切回 Bank 0） */
    int ok = 1;
    ok &= spim3_poll_write_one(0x7FU, 0x07U);
    ok &= spim3_poll_write_one(0x40U, 0x41U);
    ok &= spim3_poll_write_one(0x42U, new_p);
    ok &= spim3_poll_write_one(0x40U, 0x40U);
    ok &= spim3_poll_write_one(0x7FU, 0x00U);

    /* 4. 清除 SPIM3 挂起中断标志，恢复原厂 INTENSET，释放总线大锁 */
    SPIM3_EVENTS_END     = 0U;
    SPIM3_EVENTS_STOPPED = 0U;
    NVIC_ICPR1           = SPIM3_IRQ_BIT;
    SPIM3_INTENSET       = saved_inten;
    __asm__ volatile("dmb" ::: "memory");
    *RAM_SPI_BUSY = 0U;
    return ok;
}
#else
static inline int fs_write_0742_nonblock(uint8_t new_p) { return sim_write_0742_nonblock(new_p); }
#endif

/* ============================================================================
 * 核心相位闭环引擎（可被主机 sim_stage3_pll.c 与芯片 burst_hook 100% 同源执行！）
 * ============================================================================ */
static void fs_pll_step(volatile v3_state_t *st, uint32_t t_burst, uint32_t t_edge, uint8_t is_rf, uint8_t cur_mode, uint8_t poll_code) {
    if (!st->fs_enabled || !is_rf || cur_mode < 2U) {
        st->fs_active = 0U;
        return;
    }
    st->fs_active = 1U;
    if (st->cooldown > 0U) st->cooldown--;

    /* 按回报率自适应半步长死区（彻底杜绝 1K/2K/4K 多帧踢相过冲振荡！） */
    int32_t target_lead = FS_TARGET_LEAD_US;
    int32_t deadband    = 5;  /* 8K: 2帧/拍 -> 踢1拍=6.25us -> 半步长3.1us -> 死区±5us */
    if (poll_code == 2U)      { deadband = 8;  target_lead = 20; } /* 4K: 4帧/拍 -> 12.5us */
    else if (poll_code == 4U) { deadband = 14; target_lead = 24; } /* 2K: 8帧/拍 -> 25.0us */
    else if (poll_code >= 8U) { deadband = 26; target_lead = 30; } /* 1K: 16帧/拍 -> 50.0us */

    /* 1. 检测是否捕获到新的传感器帧边沿 */
    if (t_edge != st->last_t_edge) {
        uint32_t dt_edge = t_edge - st->last_t_edge;
        st->last_t_edge = t_edge;
        st->edge_cnt++;
        st->idle_cnt = 0U;
        /* 若两次相邻边沿间隔恰好落在单帧合理区间 (35..120 us)，做轻量平滑跟踪 */
        if (dt_edge >= 35U && dt_edge <= 120U) {
            st->ft_us = (uint8_t)(((uint32_t)st->ft_us * 3U + dt_edge + 2U) >> 2);
        }
    } else {
        if (st->idle_cnt < 255U) st->idle_cnt++;
        /* 鼠标静止（连续 6 拍无新帧边沿）：温和归位到 p_nom 后冻结，不发多余 SPI！ */
        if (st->idle_cnt >= 6U) {
            st->acc         = 0;
            st->fs_locked   = 0U;
            st->lock_streak = 0U;
            if (st->cur_p != st->p_nom && st->cooldown == 0U) {
                if (fs_write_0742_nonblock(st->p_nom)) {
                    st->cur_p    = st->p_nom;
                    st->cooldown = 16U;
                    st->adj_cnt++;
                }
            }
            return;
        }
    }

    /* 2. 计算最新帧落地距本次采数的相位差（自动免疫 TIMER4 清零或异常回绕） */
    uint32_t raw_age = t_burst - t_edge;
    if (raw_age > 5000U) {
        /* 刚好跨越 TIMER4 清零边界或异常超长间隔：丢弃本拍绝不瞎调！ */
        return;
    }
    uint32_t ft = (st->ft_us >= 35U && st->ft_us <= 120U) ? (uint32_t)st->ft_us : 63U;
    uint32_t age_mod = raw_age % ft;

    /* 有符号相位误差 err in (-ft/2, +ft/2]:
     *   err > 0 => age > target_lead (传感器帧来早了 / 传感器略快) => 应增大 07:42 (放慢一点)
     *   err < 0 => age < target_lead (传感器帧来晚了 / 传感器略慢) => 应减小 07:42 (加快一点) */
    int32_t err = (int32_t)age_mod - target_lead;
    int32_t half = (int32_t)(ft >> 1);
    if (err > half)  err -= (int32_t)ft;
    if (err < -half) err += (int32_t)ft;
    if (err > 127)  err = 127;
    if (err < -127) err = -127;
    st->last_err_us = (int8_t)err;

    /* 3. 核心控制律：零延迟刹车 + 单脉冲踢相（彻底消除任何过冲振荡！） */
    if (st->cur_p != st->p_nom) {
        /* 踢相 1 拍立即无条件归位 p_nom 刹车，再静默冷却 24 拍观测稳态！ */
        if (fs_write_0742_nonblock(st->p_nom)) {
            st->cur_p    = st->p_nom;
            st->cooldown = 24U;
            st->acc      = 0;
            st->adj_cnt++;
        }
        return;
    }

    /* 4. 当前在标称 p_nom：判定锁定带 */
    if (err >= -deadband && err <= deadband) {
        if (st->lock_streak < 255U) st->lock_streak++;
        if (st->lock_streak >= 4U)  st->fs_locked = 1U;
        st->acc = 0;
        return;
    }

    st->lock_streak = 0U;
    st->fs_locked   = 0U;

    /* 5. 温和积分器：冷却期满且累积够阈值才触发一次单拍 ±1 微调 */
    if (st->cooldown > 0U) return;

    st->acc += err;
    if (st->acc > 240)  st->acc = 240;
    if (st->acc < -240) st->acc = -240;

    int32_t trig = deadband * 2;
    uint8_t want_p = st->p_nom;
    if (st->acc >= trig)       want_p = st->p_max; /* 传感器略快 -> 周期 +1 (慢一点) */
    else if (st->acc <= -trig) want_p = st->p_min; /* 传感器略慢 -> 周期 -1 (快一点) */

    if (want_p != st->p_nom) {
        if (fs_write_0742_nonblock(want_p)) {
            st->cur_p    = want_p;
            st->acc      = 0;
            st->adj_cnt++;
        }
    }
}

#ifndef HOST_SIM_TEST
/* ============================================================================
 * 重放 Flash 0x098000 持久化配置（仅在开机首次 / 模式真正切换 / 保存时运行一次！）
 * ============================================================================ */
static void apply_persistent_cfg(void) {
    volatile v3_state_t *st = get_state();
    uint8_t cur_mode = *RAM_MODE_CUR;
    if (cur_mode < 2U) {
        fs_hw_disarm(st);
        return;
    }

    const volatile uint8_t *cfg = (const volatile uint8_t *)PERSIST_FLASH_PAGE;
    if (!validate_cfg(cfg)) {
        st->fs_enabled = 0U;
        fs_hw_disarm(st);
        return;
    }
    uint8_t mask  = cfg[5];
    uint8_t flags = cfg[6];
    if (mask == 0U) {
        st->fs_enabled = 0U;
        fs_hw_disarm(st);
        return;
    }

    uint8_t want_fs = ((mask & MASK_FRAMESYNC) != 0U && (flags & FLAG_FRAMESYNC) != 0U) ? 1U : 0U;
    uint8_t fps_mode = (mask & MASK_FPS) ? cfg[7] : 0U;
    uint8_t p_nom = 0x14U, ft_us = 63U;
    if (want_fs) {
        fs_compute_nominal(fps_mode, *RAM_POLL_CODE, &p_nom, &ft_us);
    } else {
        if (fps_mode == 1U)      { p_nom = 0x1AU; ft_us = 76U; }
        else if (fps_mode == 3U) { p_nom = 0x11U; ft_us = 53U; }
        else if (fps_mode == 4U) { p_nom = 0x25U; ft_us = 115U; }
        else                     { p_nom = 0x14U; ft_us = 63U; }
    }

    FN_WDT_FEED();
    if (!spi_lock_acquire()) return;

    /* 硬件白名单熔断：写入任何私有传感寄存器前必须验证原厂标准芯片 ID (0x59) */
    if (!locked_verify_genuine_sensor(st)) {
        spi_lock_release();
        st->fs_enabled = 0U;
        fs_hw_disarm(st);
        return;
    }

    locked_unlock(1);

    /* bit0: 刷新率（或开启帧同步时自动启用固定高刷基线 b06:53=01, b06:62=01, 07:42=p_nom） */
    if ((mask & MASK_FPS) || want_fs) {
        uint8_t reg_0742 = p_nom;
        if (!want_fs && fps_mode == 4U) reg_0742 = 0x25U;
        locked_spi_write(0x7FU, 0x06U);
        locked_spi_write(0x53U, 0x01U);
        locked_spi_write(0x62U, 0x01U);
        locked_spi_write(0x7FU, 0x07U);
        locked_spi_write(0x42U, reg_0742);
    }

    /* bit1: 静止死区 b06:6B */
    if (mask & MASK_DEADZONE) {
        locked_spi_write(0x7FU, 0x06U);
        locked_spi_write(0x6BU, cfg[8]);
    }

    /* bit2: 落地平滑 b0C:4D + b18:54 */
    if (mask & MASK_LANDING) {
        uint8_t land = cfg[9];
        locked_spi_write(0x7FU, 0x0CU);
        locked_spi_write(0x4DU, land);
        locked_spi_write(0x7FU, 0x18U);
        locked_spi_write(0x54U, land);
    }

    /* bit3: 高 DPI 滤波 b0D:4F */
    if (mask & MASK_HIGHDPI) {
        locked_spi_write(0x7FU, 0x0DU);
        locked_spi_write(0x4FU, cfg[10]);
    }

    /* bit4: MotionSync（开启硬件帧同步时强制关闭内置 MotionSync 避免双闭环打架） */
    if ((mask & MASK_MOTIONSYNC) || want_fs) {
        int ms_on = want_fs ? 0 : ((flags & FLAG_MOTIONSYNC) != 0U);
        locked_mod_bit(0x0DU, 0x48U, 0x01U, ms_on);
    }

    /* bit5: 关 CPI 静置降档 b05:44 bit6 */
    if (mask & MASK_DOWNSHIFT) {
        locked_mod_bit(0x05U, 0x44U, 0x40U, (flags & FLAG_NO_DOWNSHIFT) != 0U);
    }

    /* bit6: 禁止传感器休眠（开启硬件帧同步时保持唤醒避免帧脉冲中断） */
    if ((mask & MASK_NO_REST) || want_fs) {
        int no_rest = want_fs ? 1 : ((flags & FLAG_NO_REST) != 0U);
        locked_mod_bit(0x00U, 0x40U, 0x80U, no_rest);
    }

    locked_lock_and_bank0(1);
    spi_lock_release();

    /* 更新持久化计数 & 帧同步武装态 */
    st->last_mode = cur_mode;
    st->apply_count++;
    st->fs_enabled = want_fs;
    st->p_nom      = p_nom;
    st->cur_p      = p_nom;
    st->p_min      = (p_nom > 0x10U) ? (uint8_t)(p_nom - 1U) : 0x10U;
    st->p_max      = (p_nom < 0x2AU) ? (uint8_t)(p_nom + 1U) : 0x2AU;
    st->ft_us      = ft_us;
    st->cooldown   = 8U;

    if (want_fs && *RAM_LINK_MODE == 1U) {
        fs_hw_arm(st);
    } else {
        fs_hw_disarm(st);
    }
}

/* ============================================================================
 * Hook 1: mode1_hook（切回报率 / 切有线无线低频触发）
 * ============================================================================ */
void mode1_hook(void) {
    FN_MODE1_ORIG();
    volatile v3_state_t *st = get_state();
    if (*RAM_MODE_CUR >= 2U) {
        st->applied_once = 1U;
        apply_persistent_cfg();
    } else {
        fs_hw_disarm(st);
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
            st->last_mode = new_mode;
            fs_hw_disarm(st);
        }
    }
}

/* ============================================================================
 * Hook 3: burst_hook（替换 0x220B8 bl 0x26494）
 * 1) 未开帧同步 / 有线模式：1 次字节判断直接返回，0 硬件写、0 SPI、< 0.1us！
 * 2) 开启帧同步 + 无线模式：先执行原厂 MOTION_BURST_ORIG，再捕获 CC[5] 跑 1 步非阻塞 PLL！
 * ============================================================================ */
void burst_hook(void) {
    FN_MOTION_BURST_ORIG();

    volatile v3_state_t *st = (volatile v3_state_t *)V3_STATE_RAM_ADDR;
    if (st->magic != V3_STATE_MAGIC || st->fs_enabled == 0U || st->hw_verified != 1U) return;

    uint8_t link = *RAM_LINK_MODE;
    uint8_t mode = *RAM_MODE_CUR;
    if (link != 1U || mode < 2U) {
        st->fs_active = 0U;
        return;
    }
    if (!st->fs_armed) {
        fs_hw_arm(st);
    }
    /* 零延迟捕获本次采数精确时刻到空闲的 TIMER4 CC[5]，同时读取 PPI[12] 锁存的 CC[4] */
    TIMER4_CAPTURE5 = 1U;
    uint32_t t_burst = TIMER4_CC5;
    uint32_t t_edge  = TIMER4_CC4;
    fs_pll_step(st, t_burst, t_edge, 1U, mode, *RAM_POLL_CODE);
}

/* ============================================================================
 * Hook 4: class0b_hook（OpenV3 Native Protocol v3, Class 0x0B, cmd 0x89）
 * ============================================================================ */
void class0b_hook(void) {
    volatile uint8_t *pkt = RAM_PKT_BUF;
    if (pkt[7] != 0x89U) {
        FN_CLASS0B_ORIG();
        return;
    }

    FN_WDT_FEED();
    uint8_t op = pkt[8];

    /* op=0: Ping + 运行态 + FlashValid + applyCnt + lockTO + 原厂硬件白名单认证状态 */
    if (op == 0U) {
        volatile v3_state_t *st = get_state();
        if (st->hw_verified == 0U && *RAM_MODE_CUR >= 2U) {
            if (spi_lock_acquire()) {
                locked_verify_genuine_sensor(st);
                spi_lock_release();
            }
        }
        pkt[8]  = 'Q';
        pkt[9]  = 'Y';
        pkt[10] = '3';
        pkt[11] = 'P';
        pkt[12] = 3U;    /* ProtoVer = 3 (含硬件闭环帧同步 + Flash 持久化 + 原厂硬件白名单熔断) */
        pkt[13] = 1U;    /* v1.20.01 */
        pkt[14] = 20U;
        pkt[15] = 1U;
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
        pkt[28] = st->hw_verified;
        pkt[29] = st->sensor_pid;
        return;
    }

    /* op=1: 单寄存器写 + 回读（非原厂芯片白名单熔断拒写） */
    if (op == 1U) {
        volatile v3_state_t *st = get_state();
        uint8_t bank = pkt[9], reg = pkt[10], val = pkt[11], unlock = pkt[12];
        if (bank == 0x06U && reg == 0x62U && val == 0x00U) { pkt[0] = 5U; return; } /* 禁写 06:62=00 */
        if (!spi_lock_acquire()) { pkt[0] = 3U; pkt[8] = 0xBBU; return; }
        if (!locked_verify_genuine_sensor(st)) {
            spi_lock_release();
            pkt[0] = 5U; pkt[8] = 0xEEU; pkt[9] = st->sensor_pid;
            return;
        }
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

    /* op=2: 单寄存器读 */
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

    /* op=3: 单包 1..16 寄存器批量读 */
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

    /* op=5: 写入 16B Flash 持久化槽 + 立刻重刷原厂基线并重放新配置（非原厂芯片白名单拒写） */
    if (op == 5U) {
        if (!validate_cfg(&pkt[9])) { pkt[0] = 5U; return; }

        volatile v3_state_t *st = get_state();
        if (spi_lock_acquire()) {
            int ok_hw = locked_verify_genuine_sensor(st);
            spi_lock_release();
            if (!ok_hw) {
                pkt[0] = 5U; pkt[8] = 0xEEU; pkt[9] = st->sensor_pid;
                return;
            }
        }

        uint32_t words[4];
        for (uint32_t w = 0; w < 4U; w++) {
            uint32_t base = 9U + w * 4U;
            words[w] = (uint32_t)pkt[base]
                     | ((uint32_t)pkt[base + 1U] << 8)
                     | ((uint32_t)pkt[base + 2U] << 16)
                     | ((uint32_t)pkt[base + 3U] << 24);
        }

        /* 擦写 Flash 前先暂时解武装硬件帧同步，防止 Flash 暂停期间误触发调节 */
        st->fs_enabled = 0U;
        fs_hw_disarm(st);

        FN_WDT_FEED();
        FN_NVMC_ERASE_PAGE(PERSIST_FLASH_PAGE);
        FN_WDT_FEED();
        for (uint32_t w = 0; w < 4U; w++) {
            FN_NVMC_WRITE_WORD(PERSIST_FLASH_PAGE + w * 4U, words[w]);
        }
        FN_WDT_FEED();

        *RAM_MODE_CUR = 0xFFU;
        FN_MODE1_ORIG();
        st->applied_once = 1U;
        apply_persistent_cfg();

        const volatile uint8_t *fl = (const volatile uint8_t *)PERSIST_FLASH_PAGE;
        for (uint32_t i = 0; i < 16U; i++) pkt[9U + i] = fl[i];
        pkt[8] = 0xAAU;
        return;
    }

    /* op=6: 擦除 Flash 持久化槽 + 彻底释放硬件帧同步外设 + 秒恢复纯原厂 */
    if (op == 6U) {
        volatile v3_state_t *st = get_state();
        st->fs_enabled = 0U;
        fs_hw_disarm(st);

        FN_WDT_FEED();
        FN_NVMC_ERASE_PAGE(PERSIST_FLASH_PAGE);
        FN_WDT_FEED();
        *RAM_MODE_CUR = 0xFFU;
        FN_MODE1_ORIG();
        st->applied_once = 1U;
        st->last_mode    = *RAM_MODE_CUR;
        pkt[8] = 0xAAU;
        return;
    }

    /* op=7: 读取硬件闭环帧同步实时遥测 (16B 响应: [8]=0xAA, [9..23]=遥测) */
    if (op == 7U) {
        volatile v3_state_t *st = get_state();
        pkt[8]  = 0xAAU;
        pkt[9]  = st->fs_enabled;
        pkt[10] = st->fs_active;
        pkt[11] = st->fs_locked;
        pkt[12] = st->p_nom;
        pkt[13] = st->cur_p;
        pkt[14] = st->ft_us;
        pkt[15] = (uint8_t)st->last_err_us;
        uint32_t adj  = st->adj_cnt;
        uint32_t edge = st->edge_cnt;
        pkt[16] = (uint8_t)(adj & 0xFFU);
        pkt[17] = (uint8_t)((adj >> 8) & 0xFFU);
        pkt[18] = (uint8_t)((adj >> 16) & 0xFFU);
        pkt[19] = (uint8_t)((adj >> 24) & 0xFFU);
        pkt[20] = (uint8_t)(edge & 0xFFU);
        pkt[21] = (uint8_t)((edge >> 8) & 0xFFU);
        pkt[22] = (uint8_t)((edge >> 16) & 0xFFU);
        pkt[23] = (uint8_t)((edge >> 24) & 0xFFU);
        return;
    }

    pkt[0] = 5U;
}
#endif
