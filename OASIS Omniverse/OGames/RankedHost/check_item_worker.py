"""Compile the real item worker with controlled native replies, no account required."""
import argparse
from pathlib import Path
import subprocess
import tempfile

PREAMBLE = r"""
#include <assert.h>
#include <stdio.h>
#include <string.h>
#ifdef _WIN32
#include <windows.h>
#define pause_worker() Sleep(1)
#else
#include <pthread.h>
#include <unistd.h>
#define pause_worker() usleep(1000)
#endif
typedef void (*ogengine_sync_use_item_on_done_fn)(void *);
#define OGENGINE_SUCCESS 0
#define ogengine_queue_use_item(item,ctx) ((void)0)
#define ogengine_flush_use_item_jobs() OGENGINE_SUCCESS
static int ogengine_use_item(const char *item,const char *ctx) {
    assert(!strcmp(ctx,"oquake_door_silver"));
    return !strcmp(item,"allowed");
}
static const char *ogengine_get_last_error(void) { return "No matching key"; }
"""
MAIN = r"""
static void done(void *arg) { (void)arg; }
int main(void) {
#ifdef _WIN32
    InitializeCriticalSection(&g_use_lock);
#endif
    ogengine_sync_use_item_start("denied","oquake_door_silver",done,NULL);
    for (int i=0;i<3000;i++) {
#ifdef _WIN32
        EnterCriticalSection(&g_use_lock);
#else
        pthread_mutex_lock(&g_use_lock);
#endif
        int completed=g_use_has_result;
#ifdef _WIN32
        LeaveCriticalSection(&g_use_lock);
#else
        pthread_mutex_unlock(&g_use_lock);
#endif
        if (completed) break;
        pause_worker();
    }
    ogengine_sync_use_item_start("allowed","oquake_door_silver",NULL,NULL);
    int reply=-1;
    assert(ogengine_sync_use_item_get_result(&reply,NULL,0) && reply==0);
    for (int i=0;i<10;i++) {
        char error[384]={0};
        int accepted=-1, ready=0;
        ogengine_sync_use_item_start(i%2?"allowed":"denied","oquake_door_silver",NULL,NULL);
        for (int j=0;j<3000 && !ready;j++) {
            ready=ogengine_sync_use_item_get_result(&accepted,error,sizeof error);
            if (!ready) pause_worker();
        }
        assert(ready && accepted==i%2);
        assert(!strcmp(error,accepted?"":"No matching key"));
        assert(!ogengine_sync_use_item_get_result(&accepted,error,sizeof error));
    }
#ifdef _WIN32
    DeleteCriticalSection(&g_use_lock);
#endif
    return 0;
}
"""


def check(source, compiler):
    text = source.read_text(encoding="utf8")
    copy = text.index("static void str_copy")
    start = text.index("#define USE_ITEM_NAME_SIZE")
    end = text.index("int ogengine_sync_use_item_in_progress", start)
    with tempfile.TemporaryDirectory() as tmp:
        path = Path(tmp)/"worker.c"
        path.write_text(PREAMBLE + text[copy:text.index("\n}", copy)+2] + "\n" +
                        text[start:end] + MAIN, encoding="utf8")
        exe = path.with_suffix(".exe")
        subprocess.run([*compiler, "-std=gnu11", "-pthread", str(path), "-o", str(exe)], check=True)
        subprocess.run([str(exe)], check=True, timeout=40)
        print(f"Denied and accepted item receipts passed for {source}")


if __name__ == "__main__":
    root = Path(__file__).resolve().parents[1]
    parser = argparse.ArgumentParser()
    parser.add_argument("--source", type=Path, action="append")
    parser.add_argument("--compiler", nargs="+", default=["cc"])
    args = parser.parse_args()
    for file in args.source or [root/"ODOOM/ogengine_sync.c", root/"OQuake/Code/ogengine_sync.c"]:
        check(file, args.compiler)
