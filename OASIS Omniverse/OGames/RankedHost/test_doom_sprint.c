/* Run against a new isolated directory with RoundInterop --doom-sprint. */
#include <assert.h>
#include "doom_sprint.h"
#ifdef _WIN32
#define rest() Sleep(20)
#else
#define rest() usleep(20000)
#endif

int main(int argc,char **argv)
{
    static doom_sprint s;
    char msg[160];
    assert(argc==2);
    ds_reset(&s,argv[1]);
    int64_t ms=((int64_t)time(NULL)-90)*1000;
    assert(ds_tick(&s,ms,msg) && s.seat.code[0]);
    ds_credit(&s,1,"Imp",ms);
    assert(!s.used);
    for(int i=0;i<500 && !s.start;i++) {
        rest();
        ms+=1000;
        ds_tick(&s,ms,msg);
    }
    assert(s.start && s.start==ms);
    ds_credit(&s,1,"Imp",ms);
    ds_credit(&s,1,"Imp",ms+1000);
    ds_credit(&s,2,"bad/name",ms+2000);
    ds_credit(&s,3,"Imp",ms+59999);
    ds_credit(&s,4,"Imp",ms+60000);
    assert(s.used==2);
    assert(ds_tick(&s,ms+60000,msg) && !s.root[0]);
    assert(!ds_tick(&s,ms+60001,msg));
    return 0;
}
