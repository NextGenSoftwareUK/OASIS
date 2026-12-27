#include "ranked_host.h"
#define EMPTY "00000000-0000-0000-0000-000000000000"
int main(int argc,char **argv) {
    if (argc!=2) return 1;
    ow_seat seats[]={{"3ccf9111-ea21-49d8-9113-e0ebbec84a1c",EMPTY,0},
                     {"6ccf9111-ea21-49d8-9113-e0ebbec84a1c",EMPTY,0}};
    ow_death events[]={{"b7793995-def2-4d50-83d9-b584ce2843bd",0,-1,"Sentinel",1700000000123LL},
                       {"e7793995-def2-4d50-83d9-b584ce2843bd",1,0,NULL,1700000001234LL}};
    ow_round r={OW_ODOOM,"e8ab7729-364a-4331-8b84-cbf45889c486",1,1,
        1700000000000LL,1700000020000LL,seats,2,events,2};
    if (ow_queue_round(argv[1],&r)) return 2;
    r.replay=0;
    events[1].killer=2;
    if (ow_queue_round(argv[1],&r)) return 3;
    events[1].killer=1;
    if (!ow_queue_round(argv[1],&r) || ow_queue_round(argv[1],&r)) return 4;
    r.game=OW_OQUAKE;
    r.match="905617e2-a4bb-46ff-b242-389e3ebc25ab";
    if (!ow_queue_round(argv[1],&r)) return 5;
    return 0;
}
