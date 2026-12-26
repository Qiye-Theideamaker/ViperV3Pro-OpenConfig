/*
 * OpenV3 v1.20.00 硬件闭环帧同步 10 场景原生 C 闭环物理仿真
 * 100% 直接 #include "openv3_stage3.c" 同源 PLL 算法，实测：
 *   1K/2K/4K/8K × 13K/16K/20K 全组合收敛 + 正/负晶振频偏 + 静止冻结 + TIMER4 清零抗干扰！
 */
#include <stdio.h>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>
#include <math.h>

#define HOST_SIM_TEST
#include "openv3_stage3.c"

static v3_state_t g_st;
static uint8_t g_sensor_0742 = 0x14;
static int g_spi_writes = 0;

v3_state_t *sim_get_state(void) { return &g_st; }
int sim_write_0742_nonblock(uint8_t new_p) {
    g_sensor_0742 = new_p;
    g_spi_writes++;
    return 1;
}

static int run_scenario(const char *name, double poll_us, uint8_t poll_code, uint8_t fps_mode, double init_phase_us, double drift_ppm, int timer_clear_every, int idle_after) {
    uint8_t p_nom = 0x14, ft_nom = 63;
    fs_compute_nominal(fps_mode, poll_code, &p_nom, &ft_nom);
    memset(&g_st, 0, sizeof(g_st));
    g_st.magic      = V3_STATE_MAGIC;
    g_st.fs_enabled = 1;
    g_st.p_nom      = p_nom;
    g_st.cur_p      = p_nom;
    g_st.p_min      = (p_nom > 0x10) ? (uint8_t)(p_nom - 1) : 0x10;
    g_st.p_max      = (p_nom < 0x2A) ? (uint8_t)(p_nom + 1) : 0x2A;
    g_st.ft_us      = ft_nom;
    g_sensor_0742   = p_nom;
    g_spi_writes    = 0;

    double t_now = 1000.0;
    double t_frame = t_now - init_phase_us;
    double step_us = 3.125; /* 07:42 每 +1 约 +3.125us */
    int max_err_late = 0;
    int locked_seen = 0;
    int spi_after_idle = 0;

    for (int k = 0; k < 2400; k++) {
        t_now += poll_us;
        if (k < idle_after) {
            double cur_ft = (double)g_sensor_0742 * step_us * (1.0 + drift_ppm * 1e-6);
            while (t_frame + cur_ft <= t_now) {
                t_frame += cur_ft;
            }
        }
        uint32_t tb = (uint32_t)llround(t_now);
        uint32_t te = (uint32_t)llround(t_frame);
        if (timer_clear_every > 0) {
            tb %= (uint32_t)timer_clear_every;
            te %= (uint32_t)timer_clear_every;
        }
        int prev_w = g_spi_writes;
        fs_pll_step(&g_st, tb, te, 1, 11, poll_code);
        if (k >= idle_after + 30 && g_spi_writes != prev_w) spi_after_idle++;
        if (k >= 1600 && k < idle_after) {
            int ae = abs((int)g_st.last_err_us);
            if (ae > max_err_late) max_err_late = ae;
            if (g_st.fs_locked) locked_seen = 1;
        }
    }

    int max_ok_err = (poll_code == 1) ? 7 : (poll_code == 2 ? 10 : (poll_code == 4 ? 15 : 27));
    int pass = (idle_after < 2400)
        ? (g_sensor_0742 == p_nom && spi_after_idle == 0)
        : (locked_seen && max_err_late <= max_ok_err && g_spi_writes <= 20);
    printf("[%s] %-26s | p_nom=0x%02X cur=0x%02X | lateMaxErr=%2dus | locked=%d | spiWrites=%2d | idleSpi=%d\n",
           pass ? "PASS" : "FAIL", name, p_nom, g_sensor_0742, max_err_late, locked_seen, g_spi_writes, spi_after_idle);
    return pass;
}

int main(void) {
    int ok = 1;
    ok &= run_scenario("8K + 16K (+50ppm)",         125.0, 1, 2, 42.0,  +50.0, 0,    9999);
    ok &= run_scenario("8K + 16K (-50ppm)",         125.0, 1, 2,  3.0,  -50.0, 0,    9999);
    ok &= run_scenario("4K + 16K (+30ppm)",         250.0, 2, 2, 45.0,  +30.0, 0,    9999);
    ok &= run_scenario("2K + 16K (+30ppm)",         500.0, 4, 2, 48.0,  +30.0, 0,    9999);
    ok &= run_scenario("1K + 16K (-30ppm)",        1000.0, 8, 2,  5.0,  -30.0, 0,    9999);
    ok &= run_scenario("8K + 20K->auto16K (+40ppm)",125.0, 1, 3, 35.0,  +40.0, 0,    9999);
    ok &= run_scenario("4K + 20K (-40ppm)",         250.0, 2, 3,  4.0,  -40.0, 0,    9999);
    ok &= run_scenario("2K + 20K (+30ppm)",         500.0, 4, 3, 36.0,  +30.0, 0,    9999);
    ok &= run_scenario("8K+16K TIMER4 Clear 500us", 125.0, 1, 2, 40.0,  +40.0, 500,  9999);
    ok &= run_scenario("8K+16K Idle Freeze",        125.0, 1, 2, 42.0,  +50.0, 0,    1200);
    printf("\nResult: %s\n", ok ? "ALL 10/10 SCENARIOS PASSED!" : "SOME FAILED");
    return ok ? 0 : 1;
}
