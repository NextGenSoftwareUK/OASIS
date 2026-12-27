/* Dedicated ranked host only. Include in one server translation unit.
 * Freeze authenticated seats for the round. Use one life UUID per spawn.
 * Clock values are UTC milliseconds. Never accept this structure from a client. */
#ifndef OASIS_RANKED_HOST_H
#define OASIS_RANKED_HOST_H
#include <stdio.h>
#include <string.h>
#include <stdint.h>
#include <time.h>
#ifdef _WIN32
#include <windows.h>
#include <io.h>
#else
#include <unistd.h>
#endif

typedef enum { OW_ODOOM=1, OW_OQUAKE=2 } ow_game;
typedef struct { const char *avatar, *clan; int team; } ow_seat;
typedef struct {
    const char *life;
    int killer, victim; /* zero-based seat index, -1 for environment / monster */
    const char *monster; /* engine class name, NULL for player victim */
    int64_t at;
} ow_death;
typedef struct {
    ow_game game;
    const char *match;
    int ranked, replay;
    int64_t start, end;
    const ow_seat *seats;
    size_t players;
    const ow_death *events;
    size_t deaths;
} ow_round;

static int ow_uuid(const char *s) {
    if (!s || strlen(s)!=36) return 0;
    for (int i=0;i<36;i++) {
        if (i==8 || i==13 || i==18 || i==23) {
            if (s[i]!='-') return 0;
        } else if (!strchr("0123456789abcdefABCDEF",s[i])) return 0;
    }
    return 1;
}

static int ow_stamp(FILE *f, int64_t ms) {
    time_t seconds=(time_t)(ms/1000);
    struct tm utc;
    if (ms<=0 || (int64_t)seconds!=ms/1000) return 0;
#ifdef _WIN32
    if (gmtime_s(&utc,&seconds)) return 0;
#else
    if (!gmtime_r(&seconds,&utc)) return 0;
#endif
    return fprintf(f,"\"%04d-%02d-%02dT%02d:%02d:%02d.%03dZ\"",utc.tm_year+1900,
        utc.tm_mon+1,utc.tm_mday,utc.tm_hour,utc.tm_min,utc.tm_sec,(int)(ms%1000))>0;
}

static int ow_write_events(FILE *f, const ow_round *r) {
    fprintf(f,"{\"Match\":\"%s\",\"Game\":\"%s\",\"Ranked\":true,\"Replay\":false,\"Start\":",
        r->match,r->game==OW_ODOOM?"ODoom":"OQuake");
    if (!ow_stamp(f,r->start)) return 0;
    fputs(",\"End\":",f);
    if (!ow_stamp(f,r->end)) return 0;
    fputs(",\"Seats\":{",f);
    for (size_t i=0;i<r->players;i++) {
        const ow_seat *s=r->seats+i;
        if (!ow_uuid(s->avatar) || !ow_uuid(s->clan) || s->team<0) return 0;
        fprintf(f,"%s\"%u\":{\"Avatar\":\"%s\",\"Clan\":\"%s\",\"Team\":%d}",
            i?",":"",(unsigned)i,s->avatar,s->clan,s->team);
    }
    fputs("},\"Deaths\":[",f);
    for (size_t i=0;i<r->deaths;i++) {
        const ow_death *d=r->events+i;
        if (!ow_uuid(d->life) || d->killer< -1 || d->killer>=(int)r->players ||
            d->victim< -1 || d->victim>=(int)r->players ||
            d->at<r->start || d->at>=r->end) return 0;
        fprintf(f,"%s{\"Life\":\"%s\",\"Killer\":",i?",":"",d->life);
        if (d->killer<0) fputs("null",f); else fprintf(f,"%d",d->killer);
        if (d->victim<0) {
            const char *m=d->monster;
            if (!m || !*m || strlen(m)>128 ||
                strspn(m,"abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_-. :")!=strlen(m)) return 0;
            fprintf(f,",\"Victim\":null,\"Monster\":\"%s\"",m);
        } else {
            if (d->monster) return 0;
            fprintf(f,",\"Victim\":%d,\"Monster\":null",d->victim);
        }
        fputs(",\"At\":",f);
        if (!ow_stamp(f,d->at)) return 0;
        fputs("}",f);
    }
    fputs("]}",f);
    long bytes=ftell(f);
    return !ferror(f) && bytes>0 && bytes<=4194304;
}

static int ow_publish(const char *dir,const char *id,const char *suffix,
    int (*write_record)(FILE *,const void *),const void *data) {
    char tmp[4096],path[4096];
    int n=snprintf(path,sizeof path,"%s/%s.%s",dir,id,suffix);
    if (n<0 || (size_t)n+5>sizeof tmp) return 0;
    snprintf(tmp,sizeof tmp,"%s.tmp",path);
    FILE *f=fopen(tmp,"wbx");
    if (!f) return 0;
    int ok=write_record(f,data) && fflush(f)==0;
#ifdef _WIN32
    if (ok) ok=_commit(_fileno(f))==0;
#else
    if (ok) ok=fsync(fileno(f))==0;
#endif
    if (fclose(f)) ok=0;
#ifdef _WIN32
    if (ok && MoveFileA(tmp,path)) return 1;
    remove(tmp);
    return 0;
#else
    ok=ok && link(tmp,path)==0;
    remove(tmp);
    return ok;
#endif
}
static int ow_round_record(FILE *f,const void *data) {
    return ow_write_events(f,(const ow_round *)data);
}
/* Success means queued, not scored. One publisher per match. Private directory only. */
static int ow_queue_round(const char *dir, const ow_round *r) {
    if (!dir || !*dir || !r || r->ranked!=1 || r->replay ||
        (r->game!=OW_ODOOM && r->game!=OW_OQUAKE) || !ow_uuid(r->match) ||
        !r->seats || !r->players || r->players>65536 || (r->deaths && !r->events) ||
        r->end<=r->start) return 0;
    return ow_publish(dir,r->match,"round",ow_round_record,r);
}

typedef enum { OW_CELL_DEFENDED=1, OW_POWERED, OW_ESCAPED, OW_BLUE_DOOR, OW_BLUE_OPENED, OW_DISPLACED } ow_rift_step;
typedef struct {
    ow_game game;
    const char *id, *avatar;
    ow_rift_step step;
    int64_t start, end;
    int replay;
} ow_rift;

static int ow_rift_record(FILE *f,const void *data) {
    const ow_rift *e=(const ow_rift *)data;
    static const char *steps[]={"","CellDefended","Powered","Escaped","BlueDoor","BlueOpened","Displaced"};
    fprintf(f,"{\"Id\":\"%s\",\"Avatar\":\"%s\",\"Game\":\"%s\",\"Step\":\"%s\",\"Started\":",
        e->id,e->avatar,e->game==OW_ODOOM?"ODOOM":"OQUAKE",steps[e->step]);
    if (!ow_stamp(f,e->start)) return 0;
    fputs(",\"Finished\":",f);
    return ow_stamp(f,e->end) && fputc('}',f)!=EOF && !ferror(f);
}

/* Only call after the host has verified continuous defence or a map interaction. */
static inline int ow_queue_rift(const char *dir,const ow_rift *e) {
    if (!dir || !*dir || !e || e->replay || !ow_uuid(e->id) || !ow_uuid(e->avatar) ||
        e->step<OW_CELL_DEFENDED || e->step>OW_DISPLACED ||
        e->game!=(e->step>=OW_BLUE_DOOR?OW_ODOOM:OW_OQUAKE) ||
        e->start<=0 || e->end<e->start || e->end-e->start>3600000 ||
        (e->step==OW_CELL_DEFENDED && e->end-e->start<120000)) return 0;
    return ow_publish(dir,e->id,"rift",ow_rift_record,e);
}
#endif
