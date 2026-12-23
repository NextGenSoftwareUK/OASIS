/* Built and run by .github/workflows/oglib-tests.yml. Exits non-zero on the first wrong answer. */
#include "../oglib_url.h"
#include "../oglib_json.h"
#ifndef _WIN32
#include <sys/stat.h>
#endif

static int failures = 0;

static void expect(const char* url, int safe)
{
    if (oglib_url_is_safe(url) != safe) {
        printf("FAIL expected %d: %s\n", safe, url ? url : "(null)");
        ++failures;
    }
    /* A refused link must never reach the opener. Safe ones are not opened here. */
    if (!safe && oglib_open_url(url)) {
        printf("FAIL opened: %s\n", url ? url : "(null)");
        ++failures;
    }
}

int main(void)
{
    static char long_url[OGLIB_URL_MAX + 64] = "https://example.com/";

    expect("https://example.com", 1);
    expect("HTTP://Example.com:8080/a/b?c=d&e=%20#f", 1);
    expect("http://127.0.0.1/", 1);
    expect("https://[::1]:443/x", 1);
    expect("https://www.youtube.com/watch?v=abc_123-XY", 1);

    expect(NULL, 0);
    expect("", 0);
    expect("example.com", 0);
    expect("file:///etc/passwd", 0);
    expect("javascript:alert(1)", 0);
    expect("ftp://example.com/", 0);
    expect("steam://run/1", 0);
    expect("-a Calculator", 0);
    expect("C:\\Windows\\System32\\calc.exe", 0);
    expect("\\\\server\\share\\x.exe", 0);
    expect("https://", 0);
    expect("https:///path", 0);
    expect("https://-option/", 0);
    expect("https://user@example.com/", 0);
    expect("https://example.com:99999/", 0);
    expect("https://exa mple.com/", 0);
    expect("https://example.com/\" & calc & \"", 0);
    expect("https://example.com/\"", 0);
    expect("https://example.com/'; rm -rf x; '", 0);
    expect("https://example.com/`id`", 0);
    expect("https://example.com/|calc", 0);
    expect("https://example.com/\ncalc", 0);
    expect("https://example.com/<x>", 0);
    expect("https://ex\xc3\xa4mple.com/", 0);

    memset(long_url + strlen(long_url), 'a', OGLIB_URL_MAX);
    expect(long_url, 0);

    {
        FILE* session = oglib_fopen_private("oglib_session_test.json");
        if (!session) {
            printf("FAIL could not write the session file\n");
            ++failures;
        } else {
            fclose(session);
#ifndef _WIN32
            struct stat info;
            if (stat("oglib_session_test.json", &info) != 0 || (info.st_mode & 0777) != 0600) {
                printf("FAIL the session file is readable by others\n");
                ++failures;
            }
#endif
            remove("oglib_session_test.json");
        }
    }

    printf("%s\n", failures ? "oglib_url tests FAILED" : "oglib_url tests passed");
    return failures ? 1 : 0;
}
