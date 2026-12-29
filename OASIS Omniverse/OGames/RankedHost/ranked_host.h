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

typedef enum
{
	OW_ODOOM = 1,
	OW_OQUAKE = 2
} ow_game;
typedef struct
{
	const char *avatar, *clan;
	int			team;
} ow_seat;
typedef struct
{
	const char *life;
	int			killer, victim; /* zero-based seat index, -1 for environment / monster */
	const char *monster;		/* engine class name, NULL for player victim */
	int64_t		at;
} ow_death;
typedef struct
{
	ow_game			game;
	const char	   *match;
	int				ranked, replay;
	int64_t			start, end;
	const ow_seat  *seats;
	size_t			players;
	const ow_death *events;
	size_t			deaths;
} ow_round;

static int ow_uuid (const char *s)
{
	if (!s || strlen (s) != 36)
		return 0;
	for (int i = 0; i < 36; i++)
	{
		if (i == 8 || i == 13 || i == 18 || i == 23)
		{
			if (s[i] != '-')
				return 0;
		}
		else if (!strchr ("0123456789abcdefABCDEF", s[i]))
			return 0;
	}
	return 1;
}

static int ow_format_stamp (char stamp[27], int64_t ms)
{
	time_t	  seconds = (time_t)(ms / 1000);
	struct tm utc;
	if (ms <= 0 || (int64_t)seconds != ms / 1000)
		return 0;
#ifdef _WIN32
	if (gmtime_s (&utc, &seconds))
		return 0;
#else
	if (!gmtime_r (&seconds, &utc))
		return 0;
#endif
	return snprintf (
			   stamp, 27, "\"%04d-%02d-%02dT%02d:%02d:%02d.%03dZ\"", utc.tm_year + 1900, utc.tm_mon + 1, utc.tm_mday, utc.tm_hour, utc.tm_min, utc.tm_sec,
			   (int)(ms % 1000)) == 26;
}

static int ow_stamp (FILE *f, int64_t ms)
{
	char stamp[27];
	return ow_format_stamp (stamp, ms) && fputs (stamp, f) != EOF;
}

static int ow_write_events (FILE *f, const ow_round *r)
{
	fprintf (f, "{\"Match\":\"%s\",\"Game\":\"%s\",\"Ranked\":true,\"Replay\":false,\"Start\":", r->match, r->game == OW_ODOOM ? "ODoom" : "OQuake");
	if (!ow_stamp (f, r->start))
		return 0;
	fputs (",\"End\":", f);
	if (!ow_stamp (f, r->end))
		return 0;
	fputs (",\"Seats\":{", f);
	for (size_t i = 0; i < r->players; i++)
	{
		const ow_seat *s = r->seats + i;
		if (!ow_uuid (s->avatar) || !ow_uuid (s->clan) || s->team < 0)
			return 0;
		fprintf (f, "%s\"%u\":{\"Avatar\":\"%s\",\"Clan\":\"%s\",\"Team\":%d}", i ? "," : "", (unsigned)i, s->avatar, s->clan, s->team);
	}
	fputs ("},\"Deaths\":[", f);
	for (size_t i = 0; i < r->deaths; i++)
	{
		const ow_death *d = r->events + i;
		if (!ow_uuid (d->life) || d->killer < -1 || d->killer >= (int)r->players || d->victim < -1 || d->victim >= (int)r->players || d->at < r->start ||
			d->at >= r->end)
			return 0;
		fprintf (f, "%s{\"Life\":\"%s\",\"Killer\":", i ? "," : "", d->life);
		if (d->killer < 0)
			fputs ("null", f);
		else
			fprintf (f, "%d", d->killer);
		if (d->victim < 0)
		{
			const char *m = d->monster;
			if (!m || !*m || strlen (m) > 128 || strspn (m, "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_-. :") != strlen (m))
				return 0;
			fprintf (f, ",\"Victim\":null,\"Monster\":\"%s\"", m);
		}
		else
		{
			if (d->monster)
				return 0;
			fprintf (f, ",\"Victim\":%d,\"Monster\":null", d->victim);
		}
		fputs (",\"At\":", f);
		if (!ow_stamp (f, d->at))
			return 0;
		fputs ("}", f);
	}
	fputs ("]}", f);
	long bytes = ftell (f);
	return !ferror (f) && bytes > 0 && bytes <= 4194304;
}

static int ow_publish (const char *dir, const char *id, const char *suffix, int (*write_record) (FILE *, const void *), const void *data)
{
	char tmp[4096], path[4096];
	int	 n = snprintf (path, sizeof path, "%s/%s.%s", dir, id, suffix);
	if (n < 0 || (size_t)n + 5 > sizeof tmp)
		return 0;
	memcpy (tmp, path, (size_t)n);
	memcpy (tmp + n, ".tmp", sizeof ".tmp");
	FILE *f = fopen (tmp, "wbx");
	if (!f)
		return 0;
	int ok = write_record (f, data) && fflush (f) == 0;
#ifdef _WIN32
	if (ok)
		ok = _commit (_fileno (f)) == 0;
#else
	if (ok)
		ok = fsync (fileno (f)) == 0;
#endif
	if (fclose (f))
		ok = 0;
#ifdef _WIN32
	if (ok && MoveFileA (tmp, path))
		return 1;
	remove (tmp);
	return 0;
#else
	ok = ok && link (tmp, path) == 0;
	remove (tmp);
	return ok;
#endif
}
static int ow_round_record (FILE *f, const void *data)
{
	return ow_write_events (f, (const ow_round *)data);
}
/* Success means queued, not scored. One publisher per match. Private directory only. */
static int ow_queue_round (const char *dir, const ow_round *r)
{
	if (!dir || !*dir || !r || r->ranked != 1 || r->replay || (r->game != OW_ODOOM && r->game != OW_OQUAKE) || !ow_uuid (r->match) || !r->seats ||
		!r->players || r->players > 65536 || (r->deaths && !r->events) || r->end <= r->start)
		return 0;
	return ow_publish (dir, r->match, "round", ow_round_record, r);
}

typedef enum
{
	OW_CELL_DEFENDED = 1,
	OW_POWERED,
	OW_ESCAPED,
	OW_BLUE_DOOR,
	OW_BLUE_OPENED,
	OW_DISPLACED
} ow_rift_step;
typedef struct
{
	ow_game		 game;
	const char	*id, *avatar;
	ow_rift_step step;
	int64_t		 start, end;
	int			 replay;
} ow_rift;

static int ow_rift_bytes (char record[320], const ow_rift *e)
{
	static const char *steps[] = {"", "CellDefended", "Powered", "Escaped", "BlueDoor", "BlueOpened", "Displaced"};
	char			   start[27], end[27];
	if (!ow_format_stamp (start, e->start) || !ow_format_stamp (end, e->end))
		return 0;
	int n = snprintf (
		record, 320, "{\"Id\":\"%s\",\"Avatar\":\"%s\",\"Game\":\"%s\",\"Step\":\"%s\",\"Started\":%s,\"Finished\":%s}", e->id, e->avatar,
		e->game == OW_ODOOM ? "ODOOM" : "OQUAKE", steps[e->step], start, end);
	return n > 0 && n < 320 ? n : 0;
}

static int ow_rift_record (FILE *f, const void *data)
{
	char record[320];
	return ow_rift_bytes (record, (const ow_rift *)data) > 0 && fputs (record, f) != EOF && !ferror (f);
}

/* Only call after the host has verified continuous defence or a map interaction. */
static int ow_valid_rift (const char *dir, const ow_rift *e)
{
	if (!dir || !*dir || !e || e->replay || !ow_uuid (e->id) || !ow_uuid (e->avatar) || e->step < OW_CELL_DEFENDED || e->step > OW_DISPLACED ||
		e->game != (e->step >= OW_BLUE_DOOR ? OW_ODOOM : OW_OQUAKE) || e->start <= 0 || e->end < e->start || e->end - e->start > 3600000 ||
		(e->step == OW_CELL_DEFENDED && e->end - e->start < 120000))
		return 0;
	return 1;
}

static inline int ow_queue_rift (const char *dir, const ow_rift *e)
{
	return ow_valid_rift (dir, e) && ow_publish (dir, e->id, "rift", ow_rift_record, e);
}

/* Host worker only. A queued file or another seat's receipt never opens a lock. */
static int ow_rift_archive_matches (const char *dir, const ow_rift *e, const char *current_avatar, const char *suffix)
{
	if (!ow_valid_rift (dir, e) || !current_avatar || strcmp (current_avatar, e->avatar))
		return 0;
	char path[4096], expected[320], actual[320];
	int	 n = snprintf (path, sizeof path, "%s/%s.rift.%s", dir, e->id, suffix);
	if (n < 0 || (size_t)n >= sizeof path)
		return 0;
	int size = ow_rift_bytes (expected, e);
	if (!size)
		return 0;
	FILE *f = fopen (path, "rb");
	if (!f)
		return 0;
	size_t count = fread (actual, 1, sizeof actual, f);
	int	   ok = feof (f) && !ferror (f) && count == (size_t)size && !memcmp (actual, expected, count);
	return fclose (f) == 0 && ok;
}

static inline int ow_rift_saved (const char *dir, const ow_rift *e, const char *current_avatar)
{
	return ow_rift_archive_matches (dir, e, current_avatar, "saved");
}

/* Delta Labs only. Keep one pending request per seat. Hand the worker a copy,
 * never a pointer to the game thread's live pending request. */
typedef struct
{
	char	 avatar[37], id[37];
	uint64_t instance, connection;
	int64_t	 utc;
} ow_delta_use;

static inline int
ow_delta_begin (ow_delta_use *use, const char *avatar, const char *id, uint64_t instance, uint64_t connection, int64_t utc, int explicit_use, int replay)
{
	const char *empty = "00000000-0000-0000-0000-000000000000";
	if (!use || use->utc || !instance || !connection || utc <= 0 || !explicit_use || replay || !ow_uuid (avatar) || !ow_uuid (id) || !strcmp (avatar, empty) ||
		!strcmp (id, empty))
		return 0;
	memcpy (use->avatar, avatar, 37);
	memcpy (use->id, id, 37);
	use->instance = instance;
	use->connection = connection;
	use->utc = utc;
	return 1;
}

typedef enum
{
	OW_DELTA_DENIED = -1,
	OW_DELTA_WAIT = 0,
	OW_DELTA_SAVED = 1
} ow_delta_result;

/* Worker only. Submit once, then poll without resending. */
static inline ow_delta_result ow_interaction_check (const char *dir, const ow_delta_use *use, ow_game game, ow_rift_step step, int submit)
{
	if (!use || !use->utc || !use->instance || !use->connection)
		return OW_DELTA_DENIED;
	ow_rift e = {game, use->id, use->avatar, step, use->utc, use->utc, 0};
	if (!ow_valid_rift (dir, &e))
		return OW_DELTA_DENIED;
	if (ow_rift_saved (dir, &e, use->avatar))
		return OW_DELTA_SAVED;
	if (ow_rift_archive_matches (dir, &e, use->avatar, "invalid") || ow_rift_archive_matches (dir, &e, use->avatar, "duplicate"))
		return OW_DELTA_DENIED;
	if (submit)
		ow_queue_rift (dir, &e);
	return OW_DELTA_WAIT;
}

static inline ow_delta_result ow_delta_check (const char *dir, const ow_delta_use *use, int submit)
{
	return ow_interaction_check (dir, use, OW_ODOOM, OW_BLUE_OPENED, submit);
}

/* Simulation thread only. Ignore old worker replies. A current, terminal
 * result consumes its pending request even if the seat is now empty. */
static inline int
ow_delta_finish (ow_delta_use *pending, const ow_delta_use *reply, ow_delta_result result, const char *avatar, uint64_t instance, uint64_t connection)
{
	if (!pending || !reply || !pending->utc || pending->utc != reply->utc || pending->instance != reply->instance || pending->connection != reply->connection ||
		strcmp (pending->id, reply->id) || strcmp (pending->avatar, reply->avatar))
		return 0;
	int current = avatar && !strcmp (avatar, pending->avatar) && pending->instance == instance && pending->connection == connection;
	if (current && result == OW_DELTA_WAIT)
		return 0;
	memset (pending, 0, sizeof *pending);
	return current && result == OW_DELTA_SAVED;
}

/* Bind these to server-owned entities only. No console command or packet
 * supplies the interaction or checkpoint. The campaign switch that consumes
 * a card and the timed defence have their own handlers above and below. */
typedef enum
{
	OW_FIT_CELL = 1,
	OW_CROSS_PORTAL,
	OW_REACH_LAB,
	OW_START_GENERATOR
} ow_trigger;
typedef struct
{
	ow_delta_use seat;
	ow_game		 game;
	ow_rift_step step;
} ow_trigger_use;

static inline int ow_trigger_begin (
	ow_trigger_use *pending, ow_game game, ow_trigger trigger, ow_rift_step confirmed, const char *avatar, const char *id, uint64_t instance,
	uint64_t connection, int64_t utc, int alive, int activated, int replay)
{
	if (!pending || !alive || !activated || replay)
		return 0;
	ow_rift_step next;
	switch (trigger)
	{
	case OW_FIT_CELL:
		if (game != OW_OQUAKE || confirmed != OW_CELL_DEFENDED)
			return 0;
		next = OW_POWERED;
		break;
	case OW_CROSS_PORTAL:
		if (game != OW_OQUAKE || confirmed != OW_POWERED)
			return 0;
		next = OW_ESCAPED;
		break;
	case OW_REACH_LAB:
		if (game != OW_ODOOM || confirmed != OW_ESCAPED)
			return 0;
		next = OW_BLUE_DOOR;
		break;
	case OW_START_GENERATOR:
		if (game != OW_ODOOM || confirmed != OW_BLUE_OPENED)
			return 0;
		next = OW_DISPLACED;
		break;
	default:
		return 0;
	}
	if (!ow_delta_begin (&pending->seat, avatar, id, instance, connection, utc, activated, replay))
		return 0;
	pending->game = game;
	pending->step = next;
	return 1;
}

static inline ow_delta_result ow_trigger_check (const char *dir, const ow_trigger_use *use, int submit)
{
	if (!use || (use->step != OW_POWERED && use->step != OW_ESCAPED && use->step != OW_BLUE_DOOR && use->step != OW_DISPLACED))
		return OW_DELTA_DENIED;
	return ow_interaction_check (dir, &use->seat, use->game, use->step, submit);
}

static inline int
ow_trigger_finish (ow_trigger_use *pending, const ow_trigger_use *reply, ow_delta_result result, const char *avatar, uint64_t instance, uint64_t connection)
{
	if (!pending || !reply || pending->game != reply->game || pending->step != reply->step)
		return 0;
	return ow_delta_finish (&pending->seat, &reply->seat, result, avatar, instance, connection);
}

/* One instance per authenticated seat. Begin only on the real cell pickup,
 * after confirming gold. Simulation time stops during a pause. No file I/O
 * on the simulation thread. Copy completed state to the publication worker. */
typedef struct
{
	char	avatar[37], event_id[37];
	int64_t pickup_utc, started_sim, last_sim, finished_utc;
	int		active;
} ow_defence;

static inline int ow_defence_begin (ow_defence *d, const char *avatar, const char *id, int64_t utc, int64_t sim, int gold_open, int replay)
{
	if (!d)
		return 0;
	memset (d, 0, sizeof *d);
	if (!ow_uuid (avatar) || !ow_uuid (id) || !gold_open || replay || utc <= 0 || sim < 0 || !strcmp (avatar, "00000000-0000-0000-0000-000000000000") ||
		!strcmp (id, "00000000-0000-0000-0000-000000000000"))
		return 0;
	memcpy (d->avatar, avatar, 37);
	memcpy (d->event_id, id, 37);
	d->pickup_utc = utc;
	d->started_sim = d->last_sim = sim;
	d->active = 1;
	return 1;
}

/* Tick each server frame. -1 means restart from pickup, 0 means ready to
 * publish exactly once, positive values are remaining simulation ms. */
static inline int ow_defence_tick (ow_defence *d, const char *seat_avatar, int64_t utc, int64_t sim, int alive, int inside, int cell_intact)
{
	if (!d || !d->active)
		return -1;
	if (!alive || !inside || !cell_intact || !seat_avatar || strcmp (seat_avatar, d->avatar) || sim < d->last_sim || sim - d->last_sim > 1000 ||
		utc < d->pickup_utc || utc - d->pickup_utc > 3600000)
	{
		d->active = 0;
		return -1;
	}
	d->last_sim = sim;
	int64_t elapsed = sim - d->started_sim;
	if (elapsed < 120000)
		return (int)(120000 - elapsed);
	if (utc - d->pickup_utc < 120000)
		return (int)(120000 - (utc - d->pickup_utc));
	d->finished_utc = utc;
	d->active = 0;
	return 0;
}

static inline int ow_publish_defence (const char *dir, const ow_defence *d)
{
	if (!d || d->active || !d->finished_utc)
		return 0;
	ow_rift event = {OW_OQUAKE, d->event_id, d->avatar, OW_CELL_DEFENDED, d->pickup_utc, d->finished_utc, 0};
	return ow_queue_rift (dir, &event);
}
#endif
