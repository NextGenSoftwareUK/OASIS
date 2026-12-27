/* Trusted, single-seat host. Do not link this into distributed clients.
 * Only local host storage. Check for a receipt on the next deliberate use. */
#pragma once
#include "lab_seat.h"
#include "ranked_host.h"

static int lab_id(char id[37])
{
    unsigned char bytes[16];
    const char *hex="0123456789abcdef";
    if(!lab_random_bytes(bytes,16)) return 0;
    bytes[6]=(bytes[6]&15)|64;
    bytes[8]=(bytes[8]&63)|128;
    int j=0;
    for(int i=0;i<16;i++) {
        if(i==4 || i==6 || i==8 || i==10) id[j++]='-';
        id[j++]=hex[bytes[i]>>4];
        id[j++]=hex[bytes[i]&15];
    }
    id[j]=0;
    return 1;
}

typedef struct {
    lab_seat seat;
    ow_delta_use pending;
    ow_rift_step step;
    int64_t expires;
    char root[960];
} lab_station;

static void lab_close(lab_station *s)
{
    lab_seat_clear(s->root,&s->seat);
    memset(s,0,sizeof(*s));
}

static int lab_start(lab_station *s,const char *root)
{
    lab_close(s);
    if(!root || !*root || strlen(root)>950) return 0;
    strcpy(s->root,root);
    return 1;
}

/* A new level or connection always creates a blank station. No callbacks
 * survive a reset. Interaction identities are never supplied by the player. */
static int lab_use(lab_station *s,int generator,int64_t ms,char message[160])
{
    const char *root=s->root;
    long long now=ms/1000;
    if(!*root || now<=0 || (s->expires && ms>=s->expires)) {
        lab_close(s);
        strcpy(message,"Session ended. Restart Delta Labs.");
        return 0;
    }
    lab_seat *seat=&s->seat;
    if(!seat->avatar[0]) {
        int poll=lab_seat_poll(root,seat,now);
        if(poll!=1) {
            if(!seat->code[0] && !lab_seat_issue(root,seat,now)) {
                strcpy(message,"Station offline. Ask the operator.");
                return 0;
            }
            snprintf(message,160,"Our World > Next Steps > Link Game\n%.5s-%.5s-%.5s-%.5s\nKeep this private. Use again after linking.",
                seat->code,seat->code+5,seat->code+10,seat->code+15);
            return 0;
        }
        s->expires=ms+1800000;
        strcpy(message,"Linked. Use the blue door to continue.");
        return 0;
    }
    if(s->pending.utc) {
        ow_delta_use copy=s->pending;
        ow_delta_result result=ow_interaction_check(root,&copy,OW_ODOOM,s->step,0);
        if(result==OW_DELTA_WAIT) {
            if(ms-copy.utc>90000) {
                lab_close(s);
                strcpy(message,"Receipt delayed. Restart and link again.");
            } else strcpy(message,"Waiting for confirmation. Use again shortly.");
            return 0;
        }
        if(!ow_delta_finish(&s->pending,&copy,result,seat->avatar,1,1)) {
            strcpy(message,"Check Second Signal and your card. Use again to retry.");
            return 0;
        }
        seat->progress++;
        if(s->step==OW_BLUE_DOOR) {
            strcpy(message,"Open Second Signal on your phone. Return with the Blue Access Card.");
            return 0;
        }
    }
    if((!generator && seat->progress>=6) || (generator && seat->progress==7)) {
        strcpy(message,generator?"Signal restored! Check The Story.":"Access granted. Find the generator.");
        return 1;
    }
    if(generator && seat->progress!=6) {
        strcpy(message,"Use the blue door first.");
        return 0;
    }
    s->step=generator?OW_DISPLACED:seat->progress==5?OW_BLUE_OPENED:OW_BLUE_DOOR;
    char id[37];
    if(!lab_id(id) || !ow_delta_begin(&s->pending,seat->avatar,id,1,1,ms,1,0)) {
        strcpy(message,"Station busy. Try again.");
        return 0;
    }
    ow_rift event={OW_ODOOM,s->pending.id,s->pending.avatar,s->step,ms,ms,0};
    if(!ow_queue_rift(root,&event)) {
        memset(&s->pending,0,sizeof(s->pending));
        strcpy(message,"Could not save. Use again to retry.");
        return 0;
    }
    strcpy(message,"Sending signal. Use again in a moment.");
    return 0;
}
