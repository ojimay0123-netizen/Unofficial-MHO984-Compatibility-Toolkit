/* SPDX-License-Identifier: GPL-3.0-or-later
 * CI ONLY. Linked only into mock_usb.exe, never delivered as a device reader.
 * Exercise the compiled DSView device setup all the way to bulk I/O.
 */
#include <libusb.h>
#include <stdlib.h>
#include <stdio.h>
#include <string.h>
#include <stdint.h>
static unsigned char handle[8],device[8],dest;
static int armed, started, header_seen;
static unsigned samples, offset, trigpos;
static int invert15;
static libusb_device *list[2]={(libusb_device*)device,NULL};
static int fault(const char *s) { const char *p=getenv("U3_TEST"); return p && strcmp(p,s)==0; }
ssize_t LIBUSB_CALL libusb_get_device_list(libusb_context *c,libusb_device ***l) { *l=list;return 1; }
void LIBUSB_CALL libusb_free_device_list(libusb_device **l,int drop) {}
int LIBUSB_CALL libusb_get_device_descriptor(libusb_device *d,struct libusb_device_descriptor *desc) {
    memset(desc,0,sizeof *desc);desc->idVendor=0x2a0e;desc->idProduct=0x2a;return 0;
}
int LIBUSB_CALL libusb_get_device_speed(libusb_device *d) {return fault("high")?LIBUSB_SPEED_HIGH:LIBUSB_SPEED_SUPER;}
uint8_t LIBUSB_CALL libusb_get_bus_number(libusb_device *d) {return 2;}
uint8_t LIBUSB_CALL libusb_get_device_address(libusb_device *d) {return 3;}
int LIBUSB_CALL libusb_open(libusb_device *d,libusb_device_handle **p) {*p=(libusb_device_handle*)handle;return 0;}
int LIBUSB_CALL libusb_claim_interface(libusb_device_handle *h,int i) {return fault("busy")?LIBUSB_ERROR_BUSY:0;}
int LIBUSB_CALL libusb_release_interface(libusb_device_handle *h,int i) {return 0;}
void LIBUSB_CALL libusb_close(libusb_device_handle *h) {}
int LIBUSB_CALL libusb_control_transfer(libusb_device_handle *h,uint8_t type,uint8_t op,uint16_t val,
    uint16_t idx,unsigned char *buf,uint16_t len,unsigned timeout) {
    if (op==0xb0) {
        if (buf[0]==8) { if (!armed) return -1; started=1; }
        if (buf[0]==9) started=0;
    } else if (op==0xb1) dest=buf[0];
    else if (op==0xb2) {
        memset(buf,0,len);
        if (dest==0) buf[0]=2;
        if (dest==2) buf[0]=fault("cold")?0x88:0xc8;
        if (dest==15 && len>=5) buf[4]=fault("version")?0:0x0e;
    } else return -1;
    return len;
}
int LIBUSB_CALL libusb_bulk_transfer(libusb_device_handle *h,unsigned char ep,unsigned char *buf,
    int len,int *got,unsigned timeout) {
    if (ep==2) {
        const uint16_t *p=(const uint16_t*)buf;
        if (len<40 || p[0]!=0xf5a5 || p[1]!=0xf5a5 || p[7]!=0x0302) return -1;
        samples=((unsigned)p[8]+((unsigned)p[9]<<16))*16;
        if (!samples || (samples%1024)) return -1;
        if (fault("rise500") || fault("fall250") || fault("invalid-trigger") || fault("wait")) {
            int falling=fault("fall250");invert15=falling;
            uint16_t bit=falling?0x8000:1;
            if (len<212 || !(p[3]&1) || p[5]!=1 || p[6]!=(falling?256:0) ||
                p[23]!=0x40a0 || p[24]!=(uint16_t)~bit || p[56]!=(falling?0:bit) || p[88]!=bit)
                return -1;
            const char *expected=getenv("U3_TEST_POSITION");
            unsigned percent=expected?(unsigned)atoi(expected):50;
            unsigned target=(unsigned)((uint64_t)samples*percent/100)&~63u;
            trigpos=p[11]+((unsigned)p[12]<<16);
            if (p[10]!=0x0502 || trigpos!=target) {
                fprintf(stderr,"Unexpected FPGA position: %u vs %u\n",trigpos,target);
                return -1;
            }
            if (!falling) trigpos++; /* D0 rising on odd samples */
        } else if (p[3]&1) return -1;
        armed=1;
    } else if (ep==0x86 && started) {
        memset(buf,0,len);
        if (!header_seen) {
            if (len!=1024) return -1;
            if (fault("wait")) { *got=0; return LIBUSB_ERROR_TIMEOUT; }
            memset(buf,0x55,4);header_seen=1;
            if (trigpos && !fault("invalid-trigger")) { memcpy(buf+4,&trigpos,4);buf[20]=1; }
        } else {
            if (fault("unplug")) return LIBUSB_ERROR_NO_DEVICE;
            if (fault("exit")) exit(99);
            if (offset+len>samples*2) return -1;
            for (int k=0;k<len;k+=128) {
                for (unsigned c=0;c<16;c++) for (int b=0;b<64;b++) {
                    unsigned t=(offset+k)/2+b;
                    if (invert15) t=(t+32768u-trigpos)^0x8000u;
                    if ((t>>c)&1) buf[k+c*8+b/8]|=1u<<(b%8);
                }
            }
            offset+=len;
        }
    } else return -1;
    *got=len;
    return 0;
}
