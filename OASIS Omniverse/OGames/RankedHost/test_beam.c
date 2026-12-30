#include "beam_host.h"
#include <assert.h>
int main(int argc,char **argv)
{
    if(argc!=3 && argc!=4) return 2;
    ow_beam item={"33333333-3333-4333-8333-333333333333","11111111-1111-4111-8111-111111111111",
        "22222222-2222-4222-8222-222222222222","Dino",18,24};
    if(argc==4) item.kind=argv[3];
    assert(ow_send_beam(argv[1],&item,item.gate)==OW_CRYSTAL_REVIEW);
    char edge[256];
    item.east=0; item.north=220;
    assert(ow_beam_bytes(edge,&item)>0);
    item.east=18;
    assert(ow_send_beam(argv[1],&item,item.guide)==OW_CRYSTAL_REVIEW);
    item.north=24;
    assert(ow_send_beam(argv[1],&item,item.guide)==(!strcmp(argv[2],"queue")?OW_CRYSTAL_QUEUED:OW_CRYSTAL_DELIVERED));
    char bytes[256];
    item.kind="SurgeCrystal";
    assert(ow_beam_bytes(bytes,&item)>0 && strstr(bytes,"SurgeCrystal"));
    item.kind="AtlanteanCore";
    assert(ow_beam_bytes(bytes,&item)>0 && strstr(bytes,"AtlanteanCore"));
    item.kind="Armor";
    assert(ow_send_beam(argv[1],&item,item.guide)==OW_CRYSTAL_REVIEW);
    return 0;
}
