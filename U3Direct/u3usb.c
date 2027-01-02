/* SPDX-License-Identifier: GPL-3.0-or-later
 * U3 Direct 0.2.2 - one device, one buffer, one foreground USB reader.
 * Use the DSView constructor and FPGA setup, NOT its all-device scan,
 * asynchronous acquisition, hotplug or libusb_get_pollfds on Windows.
 * Compile dslogic.c here once, for access to its private device factory.
 */
#include "hardware/DSL/dslogic.c"
#include <glib/gstdio.h>
#include <limits.h>
#include <signal.h>
#include <fcntl.h>
#ifdef _WIN32
#include <windows.h>
#endif
#define U3_PID 0x002a
#define PAYLOAD "cross64.raw"
#define BITFILE "res/DSLogicU3Pro16.bin"
#define LOG(...) do { fprintf(stderr,__VA_ARGS__); fputc('\n',stderr); fflush(stderr); } while (0)
static volatile sig_atomic_t interrupted;
/* One worker serves one acquisition. edge is zero for immediate capture. */
static int edge, channel, pretrigger=50;
static int valid_position(int p) { return p>=1 && p<=99; }
static void halt(int sig) { (void)sig; interrupted=1; }
static int stopped(void) { return interrupted || g_file_test("cancel.flag",G_FILE_TEST_EXISTS); }
static const struct DSL_profile *profile_for(int speed) {
    for (const struct DSL_profile *p=supported_DSLogic; p->vid; ++p)
        if (p->vid==DS_VENDOR_ID && p->pid==U3_PID && (int)p->usb_speed==speed) return p;
    return NULL;
}
static int argnum(const char *s) {
    int n=0;
    if (!*s) return -1;
    for (;*s;s++) {
        if (*s<'0'||*s>'9'||n>100000000) return -1;
        n=n*10+*s-'0';
    }
    return n;
}
static int valid(int hz,int n,int mv) {
    static const int rates[]={1,2,5,10,20,25,50,100,125,250,500};
    if (n<65536 || n>16777216 || (n&SAMPLES_ALIGN) || mv<100 || mv>5000) return 0;
    for (unsigned i=0;i<ARRAY_SIZE(rates);i++) if (hz==rates[i]*1000000) return 1;
    return 0;
}
static int status_read(libusb_device_handle *h, uint8_t dest, uint8_t *data, int n) {
    struct ctl_rd_cmd r={0};
    r.header.dest=dest; r.header.size=n; r.data=data;
    return command_ctl_rd(h,r);
}
static int inspect_usb(libusb_device *dev,int acquire) {
    libusb_device_handle *h=NULL;
    int rc=libusb_open(dev,&h);
    if (rc) { LOG("OPEN %s",libusb_error_name(rc)); return 13; }
    rc=libusb_claim_interface(h,USB_INTERFACE);
    if (rc) { LOG("CLAIM %s",libusb_error_name(rc)); libusb_close(h); return 14; }
    uint8_t fw[2]={0},hw=0;
    int result=0;
    if (status_read(h,DSL_CTL_FW_VERSION,fw,2)!=SR_OK ||
        status_read(h,DSL_CTL_HW_STATUS,&hw,1)!=SR_OK) result=15;
    else {
        LOG("FIRMWARE %u.%u FPGA_READY=%d",fw[0],fw[1],!!(hw & bmFPGA_DONE));
        if (fw[0]!=DSL_REQUIRED_VERSION_MAJOR) result=16;
        else if (acquire && !(hw & bmFPGA_DONE) && !g_file_test(BITFILE,G_FILE_TEST_IS_REGULAR))
            result=17;
    }
    libusb_release_interface(h,USB_INTERFACE);
    libusb_close(h);
    return result;
}
static struct sr_dev_inst *make_logic(const struct DSL_profile *p,libusb_device *dev) {
    struct sr_dev_inst *s=sr_dev_inst_new(LOGIC,SR_ST_INACTIVE,p->vendor,p->model,p->model_version);
    if (!s) return NULL;
    s->dev_type=DEV_TYPE_USB; s->driver=&DSLogic_driver_info;
    s->priv=DSLogic_dev_new(p);
    s->conn=sr_usb_dev_inst_new(dev?libusb_get_bus_number(dev):0,dev?libusb_get_device_address(dev):0);
    if (!s->priv || !s->conn || dsl_setup_probes(s,16)!=SR_OK) {sr_dev_inst_free(s);return NULL;}
    ((struct sr_usb_dev_inst *)s->conn)->usb_dev=dev;
    return s;
}
static int prepare_logic(struct sr_dev_inst *s,int hz,int n) {
    struct DSL_context *d=s->priv;
#define SET(k,v) if (sr_config_set(s,NULL,NULL,k,v)!=SR_OK) {LOG("CONFIG %s failed",#k); return 21;}
    SET(SR_CONF_OPERATION_MODE,g_variant_new_int16(LO_OP_BUFFER))
    SET(SR_CONF_SAMPLERATE,g_variant_new_uint64(hz))
    SET(SR_CONF_LIMIT_SAMPLES,g_variant_new_uint64(n))
    SET(SR_CONF_RLE,g_variant_new_boolean(FALSE))
    SET(SR_CONF_CLOCK_TYPE,g_variant_new_boolean(FALSE))
#undef SET
    if (d->ch_mode!=DSL_BUFFER500x16 || d->stream || d->rle_mode || dsl_en_ch_num(s)!=16 ||
        d->cur_samplerate!=(uint64_t)hz || d->limit_samples!=(uint64_t)n ||
        dsl_header_size(d)!=1024 || ds_trigger_set_en(FALSE)!=SR_OK) return 21;
    if (edge) {
        const char letter = edge==1 ? 'R' : 'F';
        if (!valid_position(pretrigger) || ds_trigger_set_mode(SIMPLE_TRIGGER)!=SR_OK ||
            ds_trigger_set_pos((uint16_t)pretrigger)!=SR_OK || ds_trigger_get_pos()!=pretrigger ||
            ds_trigger_probe_set(channel,letter,'X')!=SR_OK || ds_trigger_set_en(TRUE)!=SR_OK) return 21;
        LOG("EDGE D%d %c pretrigger=%d%%",channel,letter,pretrigger);
    }
    d->cb_data=s; d->actual_samples=n; d->actual_bytes=2ULL*n;
    return dsl_configure_probes(s)==SR_OK?0:21;
}
static int command_zero(libusb_device_handle *h,uint8_t op) {
    struct ctl_wr_cmd cmd={0};
    cmd.header.dest=op;
    return command_ctl_wr(h,cmd);
}
typedef int (*Reader)(void *,unsigned char *,int,int *,unsigned);
static int usb_read_block(void *user,unsigned char *buf,int len,int *got,unsigned ms) {
    return libusb_bulk_transfer((libusb_device_handle*)user,0x86,buf,len,got,ms);
}
/* A buffered acquisition is stored in device RAM. Consume exactly one
 * trigger header then the requested 16-channel payload. No outstanding
 * transfers during shutdown. Requests and total length are packet aligned. */
static int receive_frame(Reader read_fn,void *user,int hz,int n,unsigned char *frame) {
    unsigned char header[1024]={0};
    struct ds_trigger_pos tr={0};
    int got=0;
    if (stopped()) return 40;
    LOG("STAGE HEADER");
    int rc;
    unsigned duration=(unsigned)(1000ULL*n/hz);
    if (edge) {
        gint64 deadline=g_get_monotonic_time()+((gint64)duration+10000)*1000;
        LOG("WAIT_EDGE timeout_ms=%u",duration+10000);
        do {
            if (stopped()) return 40;
            got=0;
            rc=read_fn(user,header,sizeof header,&got,500);
            if (stopped()) return 40;
            if (rc!=LIBUSB_ERROR_TIMEOUT || got) break;
            if (g_get_monotonic_time()>=deadline) return 28;
        } while (1);
    } else rc=read_fn(user,header,sizeof header,&got,duration+5000);
    if (rc || got!=sizeof header) {LOG("HEADER %s bytes=%d",libusb_error_name(rc),got);return 24;}
    memcpy(&tr,header,sizeof tr);
    LOG("HEADER magic=%08x position=%u remain=%u:%u status=%08x",
         tr.check_id,tr.real_pos,tr.remain_cnt_h,tr.remain_cnt_l,tr.status);
    if (tr.check_id!=TRIG_CHECKID || tr.remain_cnt_l || tr.remain_cnt_h) return 25;
    if (edge) {
        if (!(tr.status & 1u) || tr.real_pos>=(uint32_t)n) return 29;
        LOG("TRIGGER index=%u",tr.real_pos);
    }
    LOG("STAGE DATA");
    int bytes=2*n,used=0;
    gint64 end=g_get_monotonic_time()+15000000;
    while (used<bytes) {
        if (stopped()) return 40;
        if (g_get_monotonic_time()>=end) return 26;
        int ask=min(1048576,bytes-used);
        got=0;
        rc=read_fn(user,frame+used,ask,&got,3000);
        if (rc || got<=0 || got>ask || (got%1024)) {
            LOG("DATA %s received=%d offset=%d expected=%d",libusb_error_name(rc),got,used,bytes);
            return 26;
        }
        used+=got;
        LOG("RECEIVED %d/%d",used,bytes);
    }
    return stopped()?40:0;
}
static int capture_device(libusb_device *dev,const struct DSL_profile *p,int hz,int n,int mv) {
    if (g_file_test(PAYLOAD,G_FILE_TEST_EXISTS)) return 30;
    if (g_file_test(BITFILE,G_FILE_TEST_EXISTS)) {
        GStatBuf statbuf;
        if (g_stat(BITFILE,&statbuf) || statbuf.st_size<1024 || statbuf.st_size>16777216) return 17;
    }
    ds_set_firmware_resource_dir("res");
    if (ds_trigger_init()!=SR_OK) return 20;
    struct sr_dev_inst *s=make_logic(p,dev);
    if (!s) {ds_trigger_destroy();return 20;}
    struct sr_usb_dev_inst *usb=s->conn;
    int result=20;
    unsigned char *data=NULL;
    LOG("STAGE OPEN");
    if (dev_open(s)!=SR_OK || s->status!=SR_ST_ACTIVE) {
        LOG("OPEN backend_error=%d",ds_get_last_error());
        if (ds_get_last_error()==SR_ERR_DEVICE_FIRMWARE_VERSION_LOW) result=16;
        goto finish;
    }
    if (stopped()) {result=40;goto finish;}
    LOG("STAGE CONFIG hz=%d samples=%d threshold_mv=%d",hz,n,mv);
    result=prepare_logic(s,hz,n);
    if (result) goto finish;
    if (sr_config_set(s,NULL,NULL,SR_CONF_VTH,g_variant_new_double(mv/1000.0))!=SR_OK) {
        result=21;goto finish;
    }
    data=g_try_malloc((gsize)n*2);
    if (!data) {result=30;goto finish;}
    libusb_device_handle *h=usb->devhdl;
    LOG("STAGE ARM");
    if (command_zero(h,DSL_CTL_STOP)!=SR_OK || dsl_fpga_arm(s)!=SR_OK) result=22;
    else if (stopped()) result=40;
    else {
        LOG("STAGE START");
        if (command_zero(h,DSL_CTL_START)!=SR_OK) result=23;
        else result=receive_frame(usb_read_block,h,hz,n,data);
    }
    LOG("STAGE STOP");
    if (command_zero(h,DSL_CTL_STOP)!=SR_OK && !result) result=27;
    if (!result && stopped()) result=40;
    if (!result) {
        LOG("STAGE SAVE");
        FILE *f=fopen(PAYLOAD,"wbx");
        if (!f) result=30;
        else {
            size_t bytes=(size_t)n*2;
            int ok=fwrite(data,1,bytes,f)==bytes;
            if (fclose(f)!=0 || !ok) {remove(PAYLOAD);result=30;}
        }
    }
finish:
    g_free(data);
    if (usb->devhdl) dsl_dev_close(s);
    sr_dev_inst_free(s);
    ds_trigger_destroy();
    return result;
}
static int run_device(int acquire,int hz,int n,int mv) {
    LOG("STAGE ENUMERATE 2a0e:002a");
    libusb_context *ctx=NULL;
    int rc=libusb_init(&ctx);
    if (rc) {LOG("INIT %s",libusb_error_name(rc));return 10;}
    libusb_device **list=NULL,*dev=NULL;
    ssize_t count=libusb_get_device_list(ctx,&list);
    int matched=0, result=0;
    for (ssize_t i=0;i<count;i++) {
        struct libusb_device_descriptor desc;
        if (libusb_get_device_descriptor(list[i],&desc)==0 &&
            desc.idVendor==DS_VENDOR_ID && desc.idProduct==U3_PID) {matched++;dev=list[i];}
    }
    LOG("MATCHES %d",matched);
    if (count<0) result=10;
    else if (matched!=1) result=matched?12:11;
    else {
        int speed=libusb_get_device_speed(dev);
        const struct DSL_profile *p=profile_for(speed);
        LOG("STAGE PROBE speed=%s (%d)",speed==LIBUSB_SPEED_SUPER?"SuperSpeed":speed==LIBUSB_SPEED_HIGH?"High-Speed":"other",speed);
        if (!p) result=18;
        else if (stopped()) result=40;
        else if (!(result=inspect_usb(dev,acquire)) && acquire) {
            if (stopped()) result=40;
            else result=capture_device(dev,p,hz,n,mv);
        }
    }
    if (list) libusb_free_device_list(list,1);
    libusb_exit(ctx);
    return result;
}
/* Offline self-test. Never enumerate devices or write a capture. */
struct test_reader {int call; int fault;};
static int fake_read(void *user,unsigned char *data,int len,int *got,unsigned ms) {
    (void)ms;
    struct test_reader *r=user;
    int index=r->call++;
    *got=len;
    if (!index) {
        struct ds_trigger_pos tr={0};
        tr.check_id=r->fault==1?0:TRIG_CHECKID;
        tr.remain_cnt_l=r->fault==2?1:0;
        memcpy(data,&tr,sizeof tr);
        if (r->fault==3) *got=1;
    } else {
        if (r->fault==4) return LIBUSB_ERROR_NO_DEVICE;
        if (r->fault==5) *got=0;
        if (r->fault==6) *got=len-1;
        if (r->fault==7) return LIBUSB_ERROR_TIMEOUT;
        memset(data,index,len);
    }
    return 0;
}
static int self_test(void) {
    if (!valid(10000000,65536,1500) || valid(10000000,1000000,1500) ||
        valid(3000000,65536,1500) || valid(1000000,65536,6000)) return 51;
    if (ds_trigger_init()!=SR_OK) return 52;
    for (int i=0;i<2;i++) {
        const struct DSL_profile *p=profile_for(i?LIBUSB_SPEED_SUPER:LIBUSB_SPEED_HIGH);
        if (!p) return 53;
        struct sr_dev_inst *s=make_logic(p,NULL);
        if (!s) return 54;
        s->status=SR_ST_ACTIVE;
        if (prepare_logic(s,10000000,65536)) return 55;
        if (!valid(125000000,65536,1650) || !valid(250000000,65536,1650) ||
            !valid(500000000,65536,1650) || valid(200000000,65536,1650)) return 65;
        edge=i+1;channel=i?15:0;pretrigger=i?99:1;
        if (prepare_logic(s,i?500000000:250000000,65536) ||
            !ds_trigger_get_en() || ds_trigger_get_pos()!=pretrigger ||
            ds_trigger_get_edge0(TriggerStages,15,0,FALSE,FALSE)!=(1u<<channel) ||
            ds_trigger_get_value0(TriggerStages,15,0,FALSE,FALSE)!=(i?0:1)) return 66;
        edge=0;pretrigger=50;
        ds_trigger_destroy();
        if (ds_trigger_init()!=SR_OK) return 67;
        sr_dev_inst_free(s);
    }
    ds_trigger_destroy();
    int expected[]={0,25,25,24,26,26,26,26};
    unsigned char *data=g_malloc(2097152);
    for (int i=0;i<8;i++) {
        struct test_reader r={0,i};
        if (receive_frame(fake_read,&r,10000000,1048576,data)!=expected[i]) return 56+i;
        if (!i && (r.call!=3 || data[0]!=1 || data[2097151]!=2)) return 64;
    }
    g_free(data);
    LOG("PASS offline profile, alignment, complete, corrupt, truncated, disconnect, timeout");
    return 0;
}
int main(int argc,char **argv) {
#ifdef _WIN32
    SetErrorMode(SEM_FAILCRITICALERRORS|SEM_NOGPFAULTERRORBOX);
#endif
    signal(SIGINT,halt);signal(SIGTERM,halt);
    ds_log_level(XLOG_LEVEL_INFO);
    sr_log_init();
    LOG("U3 Direct 0.2.2 / libusb %u.%u.%u",libusb_get_version()->major,libusb_get_version()->minor,libusb_get_version()->micro);
    int result=2;
    if (argc==2 && !strcmp(argv[1],"--self-test")) result=self_test();
    else if (argc==2 && !strcmp(argv[1],"--probe")) result=run_device(0,0,0,0);
    else if ((argc==5 || argc==7 || argc==8) && !strcmp(argv[1],"--capture")) {
        int hz=argnum(argv[2]),n=argnum(argv[3]),mv=argnum(argv[4]);
        if (argc>=7) { channel=argnum(argv[5]);edge=argnum(argv[6]); }
        if (argc==8) pretrigger=argnum(argv[7]);
        if (valid(hz,n,mv) && valid_position(pretrigger) &&
            (argc==5 || (channel>=0 && channel<16 && (edge==1 || edge==2))))
            result=run_device(1,hz,n,mv);
    }
    if (result==2) LOG("Usage: u3usb --probe | --capture HZ SAMPLES MILLIVOLTS [CHANNEL 1=rise/2=fall [PRE_PERCENT 1..99]] | --self-test");
    sr_log_uninit();
    LOG("RESULT %d",result);
    return result;
}
