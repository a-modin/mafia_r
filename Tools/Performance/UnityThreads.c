// macOS. Poll thread CPU times without pausing Unity or attaching a debugger.
#include <libproc.h>
#include <mach/mach_time.h>
#include <sys/resource.h>
#include <stdio.h>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>
#include <time.h>
#include <unistd.h>

#define LIMIT 2048
typedef struct { uint64_t id,cpu; double stamp; char name[64]; } Counter;
static Counter threads[LIMIT],procs[8192];
static void clean(char *name) {
    for (;*name;name++) if (*name==','||*name=='\n'||*name=='\r'||*name=='"') *name='_';
}
static double now(void) {return clock_gettime_nsec_np(CLOCK_REALTIME)*1e-9;}
static double update(Counter *c,uint64_t cpu,double at) {
    double dt=at-c->stamp;
    double pct=c->stamp && dt>0 && cpu>=c->cpu ? (cpu-c->cpu)*1e-7/dt : -1;
    c->cpu=cpu;c->stamp=at;
    return pct;
}
static Counter *lookup(Counter *arr,int count,uint64_t id,double t){
    unsigned start=(id^(id>>12))%count;
    for(int i=0;i<count;i++){
        Counter *p=arr+(start+i)%count;
        if(p->id==id)return p;
        if(!p->id||t-p->stamp>3){*p=(Counter){.id=id};return p;}
    }
    return NULL;
}
static void others(int pid,FILE *out) {
    int ids[8192];
    int n=proc_listallpids(ids,sizeof(ids));
    double t=now();
    mach_timebase_info_data_t tb;
    mach_timebase_info(&tb);
    int readable=0;
    for(int i=0;i<n&&i<8192;i++){
        int id=ids[i];
        if(id<=0||id==pid) continue;
        struct rusage_info_v2 p;
        if(proc_pid_rusage(id,RUSAGE_INFO_V2,(rusage_info_t *)&p)) continue;
        readable++;
        Counter *c=lookup(procs,8192,id,t);
        if(!c)continue;
        double pct=update(c,(p.ri_user_time+p.ri_system_time)*(double)tb.numer/tb.denom,t);
        if(pct<1)continue;
        if(!c->name[0]){proc_name(id,c->name,sizeof(c->name));clean(c->name);}
        fprintf(out,"%.6f,%d,%s,%.2f\n",t,id,c->name,pct);
    }
    static int reported;
    if(!reported++){fprintf(stderr,"CPU counters available for %d of %d processes\n",readable,n);}
    fflush(out);
}
int main(int argc,char **argv){
    if(argc!=3)return 2;
    int pid=atoi(argv[1]),seconds=atoi(argv[2]);
    if(pid<=0||seconds<=0)return 2;
    FILE *bg=fopen("others.csv","w");
    if(!bg)return 1;
    fprintf(bg,"epoch,pid,name,cpu_pct\n");
    puts("epoch,slot,handle,name,cpu_pct,run_state,priority,cpu_ns");
    uint64_t begin=clock_gettime_nsec_np(CLOCK_MONOTONIC);
    for(int k=0;k<seconds*20;k++){
        if(access("stop.txt",F_OK)==0)break;
        uint64_t ids[LIMIT];
        int bytes=proc_pidinfo(pid,PROC_PIDLISTTHREADS,0,ids,sizeof(ids));
        if(bytes<=0){perror("thread list");return 1;}
        int n=bytes/sizeof(ids[0]),ok=0;
        double t=now();
        for(int i=0;i<n;i++){
            struct proc_threadinfo v={0};
            if(proc_pidinfo(pid,PROC_PIDTHREADINFO,ids[i],&v,sizeof(v))!=sizeof(v)) continue;
            ok++;
            Counter *c=lookup(threads,LIMIT,ids[i],t);
            if(!c)continue;
            double pct=update(c,v.pth_user_time+v.pth_system_time,t);
            if(i==0||pct<0||pct>=0.1||k%20==0){
                clean(v.pth_name);
                printf("%.6f,%d,%llx,%s,%.3f,%d,%d,%llu\n",t,i,ids[i],v.pth_name,pct,v.pth_run_state,v.pth_curpri,c->cpu);
            }
        }
        if(!ok){perror("thread info");return 1;}
        fflush(stdout);
        if(k%5==0)others(pid,bg);
        int64_t wait=(int64_t)(begin+(k+1)*50000000ULL)-clock_gettime_nsec_np(CLOCK_MONOTONIC);
        if(wait>0)usleep(wait/1000);else begin-=wait;
    }
    fclose(bg);
}
