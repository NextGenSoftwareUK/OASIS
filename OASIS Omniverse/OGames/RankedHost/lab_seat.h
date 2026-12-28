/* Private local filesystem shared only by a trusted dedicated host and WEB4. */
#ifndef OASIS_LAB_SEAT_H
#define OASIS_LAB_SEAT_H
typedef struct { char code[21],avatar[37]; int progress; long long issued,checked,issued_print; } lab_seat;
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <time.h>
#ifdef _WIN32
#include <windows.h>
#include <bcrypt.h>
#ifdef _MSC_VER
#pragma comment(lib, "bcrypt.lib")
#endif
#endif

static int lab_random_bytes(unsigned char *data, size_t count)
{
#ifdef _WIN32
    return BCryptGenRandom(NULL,data,(ULONG)count,BCRYPT_USE_SYSTEM_PREFERRED_RNG)==0;
#else
    FILE *f=fopen("/dev/urandom","rb");
    if(!f) return 0;
    size_t read_count=fread(data,1,count,f);
    fclose(f);
    return read_count==count;
#endif
}

static int lab_seat_paths(const char *root,const char *code,char *request,char *claim)
{
    if(!root || strlen(root)>950 || strlen(code)!=20 || strspn(code,"0123456789abcdef")!=20) return 0;
#ifdef _WIN32
    if(!root[0] || root[1]!=':' || (root[2]!='\\' && root[2]!='/')) return 0;
#else
    if(root[0]!='/') return 0;
#endif
    snprintf(request,1024,"%s/%s.seat",root,code);
    snprintf(claim,1024,"%s/%s.seat.claim",root,code);
    return 1;
}

static void lab_seat_clear(const char *root,lab_seat *seat)
{
    char request[1024],claim[1024];
    if(lab_seat_paths(root,seat->code,request,claim)) { remove(request); remove(claim); }
    memset(seat,0,sizeof(*seat));
}

static int lab_seat_issue_mode(const char *root,lab_seat *seat,long long now,int sprint)
{
    unsigned char bytes[10];
    char request[1024],claim[1024],code[21];
    if(!root || now<=0 || seat->avatar[0] || seat->code[0] || !lab_random_bytes(bytes,sizeof(bytes))) return 0;
    for(int i=0;i<10;i++) snprintf(code+2*i,3,"%02x",(unsigned)bytes[i]);
    if(!lab_seat_paths(root,code,request,claim)) return 0;
    FILE *f=fopen(request,"wbx");
    if(!f) return 0;
    int written=fprintf(f,"%s %lld",sprint?"ODSCORE":"ODOOM1",now);
    if(fclose(f)!=0 || written<1) { remove(request); return 0; }
    memcpy(seat->code,code,sizeof(code));
    seat->issued=now;
    return 1;
}

static int lab_seat_issue(const char *root,lab_seat *seat,long long now)
{
    return lab_seat_issue_mode(root,seat,now,0);
}

/* Return 1 only once, after the authenticated WEB4 write. */
static int lab_seat_poll_mode(const char *root,lab_seat *seat,long long now,int sprint)
{
    char request[1024],claim[1024],avatar[38];
    if(!seat->code[0] || now==seat->checked) return 0;
    seat->checked=now;
    if(now<seat->issued || now-seat->issued>=120) { lab_seat_clear(root,seat); return -1; }
    if(!lab_seat_paths(root,seat->code,request,claim)) return 0;
    FILE *f=fopen(claim,"rb");
    if(!f) return 0;
    size_t n=fread(avatar,1,sizeof(avatar),f);
    fclose(f);
    if(n!=37 || (sprint ? avatar[36]!='0' : (avatar[36]<'4' || avatar[36]>'7'))) return 0;
    int progress=avatar[36]-'0';
    avatar[36]=0;
    if(!strcmp(avatar,"00000000-0000-0000-0000-000000000000")) return 0;
    for(int i=0;i<36;i++)
        if(i==8 || i==13 || i==18 || i==23 ? avatar[i]!='-' :
           !avatar[i] || !strchr("0123456789abcdef",avatar[i])) return 0;
    lab_seat_clear(root,seat);
    memcpy(seat->avatar,avatar,sizeof(seat->avatar));
    seat->progress=progress;
    return 1;
}
static int lab_seat_poll(const char *root,lab_seat *seat,long long now)
{
    return lab_seat_poll_mode(root,seat,now,0);
}
#endif
