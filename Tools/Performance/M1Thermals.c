// Apple Silicon, M1 family. Read only the sensor keys listed below.
// Temperature key labels: https://github.com/exelban/stats/blob/master/Modules/Sensors/values.swift
#include <IOKit/IOKitLib.h>
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <time.h>
#include <unistd.h>

typedef struct {
    uint32_t key;
    uint8_t version[6];
    struct { uint16_t version, length; uint32_t cpu, gpu, mem; } limits;
    struct { uint32_t length, type; uint8_t attr; } info;
    uint8_t result, status, command;
    uint32_t index;
    uint8_t data[32];
} Message;
_Static_assert(sizeof(Message)==80, "SMC structure layout");

static int query(io_connect_t link, Message *in, Message *out) {
    size_t n = sizeof(*out);
    kern_return_t rc = IOConnectCallStructMethod(link, 2, in, sizeof(*in), out, &n);
    return rc == KERN_SUCCESS && n == sizeof(*out) && out->result == 0;
}
static float readSensor(io_connect_t link, const char *name) {
    Message in = {0}, out = {0};
    for(int i=0; i<4; i++) in.key = (in.key << 8) | name[i];
    in.command = 9; // key metadata
    if(!query(link,&in,&out)) return NAN;
    in.info.length = out.info.length;
    uint32_t type = out.info.type;
    in.command = 5; // read bytes
    if(!query(link,&in,&out)) return NAN;
    if(type == 'flt ' && in.info.length == 4) {
        float v;
        memcpy(&v, out.data, sizeof(v));
        return v;
    }
    if(type=='ui8 ' && in.info.length==1) return out.data[0];
    if(type=='fpe2' && in.info.length==2) return (256*out.data[0]+out.data[1])/4.f;
    if(type=='sp78' && in.info.length==2) return (int8_t)out.data[0]+out.data[1]/256.f;
    return NAN;
}
int main(int argc, char **argv) {
    io_service_t dev=IOServiceGetMatchingService(kIOMainPortDefault, IOServiceMatching("AppleSMC"));
    if(!dev) {fprintf(stderr,"AppleSMC unavailable\n"); return 1;}
    io_connect_t link=0;
    kern_return_t rc=IOServiceOpen(dev,mach_task_self(),0,&link);
    IOObjectRelease(dev);
    if(rc) {fprintf(stderr,"SMC open failed 0x%x\n",rc);return 1;}
    const char *keys[]={"Tp01","Tp05","Tp0D","Tp0H","Tp0L","Tp0P","Tp0X","Tp0b","Tp09","Tp0T",
        "Tg05","Tg0D","Tg0L","Tg0T","FNum","F0Ac","F1Ac","F0Tg","F1Tg","F0Mx","F1Mx"};
    size_t count=sizeof(keys)/sizeof(*keys);
    int seconds=argc>1 ? atoi(argv[1]):1;
    printf("epoch");
    for(size_t i=0;i<count;i++)printf(",%s",keys[i]);
    puts("");
    for(int tick=0;tick<2*seconds;tick++){
        if(tick)usleep(500000);
        printf("%.4f",clock_gettime_nsec_np(CLOCK_REALTIME)*1e-9);
        for(size_t i=0;i<count;i++){
            float v=readSensor(link,keys[i]);
            if(isfinite(v))printf(",%.2f",v);else printf(",");
        }
        puts("");
        fflush(stdout);
    }
    IOServiceClose(link);
    return 0;
}
