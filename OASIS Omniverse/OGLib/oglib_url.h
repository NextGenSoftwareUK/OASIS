/** Validates and opens external links. Links can come from quest data, so they are never passed to a shell. */
#ifndef OGLIB_URL_H
#define OGLIB_URL_H

#include <stddef.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#ifdef _WIN32
#include <process.h>
#else
#include <sys/types.h>
#include <sys/wait.h>
#include <unistd.h>
#endif

#define OGLIB_URL_MAX 2048

static inline int oglib_url_host_char(char c)
{
    return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '.' || c == '-';
}

static inline int oglib_url_has_prefix(const char* url, const char* prefix)
{
    for (; *prefix; ++url, ++prefix)
        if ((*url >= 'A' && *url <= 'Z' ? *url - 'A' + 'a' : *url) != *prefix)
            return 0;
    return 1;
}

/** 1 for an absolute http or https URL with a plain host, printable ASCII only and no user info. */
static inline int oglib_url_is_safe(const char* url)
{
    const char* p;
    size_t length = 0;

    if (!url)
        return 0;

    for (; url[length]; ++length) {
        unsigned char c = (unsigned char)url[length];
        if (length >= OGLIB_URL_MAX - 1 || c <= 0x20 || c >= 0x7f || strchr("\"'`<>\\^{|}", c))
            return 0;
    }

    if (oglib_url_has_prefix(url, "https://"))
        p = url + 8;
    else if (oglib_url_has_prefix(url, "http://"))
        p = url + 7;
    else
        return 0;

    if (*p == '[') { /* IPv6 literal */
        const char* start = ++p;
        while (*p && strchr("0123456789abcdefABCDEF:.", *p))
            ++p;
        if (p == start || *p != ']')
            return 0;
        ++p;
    } else {
        if (*p == '-' || *p == '.')
            return 0;
        if (!oglib_url_host_char(*p))
            return 0;
        while (oglib_url_host_char(*p))
            ++p;
    }

    if (*p == ':') {
        long port = 0;
        const char* start = ++p;
        while (*p >= '0' && *p <= '9' && port <= 65535)
            port = port * 10 + (*p++ - '0');
        if (p == start || port > 65535)
            return 0;
    }

    return *p == '\0' || *p == '/' || *p == '?' || *p == '#';
}

/** Opens a safe link in the default browser without a shell. Returns 1 when the opener was started. */
static inline int oglib_open_url(const char* url)
{
    if (!oglib_url_is_safe(url))
        return 0;

#ifdef _WIN32
    {
        /* A safe URL has no spaces or quotes, so it stays one argument. The full path stops a planted rundll32. */
        const char* root = getenv("SystemRoot");
        char opener[512];
        if (!root || !root[0])
            return 0;
        snprintf(opener, sizeof(opener), "%s\\System32\\rundll32.exe", root);
        return _spawnl(_P_NOWAIT, opener, "rundll32.exe", "url.dll,FileProtocolHandler", url, (const char*)NULL) != -1;
    }
#else
    {
#ifdef __APPLE__
        const char* opener = "open";
#else
        const char* opener = "xdg-open";
#endif
        /* Two forks, so the game never waits for the browser and no zombie is left. */
        pid_t child = fork();
        int status = 0;
        if (child < 0)
            return 0;
        if (child == 0) {
            if (fork() == 0) {
                execlp(opener, opener, url, (char*)NULL);
                _exit(127);
            }
            _exit(0);
        }
        waitpid(child, &status, 0);
        return 1;
    }
#endif
}

#endif /* OGLIB_URL_H */
