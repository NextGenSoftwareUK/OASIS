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
    assert(!lab_poll(&s,ms,msg) && !s.seat.code[0]);
    assert(!lab_use(&s,0,ms,msg) && s.seat.code[0]);
    for(int i=0;i<500 && !s.seat.avatar[0];i++) {
        rest();
        ms+=1000;
        lab_poll(&s,ms,msg);
    }
    assert(s.seat.progress==4 && strstr(msg,"5/8"));
    assert(strstr(lab_chapter(5),"Second Signal"));
    assert(strstr(lab_chapter(6),"generator"));
    assert(strstr(lab_chapter(7),"The Story"));
    for(int stage=4;stage<=7;stage++) {
        assert(strlen(lab_chapter(stage))<sizeof(msg));
        assert(strchr(lab_chapter(stage),'\n'));
    }
    assert(!lab_use(&s,1,ms,msg) && !s.pending.utc);
    for(int i=0;i<4;i++) {
        int generator=i==3;
        assert(!lab_use(&s,generator,++ms,msg) && s.pending.utc);
        for(int n=0;n<500 && s.pending.utc;n++) {
            rest();
            ms+=25;
            lab_poll(&s,ms,msg);
        }
        assert(!s.pending.utc && msg[0]);
        if(i==0) assert(strstr(msg,"6/8") && strstr(msg,"Second Signal"));
        if(i==1) assert(!strstr(msg,"7/8") && strstr(msg,"retry"));
        if(i==2) assert(strstr(msg,"7/8") && strstr(msg,"Card accepted"));
        if(i==3) assert(strstr(msg,"8/8") && strstr(msg,"The Story"));
        assert(!lab_poll(&s,ms,msg) && !s.pending.utc);
        if(i>=2) assert(lab_use(&s,generator,ms,msg));
        assert(s.seat.progress==(i<2?5:i+4));
        if(i==1) ms+=2000;
    }
    assert(lab_use(&s,0,ms,msg));
    assert(!lab_use(&s,1,s.expires,msg) && !s.seat.avatar[0]);
    lab_close(&s);
    // Rejoin after the door opened or after the final checkpoint was saved.
    for(int stage=6;stage<=7;stage++){
        assert(lab_start(&s,argv[1]));
        assert(!lab_use(&s,0,ms,msg) && s.seat.code[0]);
        char request[1024],claim[1024];
        assert(lab_seat_paths(s.root,s.seat.code,request,claim));
        FILE* f=fopen(claim,"wbx");
        assert(f);
        assert(fprintf(f,"221ac186-0f93-47ca-86b3-cb8e05c2c92a%d",stage)==37);
        assert(fclose(f)==0);
        ms+=1000;
        assert(lab_poll(&s,ms,msg) && s.seat.progress==stage);
        assert(lab_use(&s,0,ms,msg) && !s.pending.utc);
        if(stage==7) assert(lab_use(&s,1,ms,msg) && !s.pending.utc && strstr(msg,"8/8"));
        lab_close(&s);
    }
    // An expired prompt must not silently mint a fresh code or spend a card.
    assert(lab_start(&s,argv[1]));
    assert(!lab_use(&s,0,ms,msg) && s.seat.code[0]);
    assert(lab_poll(&s,ms+121000,msg) && strstr(msg,"expired"));
    assert(!s.seat.code[0] && !s.seat.avatar[0]);
    assert(!lab_poll(&s,ms+122000,msg) && !s.seat.code[0]);
    // Simulate an unresolved write. Timeout closes the seat without retrying.
    strcpy(s.seat.avatar,"221ac186-0f93-47ca-86b3-cb8e05c2c92a");
    s.seat.progress=5;
    s.step=OW_BLUE_OPENED;
    char event[37];
    assert(lab_id(event));
    assert(ow_delta_begin(&s.pending,s.seat.avatar,event,1,1,ms+123000,1,0));
    assert(!lab_poll(&s,ms+124000,msg));
    assert(!lab_use(&s,0,ms+124001,msg) && !strcmp(s.pending.id,event));
    assert(lab_poll(&s,ms+214000,msg) && strstr(msg,"delayed"));
    assert(!s.root[0] && !s.pending.utc && !s.seat.avatar[0]);
    assert(!lab_poll(&s,ms+215000,msg));
    puts("Delta lock, denial, retry, generator and expiry passed.");
    return 0;
}
