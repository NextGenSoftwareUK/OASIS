#ifndef OW_BEAM_HOST_H
#define OW_BEAM_HOST_H
#include "crystal_host.h"

typedef struct {
    const char *dispatch,*gate,*guide,*kind;
    int east,north;
} ow_beam;

static int ow_beam_bytes(char out[256],const ow_beam *item)
{
    enum { max_radius = 440 };
    const char *allowed[]={"Dino","Guide","Supplies","Weapon","Ammo","PowerUp","Armor","Shield","SurgeCrystal","AtlanteanCore"};
    if (!item || !item->kind || !ow_crystal_id(item->dispatch) || !ow_crystal_id(item->gate) ||
        !ow_crystal_id(item->guide) || item->east < -max_radius || item->east>max_radius ||
        item->north < -max_radius || item->north>max_radius || item->east*item->east+item->north*item->north>max_radius*max_radius)
        return 0;
    for (size_t i=0;i<sizeof allowed/sizeof *allowed;i++) {
        if (strcmp(item->kind,allowed[i])) continue;
        int n=snprintf(out,256,"{\"Dispatch\":\"%s\",\"GateId\":\"%s\",\"Guide\":\"%s\",\"Kind\":\"%s\",\"East\":%d,\"North\":%d}",
            item->dispatch,item->gate,item->guide,item->kind,item->east,item->north);
        return n>0 && n<256?n:0;
    }
    return 0;
}

static int ow_beam_write(FILE *stream,const void *raw)
{
    char out[256];
    int n=ow_beam_bytes(out,(const ow_beam *)raw);
    return n && fwrite(out,1,(size_t)n,stream)==(size_t)n && !ferror(stream);
}

static inline ow_crystal_state ow_send_beam(const char *dir,const ow_beam *item,const char *authenticated_guide)
{
    char expected[256];
    int size=ow_beam_bytes(expected,item);
    if (!size || !authenticated_guide || strcmp(item->guide,authenticated_guide)) return OW_CRYSTAL_REVIEW;
    return (ow_crystal_state)ow_dispatch(dir,item->dispatch,"beam",expected,size,ow_beam_write,item);
}
#endif
