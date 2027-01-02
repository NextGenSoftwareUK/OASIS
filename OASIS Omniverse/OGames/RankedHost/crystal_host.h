/* Dedicated One World host only. Publish from a durable outbox after the
 * forge debit and gate assignment commit in the same inventory transaction. */
#ifndef OW_CRYSTAL_HOST_H
#define OW_CRYSTAL_HOST_H
#include <errno.h>
#include "ranked_host.h"

typedef struct {
    const char *gate;
    const char *guide;
} ow_crystal;

static inline int ow_crystal_id(const char *s)
{
    return ow_uuid(s) && !strpbrk(s,"ABCDEF") &&
        strcmp(s,"00000000-0000-0000-0000-000000000000") != 0;
}

static int ow_crystal_bytes(char out[128], const ow_crystal *item)
{
    if (!item || !ow_crystal_id(item->gate) || !ow_crystal_id(item->guide))
        return 0;
    int n=snprintf(out,128,"{\"GateId\":\"%s\",\"Guide\":\"%s\"}",item->gate,item->guide);
    return n>0 && n<128 ? n : 0;
}

static int ow_crystal_write(FILE *stream,const void *raw)
{
    char out[128];
    int n=ow_crystal_bytes(out,(const ow_crystal *)raw);
    return n && fwrite(out,1,(size_t)n,stream)==(size_t)n && !ferror(stream);
}

typedef enum {
    OW_CRYSTAL_RETRY, OW_CRYSTAL_QUEUED, OW_CRYSTAL_DELIVERED, OW_CRYSTAL_REVIEW
} ow_crystal_state;

/* Single outbox writer per gate. Never overwrite an existing request or
 * acknowledge someone else's receipt. A duplicate alone is not proof of
 * delivery because the gate could have been filled by another dispatch. */
static int ow_dispatch(const char *dir,const char *id,const char *extension,const char *expected,int size,
                       int (*write_record)(FILE *,const void *),const void *item)
{
    char actual[256],path[4096];
    const char *suffix[]={".saved",".invalid",".duplicate",""};
    if (!size || !dir || !*dir) return OW_CRYSTAL_REVIEW;
    for (int i=0;i<4;i++) {
        int n=snprintf(path,sizeof path,"%s/%s.%s%s",dir,id,extension,suffix[i]);
        if (n<0 || (size_t)n>=sizeof path) return OW_CRYSTAL_REVIEW;
        FILE *f=fopen(path,"rb");
        if (!f) {
            if (errno!=ENOENT) return OW_CRYSTAL_RETRY;
            continue;
        }
        size_t count=fread(actual,1,sizeof actual,f);
        int matches=feof(f) && !ferror(f) && count==(size_t)size && !memcmp(actual,expected,count);
        if (fclose(f)) return OW_CRYSTAL_RETRY;
        if (!matches || i==1 || i==2) return OW_CRYSTAL_REVIEW;
        return i==0 ? OW_CRYSTAL_DELIVERED : OW_CRYSTAL_QUEUED;
    }
    return ow_publish(dir,id,extension,write_record,item) ? OW_CRYSTAL_QUEUED : OW_CRYSTAL_RETRY;
}

static inline ow_crystal_state ow_send_crystal(const char *dir,const ow_crystal *item,const char *authenticated_guide)
{
    char expected[128];
    int size=ow_crystal_bytes(expected,item);
    if (!size || !authenticated_guide || strcmp(item->guide,authenticated_guide)) return OW_CRYSTAL_REVIEW;
    return (ow_crystal_state)ow_dispatch(dir,item->gate,"crystal",expected,size,ow_crystal_write,item);
}
#endif
