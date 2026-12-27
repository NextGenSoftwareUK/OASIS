/* Opt-in supervised solo host. A level change cancels an incomplete run. */
#pragma once
#include "delta_station.h"

typedef struct {
    char root[960],match[37];
    lab_seat seat;
    int64_t start,retry;
    int shown;
    size_t used;
    uint32_t spawns[4096];
    char names[4096][129],lives[4096][37];
    ow_death deaths[4096];
} doom_sprint;

static void ds_reset(doom_sprint *s,const char *root)
{
    if(s->root[0]) lab_seat_clear(s->root,&s->seat);
    memset(s,0,sizeof(*s));
    if(root && *root && strlen(root)<=950) strcpy(s->root,root);
}

static void ds_credit(doom_sprint *s,uint32_t spawn,const char *species,int64_t ms)
{
    if(!s->start || ms<s->start || ms>=s->start+60000 || !species || !*species ||
       strlen(species)>128 || s->used>=4096 ||
       strspn(species,"abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_-. :")!=strlen(species)) return;
    for(size_t i=0;i<s->used;i++) if(s->spawns[i]==spawn) return;
    size_t n=s->used;
    if(!lab_id(s->lives[n])) return;
    strcpy(s->names[n],species);
    s->spawns[n]=spawn;
    ow_death death={s->lives[n],0,-1,s->names[n],ms};
    s->deaths[n]=death;
    s->used++;
}

static int ds_tick(doom_sprint *s,int64_t ms,char msg[160])
{
    if(!s->root[0]) return 0;
    if(!s->start) {
        if(!s->seat.code[0]) {
            if(!lab_seat_issue_mode(s->root,&s->seat,ms/1000,1)) {
                ds_reset(s,NULL);
                strcpy(msg,"Sprint offline. Practice only.");
            } else snprintf(msg,160,"Our World > Sprints > Link Game > ODOOM\n%.5s-%.5s-%.5s-%.5s\nKeep private. Starts when linked.",
                s->seat.code,s->seat.code+5,s->seat.code+10,s->seat.code+15);
            return 1;
        }
        int poll=lab_seat_poll_mode(s->root,&s->seat,ms/1000,1);
        if(!poll) return 0;
        if(poll<0 || !lab_id(s->match)) {
            ds_reset(s,NULL);
            strcpy(msg,"Link expired. Restart the map to try again.");
            return 1;
        }
        s->start=ms;
    }
    if(ms<s->start) {
        ds_reset(s,NULL);
        strcpy(msg,"Clock changed. Sprint cancelled.");
        return 1;
    }
    if(ms<s->start+60000) {
        int left=60-(int)((ms-s->start)/1000);
        if(left==s->shown) return 0;
        s->shown=left;
        snprintf(msg,160,"Ranked sprint   %ds   %u kills",left,(unsigned)s->used);
        return 1;
    }
    if(ms<s->retry) return 0;
    ow_seat player={s->seat.avatar,"00000000-0000-0000-0000-000000000000",0};
    ow_round round={OW_ODOOM,s->match,1,0,s->start,s->start+60000,&player,1,s->deaths,s->used};
    if(s->used && !ow_queue_round(s->root,&round)) {
        s->retry=ms+5000;
        strcpy(msg,"Waiting to submit. Stay on this map.");
        return 1;
    }
    strcpy(msg,s->used?"Sprint submitted. Check Sprints for results.":"Sprint finished. No kills this time.");
    ds_reset(s,NULL);
    return 1;
}
