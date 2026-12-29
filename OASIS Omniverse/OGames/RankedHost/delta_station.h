/* Trusted, single-seat host. Do not link this into distributed clients.
 * Only local host storage. Poll for receipts without generating actions. */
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
    int64_t expires,nextCheck;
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

/* Polling may consume a reply. It must never create a challenge, spend a
 * card, issue a new story event, or execute a line special. */
/* Seat 4 means the OQUAKE escape is confirmed. Two earlier key doors
 * count toward the phone's eight checkpoints, so the phone reads 5/8. */
static const char *lab_chapter(int progress)
{
    switch(progress) {
        case 4: return "Chapter 1  5/8 - Linked!\nUse the blue door to send a signal.";
        case 5: return "Chapter 1  6/8 - Our World\nOpen Second Signal on your phone.\nReturn with the Blue Access Card.";
        case 6: return "Chapter 1  7/8 - Card accepted!\nOpen the blue door. Find the generator.";
        case 7: return "Chapter 1  8/8 - Signal restored!\nUse the generator to leave.\nOpen The Story in Our World.";
        default: return "Check The Story in Our World.";
    }
}

static int lab_poll(lab_station *s,int64_t ms,char message[160])
{
    message[0]=0;
    if(!s->root[0]) return 0;
    if(ms<=0 || (s->expires && ms>=s->expires)) {
        lab_close(s);
        strcpy(message,"Session ended. Restart Delta Labs.");
        return 1;
    }
    if(ms<s->nextCheck) return 0;
    s->nextCheck=ms+500;
    lab_seat *seat=&s->seat;
    if(seat->code[0]) {
        int poll=lab_seat_poll(s->root,seat,ms/1000);
        if(!poll) return 0;
        if(poll<0) strcpy(message,"Code expired. Use the door for a new one.");
        else {
            s->expires=ms+1800000;
            strcpy(message,lab_chapter(seat->progress));
        }
        return 1;
    }
    if(!s->pending.utc) return 0;
    ow_delta_use copy=s->pending;
    ow_delta_result result=ow_interaction_check(s->root,&copy,OW_ODOOM,s->step,0);
    if(result==OW_DELTA_WAIT) {
        if(ms-copy.utc<=90000) return 0;
        lab_close(s);
        strcpy(message,"Receipt delayed. Restart and link again.");
        return 1;
    }
    if(!ow_delta_finish(&s->pending,&copy,result,seat->avatar,1,1)) {
        strcpy(message,s->step==OW_BLUE_OPENED ?
            "Check Second Signal and your card. Use the door to retry." :
            "Signal not saved. Check your connection and try again.");
        return 1;
    }
    seat->progress++;
    strcpy(message,lab_chapter(seat->progress));
    return 1;
}

static int lab_use(lab_station *s,int generator,int64_t ms,char message[160])
{
    const char *root=s->root;
    long long now=ms/1000;
    if(!*root || now<=0) {
        strcpy(message,"Station offline. Ask the operator.");
        return 0;
    }
    if(lab_poll(s,ms,message)) return 0;
    lab_seat *seat=&s->seat;
    if(!seat->avatar[0]) {
        if(!seat->code[0] && !lab_seat_issue(root,seat,now)) {
            strcpy(message,"Station offline. Ask the operator.");
            return 0;
        }
        snprintf(message,160,"Our World > The Story\nNext Steps > Link Game\n%.5s-%.5s-%.5s-%.5s\nKeep this private. Expires in %lld seconds.",
            seat->code,seat->code+5,seat->code+10,seat->code+15,120-(now-seat->issued));
        return 0;
    }
    if(s->pending.utc) {
        strcpy(message,"Waiting for confirmation...");
        return 0;
    }
    if((!generator && seat->progress>=6) || (generator && seat->progress==7)) {
        strcpy(message,seat->progress==7?"Chapter 1  8/8 - Open The Story in Our World.":"Chapter 1  7/8 - Find the generator.");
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
    strcpy(message,"Sending signal...");
    return 0;
}
