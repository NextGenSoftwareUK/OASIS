/* Run against a new isolated directory with RoundInterop --lab. */
#include <assert.h>
#include "delta_station.h"
#ifdef _WIN32
#define rest() Sleep(20)
#else
#define rest() usleep(20000)
#endif

int main(int argc,char **argv)
{
    lab_station s={0};
    char msg[160];
    assert(argc==2 && lab_start(&s,argv[1]));
    int64_t ms=(int64_t)(time(NULL)-20)*1000;
    assert(!lab_use(&s,0,ms,msg) && s.seat.code[0]);
    for(int i=0;i<500 && !s.seat.avatar[0];i++) {
        rest();
        ms+=1000;
        assert(!lab_use(&s,0,ms,msg));
    }
    assert(s.seat.progress==4);
    assert(!lab_use(&s,1,ms,msg) && !s.pending.utc);
    for(int i=0;i<4;i++) {
        int generator=i==3,allow=0;
        assert(!lab_use(&s,generator,++ms,msg) && s.pending.utc);
        for(int n=0;n<500 && s.pending.utc;n++) {
            rest();
            allow=lab_use(&s,generator,++ms,msg);
        }
        assert(!s.pending.utc && allow==(i>=2));
        assert(s.seat.progress==(i<2?5:i+4));
        if(i==1) ms+=2000;
    }
    assert(lab_use(&s,0,ms,msg));
    assert(!lab_use(&s,1,s.expires,msg) && !s.seat.avatar[0]);
    lab_close(&s);
    puts("Delta lock, denial, retry, generator and expiry passed.");
    return 0;
}
