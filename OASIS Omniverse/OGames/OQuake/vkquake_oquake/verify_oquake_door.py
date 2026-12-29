"""Run OQuake's real door handler against a controlled inventory and callback.
Usage: python verify_oquake_door.py OASIS_CHECKOUT REVISION [LLVM_BIN]
Use a trusted local revision. Does not load maps, contact servers or use real keys.
"""
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile

repo, revision = sys.argv[1:3]
llvm = Path(sys.argv[3]).resolve() if len(sys.argv) > 3 else None
commit = subprocess.check_output(["git", "-C", repo, "rev-parse", "--verify",
                                  "--end-of-options", revision + "^{commit}"], text=True).strip()
base = commit + ":OASIS Omniverse/OGames/OQuake/Code/oquake_ogengine_integration."

def read(ext):
    return subprocess.check_output(["git", "-C", repo, "show", base + ext]).decode("utf8")

src = read("c")
header = read("h")
keys = re.findall(r'^#define OQUAKE_ITEM_(?:GOLD|SILVER)_KEY .*$', header, re.M)
start = src.index("static void OQ_OnUseItemDone(void* user_data) {")
stop = src.index("\n}", src.index("int OQuake_STAR_CheckDoorAccess(", start)) + 2
state_end = src.index("} oq_door;") + len("} oq_door;")
state = src[src.rindex("static struct {", 0, state_end):state_end]

binding = subprocess.check_output(["git", "-C", repo, "show",
    commit + ":OASIS Omniverse/OGames/OQuake/vkquake_oquake/pr_ext_oquake.c"]).decode("utf8")
call = binding.index("void PF_OQuake_CheckDoorAccess (void)")
builtin = binding[call:binding.index("\n}", call)+2]

fixture = r"""
typedef __SIZE_TYPE__ size_t;
#define NULL ((void*)0)
#define OGENGINE_SUCCESS 0
#define OQ_RefreshOverlayFromClient() ((void)0)
#define Con_Printf(...) ((void)0)
#define OQ_SetToastMessage(...) ((void)0)
static int g_star_initialized=1, starts, ok, available, context, occupied;
static const char *g_star_username="keeper";
static struct { const char *mapname; } cl={"atrium"};
static void (*done)(void*);
static size_t strlen(const char *s){size_t i=0;while(s[i])i++;return i;}
static int tolower(int x){return x>='A' && x<='Z'?x+32:x;}
static int strcmp(const char*a,const char*b){while(*a && *a==*b){a++;b++;}return *a-*b;}
static int q_strcasecmp(const char*a,const char*b){
    while(*a && tolower(*a)==tolower(*b)){a++;b++;}return tolower(*a)-tolower(*b);
}
static const char *strstr(const char*s,const char*p){
    for(;*s;s++){size_t i=0;while(p[i] && s[i]==p[i])i++;if(!p[i])return s;}return NULL;
}
static void q_strlcpy(char*d,const char*s,size_t n){while(--n && *s)*d++=*s++;*d=0;}
void *memset(void*p,int c,size_t n){volatile unsigned char*d=p;while(n--)*d++=c;return p;}
typedef struct {const char* name;} Item;
typedef struct { Item* items;size_t count;} ogengine_item_list_t;
static Item items[]={{"Silver Key"},{"gold_key"}};
static ogengine_item_list_t inventory={items,2};
static int ogengine_get_inventory(ogengine_item_list_t **out){*out=&inventory;return 0;}
static void ogengine_free_item_list(ogengine_item_list_t *p){}
static int ogengine_sync_use_item_in_progress(void){return occupied;}
static void ogengine_sync_use_item_start(const char*item,const char*ctx,void(*cb)(void*),void*data){
    starts++;done=cb;
    if(!strcmp(ctx,"oquake_door_silver") && !strcmp(item,"oasis_echo_silver")){context=3;return;}
    if(!strcmp(ctx,"oquake_door_gold") && !strcmp(item,"oasis_echo_gold")){context=4;return;}
    context=!strcmp(ctx,"oquake_door_silver") && !strcmp(item,"Silver Key")?1:
            !strcmp(ctx,"oquake_door_gold") && (!strcmp(item,"gold_key") ||
            !strcmp(item,"Golden Key") || !strcmp(item,"GOLDEN_KEY"))?2:0;
}
static int ogengine_sync_use_item_get_result(int*success,char*error,size_t size){
    *success=ok;return available;
}
"""
engine = r"""
static struct globals { int self; } globals, *pr_global_struct=&globals;
static const char *params[2];
int _fltused=0;
static float grant;
#define OFS_PARM0 0
#define OFS_PARM1 1
#define G_STRING(index) params[index]
#define G_FLOAT(index) grant
static int q_snprintf(char *out,size_t n,const char *fmt,int id,const char *name){
    char digits[12];int k=0;
    if(strcmp(fmt,"%d:%s") || id<0)return -1;
    do {digits[k++]=(char)('0'+id%10);id/=10;}while(id);
    int len=k+1+(int)strlen(name);
    if(len>=(int)n)return len;
    while(k)*out++=digits[--k];
    *out++=':';q_strlcpy(out,name,strlen(name)+1);return len;
}
"""
checks = r"""
#define door OQuake_STAR_CheckDoorAccess
#define CHECK(test) do { if(!(test))return __LINE__; } while(0)
int verify(void){
    occupied=1;
    CHECK(!door("north","silver_key") && starts==0);
    occupied=0;
    CHECK(!door("north","red_card") && starts==0);
    CHECK(!door("north","silver_medal") && starts==0);
    CHECK(!door("north","gold_key_fragment") && starts==0);
    CHECK(!door("north","gold_silver_key") && starts==0);
    CHECK(OQ_DoorKeyKind("GOLD KEY")==2 && OQ_DoorKeyKind("Silver Key")==1);
    CHECK(!door("north","silver_key") && starts==1 && context==1 && done);
    CHECK(!door("north","silver_key") && starts==1);
    CHECK(!door("west","gold_key") && starts==1);
    available=1;ok=1;done(NULL);
    CHECK(!door("north","silver_key_fragment") && starts==1);
    CHECK(!door("west","silver_key") && starts==1);
    CHECK(!door("north","gold_key") && starts==1);
    CHECK(door("north","silver_key")==1 && starts==1);
    inventory.count=0;
    CHECK(!door("north","silver_key") && starts==1);
    inventory.count=2;
    CHECK(!door("west","gold_key") && starts==2 && context==2);
    ok=0;done(NULL);
    CHECK(!door("west","gold_key") && starts==3);
    ok=1;done(NULL);
    CHECK(door("west","gold_key")==1 && starts==3);
    CHECK(!door("north","silver_key") && starts==4);
    done(NULL);inventory.count=0;g_star_username="guide";
    CHECK(!door("north","silver_key"));
    g_star_username="keeper";inventory.count=2;
    CHECK(!door("north","silver_key") && starts==5);
    done(NULL);inventory.count=0;cl.mapname="garden";
    CHECK(!door("north","silver_key"));
    inventory.count=2;params[0]="";params[1]="gold_key";
    globals.self=192;PF_OQuake_CheckDoorAccess();
    CHECK(!grant && starts==6);
    done(NULL);
    globals.self=288;PF_OQuake_CheckDoorAccess();
    CHECK(!grant && starts==6);
    globals.self=192;PF_OQuake_CheckDoorAccess();
    CHECK(grant && starts==6);
    params[0]="shared_name";globals.self=384;PF_OQuake_CheckDoorAccess();
    CHECK(!grant && starts==7);
    done(NULL);
    globals.self=480;PF_OQuake_CheckDoorAccess();
    CHECK(!grant && starts==7);
    globals.self=384;PF_OQuake_CheckDoorAccess();
    CHECK(grant && starts==7);
    params[0]=NULL;globals.self=0;PF_OQuake_CheckDoorAccess();
    CHECK(!grant && starts==7);
    CHECK(!door("late","Silver Key") && starts==8);
    g_star_username="guide";done(NULL);
    CHECK(!oq_door.pending && !oq_door.approved);
    g_star_username="keeper";
    CHECK(!door("late","gold_key") && starts==9);
    cl.mapname="atrium";done(NULL);
    CHECK(!oq_door.pending && !oq_door.approved);
    items[1].name="Golden Key Fragment";
    CHECK(!door("vault","gold_key") && starts==9);
    items[1].name="Golden Key";
    CHECK(!door("vault","gold_key") && starts==10 && context==2);
    ok=1;done(NULL);
    CHECK(door("vault","gold_key") && starts==10);
    items[1].name="GOLDEN_KEY";
    CHECK(!door("arch","Gold Key") && starts==11 && context==2);
    done(NULL);
    CHECK(door("arch","Gold Key") && starts==11);
    inventory.count=0;
    CHECK(!door("relay","oasis_echo_silver") && starts==12 && context==3);
    ok=1;done(NULL);
    CHECK(!door("relay","silver_key") && starts==12);
    CHECK(door("relay","oasis_echo_silver") && starts==12);
    CHECK(!door("relay","oasis_echo_gold") && starts==13 && context==4);
    ok=0;done(NULL);
    CHECK(!door("relay","oasis_echo_gold") && starts==14);
    ok=1;done(NULL);
    CHECK(door("relay","oasis_echo_gold") && starts==14);
    CHECK(!door("relay","gold_key") && starts==14);
    cl.mapname="";
    CHECK(!door("late","gold_key") && starts==14);
    return 0;
}
"""
source = "\n".join([fixture, *keys, state, src[start:stop], engine, builtin, checks])
with tempfile.TemporaryDirectory() as tmp:
    path = Path(tmp)
    (path / "test.c").write_text(source, encoding="utf8")
    if os.name == "nt":
        subprocess.run([llvm / "clang.exe", "--target=x86_64-pc-windows-msvc", "-ffreestanding",
                        "-fno-stack-protector", "-c", "test.c", "-o", "test.obj"], cwd=tmp, check=True)
        subprocess.run([llvm / "ld.lld.exe", "-flavor", "link", "/noentry", "/nodefaultlib",
                        "/export:verify", "/dll", "/out:test.dll", "test.obj"], cwd=tmp, check=True)
    else:
        subprocess.run(["cc", "-shared", "-fPIC", "-ffreestanding", "test.c", "-o", "test.dll"],
                       cwd=tmp, check=True)
    # Use a child process so the DLL is released before the temporary directory closes.
    child = "import ctypes,sys; print(ctypes.CDLL(sys.argv[1]).verify())"
    failed = int(subprocess.check_output([sys.executable, "-c", child, str(path / "test.dll")]))
    if failed:
        raise SystemExit("\n".join(source.splitlines()[failed-2:failed]))
    print(commit, checks.count("CHECK(")-1, "door checks passed with controlled replies")
