// macOS, Apple silicon. Sample the selected Unity process without injecting
// anything into the editor or turning on Unity's profiler.
#import <AppKit/AppKit.h>
#import <libproc.h>
#import <mach/mach.h>
#import <mach/mach_time.h>
#import <sys/resource.h>
#import <unistd.h>

typedef struct {
    struct rusage_info_v6 r;
    host_cpu_load_info_data_t host;
    uint64_t ticks;
    double epoch;
} Sample;

static int sample(int pid, Sample *s) {
    mach_msg_type_number_t n = HOST_CPU_LOAD_INFO_COUNT;
    mach_port_t host = mach_host_self();
    kern_return_t result = host_statistics(host, HOST_CPU_LOAD_INFO, (host_info_t)&s->host, &n);
    mach_port_deallocate(mach_task_self(), host);
    if (result != KERN_SUCCESS)
        return 0;
    if (proc_pid_rusage(pid, RUSAGE_INFO_V6, (rusage_info_t *)&s->r)) {
        perror("proc_pid_rusage");
        return 0;
    }
    s->ticks = mach_absolute_time();
    s->epoch = NSDate.date.timeIntervalSince1970;
    return 1;
}

#define DELTA(field) (b.r.ri_##field - a.r.ri_##field)
static double ratio(double x, double y) { return y ? x/y : 0; }

int main(int argc, char **argv) {
    if (argc != 3 && argc != 4) return 2;
    int pid = atoi(argv[1]), seconds = atoi(argv[2]);
    int hz = argc == 4 ? atoi(argv[3]) : 2;
    if (pid <= 0 || seconds <= 0 || hz < 1 || hz > 50) return 2;
    mach_timebase_info_data_t tb;
    mach_timebase_info(&tb);
    double ns = (double)tb.numer / tb.denom;
    Sample a = {}, b = {};
    @autoreleasepool {
        if (!sample(pid, &a)) return 1;
    }
    setvbuf(stdout, NULL, _IOLBF, 0);
    puts("epoch,unity_front,thermal,low_power,system_pct,unity_pct,p_share_pct,ghz,p_ghz,e_ghz,ipc,giga_instr_s,ui_pct,footprint_mb,pageins,read_kb,written_kb");
    double deadline = a.epoch;
    for (int i = 0; i < seconds*hz; ++i) @autoreleasepool {
        if (argc == 4 && access("stop.txt", F_OK) == 0) break;
        deadline += 1.0 / hz;
        [NSRunLoop.currentRunLoop runUntilDate:[NSDate dateWithTimeIntervalSince1970:deadline]];
        if (!sample(pid, &b) || b.r.ri_proc_start_abstime != a.r.ri_proc_start_abstime) return 1;
        if (b.epoch - deadline > 0.75 / hz) deadline = b.epoch;
        double wall = b.ticks - a.ticks;
        double cpu = DELTA(user_time) + DELTA(system_time);
        double perf = DELTA(user_ptime) + DELTA(system_ptime);
        double cycles = DELTA(cycles), pcycles = DELTA(pcycles);
        double all = 0, busy = 0;
        for (int j=0; j<CPU_STATE_MAX; j++) {
            unsigned int d = b.host.cpu_ticks[j] - a.host.cpu_ticks[j];
            all += d;
            if (j != CPU_STATE_IDLE) busy += d;
        }
        NSProcessInfo *info = NSProcessInfo.processInfo;
        NSRunningApplication *front = NSWorkspace.sharedWorkspace.frontmostApplication;
        printf("%.4f,%d,%d,%d,%.2f,%.2f,%.2f,%.3f,%.3f,%.3f,%.2f,%.3f,%.2f,%.1f,%llu,%llu,%llu\n",
            b.epoch, front ? (front.processIdentifier == pid) : -1,
            (int)info.thermalState, (int)info.lowPowerModeEnabled,
            100*ratio(busy,all), 100*cpu/wall, 100*ratio(perf,cpu),
            ratio(cycles,cpu*ns), ratio(pcycles,perf*ns), ratio(cycles-pcycles,(cpu-perf)*ns),
            ratio(DELTA(instructions),cycles), DELTA(instructions)/(wall*ns),
            100*ratio(DELTA(cpu_time_qos_user_interactive),cpu), b.r.ri_phys_footprint/1048576.,
            DELTA(pageins), DELTA(diskio_bytesread)/1024, DELTA(diskio_byteswritten)/1024);
        a = b;
    }
    return 0;
}
