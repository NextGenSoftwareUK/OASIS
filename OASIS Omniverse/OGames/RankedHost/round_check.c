#include "ranked_host.h"
#define EMPTY "00000000-0000-0000-0000-000000000000"
static int interaction(const char *dir,const ow_rift *event,int check) {
    ow_trigger_use pending;
    memset(&pending,0,sizeof pending);
    ow_trigger trigger=event->step==OW_POWERED?OW_FIT_CELL:event->step==OW_ESCAPED?OW_CROSS_PORTAL:
        event->step==OW_BLUE_DOOR?OW_REACH_LAB:OW_START_GENERATOR;
    ow_rift_step prior=(ow_rift_step)(event->step-1);
    ow_game other=event->game==OW_ODOOM?OW_OQUAKE:OW_ODOOM;
    for (int k=0;k<5;k++)
        if (ow_trigger_begin(&pending,k==0?other:event->game,trigger,k==1?event->step:prior,
            event->avatar,event->id,3,5,event->start,k!=2,k!=3,k==4)) return 0;
    if (!ow_trigger_begin(&pending,event->game,trigger,prior,event->avatar,event->id,3,5,event->start,1,1,0)
        || pending.step!=event->step ||
        ow_trigger_begin(&pending,event->game,trigger,prior,event->avatar,event->id,3,5,event->start,1,1,0)) return 0;
    ow_trigger_use reply=pending;
    ow_delta_result result=ow_trigger_check(dir,&reply,!check);
    if (!check) return result==OW_DELTA_WAIT;
    if (result!=OW_DELTA_SAVED) return 0;
    ow_trigger_use wrong=reply;
    wrong.step=OW_BLUE_OPENED;
    if (ow_trigger_check(dir,&wrong,1)!=OW_DELTA_DENIED ||
        ow_trigger_finish(&pending,&wrong,result,event->avatar,3,5)) return 0;
    ow_trigger_use stale=pending;
    if (ow_trigger_finish(&stale,&reply,result,event->avatar,3,6)) return 0;
    return ow_trigger_finish(&pending,&reply,result,event->avatar,3,5) &&
        !ow_trigger_finish(&pending,&reply,result,event->avatar,3,5);
}

int main(int argc,char **argv) {
    int check=argc==3 && !strcmp(argv[2],"--receipts");
    if (argc!=2 && !check) return 1;
    ow_seat seats[]={{"3ccf9111-ea21-49d8-9113-e0ebbec84a1c",EMPTY,0},
                     {"6ccf9111-ea21-49d8-9113-e0ebbec84a1c",EMPTY,0}};
    ow_death events[]={{"b7793995-def2-4d50-83d9-b584ce2843bd",0,-1,"Sentinel",1700000000123LL},
                       {"e7793995-def2-4d50-83d9-b584ce2843bd",1,0,NULL,1700000001234LL}};
    ow_round r={OW_ODOOM,"e8ab7729-364a-4331-8b84-cbf45889c486",1,1,
        1700000000000LL,1700000020000LL,seats,2,events,2};
    if (check) {
        ow_rift lock={OW_ODOOM,"e11b7729-364a-4331-8b84-cbf45889c486",seats[0].avatar,
            OW_BLUE_OPENED,r.start+120500,r.start+120500,0};
        const ow_rift_step stages[]={OW_POWERED,OW_ESCAPED,OW_BLUE_DOOR,OW_DISPLACED};
        for (int k=0;k<4;k++) {
            ow_rift event=lock;
            char id[37];
            memcpy(id,lock.id,37);
            id[0]="bcdf"[k];
            event.id=id;
            event.step=stages[k];
            event.game=k<2?OW_OQUAKE:OW_ODOOM;
            if (!interaction(argv[1],&event,1)) return 31+k;
        }
        ow_delta_use use;
        memset(&use,0,sizeof use);
        if (!ow_delta_begin(&use,lock.avatar,lock.id,3,5,lock.start,1,0)) return 26;
        ow_delta_use reply=use;
        ow_delta_result result=ow_delta_check(argv[1],&reply,0);
        if (result!=OW_DELTA_SAVED) return 27;
        for (int i=0;i<4;i++) {
            use=reply;
            if (ow_delta_finish(&use,&reply,result,i==0?NULL:i==1?seats[1].avatar:lock.avatar,
                i==2?4:3,i==3?6:5) || use.utc) return 28;
        }
        use=reply;
        use.connection++;
        if (ow_delta_finish(&use,&reply,result,lock.avatar,3,6) || !use.utc) return 29;
        use=reply;
        if (ow_delta_finish(&use,&reply,OW_DELTA_WAIT,lock.avatar,3,5) ||
            !ow_delta_finish(&use,&reply,result,lock.avatar,3,5) ||
            ow_delta_finish(&use,&reply,result,lock.avatar,3,5)) return 30;
        if (!ow_rift_saved(argv[1],&lock,seats[0].avatar) ||
            ow_rift_saved(argv[1],&lock,NULL) || ow_rift_saved(argv[1],&lock,seats[1].avatar)) return 22;
        lock.avatar=seats[1].avatar;
        if (ow_rift_saved(argv[1],&lock,lock.avatar)) return 23;
        lock.avatar=seats[0].avatar;
        lock.step=OW_BLUE_DOOR;
        if (ow_rift_saved(argv[1],&lock,lock.avatar)) return 24;
        lock.step=OW_BLUE_OPENED;
        lock.end++;
        if (ow_rift_saved(argv[1],&lock,lock.avatar)) return 25;
        puts("Saved Delta Labs lock receipt and seat isolation passed");
        return 0;
    }
    if (ow_queue_round(argv[1],&r)) return 2;
    r.replay=0;
    events[1].killer=2;
    if (ow_queue_round(argv[1],&r)) return 3;
    events[1].killer=1;
    if (!ow_queue_round(argv[1],&r) || ow_queue_round(argv[1],&r)) return 4;
    r.game=OW_OQUAKE;
    r.match="905617e2-a4bb-46ff-b242-389e3ebc25ab";
    if (!ow_queue_round(argv[1],&r)) return 5;
    ow_rift e={OW_OQUAKE,"a11b7729-364a-4331-8b84-cbf45889c486",seats[0].avatar,
        OW_CELL_DEFENDED,r.start,r.start+119999,0};
    if (ow_queue_rift(argv[1],&e)) return 6;
    e.end++;
    ow_defence d;
    if (ow_defence_begin(&d,e.avatar,e.id,e.start,0,0,0) ||
        ow_defence_begin(&d,e.avatar,e.id,e.start,0,1,1)) return 14;
    for (int i=0;i<6;i++) {
        if (!ow_defence_begin(&d,e.avatar,e.id,e.start,0,1,0)) return 15;
        if (ow_defence_tick(&d,i==0?NULL:i==1?seats[1].avatar:e.avatar,e.end,
            i==2?120000:500,i!=3,i!=4,i!=5)!=-1 || ow_publish_defence(argv[1],&d)) return 16;
    }
    if (!ow_defence_begin(&d,e.avatar,e.id,e.start,0,1,0)) return 17;
    if (ow_defence_tick(&d,e.avatar,e.start+500,0,1,1,1)!=120000) return 18;
    for(int ms=500;ms<=120000;ms+=500)
        if(ow_defence_tick(&d,e.avatar,e.start+500+ms,ms,1,1,1)!=120000-ms) return 19;
    if (ow_defence_tick(&d,e.avatar,e.end+500,120000,1,1,1)!=-1) return 20;
    if (!ow_publish_defence(argv[1],&d) || ow_publish_defence(argv[1],&d)) return 7;
    e.end=d.finished_utc;
    e.start=e.end;
    e.step=OW_POWERED; e.id="b11b7729-364a-4331-8b84-cbf45889c486";
    if (!interaction(argv[1],&e,0)) return 8;
    e.step=OW_ESCAPED; e.id="c11b7729-364a-4331-8b84-cbf45889c486";
    if (!interaction(argv[1],&e,0)) return 9;
    e.step=OW_BLUE_DOOR; e.id="d11b7729-364a-4331-8b84-cbf45889c486";
    if (ow_queue_rift(argv[1],&e)) return 10;
    e.game=OW_ODOOM;
    if (!interaction(argv[1],&e,0)) return 11;
    e.step=OW_BLUE_OPENED; e.id="e11b7729-364a-4331-8b84-cbf45889c486";
    ow_delta_use request;
    memset(&request,0,sizeof request);
    if (ow_delta_begin(&request,e.avatar,e.id,3,5,e.start,0,0) ||
        ow_delta_begin(&request,e.avatar,e.id,3,5,e.start,1,1) ||
        !ow_delta_begin(&request,e.avatar,e.id,3,5,e.start,1,0) ||
        ow_delta_begin(&request,e.avatar,e.id,3,5,e.start,1,0) ||
        ow_delta_check(argv[1],&request,1)!=OW_DELTA_WAIT) return 12;
    if (ow_rift_saved(argv[1],&e,e.avatar)) return 21;
    e.step=OW_DISPLACED; e.id="f11b7729-364a-4331-8b84-cbf45889c486";
    if (!interaction(argv[1],&e,0)) return 13;
    return 0;
}
