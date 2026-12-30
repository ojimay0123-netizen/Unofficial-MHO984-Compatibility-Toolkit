/* SPDX-License-Identifier: GPL-3.0-or-later
 * Standalone U3Pro16 acquisition bridge, linked with DreamSourceLab libsigrok4DSL.
 * No vendor firmware is distributed with the Toolkit.
 */
#include <libsigrok.h>
#include <glib.h>
#include <glib/gstdio.h>
#include <stdio.h>
#include <stdlib.h>
#include <stdint.h>
#include <inttypes.h>
#include <string.h>
#include <signal.h>
#include <math.h>
#include <wchar.h>

static FILE *raw_file;
static uint64_t raw_bytes;
static volatile gint failed, ended, got_end;
static volatile sig_atomic_t interrupted;

static void on_signal(int sig) { (void)sig; interrupted = 1; }
static void on_event(int event) {
    if (event == DS_EV_COLLECT_TASK_END) g_atomic_int_set(&ended, 1);
    if (event == DS_EV_COLLECT_TASK_END_BY_ERROR || event == DS_EV_COLLECT_TASK_END_BY_DETACHED) {
        g_atomic_int_set(&failed, 1);
        g_atomic_int_set(&ended, 1);
    }
}
static void on_data(const struct sr_dev_inst *device, const struct sr_datafeed_packet *packet) {
    (void)device;
    if (packet->status != SR_PKT_OK || packet->type == SR_DF_OVERFLOW) {
        g_atomic_int_set(&failed, 1);
        return;
    }
    if (packet->type == SR_DF_END) g_atomic_int_set(&got_end, 1);
    if (packet->type == SR_DF_LOGIC) {
        const struct sr_datafeed_logic *logic = packet->payload;
        /* 64 samples/channel, interleaved channel words; all 16 enabled. */
        if (!logic || logic->format != LA_CROSS_DATA || logic->data_error || !logic->data ||
            logic->length > SIZE_MAX || raw_bytes + logic->length > UINT64_C(40000000)) {
            g_atomic_int_set(&failed, 1);
            return;
        }
        if (fwrite(logic->data, 1, (size_t)logic->length, raw_file) != logic->length)
            g_atomic_int_set(&failed, 1);
        raw_bytes += logic->length;
    }
}
static int set_config(int key, GVariant *value) {
    value = g_variant_ref_sink(value);
    int status = ds_set_actived_device_config(NULL, NULL, key, value);
    g_variant_unref(value);
    if (status != SR_OK) fprintf(stderr, "config %d failed: %d\n", key, status);
    return status;
}
static uint64_t get_u64(int key) {
    GVariant *value = NULL;
    if (ds_get_actived_device_config(NULL, NULL, key, &value) != SR_OK || !value) return 0;
    uint64_t result = g_variant_get_uint64(value);
    g_variant_unref(value);
    return result;
}
static uint64_t parse_integer(const char *text) {
    char *end = NULL;
    if (*text < '0' || *text > '9') return 0;
    uint64_t result = strtoull(text, &end, 10);
    return end && !*end ? result : 0;
}
static int run(int argc, char **argv) {
    if (argc == 2 && !strcmp(argv[1], "--version")) {
        puts("dslogic_capture experimental 1; DSView 2e9e2c8e726df4ef5687d39b83d4f797cc44b574");
        return 0;
    }
    if (argc != 8) {
        fprintf(stderr, "usage: dslogic_capture RESOURCE_DIR RAW_FILE RATE SAMPLES THRESHOLD TIMEOUT STOP_FILE\n");
        return 2;
    }
    uint64_t rate = parse_integer(argv[3]), samples = parse_integer(argv[4]);
    char *number_end = NULL;
    double threshold = g_ascii_strtod(argv[5], &number_end);
    int timeout = (int)parse_integer(argv[6]);
    if (!rate || rate > 100000000 || samples < 64 || samples > 16000000 || samples % 64 ||
        !isfinite(threshold) || !number_end || *number_end || threshold < 0 || threshold > 5 ||
        timeout < 1 || timeout > 3600 || strlen(argv[1]) > 450 || strlen(argv[2]) > 450) return 2;
    int result = 1, initialized = 0;
    struct ds_device_base_info *devices = NULL;
    ds_device_handle selected = 0;
    int count = 0, matches = 0;
    char meta_path[512];
    snprintf(meta_path, sizeof(meta_path), "%s", argv[2]);
    char *dot = strrchr(meta_path, '.');
    if (!dot) return 2;
    strcpy(dot, ".json");
    /* Caller supplies a fresh private temporary directory. */
    if (g_file_test(argv[2], G_FILE_TEST_EXISTS) || g_file_test(meta_path, G_FILE_TEST_EXISTS)) {
        fprintf(stderr, "Output already exists.\n");
        return 2;
    }
    signal(SIGINT, on_signal);
    signal(SIGTERM, on_signal);
    ds_set_firmware_resource_dir(argv[1]);
    ds_set_user_data_dir(".");
    if (ds_lib_init() != SR_OK) goto cleanup;
    initialized = 1;
    if (ds_get_device_list(&devices, &count) != SR_OK) goto cleanup;
    for (int i = 0; i < count; i++) {
        if (strstr(devices[i].name, "U3Pro16")) { selected = devices[i].handle; matches++; }
    }
    if (matches != 1) { fprintf(stderr, "Expected one U3Pro16; found %d. Close DSView and check USB.\n", matches); goto cleanup; }
    if (ds_active_device(selected) != SR_OK) goto cleanup;
    struct ds_device_full_info info;
    memset(&info, 0, sizeof(info));
    if (ds_get_actived_device_info(&info) != SR_OK || info.handle != selected ||
        !strstr(info.name, "U3Pro16")) { fprintf(stderr, "Active device mismatch.\n"); goto cleanup; }
    /* Buffer mode uses all 16 physical channels. Advanced triggers are intentionally absent. */
    int buffer_mode = ds_dsl_option_value_to_code(LOGIC, SR_CONF_OPERATION_MODE, "Buffer Mode");
    if (buffer_mode < 0 || set_config(SR_CONF_OPERATION_MODE, g_variant_new_int16(buffer_mode)) != SR_OK) goto cleanup;
    for (int i = 0; i < 16; i++) if (ds_enable_device_channel_index(i, TRUE) != SR_OK) goto cleanup;
    if (set_config(SR_CONF_SAMPLERATE, g_variant_new_uint64(rate)) != SR_OK ||
        set_config(SR_CONF_LIMIT_SAMPLES, g_variant_new_uint64(samples)) != SR_OK ||
        set_config(SR_CONF_VTH, g_variant_new_double(threshold)) != SR_OK ||
        set_config(SR_CONF_RLE_SUPPORT, g_variant_new_boolean(FALSE)) != SR_OK ||
        set_config(SR_CONF_CLOCK_TYPE, g_variant_new_boolean(FALSE)) != SR_OK) goto cleanup;
    if (get_u64(SR_CONF_SAMPLERATE) != rate || get_u64(SR_CONF_LIMIT_SAMPLES) != samples) {
        fprintf(stderr, "Capture settings readback mismatch.\n"); goto cleanup;
    }
    if (ds_trigger_reset() != SR_OK || ds_trigger_set_en(FALSE) != SR_OK) goto cleanup;
    raw_file = g_fopen(argv[2], "wb");
    if (!raw_file) goto cleanup;
    ds_set_event_callback(on_event);
    ds_set_datafeed_callback(on_data);
    if (ds_start_collect() != SR_OK) goto cleanup;
    gint64 deadline = g_get_monotonic_time() + (gint64)timeout * G_TIME_SPAN_SECOND;
    while (!g_atomic_int_get(&ended)) {
        if (interrupted || g_file_test(argv[7], G_FILE_TEST_EXISTS) ||
            g_get_monotonic_time() > deadline || g_atomic_int_get(&failed)) {
            fprintf(stderr, "Capture cancelled, timed out, or failed.\n");
            ds_stop_collect(); goto cleanup;
        }
        g_usleep(20000);
    }
    if (g_atomic_int_get(&failed) || !g_atomic_int_get(&got_end) ||
        raw_bytes % 128 || raw_bytes / 128 * 64 < samples ||
        raw_bytes / 128 * 64 >= samples + 64) {
        fprintf(stderr, "Capture incomplete/overflow/invalid packet alignment (%" PRIu64 " bytes).\n", raw_bytes);
        goto cleanup;
    }
    if (fclose(raw_file) != 0) { raw_file = NULL; goto cleanup; }
    raw_file = NULL;
    FILE *meta = g_fopen(meta_path, "wb");
    if (!meta) goto cleanup;
    int written = fprintf(meta, "{\"complete\":true,\"device\":\"DSLogic U3Pro16\","
        "\"samplerate_hz\":%" PRIu64 ",\"sample_count\":%" PRIu64 ","
        "\"threshold_v\":%.6f,\"channels\":[0,1,2,3,4,5,6,7,8,9,10,11,12,13,14,15]}\n",
        rate, samples, threshold);
    int closed = fclose(meta);
    if (written < 0 || closed != 0) goto cleanup;
    result = 0;
cleanup:
    if (initialized) {
        if (ds_is_collecting()) ds_stop_collect();
        ds_lib_exit();
    }
    g_free(devices);
    if (raw_file) fclose(raw_file);
    if (result) { g_remove(argv[2]); g_remove(meta_path); }
    return result;
}

#ifdef _WIN32
int wmain(int argc, wchar_t **wide_argv) {
    char **argv = g_new0(char *, argc + 1);
    for (int i = 0; i < argc; i++) {
        argv[i] = g_utf16_to_utf8((const gunichar2 *)wide_argv[i], -1, NULL, NULL, NULL);
        if (!argv[i]) { g_strfreev(argv); return 2; }
    }
    int result = run(argc, argv);
    g_strfreev(argv);
    return result;
}
#else
int main(int argc, char **argv) { return run(argc, argv); }
#endif
