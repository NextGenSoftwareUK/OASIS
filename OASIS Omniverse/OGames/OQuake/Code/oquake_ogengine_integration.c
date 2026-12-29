/**
 * OQuake - OASIS STAR API Integration Implementation
 *
 * Integrates Quake with the OASIS STAR API so keys collected in ODOOM
 * can open doors in OQuake and vice versa and enable cross-game quests, inventory/assets/weapons/powerups, SSO & more!
 *
 * Integration Points:
 * 1. Key pickup -> add to STAR inventory (silver_key, gold_key)
 * 2. Door touch -> check local key first, then cross-game (Doom keycards)
 * 3. In-game console: "star" command (star version, star inventory, star beamin, etc.)
 */

#include "quakedef.h"
#include "oquake_ogengine_integration.h"
#include "oquake_version.h"
#include "ogengine_sync.h"
#include <stdio.h>
#include <string.h>
#include <stdlib.h>
#include <ctype.h>
#include <time.h>
#include <stdarg.h>
#ifdef _WIN32
#include <windows.h>
#else
#include <sys/stat.h>
#include <dlfcn.h>
#include <unistd.h>
#endif

/* MSVC does not support GCC __attribute__ syntax; suppress it. */
#ifdef _MSC_VER
#  define __attribute__(x)
#endif

/* Forward declaration for vkQuake draw function (MSVC treats implicit as error). */
#ifndef Draw_StringScaled
struct cb_context_s;
extern void Draw_StringScaled(struct cb_context_s* cbx, float x, float y, float scale, const char* str, const unsigned char* rgba);
#endif

// memmem fallback for MSVC / non-glibc builds. Disabled: nothing calls memmem
// any more (removed upstream in b99b4f93). Kept for reference in case it returns.
// #if defined(_MSC_VER) || !defined(__GLIBC__)
// /* memmem is GNU-specific; provide fallback for MSVC and non-GNU. */
// static inline void* OQ_memmem(const void* hay, size_t haylen, const void* needle, size_t needlelen) {
//     const unsigned char* h = (const unsigned char*)hay;
//     const unsigned char* n = (const unsigned char*)needle;
//     size_t i;
//     if (needlelen == 0) return (void*)h;
//     if (haylen < needlelen) return NULL;
//     for (i = 0; i <= haylen - needlelen; i++)
//         if (memcmp(h + i, n, needlelen) == 0) return (void*)(h + i);
//     return NULL;
// }
// #define memmem(bp, blen, s, slen) OQ_memmem(bp, blen, s, slen)
// #endif

/* OQuake overlay: 2x conchar size (ODOOM-style readability). */

#ifdef _WIN32
        #define OQ_UI_TEXT_SCALE 1.0f
#else
        #define OQ_UI_TEXT_SCALE 2.0f
#endif

#define OQ_TEXT_W_CHARS(n) ((int)((float)(n) * 8.0f * OQ_UI_TEXT_SCALE))
#define OQ_PY(px) ((int)((float)(px) * OQ_UI_TEXT_SCALE))

static void OQ_DrawStr(cb_context_t* cbx, float x, float y, const char* s) {
	Draw_StringScaled(cbx, x, y, OQ_UI_TEXT_SCALE, s, NULL);
}
static void OQ_DrawStrScale(cb_context_t* cbx, float x, float y, float scale, const char* s, const byte* rgba) {
	Draw_StringScaled(cbx, x, y, scale, s, rgba);
}
static void OQ_DrawStrCol(cb_context_t* cbx, float x, float y, const char* s, byte r, byte g, byte b) {
	byte rgba[4];
	rgba[0] = r;
	rgba[1] = g;
	rgba[2] = b;
	rgba[3] = 255;
	Draw_StringScaled(cbx, x, y, OQ_UI_TEXT_SCALE, s, rgba);
}

/* Async `star beamin` guard: wall-clock seconds (frame-based timeout broke at high FPS). Keep near HttpClient timeout. */
#define OQ_BEAMIN_ASYNC_TIMEOUT_SEC 30.0

#ifndef OGENGINE_HAS_SEND_ITEM
/* Forward declare send-item API when using an older ogengine.h. Link with updated ogengine.lib. */
ogengine_result_t ogengine_send_item_to_avatar(const char* target_username_or_avatar_id, const char* item_name, int quantity, const char* item_id);
ogengine_result_t ogengine_send_item_to_clan(const char* clan_name_or_target, const char* item_name, int quantity, const char* item_id);
#endif

/* Mandatory native exports are linked from the matching OGEngineClient import library. */
#include "oglib.h"
#include "oglib_edge.h"

#ifdef OQUAKE_DRAW_STRING_COLORED
/* Optional: engine provides Draw_StringColored(cbx, x, y, palette_index, str) so quest tracker title can use a different text colour. */
extern void Draw_StringColored(cb_context_t* cbx, float x, float y, int palette_index, const char* str);
#ifndef OQUAKE_QUEST_TRACKER_TITLE_PALETTE
#define OQUAKE_QUEST_TRACKER_TITLE_PALETTE 216  /* Quake palette index for gold/yellow title */
#endif
#endif

/* Forward declare callbacks so they can be used before their definitions. */
static void OQ_OnSendItemDone(void* user_data);
static void OQ_SaveStarConfigToFiles(void);
static void OQ_PickupLog(const char* fmt, ...);
static void OQ_StarDebugLog(const char* fmt, ...);
static int OQ_SelectPersistableObjectiveId(const char* quest_id, const char* preferred_id, char* out_id, size_t out_size);
static qboolean g_star_debug_logging = false;

/* OGLib provides oglib_str_contains_nocase — alias for call-site compat. */
#define OQ_ContainsNoCase(h, n) oglib_str_contains_nocase(h, n)

/* Cross-game canonical ids (Doom / beam-in rows). Quake uses legacy display names when *adding*; helpers below still match these when reading. */
#define OQ_OASIS_MEGAHEALTH       "OASIS.MegaHealth"
#define OQ_OASIS_MEGAHEALTH_ARMOR "OASIS.MegaHealthArmor"
#define OQ_OASIS_QUAD_DAMAGE      "OASIS.QuadDamage"
#define OQ_OASIS_INVULN           "OASIS.Invulnerability"
#define OQ_OASIS_ENV_SUIT         "OASIS.EnvironmentSuit"
#define OQ_OASIS_RING_SHADOWS     "OASIS.RingShadows"
/* Player-visible STAR row names for Quake-native pickups (inventory overlay). */
#define OQ_QUAKE_NAME_MEGAHEALTH          "Megahealth"
#define OQ_QUAKE_NAME_QUAD_DAMAGE         "Quad Damage"
#define OQ_QUAKE_NAME_PENTAGRAM           "Pentagram of Protection"
#define OQ_QUAKE_NAME_BIOSUIT             "Biosuit"
#define OQ_QUAKE_NAME_RING_OF_SHADOWS     "Ring of Shadows"

static int OQ_IsOasisMegaHealthArmorName(const char* n) {
    return n && OQ_ContainsNoCase(n, "OASIS.MegaHealthArmor");
}
/** Mega-health row only (Quake megahealth or Doom soul-equivalent), not megasphere combo. */
static int OQ_IsMegaHealthStyleInventoryName(const char* n) {
    if (!n || OQ_IsOasisMegaHealthArmorName(n)) return 0;
    if (OQ_ContainsNoCase(n, "OASIS.MegaHealth")) return 1;
    if (OQ_ContainsNoCase(n, "Megahealth")) return 1;
    return 0;
}
static int OQ_IsOasisCanonicalPowerupInventoryName(const char* name) {
    if (!name || !OQ_ContainsNoCase(name, "OASIS.")) return 0;
    return OQ_ContainsNoCase(name, "MegaHealth") || OQ_ContainsNoCase(name, "QuadDamage")
        || OQ_ContainsNoCase(name, "Invulnerability") || OQ_ContainsNoCase(name, "EnvironmentSuit")
        || OQ_ContainsNoCase(name, "RingShadows");
}

/** Called from sync worker after each ogengine_add_item; logs result to console only when star debug is on. */
static void OQ_AddItemLogCb(const char* item_name, int success, const char* error_message, void* user_data) {
    (void)user_data;
    if (!g_star_debug_logging)
        return;
    if (success)
        Con_Printf("OQuake: add_item '%s' succeeded.\n", item_name ? item_name : "(null)");
    else
        Con_Printf("OQuake: add_item '%s' failed: %s\n", item_name ? item_name : "(null)", error_message && error_message[0] ? error_message : "unknown error");
}

static ogengine_config_t g_star_config;
static oglib_edge_settings_t g_edge_settings = OGLIB_EDGE_SETTINGS_DEFAULT;
static ogengine_edge_status_t g_edge_status;
static int g_star_initialized = 0;
/* The sync pump runs on the game thread. Only one door request can own a reply. */
static struct {
    int pending, approved, silver, echo;
    char target[256], map[256], player[64];
} oq_door;
/** 1 only after user has run "star beamin" and it succeeded (or async auth callback). Used to gate mint/add so we do not mint shells/shotgun etc. at startup before beamin. */
static int g_star_beamed_in = 0;
static cvar_t oq_practice = {"oquake_hud_practice", "0", CVAR_ARCHIVE};
static double oq_run_end;
static int oq_kills;
/** Obsolete: was used to avoid calling ogengine_refresh_avatar_xp() twice; now we only call ogengine_refresh_avatar_profile() on beam-in. */
static int g_star_refresh_xp_called_this_session = 0;
/** Set by STAR API callback when profile refresh (XP + active quest/objective) completes. Main thread reads this in OQuake_STAR_PollItems and restores tracker + invalidates quest cache. */
/* Static storage is zero-initialized on both scalar C11 and Windows atomics. */
static atomic_uint32_t g_star_profile_loaded_pending;
static atomic_uint32_t g_star_profile_error_pending;
/** True when async SSO auth was started (star beamin); cleared when OQ_OnAuthDone runs or timeout. Used to show timeout error if callback never fires. */
static int g_star_async_auth_pending = 0;
/* Wall-clock start for async beamin; do not use frame counts (high FPS caused ~7s false timeouts). */
static double g_star_async_auth_start_realtime = 0;
/** Set when we showed timeout; ignore the next OQ_OnAuthDone (late callback from the timed-out attempt) and allow retry. */
static int g_star_auth_timed_out = 0;
static int g_star_console_registered = 0;
static char g_star_username[64] = {0};
static char g_json_config_path[512] = {0};
/* Persisted session for restore on next launch (loaded/saved from oasisstar.json). JWT not logged. */
static char g_oq_saved_username[128] = {0};
static char g_oq_saved_jwt[2048] = {0};
static char g_oq_saved_refresh_token[2048] = {0};
/* Frames until we re-apply oasisstar.json (so mint etc. override config.cfg). Set in Init when json path found. */
static int g_oq_reapply_json_frames = -1;
/* Last pickup synced to STAR (for star lastpickup). */
static char g_star_last_pickup_name[256] = {0};
static char g_star_last_pickup_desc[512] = {0};
static char g_star_last_pickup_type[64] = {0};
static qboolean g_star_has_last_pickup = false;

/* Cross-game beam-in: map other title's STAR ammo (and optional weapons on ODOOM) once per session after inventory loads. */
#define OQ_CROSS_PAIR_MAX 32
typedef struct { char from[96]; char to[96]; } oq_cross_pair_t;
static oq_cross_pair_t g_oq_doom_ammo_to_quake[OQ_CROSS_PAIR_MAX];
static int g_oq_doom_ammo_to_quake_n;
static oq_cross_pair_t g_oq_quake_ammo_to_doom[OQ_CROSS_PAIR_MAX];
static int g_oq_quake_ammo_to_doom_n;
static oq_cross_pair_t g_oq_doom_weapon_to_quake[OQ_CROSS_PAIR_MAX];
static int g_oq_doom_weapon_to_quake_n;
static oq_cross_pair_t g_oq_quake_weapon_to_doom[OQ_CROSS_PAIR_MAX];
static int g_oq_quake_weapon_to_doom_n;
static int g_oq_cross_game_beam_transfer_done = 0;
static int g_oq_cross_game_logged_done_skip = 0;
static int g_oq_cross_empty_inventory_wait_frames = 0;
/** After cross-game `give N` (vkQuake Host_Give_f), skip STAR sync for weapon bit gains for a few frames (avoids duplicate Quake weapon rows). */
static int g_oq_cross_grant_suppress_weapon_star = 0;
/** After cross-game ammo (`give s|n|r|c` or client cl.stats in DM), skip STAR ammo stat deltas for a few frames (avoids duplicate ammo rows). */
static int g_oq_cross_grant_suppress_ammo_star = 0;

/* vkQuake client.h: signon 0..SIGNONS-1 until server stream is complete; cl.stats/items not stable for deltas. */
#ifndef OQ_VKQUAKE_SIGNONS
#define OQ_VKQUAKE_SIGNONS 4
#endif

/* key binding helpers from keys.c; key_message, key_console, key_menu are enum constants from keys.h */
extern char *keybindings[MAX_KEYS];
extern qboolean keydown[MAX_KEYS];
extern int Key_StringToKeynum(const char *str);
extern void Key_SetBinding(int keynum, const char *binding);
extern void Key_ClearStates(void);
/* key_dest is keydest_t and declared in keys.h (included via quakedef.h); do not redeclare here */

cvar_t oasis_star_anorak_face = {"oasis_star_anorak_face", "0", 0}; /* Runtime state - not archived */
cvar_t oasis_star_beam_face = {"oasis_star_beam_face", "1", CVAR_ARCHIVE};
cvar_t oquake_star_config_file = {"oquake_star_config_file", "json", CVAR_ARCHIVE}; /* "json" or "cfg" - which config file to use */
cvar_t oquake_ogengine_url = {"oquake_ogengine_url", "https://oasisweb4.com/api/star", CVAR_ARCHIVE};
cvar_t oquake_oasis_api_url = {"oquake_oasis_api_url", "https://oasisweb4.com", CVAR_ARCHIVE};
/* "remote" = HTTP WEB5/WEB4 (default). "native" = in-process OASIS (requires star_api built with HyperDrive; default DLL fails init with clear error). */
cvar_t oquake_star_transport = {"oquake_star_transport", "remote", CVAR_ARCHIVE};
cvar_t oquake_oasis_dna_path = {"oquake_oasis_dna_path", "", CVAR_ARCHIVE};
cvar_t oquake_star_username = {"oquake_star_username", "", 0};
cvar_t oquake_star_password = {"oquake_star_password", "", 0};
cvar_t oquake_ogengine_key = {"oquake_ogengine_key", "", 0};
cvar_t oquake_star_avatar_id = {"oquake_star_avatar_id", "", 0};
/* Stack (1) = each pickup adds to quantity; Unlock (0) = one per type. Ammo always stacks. Default 1. */
cvar_t oquake_star_stack_armor = {"oquake_star_stack_armor", "1", CVAR_ARCHIVE};
cvar_t oquake_star_stack_weapons = {"oquake_star_stack_weapons", "1", CVAR_ARCHIVE};
cvar_t oquake_star_stack_powerups = {"oquake_star_stack_powerups", "1", CVAR_ARCHIVE};
cvar_t oquake_star_stack_keys = {"oquake_star_stack_keys", "1", CVAR_ARCHIVE};
cvar_t oquake_star_stack_sigils = {"oquake_star_stack_sigils", "1", CVAR_ARCHIVE};
/* Mint NFT when collecting: 1 = on, 0 = off. Not CVAR_ARCHIVE so oasisstar.json wins over config.cfg. */
cvar_t oquake_star_mint_weapons = {"oquake_star_mint_weapons", "0", 0};
cvar_t oquake_star_mint_armor = {"oquake_star_mint_armor", "0", 0};
cvar_t oquake_star_mint_powerups = {"oquake_star_mint_powerups", "0", 0};
cvar_t oquake_star_mint_keys = {"oquake_star_mint_keys", "0", 0};
cvar_t oquake_star_nft_provider = {"oquake_star_nft_provider", "SolanaOASIS", 0};
cvar_t oquake_star_send_to_address_after_minting = {"oquake_star_send_to_address_after_minting", "", 0};
/* Max health/armor when using items from inventory (from oasisstar.json). Default 100 (Quake standard). */
cvar_t oquake_star_max_health = {"oquake_star_max_health", "100", 0};
cvar_t oquake_star_max_armor = {"oquake_star_max_armor", "100", 0};
/* 1 = allow pickup when at max: take into STAR and remove from floor (like ODOOM). 0 = original Quake: at max cannot pick up, item stays on floor. JSON: "always_allow_pickup_if_max". */
cvar_t oquake_star_always_allow_pickup_if_max = {"oquake_star_always_allow_pickup_if_max", "1", 0};
/* 1 = always add to STAR even when engine uses it (player gets both). 0 = only add when at max (or when always_allow_pickup_if_max and at max). When 1, overrides always_allow_pickup_if_max. JSON: "always_add_items_to_inventory". */
cvar_t oquake_star_always_add_items_to_inventory = {"oquake_star_always_add_items_to_inventory", "0", 0};
/* 0 = below max: send to STAR inventory only (don't let engine apply). 1 = standard: below max let engine use. At max always use always_allow_pickup_if_max. JSON: "use_health_on_pickup". */
cvar_t oquake_star_use_health_on_pickup = {"oquake_star_use_health_on_pickup", "0", 0};
cvar_t oquake_star_use_armor_on_pickup = {"oquake_star_use_armor_on_pickup", "0", 0};
cvar_t oquake_star_use_powerup_on_pickup = {"oquake_star_use_powerup_on_pickup", "0", 0};
/* HUD toggles (same idea as ODOOM odoom_hud_show_xp / odoom_hud_show_beamed); X / B edge-triggered in draw path. */
cvar_t oquake_hud_show_xp = {"oquake_hud_show_xp", "1", CVAR_ARCHIVE};
cvar_t oquake_hud_show_beamed = {"oquake_hud_show_beamed", "1", CVAR_ARCHIVE};
/* 1 = console + ogengine_log cross-game beam transfer diagnostics (set oquake_star_cross_game_log 1). */
cvar_t oquake_star_cross_game_log = {"oquake_star_cross_game_log", "0", CVAR_ARCHIVE};

enum {
    OQ_TAB_KEYS = 0,
    OQ_TAB_POWERUPS = 1,
    OQ_TAB_WEAPONS = 2,
    OQ_TAB_AMMO = 3,
    OQ_TAB_ARMOR = 4,
    OQ_TAB_ITEMS = 5,
    OQ_TAB_MONSTERS = 6,
    OQ_TAB_COUNT = 7
};

/* Quake monster table: engine name(s), config key, display name, XP, isBoss. Display names from https://quake.fandom.com/wiki/Monster_(Q1). Config key = mint_monster_oquake_* in oasisstar.json. */
typedef struct oquake_monster_entry_s {
    const char* engine_name;  /* primary engine/class name */
    const char* config_key;
    const char* display_name;
    int xp;
    int is_boss;
} oquake_monster_entry_t;

static const oquake_monster_entry_t OQUAKE_MONSTERS[] = {
    { "monster_dog",       "oquake_dog",       "Rottweiler",    15, 0 },
    { "monster_zombie",    "oquake_zombie",    "Zombie",        20, 0 },
    { "monster_fish",      "oquake_fish",      "Rotfish",       30, 0 },
    { "monster_grunt",     "oquake_grunt",     "Grunt",         25, 0 },
    { "monster_army",      "oquake_grunt",     "Grunt",         25, 0 },  /* Quake progs use monster_army for soldier */
    { "monster_ogre",      "oquake_ogre",      "Ogre",          70, 0 },
    { "monster_enforcer",  "oquake_enforcer",  "Enforcer",      60, 0 },
    { "monster_demon",     "oquake_demon",     "Fiend",         40, 0 },
    { "monster_fiend",     "oquake_demon",     "Fiend",         40, 0 },
    { "monster_shambler",  "oquake_shambler",  "Shambler",    200, 1 },
    { "monster_demon1",    "oquake_shambler",  "Shambler",    200, 1 },   /* alternate classname for Shambler */
    { "monster_spawn",     "oquake_spawn",     "Spawn",        100, 0 },
    { "monster_knight",    "oquake_knight",    "Knight",        80, 0 },
    { "monster_wizard",    "oquake_scrag",     "Scrag",         60, 0 },  /* flying creature; classname wizard */
    { "monster_shub",      "oquake_shub",      "Shub-Niggurath", 500, 1 },
    { "shub_niggurath",    "oquake_shub",      "Shub-Niggurath", 500, 1 },
    { NULL, NULL, NULL, 0, 0 }
};

#define OQ_MONSTER_COUNT ((int)(sizeof(OQUAKE_MONSTERS) / sizeof(OQUAKE_MONSTERS[0])) - 1)

/* Per-monster mint flag: 1 = mint NFT when killed. Index = OQUAKE_MONSTERS index. Default 1. */
static int g_oq_mint_monster_flags[32];
#define OQ_MONSTER_FLAGS_MAX ((int)(sizeof(g_oq_mint_monster_flags) / sizeof(g_oq_mint_monster_flags[0])))

#define OQ_MAX_INVENTORY_ITEMS 256
#define OQ_MAX_OVERLAY_ROWS 8
#define OQ_SEND_TARGET_MAX 63
#define OQ_GROUP_LABEL_MAX 96

typedef struct oquake_inventory_entry_s {
    char name[256];
    char description[512];
    char item_type[64];
    char id[64];  /* STAR inventory item Guid (empty for local-only entries) */
    char game_source[64];  /* e.g. ODOOM, OQUAKE - for display (ODOOM)/(OQUAKE) */
    char nft_id[128];  /* when set, show [NFT] prefix in overlay (persists after reload / from API) */
    char geo_nft_id[128]; /* when set, show [GEONFT] independently of functional category */
    int quantity;  /* from API (stack size); use for display so reload shows correct total */
} oquake_inventory_entry_t;

static oquake_inventory_entry_t g_inventory_entries[OQ_MAX_INVENTORY_ITEMS];
static int g_inventory_count = 0;

/* All sync, local delta array, and cache merge are done in the C# client. OQuake only calls ogengine_queue_add_item on pickup and ogengine_get_inventory to load. */
static int g_inventory_active_tab = OQ_TAB_KEYS;
static qboolean g_inventory_open = false;
static double g_inventory_last_refresh = 0.0;
/* Callback runs on C# thread pool; main thread reads these. Use volatile so main thread sees updates (avoids hang/crash on some platforms). */
static volatile int g_inventory_refresh_pending = 0;  /* set when operation_callback(OGENGINE_OP_GET_INVENTORY) fires */
static volatile int g_inventory_requested = 0;        /* 1 after request_inventory_in_background until callback fires (show Loading...) */
static char g_inventory_status[128] = "STAR inventory unavailable.";
static int g_inventory_selected_row = 0;
static int g_inventory_scroll_row = 0;

static qboolean g_inventory_key_was_down[MAX_KEYS];
static char g_inventory_send_target[OQ_SEND_TARGET_MAX + 1];
static int g_inventory_send_button = 0; /* 0=Send, 1=Cancel */
static int g_inventory_send_quantity = 1;
enum {
    OQ_SEND_POPUP_NONE = 0,
    OQ_SEND_POPUP_AVATAR = 1,
    OQ_SEND_POPUP_CLAN = 2
};
static int g_inventory_send_popup = OQ_SEND_POPUP_NONE;
#if 0
static unsigned int g_inventory_event_seq = 0;
#endif
static qboolean g_inventory_popup_input_captured __attribute__((unused)) = false;
static qboolean g_inventory_send_bindings_captured = false;
static char g_inventory_saved_up_bind[128] __attribute__((unused));
static char g_inventory_saved_down_bind[128] __attribute__((unused));
static char g_inventory_saved_left_bind[128] __attribute__((unused));
static char g_inventory_saved_right_bind[128] __attribute__((unused));
static char g_inventory_saved_all_binds[MAX_KEYS][128];
/* Pending use-item from overlay (E key): applied in callback after async use completes so inventory refresh shows correct qty/removal. */
static char g_oq_use_pending_name[256];
static char g_oq_use_pending_type[64];
static char g_oq_use_pending_description[512];
/* When we apply health/armor from overlay (use-item), set these so OnStatsChangedEx does not re-add the same item (sync/refresh would otherwise add +1 again). */
static double g_oq_health_applied_from_overlay_time = 0.0;
static double g_oq_armor_applied_from_overlay_time = 0.0;
/* Toast message at top center (like ODOOM): show when C/F at max or use from overlay at max. Frames ~175 = ~5 sec at 35 fps. */
#define OQ_TOAST_FRAMES_DEFAULT 175
static char g_oq_toast_message[256] = "";
static int g_oq_toast_frames = 0;
/* Quest popup (Q key), same as ODOOM: filter by status, Start (Not Started) or Set tracker (In Progress). */
static qboolean g_quest_popup_open = false;
static qboolean g_quest_key_was_down = false;
static qboolean g_inventory_i_key_was_down = false;
/* Detect quest list refetch / filter change so selection index is re-aligned to tracker (ODOOM-style; avoids highlight drift without Enter idx_below). */
static unsigned s_oq_quest_list_layout_sig_prev;
static int s_oq_quest_sel_idx_for_sig = -1;
static char s_oq_quest_sel_id_for_sig[64];

int OQuake_STAR_IsQuestPopupOpen(void)
{
    return g_quest_popup_open ? 1 : 0;
}

int OQuake_STAR_IsInventoryPopupOpen(void)
{
    return g_inventory_open ? 1 : 0;
}

#define OQ_QUEST_MAX 64
#define OQ_LINKS_MAX 16   /* max prereq or sub-quest IDs per quest */
#define OQ_OBJ_MAX 16    /* max objectives per quest */

/** Quest panel height: same clamps for key handling and draw (matches ODOOM single max-row source). */
static int OQ_QuestPopupPanelQh(void)
{
#ifdef _WIN32
    int qh = q_min(glheight - 24, 450);
    if (qh < 210)
        qh = 210;
#else
    int qh = q_min(glheight - 24, 900);
    if (qh < 420)
        qh = 420;
#endif
    return qh;
}

/** Visible quest rows in left list; OQ_PY(96) must match header+toggles+table header space used in draw (was mixed with raw 96, causing scroll/highlight drift). */
static int OQ_QuestPopupListMaxRowsForQh(int qh)
{
    int row_h = OQ_PY(12);
    int max_r = (qh - OQ_PY(96)) / row_h;
    if (max_r < 6)
        max_r = 6;
    if (max_r > OQ_QUEST_MAX)
        max_r = OQ_QUEST_MAX;
    return max_r;
}
static int g_quest_filter_not_started = 1;
static int g_quest_filter_in_progress = 1;
static int g_quest_filter_completed = 1;
static int g_quest_selected_index = 0;
static int g_quest_scroll = 0;
#define OQ_QUEST_FOCUS_MAIN 0
#define OQ_QUEST_FOCUS_PREREQ 1
#define OQ_QUEST_FOCUS_OBJECTIVES 2
#define OQ_QUEST_FOCUS_SUBQUEST 3
static int g_quest_focus = OQ_QUEST_FOCUS_MAIN;
static int g_quest_prereq_selected = 0;
static int g_quest_prereq_scroll = 0;
static int g_quest_objectives_selected = 0;
static int g_quest_objectives_scroll = 0;
static int g_quest_subquest_selected = 0;
static int g_quest_subquest_scroll = 0;
static char g_quest_tracker_id[64] = "";
static char g_quest_tracker_name[128] = "";  /* Display name for HUD tracker. */
static int g_quest_tracker_objective_index = 0;  /* 0..n-1 = single obj, n = All, n+1 = Hide. O cycles when popup closed. */
static int g_quest_tracker_show = 1;            /* 0 = hide (when cycle on Hide). */
static char g_quest_tracker_active_objective_id[64] = "";  /* Enter on objective in popup sets this; highlighted green. */
static int g_quest_tracker_active_display_index = -1;  /* Index of active objective for green in All view; -1 = use API first-incomplete. */
/* Cached objective count for O key cycle when API returns empty (avoids reverting to on/off toggle). */
static int g_quest_tracker_last_n_obj = 0;
static char g_quest_tracker_last_n_obj_id[64] = "";
/** Set when an objective was just completed (key pickup or console); next tracker draw requests cache refresh and clears stale fallback. */
static int g_quest_tracker_needs_refresh = 0;
static int g_quest_popup_sync_to_tracker = 0;  /* 1 = when popup opens, sync left-list selection to tracked quest once list is ready */
static int g_quest_popup_sync_objective_once = 0;  /* 1 = sync right-panel objective selection to tracked objective once (when panel shows tracked quest) */
static int g_quest_popup_suppress_enter_frames = 0;  /* kept at 0; Enter is no longer gated on this counter */
static char g_quest_status_message[80] = "";  /* Bottom-right status (e.g. "Starting quest..."). */
static int g_quest_status_frames = 0;
static char g_quest_start_pending_id[64] = "";  /* When set, "Starting quest..." stays until list shows this quest as InProgress (or timeout). */
/* When non-empty, left list shows children (objectives+sub-quests) of this quest; Escape clears. */
static char g_quest_drill_parent_id[64] = "";
/* C = use health, F = use armor (like ODOOM); polled in draw path so they work regardless of config bindings. */
static qboolean g_c_key_was_down = false;
static qboolean g_f_key_was_down = false;
static int star_initialized(void);
static int OQ_ItemMatchesTab(const oquake_inventory_entry_t* item, int tab);
static void OQ_RefreshInventoryCache(void);
static void OQ_RefreshOverlayFromClient(void);
static void OQ_ClampSelection(int filtered_count);
static void OQ_OnUseItemFromOverlayDone(void* user_data);
static void OQ_SetToastMessage(const char* msg);
static void OQ_UseHealth_f(void);
static void OQ_UseArmor_f(void);
static void OQ_ApplyBeamFacePreference(void);

enum {
    OQ_GROUP_MODE_COUNT = 0,
    OQ_GROUP_MODE_SUM = 1
};

/** Returns 1 if mint is on for this item_type, 0 otherwise. Used for async pickup. */
static int OQ_DoMintForItemType(const char* item_type)
{
    if (!item_type || !item_type[0]) return 0;
    if (strstr(item_type, "Key") || !strcmp(item_type, "KeyItem"))
        return (atoi(oquake_star_mint_keys.string) != 0);
    if (strstr(item_type, "Weapon") || !strcmp(item_type, "Weapon"))
        return (atoi(oquake_star_mint_weapons.string) != 0);
    if (strstr(item_type, "Armor") || !strcmp(item_type, "Armor"))
        return (atoi(oquake_star_mint_armor.string) != 0);
    if (strstr(item_type, "Powerup") || strstr(item_type, "Artifact") || !strcmp(item_type, "Powerup"))
        return (atoi(oquake_star_mint_powerups.string) != 0);
    return 0;
}

/* Minimal hooks: C# client does all heavy lifting. Queue pickup-with-mint (mint then add) or queue add_item only. */
static int OQ_AddInventoryUnlockIfMissing(const char* item_name, const char* description, const char* item_type)
{
    if (!item_name || !item_name[0]) return 0;
    const char* provider = oquake_star_nft_provider.string;
    if (!provider || !provider[0]) provider = "SolanaOASIS";
    const char* send_to_addr = oquake_star_send_to_address_after_minting.string;
    if (send_to_addr && !send_to_addr[0]) send_to_addr = NULL;
    int do_mint = OQ_DoMintForItemType(item_type);
    if (do_mint)
        ogengine_queue_pickup_with_mint(item_name, description ? description : "", "Quake", item_type ? item_type : "Item", 1, provider, send_to_addr, 1);
    else
        ogengine_queue_add_item(item_name, description ? description : "", "Quake", item_type ? item_type : "Item", NULL, 1, 1);
    return 1;
}
static int OQ_AddInventoryEvent(const char* item_prefix, const char* description, const char* item_type)
{
    int delta = 1;
    if (!item_prefix || !item_prefix[0]) return 0;
    if (description && strchr(description, '+')) {
        const char* p = strrchr(description, '+');
        if (p && p[1] && isdigit((unsigned char)p[1]))
            delta = atoi(p + 1);
    }
    if (delta < 1) delta = 1;
    const char* provider = oquake_star_nft_provider.string;
    if (!provider || !provider[0]) provider = "SolanaOASIS";
    const char* send_to_addr = oquake_star_send_to_address_after_minting.string;
    if (send_to_addr && !send_to_addr[0]) send_to_addr = NULL;
    int do_mint = OQ_DoMintForItemType(item_type);
    if (do_mint)
        ogengine_queue_pickup_with_mint(item_prefix, description ? description : "", "Quake", item_type ? item_type : "Item", 1, provider, send_to_addr, delta);
    else
        ogengine_queue_add_item(item_prefix, description ? description : "", "Quake", item_type ? item_type : "Item", NULL, delta, 1);
    return 1;
}

static qboolean OQ_KeyPressed(int key)
{
    if (key < 0 || key >= MAX_KEYS)
        return false;
    if (keydown[key] && !g_inventory_key_was_down[key]) {
        g_inventory_key_was_down[key] = true;
        return true;
    }
    if (!keydown[key])
        g_inventory_key_was_down[key] = false;
    return false;
}

/** Rising edge on main or keypad Enter (quest popup). Uses keynums from quakedef.h — avoids Key_StringToKeynum("enter") drift on some platforms. */
static qboolean OQ_QuestEnterRisingEdge(int k_main, int k_kp)
{
    if (k_main >= 0 && k_main < MAX_KEYS && keydown[k_main] && !g_inventory_key_was_down[k_main])
        return true;
    if (k_kp >= 0 && k_kp < MAX_KEYS && keydown[k_kp] && !g_inventory_key_was_down[k_kp])
        return true;
    return false;
}

static void OQ_QuestEnterCommit(int k_main, int k_kp)
{
    if (k_main >= 0 && k_main < MAX_KEYS && keydown[k_main])
        g_inventory_key_was_down[k_main] = true;
    if (k_kp >= 0 && k_kp < MAX_KEYS && keydown[k_kp])
        g_inventory_key_was_down[k_kp] = true;
}

static void OQ_QuestEnterReleaseTick(int k_main, int k_kp)
{
    if (k_main >= 0 && k_main < MAX_KEYS && !keydown[k_main])
        g_inventory_key_was_down[k_main] = false;
    if (k_kp >= 0 && k_kp < MAX_KEYS && !keydown[k_kp])
        g_inventory_key_was_down[k_kp] = false;
}

/** Fingerprint top-level quest buffer + counts so cache refetch / filter changes are visible (ODOOM C++ list window invalidation analogue). */
static unsigned OQ_QuestListLayoutSig(const char* buf, int buflen, int qn, int fn)
{
    unsigned h = 5381u ^ ((unsigned)qn * 257u) ^ ((unsigned)fn * 65537u);
    int i, lim;
    if (!buf || buflen <= 0)
        return h;
    lim = buflen;
    if (lim > 768)
        lim = 768;
    for (i = 0; i < lim; i++)
        h = ((h << 5) + h) + (unsigned char)buf[i];
    return h;
}

static int OQ_KeybindingReferencesCommand(int key, const char* cmd)
{
    const char* b;
    if (key < 0 || key >= MAX_KEYS || !cmd || !cmd[0])
        return 0;
    b = keybindings[key];
    if (!b || !b[0])
        return 0;
    return strstr(b, cmd) != NULL;
}

/** Shared cleanup when quest popup closes (Q, I, or leaving a map). Clears STAR flag and quest-list signature state. */
static void OQ_OnQuestPopupClosed(void)
{
    ogengine_set_quest_popup_open(0);
    g_quest_popup_suppress_enter_frames = 0;
    g_quest_status_message[0] = '\0';
    g_quest_status_frames = 0;
    g_quest_start_pending_id[0] = '\0';
    s_oq_quest_sel_idx_for_sig = -1;
    s_oq_quest_list_layout_sig_prev = 0u;
}

static int OQ_BuildFilteredIndices(int* out_indices, int max_indices)
{
    int i;
    int count = 0;
    for (i = 0; i < g_inventory_count; i++) {
        if (!OQ_ItemMatchesTab(&g_inventory_entries[i], g_inventory_active_tab))
            continue;
        if (count < max_indices)
            out_indices[count] = i;
        count++;
    }
    return count;
}

/* Return true if cvar is set to stack (1), false for unlock (0). Ammo always stacks. */
static qboolean OQ_StackArmor(void)    { return atoi(oquake_star_stack_armor.string) != 0; }
static qboolean OQ_StackWeapons(void)  { return atoi(oquake_star_stack_weapons.string) != 0; }
static qboolean OQ_StackPowerups(void) { return atoi(oquake_star_stack_powerups.string) != 0; }
static qboolean OQ_StackKeys(void)     { return atoi(oquake_star_stack_keys.string) != 0; }
static qboolean OQ_StackSigils(void)   { return atoi(oquake_star_stack_sigils.string) != 0; }

/** If description contains "(+N)", add " +N" to label BEFORE " (OQUAKE)" or " (ODOOM)" so result is e.g. "Green Armor +100 (OQUAKE)". */
static void OQ_AppendAmountFromDescription(char* label, size_t label_size, const char* description) {
    const char* p;
    char buf[32];
    int n;
    size_t len, pos, rest_len;
    char* tag;
    if (!label || label_size < 4 || !description || !description[0])
        return;
    p = strstr(description, "(+");
    if (!p || p[2] == '\0' || p[2] == ')')
        return;
    for (n = 0, p += 2; *p >= '0' && *p <= '9' && n < 10; p++)
        buf[n++] = *p;
    if (n == 0 || *p != ')')
        return;
    buf[n] = '\0';
    len = strlen(label);
    /* Insert " +N" before " (OQUAKE)" or " (ODOOM)" if already in label; otherwise append at end. */
    tag = strstr(label, " (OQUAKE)");
    if (!tag) tag = strstr(label, " (ODOOM)");
    if (tag) {
        pos = (size_t)(tag - label);
        rest_len = strlen(tag);
        if (len + 2 + (size_t)n + rest_len < label_size) {
            memmove(label + pos + 2 + (size_t)n, label + pos, rest_len + 1);
            label[pos] = ' ';
            label[pos + 1] = '+';
            memcpy(label + pos + 2, buf, (size_t)n);
        }
    } else {
        if (len + 2 + (size_t)n >= label_size)
            return;
        q_snprintf(label + len, label_size - len, " +%s", buf);
    }
}

static void OQ_AppendGameSourceTag(const oquake_inventory_entry_t* item, char* label, size_t label_size)
{
    const char* gs;
    if (!item || !label || label_size < 2)
        return;
    /* Monster items have game in the name (e.g. "Dog (OQUAKE)"); don't append again. Also skip if already present. */
    if (item->item_type[0] != '\0' && strstr(item->item_type, "Monster"))
        return;
    if (strstr(label, " (OQUAKE)") || strstr(label, " (ODOOM)"))
        return;
    gs = item->game_source;
    if (!gs || !gs[0])
        return;
    if (strstr(gs, "Doom") || strstr(gs, "ODOOM") || strstr(gs, "doom"))
        q_strlcat(label, " (ODOOM)", label_size);
    else if (strstr(gs, "Quake") || strstr(gs, "OQUAKE") || strstr(gs, "quake"))
        q_strlcat(label, " (OQUAKE)", label_size);
}

/** 1 if this item type shows a quantity (stackable); 0 = count. */
static int OQ_IsStackableType(const char* name)
{
    return name && (
        !strcmp(name, "Shells") || !strcmp(name, "Nails") || !strcmp(name, "Rockets") || !strcmp(name, "Cells") ||
        !strcmp(name, "Green Armor") || !strcmp(name, "Yellow Armor") || !strcmp(name, "Red Armor") || !strcmp(name, "Health") ||
        !strcmp(name, "Silver Key") || !strcmp(name, "Gold Key"));
}

/** Fill label, mode and value (available qty) for one inventory entry. Value comes from client (API + pending merged in C#). */
static void OQ_GetGroupedDisplayInfo(const oquake_inventory_entry_t* item, char* label, size_t label_size, int* mode, int* out_value)
{
    if (mode) *mode = OQ_GROUP_MODE_COUNT;
    if (out_value) *out_value = 1;
    if (!item) return;
    if (label && label_size > 0) {
        if (item->geo_nft_id[0] != '\0')
            q_snprintf(label, label_size, "[GEONFT] %s", item->name);
        else if (item->nft_id[0] != '\0')
            q_snprintf(label, label_size, "[NFT] %s", item->name);
        else
            q_strlcpy(label, item->name, label_size);
        OQ_AppendAmountFromDescription(label, label_size, item->description);
        OQ_AppendGameSourceTag(item, label, label_size);
    }
    if (mode) *mode = OQ_IsStackableType(item->name) ? OQ_GROUP_MODE_SUM : OQ_GROUP_MODE_COUNT;
    if (out_value) *out_value = (item->quantity > 0 ? item->quantity : 1);
    if (out_value && *out_value < 1) *out_value = 1;
}

/* ----- One row per item type; value from client (API + pending merged in C#). ----- */
static int OQ_BuildGroupedRows(
    int* out_rep_indices, char out_labels[][OQ_GROUP_LABEL_MAX], int* out_modes, int* out_values, qboolean* out_pending, int max_rows)
{
    int filtered_indices[OQ_MAX_INVENTORY_ITEMS];
    int filtered_count = OQ_BuildFilteredIndices(filtered_indices, OQ_MAX_INVENTORY_ITEMS);
    int group_count = 0;
    int i;

    for (i = 0; i < filtered_count && group_count < max_rows; i++) {
        int item_idx = filtered_indices[i];
        const oquake_inventory_entry_t* ent = &g_inventory_entries[item_idx];
        int display_qty = ent->quantity > 0 ? ent->quantity : 1;
        if (display_qty < 1) display_qty = 1;

        out_rep_indices[group_count] = item_idx;
        if (ent->geo_nft_id[0] != '\0')
            q_snprintf(out_labels[group_count], OQ_GROUP_LABEL_MAX, "[GEONFT] %s", ent->name);
        else if (ent->nft_id[0] != '\0')
            q_snprintf(out_labels[group_count], OQ_GROUP_LABEL_MAX, "[NFT] %s", ent->name);
        else
            q_strlcpy(out_labels[group_count], ent->name, OQ_GROUP_LABEL_MAX);
        OQ_AppendAmountFromDescription(out_labels[group_count], OQ_GROUP_LABEL_MAX, ent->description);
        OQ_AppendGameSourceTag(ent, out_labels[group_count], OQ_GROUP_LABEL_MAX);
        out_modes[group_count] = OQ_IsStackableType(ent->name) ? OQ_GROUP_MODE_SUM : OQ_GROUP_MODE_COUNT;
        out_values[group_count] = display_qty;
        out_pending[group_count] = false; /* Client manages pending; no per-row indicator in engine */
        group_count++;
    }
    return group_count;
}

static int OQ_GetSelectedGroupInfo(int* out_rep_index, int* out_mode, int* out_value, char* out_label, size_t out_label_size)
{
    int rep_indices[OQ_MAX_INVENTORY_ITEMS];
    char labels[OQ_MAX_INVENTORY_ITEMS][OQ_GROUP_LABEL_MAX];
    int modes[OQ_MAX_INVENTORY_ITEMS];
    int values[OQ_MAX_INVENTORY_ITEMS];
    qboolean pending[OQ_MAX_INVENTORY_ITEMS];
    int grouped_count = OQ_BuildGroupedRows(rep_indices, labels, modes, values, pending, OQ_MAX_INVENTORY_ITEMS);

    OQ_ClampSelection(grouped_count);
    if (grouped_count <= 0)
        return 0;

    if (out_rep_index)
        *out_rep_index = rep_indices[g_inventory_selected_row];
    if (out_mode)
        *out_mode = modes[g_inventory_selected_row];
    if (out_value)
        *out_value = values[g_inventory_selected_row];
    if (out_label && out_label_size > 0)
        q_strlcpy(out_label, labels[g_inventory_selected_row], out_label_size);

    return 1;
}

/** Inventory/quest popups: movement is blocked in vkQuake cl_input.c (OQuake patch) without touching keybindings — same model as ODOOM + VKQUAKE_OQUAKE_INTEGRATION.md. Stripping WASD here caused first-load / empty-restore dead keys on Linux. Send-to-avatar popup still clears binds via OQ_UpdateSendPopupBindingCapture. */
static void OQ_UpdatePopupInputCapture(void)
{
}

static void OQ_UpdateSendPopupBindingCapture(void)
{
    int k;
    if (g_inventory_send_popup != OQ_SEND_POPUP_NONE) {
        if (!g_inventory_send_bindings_captured) {
            for (k = 0; k < MAX_KEYS; k++) {
                q_strlcpy(
                    g_inventory_saved_all_binds[k],
                    keybindings[k] ? keybindings[k] : "",
                    sizeof(g_inventory_saved_all_binds[k]));
                Key_SetBinding(k, "");
            }
            Key_ClearStates();
            g_inventory_send_bindings_captured = true;
        }
    } else if (g_inventory_send_bindings_captured) {
        for (k = 0; k < MAX_KEYS; k++)
            Key_SetBinding(k, g_inventory_saved_all_binds[k]);
        Key_ClearStates();
        g_inventory_send_bindings_captured = false;
    }
}

static void OQ_ClampSelection(int filtered_count)
{
    int max_scroll;
    if (filtered_count <= 0) {
        g_inventory_selected_row = 0;
        g_inventory_scroll_row = 0;
        return;
    }

    if (g_inventory_selected_row < 0)
        g_inventory_selected_row = 0;
    if (g_inventory_selected_row >= filtered_count)
        g_inventory_selected_row = filtered_count - 1;

    if (g_inventory_scroll_row > g_inventory_selected_row)
        g_inventory_scroll_row = g_inventory_selected_row;
    if (g_inventory_selected_row >= g_inventory_scroll_row + OQ_MAX_OVERLAY_ROWS)
        g_inventory_scroll_row = g_inventory_selected_row - OQ_MAX_OVERLAY_ROWS + 1;

    if (g_inventory_scroll_row < 0)
        g_inventory_scroll_row = 0;

    max_scroll = filtered_count > OQ_MAX_OVERLAY_ROWS ? filtered_count - OQ_MAX_OVERLAY_ROWS : 0;
    if (g_inventory_scroll_row > max_scroll)
        g_inventory_scroll_row = max_scroll;
}

static oquake_inventory_entry_t* OQ_GetSelectedItem(void)
{
    int rep_index = -1;
    if (!OQ_GetSelectedGroupInfo(&rep_index, NULL, NULL, NULL, 0))
        return NULL;
    return &g_inventory_entries[rep_index];
}

static void OQ_OpenSendPopup(int popup_mode)
{
    int mode = OQ_GROUP_MODE_COUNT;
    int value = 1;
    if (!OQ_GetSelectedItem()) {
        q_strlcpy(g_inventory_status, "No item selected.", sizeof(g_inventory_status));
        return;
    }
    OQ_GetSelectedGroupInfo(NULL, &mode, &value, NULL, 0);
    g_inventory_send_popup = popup_mode;
    g_inventory_send_target[0] = 0;
    g_inventory_send_button = 0;
    g_inventory_send_quantity = 1;
    if (mode != OQ_GROUP_MODE_COUNT || value < 1)
        g_inventory_send_quantity = 1;
}

static void OQ_SendSelectedItem(void)
{
    oquake_inventory_entry_t* item = OQ_GetSelectedItem();
    const char* send_kind;
    int mode = OQ_GROUP_MODE_COUNT;
    int available = 1;
    int qty = 1;
    if (!item) {
        q_strlcpy(g_inventory_status, "No item selected.", sizeof(g_inventory_status));
        return;
    }
    if (!g_inventory_send_target[0]) {
        q_strlcpy(g_inventory_status, "Enter a destination first.", sizeof(g_inventory_status));
        return;
    }

    send_kind = (g_inventory_send_popup == OQ_SEND_POPUP_CLAN) ? "clan" : "avatar";
    (void)send_kind; /* reserved for future log/API */
    OQ_GetSelectedGroupInfo(NULL, &mode, &available, NULL, 0);
    if (mode != OQ_GROUP_MODE_COUNT)
        available = 1;
    if (available < 1)
        available = 1;
    qty = g_inventory_send_quantity;
    if (qty < 1)
        qty = 1;
    if (qty > available)
        qty = available;

    {
        const char* item_id = (item->id[0] != '\0') ? (const char*)item->id : NULL;
        if (ogengine_sync_send_item_in_progress()) {
            q_strlcpy(g_inventory_status, "Send already in progress.", sizeof(g_inventory_status));
        } else {
            ogengine_sync_send_item_start(g_inventory_send_target, item->name, qty,
                (g_inventory_send_popup == OQ_SEND_POPUP_CLAN) ? 1 : 0, item_id, OQ_OnSendItemDone, NULL);
            q_strlcpy(g_inventory_status, "Sending...", sizeof(g_inventory_status));
        }
    }
    g_inventory_send_popup = OQ_SEND_POPUP_NONE;
}

/** Parse amount from description e.g. "Health (+25)" or "Green Armor (+100)". Returns -1 if not found. */
static int OQ_ParseAmountFromDescription(const char* desc) {
    const char* p;
    if (!desc || !desc[0]) return -1;
    p = strstr(desc, "(+");
    if (!p || p[2] == '\0') return -1;
    if (!isdigit((unsigned char)p[2])) return -1;
    return atoi(p + 2);
}

/** Returns 1 if using this health/armor item would exceed max (or already at max). Sets toast message. Uses description "(+X)" for amount when present. */
static int OQ_WouldUseExceedMax(const char* name, const char* type, const char* description, const char** toast_msg) {
    int max_h = 100, max_a = 100;
    int cur_h, cur_a;
    int amount_from_desc;
    *toast_msg = NULL;
    if (oquake_star_max_health.string && oquake_star_max_health.string[0] && atoi(oquake_star_max_health.string) > 0)
        max_h = atoi(oquake_star_max_health.string);
    if (oquake_star_max_armor.string && oquake_star_max_armor.string[0] && atoi(oquake_star_max_armor.string) > 0)
        max_a = atoi(oquake_star_max_armor.string);
    cur_h = cl.stats[STAT_HEALTH];
    cur_a = cl.stats[STAT_ARMOR];
    amount_from_desc = OQ_ParseAmountFromDescription(description);
    /* Doom megasphere equivalent: +200 HP and +200 armor in one STAR row */
    if (OQ_IsOasisMegaHealthArmorName(name) && type && OQ_ContainsNoCase(type, "powerup")) {
        const int dh = 200, da = 200;
        if (cur_h >= max_h) { *toast_msg = "You cannot use this because you are already at max health."; return 1; }
        if (cur_h + dh > max_h) { *toast_msg = "You cannot use this because you are already at max health."; return 1; }
        if (cur_a >= max_a) { *toast_msg = "You cannot use this because you are already at max armor."; return 1; }
        if (cur_a + da > max_a) { *toast_msg = "You cannot use this because you are already at max armor."; return 1; }
        return 0;
    }
    {
        int is_health = type && (OQ_ContainsNoCase(type, "health") || OQ_ContainsNoCase(type, "powerup"));
        int is_health_item = name && (OQ_IsMegaHealthStyleInventoryName(name) || OQ_ContainsNoCase(name, "Health") || OQ_ContainsNoCase(name, "Stimpack"));
        if (is_health && is_health_item) {
            int amount = (amount_from_desc >= 0) ? amount_from_desc : (OQ_ContainsNoCase(name, "Mega") ? 100 : (OQ_ContainsNoCase(name, "Stimpack") ? 10 : 25));
            if (cur_h >= max_h) { *toast_msg = "You cannot use this because you are already at max health."; return 1; }
            if (cur_h + amount > max_h) { *toast_msg = "You cannot use this because you are already at max health."; return 1; }
        }
    }
    {
        int is_armor = type && (OQ_ContainsNoCase(type, "armor") || (name && OQ_ContainsNoCase(name, "Armor")));
        if (is_armor) {
            int amount = (amount_from_desc >= 0) ? amount_from_desc : ((name && (OQ_ContainsNoCase(name, "Red") || OQ_ContainsNoCase(name, "Mega"))) ? 200 : 100);
            if (cur_a >= max_a) { *toast_msg = "You cannot use this because you are already at max armor."; return 1; }
            if (cur_a + amount > max_a) { *toast_msg = "You cannot use this because you are already at max armor."; return 1; }
        }
    }
    return 0;
}

/** Apply health or armor to local player after use-item (cap at max from config). Uses description "(+X)" for amount when present. */
static void OQ_ApplyHealthOrArmor(const char* name, const char* type, const char* description) {
    int max_h = 100, max_a = 100;
    int amount;
    int amount_from_desc = OQ_ParseAmountFromDescription(description);
    if (oquake_star_max_health.string && oquake_star_max_health.string[0] && atoi(oquake_star_max_health.string) > 0)
        max_h = atoi(oquake_star_max_health.string);
    if (oquake_star_max_armor.string && oquake_star_max_armor.string[0] && atoi(oquake_star_max_armor.string) > 0)
        max_a = atoi(oquake_star_max_armor.string);
    if (OQ_IsOasisMegaHealthArmorName(name)) {
        const int dh = 200, da = 200;
        cl.stats[STAT_HEALTH] += dh;
        if (cl.stats[STAT_HEALTH] > max_h) cl.stats[STAT_HEALTH] = max_h;
        cl.stats[STAT_ARMOR] += da;
        if (cl.stats[STAT_ARMOR] > max_a) cl.stats[STAT_ARMOR] = max_a;
        g_oq_health_applied_from_overlay_time = realtime;
        g_oq_armor_applied_from_overlay_time = realtime;
        return;
    }
    {
        int is_health = type && (OQ_ContainsNoCase(type, "health") || OQ_ContainsNoCase(type, "powerup"));
        int is_health_item = name && (OQ_IsMegaHealthStyleInventoryName(name) || OQ_ContainsNoCase(name, "Health") || OQ_ContainsNoCase(name, "Stimpack"));
        if (is_health && is_health_item) {
            amount = (amount_from_desc >= 0) ? amount_from_desc : (OQ_ContainsNoCase(name, "Mega") ? 100 : (OQ_ContainsNoCase(name, "Stimpack") ? 10 : 25));
            cl.stats[STAT_HEALTH] += amount;
            if (cl.stats[STAT_HEALTH] > max_h) cl.stats[STAT_HEALTH] = max_h;
            g_oq_health_applied_from_overlay_time = realtime;
        }
    }
    {
        int is_armor = (type && OQ_ContainsNoCase(type, "armor")) || (name && OQ_ContainsNoCase(name, "Armor"));
        if (is_armor) {
            amount = (amount_from_desc >= 0) ? amount_from_desc : ((name && (OQ_ContainsNoCase(name, "Red") || OQ_ContainsNoCase(name, "Mega"))) ? 200 : 100);
            cl.stats[STAT_ARMOR] += amount;
            if (cl.stats[STAT_ARMOR] > max_a) cl.stats[STAT_ARMOR] = max_a;
            g_oq_armor_applied_from_overlay_time = realtime;
        }
    }
}

/** Called from main thread by ogengine_sync_pump() when use-item from overlay (E key) completes. Apply health/armor and refresh so qty/removal is correct (like ODOOM). */
static void OQ_OnUseItemFromOverlayDone(void* user_data) {
    int success = 0;
    char err_buf[384] = {0};
    (void)user_data;
    if (!ogengine_sync_use_item_get_result(&success, err_buf, sizeof(err_buf)))
        return;
    OQ_StarDebugLog("UseItem callback: success=%d name='%s' err='%s'", success, g_oq_use_pending_name, err_buf[0] ? err_buf : "(none)");
    if (success && g_oq_use_pending_name[0] != '\0') {
        OQ_ApplyHealthOrArmor(g_oq_use_pending_name, g_oq_use_pending_type, g_oq_use_pending_description);
        q_snprintf(g_inventory_status, sizeof(g_inventory_status), "Used item: %s", g_oq_use_pending_name);
        OQ_StarDebugLog("UseItem: applied to player, refreshing overlay");
    } else if (!success && err_buf[0])
        q_snprintf(g_inventory_status, sizeof(g_inventory_status), "Use failed: %s", err_buf);
    g_oq_use_pending_name[0] = '\0';
    g_oq_use_pending_type[0] = '\0';
    g_oq_use_pending_description[0] = '\0';
    if (success)
        OQ_RefreshOverlayFromClient();
}

static void OQ_UseSelectedItem(void)
{
    const char* toast_msg = NULL;
    oquake_inventory_entry_t* item = OQ_GetSelectedItem();
    if (!item) {
        q_strlcpy(g_inventory_status, "No item selected.", sizeof(g_inventory_status));
        return;
    }
    /* Keys: no effect from inventory (only on doors). Same as ODOOM. */
    if (OQ_ItemMatchesTab(item, OQ_TAB_KEYS)) {
        q_strlcpy(g_inventory_status, "Keys can only be used on doors.", sizeof(g_inventory_status));
        return;
    }
    /* Ammo: no effect from inventory. Same as ODOOM. */
    if (OQ_ItemMatchesTab(item, OQ_TAB_AMMO)) {
        q_strlcpy(g_inventory_status, "Ammo cannot be used from inventory.", sizeof(g_inventory_status));
        return;
    }
    /* Weapons: switch in game (we cannot switch from C; show message). Do not consume. */
    if (OQ_ItemMatchesTab(item, OQ_TAB_WEAPONS)) {
        q_strlcpy(g_inventory_status, "Select this weapon in game (number keys).", sizeof(g_inventory_status));
        return;
    }
    /* Health/Armor: check max first; toast if already at max, else use and apply. Use description "(+X)" for amount. */
    if (OQ_WouldUseExceedMax(item->name, item->item_type, item->description, &toast_msg)) {
        OQ_SetToastMessage(toast_msg ? toast_msg : "You cannot use this because you are already at max health or armor.");
        if (toast_msg)
            q_strlcpy(g_inventory_status, toast_msg, sizeof(g_inventory_status));
        return;
    }
    if (ogengine_sync_use_item_in_progress()) {
        q_strlcpy(g_inventory_status, "Use in progress...", sizeof(g_inventory_status));
        OQ_StarDebugLog("UseItem (E key): blocked (use already in progress)");
        return;
    }
    q_strlcpy(g_oq_use_pending_name, item->name, sizeof(g_oq_use_pending_name));
    q_strlcpy(g_oq_use_pending_type, item->item_type, sizeof(g_oq_use_pending_type));
    q_strlcpy(g_oq_use_pending_description, item->description, sizeof(g_oq_use_pending_description));
    OQ_StarDebugLog("UseItem (E key): starting async name='%s' type='%s' context=inventory_overlay", item->name, item->item_type[0] ? item->item_type : "");
    ogengine_sync_use_item_start(item->name, "inventory_overlay", OQ_OnUseItemFromOverlayDone, NULL);
    q_snprintf(g_inventory_status, sizeof(g_inventory_status), "Using: %s...", item->name);
}

/** First health item in g_inventory_entries (Health, Megahealth, or Stimpack). Returns NULL if none. */
static const oquake_inventory_entry_t* OQ_FindFirstHealthEntry(void) {
    int i;
    for (i = 0; i < g_inventory_count; i++) {
        const oquake_inventory_entry_t* e = &g_inventory_entries[i];
        if (OQ_ItemMatchesTab(e, OQ_TAB_POWERUPS) && e->name[0] && (OQ_IsMegaHealthStyleInventoryName(e->name) || OQ_IsOasisMegaHealthArmorName(e->name) || OQ_ContainsNoCase(e->name, "Health") || OQ_ContainsNoCase(e->name, "Stimpack")))
            return e;
        if (e->item_type[0] && OQ_ContainsNoCase(e->item_type, "health"))
            return e;
        if (e->name[0] && (OQ_ContainsNoCase(e->name, "Health") || OQ_ContainsNoCase(e->name, "Stimpack")) && !OQ_ItemMatchesTab(e, OQ_TAB_ARMOR))
            return e;
    }
    return NULL;
}

/** First armor item in g_inventory_entries. Returns NULL if none. */
static const oquake_inventory_entry_t* OQ_FindFirstArmorEntry(void) {
    int i;
    for (i = 0; i < g_inventory_count; i++) {
        if (OQ_ItemMatchesTab(&g_inventory_entries[i], OQ_TAB_ARMOR))
            return &g_inventory_entries[i];
    }
    return NULL;
}

/** Set toast message for on-screen display (like ODOOM). Shows at top center for ~3 seconds. */
static void OQ_SetToastMessage(const char* msg) {
    if (!msg || !msg[0]) return;
    q_strlcpy(g_oq_toast_message, msg, sizeof(g_oq_toast_message));
    g_oq_toast_frames = OQ_TOAST_FRAMES_DEFAULT;
}

static void oasis_open_url(const char *url)
{
    char command[512];
    int status;
    if (!url || !url[0]) return;
#ifdef _WIN32
    snprintf(command, sizeof(command), "start \"\" \"%s\"", url);
#elif defined(__APPLE__)
    snprintf(command, sizeof(command), "open \"%s\"", url);
#else
    snprintf(command, sizeof(command), "xdg-open \"%s\" &", url);
#endif
    status = system(command);
    if (status != 0)
        Con_Printf("OQuake: opening browser failed (status %d).\n", status);
}

static void OQ_UseHealth_f(void) {
    const char* toast_msg = NULL;
    OQ_StarDebugLog("UseHealth (C key): invoked");
    if (!g_star_initialized) { Con_Printf("STAR not initialized. Use star beamin.\n"); OQ_StarDebugLog("UseHealth: skip (not initialized)"); return; }
    if (ogengine_sync_use_item_in_progress()) { Con_Printf("Use in progress...\n"); OQ_StarDebugLog("UseHealth: skip (use in progress)"); return; }
    OQ_RefreshOverlayFromClient();
    const oquake_inventory_entry_t* item = OQ_FindFirstHealthEntry();
    if (!item) { Con_Printf("No health item in STAR inventory.\n"); OQ_StarDebugLog("UseHealth: no health item found (g_inventory_count=%d)", g_inventory_count); return; }
    if (OQ_WouldUseExceedMax(item->name, item->item_type, item->description, &toast_msg)) {
        OQ_SetToastMessage(toast_msg ? toast_msg : "You cannot use this because you are already at max health.");
        Con_Printf("%s\n", toast_msg ? toast_msg : "Already at max health.");
        OQ_StarDebugLog("UseHealth: blocked (would exceed max) msg='%s'", toast_msg ? toast_msg : "");
        return;
    }
    q_strlcpy(g_oq_use_pending_name, item->name, sizeof(g_oq_use_pending_name));
    q_strlcpy(g_oq_use_pending_type, item->item_type, sizeof(g_oq_use_pending_type));
    q_strlcpy(g_oq_use_pending_description, item->description, sizeof(g_oq_use_pending_description));
    OQ_StarDebugLog("UseHealth: starting async name='%s' context=oquake_use_health", item->name);
    ogengine_sync_use_item_start(item->name, "oquake_use_health", OQ_OnUseItemFromOverlayDone, NULL);
    Con_Printf("Using: %s...\n", item->name);
}

static void OQ_UseArmor_f(void) {
    const char* toast_msg = NULL;
    OQ_StarDebugLog("UseArmor (F key): invoked");
    if (!g_star_initialized) { Con_Printf("STAR not initialized. Use star beamin.\n"); OQ_StarDebugLog("UseArmor: skip (not initialized)"); return; }
    if (ogengine_sync_use_item_in_progress()) { Con_Printf("Use in progress...\n"); OQ_StarDebugLog("UseArmor: skip (use in progress)"); return; }
    OQ_RefreshOverlayFromClient();
    const oquake_inventory_entry_t* item = OQ_FindFirstArmorEntry();
    if (!item) { Con_Printf("No armor item in STAR inventory.\n"); OQ_StarDebugLog("UseArmor: no armor item found (g_inventory_count=%d)", g_inventory_count); return; }
    if (OQ_WouldUseExceedMax(item->name, item->item_type, item->description, &toast_msg)) {
        OQ_SetToastMessage(toast_msg ? toast_msg : "You cannot use this because you are already at max armor.");
        Con_Printf("%s\n", toast_msg ? toast_msg : "Already at max armor.");
        OQ_StarDebugLog("UseArmor: blocked (would exceed max) msg='%s'", toast_msg ? toast_msg : "");
        return;
    }
    q_strlcpy(g_oq_use_pending_name, item->name, sizeof(g_oq_use_pending_name));
    q_strlcpy(g_oq_use_pending_type, item->item_type, sizeof(g_oq_use_pending_type));
    q_strlcpy(g_oq_use_pending_description, item->description, sizeof(g_oq_use_pending_description));
    OQ_StarDebugLog("UseArmor: starting async name='%s' context=oquake_use_armor", item->name);
    ogengine_sync_use_item_start(item->name, "oquake_use_armor", OQ_OnUseItemFromOverlayDone, NULL);
    Con_Printf("Using: %s...\n", item->name);
}

static void OQ_HandleSendPopupTyping(void)
{
    int len = (int)strlen(g_inventory_send_target);
    int c;
    if (OQ_KeyPressed(K_BACKSPACE) || OQ_KeyPressed(K_DEL)) {
        if (len > 0)
            g_inventory_send_target[len - 1] = 0;
    }

    for (c = 'a'; c <= 'z'; c++) {
        if (OQ_KeyPressed(c) || OQ_KeyPressed(toupper(c))) {
            if (len < OQ_SEND_TARGET_MAX) {
                g_inventory_send_target[len] = (char)c;
                g_inventory_send_target[len + 1] = 0;
                len++;
            }
        }
    }
    for (c = '0'; c <= '9'; c++) {
        if (OQ_KeyPressed(c)) {
            if (len < OQ_SEND_TARGET_MAX) {
                g_inventory_send_target[len] = (char)c;
                g_inventory_send_target[len + 1] = 0;
                len++;
            }
        }
    }
    if (OQ_KeyPressed(' ') && len < OQ_SEND_TARGET_MAX) {
        g_inventory_send_target[len] = ' ';
        g_inventory_send_target[len + 1] = 0;
        len++;
    }
    if ((OQ_KeyPressed('_') || OQ_KeyPressed('-') || OQ_KeyPressed('.')) && len < OQ_SEND_TARGET_MAX) {
        if (keydown['_'])
            g_inventory_send_target[len] = '_';
        else if (keydown['-'])
            g_inventory_send_target[len] = '-';
        else
            g_inventory_send_target[len] = '.';
        g_inventory_send_target[len + 1] = 0;
    }
}

static const char* OQ_TabShortName(int tab) {
    switch (tab) {
        case OQ_TAB_KEYS: return "Keys";
        case OQ_TAB_POWERUPS: return "Power Ups";
        case OQ_TAB_WEAPONS: return "Weapons";
        case OQ_TAB_AMMO: return "Ammo";
        case OQ_TAB_ARMOR: return "Armor";
        case OQ_TAB_ITEMS: return "Items";
        case OQ_TAB_MONSTERS: return "Monsters";
        default: return "Items";
    }
}

static int OQ_ItemMatchesTab(const oquake_inventory_entry_t* item, int tab) {
    const char* type = item ? item->item_type : NULL;
    const char* name = item ? item->name : NULL;
    /* API may return "KeyItem" or different casing; match type and name case-insensitively so API items show in correct tab. */
    int is_key = OQ_ContainsNoCase(type, "key") || (name && OQ_ContainsNoCase(name, "key"));
    int is_powerup = OQ_ContainsNoCase(type, "powerup") || (name && (OQ_IsOasisCanonicalPowerupInventoryName(name) || OQ_ContainsNoCase(name, "Megahealth") || OQ_ContainsNoCase(name, "Ring") || OQ_ContainsNoCase(name, "Pentagram") || OQ_ContainsNoCase(name, "Biosuit") || OQ_ContainsNoCase(name, "Quad")));
    int is_monster = OQ_ContainsNoCase(type, "monster");
    /* Name heuristics must not match Doom monsters ShotgunGuy / ChaingunGuy (substring Shotgun/Chaingun). Monster rows must never match Weapons tab. */
    int is_weapon = !is_monster
        && (OQ_ContainsNoCase(type, "weapon")
            || (name && !OQ_ContainsNoCase(name, "Guy")
                && (OQ_ContainsNoCase(name, "Shotgun") || OQ_ContainsNoCase(name, "Chaingun") || OQ_ContainsNoCase(name, "Nailgun")
                    || OQ_ContainsNoCase(name, "Launcher") || OQ_ContainsNoCase(name, "Lightning"))));
    int is_ammo = OQ_ContainsNoCase(type, "ammo") || (name && (OQ_ContainsNoCase(name, "Shells") || OQ_ContainsNoCase(name, "Nails") || OQ_ContainsNoCase(name, "Rockets") || OQ_ContainsNoCase(name, "Cells")));
    int is_armor = OQ_ContainsNoCase(type, "armor") || (name && OQ_ContainsNoCase(name, "Armor"));

    switch (tab) {
        case OQ_TAB_KEYS: return is_key;
        case OQ_TAB_POWERUPS: return is_powerup;
        case OQ_TAB_WEAPONS: return is_weapon;
        case OQ_TAB_AMMO: return is_ammo;
        case OQ_TAB_ARMOR: return is_armor;
        case OQ_TAB_ITEMS: return !is_key && !is_powerup && !is_weapon && !is_ammo && !is_armor && !is_monster;
        case OQ_TAB_MONSTERS: return is_monster;
        default: return !is_key && !is_powerup && !is_weapon && !is_ammo && !is_armor && !is_monster;
    }
}

static int OQ_IsMockAnorakCredentials(const char* username, const char* password) {
    if (!username || !password)
        return 0;
    if (strcmp(password, "test!") != 0)
        return 0;
    return q_strcasecmp(username, "anorak") == 0 || q_strcasecmp(username, "avatar") == 0;
}

/* 1 if current user is dellams or anorak (for add, pickup keycard, bossnft, deploynft). */
static qboolean OQ_AllowPrivilegedCommands(void) {
    const char* u = g_star_username[0] ? g_star_username : (oquake_star_username.string && oquake_star_username.string[0] ? oquake_star_username.string : "");
    if (!u || !u[0]) return false;
    return (q_strcasecmp(u, "dellams") == 0 || q_strcasecmp(u, "anorak") == 0);
}

static void OQ_ResetCrossGameBeamTransferState(void);

/** Called from main thread by ogengine_sync_pump() when auth completes. */
static void OQ_OnAuthDone(void* user_data) {
    int success = 0;
    char username[64] = {0};
    char avatar_id[64] = {0};
    char error_msg[256] = {0};
    (void)user_data;
    if (g_star_auth_timed_out) {
        g_star_auth_timed_out = 0;
        (void)ogengine_sync_auth_get_result(&success, username, sizeof(username), avatar_id, sizeof(avatar_id), error_msg, sizeof(error_msg));
        return;  /* Late callback from timed-out attempt; drain result and ignore so retry already allowed */
    }
    if (!ogengine_sync_auth_get_result(&success, username, sizeof(username), avatar_id, sizeof(avatar_id), error_msg, sizeof(error_msg)))
        return;
    char jwt_buf[2048] = {0};
    ogengine_sync_auth_get_result_jwt(jwt_buf, sizeof(jwt_buf));
    g_star_async_auth_pending = 0;
    if (success) {
        ogengine_log_to_file("[OQuake] Beamin: auth OK (async callback); loading profile");
        /* Persist JWT from auth result so oasisstar.json has jwt_token for autobeamin (avoids relying on get_current_jwt export). */
        if (jwt_buf[0])
            q_strlcpy(g_oq_saved_jwt, jwt_buf, sizeof(g_oq_saved_jwt));
        g_star_initialized = 1;
        q_strlcpy(g_star_username, username, sizeof(g_star_username));
        Cvar_Set("oquake_star_username", username);
        if (avatar_id[0]) {
            Cvar_Set("oquake_star_avatar_id", avatar_id);
            g_star_config.avatar_id = oquake_star_avatar_id.string;
            Con_Printf("Avatar ID: %s\n", avatar_id);
        } else {
            Con_Printf("Warning: Could not get avatar ID: %s\n", error_msg[0] ? error_msg : "Unknown error");
        }
        OQ_ApplyBeamFacePreference();
        /* Obsolete: ogengine_refresh_avatar_xp() redundant with ogengine_refresh_avatar_profile() which does same GET and also loads quest/objective + callback. */
        // if (!g_star_refresh_xp_called_this_session) {
        //     g_star_refresh_xp_called_this_session = 1;
        //     ogengine_refresh_avatar_xp();
        // }
        /* Load avatar (XP + active quest/objective) and restore tracker state. */
        ogengine_refresh_avatar_profile();
        ogengine_log_to_file("[OQuake] Beamin (auth callback): profile refresh started");
        {
            char qid[64] = {0};
            char oid[64] = {0};
            if (ogengine_get_active_quest_id(qid, sizeof(qid)) && qid[0]) {
                q_strlcpy(g_quest_tracker_id, qid, sizeof(g_quest_tracker_id));
                g_quest_tracker_name[0] = '\0';  /* Filled when quest list loads */
                g_quest_tracker_show = 1;
            }
            if (ogengine_get_active_objective_id(oid, sizeof(oid)) && oid[0])
                q_strlcpy(g_quest_tracker_active_objective_id, oid, sizeof(g_quest_tracker_active_objective_id));
        }
        g_star_beamed_in = 1;
        OQ_ResetCrossGameBeamTransferState();
        g_inventory_last_refresh = 0.0;
        /* Persist session to oasisstar.json immediately so we stay logged in after restart (or if game crashes before exit). */
        OQ_SaveStarConfigToFiles();
        Con_Printf("Logged in (beamin). Cross-game assets enabled.\n");
    } else {
        const char* msg = error_msg[0] ? error_msg : "Unknown error";
        {
            char logb[384];
            q_snprintf(logb, sizeof(logb), "[OQuake] Beamin: auth failed (async): %s", msg);
            ogengine_log_to_file(logb);
        }
        Con_Printf("Beam-in failed: %s\n", msg);
        {
            char toast_buf[256];
            q_snprintf(toast_buf, sizeof(toast_buf), "Beam-in failed: %s", msg);
            OQ_SetToastMessage(toast_buf);
        }
    }
}

/** Operation callback: only treat as "profile loaded" when operation_type is OGENGINE_OP_PROFILE_LOADED. Log only ProfileLoaded to file (not GET_INVENTORY failures) to avoid spam. */
static void OQ_StarApiOperationCallback(ogengine_result_t result, int operation_type, void* user_data) {
    (void)user_data;
    if (operation_type == OGENGINE_OP_PROFILE_LOADED) {
        char buf[160];
        q_snprintf(buf, sizeof(buf), "[OQuake] STAR API operation_callback result=%d op=%d (%s)", (int)result, operation_type, result == OGENGINE_SUCCESS ? "Success" : "other");
        ogengine_log_to_file(buf);
    }
    if (operation_type == OGENGINE_OP_PROFILE_LOADED && result == OGENGINE_SUCCESS)
        Atomic_StoreUInt32(&g_star_profile_loaded_pending, 1);
    if (operation_type == OGENGINE_OP_PROFILE_LOADED && result != OGENGINE_SUCCESS) {
        Atomic_StoreUInt32(&g_star_profile_error_pending, 1);
    }
    if (operation_type == OGENGINE_OP_GET_INVENTORY) {
        ogengine_item_list_t* list = NULL;
        const char* err_msg = NULL;
        if (result == OGENGINE_SUCCESS)
            ogengine_get_inventory(&list);
        else if (result == OGENGINE_ERROR_NOT_INITIALIZED)
            err_msg = "Not initialized";
        else
            err_msg = ogengine_get_last_error();
        ogengine_sync_inventory_deliver_result(list, result, err_msg);
        g_inventory_requested = 0;
        g_inventory_refresh_pending = 1;
    }
}

/** Called from main thread by ogengine_sync_pump() when send-item completes. */
static void OQ_OnSendItemDone(void* user_data) {
    int success = 0;
    char err_buf[384] = {0};
    (void)user_data;
    if (!ogengine_sync_send_item_get_result(&success, err_buf, sizeof(err_buf)))
        return;
    if (success) {
        q_strlcpy(g_inventory_status, "Item sent.", sizeof(g_inventory_status));
        Con_Printf("OQuake: Item sent.\n");
        OQ_RefreshOverlayFromClient(); /* Client updated cache; one get_inventory to refresh overlay. */
    } else {
        q_snprintf(g_inventory_status, sizeof(g_inventory_status), "Send failed: %s", err_buf[0] ? err_buf : "Unknown error");
        Con_Printf("OQuake: Send failed: %s\n", err_buf[0] ? err_buf : "Unknown error");
    }
}

static void OQ_CheckAuthenticationComplete(void) {
    if (!g_star_initialized)
        return;
    ogengine_sync_pump();
}

static void OQ_CheckInventoryRefreshComplete(void) {
    if (!g_star_initialized)
        return;
    ogengine_sync_pump();
}

/** Refresh overlay: non-blocking. If inventory callback already fired (g_inventory_refresh_pending), apply cache to overlay. Otherwise request in background only once (when not already requested); keep existing list while loading. */
static void OQ_RefreshOverlayFromClient(void) {
    if (g_inventory_refresh_pending) {
        ogengine_item_list_t* list = NULL;
        g_inventory_refresh_pending = 0;
        g_inventory_count = 0;
        if (ogengine_get_inventory(&list) == OGENGINE_SUCCESS && list) {
            size_t i, n = list->count;
            /* Defensive: avoid null deref or huge loop if C# returns bad data */
            if (list->items && n <= OQ_MAX_INVENTORY_ITEMS * 2) {
                for (i = 0; i < n && g_inventory_count < OQ_MAX_INVENTORY_ITEMS; i++) {
                    oquake_inventory_entry_t* dst = &g_inventory_entries[g_inventory_count];
                    const char* nm = list->items[i].name;
                    const char* desc = list->items[i].description;
                    const char* typ = list->items[i].item_type;
                    const char* id = list->items[i].id;
                    const char* src = list->items[i].game_source;
                    const char* nft = list->items[i].nft_id;
                    q_strlcpy(dst->name, nm ? nm : "", sizeof(dst->name));
                    q_strlcpy(dst->description, desc ? desc : "", sizeof(dst->description));
                    q_strlcpy(dst->item_type, typ ? typ : "", sizeof(dst->item_type));
                    q_strlcpy(dst->id, id ? id : "", sizeof(dst->id));
                    q_strlcpy(dst->game_source, src ? src : "", sizeof(dst->game_source));
                    q_strlcpy(dst->nft_id, nft ? nft : "", sizeof(dst->nft_id));
                    q_strlcpy(dst->geo_nft_id, list->items[i].geo_nft_id, sizeof(dst->geo_nft_id));
                    dst->quantity = list->items[i].quantity > 0 ? list->items[i].quantity : 1;
                    g_inventory_count++;
                }
            }
            ogengine_free_item_list(list);
        }
    } else if (!g_inventory_requested && g_inventory_count == 0) {
        /* When not beamed in: never call into C# (avoids hang on Linux). Show empty inventory and return. */
        if (!star_initialized()) {
            q_strlcpy(g_inventory_status, "Not beamed in. Use 'star beamin' to log in.", sizeof(g_inventory_status));
            g_inventory_last_refresh = realtime;
            if (ogengine_sync_send_item_in_progress())
                return;
            return;
        }
        /* No data yet (overlay just opened, and we are initialized): request once. */
        ogengine_request_inventory_in_background();
        g_inventory_requested = 1;
        q_strlcpy(g_inventory_status, "Loading...", sizeof(g_inventory_status));
    } else {
        /* Already have items or request in flight: re-read from cache so pickups (add_item merged in C#) show up. */
        ogengine_item_list_t* list = NULL;
        if (ogengine_get_inventory(&list) == OGENGINE_SUCCESS && list && list->items) {
            size_t i, n = list->count;
            if (n > OQ_MAX_INVENTORY_ITEMS * 2) n = OQ_MAX_INVENTORY_ITEMS * 2;
            g_inventory_count = 0;
            for (i = 0; i < n && g_inventory_count < OQ_MAX_INVENTORY_ITEMS; i++) {
                oquake_inventory_entry_t* dst = &g_inventory_entries[g_inventory_count];
                const char* nm = list->items[i].name;
                const char* desc = list->items[i].description;
                const char* typ = list->items[i].item_type;
                const char* id = list->items[i].id;
                const char* src = list->items[i].game_source;
                const char* nft = list->items[i].nft_id;
                q_strlcpy(dst->name, nm ? nm : "", sizeof(dst->name));
                q_strlcpy(dst->description, desc ? desc : "", sizeof(dst->description));
                q_strlcpy(dst->item_type, typ ? typ : "", sizeof(dst->item_type));
                q_strlcpy(dst->id, id ? id : "", sizeof(dst->id));
                q_strlcpy(dst->game_source, src ? src : "", sizeof(dst->game_source));
                q_strlcpy(dst->nft_id, nft ? nft : "", sizeof(dst->nft_id));
                q_strlcpy(dst->geo_nft_id, list->items[i].geo_nft_id, sizeof(dst->geo_nft_id));
                dst->quantity = list->items[i].quantity > 0 ? list->items[i].quantity : 1;
                g_inventory_count++;
            }
            ogengine_free_item_list(list);
        }
    }
    g_inventory_last_refresh = realtime;
    /* Do not overwrite status when send is in progress so "Sending..." stays visible in bottom-right. */
    if (ogengine_sync_send_item_in_progress())
        return;
    if (g_inventory_requested)
        q_strlcpy(g_inventory_status, "Loading...", sizeof(g_inventory_status));
    else if (g_inventory_count == 0)
        q_strlcpy(g_inventory_status, "STAR inventory is empty.", sizeof(g_inventory_status));
    else if (!star_initialized())
        q_snprintf(g_inventory_status, sizeof(g_inventory_status), "Local (%d items) - use STAR BEAMIN to sync", g_inventory_count);
    else
        q_snprintf(g_inventory_status, sizeof(g_inventory_status), "Synced (%d items)", g_inventory_count);
}

/** C# client flushes add_item queue in background; no sync started from Quake. */
static void OQ_StartInventorySyncIfNeeded(void) {
    /* No-op: heavy lifting (sync, local delta, multithreading) is in C# StarApiClient. */
}

/** Refresh overlay from client (get_inventory returns API + pending merged in C#). */
static void OQ_RefreshInventoryCache(void) {
    if (ogengine_sync_inventory_in_progress())
        return;
    if (ogengine_sync_auth_in_progress()) {
        q_strlcpy(g_inventory_status, "Authenticating...", sizeof(g_inventory_status));
        return;
    }
    if (!star_initialized()) {
        /* Still build display from local pending so ammo/armor show when offline. */
        OQ_RefreshOverlayFromClient();
        q_strlcpy(g_inventory_status, "Not beamed in. Use 'star beamin' to log in.", sizeof(g_inventory_status));
        return;
    }
    /* Always refresh overlay (get_inventory returns API + pending from C#). */
    OQ_RefreshOverlayFromClient();
}

static void OQ_QuestToggle_f(void) {
    g_quest_popup_open = !g_quest_popup_open;
}

static void OQ_InventoryToggle_f(void) {
    g_inventory_open = !g_inventory_open;
    if (g_inventory_open) {
        g_inventory_selected_row = 0;
        g_inventory_scroll_row = 0;
        g_inventory_send_popup = OQ_SEND_POPUP_NONE;
        OQ_UpdatePopupInputCapture();
        OQ_UpdateSendPopupBindingCapture();
        OQ_RefreshInventoryCache();
    } else {
        g_inventory_send_popup = OQ_SEND_POPUP_NONE;
        OQ_UpdateSendPopupBindingCapture();
        OQ_UpdatePopupInputCapture();
    }
}

static void OQ_InventoryPrevTab_f(void) {
    if (!g_inventory_open || g_inventory_send_popup != OQ_SEND_POPUP_NONE)
        return;
    g_inventory_active_tab--;
    if (g_inventory_active_tab < 0)
        g_inventory_active_tab = OQ_TAB_COUNT - 1;
    g_inventory_selected_row = 0;
    g_inventory_scroll_row = 0;
}

static void OQ_InventoryNextTab_f(void) {
    if (!g_inventory_open || g_inventory_send_popup != OQ_SEND_POPUP_NONE)
        return;
    g_inventory_active_tab++;
    if (g_inventory_active_tab >= OQ_TAB_COUNT)
        g_inventory_active_tab = 0;
    g_inventory_selected_row = 0;
    g_inventory_scroll_row = 0;
}

static void OQ_PollInventoryHotkeys(void) {
    int grouped_count;
    if (!g_inventory_open)
        return;
    OQ_UpdatePopupInputCapture();
    OQ_UpdateSendPopupBindingCapture();
    if (key_dest == key_message)
        return;
    if (key_dest == key_console)
        return;
    if (key_dest == key_menu)
        return;

    {
        int rep_indices[OQ_MAX_INVENTORY_ITEMS];
        char labels[OQ_MAX_INVENTORY_ITEMS][OQ_GROUP_LABEL_MAX];
        int modes[OQ_MAX_INVENTORY_ITEMS];
        int values[OQ_MAX_INVENTORY_ITEMS];
        qboolean pending[OQ_MAX_INVENTORY_ITEMS];
        grouped_count = OQ_BuildGroupedRows(rep_indices, labels, modes, values, pending, OQ_MAX_INVENTORY_ITEMS);
    }
    OQ_ClampSelection(grouped_count);

    if (g_inventory_send_popup != OQ_SEND_POPUP_NONE) {
        int mode = OQ_GROUP_MODE_COUNT;
        int available = 1;
        OQ_HandleSendPopupTyping();
        OQ_GetSelectedGroupInfo(NULL, &mode, &available, NULL, 0);
        if (mode != OQ_GROUP_MODE_COUNT)
            available = 1;
        if (available < 1)
            available = 1;
        if (g_inventory_send_quantity < 1)
            g_inventory_send_quantity = 1;
        if (g_inventory_send_quantity > available)
            g_inventory_send_quantity = available;

        if (OQ_KeyPressed(K_ESCAPE)) {
            g_inventory_send_popup = OQ_SEND_POPUP_NONE;
            OQ_UpdateSendPopupBindingCapture();
            OQ_UpdatePopupInputCapture();
            return;
        }
        if (OQ_KeyPressed(K_LEFTARROW))
            g_inventory_send_button = 0; /* Send */
        if (OQ_KeyPressed(K_RIGHTARROW))
            g_inventory_send_button = 1; /* Cancel */
        if ((OQ_KeyPressed(K_UPARROW) || OQ_KeyPressed(K_PGUP) || OQ_KeyPressed(K_MWHEELUP)) && g_inventory_send_quantity < available)
            g_inventory_send_quantity++;
        if ((OQ_KeyPressed(K_DOWNARROW) || OQ_KeyPressed(K_PGDN) || OQ_KeyPressed(K_MWHEELDOWN)) && g_inventory_send_quantity > 1)
            g_inventory_send_quantity--;

        if (OQ_KeyPressed(K_ENTER) || OQ_KeyPressed(K_KP_ENTER)) {
            if (g_inventory_send_button == 0)
                OQ_SendSelectedItem();
            else {
                g_inventory_send_popup = OQ_SEND_POPUP_NONE;
                OQ_UpdateSendPopupBindingCapture();
                OQ_UpdatePopupInputCapture();
            }
        }
        return;
    }

    if (OQ_KeyPressed(K_LEFTARROW))
        OQ_InventoryPrevTab_f();
    if (OQ_KeyPressed(K_RIGHTARROW))
        OQ_InventoryNextTab_f();

    if (OQ_KeyPressed(K_UPARROW)) {
        g_inventory_selected_row--;
        OQ_ClampSelection(grouped_count);
    }
    if (OQ_KeyPressed(K_DOWNARROW)) {
        g_inventory_selected_row++;
        OQ_ClampSelection(grouped_count);
    }

    if (OQ_KeyPressed('e') || OQ_KeyPressed('E'))
        OQ_UseSelectedItem();
    if (OQ_KeyPressed('z') || OQ_KeyPressed('Z'))
        OQ_OpenSendPopup(OQ_SEND_POPUP_AVATAR);
    if (OQ_KeyPressed('x') || OQ_KeyPressed('X'))
        OQ_OpenSendPopup(OQ_SEND_POPUP_CLAN);
}

static int star_initialized(void) {
    return g_star_initialized;
}

static const char* get_key_description(const char* key_name) {
    if (strcmp(key_name, OQUAKE_ITEM_SILVER_KEY) == 0)
        return "Silver Key - Opens silver-marked doors";
    if (strcmp(key_name, OQUAKE_ITEM_GOLD_KEY) == 0)
        return "Gold Key - Opens gold-marked doors";
    return "Key from OQuake";
}

static int OQ_ShouldUseAnorakFace(void) {
    const char* activeName = g_star_username[0] ? g_star_username : "";
    return (oasis_star_beam_face.value > 0.5f) &&
           (q_strcasecmp(activeName, "anorak") == 0 || q_strcasecmp(activeName, "avatar") == 0 ||
            q_strcasecmp(activeName, "dellams") == 0);
}

static void OQ_ApplyBeamFacePreference(void) {
    int should_show = g_star_initialized && OQ_ShouldUseAnorakFace();
    Cvar_SetValueQuick(&oasis_star_anorak_face, should_show ? 1 : 0);
}

/*-----------------------------------------------------------------------------
 * OASIS STAR Config - JSON file support (fallback if Quake config.cfg fails)
 *-----------------------------------------------------------------------------*/

/* Forward declarations */
static int OQ_LoadJsonConfig(const char *json_path);

/* Console command to reload config from JSON */
static void OQ_ReloadConfig_f(void) {
    if (g_json_config_path[0]) {
        if (OQ_LoadJsonConfig(g_json_config_path)) {
            /* Re-apply the values to API config */
            const char* config_url = oquake_ogengine_url.string;
            if (config_url && config_url[0]) {
                g_star_config.base_url = config_url;
            }
        }
    }
}

/* Helper function to find file in common locations */
static int OQ_FindConfigFile(const char *filename, char *out_path, int maxlen) {
    /* Try direct filename first (current directory / basedir) */
    FILE *test_file = fopen(filename, "r");
    if (test_file) {
        fclose(test_file);
        q_strlcpy(out_path, filename, maxlen);
        return 1;
    }
    
    const char *locations[] = {
        "build/",  /* Relative to exe if in build folder */
        "../build/",  /* One level up from exe (e.g. vkQuake/build-asan -> vkQuake/build) */
        "../../OASIS/OASIS Omniverse/OQuake/build/", /* vkQuake/build-asan with OASIS+vkQuake siblings under Source/ */
        "../OASIS/OASIS Omniverse/OQuake/build/",  /* Exe one level under vkQuake (e.g. build/) */
        "../OASIS Omniverse/OQuake/build/",  /* From basedir, go to OQuake build */
        "../../OASIS Omniverse/OQuake/build/",  /* Two levels up */
        "OASIS Omniverse/OQuake/build/",  /* Relative from repo root */
        NULL
    };
    
    for (int i = 0; locations[i]; i++) {
        char test_path[512];
        q_snprintf(test_path, sizeof(test_path), "%s%s", locations[i], filename);
        test_file = fopen(test_path, "r");
        if (test_file) {
            fclose(test_file);
            q_strlcpy(out_path, test_path, maxlen);
            return 1;
        }
    }
    
    /* Try exe directory */
#ifdef _WIN32
    char exe_path[MAX_PATH] = {0};
    char exe_dir[MAX_PATH] = {0};
    if (GetModuleFileNameA(NULL, exe_path, sizeof(exe_path))) {
        char *last_slash = strrchr(exe_path, '\\');
        if (last_slash) {
            int dir_len = last_slash - exe_path;
            if (dir_len < sizeof(exe_dir)) {
                memcpy(exe_dir, exe_path, dir_len);
                exe_dir[dir_len] = 0;
                char test_path[512];
                q_snprintf(test_path, sizeof(test_path), "%s\\%s", exe_dir, filename);
                test_file = fopen(test_path, "r");
                if (test_file) {
                    fclose(test_file);
                    q_strlcpy(out_path, test_path, maxlen);
                    return 1;
                }
                /* Also try build subdirectory */
                q_snprintf(test_path, sizeof(test_path), "%s\\build\\%s", exe_dir, filename);
                test_file = fopen(test_path, "r");
                if (test_file) {
                    fclose(test_file);
                    q_strlcpy(out_path, test_path, maxlen);
                    return 1;
                }
            }
        }
    }
#endif
    return 0;
}

/* Simple JSON value extractor - finds "key": "value" or "key": value */
/* OGLib provides oglib_json_extract — alias for call-site compat. */
#define OQ_ExtractJsonValue(json, key, val, maxlen) oglib_json_extract(json, key, val, maxlen)

static void OQ_ResetCrossGameBeamTransferState(void) {
    g_oq_cross_game_beam_transfer_done = 0;
    g_oq_cross_empty_inventory_wait_frames = 0;
    g_oq_cross_grant_suppress_weapon_star = 0;
    g_oq_cross_grant_suppress_ammo_star = 0;
    g_oq_cross_game_logged_done_skip = 0;
}

static int OQ_CrossGameLogEnabled(void) {
    return oquake_star_cross_game_log.string && atoi(oquake_star_cross_game_log.string) != 0;
}

static void OQ_CrossGameDbgThrottled(const char* msg) {
    extern double realtime;
    static double t_last = -1e9;
    static char prev[256];
    if (!OQ_CrossGameLogEnabled() || !msg) return;
    if (realtime - t_last < 1.25 && !strcmp(prev, msg)) return;
    t_last = realtime;
    q_strlcpy(prev, msg, sizeof(prev));
    Con_Printf("[OQuake cross-game] %s\n", msg);
    {
        char logb[320];
        q_snprintf(logb, sizeof(logb), "[OQuake cross-game] %s", msg);
        ogengine_log_to_file(logb);
    }
}

static void OQ_CrossGameDbgPrintf(const char* fmt, ...) {
    va_list ap;
    char buf[512];
    char logb[560];
    if (!OQ_CrossGameLogEnabled() || !fmt) return;
    va_start(ap, fmt);
    vsnprintf(buf, sizeof(buf), fmt, ap);
    va_end(ap);
    buf[sizeof(buf) - 1] = '\0';
    Con_Printf("[OQuake cross-game] %s\n", buf);
    q_snprintf(logb, sizeof(logb), "[OQuake cross-game] %s", buf);
    ogengine_log_to_file(logb);
}

static void OQ_CrossGamePairsClearTable(oq_cross_pair_t* tab, int* n) {
    *n = 0;
    memset(tab, 0, sizeof(oq_cross_pair_t) * (size_t)OQ_CROSS_PAIR_MAX);
}

static void OQ_CrossGamePairsAdd(oq_cross_pair_t* tab, int* n, const char* from, const char* to) {
    if (!from || !to || !from[0] || !to[0] || *n >= OQ_CROSS_PAIR_MAX) return;
    q_strlcpy(tab[*n].from, from, sizeof(tab[*n].from));
    q_strlcpy(tab[*n].to, to, sizeof(tab[*n].to));
    (*n)++;
}

static void OQ_InitCrossGameMapsToDefaults(void) {
    OQ_CrossGamePairsClearTable(g_oq_doom_ammo_to_quake, &g_oq_doom_ammo_to_quake_n);
    OQ_CrossGamePairsAdd(g_oq_doom_ammo_to_quake, &g_oq_doom_ammo_to_quake_n, "Bullets", "Nails");
    OQ_CrossGamePairsAdd(g_oq_doom_ammo_to_quake, &g_oq_doom_ammo_to_quake_n, "Shells", "Shells");
    OQ_CrossGamePairsAdd(g_oq_doom_ammo_to_quake, &g_oq_doom_ammo_to_quake_n, "Rockets", "Rockets");
    OQ_CrossGamePairsAdd(g_oq_doom_ammo_to_quake, &g_oq_doom_ammo_to_quake_n, "Cells", "Cells");
    OQ_CrossGamePairsClearTable(g_oq_quake_ammo_to_doom, &g_oq_quake_ammo_to_doom_n);
    OQ_CrossGamePairsAdd(g_oq_quake_ammo_to_doom, &g_oq_quake_ammo_to_doom_n, "Nails", "Bullets");
    OQ_CrossGamePairsAdd(g_oq_quake_ammo_to_doom, &g_oq_quake_ammo_to_doom_n, "Shells", "Shells");
    OQ_CrossGamePairsAdd(g_oq_quake_ammo_to_doom, &g_oq_quake_ammo_to_doom_n, "Rockets", "Rockets");
    OQ_CrossGamePairsAdd(g_oq_quake_ammo_to_doom, &g_oq_quake_ammo_to_doom_n, "Cells", "Cells");
    OQ_CrossGamePairsClearTable(g_oq_doom_weapon_to_quake, &g_oq_doom_weapon_to_quake_n);
    OQ_CrossGamePairsAdd(g_oq_doom_weapon_to_quake, &g_oq_doom_weapon_to_quake_n, "Chaingun", "Nailgun");
    OQ_CrossGamePairsAdd(g_oq_doom_weapon_to_quake, &g_oq_doom_weapon_to_quake_n, "Shotgun", "Shotgun");
    OQ_CrossGamePairsAdd(g_oq_doom_weapon_to_quake, &g_oq_doom_weapon_to_quake_n, "BFG9000", "Lightning Gun");
    OQ_CrossGamePairsAdd(g_oq_doom_weapon_to_quake, &g_oq_doom_weapon_to_quake_n, "Plasma Rifle", "Super Nailgun");
    OQ_CrossGamePairsAdd(g_oq_doom_weapon_to_quake, &g_oq_doom_weapon_to_quake_n, "Rocket Launcher", "Rocket Launcher");
    OQ_CrossGamePairsAdd(g_oq_doom_weapon_to_quake, &g_oq_doom_weapon_to_quake_n, "Super Shotgun", "Super Shotgun");
    /* Holon / compact names that do not match ToStarItemName() spacing */
    OQ_CrossGamePairsAdd(g_oq_doom_weapon_to_quake, &g_oq_doom_weapon_to_quake_n, "RocketLauncher", "Rocket Launcher");
    OQ_CrossGamePairsAdd(g_oq_doom_weapon_to_quake, &g_oq_doom_weapon_to_quake_n, "SuperShotgun", "Super Shotgun");
    OQ_CrossGamePairsAdd(g_oq_doom_weapon_to_quake, &g_oq_doom_weapon_to_quake_n, "PlasmaRifle", "Plasma Rifle");
    /* Legacy rows from older ToStarItemName() fallback (class OQNailgun -> "Oqnailgun", etc.) */
    OQ_CrossGamePairsAdd(g_oq_doom_weapon_to_quake, &g_oq_doom_weapon_to_quake_n, "Oqnailgun", "Nailgun");
    OQ_CrossGamePairsAdd(g_oq_doom_weapon_to_quake, &g_oq_doom_weapon_to_quake_n, "Oqsupernailgun", "Super Nailgun");
    /* Old OQGrenadeLauncher/OQThunderbolt fallbacks before they mapped to Plasma Rifle / BFG9000 */
    OQ_CrossGamePairsAdd(g_oq_doom_weapon_to_quake, &g_oq_doom_weapon_to_quake_n, "Oqgrenadelauncher", "Super Nailgun");
    OQ_CrossGamePairsAdd(g_oq_doom_weapon_to_quake, &g_oq_doom_weapon_to_quake_n, "Oqthunderbolt", "Lightning Gun");
    OQ_CrossGamePairsClearTable(g_oq_quake_weapon_to_doom, &g_oq_quake_weapon_to_doom_n);
    OQ_CrossGamePairsAdd(g_oq_quake_weapon_to_doom, &g_oq_quake_weapon_to_doom_n, "Nailgun", "Chaingun");
    OQ_CrossGamePairsAdd(g_oq_quake_weapon_to_doom, &g_oq_quake_weapon_to_doom_n, "Shotgun", "Shotgun");
    OQ_CrossGamePairsAdd(g_oq_quake_weapon_to_doom, &g_oq_quake_weapon_to_doom_n, "Super Nailgun", "PlasmaRifle");
    OQ_CrossGamePairsAdd(g_oq_quake_weapon_to_doom, &g_oq_quake_weapon_to_doom_n, "Lightning Gun", "BFG9000");
    OQ_CrossGamePairsAdd(g_oq_quake_weapon_to_doom, &g_oq_quake_weapon_to_doom_n, "Grenade Launcher", "PlasmaRifle");
    OQ_CrossGamePairsAdd(g_oq_quake_weapon_to_doom, &g_oq_quake_weapon_to_doom_n, "Rocket Launcher", "RocketLauncher");
    OQ_CrossGamePairsAdd(g_oq_quake_weapon_to_doom, &g_oq_quake_weapon_to_doom_n, "Super Shotgun", "SuperShotgun");
}

static void OQ_TrimAsciiInPlace(char* s) {
    char* p = s;
    char* end;
    if (!s) return;
    while (*p && (unsigned char)*p <= ' ') p++;
    end = p + strlen(p);
    while (end > p && (unsigned char)end[-1] <= ' ') end--;
    *end = '\0';
    if (p != s)
        memmove(s, p, (size_t)(end - p + 1));
}

static void OQ_ParseCrossGamePairList(const char* list, oq_cross_pair_t* tab, int* outn) {
    char buf[4096];
    char* seg;
    char* cursor;
    if (!list || !list[0] || !outn) return;
    q_strlcpy(buf, list, sizeof(buf));
    *outn = 0;
    memset(tab, 0, sizeof(oq_cross_pair_t) * (size_t)OQ_CROSS_PAIR_MAX);
    for (cursor = buf; *cursor && *outn < OQ_CROSS_PAIR_MAX; ) {
        seg = cursor;
        while (*cursor && *cursor != ',') cursor++;
        if (*cursor == ',') { *cursor = '\0'; cursor++; }
        OQ_TrimAsciiInPlace(seg);
        if (seg[0]) {
            char* eq = strchr(seg, '=');
            if (eq) {
                *eq = '\0';
                OQ_TrimAsciiInPlace(seg);
                OQ_TrimAsciiInPlace(eq + 1);
                if (seg[0] && eq[1])
                    OQ_CrossGamePairsAdd(tab, outn, seg, eq + 1);
            }
        }
    }
}

static const char* OQ_CrossGameMapLookup(const oq_cross_pair_t* tab, int n, const char* key) {
    int i;
    if (!key || !key[0]) return NULL;
    for (i = 0; i < n; i++) {
        if (!q_strcasecmp(tab[i].from, key))
            return tab[i].to;
    }
    return NULL;
}

static int OQ_ItemGameSourceIsDoom(const char* gs) {
    return gs && gs[0] && OQ_ContainsNoCase(gs, "doom");
}

/** Doom rows for cross-game: GameSource contains doom, or Description has add-item suffix "| Source: ODOOM" (WEB4 often omits GameSource on GET). */
static int OQ_ItemRowIsDoomCrossGame(const char* gs, const char* desc) {
    if (OQ_ItemGameSourceIsDoom(gs)) return 1;
    if (desc && desc[0] && (OQ_ContainsNoCase(desc, "Source: ODOOM") || OQ_ContainsNoCase(desc, "Source:ODOOM")))
        return 1;
    return 0;
}

static void OQ_StripStarStorageGameSuffix(const char* name, char* out, size_t outsz) {
    size_t len;
    if (!name || !out || outsz < 2) { if (out) out[0] = '\0'; return; }
    q_strlcpy(out, name, outsz);
    len = strlen(out);
    if (len > 8 && !strcmp(out + len - 8, " (ODOOM)")) { out[len - 8] = '\0'; return; }
    if (len > 9 && !strcmp(out + len - 9, " (OQUAKE)")) { out[len - 9] = '\0'; return; }
    if (len > 8 && !strcmp(out + len - 8, " (QUAKE)")) { out[len - 8] = '\0'; return; }
}

/** Cross-game Doom ammo -> Quake: vkQuake `give s|n|r|c <total>` when not deathmatch (Host_Give_f); in deathmatch `give` is disabled — update cl.stats only. Returns 1 if ammo changed. */
static int OQ_CrossGameApplyQuakeAmmoFromDoom(const char* logical, int qty) {
    extern client_state_t cl;
    extern cvar_t deathmatch;
    extern void Cbuf_AddText(const char* text);
    int stat_idx = -1;
    int cap = 200;
    const char* give_letter = NULL;
    if (!logical || !logical[0] || qty <= 0) return 0;
    if (!q_strcasecmp(logical, "Shells")) { stat_idx = STAT_SHELLS; cap = 100; give_letter = "s"; }
    else if (!q_strcasecmp(logical, "Nails")) { stat_idx = STAT_NAILS; cap = 200; give_letter = "n"; }
    else if (!q_strcasecmp(logical, "Rockets")) { stat_idx = STAT_ROCKETS; cap = 100; give_letter = "r"; }
    else if (!q_strcasecmp(logical, "Cells")) { stat_idx = STAT_CELLS; cap = 100; give_letter = "c"; }
    if (stat_idx < 0 || !give_letter) return 0;
    {
        int cur = (int)cl.stats[stat_idx];
        int n = cur + qty;
        if (n > cap) n = cap;
        if (n <= cur) return 0;
        if (deathmatch.value != 0) {
            cl.stats[stat_idx] = n;
        } else {
            char cmd[40];
            q_snprintf(cmd, sizeof(cmd), "\ngive %s %d\n", give_letter, n);
            Cbuf_AddText(cmd);
        }
        return 1;
    }
}

/** Standard id1 weapon item bits (for STAR sync suppression after cross-game `give`). */
#define OQ_CROSS_STAR_WEAPON_ITEMS ((unsigned int)(IT_SHOTGUN | IT_SUPER_SHOTGUN | IT_NAILGUN | IT_SUPER_NAILGUN | IT_GRENADE_LAUNCHER | IT_ROCKET_LAUNCHER | IT_LIGHTNING | IT_SUPER_LIGHTNING))

static unsigned int OQ_QuakeItemsBitForWeaponDisplayName(const char* mapped) {
    if (!mapped || !mapped[0]) return 0;
    if (!q_strcasecmp(mapped, "Shotgun")) return (unsigned int)IT_SHOTGUN;
    if (!q_strcasecmp(mapped, "Super Shotgun")) return (unsigned int)IT_SUPER_SHOTGUN;
    if (!q_strcasecmp(mapped, "Nailgun")) return (unsigned int)IT_NAILGUN;
    if (!q_strcasecmp(mapped, "Super Nailgun")) return (unsigned int)IT_SUPER_NAILGUN;
    if (!q_strcasecmp(mapped, "Grenade Launcher")) return (unsigned int)IT_GRENADE_LAUNCHER;
    if (!q_strcasecmp(mapped, "Rocket Launcher")) return (unsigned int)IT_ROCKET_LAUNCHER;
    if (!q_strcasecmp(mapped, "Lightning Gun")) return (unsigned int)IT_LIGHTNING;
    if (!q_strcasecmp(mapped, "Super Lightning")) return (unsigned int)IT_SUPER_LIGHTNING;
    return 0;
}

/** vkQuake `give` uses digits 2–8 for id1 weapons (Host_Give_f). */
static const char* OQ_QuakeGiveArgForWeaponBit(unsigned int bit) {
    if (bit == (unsigned int)IT_SHOTGUN) return "2";
    if (bit == (unsigned int)IT_SUPER_SHOTGUN) return "3";
    if (bit == (unsigned int)IT_NAILGUN) return "4";
    if (bit == (unsigned int)IT_SUPER_NAILGUN) return "5";
    if (bit == (unsigned int)IT_GRENADE_LAUNCHER) return "6";
    if (bit == (unsigned int)IT_ROCKET_LAUNCHER) return "7";
    if (bit == (unsigned int)IT_LIGHTNING) return "8";
    if (bit == (unsigned int)IT_SUPER_LIGHTNING) return "8";
    return NULL;
}

/** 1 if this frame applied cross-game ammo/weapons from STAR (caller should refresh poll_prev_* baselines). */
static int OQ_TryApplyCrossGameBeamInTransfers(void) {
    extern client_state_t cl;
    extern client_static_t cls;
    extern server_t sv;
    ogengine_item_list_t* list = NULL;
    size_t i;
    int applied = 0;
    int weapon_gives_total = 0;
    if (!g_star_initialized || !g_star_beamed_in) {
        OQ_CrossGameDbgThrottled("skip: STAR not initialized or not beamed in");
        return 0;
    }
    if (!sv.active || cls.demoplayback) {
        OQ_CrossGameDbgThrottled("skip: no active server or demo playback");
        return 0;
    }
    if (cls.signon < OQ_VKQUAKE_SIGNONS) {
        OQ_CrossGameDbgThrottled("skip: signon not ready");
        return 0;
    }
    if (g_oq_cross_game_beam_transfer_done) {
        if (OQ_CrossGameLogEnabled() && !g_oq_cross_game_logged_done_skip) {
            g_oq_cross_game_logged_done_skip = 1;
            OQ_CrossGameDbgPrintf("skip: transfer already done (clears on new map or star beamin/beamout)");
        }
        return 0;
    }
    if (g_oq_doom_ammo_to_quake_n <= 0)
        OQ_InitCrossGameMapsToDefaults();
    if (ogengine_get_inventory(&list) != OGENGINE_SUCCESS || !list) {
        OQ_CrossGameDbgThrottled("skip: ogengine_get_inventory failed or null list");
        return 0;
    }
    if (list->count == 0) {
        g_oq_cross_empty_inventory_wait_frames++;
        ogengine_free_item_list(list);
        if (g_oq_cross_empty_inventory_wait_frames < 300) {
            if (OQ_CrossGameLogEnabled() && (g_oq_cross_empty_inventory_wait_frames == 1 || (g_oq_cross_empty_inventory_wait_frames % 60) == 0))
                OQ_CrossGameDbgPrintf("waiting for inventory (empty list, frame %d/300)", g_oq_cross_empty_inventory_wait_frames);
            return 0;
        }
        g_oq_cross_game_beam_transfer_done = 1;
        g_oq_cross_empty_inventory_wait_frames = 0;
        OQ_CrossGameDbgPrintf("gave up: inventory still empty after 300 frames (transfer marked done)");
        return 0;
    }
    g_oq_cross_empty_inventory_wait_frames = 0;
    if (OQ_CrossGameLogEnabled()) {
        int doom_rows = 0;
        for (i = 0; i < list->count; i++) {
            if (OQ_ItemRowIsDoomCrossGame(list->items[i].game_source, list->items[i].description))
                doom_rows++;
        }
        OQ_CrossGameDbgPrintf("run: map=%s items=%zu doom_rows=%d signon=%d", cl.mapname, list->count, doom_rows, cls.signon);
        for (i = 0; i < list->count && i < 16; i++) {
            const char* nm = list->items[i].name;
            const char* gs = list->items[i].game_source;
            const char* tp = list->items[i].item_type;
            int is_doom = OQ_ItemRowIsDoomCrossGame(list->items[i].game_source, list->items[i].description);
            OQ_CrossGameDbgPrintf("  [%zu] \"%s\" gs=\"%s\" type=\"%s\" doom=%d", i, nm, gs, tp, is_doom);
        }
    }
    {
        int ammo_applied = 0;
        for (i = 0; i < list->count; i++) {
            const char* gs = list->items[i].game_source;
            const char* raw_name = list->items[i].name;
            const char* itype = list->items[i].item_type;
            char base[256];
            int qty = list->items[i].quantity;
            const char* mapped;
            if (!OQ_ItemRowIsDoomCrossGame(gs, list->items[i].description)) continue;
            if (!raw_name || !itype || !OQ_ContainsNoCase(itype, "ammo")) continue;
            if (qty <= 0) qty = 1;
            OQ_StripStarStorageGameSuffix(raw_name, base, sizeof(base));
            mapped = OQ_CrossGameMapLookup(g_oq_doom_ammo_to_quake, g_oq_doom_ammo_to_quake_n, base);
            if (!mapped) continue;
            if (!OQ_CrossGameApplyQuakeAmmoFromDoom(mapped, qty)) continue;
            ammo_applied++;
            applied = 1;
            if (g_star_debug_logging) {
                char logb[384];
                q_snprintf(logb, sizeof(logb), "[OQuake] Cross-game beam-in: +%d %s (from Doom \"%s\") -> local %s", qty, base, raw_name, mapped);
                ogengine_log_to_file(logb);
            }
        }
        if (ammo_applied > 0)
            g_oq_cross_grant_suppress_ammo_star = 5;
    }
    {
        int weapon_gives = 0;
        extern cvar_t deathmatch;
        extern void Cbuf_AddText(const char* text);
        for (i = 0; i < list->count; i++) {
            const char* gs = list->items[i].game_source;
            const char* raw_name = list->items[i].name;
            char base[256];
            int qty = list->items[i].quantity;
            const char* mapped;
            unsigned int wbit;
            const char* giv;
            if (!OQ_ItemRowIsDoomCrossGame(gs, list->items[i].description)) continue;
            if (!raw_name) continue;
            if (qty <= 0) qty = 1;
            (void)qty;
            OQ_StripStarStorageGameSuffix(raw_name, base, sizeof(base));
            /* Allowlist is the cross-game map — do not require ItemType to contain "weapon" (API/holons may use Miscellaneous, Armour, etc.). */
            mapped = OQ_CrossGameMapLookup(g_oq_doom_weapon_to_quake, g_oq_doom_weapon_to_quake_n, base);
            if (!mapped) {
                if (OQ_CrossGameLogEnabled()) {
                    const char* ity = list->items[i].item_type;
                    int is_ammo = ity[0] && OQ_ContainsNoCase(ity, "ammo");
                    if (!is_ammo)
                        OQ_CrossGameDbgPrintf("doom row no weapon map: base=\"%s\" raw=\"%s\" type=\"%s\"", base, raw_name, ity);
                }
                continue;
            }
            wbit = OQ_QuakeItemsBitForWeaponDisplayName(mapped);
            if (!wbit) {
                if (OQ_CrossGameLogEnabled())
                    OQ_CrossGameDbgPrintf("mapped \"%s\" -> \"%s\" but no Quake IT_* bit", base, mapped);
                continue;
            }
            if (((unsigned int)cl.items) & wbit) {
                if (OQ_CrossGameLogEnabled())
                    OQ_CrossGameDbgPrintf("skip weapon already owned: %s (bit ok)", mapped);
                continue;
            }
            giv = OQ_QuakeGiveArgForWeaponBit(wbit);
            if (!giv) {
                if (OQ_CrossGameLogEnabled())
                    OQ_CrossGameDbgPrintf("no give arg for mapped \"%s\"", mapped);
                continue;
            }
            /* vkQuake Host_Give_f applies on server for non-deathmatch; `give` is a no-op in deathmatch — OR client bits as best effort. */
            if (deathmatch.value != 0) {
                cl.items = (int)(((unsigned int)cl.items) | wbit);
            } else {
                char cmd[32];
                q_snprintf(cmd, sizeof(cmd), "\ngive %s\n", giv);
                Cbuf_AddText(cmd);
            }
            weapon_gives++;
            applied = 1;
            if (OQ_CrossGameLogEnabled())
                OQ_CrossGameDbgPrintf("give weapon: \"%s\" -> %s (give %s, dm=%d)", raw_name, mapped, giv, deathmatch.value != 0);
            if (g_star_debug_logging) {
                char logb[384];
                q_snprintf(logb, sizeof(logb), "[OQuake] Cross-game beam-in: weapon \"%s\" -> %s (give %s)", raw_name, mapped, giv);
                ogengine_log_to_file(logb);
            }
        }
        if (weapon_gives > 0)
            g_oq_cross_grant_suppress_weapon_star = 4;
        weapon_gives_total = weapon_gives;
    }
    g_oq_cross_game_beam_transfer_done = 1;
    if (OQ_CrossGameLogEnabled())
        OQ_CrossGameDbgPrintf("transfer finished: applied=%d weapon_gives=%d", applied, weapon_gives_total);
    ogengine_free_item_list(list);
    return applied;
}

static void OQ_ReloadCrossGameMapsFromJsonString(const char* json) {
    char mapbuf[4096];
    if (!json) return;
    OQ_InitCrossGameMapsToDefaults();
    if (OQ_ExtractJsonValue(json, "cross_game_doom_ammo_to_quake", mapbuf, sizeof(mapbuf)) && mapbuf[0])
        OQ_ParseCrossGamePairList(mapbuf, g_oq_doom_ammo_to_quake, &g_oq_doom_ammo_to_quake_n);
    if (OQ_ExtractJsonValue(json, "cross_game_quake_ammo_to_doom", mapbuf, sizeof(mapbuf)) && mapbuf[0])
        OQ_ParseCrossGamePairList(mapbuf, g_oq_quake_ammo_to_doom, &g_oq_quake_ammo_to_doom_n);
    if (OQ_ExtractJsonValue(json, "cross_game_doom_weapon_to_quake", mapbuf, sizeof(mapbuf)) && mapbuf[0])
        OQ_ParseCrossGamePairList(mapbuf, g_oq_doom_weapon_to_quake, &g_oq_doom_weapon_to_quake_n);
    if (OQ_ExtractJsonValue(json, "cross_game_quake_weapon_to_doom", mapbuf, sizeof(mapbuf)) && mapbuf[0])
        OQ_ParseCrossGamePairList(mapbuf, g_oq_quake_weapon_to_doom, &g_oq_quake_weapon_to_doom_n);
}

/* Load config from oasisstar.json */
static int OQ_LoadJsonConfig(const char *json_path) {
    FILE *f = fopen(json_path, "r");
    if (!f) {
        return 0;
    }
    if (fseek(f, 0, SEEK_END) != 0) {
        fclose(f);
        return 0;
    }
    long fsz = ftell(f);
    if (fsz < 0 || fsz > (long)(512 * 1024)) {
        fclose(f);
        return 0;
    }
    if (fseek(f, 0, SEEK_SET) != 0) {
        fclose(f);
        return 0;
    }
    char *json = (char *)malloc((size_t)fsz + 1);
    if (!json) {
        fclose(f);
        return 0;
    }
    size_t len = fread(json, 1, (size_t)fsz, f);
    fclose(f);
    if (len == 0) {
        free(json);
        return 0;
    }
    json[len] = 0;
    oglib_edge_load_json(&g_edge_settings, json);
    
    char value[256];
    int loaded = 0;
    
    if (OQ_ExtractJsonValue(json, "ogengine_url", value, sizeof(value))) {
        Cvar_Set("oquake_ogengine_url", value);
        loaded = 1;
    }
    if (OQ_ExtractJsonValue(json, "oasis_api_url", value, sizeof(value))) {
        Cvar_Set("oquake_oasis_api_url", value);
        loaded = 1;
    }
    if (OQ_ExtractJsonValue(json, "star_transport", value, sizeof(value))) {
        Cvar_Set("oquake_star_transport", value);
        loaded = 1;
    }
    if (OQ_ExtractJsonValue(json, "oasis_dna_path", value, sizeof(value))) {
        Cvar_Set("oquake_oasis_dna_path", value);
        loaded = 1;
    }
    if (OQ_ExtractJsonValue(json, "config_file", value, sizeof(value))) {
        Cvar_Set("oquake_star_config_file", value);
        loaded = 1;
    }
    if (OQ_ExtractJsonValue(json, "beam_face", value, sizeof(value))) {
        Cvar_SetValueQuick(&oasis_star_beam_face, atoi(value));
        loaded = 1;
    }
    if (OQ_ExtractJsonValue(json, "stack_armor", value, sizeof(value))) {
        Cvar_Set("oquake_star_stack_armor", value);
        loaded = 1;
    }
    if (OQ_ExtractJsonValue(json, "stack_weapons", value, sizeof(value))) {
        Cvar_Set("oquake_star_stack_weapons", value);
        loaded = 1;
    }
    if (OQ_ExtractJsonValue(json, "stack_powerups", value, sizeof(value))) {
        Cvar_Set("oquake_star_stack_powerups", value);
        loaded = 1;
    }
    if (OQ_ExtractJsonValue(json, "stack_keys", value, sizeof(value))) {
        Cvar_Set("oquake_star_stack_keys", value);
        loaded = 1;
    }
    if (OQ_ExtractJsonValue(json, "stack_sigils", value, sizeof(value))) {
        Cvar_Set("oquake_star_stack_sigils", value);
        loaded = 1;
    }
    if (OQ_ExtractJsonValue(json, "mint_weapons", value, sizeof(value))) {
        Cvar_Set("oquake_star_mint_weapons", atoi(value) ? "1" : "0");
        loaded = 1;
    }
    if (OQ_ExtractJsonValue(json, "mint_armor", value, sizeof(value))) {
        Cvar_Set("oquake_star_mint_armor", atoi(value) ? "1" : "0");
        loaded = 1;
    }
    if (OQ_ExtractJsonValue(json, "mint_powerups", value, sizeof(value))) {
        Cvar_Set("oquake_star_mint_powerups", atoi(value) ? "1" : "0");
        loaded = 1;
    }
    if (OQ_ExtractJsonValue(json, "mint_keys", value, sizeof(value))) {
        Cvar_Set("oquake_star_mint_keys", atoi(value) ? "1" : "0");
        loaded = 1;
    }
    if (OQ_ExtractJsonValue(json, "max_health", value, sizeof(value))) {
        Cvar_Set("oquake_star_max_health", value);
        loaded = 1;
    }
    if (OQ_ExtractJsonValue(json, "max_armor", value, sizeof(value))) {
        Cvar_Set("oquake_star_max_armor", value);
        loaded = 1;
    }
    if (OQ_ExtractJsonValue(json, "always_allow_pickup_if_max", value, sizeof(value))) {
        Cvar_Set("oquake_star_always_allow_pickup_if_max", atoi(value) ? "1" : "0");
        loaded = 1;
    }
    /* Backward compat: old key "always_allow_pickup" = same as always_allow_pickup_if_max (so existing configs keep working). */
    else if (OQ_ExtractJsonValue(json, "always_allow_pickup", value, sizeof(value))) {
        Cvar_Set("oquake_star_always_allow_pickup_if_max", atoi(value) ? "1" : "0");
        loaded = 1;
    }
    if (OQ_ExtractJsonValue(json, "always_add_items_to_inventory", value, sizeof(value))) {
        Cvar_Set("oquake_star_always_add_items_to_inventory", atoi(value) ? "1" : "0");
        loaded = 1;
    }
    if (OQ_ExtractJsonValue(json, "use_health_on_pickup", value, sizeof(value))) {
        Cvar_Set("oquake_star_use_health_on_pickup", atoi(value) ? "1" : "0");
        loaded = 1;
    }
    if (OQ_ExtractJsonValue(json, "use_armor_on_pickup", value, sizeof(value))) {
        Cvar_Set("oquake_star_use_armor_on_pickup", atoi(value) ? "1" : "0");
        loaded = 1;
    }
    if (OQ_ExtractJsonValue(json, "use_powerup_on_pickup", value, sizeof(value))) {
        Cvar_Set("oquake_star_use_powerup_on_pickup", atoi(value) ? "1" : "0");
        loaded = 1;
    }
    if (OQ_ExtractJsonValue(json, "nft_provider", value, sizeof(value))) {
        Cvar_Set("oquake_star_nft_provider", value);
        loaded = 1;
    }
    if (OQ_ExtractJsonValue(json, "send_to_address_after_minting", value, sizeof(value))) {
        Cvar_Set("oquake_star_send_to_address_after_minting", value);
        loaded = 1;
    }
    /* Persisted session for autologin (beamedin_avatar + jwt_token). Fallback to old keys for compatibility.
     * jwt_token / refresh_token must not use value[256]: real JWTs are often 800+ bytes — truncation caused Unauthorized on every STAR call. */
    if ((OQ_ExtractJsonValue(json, "beamedin_avatar", g_oq_saved_username, sizeof(g_oq_saved_username)) || OQ_ExtractJsonValue(json, "saved_username", g_oq_saved_username, sizeof(g_oq_saved_username))) && g_oq_saved_username[0]) {
        loaded = 1;
    }
    g_oq_saved_jwt[0] = '\0';
    if (!OQ_ExtractJsonValue(json, "jwt_token", g_oq_saved_jwt, sizeof(g_oq_saved_jwt)))
        OQ_ExtractJsonValue(json, "saved_jwt", g_oq_saved_jwt, sizeof(g_oq_saved_jwt));
    if (g_oq_saved_jwt[0])
        loaded = 1;
    g_oq_saved_refresh_token[0] = '\0';
    if (OQ_ExtractJsonValue(json, "refresh_token", g_oq_saved_refresh_token, sizeof(g_oq_saved_refresh_token)) && g_oq_saved_refresh_token[0])
        loaded = 1;
    /* Per-monster mint: mint_monster_oquake_dog, etc. Default 1 if key missing. */
    {
        int i, j;
        for (i = 0; i < OQ_MONSTER_COUNT && i < OQ_MONSTER_FLAGS_MAX; i++) {
            char key[128];
            int v = 1;
            q_snprintf(key, sizeof(key), "mint_monster_%s", OQUAKE_MONSTERS[i].config_key);
            if (OQ_ExtractJsonValue(json, key, value, sizeof(value)))
                v = (atoi(value) != 0) ? 1 : 0;
            for (j = 0; j < OQ_MONSTER_COUNT && j < OQ_MONSTER_FLAGS_MAX; j++)
                if (strcmp(OQUAKE_MONSTERS[j].config_key, OQUAKE_MONSTERS[i].config_key) == 0)
                    g_oq_mint_monster_flags[j] = v;
            loaded = 1;
        }
    }
    OQ_ReloadCrossGameMapsFromJsonString(json);
    free(json);
    return loaded;
}

/* Save config to oasisstar.json */
static int OQ_SaveJsonConfig(const char *json_path) {
    const char *config_file = oquake_star_config_file.string;
    const char *star_url = oquake_ogengine_url.string;
    const char *oasis_url = oquake_oasis_api_url.string;
    char existing_star_url[256] = {0};
    char existing_oasis_url[256] = {0};
    {
        /* Prevent accidental URL clobber: if cvars still hold fallback/live defaults,
         * keep explicit local URLs that already exist in oasisstar.json. */
        FILE *in = fopen(json_path, "rb");
        if (in) {
            if (fseek(in, 0, SEEK_END) == 0) {
                long sz = ftell(in);
                if (sz > 0 && sz < (long)(1024 * 1024) && fseek(in, 0, SEEK_SET) == 0) {
                    char *buf = (char *)malloc((size_t)sz + 1);
                    if (buf) {
                        size_t n = fread(buf, 1, (size_t)sz, in);
                        buf[n] = '\0';
                        (void)OQ_ExtractJsonValue(buf, "ogengine_url", existing_star_url, sizeof(existing_star_url));
                        (void)OQ_ExtractJsonValue(buf, "oasis_api_url", existing_oasis_url, sizeof(existing_oasis_url));
                        free(buf);
                    }
                }
            }
            fclose(in);
        }
    }
    if (existing_star_url[0] && (!star_url || !star_url[0] ||
        strcmp(star_url, "https://oasisweb4.com/api/star") == 0 ||
        strcmp(star_url, "https://star-api.oasisplatform.world/api") == 0 ||
        strcmp(star_url, "https://oasisweb4.one/star/api") == 0))
        star_url = existing_star_url;
    if (existing_oasis_url[0] && (!oasis_url || !oasis_url[0] ||
        strcmp(oasis_url, "https://oasisweb4.com") == 0 ||
        strcmp(oasis_url, "https://api.oasisplatform.world") == 0 ||
        strcmp(oasis_url, "https://oasisweb4.one/api") == 0))
        oasis_url = existing_oasis_url;

    FILE *f = fopen(json_path, "w");
    if (!f) return 0;

    int beam_face = (int)oasis_star_beam_face.value;
    const char *s_armor = oquake_star_stack_armor.string;
    const char *s_weapons = oquake_star_stack_weapons.string;
    const char *s_powerups = oquake_star_stack_powerups.string;
    const char *s_keys = oquake_star_stack_keys.string;
    const char *s_sigils = oquake_star_stack_sigils.string;
    const char *m_weapons = oquake_star_mint_weapons.string;
    const char *m_armor = oquake_star_mint_armor.string;
    const char *m_powerups = oquake_star_mint_powerups.string;
    const char *m_keys = oquake_star_mint_keys.string;
    const char *max_h = oquake_star_max_health.string;
    const char *max_a = oquake_star_max_armor.string;
    const char *always_pickup = oquake_star_always_allow_pickup_if_max.string;
    const char *always_add = oquake_star_always_add_items_to_inventory.string;
    const char *nft_prov = oquake_star_nft_provider.string;
    const char *send_addr = oquake_star_send_to_address_after_minting.string;
    
    fprintf(f, "{\n");
    oglib_edge_save_json(f, &g_edge_settings);
    fprintf(f, "  \"config_file\": \"%s\",\n", config_file && config_file[0] ? config_file : "json");
    fprintf(f, "  \"star_transport\": \"%s\",\n", (oquake_star_transport.string && oquake_star_transport.string[0]) ? oquake_star_transport.string : "remote");
    fprintf(f, "  \"ogengine_url\": \"%s\",\n", star_url ? star_url : "");
    fprintf(f, "  \"oasis_api_url\": \"%s\",\n", oasis_url ? oasis_url : "");
    fprintf(f, "  \"oasis_dna_path\": \"");
    if (oquake_oasis_dna_path.string && oquake_oasis_dna_path.string[0]) {
        const char* pd;
        for (pd = oquake_oasis_dna_path.string; *pd; pd++) {
            if (*pd == '"' || *pd == '\\') fputc('\\', f);
            fputc((unsigned char)*pd, f);
        }
    }
    fprintf(f, "\",\n");
    fprintf(f, "  \"beam_face\": %d,\n", beam_face);
    fprintf(f, "  \"stack_armor\": %s,\n", (s_armor && atoi(s_armor)) ? "1" : "0");
    fprintf(f, "  \"stack_weapons\": %s,\n", (s_weapons && atoi(s_weapons)) ? "1" : "0");
    fprintf(f, "  \"stack_powerups\": %s,\n", (s_powerups && atoi(s_powerups)) ? "1" : "0");
    fprintf(f, "  \"stack_keys\": %s,\n", (s_keys && atoi(s_keys)) ? "1" : "0");
    fprintf(f, "  \"stack_sigils\": %s,\n", (s_sigils && atoi(s_sigils)) ? "1" : "0");
    fprintf(f, "  \"mint_weapons\": %s,\n", (m_weapons && atoi(m_weapons)) ? "1" : "0");
    fprintf(f, "  \"mint_armor\": %s,\n", (m_armor && atoi(m_armor)) ? "1" : "0");
    fprintf(f, "  \"mint_powerups\": %s,\n", (m_powerups && atoi(m_powerups)) ? "1" : "0");
    fprintf(f, "  \"mint_keys\": %s,\n", (m_keys && atoi(m_keys)) ? "1" : "0");
    fprintf(f, "  \"max_health\": %s,\n", max_h && atoi(max_h) > 0 ? max_h : "100");
    fprintf(f, "  \"max_armor\": %s,\n", max_a && atoi(max_a) > 0 ? max_a : "100");
    fprintf(f, "  \"always_allow_pickup_if_max\": %s,\n", (always_pickup && atoi(always_pickup)) ? "1" : "0");
    fprintf(f, "  \"always_add_items_to_inventory\": %s,\n", (always_add && atoi(always_add)) ? "1" : "0");
    fprintf(f, "  \"use_health_on_pickup\": %s,\n", (oquake_star_use_health_on_pickup.string && atoi(oquake_star_use_health_on_pickup.string)) ? "1" : "0");
    fprintf(f, "  \"use_armor_on_pickup\": %s,\n", (oquake_star_use_armor_on_pickup.string && atoi(oquake_star_use_armor_on_pickup.string)) ? "1" : "0");
    fprintf(f, "  \"use_powerup_on_pickup\": %s,\n", (oquake_star_use_powerup_on_pickup.string && atoi(oquake_star_use_powerup_on_pickup.string)) ? "1" : "0");
    fprintf(f, "  \"nft_provider\": \"");
    if (nft_prov && nft_prov[0]) {
        const char* p;
        for (p = nft_prov; *p; p++) {
            if (*p == '"' || *p == '\\') fputc('\\', f);
            fputc((unsigned char)*p, f);
        }
    } else {
        fprintf(f, "SolanaOASIS");
    }
    fprintf(f, "\",\n");
    fprintf(f, "  \"send_to_address_after_minting\": \"");
    if (send_addr && send_addr[0]) {
        const char* p;
        for (p = send_addr; *p; p++) {
            if (*p == '"' || *p == '\\') fputc('\\', f);
            fputc((unsigned char)*p, f);
        }
    }
    fprintf(f, "\"");
    /* Persisted session (username + JWT) so user stays logged in between sessions. */
    if (g_star_initialized) {
        /* If JWT expired and refresh failed, clear saved tokens so we don't persist dead session to file. */
        if (ogengine_is_session_expired()) {
            g_oq_saved_jwt[0] = '\0';
            g_oq_saved_refresh_token[0] = '\0';
        }
        char uname[128] = {0};
        char jwt[2048] = {0};
        int got_username = (ogengine_get_current_username((char*)uname, sizeof(uname)) > 0 && uname[0]);
        if (!got_username && g_star_username[0]) {
            /* Fallback: DLL may not export get_current_username (e.g. trimmed); use username we have from beamin. */
            q_strlcpy(uname, g_star_username, sizeof(uname));
            got_username = 1;
        }
        if (got_username) {
            q_strlcpy(g_oq_saved_username, uname, sizeof(g_oq_saved_username));
            fprintf(f, ",\n  \"beamedin_avatar\": \"");
            { const char* p; for (p = uname; *p; p++) { if (*p == '"' || *p == '\\') fputc('\\', f); fputc((unsigned char)*p, f); } }
            fprintf(f, "\"");
        }
        if (ogengine_get_current_jwt((char*)jwt, sizeof(jwt)) > 0 && jwt[0]) {
            q_strlcpy(g_oq_saved_jwt, jwt, sizeof(g_oq_saved_jwt));
            fprintf(f, ",\n  \"jwt_token\": \"");
            { const char* p; for (p = jwt; *p; p++) { if (*p == '"' || *p == '\\') fputc('\\', f); fputc((unsigned char)*p, f); } }
            fprintf(f, "\"");
        } else if (got_username) {
            static int s_jwt_missing_logged = 0;
            if (!s_jwt_missing_logged++) {
                Con_Printf("OQuake: Could not get JWT from STAR API (autologin will not work). Rebuild OGEngineClient (clean bin/obj) and run BUILD_AND_DEPLOY_STAR_CLIENT.bat so ogengine.dll exports session APIs.\n");
            }
        }
        {
            char refresh_buf[2048] = {0};
            if (ogengine_get_current_refresh_token((char*)refresh_buf, sizeof(refresh_buf)) > 0 && refresh_buf[0]) {
                q_strlcpy(g_oq_saved_refresh_token, refresh_buf, sizeof(g_oq_saved_refresh_token));
                fprintf(f, ",\n  \"refresh_token\": \"");
                { const char* p; for (p = refresh_buf; *p; p++) { if (*p == '"' || *p == '\\') fputc('\\', f); fputc((unsigned char)*p, f); } }
                fprintf(f, "\"");
            }
        }
    } else if (g_oq_saved_username[0] || g_oq_saved_jwt[0]) {
        /* Preserve existing saved session when saving config without STAR init (e.g. early exit). */
        if (g_oq_saved_username[0]) {
            fprintf(f, ",\n  \"beamedin_avatar\": \"");
            { const char* p; for (p = g_oq_saved_username; *p; p++) { if (*p == '"' || *p == '\\') fputc('\\', f); fputc((unsigned char)*p, f); } }
            fprintf(f, "\"");
        }
        if (g_oq_saved_jwt[0]) {
            fprintf(f, ",\n  \"jwt_token\": \"");
            { const char* p; for (p = g_oq_saved_jwt; *p; p++) { if (*p == '"' || *p == '\\') fputc('\\', f); fputc((unsigned char)*p, f); } }
            fprintf(f, "\"");
        }
        if (g_oq_saved_refresh_token[0]) {
            fprintf(f, ",\n  \"refresh_token\": \"");
            { const char* p; for (p = g_oq_saved_refresh_token; *p; p++) { if (*p == '"' || *p == '\\') fputc('\\', f); fputc((unsigned char)*p, f); } }
            fprintf(f, "\"");
        }
    }
    /* mint_monster_oquake_* (unique config_keys only) */
    {
        int i, j;
        for (i = 0; i < OQ_MONSTER_COUNT && i < OQ_MONSTER_FLAGS_MAX; i++) {
            int already = 0;
            for (j = 0; j < i; j++)
                if (strcmp(OQUAKE_MONSTERS[j].config_key, OQUAKE_MONSTERS[i].config_key) == 0) { already = 1; break; }
            if (already) continue;
            fprintf(f, ",\n  \"mint_monster_%s\": %d", OQUAKE_MONSTERS[i].config_key, g_oq_mint_monster_flags[i] ? 1 : 0);
        }
    }
    fprintf(f, "\n}\n");
    
    fclose(f);
    return 1;
}

/* Create oasisstar.json when no file exists (even if config.cfg alone satisfied config_loaded). */
static void OQ_EnsureOasisstarJsonOnDisk(void) {
    char path[512];
    if (g_json_config_path[0]) {
        FILE *t = fopen(g_json_config_path, "r");
        if (t) {
            fclose(t);
            return;
        }
    }
    if (OQ_FindConfigFile("oasisstar.json", path, sizeof(path))) {
        FILE *t = fopen(path, "r");
        if (t) {
            fclose(t);
            q_strlcpy(g_json_config_path, path, sizeof(g_json_config_path));
            (void)OQ_LoadJsonConfig(path);
            return;
        }
    }
#ifdef _WIN32
    {
        char exe_path[MAX_PATH] = {0};
        char exe_dir[MAX_PATH] = {0};
        if (GetModuleFileNameA(NULL, exe_path, sizeof(exe_path))) {
            char *last_slash = strrchr(exe_path, '\\');
            if (last_slash) {
                int dir_len = (int)(last_slash - exe_path);
                if (dir_len > 0 && dir_len < (int)sizeof(exe_dir)) {
                    memcpy(exe_dir, exe_path, (size_t)dir_len);
                    exe_dir[dir_len] = 0;
                    q_snprintf(path, sizeof(path), "%s\\oasisstar.json", exe_dir);
                    if (OQ_SaveJsonConfig(path)) {
                        q_strlcpy(g_json_config_path, path, sizeof(g_json_config_path));
                        (void)OQ_LoadJsonConfig(path);
                        Con_Printf("OQuake: Created default oasisstar.json: %s\n", path);
                        return;
                    }
                }
            }
        }
    }
#elif defined(__linux__)
    {
        char self[512];
        ssize_t n = readlink("/proc/self/exe", self, sizeof(self) - 1);
        if (n > 0) {
            self[n] = 0;
            {
                char *slash = strrchr(self, '/');
                if (slash) {
                    *slash = 0;
                    q_snprintf(path, sizeof(path), "%s/oasisstar.json", self);
                    if (OQ_SaveJsonConfig(path)) {
                        q_strlcpy(g_json_config_path, path, sizeof(g_json_config_path));
                        (void)OQ_LoadJsonConfig(path);
                        Con_Printf("OQuake: Created default oasisstar.json: %s\n", path);
                        return;
                    }
                }
            }
        }
    }
#endif
    {
        static const char *fallbacks[] = { "build/oasisstar.json", "oasisstar.json", NULL };
        int i;
        for (i = 0; fallbacks[i]; i++) {
            if (OQ_SaveJsonConfig(fallbacks[i])) {
                q_strlcpy(g_json_config_path, fallbacks[i], sizeof(g_json_config_path));
                (void)OQ_LoadJsonConfig(fallbacks[i]);
                Con_Printf("OQuake: Created default oasisstar.json: %s\n", fallbacks[i]);
                return;
            }
        }
    }
}

/* Get file modification time (Windows) */
#ifdef _WIN32
static time_t OQ_GetFileTime(const char *path) {
    WIN32_FIND_DATAA findData;
    HANDLE hFind = FindFirstFileA(path, &findData);
    if (hFind == INVALID_HANDLE_VALUE) return 0;
    FindClose(hFind);
    
    FILETIME ft = findData.ftLastWriteTime;
    ULARGE_INTEGER ul;
    ul.LowPart = ft.dwLowDateTime;
    ul.HighPart = ft.dwHighDateTime;
    return (time_t)(ul.QuadPart / 10000000ULL - 11644473600ULL);
}
#else
static time_t OQ_GetFileTime(const char *path) {
    struct stat st;
    if (stat(path, &st) == 0) return st.st_mtime;
    return 0;
}
#endif

#define OQ_CFG_MAX_SIZE (256 * 1024)

/* Returns 1 if line should be removed (OQuake STAR cvar or our comment). */
static int OQ_IsOQuakeCfgLine(const char *line) {
    while (*line == ' ' || *line == '\t') line++;
    if (strstr(line, "// OQuake STAR API Configuration") != NULL) return 1;
    if (strncmp(line, "set oquake_star_", 15) == 0) return 1;
    if (strncmp(line, "set oasis_star_beam_face", 24) == 0) return 1;
    return 0;
}

/* Save config to Quake config.cfg: update in place (strip old OQuake lines, append one block). */
static int OQ_SaveQuakeConfig(const char *cfg_path) {
    char *buf = NULL;
    size_t cap = OQ_CFG_MAX_SIZE;
    size_t len = 0;
    FILE *f = fopen(cfg_path, "rb");
    if (f) {
        buf = (char *)malloc(cap);
        if (buf) {
            len = fread(buf, 1, cap - 1, f);
            buf[len] = '\0';
        }
        fclose(f);
    }
    f = fopen(cfg_path, "w");
    if (!f) {
        if (buf) free(buf);
        return 0;
    }
    if (buf && len > 0) {
        const char *p = buf;
        while (*p) {
            const char *eol = strchr(p, '\n');
            if (!eol) eol = p + strlen(p);
            if (eol > p) {
                size_t linelen = (size_t)(eol - p);
                if (linelen < 2048) {
                    char line[2048];
                    if (linelen >= sizeof(line)) linelen = sizeof(line) - 1;
                    memcpy(line, p, linelen);
                    line[linelen] = '\0';
                    if (!OQ_IsOQuakeCfgLine(line))
                        fwrite(p, 1, (size_t)(eol - p), f);
                } else {
                    fwrite(p, 1, (size_t)(eol - p), f);
                }
            }
            if (*eol == '\n') eol++;
            p = eol;
        }
        free(buf);
    }
    {
        const char *star_url = oquake_ogengine_url.string;
        const char *oasis_url = oquake_oasis_api_url.string;
        fprintf(f, "\n// OQuake STAR API Configuration (auto-generated)\n");
        fprintf(f, "set oquake_star_config_file \"%s\"\n", oquake_star_config_file.string ? oquake_star_config_file.string : "json");
        fprintf(f, "set oquake_ogengine_url \"%s\"\n", star_url ? star_url : "");
        fprintf(f, "set oquake_oasis_api_url \"%s\"\n", oasis_url ? oasis_url : "");
        fprintf(f, "set oquake_star_transport \"%s\"\n", oquake_star_transport.string ? oquake_star_transport.string : "remote");
        fprintf(f, "set oquake_oasis_dna_path \"%s\"\n", oquake_oasis_dna_path.string ? oquake_oasis_dna_path.string : "");
        fprintf(f, "set oasis_star_beam_face \"%d\"\n", (int)oasis_star_beam_face.value);
        fprintf(f, "set oquake_star_stack_armor \"%s\"\n", oquake_star_stack_armor.string);
        fprintf(f, "set oquake_star_stack_weapons \"%s\"\n", oquake_star_stack_weapons.string);
        fprintf(f, "set oquake_star_stack_powerups \"%s\"\n", oquake_star_stack_powerups.string);
        fprintf(f, "set oquake_star_stack_keys \"%s\"\n", oquake_star_stack_keys.string);
        fprintf(f, "set oquake_star_stack_sigils \"%s\"\n", oquake_star_stack_sigils.string);
        fprintf(f, "set oquake_star_mint_weapons \"%s\"\n", atoi(oquake_star_mint_weapons.string) ? "1" : "0");
        fprintf(f, "set oquake_star_mint_armor \"%s\"\n", atoi(oquake_star_mint_armor.string) ? "1" : "0");
        fprintf(f, "set oquake_star_mint_powerups \"%s\"\n", atoi(oquake_star_mint_powerups.string) ? "1" : "0");
        fprintf(f, "set oquake_star_mint_keys \"%s\"\n", atoi(oquake_star_mint_keys.string) ? "1" : "0");
        fprintf(f, "set oquake_star_max_health \"%s\"\n", oquake_star_max_health.string ? oquake_star_max_health.string : "100");
        fprintf(f, "set oquake_star_max_armor \"%s\"\n", oquake_star_max_armor.string ? oquake_star_max_armor.string : "100");
        fprintf(f, "set oquake_star_always_allow_pickup_if_max \"%s\"\n", atoi(oquake_star_always_allow_pickup_if_max.string) ? "1" : "0");
        fprintf(f, "set oquake_star_always_add_items_to_inventory \"%s\"\n", atoi(oquake_star_always_add_items_to_inventory.string) ? "1" : "0");
        fprintf(f, "set oquake_star_use_health_on_pickup \"%s\"\n", atoi(oquake_star_use_health_on_pickup.string) ? "1" : "0");
        fprintf(f, "set oquake_star_use_armor_on_pickup \"%s\"\n", atoi(oquake_star_use_armor_on_pickup.string) ? "1" : "0");
        fprintf(f, "set oquake_star_use_powerup_on_pickup \"%s\"\n", atoi(oquake_star_use_powerup_on_pickup.string) ? "1" : "0");
        fprintf(f, "set oquake_star_nft_provider \"%s\"\n", oquake_star_nft_provider.string ? oquake_star_nft_provider.string : "SolanaOASIS");
        fprintf(f, "set oquake_star_send_to_address_after_minting \"%s\"\n", oquake_star_send_to_address_after_minting.string ? oquake_star_send_to_address_after_minting.string : "");
    }
    fclose(f);
    return 1;
}

/** Write current STAR cvars to oasisstar.json and config.cfg. Used on exit, star config save, star stack, star face. */
static void OQ_SaveStarConfigToFiles(void) {
    char json_path[512] = {0}, cfg_path[512] = {0};
    int found_json = g_json_config_path[0] ? 1 : 0;
    if (found_json)
        q_strlcpy(json_path, g_json_config_path, sizeof(json_path));
    else
        found_json = OQ_FindConfigFile("oasisstar.json", json_path, sizeof(json_path));
    if (OQ_FindConfigFile("config.cfg", cfg_path, sizeof(cfg_path)))
        OQ_SaveQuakeConfig(cfg_path);
    if (found_json)
        OQ_SaveJsonConfig(json_path);
}

/* Sync config files - load from newer, save to older */
static void OQ_SyncConfigFiles(const char *cfg_path, const char *json_path) {
    time_t cfg_time = 0, json_time = 0;
    int cfg_exists = 0, json_exists = 0;
    
    if (cfg_path) {
        cfg_time = OQ_GetFileTime(cfg_path);
        cfg_exists = (cfg_time > 0);
    }
    if (json_path) {
        json_time = OQ_GetFileTime(json_path);
        json_exists = (json_time > 0);
    }
    
    if (!cfg_exists && !json_exists) return; /* Neither exists */
    
    if (cfg_exists && json_exists) {
        /* Both exist - load from newer, sync to older */
        if (cfg_time > json_time) {
            /* config.cfg is newer - already loaded, save to JSON */
            OQ_SaveJsonConfig(json_path);
        } else if (json_time > cfg_time) {
            /* JSON is newer - load from JSON, save to config.cfg */
            if (OQ_LoadJsonConfig(json_path)) {
                OQ_SaveQuakeConfig(cfg_path);
            }
        }
    } else if (json_exists && !cfg_exists) {
        /* Only JSON exists - load it */
        OQ_LoadJsonConfig(json_path);
    }
    /* If only cfg exists, it's already loaded */
}

/* Forward declaration */
// static void OQ_DebugMode_f(void); // Temporarily disabled

/*-----------------------------------------------------------------------------
 * OQ_StarConfig_f - Show STAR config. Defined here so it is visible when
 * Cmd_AddCommand(..., OQ_StarConfig_f) is used in OQuake_STAR_Init (MSVC needs def before use).
 *-----------------------------------------------------------------------------*/
static void OQ_StarConfig_f(void) {
    const char* star_url = oquake_ogengine_url.string;
    const char* oasis_url = oquake_oasis_api_url.string;
    int using_defaults = 0;
    if (star_url && star_url[0] && strcmp(star_url, "https://star-api.oasisplatform.world/api") == 0)
        using_defaults = 1;
    if (oasis_url && oasis_url[0] && strcmp(oasis_url, "https://api.oasisplatform.world") == 0)
        using_defaults = 1;
    Con_Printf("\n");
    Con_Printf("OQuake STAR Configuration:\n");
    if (using_defaults) {
        Con_Printf("  [WARNING: Using default values - config file may not be loaded]\n");
        Con_Printf("  Try running: exec config.cfg  or  star reloadconfig\n");
        Con_Printf("\n");
    }
    Con_Printf("  Config file: %s\n", oquake_star_config_file.string && oquake_star_config_file.string[0] ? oquake_star_config_file.string : "json");
    Con_Printf("  STAR API URL: %s\n", star_url && star_url[0] ? star_url : "(default: https://oasisweb4.com/star/api)");
    Con_Printf("  OASIS API URL: %s\n", oasis_url && oasis_url[0] ? oasis_url : "(default: https://oasisweb4.com/api)");
    Con_Printf("  Username: %s\n", oquake_star_username.string && oquake_star_username.string[0] ? oquake_star_username.string : "(not set)");
    Con_Printf("  Password: %s\n", oquake_star_password.string && oquake_star_password.string[0] ? "***" : "(not set)");
    Con_Printf("  API Key: %s\n", oquake_ogengine_key.string && oquake_ogengine_key.string[0] ? "***" : "(not set)");
    Con_Printf("  Avatar ID: %s\n", oquake_star_avatar_id.string && oquake_star_avatar_id.string[0] ? oquake_star_avatar_id.string : "(not set)");
    Con_Printf("  Beam face: %s\n", oasis_star_beam_face.value > 0.5f ? "on" : "off");
    Con_Printf("\n");
    Con_Printf("  Stack (1) / Unlock (0) - ammo always stacks:\n");
    Con_Printf("    stack_armor:    %s\n", (oquake_star_stack_armor.string && atoi(oquake_star_stack_armor.string)) ? "1 (stack)" : "0 (unlock)");
    Con_Printf("    stack_weapons:  %s\n", (oquake_star_stack_weapons.string && atoi(oquake_star_stack_weapons.string)) ? "1 (stack)" : "0 (unlock)");
    Con_Printf("    stack_powerups: %s\n", (oquake_star_stack_powerups.string && atoi(oquake_star_stack_powerups.string)) ? "1 (stack)" : "0 (unlock)");
    Con_Printf("    stack_keys:     %s\n", (oquake_star_stack_keys.string && atoi(oquake_star_stack_keys.string)) ? "1 (stack)" : "0 (unlock)");
    Con_Printf("    stack_sigils:   %s (OQuake only)\n", (oquake_star_stack_sigils.string && atoi(oquake_star_stack_sigils.string)) ? "1 (stack)" : "0 (unlock)");
    Con_Printf("\n");
    Con_Printf("  Mint NFT when collecting (1=on, 0=off):\n");
    Con_Printf("    mint_weapons:   %s\n", (oquake_star_mint_weapons.string && atoi(oquake_star_mint_weapons.string)) ? "1" : "0");
    Con_Printf("    mint_armor:     %s\n", (oquake_star_mint_armor.string && atoi(oquake_star_mint_armor.string)) ? "1" : "0");
    Con_Printf("    mint_powerups:  %s\n", (oquake_star_mint_powerups.string && atoi(oquake_star_mint_powerups.string)) ? "1" : "0");
    Con_Printf("    mint_keys:      %s\n", (oquake_star_mint_keys.string && atoi(oquake_star_mint_keys.string)) ? "1" : "0");
    Con_Printf("\n");
    Con_Printf("  Mint NFT when killing monster (1=on, 0=off). Set: star mint monster <name> <0|1>\n");
    {
        int i, j;
        for (i = 0; i < OQ_MONSTER_COUNT && i < OQ_MONSTER_FLAGS_MAX; i++) {
            int already = 0;
            for (j = 0; j < i; j++)
                if (strcmp(OQUAKE_MONSTERS[j].config_key, OQUAKE_MONSTERS[i].config_key) == 0) { already = 1; break; }
            if (already) continue;
            Con_Printf("    %s  mint_monster_%s: %s\n", OQUAKE_MONSTERS[i].display_name, OQUAKE_MONSTERS[i].config_key, g_oq_mint_monster_flags[i] ? "1" : "0");
        }
    }
    Con_Printf("  NFT mint provider: %s\n", oquake_star_nft_provider.string && oquake_star_nft_provider.string[0] ? oquake_star_nft_provider.string : "SolanaOASIS");
    Con_Printf("  Send to address after minting: %s\n", oquake_star_send_to_address_after_minting.string && oquake_star_send_to_address_after_minting.string[0] ? oquake_star_send_to_address_after_minting.string : "(none)");
    Con_Printf("\n");
    Con_Printf("  max_health: %s  max_armor: %s  \n", oquake_star_max_health.string && oquake_star_max_health.string[0] ? oquake_star_max_health.string : "100", oquake_star_max_armor.string && oquake_star_max_armor.string[0] ? oquake_star_max_armor.string : "100");
    Con_Printf("  always_allow_pickup_if_max: %s  (1=at max still pick up into STAR)\n", (oquake_star_always_allow_pickup_if_max.string && atoi(oquake_star_always_allow_pickup_if_max.string)) ? "1" : "0");
    Con_Printf("  always_add_items_to_inventory: %s  (1=always add to STAR even when engine uses it)\n", (oquake_star_always_add_items_to_inventory.string && atoi(oquake_star_always_add_items_to_inventory.string)) ? "1" : "0");
    Con_Printf("  use_health_on_pickup: %s  (0=below max -> inventory only; 1=standard)\n", (oquake_star_use_health_on_pickup.string && atoi(oquake_star_use_health_on_pickup.string)) ? "1" : "0");
    Con_Printf("  use_armor_on_pickup: %s  (0=below max -> inventory only; 1=standard)\n", (oquake_star_use_armor_on_pickup.string && atoi(oquake_star_use_armor_on_pickup.string)) ? "1" : "0");
    Con_Printf("  use_powerup_on_pickup: %s  (0=below max -> inventory only; 1=standard)\n", (oquake_star_use_powerup_on_pickup.string && atoi(oquake_star_use_powerup_on_pickup.string)) ? "1" : "0");
    Con_Printf("\n");
    Con_Printf("To set: star pickup ifmax <0|1>   star pickup all <0|1>\n");
    Con_Printf("        star stack <armor|weapons|powerups|keys|sigils> <0|1> (sigils = OQuake only)\n");
    Con_Printf("        star mint <armor|weapons|powerups|keys> <0|1>\n");
    Con_Printf("        star mint monster <name> <0|1>  (e.g. star mint monster oquake_ogre 0)\n");
    Con_Printf("        star nftprovider <name>\n");
     Con_Printf("\n");
    Con_Printf("URLs: star seturl <url>   star setoasisurl <url>\n");
    Con_Printf("Config file: star configfile json|cfg\n");
    Con_Printf("To save now: star config save (also saved on exit)\n");
    Con_Printf("Auth: set oquake_star_username \"...\" or star beamin <user> <pass>\n");
    Con_Printf("\n");
}

void OQuake_STAR_Init(void) {
    ogengine_sync_init();
    ogengine_sync_set_add_item_log_cb(OQ_AddItemLogCb, NULL);
    ogengine_result_t result;
    const char* username;
    const char* password;

    Cvar_RegisterVariable(&oasis_star_anorak_face);
    Cvar_SetValueQuick(&oasis_star_anorak_face, 0);
    Cvar_RegisterVariable(&oasis_star_beam_face);
    Cvar_RegisterVariable(&oquake_star_config_file); /* Register this first so we can check it */
    Cvar_RegisterVariable(&oquake_ogengine_url);
    Cvar_RegisterVariable(&oquake_oasis_api_url);
    Cvar_RegisterVariable(&oquake_star_transport);
    Cvar_RegisterVariable(&oquake_oasis_dna_path);
    Cvar_RegisterVariable(&oquake_star_username);
    Cvar_RegisterVariable(&oquake_star_password);
    Cvar_RegisterVariable(&oquake_ogengine_key);
    Cvar_RegisterVariable(&oquake_star_avatar_id);
    Cvar_RegisterVariable(&oquake_star_stack_armor);
    Cvar_RegisterVariable(&oquake_star_stack_weapons);
    Cvar_RegisterVariable(&oquake_star_stack_powerups);
    Cvar_RegisterVariable(&oquake_star_stack_keys);
    Cvar_RegisterVariable(&oquake_star_stack_sigils);
    Cvar_RegisterVariable(&oquake_star_mint_weapons);
    Cvar_RegisterVariable(&oquake_star_mint_armor);
    Cvar_RegisterVariable(&oquake_star_mint_powerups);
    Cvar_RegisterVariable(&oquake_star_mint_keys);
    Cvar_RegisterVariable(&oquake_star_nft_provider);
    Cvar_RegisterVariable(&oquake_star_send_to_address_after_minting);
    Cvar_RegisterVariable(&oquake_star_max_health);
    Cvar_RegisterVariable(&oquake_star_max_armor);
    Cvar_RegisterVariable(&oquake_star_always_allow_pickup_if_max);
    Cvar_RegisterVariable(&oquake_star_always_add_items_to_inventory);
    Cvar_RegisterVariable(&oquake_star_use_health_on_pickup);
    Cvar_RegisterVariable(&oquake_star_use_armor_on_pickup);
    Cvar_RegisterVariable(&oquake_star_use_powerup_on_pickup);
    Cvar_RegisterVariable(&oquake_hud_show_xp);
    Cvar_RegisterVariable(&oquake_hud_show_beamed);
    Cvar_RegisterVariable(&oq_practice);
    Cvar_RegisterVariable(&oquake_star_cross_game_log);

    /* Default all monster mint flags to 1 (load from JSON may override) */
    {
        int i;
        for (i = 0; i < OQ_MONSTER_FLAGS_MAX; i++)
            g_oq_mint_monster_flags[i] = 1;
    }

    if (!g_star_console_registered) {
        Cmd_AddCommand("star", OQuake_STAR_Console_f);
        Cmd_AddCommand("starconfig", OQ_StarConfig_f);
        Cmd_AddCommand("star_config", OQ_StarConfig_f);   /* Alias: use if "star config" is unrecognized (e.g. engine tokenizes) */
        Cmd_AddCommand("star config", OQ_StarConfig_f);   /* Some engines treat "star config" as one command name */
        Cmd_AddCommand("oasis_inventory_toggle", OQ_InventoryToggle_f);
        Cmd_AddCommand("oasis_inventory_prevtab", OQ_InventoryPrevTab_f);
        Cmd_AddCommand("oasis_inventory_nexttab", OQ_InventoryNextTab_f);
        Cmd_AddCommand("oasis_reload_config", OQ_ReloadConfig_f);
        Cmd_AddCommand("oquake_use_health", OQ_UseHealth_f);
        Cmd_AddCommand("oquake_use_armor", OQ_UseArmor_f);
        g_star_console_registered = 1;
        /* Default: I key opens OASIS inventory if not already bound */
        {
            int kn = Key_StringToKeynum("i");
            if (kn >= 0 && kn < MAX_KEYS && (!keybindings[kn] || !keybindings[kn][0]))
                Key_SetBinding(kn, "oasis_inventory_toggle");
        }
        /* Q = quest popup (like ODOOM) */
        Cmd_AddCommand("oquake_quest_toggle", OQ_QuestToggle_f);
        {
            int kq = Key_StringToKeynum("q");
            if (kq >= 0 && kq < MAX_KEYS && (!keybindings[kq] || !keybindings[kq][0]))
                Key_SetBinding(kq, "oquake_quest_toggle");
        }
        /* C = use health, F = use armor (like ODOOM) */
        {
            int kc = Key_StringToKeynum("c");
            int kf = Key_StringToKeynum("f");
            if (kc >= 0 && kc < MAX_KEYS && (!keybindings[kc] || !keybindings[kc][0]))
                Key_SetBinding(kc, "oquake_use_health");
            if (kf >= 0 && kf < MAX_KEYS && (!keybindings[kf] || !keybindings[kf][0]))
                Key_SetBinding(kf, "oquake_use_armor");
        }
        /* B / X: HUD toggles (ODOOM leaves unbound so raw key works). Do not override custom binds. */
        {
            int kb = Key_StringToKeynum("b");
            int kx = Key_StringToKeynum("x");
            if (kb >= 0 && kb < MAX_KEYS && (!keybindings[kb] || !keybindings[kb][0]))
                Key_SetBinding(kb, "");
            if (kx >= 0 && kx < MAX_KEYS && (!keybindings[kx] || !keybindings[kx][0]))
                Key_SetBinding(kx, "");
        }
    }

    /* Try to auto-load config from config.cfg or oasisstar.json */
    /* Default is to use oasisstar.json to avoid Quake's exec overwriting values */
    {
        int config_loaded = 0;
        char found_cfg_path[512] = {0};
        char found_json_path[512] = {0};
        
        /* Check which config file type to use (default: json) */
        const char *config_type = oquake_star_config_file.string;
        int use_json = 1; /* Default to JSON */
        if (config_type && config_type[0] && q_strcasecmp(config_type, "cfg") == 0) {
            use_json = 0;
        }
        
        /* Find both files */
        int found_cfg = OQ_FindConfigFile("config.cfg", found_cfg_path, sizeof(found_cfg_path));
        int found_json = OQ_FindConfigFile("oasisstar.json", found_json_path, sizeof(found_json_path));
        
        /* Show config preference */
        Con_Printf("OQuake: Config preference: %s\n", use_json ? "oasisstar.json" : "config.cfg");
        
        /* If JSON not found but config.cfg exists, load config.cfg first to get values, then create JSON */
        if (!found_json && found_cfg && use_json) {
            /* Load from config.cfg first to populate CVARs */
            FILE *f = fopen(found_cfg_path, "r");
            if (f) {
                char line[256];
                while (fgets(line, sizeof(line), f)) {
                    char *p = line;
                    while (*p && (*p == ' ' || *p == '\t')) p++;
                    if (*p == '\n' || *p == '\r' || *p == 0) continue;
                    if (*p == '/' && p[1] == '/') continue;
                    if (*p == '#') continue;
                    
                    if (strncmp(p, "set ", 4) == 0) {
                        p += 4;
                        while (*p && (*p == ' ' || *p == '\t')) p++;
                        
                        char cvar_name[64] = {0};
                        char cvar_value[256] = {0};
                        int n = 0;
                        
                        while (*p && *p != ' ' && *p != '\t' && *p != '\n' && *p != '\r' && n < sizeof(cvar_name) - 1) {
                            cvar_name[n++] = *p++;
                        }
                        
                        if (n > 0) {
                            cvar_name[n] = 0;
                            while (*p && (*p == ' ' || *p == '\t')) p++;
                            
                            if (*p == '"') {
                                p++;
                                n = 0;
                                while (*p && *p != '"' && *p != '\n' && *p != '\r' && n < sizeof(cvar_value) - 1) {
                                    cvar_value[n++] = *p++;
                                }
                            } else {
                                n = 0;
                                while (*p && *p != ' ' && *p != '\t' && *p != '\n' && *p != '\r' && n < sizeof(cvar_value) - 1) {
                                    cvar_value[n++] = *p++;
                                }
                            }
                            
                            if (n > 0) {
                                cvar_value[n] = 0;
                                if (strcmp(cvar_name, "oquake_star_config_file") == 0) {
                                    Cvar_Set("oquake_star_config_file", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_ogengine_url") == 0) {
                                    Cvar_Set("oquake_ogengine_url", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_oasis_api_url") == 0) {
                                    Cvar_Set("oquake_oasis_api_url", cvar_value);
                                } else if (strcmp(cvar_name, "oasis_star_beam_face") == 0) {
                                    Cvar_SetValueQuick(&oasis_star_beam_face, atoi(cvar_value));
                                } else if (strcmp(cvar_name, "oquake_star_stack_armor") == 0) {
                                    Cvar_Set("oquake_star_stack_armor", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_stack_weapons") == 0) {
                                    Cvar_Set("oquake_star_stack_weapons", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_stack_powerups") == 0) {
                                    Cvar_Set("oquake_star_stack_powerups", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_stack_keys") == 0) {
                                    Cvar_Set("oquake_star_stack_keys", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_stack_sigils") == 0) {
                                    Cvar_Set("oquake_star_stack_sigils", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_mint_weapons") == 0) {
                                    Cvar_Set("oquake_star_mint_weapons", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_mint_armor") == 0) {
                                    Cvar_Set("oquake_star_mint_armor", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_mint_powerups") == 0) {
                                    Cvar_Set("oquake_star_mint_powerups", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_mint_keys") == 0) {
                                    Cvar_Set("oquake_star_mint_keys", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_max_health") == 0) {
                                    Cvar_Set("oquake_star_max_health", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_max_armor") == 0) {
                                    Cvar_Set("oquake_star_max_armor", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_always_allow_pickup_if_max") == 0) {
                                    Cvar_Set("oquake_star_always_allow_pickup_if_max", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_always_add_items_to_inventory") == 0) {
                                    Cvar_Set("oquake_star_always_add_items_to_inventory", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_use_health_on_pickup") == 0) {
                                    Cvar_Set("oquake_star_use_health_on_pickup", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_use_armor_on_pickup") == 0) {
                                    Cvar_Set("oquake_star_use_armor_on_pickup", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_use_powerup_on_pickup") == 0) {
                                    Cvar_Set("oquake_star_use_powerup_on_pickup", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_nft_provider") == 0) {
                                    Cvar_Set("oquake_star_nft_provider", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_send_to_address_after_minting") == 0) {
                                    Cvar_Set("oquake_star_send_to_address_after_minting", cvar_value);
                                }
                            }
                        }
                    }
                }
                fclose(f);
                config_loaded = 1;
                Con_Printf("OQuake: Loaded config from: %s\n", found_cfg_path);
                const char* star_url = oquake_ogengine_url.string;
                const char* oasis_url = oquake_oasis_api_url.string;
                if (star_url && star_url[0]) {
                    Con_Printf("OQuake: STAR API URL: %s\n", star_url);
                }
                if (oasis_url && oasis_url[0]) {
                    Con_Printf("OQuake: OASIS API URL: %s\n", oasis_url);
                }
                
                /* Now create JSON file in same directory */
                q_strlcpy(found_json_path, found_cfg_path, sizeof(found_json_path));
                char *slash = strrchr(found_json_path, '\\');
                if (!slash) slash = strrchr(found_json_path, '/');
                if (slash) {
                    q_strlcpy(slash + 1, "oasisstar.json", sizeof(found_json_path) - (slash + 1 - found_json_path));
                } else {
                    q_strlcpy(found_json_path, "oasisstar.json", sizeof(found_json_path));
                }
                if (OQ_SaveJsonConfig(found_json_path)) {
                    found_json = 1; /* Mark as found so we use it next time */
                    Con_Printf("OQuake: Created JSON config: %s\n", found_json_path);
                }
            }
        }
        
        /* Load based on preference and availability */
        if (use_json && found_json) {
            /* Prefer JSON - load it */
            if (OQ_LoadJsonConfig(found_json_path)) {
                config_loaded = 1;
                Con_Printf("OQuake: Loaded config from: %s\n", found_json_path);
                const char* star_url = oquake_ogengine_url.string;
                const char* oasis_url = oquake_oasis_api_url.string;
                if (star_url && star_url[0]) {
                    Con_Printf("OQuake: STAR API URL: %s\n", star_url);
                }
                if (oasis_url && oasis_url[0]) {
                    Con_Printf("OQuake: OASIS API URL: %s\n", oasis_url);
                }
                /* Sync to config.cfg if it exists */
                if (found_cfg) {
                    OQ_SyncConfigFiles(found_cfg_path, found_json_path);
                }
            }
        } else if (!use_json && found_cfg) {
            /* Prefer config.cfg - load it */
            FILE *f = fopen(found_cfg_path, "r");
            if (f) {
                char line[256];
                while (fgets(line, sizeof(line), f)) {
                    char *p = line;
                    while (*p && (*p == ' ' || *p == '\t')) p++;
                    if (*p == '\n' || *p == '\r' || *p == 0) continue;
                    if (*p == '/' && p[1] == '/') continue;
                    if (*p == '#') continue;
                    
                    if (strncmp(p, "set ", 4) == 0) {
                        p += 4;
                        while (*p && (*p == ' ' || *p == '\t')) p++;
                        
                        char cvar_name[64] = {0};
                        char cvar_value[256] = {0};
                        int n = 0;
                        
                        while (*p && *p != ' ' && *p != '\t' && *p != '\n' && *p != '\r' && n < sizeof(cvar_name) - 1) {
                            cvar_name[n++] = *p++;
                        }
                        
                        if (n > 0) {
                            cvar_name[n] = 0;
                            while (*p && (*p == ' ' || *p == '\t')) p++;
                            
                            if (*p == '"') {
                                p++;
                                n = 0;
                                while (*p && *p != '"' && *p != '\n' && *p != '\r' && n < sizeof(cvar_value) - 1) {
                                    cvar_value[n++] = *p++;
                                }
                            } else {
                                n = 0;
                                while (*p && *p != ' ' && *p != '\t' && *p != '\n' && *p != '\r' && n < sizeof(cvar_value) - 1) {
                                    cvar_value[n++] = *p++;
                                }
                            }
                            
                            if (n > 0) {
                                cvar_value[n] = 0;
                                if (strcmp(cvar_name, "oquake_star_config_file") == 0) {
                                    Cvar_Set("oquake_star_config_file", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_ogengine_url") == 0) {
                                    Cvar_Set("oquake_ogengine_url", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_oasis_api_url") == 0) {
                                    Cvar_Set("oquake_oasis_api_url", cvar_value);
                                } else if (strcmp(cvar_name, "oasis_star_beam_face") == 0) {
                                    Cvar_SetValueQuick(&oasis_star_beam_face, atoi(cvar_value));
                                } else if (strcmp(cvar_name, "oquake_star_stack_armor") == 0) {
                                    Cvar_Set("oquake_star_stack_armor", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_stack_weapons") == 0) {
                                    Cvar_Set("oquake_star_stack_weapons", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_stack_powerups") == 0) {
                                    Cvar_Set("oquake_star_stack_powerups", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_stack_keys") == 0) {
                                    Cvar_Set("oquake_star_stack_keys", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_stack_sigils") == 0) {
                                    Cvar_Set("oquake_star_stack_sigils", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_mint_weapons") == 0) {
                                    Cvar_Set("oquake_star_mint_weapons", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_mint_armor") == 0) {
                                    Cvar_Set("oquake_star_mint_armor", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_mint_powerups") == 0) {
                                    Cvar_Set("oquake_star_mint_powerups", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_mint_keys") == 0) {
                                    Cvar_Set("oquake_star_mint_keys", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_max_health") == 0) {
                                    Cvar_Set("oquake_star_max_health", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_max_armor") == 0) {
                                    Cvar_Set("oquake_star_max_armor", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_always_allow_pickup_if_max") == 0) {
                                    Cvar_Set("oquake_star_always_allow_pickup_if_max", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_always_add_items_to_inventory") == 0) {
                                    Cvar_Set("oquake_star_always_add_items_to_inventory", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_use_health_on_pickup") == 0) {
                                    Cvar_Set("oquake_star_use_health_on_pickup", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_use_armor_on_pickup") == 0) {
                                    Cvar_Set("oquake_star_use_armor_on_pickup", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_use_powerup_on_pickup") == 0) {
                                    Cvar_Set("oquake_star_use_powerup_on_pickup", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_nft_provider") == 0) {
                                    Cvar_Set("oquake_star_nft_provider", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_send_to_address_after_minting") == 0) {
                                    Cvar_Set("oquake_star_send_to_address_after_minting", cvar_value);
                                }
                            }
                        }
                    }
                }
                fclose(f);
                config_loaded = 1;
                Con_Printf("OQuake: Loaded config from: %s\n", found_cfg_path);
                const char* star_url = oquake_ogengine_url.string;
                const char* oasis_url = oquake_oasis_api_url.string;
                if (star_url && star_url[0]) {
                    Con_Printf("OQuake: STAR API URL: %s\n", star_url);
                }
                if (oasis_url && oasis_url[0]) {
                    Con_Printf("OQuake: OASIS API URL: %s\n", oasis_url);
                }
                /* Sync to JSON if it exists */
                if (found_json) {
                    OQ_SyncConfigFiles(found_cfg_path, found_json_path);
                }
            }
        } else if (found_json) {
            /* Fallback: use JSON if available */
            if (OQ_LoadJsonConfig(found_json_path)) {
                config_loaded = 1;
                Con_Printf("OQuake: Loaded config from (fallback): %s\n", found_json_path);
                const char* star_url = oquake_ogengine_url.string;
                const char* oasis_url = oquake_oasis_api_url.string;
                if (star_url && star_url[0]) {
                    Con_Printf("OQuake: STAR API URL: %s\n", star_url);
                }
                if (oasis_url && oasis_url[0]) {
                    Con_Printf("OQuake: OASIS API URL: %s\n", oasis_url);
                }
            }
        } else if (found_cfg) {
            /* Fallback: use config.cfg if available */
            FILE *f = fopen(found_cfg_path, "r");
            if (f) {
                char line[256];
                while (fgets(line, sizeof(line), f)) {
                    char *p = line;
                    while (*p && (*p == ' ' || *p == '\t')) p++;
                    if (*p == '\n' || *p == '\r' || *p == 0) continue;
                    if (*p == '/' && p[1] == '/') continue;
                    if (*p == '#') continue;
                    
                    if (strncmp(p, "set ", 4) == 0) {
                        p += 4;
                        while (*p && (*p == ' ' || *p == '\t')) p++;
                        
                        char cvar_name[64] = {0};
                        char cvar_value[256] = {0};
                        int n = 0;
                        
                        while (*p && *p != ' ' && *p != '\t' && *p != '\n' && *p != '\r' && n < sizeof(cvar_name) - 1) {
                            cvar_name[n++] = *p++;
                        }
                        
                        if (n > 0) {
                            cvar_name[n] = 0;
                            while (*p && (*p == ' ' || *p == '\t')) p++;
                            
                            if (*p == '"') {
                                p++;
                                n = 0;
                                while (*p && *p != '"' && *p != '\n' && *p != '\r' && n < sizeof(cvar_value) - 1) {
                                    cvar_value[n++] = *p++;
                                }
                            } else {
                                n = 0;
                                while (*p && *p != ' ' && *p != '\t' && *p != '\n' && *p != '\r' && n < sizeof(cvar_value) - 1) {
                                    cvar_value[n++] = *p++;
                                }
                            }
                            
                            if (n > 0) {
                                cvar_value[n] = 0;
                                if (strcmp(cvar_name, "oquake_star_config_file") == 0) {
                                    Cvar_Set("oquake_star_config_file", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_ogengine_url") == 0) {
                                    Cvar_Set("oquake_ogengine_url", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_oasis_api_url") == 0) {
                                    Cvar_Set("oquake_oasis_api_url", cvar_value);
                                } else if (strcmp(cvar_name, "oasis_star_beam_face") == 0) {
                                    Cvar_SetValueQuick(&oasis_star_beam_face, atoi(cvar_value));
                                } else if (strcmp(cvar_name, "oquake_star_stack_armor") == 0) {
                                    Cvar_Set("oquake_star_stack_armor", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_stack_weapons") == 0) {
                                    Cvar_Set("oquake_star_stack_weapons", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_stack_powerups") == 0) {
                                    Cvar_Set("oquake_star_stack_powerups", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_stack_keys") == 0) {
                                    Cvar_Set("oquake_star_stack_keys", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_stack_sigils") == 0) {
                                    Cvar_Set("oquake_star_stack_sigils", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_mint_weapons") == 0) {
                                    Cvar_Set("oquake_star_mint_weapons", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_mint_armor") == 0) {
                                    Cvar_Set("oquake_star_mint_armor", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_mint_powerups") == 0) {
                                    Cvar_Set("oquake_star_mint_powerups", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_mint_keys") == 0) {
                                    Cvar_Set("oquake_star_mint_keys", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_max_health") == 0) {
                                    Cvar_Set("oquake_star_max_health", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_max_armor") == 0) {
                                    Cvar_Set("oquake_star_max_armor", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_always_allow_pickup_if_max") == 0) {
                                    Cvar_Set("oquake_star_always_allow_pickup_if_max", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_always_add_items_to_inventory") == 0) {
                                    Cvar_Set("oquake_star_always_add_items_to_inventory", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_use_health_on_pickup") == 0) {
                                    Cvar_Set("oquake_star_use_health_on_pickup", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_use_armor_on_pickup") == 0) {
                                    Cvar_Set("oquake_star_use_armor_on_pickup", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_use_powerup_on_pickup") == 0) {
                                    Cvar_Set("oquake_star_use_powerup_on_pickup", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_nft_provider") == 0) {
                                    Cvar_Set("oquake_star_nft_provider", cvar_value);
                                } else if (strcmp(cvar_name, "oquake_star_send_to_address_after_minting") == 0) {
                                    Cvar_Set("oquake_star_send_to_address_after_minting", cvar_value);
                                }
                            }
                        }
                    }
                }
                fclose(f);
                config_loaded = 1;
                Con_Printf("OQuake: Loaded config from (fallback): %s\n", found_cfg_path);
                const char* star_url = oquake_ogengine_url.string;
                const char* oasis_url = oquake_oasis_api_url.string;
                if (star_url && star_url[0]) {
                    Con_Printf("OQuake: STAR API URL: %s\n", star_url);
                }
                if (oasis_url && oasis_url[0]) {
                    Con_Printf("OQuake: OASIS API URL: %s\n", oasis_url);
                }
                /* Create JSON file from config.cfg if JSON doesn't exist */
                if (!found_json && found_json_path[0]) {
                    if (OQ_SaveJsonConfig(found_json_path)) {
                        Con_Printf("OQuake: Created JSON config: %s\n", found_json_path);
                    }
                }
            }
        }
        
        if (!config_loaded) {
            Con_Printf("OQuake: Config file not found in any standard location\n");
            Con_Printf("OQuake: Tried: config.cfg and oasisstar.json\n");
            Con_Printf("OQuake: Set oquake_star_config_file to \"json\" or \"cfg\" to choose format\n");
            /* Create default JSON file if neither exists */
            char default_json[512];
#ifdef _WIN32
            char exe_path[MAX_PATH] = {0};
            char exe_dir[MAX_PATH] = {0};
            if (GetModuleFileNameA(NULL, exe_path, sizeof(exe_path))) {
                char *last_slash = strrchr(exe_path, '\\');
                if (last_slash) {
                    int dir_len = last_slash - exe_path;
                    if (dir_len < sizeof(exe_dir)) {
                        memcpy(exe_dir, exe_path, dir_len);
                        exe_dir[dir_len] = 0;
                        q_snprintf(default_json, sizeof(default_json), "%s\\oasisstar.json", exe_dir);
                    } else {
                        q_strlcpy(default_json, "oasisstar.json", sizeof(default_json));
                    }
                } else {
                    q_strlcpy(default_json, "oasisstar.json", sizeof(default_json));
                }
            } else {
                q_strlcpy(default_json, "oasisstar.json", sizeof(default_json));
            }
#else
            q_strlcpy(default_json, "oasisstar.json", sizeof(default_json));
#endif
            if (OQ_SaveJsonConfig(default_json)) {
                Con_Printf("OQuake: Created default JSON config: %s\n", default_json);
                if (OQ_LoadJsonConfig(default_json)) {
                    config_loaded = 1;
                    Con_Printf("OQuake: Loaded default config from: %s\n", default_json);
                }
            }
        }
        
        /* Store JSON path for delayed reload (after Quake's exec config.cfg runs) */
        if (found_json && found_json_path[0]) {
            q_strlcpy(g_json_config_path, found_json_path, sizeof(g_json_config_path));
            g_oq_reapply_json_frames = 70;  /* Re-apply JSON after ~2s so mint etc. override config.cfg */
        } else if (!found_json && found_json_path[0]) {
            /* JSON will be created, store the path */
            q_strlcpy(g_json_config_path, found_json_path, sizeof(g_json_config_path));
            g_oq_reapply_json_frames = 70;
        }
        
        /* Queue delayed reload of JSON after Quake's exec config.cfg completes */
        /* This ensures our values aren't overwritten by Quake's config */
        if (use_json && g_json_config_path[0]) {
            extern void Cbuf_AddText(const char *text);
            Cbuf_AddText("wait 0.5; oasis_reload_config\n");
        }
        OQ_EnsureOasisstarJsonOnDisk();
    }

    /* Load config: CVAR first, then env var, then default */
    const char* config_url = oquake_ogengine_url.string;
    if (!config_url || !config_url[0]) {
        const char* env_url = getenv("OGENGINE_URL");
        if (env_url && env_url[0]) {
            config_url = env_url;
        } else {
            config_url = "https://star-api.oasisplatform.world/api";
        }
    }
    g_star_config.base_url = config_url;
    
    /* API key: CVAR -> env var */
    const char* config_api_key = oquake_ogengine_key.string;
    if (!config_api_key || !config_api_key[0]) {
        config_api_key = getenv("OGENGINE_KEY");
    }
    g_star_config.api_key = config_api_key;
    
    /* Avatar ID: CVAR -> env var */
    const char* config_avatar_id = oquake_star_avatar_id.string;
    if (!config_avatar_id || !config_avatar_id[0]) {
        config_avatar_id = getenv("STAR_AVATAR_ID");
    }
    g_star_config.avatar_id = config_avatar_id;
    
    g_star_config.timeout_seconds = 30;
    g_star_config.client_game_source = "OQUAKE";
    {
        const char *tr = oquake_star_transport.string;
        g_star_config.transport = (tr && q_strcasecmp(tr, "native") == 0) ? 1 : 0;
    }
    g_star_config.oasis_dna_path = (oquake_oasis_dna_path.string && oquake_oasis_dna_path.string[0]) ? oquake_oasis_dna_path.string : NULL;

    printf("\n********** GAME LOAD **********\n");
    result = oglib_edge_configure(&g_edge_settings);
    if (result == OGENGINE_SUCCESS) result = ogengine_init(&g_star_config);
    if (result != OGENGINE_SUCCESS) {
        printf("OQuake STAR API: Failed to initialize: %s\n", ogengine_get_last_error());
    } else {
        ogengine_set_operation_callback(OQ_StarApiOperationCallback, NULL);
        /* Always (re)apply WEB4 OASIS URL so auth/refresh use the correct host. Required for token auto-renew on restore. */
        {
            const char *oasis_url = oquake_oasis_api_url.string;
            const char *star_url = oquake_ogengine_url.string;
            if (oasis_url && oasis_url[0]) {
                ogengine_set_oasis_base_url(oasis_url);
            } else {
                const char *oe = getenv("OASIS_WEB4_API_BASE_URL");
                if (oe && oe[0])
                    ogengine_set_oasis_base_url(oe);
                else if (g_oq_saved_jwt[0]) {
                    static int s_logged_oasis_missing;
                    if (!s_logged_oasis_missing) {
                        s_logged_oasis_missing = 1;
                        printf("OQuake STAR API: oasis_api_url not set; token refresh may fail. Add \"oasis_api_url\" to oasisstar.json or OASIS_WEB4_API_BASE_URL.\n");
                    }
                }
            }
            /* Local dev: if STAR API is localhost but OASIS is still production default, use local OASIS so refresh works. */
            if (g_oq_saved_jwt[0] && star_url && strstr(star_url, "localhost") &&
                oasis_url && strstr(oasis_url, "oasisweb4.com")) {
                ogengine_set_oasis_base_url("http://localhost:5555");
            }
        }
        /* Username: CVAR -> env var */
        username = oquake_star_username.string;
        if (!username || !username[0]) {
            username = getenv("STAR_USERNAME");
        }
        /* Password: CVAR -> env var */
        password = oquake_star_password.string;
        if (!password || !password[0]) {
            password = getenv("STAR_PASSWORD");
        }
        if (username && password) {
            result = ogengine_authenticate(username, password);
            if (result == OGENGINE_SUCCESS) {
                g_star_initialized = 1;
                g_star_beamed_in = 1;
                OQ_ResetCrossGameBeamTransferState();
                ogengine_refresh_avatar_profile();
                ogengine_log_to_file("[OQuake] Init (username+password): beamed_in=1, profile refresh started");
                printf("OQuake STAR API: Authenticated. Cross-game assets enabled.\n");
            } else {
                printf("OQuake STAR API: SSO failed: %s\n", ogengine_get_last_error());
            }
        } else if (g_star_config.api_key && g_star_config.avatar_id) {
            g_star_initialized = 1;
            oq_kills = 0;
            g_star_beamed_in = 0;
            q_strlcpy(g_star_username, "Beaming in...", sizeof(g_star_username));
            if (ogengine_restore_session() != OGENGINE_SUCCESS)
                Con_Printf("Beam-in failed: %s\n", ogengine_get_last_error());
        } else if (g_oq_saved_jwt[0]) {
            /* Restore session from oasisstar.json so user stays logged in between sessions. */
            ogengine_log_to_file("\n********** OASIS SESSION RESTORE START **********");
            printf("\n********** OASIS SESSION RESTORE START **********\n");
            result = ogengine_set_saved_session(g_oq_saved_jwt);
            if (result == OGENGINE_SUCCESS) {
                if (g_oq_saved_refresh_token[0])
                    ogengine_set_refresh_token(g_oq_saved_refresh_token);
                g_star_initialized = 1;
                OQ_ResetCrossGameBeamTransferState();
                if (g_oq_saved_username[0])
                    q_strlcpy(g_star_username, g_oq_saved_username, sizeof(g_star_username));
                ogengine_restore_session();
                ogengine_log_to_file("[OQuake] Init (saved session): restore started, profile load will set beamed_in");
                printf("OQuake STAR API: Restoring saved session for %s...\n", g_oq_saved_username[0] ? g_oq_saved_username : "(avatar)");
            } else {
                printf("OQuake STAR API: Saved session invalid: %s\n", ogengine_get_last_error());
            }
        } else {
            printf("OQuake STAR API: Set STAR_USERNAME/STAR_PASSWORD or OGENGINE_KEY/STAR_AVATAR_ID for cross-game keys.\n");
        }
    }
    /* OASIS / OQuake loading splash - same professional style as ODOOM */
    Con_Printf("\n");
    Con_Printf("  ================================================\n");
    Con_Printf("            O A S I S   O Q U A K E  " OQUAKE_VERSION " (Build " OQUAKE_BUILD ")\n");
    Con_Printf("               By NextGen World Ltd\n");
    Con_Printf("  ================================================\n");
    Con_Printf("\n");
    Con_Printf("  " OQUAKE_VERSION_STR "\n");
    Con_Printf("  STAR API - Enabling full interoperable games across the OASIS Omniverse!\n");
    Con_Printf("  Type 'star' in console for STAR commands.\n");
    Con_Printf("\n");
    Con_Printf("  Welcome to OQuake!\n");
    Con_Printf("\n");
}

void OQuake_STAR_Cleanup(void) {
    OQ_SaveStarConfigToFiles(); /* persist any STAR option changes on exit */
    ogengine_sync_cleanup();
    if (g_star_initialized) {
        ogengine_cleanup();
        memset(&oq_door, 0, sizeof(oq_door));
        g_star_initialized = 0;
        Cvar_SetValueQuick(&oasis_star_anorak_face, 0);
        printf("OQuake STAR API: Cleaned up.\n");
    }
}

void OQuake_STAR_OnKeyPickup(const char* key_name) {
    if (!key_name || !g_star_initialized)
        return;
    const char* desc = get_key_description(key_name);
    if (OQ_StackKeys()) {
        const char* event_name = !strcmp(key_name, OQUAKE_ITEM_SILVER_KEY) ? "Silver Key" : "Gold Key";
        if (OQ_AddInventoryEvent(event_name, desc, "KeyItem")) {
            printf("OQuake STAR API: Queued %s for sync.\n", key_name);
            q_snprintf(g_inventory_status, sizeof(g_inventory_status), "Collected: %s", key_name);
        }
    } else {
        const char* api_name = !strcmp(key_name, OQUAKE_ITEM_SILVER_KEY) ? "Silver Key" : "Gold Key";
        if (OQ_AddInventoryUnlockIfMissing(api_name, desc, "KeyItem")) {
            printf("OQuake STAR API: Queued %s for sync.\n", key_name);
            q_snprintf(g_inventory_status, sizeof(g_inventory_status), "Collected: %s", key_name);
        }
    }
    /* Auto-complete matching quest objective (WEB5 STAR Quest API). */
    {
        static const char OQUAKE_DEFAULT_QUEST_ID[] = "cross_dimensional_keycard_hunt";
        if (strcmp(key_name, OQUAKE_ITEM_SILVER_KEY) == 0) {
            Con_Printf("[Quests] Quake: completing objective quest=%s objective=quake_silver_key (silver key pickup)\n", OQUAKE_DEFAULT_QUEST_ID);
            ogengine_result_t r = ogengine_complete_quest_objective(OQUAKE_DEFAULT_QUEST_ID, "quake_silver_key", "Quake");
            if (r != OGENGINE_SUCCESS)
                Con_Printf("[Quests] Quake: complete_quest_objective failed: %s\n", ogengine_get_last_error());
            else
                g_quest_tracker_needs_refresh = 1;
        } else if (strcmp(key_name, OQUAKE_ITEM_GOLD_KEY) == 0) {
            Con_Printf("[Quests] Quake: completing objective quest=%s objective=quake_gold_key (gold key pickup)\n", OQUAKE_DEFAULT_QUEST_ID);
            ogengine_result_t r = ogengine_complete_quest_objective(OQUAKE_DEFAULT_QUEST_ID, "quake_gold_key", "Quake");
            if (r != OGENGINE_SUCCESS)
                Con_Printf("[Quests] Quake: complete_quest_objective failed: %s\n", ogengine_get_last_error());
            else
                g_quest_tracker_needs_refresh = 1;
        }
    }
    OQ_StartInventorySyncIfNeeded();
}

static const oquake_monster_entry_t* OQ_FindMonsterByEngineName(const char* engine_name) {
    int i;
    if (!engine_name || !engine_name[0]) return NULL;
    for (i = 0; i < OQ_MONSTER_COUNT; i++) {
        if (OQUAKE_MONSTERS[i].engine_name && q_strcasecmp(OQUAKE_MONSTERS[i].engine_name, engine_name) == 0)
            return &OQUAKE_MONSTERS[i];
    }
    return NULL;
}

static int OQ_ShouldMintMonster(int monster_index) {
    if (monster_index < 0 || monster_index >= OQ_MONSTER_FLAGS_MAX) return 1;
    return g_oq_mint_monster_flags[monster_index] != 0;
}

void OQuake_STAR_OnMonsterKilled(const char* monster_name) {
    const oquake_monster_entry_t* e;
    int do_mint;
    const char* prov;
    int idx;
    char star_log_buf[256];
    if (!monster_name || !monster_name[0]) {
        Con_Printf("OQuake STAR: OnMonsterKilled called with empty name (hook may be mis-installed)\n");
        return;
    }
    if (!g_star_initialized) {
        Con_Printf("OQuake STAR: monster \"%s\" killed but not beamed in (no XP/mint)\n", monster_name);
        snprintf(star_log_buf, sizeof(star_log_buf), "OQUAKE: monster \"%s\" killed but not beamed in (no XP/mint)", monster_name);
        ogengine_log_to_file(star_log_buf);
        return;
    }
    e = OQ_FindMonsterByEngineName(monster_name);
    if (!e) {
        Con_Printf("OQuake STAR: unknown monster \"%s\" (no XP/mint)\n", monster_name);
        snprintf(star_log_buf, sizeof(star_log_buf), "OQUAKE: unknown monster \"%s\" (no XP/mint)", monster_name);
        ogengine_log_to_file(star_log_buf);
        return;
    }
    idx = (int)(e - OQUAKE_MONSTERS);
    do_mint = OQ_ShouldMintMonster(idx) ? 1 : 0;
    prov = oquake_star_nft_provider.string && oquake_star_nft_provider.string[0] ? oquake_star_nft_provider.string : "SolanaOASIS";
    Con_Printf("OQuake STAR: monster kill queued: %s (%d XP, mint=%d)\n", e->display_name, e->xp, do_mint);
    snprintf(star_log_buf, sizeof(star_log_buf), "OQUAKE: monster kill queued: %s (%d XP, mint=%d)", e->display_name, e->xp, do_mint);
    ogengine_log_to_file(star_log_buf);
    if (g_star_beamed_in && oq_practice.value) {
        if (!oq_kills || realtime >= oq_run_end) {
            oq_run_end = realtime + 60;
            oq_kills = 0;
        }
        ++oq_kills;
    }
    ogengine_queue_monster_kill(e->engine_name, e->display_name, e->xp, e->is_boss, do_mint, prov, "OQUAKE");
}

/* Hook: called from PF_Remove/PF_sv_makestatic (pr_cmds.c) as fallback. Primary path is SVC_KILLEDMONSTER in PF_sv_WriteByte. Dedupe same entity same frame. */
void OQuake_STAR_OnEntityFreed(void* ed) {
    const char* ed_classname;
    static void* s_last_counted_ed;
    static int s_last_counted_frame = -1;

    if (!ed)
        return;
    ed_classname = PR_GetString(((edict_t*)ed)->v.classname);
    if (!ed_classname || strncmp(ed_classname, "monster_", 8) != 0)
        return;

    if (cls.demoplayback)
        return;
    /* Dedupe: same entity can be seen from both PF_Remove and PF_sv_makestatic in same frame. */
    if (ed == s_last_counted_ed && host_framecount == s_last_counted_frame)
        return;
    s_last_counted_ed = ed;
    s_last_counted_frame = host_framecount;

    OQuake_STAR_OnMonsterKilled(ed_classname);
}

void OQuake_STAR_OnBossKilled(const char* boss_name) {
    /* Use same path as any monster: XP + optional mint + add to inventory (all async). */
    OQuake_STAR_OnMonsterKilled(boss_name);
}

void OQuake_STAR_OnItemsChangedEx(unsigned int old_items, unsigned int new_items, int in_real_game)
{
    unsigned int gained = new_items & ~old_items;
    int added = 0;

    if (!in_real_game)
        return;
    if (gained == 0)
        return;
    if (g_oq_cross_grant_suppress_weapon_star > 0 && (gained & OQ_CROSS_STAR_WEAPON_ITEMS)) {
        g_oq_cross_grant_suppress_weapon_star--;
        gained &= ~OQ_CROSS_STAR_WEAPON_ITEMS;
    }
    if (gained == 0)
        return;
    /* Only mint/add after user has beamed in and started a level; avoid minting shells/shotgun at startup. */
    if (!g_star_beamed_in)
        return;
    {
        extern server_t sv;
        extern client_static_t cls;
        if (!sv.active || cls.demoplayback)
            return;
    }

    if (gained & IT_SHOTGUN) added += OQ_StackWeapons() ? OQ_AddInventoryEvent("Shotgun", "Shotgun discovered", "Weapon") : OQ_AddInventoryUnlockIfMissing("Shotgun", "Shotgun discovered", "Weapon");
    if (gained & IT_SUPER_SHOTGUN) added += OQ_StackWeapons() ? OQ_AddInventoryEvent("Super Shotgun", "Super Shotgun discovered", "Weapon") : OQ_AddInventoryUnlockIfMissing("Super Shotgun", "Super Shotgun discovered", "Weapon");
    if (gained & IT_NAILGUN) added += OQ_StackWeapons() ? OQ_AddInventoryEvent("Nailgun", "Nailgun discovered", "Weapon") : OQ_AddInventoryUnlockIfMissing("Nailgun", "Nailgun discovered", "Weapon");
    if (gained & IT_SUPER_NAILGUN) added += OQ_StackWeapons() ? OQ_AddInventoryEvent("Super Nailgun", "Super Nailgun discovered", "Weapon") : OQ_AddInventoryUnlockIfMissing("Super Nailgun", "Super Nailgun discovered", "Weapon");
    if (gained & IT_GRENADE_LAUNCHER) added += OQ_StackWeapons() ? OQ_AddInventoryEvent("Grenade Launcher", "Grenade Launcher discovered", "Weapon") : OQ_AddInventoryUnlockIfMissing("Grenade Launcher", "Grenade Launcher discovered", "Weapon");
    if (gained & IT_ROCKET_LAUNCHER) added += OQ_StackWeapons() ? OQ_AddInventoryEvent("Rocket Launcher", "Rocket Launcher discovered", "Weapon") : OQ_AddInventoryUnlockIfMissing("Rocket Launcher", "Rocket Launcher discovered", "Weapon");
    if (gained & IT_LIGHTNING) added += OQ_StackWeapons() ? OQ_AddInventoryEvent("Lightning Gun", "Lightning Gun discovered", "Weapon") : OQ_AddInventoryUnlockIfMissing("Lightning Gun", "Lightning Gun discovered", "Weapon");
    if (gained & IT_SUPER_LIGHTNING) added += OQ_StackWeapons() ? OQ_AddInventoryEvent("Super Lightning", "Super Lightning discovered", "Weapon") : OQ_AddInventoryUnlockIfMissing("Super Lightning", "Super Lightning discovered", "Weapon");

    /* Armor quantity is recorded from OnStatsChangedEx ("Armor pickup +100"); do not also add +1 here or we double-count. */
    if (gained & IT_ARMOR1) added += OQ_StackArmor() ? 0 : OQ_AddInventoryUnlockIfMissing("Green Armor", "Green Armor", "Armor");
    if (gained & IT_ARMOR2) added += OQ_StackArmor() ? 0 : OQ_AddInventoryUnlockIfMissing("Yellow Armor", "Yellow Armor", "Armor");
    if (gained & IT_ARMOR3) added += OQ_StackArmor() ? 0 : OQ_AddInventoryUnlockIfMissing("Red Armor", "Red Armor", "Armor");

    if (gained & IT_SUPERHEALTH) added += OQ_StackPowerups() ? OQ_AddInventoryEvent(OQ_QUAKE_NAME_MEGAHEALTH, "Megahealth pickup", "Powerup") : OQ_AddInventoryUnlockIfMissing(OQ_QUAKE_NAME_MEGAHEALTH, "Megahealth pickup", "Powerup");
    if (gained & IT_INVISIBILITY) added += OQ_StackPowerups() ? OQ_AddInventoryEvent(OQ_QUAKE_NAME_RING_OF_SHADOWS, "Ring of Shadows pickup", "Powerup") : OQ_AddInventoryUnlockIfMissing(OQ_QUAKE_NAME_RING_OF_SHADOWS, "Ring of Shadows pickup", "Powerup");
    if (gained & IT_INVULNERABILITY) added += OQ_StackPowerups() ? OQ_AddInventoryEvent(OQ_QUAKE_NAME_PENTAGRAM, "Pentagram of Protection pickup", "Powerup") : OQ_AddInventoryUnlockIfMissing(OQ_QUAKE_NAME_PENTAGRAM, "Pentagram of Protection pickup", "Powerup");
    if (gained & IT_SUIT) added += OQ_StackPowerups() ? OQ_AddInventoryEvent(OQ_QUAKE_NAME_BIOSUIT, "Biosuit pickup", "Powerup") : OQ_AddInventoryUnlockIfMissing(OQ_QUAKE_NAME_BIOSUIT, "Biosuit pickup", "Powerup");
    if (gained & IT_QUAD) added += OQ_StackPowerups() ? OQ_AddInventoryEvent(OQ_QUAKE_NAME_QUAD_DAMAGE, "Quad Damage pickup", "Powerup") : OQ_AddInventoryUnlockIfMissing(OQ_QUAKE_NAME_QUAD_DAMAGE, "Quad Damage pickup", "Powerup");

    if (gained & IT_SIGIL1) added += OQ_StackSigils() ? OQ_AddInventoryEvent("Sigil Piece 1", "Sigil Piece 1 acquired", "Artifact") : OQ_AddInventoryUnlockIfMissing("Sigil Piece 1", "Sigil Piece 1 acquired", "Artifact");
    if (gained & IT_SIGIL2) added += OQ_StackSigils() ? OQ_AddInventoryEvent("Sigil Piece 2", "Sigil Piece 2 acquired", "Artifact") : OQ_AddInventoryUnlockIfMissing("Sigil Piece 2", "Sigil Piece 2 acquired", "Artifact");
    if (gained & IT_SIGIL3) added += OQ_StackSigils() ? OQ_AddInventoryEvent("Sigil Piece 3", "Sigil Piece 3 acquired", "Artifact") : OQ_AddInventoryUnlockIfMissing("Sigil Piece 3", "Sigil Piece 3 acquired", "Artifact");
    if (gained & IT_SIGIL4) added += OQ_StackSigils() ? OQ_AddInventoryEvent("Sigil Piece 4", "Sigil Piece 4 acquired", "Artifact") : OQ_AddInventoryUnlockIfMissing("Sigil Piece 4", "Sigil Piece 4 acquired", "Artifact");

    if (gained & IT_KEY1) OQuake_STAR_OnKeyPickup(OQUAKE_ITEM_SILVER_KEY);
    if (gained & IT_KEY2) OQuake_STAR_OnKeyPickup(OQUAKE_ITEM_GOLD_KEY);

    if (added > 0) {
        if (g_star_initialized)
            q_snprintf(g_inventory_status, sizeof(g_inventory_status), "STAR updated: %d new pickup(s)", added);
        if (g_inventory_open)
            OQ_RefreshOverlayFromClient();
    }
}

void OQuake_STAR_OnItemsChanged(unsigned int old_items, unsigned int new_items) {
    OQuake_STAR_OnItemsChangedEx(old_items, new_items, 1);
}

void OQuake_STAR_OnStatsChangedEx(
    int old_shells, int new_shells, int old_nails, int new_nails,
    int old_rockets, int new_rockets, int old_cells, int new_cells,
    int old_health, int new_health, int old_armor, int new_armor, int in_real_game)
{
    int added = 0;
    char desc[96];

    if (!in_real_game)
        return;
    if (!g_star_beamed_in)
        return;
    {
        extern server_t sv;
        extern client_static_t cls;
        if (!sv.active || cls.demoplayback)
            return;
    }
    /* vkQuake (and many Quake engines) do NOT call the touch intercept for health/armor/ammo - they only update
     * client stats. So the only path that sees these pickups is this one: stats increase after CL_ReadFromServer.
     * Always add here when stats go up (restores original "used to work" behaviour; touch path often not called). */

    /* Ammo: stats path is the one that fires in vkQuake (no touch for ammo boxes). */
    {
        int ammo_delta = (new_shells > old_shells) || (new_nails > old_nails) || (new_rockets > old_rockets) || (new_cells > old_cells);
        int skip_ammo_star = 0;
        if (g_oq_cross_grant_suppress_ammo_star > 0 && ammo_delta) {
            g_oq_cross_grant_suppress_ammo_star--;
            skip_ammo_star = 1;
        }
        if (!skip_ammo_star) {
            if (new_shells > old_shells) {
                q_snprintf(desc, sizeof(desc), "Shells pickup +%d", new_shells - old_shells);
                added += OQ_AddInventoryEvent("Shells", desc, "Ammo");
                OQ_PickupLog("Stats: Shells +%d -> STAR", new_shells - old_shells);
            }
            if (new_nails > old_nails) {
                q_snprintf(desc, sizeof(desc), "Nails pickup +%d", new_nails - old_nails);
                added += OQ_AddInventoryEvent("Nails", desc, "Ammo");
                OQ_PickupLog("Stats: Nails +%d -> STAR", new_nails - old_nails);
            }
            if (new_rockets > old_rockets) {
                q_snprintf(desc, sizeof(desc), "Rockets pickup +%d", new_rockets - old_rockets);
                added += OQ_AddInventoryEvent("Rockets", desc, "Ammo");
                OQ_PickupLog("Stats: Rockets +%d -> STAR", new_rockets - old_rockets);
            }
            if (new_cells > old_cells) {
                q_snprintf(desc, sizeof(desc), "Cells pickup +%d", new_cells - old_cells);
                added += OQ_AddInventoryEvent("Cells", desc, "Ammo");
                OQ_PickupLog("Stats: Cells +%d -> STAR", new_cells - old_cells);
            }
        }
    }
    /* Armor: add 1 qty with description e.g. "Green Armor (+100)" so use-item applies correct amount. Skip if we just applied armor from overlay (would re-add and qty bounces). */
    if (new_armor > old_armor) {
        extern double realtime;
        if (realtime - g_oq_armor_applied_from_overlay_time >= 1.0) {
            int delta = new_armor - old_armor;
            const char* armor_name = (delta <= 100) ? "Green Armor" : (delta < 200) ? "Yellow Armor" : "Red Armor";
            q_snprintf(desc, sizeof(desc), "%s (+%d)", armor_name, delta);
            ogengine_queue_add_item(armor_name, desc, "Quake", "Armor", NULL, 1, 1);
            added++;
            OQ_PickupLog("Stats: Armor +%d (%s) -> STAR", delta, armor_name);
        } else {
            OQ_PickupLog("Stats: Armor +%d skip (applied from overlay recently)", new_armor - old_armor);
        }
    }
    /* Health: add 1 qty with description e.g. "Health (+25)" or "Megahealth (+100)". Skip if we just applied health from overlay (would re-add and qty bounces). */
    if (new_health > old_health) {
        extern double realtime;
        /* Respawn: Quake client STAT_HEALTH is 0 while dead; spawn jumps to 100+ — not a world pickup (avoids false quest/inventory). */
        if (old_health <= 0 && new_health > 0) {
            OQ_PickupLog("Stats: Health +%d skip (respawn)", new_health - old_health);
        } else if (realtime - g_oq_health_applied_from_overlay_time >= 1.0) {
            int delta = new_health - old_health;
            if (delta >= 100) {
                q_snprintf(desc, sizeof(desc), "Megahealth (+%d)", delta);
                ogengine_queue_add_item(OQ_QUAKE_NAME_MEGAHEALTH, desc, "Quake", "Powerup", NULL, 1, 1);
                OQ_PickupLog("Stats: Megahealth +%d -> STAR", delta);
            } else {
                q_snprintf(desc, sizeof(desc), "Health (+%d)", delta);
                ogengine_queue_add_item("Health", desc, "Quake", "Health", NULL, 1, 1);
                OQ_PickupLog("Stats: Health +%d -> STAR", delta);
            }
            added++;
        } else {
            OQ_PickupLog("Stats: Health +%d skip (applied from overlay recently)", new_health - old_health);
        }
    }

    if (added > 0) {
        if (g_star_initialized)
            q_snprintf(g_inventory_status, sizeof(g_inventory_status), "STAR updated: %d pickup(s) queued", added);
        if (g_inventory_open)
            OQ_RefreshOverlayFromClient();
    }
}

void OQuake_STAR_OnStatsChanged(
    int old_shells, int new_shells,
    int old_nails, int new_nails,
    int old_rockets, int new_rockets,
    int old_cells, int new_cells,
    int old_health, int new_health,
    int old_armor, int new_armor)
{
    OQuake_STAR_OnStatsChangedEx(old_shells, new_shells, old_nails, new_nails,
        old_rockets, new_rockets, old_cells, new_cells,
        old_health, new_health, old_armor, new_armor, 1);
}

/** K on quest row or while viewing that quest in the objectives panel (ODOOM: Start quest / set tracker). */
static void OQ_QuestApplyKForQuestRow(const char* quest_id, const char* qstatus, const char* display_name)
{
    if (!quest_id || !quest_id[0] || !qstatus)
        return;
    if (strcmp(qstatus, "NotStarted") == 0 || strcmp(qstatus, "0") == 0) {
        q_strlcpy(g_quest_status_message, "Starting quest...", sizeof(g_quest_status_message));
        g_quest_status_frames = 600;
        q_strlcpy(g_quest_start_pending_id, quest_id, sizeof(g_quest_start_pending_id));
        ogengine_start_quest(quest_id);
        return;
    }
    if (strcmp(qstatus, "InProgress") == 0 || strcmp(qstatus, "1") == 0 ||
        strcmp(qstatus, "Completed") == 0 || strcmp(qstatus, "2") == 0) {
        if (strcmp(quest_id, g_quest_tracker_id) != 0) {
            g_quest_tracker_active_objective_id[0] = '\0';
            g_quest_tracker_active_display_index = -1;
            g_quest_tracker_objective_index = 0;
        }
        q_strlcpy(g_quest_tracker_id, quest_id, sizeof(g_quest_tracker_id));
        q_strlcpy(g_quest_tracker_name, display_name && display_name[0] ? display_name : "", sizeof(g_quest_tracker_name));
        g_quest_tracker_show = 1;
        {
            static char log_buf[512];
            const char* qn = g_quest_tracker_name[0] ? g_quest_tracker_name : "(none)";
            q_snprintf(log_buf, sizeof(log_buf), "[Quest] SAVE (K) quest_id=%s objective_id=%s quest_name=%s", g_quest_tracker_id, g_quest_tracker_active_objective_id, qn);
            ogengine_log_to_file(log_buf);
        }
        ogengine_set_active_quest(g_quest_tracker_id, NULL);
    }
}

/** Case-insensitive string equality (for classnames; some engines/mods use different casing). */
static int OQ_StrEqNoCase(const char* a, const char* b) {
    if (!a || !b) return (a == b);
    while (*a && *b) {
        if (tolower((unsigned char)*a) != tolower((unsigned char)*b)) return 0;
        a++; b++;
    }
    return (*a == *b);
}

/** Case-insensitive prefix check (e.g. "item_", "weapon_"). */
static int OQ_StrStartsWithNoCase(const char* str, const char* prefix) {
    if (!str || !prefix) return 0;
    while (*prefix) {
        if (tolower((unsigned char)*str) != tolower((unsigned char)*prefix)) return 0;
        str++; prefix++;
    }
    return 1;
}

/** Log pickup intercept to console and STAR log file when star debug is on. */
static void OQ_PickupLog(const char* fmt, ...) {
    char buf[384];
    va_list ap;
    va_start(ap, fmt);
    vsnprintf(buf, sizeof(buf), fmt, ap);
    va_end(ap);
    if (g_star_debug_logging) {
        Con_Printf("[OQuake pickup] %s\n", buf);
        ogengine_log_to_file(buf);
    }
}

/** Log to console and star_api.log only when star debug is on. Use for use-item, C/F keys, config, and general STAR flow tracking. */
static void OQ_StarDebugLog(const char* fmt, ...) {
    char buf[512];
    va_list ap;
    if (!g_star_debug_logging) return;
    va_start(ap, fmt);
    vsnprintf(buf, sizeof(buf), fmt, ap);
    va_end(ap);
    Con_Printf("[STAR debug] %s\n", buf);
    ogengine_log_to_file(buf);
}

/**
 * Call from engine before invoking the touch function for (item_ent, player_edict).
 * Same logic as original working OQuake: exact strcmp on classname (id1 progs use item_health, item_armor1, item_armor2, item_armorInv).
 * - always_add_items_to_inventory=1: always add health/armor to STAR and return 0 (engine runs too; player gets both).
 * - When player at max: always_allow_pickup_if_max=1 → add to STAR and return 1. always_allow_pickup_if_max=0 → return 0 (item stays on floor).
 * - When not at max: return 0 (engine applies, do not add to STAR).
 */
int OQuake_STAR_InterceptTouchPickupAtMax(void* item_edict, void* player_edict) {
    const char* classname;
    int player_health, player_armor;
    int max_h = 100, max_a = 100;
    int always_add = 0;
    int allow_pickup_if_max = 1;
    edict_t* e1 = (edict_t*)item_edict;
    edict_t* e2 = (edict_t*)player_edict;
    edict_t* item;
    edict_t* player;
    int first_edict_is_item;  /* 1 if e1 is the pickup (caller will ED_Free(e1)); 0 if e1 is player - never return 1. */
    const char* e1_cn;
    char log_buf[384];
    int skip_it_log = 0;

    /* Engine calls us for both touches: (e2,e1) when item's touch runs, (e1,e2) when player's. First arg may be player. */
    if (!e1 || !e2) {
        OQ_PickupLog("InterceptTouch: e1=%p e2=%p (null check)", (void*)e1, (void*)e2);
        return 0;
    }
    /* Always log when touch involves health pickup so we can see if intercept is called at 100% health. */
    {
        const char* c1 = PR_GetString(e1->v.classname);
        const char* c2 = PR_GetString(e2->v.classname);
        if ((c1 && (OQ_StrEqNoCase(c1, "item_health") || OQ_StrEqNoCase(c1, "item_health_mega") || OQ_StrEqNoCase(c1, "item_health_super"))) ||
            (c2 && (OQ_StrEqNoCase(c2, "item_health") || OQ_StrEqNoCase(c2, "item_health_mega") || OQ_StrEqNoCase(c2, "item_health_super")))) {
            Con_Printf("[OQuake STAR] InterceptTouch HEALTH touch: e1=%s e2=%s\n", c1 ? c1 : "?", c2 ? c2 : "?");
        }
    }
    if (!g_star_initialized || !g_star_beamed_in) {
        OQ_PickupLog("InterceptTouch: skip (init=%d beamed=%d)", g_star_initialized, g_star_beamed_in);
        return 0;
    }
    {
        extern server_t sv;
        extern client_static_t cls;
        if (!sv.active || cls.demoplayback) {
            OQ_PickupLog("InterceptTouch: skip (sv.active=%d demoplayback=%d)", sv.active ? 1 : 0, cls.demoplayback ? 1 : 0);
            return 0;
        }
    }
    e1_cn = PR_GetString(e1->v.classname);
    classname = PR_GetString(e2->v.classname);
    if (e1_cn && strcmp(e1_cn, "player") == 0) {
        item = e2;
        player = e1;
        first_edict_is_item = 0;  /* e1=player: never return 1 or engine would ED_Free(player). */
        classname = PR_GetString(item->v.classname);
    } else {
        item = e1;
        player = e2;
        first_edict_is_item = 1;
        classname = PR_GetString(item->v.classname);
    }
    if (!classname || !classname[0]) {
        OQ_PickupLog("InterceptTouch: item classname empty");
        return 0;
    }
    /* Throttle InterceptTouch log spam: at most once per classname per 10s when star debug on */
    {
        static char s_it_log_cn[64] = {0};
        static double s_it_log_t = 0;
        extern double realtime;
        double now = realtime;
        if (strcmp(classname, s_it_log_cn) == 0 && (now - s_it_log_t) < 10.0)
            skip_it_log = 1;
        else {
            q_strlcpy(s_it_log_cn, classname, sizeof(s_it_log_cn));
            s_it_log_t = now;
        }
    }
    if (!skip_it_log) {
        if (first_edict_is_item)
            OQ_PickupLog("InterceptTouch: e1=%s e2=other first_edict_is_item=1", e1_cn ? e1_cn : "(null)");
        else
            OQ_PickupLog("InterceptTouch: e1=player e2=%s first_edict_is_item=0", classname);
    }
    /* Always log when we see a health pickup touch so we can confirm intercept is called at 100% health. */
    if (OQ_StrEqNoCase(classname, "item_health")) {
        Con_Printf("[OQuake STAR] Touch: item_health, player_health=%d max_h=%d\n", (int)player->v.health, max_h);
    }
    if (oquake_star_always_add_items_to_inventory.string && atoi(oquake_star_always_add_items_to_inventory.string))
        always_add = 1;
    if (oquake_star_always_allow_pickup_if_max.string && atoi(oquake_star_always_allow_pickup_if_max.string))
        allow_pickup_if_max = 1;
    else
        allow_pickup_if_max = 0;
    if (oquake_star_max_health.string && atoi(oquake_star_max_health.string) > 0)
        max_h = atoi(oquake_star_max_health.string);
    if (oquake_star_max_armor.string && atoi(oquake_star_max_armor.string) > 0)
        max_a = atoi(oquake_star_max_armor.string);
    player_health = (int)player->v.health;
    player_armor = (int)player->v.armorvalue;
    /* Process both call orders: when first_edict_is_item==0 the engine called (player, item) and will ED_Free(e2)=item on return 1; when 1, (item, player) and ED_Free(e1)=item. So we can add and return 1 in both cases. */
    /* Return 1 = free e1 (item), 2 = free e2 (item when e1=player). So when first_edict_is_item we return 1; when e1=player we return 2 so engine frees e2. */
    #define OQ_INTERCEPT_RET(first_edict_is_item) ((first_edict_is_item) ? 1 : 2)
    if (!skip_it_log) {
        q_snprintf(log_buf, sizeof(log_buf), "InterceptTouch: class=%s health=%d max_h=%d armor=%d max_a=%d always_add=%d allow_ifmax=%d first_item=%d",
                   classname, player_health, max_h, player_armor, max_a, always_add, allow_pickup_if_max, first_edict_is_item);
        OQ_PickupLog("%s", log_buf);
    }
    /* Run intercept logic for both orderings. When e1=player (first_edict_is_item=0) return 2 so engine frees e2=item and does not run item touch - detection "earlier" so at-max health is handled even when engine only calls (player,item). */
    /* Health: item_health (25), item_health_mega / item_health_super (100). use_health_on_pickup: 0=below max->inventory only; 1=standard. */
    if (OQ_StrEqNoCase(classname, "item_health")) {
        int use_health = (oquake_star_use_health_on_pickup.string && atoi(oquake_star_use_health_on_pickup.string)) ? 1 : 0;
        OQ_StarDebugLog("InterceptTouch: item_health use_health=%d", use_health);
        if (always_add) {
            OQuake_STAR_OnPickupLeftOnFloor("Health", "Health", 1, "Health (+25)");
            if (player_health >= max_h) { OQ_StarDebugLog("InterceptTouch: item_health always_add at_max -> ret=%d", OQ_INTERCEPT_RET(first_edict_is_item)); return OQ_INTERCEPT_RET(first_edict_is_item); }
            OQ_StarDebugLog("InterceptTouch: item_health always_add below_max use_health=%d -> ret=%d", use_health, use_health ? 0 : OQ_INTERCEPT_RET(first_edict_is_item));
            return use_health ? 0 : OQ_INTERCEPT_RET(first_edict_is_item);
        }
        if (player_health >= max_h) {
            if (!allow_pickup_if_max) { OQ_StarDebugLog("InterceptTouch: item_health at_max !allow -> ret=0"); return 0; }
            OQuake_STAR_OnPickupLeftOnFloor("Health", "Health", 1, "Health (+25)");
            OQ_StarDebugLog("InterceptTouch: item_health at_max allow -> ret=%d", OQ_INTERCEPT_RET(first_edict_is_item));
            return OQ_INTERCEPT_RET(first_edict_is_item);
        }
        /* Below max: use_health 0 -> inventory only (intercept); 1 -> let engine use */
        if (!use_health) {
            OQuake_STAR_OnPickupLeftOnFloor("Health", "Health", 1, "Health (+25)");
            OQ_StarDebugLog("InterceptTouch: item_health below_max !use_health -> ret=%d", OQ_INTERCEPT_RET(first_edict_is_item));
            return OQ_INTERCEPT_RET(first_edict_is_item);
        }
        OQ_StarDebugLog("InterceptTouch: item_health below_max use_health -> ret=0");
        return 0;
    }
    if (OQ_StrEqNoCase(classname, "item_health_mega") || OQ_StrEqNoCase(classname, "item_health_super")) {
        int use_powerup = (oquake_star_use_powerup_on_pickup.string && atoi(oquake_star_use_powerup_on_pickup.string)) ? 1 : 0;
        OQ_StarDebugLog("InterceptTouch: megahealth use_powerup=%d", use_powerup);
        if (always_add) {
            OQuake_STAR_OnPickupLeftOnFloor(OQ_QUAKE_NAME_MEGAHEALTH, "Powerup", 1, "Megahealth (+100)");
            if (player_health >= max_h) { OQ_StarDebugLog("InterceptTouch: megahealth always_add at_max -> ret=%d", OQ_INTERCEPT_RET(first_edict_is_item)); return OQ_INTERCEPT_RET(first_edict_is_item); }
            OQ_StarDebugLog("InterceptTouch: megahealth always_add below_max -> ret=%d", use_powerup ? 0 : OQ_INTERCEPT_RET(first_edict_is_item));
            return use_powerup ? 0 : OQ_INTERCEPT_RET(first_edict_is_item);
        }
        if (player_health >= max_h) {
            if (!allow_pickup_if_max) { OQ_StarDebugLog("InterceptTouch: megahealth at_max !allow -> ret=0"); return 0; }
            OQuake_STAR_OnPickupLeftOnFloor(OQ_QUAKE_NAME_MEGAHEALTH, "Powerup", 1, "Megahealth (+100)");
            OQ_StarDebugLog("InterceptTouch: megahealth at_max allow -> ret=%d", OQ_INTERCEPT_RET(first_edict_is_item));
            return OQ_INTERCEPT_RET(first_edict_is_item);
        }
        if (!use_powerup) {
            OQuake_STAR_OnPickupLeftOnFloor(OQ_QUAKE_NAME_MEGAHEALTH, "Powerup", 1, "Megahealth (+100)");
            OQ_StarDebugLog("InterceptTouch: megahealth below_max !use_powerup -> ret=%d", OQ_INTERCEPT_RET(first_edict_is_item));
            return OQ_INTERCEPT_RET(first_edict_is_item);
        }
        OQ_StarDebugLog("InterceptTouch: megahealth below_max use_powerup -> ret=0");
        return 0;
    }
    /* Armor: item_armor1 (green +100), item_armor2 (yellow +150), item_armorInv (red +200). use_armor_on_pickup=0 -> inventory only, do not let engine apply. */
    if (OQ_StrEqNoCase(classname, "item_armor1")) {
        int use_armor = (oquake_star_use_armor_on_pickup.string && atoi(oquake_star_use_armor_on_pickup.string)) ? 1 : 0;
        OQ_StarDebugLog("InterceptTouch: item_armor1 use_armor=%d", use_armor);
        if (always_add) {
            OQuake_STAR_OnPickupLeftOnFloor("Green Armor", "Armor", 1, "Green Armor (+100)");
            if (player_armor >= max_a) { OQ_StarDebugLog("InterceptTouch: item_armor1 always_add at_max -> ret=%d", OQ_INTERCEPT_RET(first_edict_is_item)); return OQ_INTERCEPT_RET(first_edict_is_item); }
            OQ_StarDebugLog("InterceptTouch: item_armor1 always_add below_max -> ret=%d", use_armor ? 0 : OQ_INTERCEPT_RET(first_edict_is_item));
            return use_armor ? 0 : OQ_INTERCEPT_RET(first_edict_is_item);
        }
        if (player_armor >= max_a) {
            if (!allow_pickup_if_max) { OQ_StarDebugLog("InterceptTouch: item_armor1 at_max !allow -> ret=0"); return 0; }
            OQuake_STAR_OnPickupLeftOnFloor("Green Armor", "Armor", 1, "Green Armor (+100)");
            OQ_StarDebugLog("InterceptTouch: item_armor1 at_max allow -> ret=%d", OQ_INTERCEPT_RET(first_edict_is_item));
            return OQ_INTERCEPT_RET(first_edict_is_item);
        }
        if (!use_armor) {
            OQuake_STAR_OnPickupLeftOnFloor("Green Armor", "Armor", 1, "Green Armor (+100)");
            OQ_StarDebugLog("InterceptTouch: item_armor1 below_max !use_armor -> ret=%d (inventory only)", OQ_INTERCEPT_RET(first_edict_is_item));
            return OQ_INTERCEPT_RET(first_edict_is_item);
        }
        OQ_StarDebugLog("InterceptTouch: item_armor1 below_max use_armor -> ret=0");
        return 0;
    }
    if (OQ_StrEqNoCase(classname, "item_armor2")) {
        int use_armor = (oquake_star_use_armor_on_pickup.string && atoi(oquake_star_use_armor_on_pickup.string)) ? 1 : 0;
        OQ_StarDebugLog("InterceptTouch: item_armor2 use_armor=%d", use_armor);
        if (always_add) {
            OQuake_STAR_OnPickupLeftOnFloor("Yellow Armor", "Armor", 1, "Yellow Armor (+150)");
            if (player_armor >= max_a) { OQ_StarDebugLog("InterceptTouch: item_armor2 always_add at_max -> ret=%d", OQ_INTERCEPT_RET(first_edict_is_item)); return OQ_INTERCEPT_RET(first_edict_is_item); }
            return use_armor ? 0 : OQ_INTERCEPT_RET(first_edict_is_item);
        }
        if (player_armor >= max_a) {
            if (!allow_pickup_if_max) { OQ_StarDebugLog("InterceptTouch: item_armor2 at_max !allow -> ret=0"); return 0; }
            OQuake_STAR_OnPickupLeftOnFloor("Yellow Armor", "Armor", 1, "Yellow Armor (+150)");
            return OQ_INTERCEPT_RET(first_edict_is_item);
        }
        if (!use_armor) {
            OQuake_STAR_OnPickupLeftOnFloor("Yellow Armor", "Armor", 1, "Yellow Armor (+150)");
            return OQ_INTERCEPT_RET(first_edict_is_item);
        }
        return 0;
    }
    if (OQ_StrEqNoCase(classname, "item_armorInv") || OQ_StrEqNoCase(classname, "item_armor_inv")) {
        int use_armor = (oquake_star_use_armor_on_pickup.string && atoi(oquake_star_use_armor_on_pickup.string)) ? 1 : 0;
        OQ_StarDebugLog("InterceptTouch: item_armorInv use_armor=%d", use_armor);
        if (always_add) {
            OQuake_STAR_OnPickupLeftOnFloor("Red Armor", "Armor", 1, "Red Armor (+200)");
            if (player_armor >= max_a) { OQ_StarDebugLog("InterceptTouch: item_armorInv always_add at_max -> ret=%d", OQ_INTERCEPT_RET(first_edict_is_item)); return OQ_INTERCEPT_RET(first_edict_is_item); }
            return use_armor ? 0 : OQ_INTERCEPT_RET(first_edict_is_item);
        }
        if (player_armor >= max_a) {
            if (!allow_pickup_if_max) { OQ_StarDebugLog("InterceptTouch: item_armorInv at_max !allow -> ret=0"); return 0; }
            OQuake_STAR_OnPickupLeftOnFloor("Red Armor", "Armor", 1, "Red Armor (+200)");
            return OQ_INTERCEPT_RET(first_edict_is_item);
        }
        if (!use_armor) {
            OQuake_STAR_OnPickupLeftOnFloor("Red Armor", "Armor", 1, "Red Armor (+200)");
            return OQ_INTERCEPT_RET(first_edict_is_item);
        }
        return 0;
    }
    /* Ammo: when always_add=1 add to STAR (engine also gives ammo to player). id1 classnames: item_shells, item_spikes, item_rockets, item_cells. */
    if (always_add) {
        if (OQ_StrEqNoCase(classname, "item_shells")) {
            OQuake_STAR_OnPickupLeftOnFloor("Shells", "Ammo", 1, NULL);
            return 0;
        }
        if (OQ_StrEqNoCase(classname, "item_spikes")) {
            OQuake_STAR_OnPickupLeftOnFloor("Nails", "Ammo", 1, NULL);
            return 0;
        }
        if (OQ_StrEqNoCase(classname, "item_rockets")) {
            OQuake_STAR_OnPickupLeftOnFloor("Rockets", "Ammo", 1, NULL);
            return 0;
        }
        if (OQ_StrEqNoCase(classname, "item_cells")) {
            OQuake_STAR_OnPickupLeftOnFloor("Cells", "Ammo", 1, NULL);
            return 0;
        }
        /* Fallback: any other item_* or weapon_* from mods gets added when always_add=1 */
        if (OQ_StrStartsWithNoCase(classname, "item_")) {
            OQuake_STAR_OnPickupLeftOnFloor(classname, "Item", 1, NULL);
            return 0;
        }
        if (OQ_StrStartsWithNoCase(classname, "weapon_")) {
            OQuake_STAR_OnPickupLeftOnFloor(classname, "Weapon", 1, NULL);
            return 0;
        }
    }
    #undef OQ_INTERCEPT_RET
    if (!skip_it_log)
        OQ_PickupLog("InterceptTouch: no match for classname=%s -> ret=0", classname);
    return 0;
}

/** Same as ODOOM: add to STAR only when the engine would leave the item on the floor. optional_description: if non-NULL, stored as item description (e.g. "Health (+25)"); else default "Pickup (engine left on floor) +N". */
void OQuake_STAR_OnPickupLeftOnFloor(const char* item_name, const char* item_type, int quantity, const char* optional_description) {
    char desc[96];
    char log_msg[256];
    int qty = (quantity > 0) ? quantity : 1;
    if (!item_name || !item_name[0] || !g_star_initialized || !g_star_beamed_in)
        return;
    {
        extern server_t sv;
        extern client_static_t cls;
        if (!sv.active || cls.demoplayback)
            return;
    }
    q_snprintf(log_msg, sizeof(log_msg), "OQUAKE: OnPickupLeftOnFloor called: name=%s type=%s qty=%d", item_name ? item_name : "(null)", item_type ? item_type : "(null)", qty);
    OQ_StarDebugLog("%s", log_msg);
    if (optional_description && optional_description[0])
        q_strlcpy(desc, optional_description, sizeof(desc));
    else
        q_snprintf(desc, sizeof(desc), "Pickup (engine left on floor) +%d", qty);
    if (OQ_DoMintForItemType(item_type ? item_type : "Item"))
        ogengine_queue_pickup_with_mint(item_name, desc, "Quake", item_type ? item_type : "Item", 1, oquake_star_nft_provider.string, oquake_star_send_to_address_after_minting.string, qty);
    else
        ogengine_queue_add_item(item_name, desc, "Quake", item_type ? item_type : "Item", NULL, qty, 1);
    q_strlcpy(g_star_last_pickup_name, item_name, sizeof(g_star_last_pickup_name));
    q_strlcpy(g_star_last_pickup_desc, desc, sizeof(g_star_last_pickup_desc));
    q_strlcpy(g_star_last_pickup_type, item_type ? item_type : "Item", sizeof(g_star_last_pickup_type));
    g_star_has_last_pickup = true;
    if (g_inventory_open)
        OQ_RefreshOverlayFromClient();
}

/** Snapshot cl.items + combat stats into poll_prev_* without running pickup/quest delta logic. */
static void OQ_PollCaptureItemStatsBaseline(
    unsigned int* poll_prev_items,
    int* poll_prev_shells, int* poll_prev_nails, int* poll_prev_rockets, int* poll_prev_cells,
    int* poll_prev_health, int* poll_prev_armor, int* poll_prev_valid)
{
    extern client_state_t cl;
    *poll_prev_items = (unsigned int)cl.items;
    *poll_prev_shells = cl.stats[STAT_SHELLS];
    *poll_prev_nails = cl.stats[STAT_NAILS];
    *poll_prev_rockets = cl.stats[STAT_ROCKETS];
    *poll_prev_cells = cl.stats[STAT_CELLS];
    *poll_prev_health = cl.stats[STAT_HEALTH];
    *poll_prev_armor = cl.stats[STAT_ARMOR];
    *poll_prev_valid = 1;
}

int OQuake_STAR_OfflineSyncMode(void) {
    int capabilities = ogengine_get_edge_capabilities();
    return !(capabilities & 1) ? -1 : (capabilities & 2) ? 1 : 0;
}

void OQuake_STAR_OfflineSyncCommand(const char* command) {
    char message[512];
    oglib_edge_command(command, message, sizeof(message));
    OQ_SetToastMessage(message);
    Con_Printf("[OASIS] %s\n", message);
}

/*=============================================================================
 * OASIS Omniverse Hub — protocol lives in ogengine_hub_frame (OGEngineClient);
 * this only applies its decisions to the engine. See Docs/OMNIVERSE_HUB_IPC.md.
 *===========================================================================*/

static char g_hub_pending_map[64];
static float g_hub_pending_origin[3];
static qboolean g_hub_pending_spawn = false;

static void OQ_HubApplyPendingSpawn(void) {
    extern client_state_t cl;
    extern client_static_t cls;
    extern server_t sv;
    edict_t* pl;
    if (!g_hub_pending_spawn || !sv.active || cls.signon != SIGNONS) return;
    if (g_hub_pending_map[0] && q_strcasecmp(cl.mapname, g_hub_pending_map) != 0) return;
    if (g_hub_pending_origin[0] != 0 || g_hub_pending_origin[1] != 0 || g_hub_pending_origin[2] != 0) {
        pl = EDICT_NUM(1);
        pl->v.origin[0] = g_hub_pending_origin[0];
        pl->v.origin[1] = g_hub_pending_origin[1];
        pl->v.origin[2] = g_hub_pending_origin[2];
        pl->v.velocity[0] = pl->v.velocity[1] = pl->v.velocity[2] = 0;
        SV_LinkEdict(pl, false);
    }
    g_hub_pending_spawn = false;
    g_hub_pending_map[0] = 0;
}

static double oq_shared_stats_until;
static void OQ_HubBridgeFrame(void) {
    int flags;
    extern client_state_t cl;
    extern server_t sv;
    extern void Cbuf_AddText(const char* text);
    ogengine_hub_frame_t hub;
    qboolean game_paused;

    OQ_HubApplyPendingSpawn();
    if (!g_star_initialized) return;

    game_paused = sv.active && sv.paused;
    if (!game_paused && sv.active && !g_hub_pending_spawn) {
        extern client_static_t cls;
        if (cls.signon == SIGNONS) {
            edict_t *player = EDICT_NUM(1);
            static double next_visit;
            ogengine_hub_position("OQuake", cl.mapname, player->v.origin[0], player->v.origin[1]);
            if (!cls.demoplayback && player->v.health > 0 && g_quest_tracker_id[0] && realtime >= next_visit) {
                next_visit = realtime + 0.1;
                ogengine_quest_position(g_quest_tracker_id, "OQUAKE", cl.mapname,
                    player->v.origin[0], player->v.origin[1], player->v.origin[2]);
            }
        }
    }
    flags = ogengine_hub_frame("OQuake", cl.mapname, game_paused ? 1 : 0, &hub);
    if (flags) oq_shared_stats_until = (flags & 2) ? realtime + 2.0 : 0.0;
    if (!flags) return;

    if (sv.active && ((hub.pause_change > 0 && !sv.paused) || (hub.pause_change < 0 && sv.paused)))
        Cbuf_AddText("pause\n");

    if (hub.has_arrive) {
        g_hub_pending_origin[0] = hub.x; g_hub_pending_origin[1] = hub.y; g_hub_pending_origin[2] = hub.z;
        g_hub_pending_spawn = true;
        q_strlcpy(g_hub_pending_map, hub.arrive_map, sizeof(g_hub_pending_map));
        if (hub.arrive_map[0]) {
            char cmd[96];
            q_snprintf(cmd, sizeof(cmd), "map %s\n", hub.arrive_map);
            Cbuf_AddText(cmd);
        }
        oglib_log(OGLIB_LOG_INFO, "Hub arrive: map=%s pos=%.0f/%.0f/%.0f",
            hub.arrive_map[0] ? hub.arrive_map : "(current)", hub.x, hub.y, hub.z);
    }
}

/* Frame-based item/stats poll so pickups are reported even when sbar isn't drawn. Call from Host_Frame. */
void OQuake_STAR_PollItems(void) {
    extern client_state_t cl;
    extern client_static_t cls;
    extern server_t sv;
    static unsigned int poll_prev_items = 0;
    static int poll_prev_shells = -1, poll_prev_nails = -1, poll_prev_rockets = -1, poll_prev_cells = -1;
    static int poll_prev_health = -1, poll_prev_armor = -1;
    static int poll_prev_valid = 0;
    static char poll_map_baseline[128];
    static qboolean poll_need_spawn_baseline = true;

    /* Run async completions (auth, inventory, use_item) every frame so e.g. "star beamin" finishes even when console is open. */
    ogengine_sync_pump();
    OQ_HubBridgeFrame();
    {
        char message[512];
        int changed = oglib_edge_finish_change(&g_edge_settings, message, sizeof(message));
        if (changed != 0) {
            if (changed == 1) OQ_SaveStarConfigToFiles();
            OQ_SetToastMessage(message);
            Con_Printf("[OASIS] %s\n", message);
        }
    }
    if (Atomic_LoadUInt32(&g_star_profile_error_pending)) {
        Atomic_StoreUInt32(&g_star_profile_error_pending, 0);
        oq_kills = 0;
        g_star_beamed_in = 0;
        memset(&oq_door, 0, sizeof(oq_door));
        g_star_username[0] = 0;
        Con_Printf("Beam-in failed: %s\n", ogengine_get_last_error());
        OQ_SetToastMessage(ogengine_get_last_error());
    }
    ogengine_get_edge_status(&g_edge_status);
    if (g_star_beamed_in && !ogengine_sync_auth_in_progress()) {
        char notification[256];
        if (ogengine_poll_edge_notification(notification, sizeof(notification)) == 1) {
            OQ_SetToastMessage(notification);
            Con_Printf("[OASIS] %s\n", notification);
        }
    }

    /* --- cross-game spawn poll --- */
    {
        char entity_id[128];
        float sx, sy, sz;
        if (ogengine_poll_spawn_event(entity_id, sizeof(entity_id), &sx, &sy, &sz))
        {
            /* entity_id is the native Quake classname (e.g. "monster_cacodemon"). Spawn near the player when coords are zero. */
            extern server_t sv;
            extern edict_t *sv_player;
            if (sv.active && sv_player != NULL && entity_id[0])
            {
                edict_t *ent = ED_Alloc();
                if (ent)
                {
                    float ox = (sx == 0.0f && sy == 0.0f) ? sv_player->v.origin[0] : sx;
                    float oy = (sx == 0.0f && sy == 0.0f) ? sv_player->v.origin[1] : sy;
                    float oz = (sx == 0.0f && sy == 0.0f) ? sv_player->v.origin[2] + 64.0f : sz;
                    ent->v.classname = PR_SetEngineString(entity_id);
                    ent->v.origin[0] = ox; ent->v.origin[1] = oy; ent->v.origin[2] = oz;
                    /* Locate and call the QC spawn function for this classname. */
                    dfunction_t *f = ED_FindFunction(entity_id);
                    if (f)
                    {
                        pr_global_struct->self = EDICT_TO_PROG(ent);
                        PR_ExecuteProgram(f - qcvm->functions);
                    }
                    SV_LinkEdict(ent, false);
                    oglib_log(OGLIB_LOG_INFO, "OASIS SpawnEvent: spawned %s at %.0f/%.0f/%.0f", entity_id, ox, oy, oz);
                }
                else
                {
                    oglib_log(OGLIB_LOG_WARN, "OASIS SpawnEvent: ED_Alloc failed for %s", entity_id);
                }
            }
            else
            {
                oglib_log(OGLIB_LOG_INFO, "OASIS SpawnEvent: %s (server not active — deferred)", entity_id);
            }
            ogengine_confirm_spawn(entity_id);
        }
    }

    /* --- cross-game objective event poll (ShowNarration, PlayAudio, PlayVideo, OpenWebsite, UnlockPortal) --- */
    {
        char evt_json[4096];
        while (ogengine_poll_cross_game_event(evt_json, sizeof(evt_json)))
        {
            char evt_type[64] = "";
            char narration[512] = "";
            char audio_url[512] = "";
            char audio_title[128] = "";
            char video_url[512] = "";
            char video_title[128] = "";
            char website_url[512] = "";
            char portal_id[128] = "";
            OQ_ExtractJsonValue(evt_json, "EventType", evt_type, sizeof(evt_type));
            if (strcmp(evt_type, "ShowNarration") == 0)
            {
                OQ_ExtractJsonValue(evt_json, "NarrationText", narration, sizeof(narration));
                if (narration[0]) OQ_SetToastMessage(narration);
                oglib_log(OGLIB_LOG_INFO, "OASIS Narration: %s", narration);
            }
            else if (strcmp(evt_type, "PlayAudio") == 0)
            {
                OQ_ExtractJsonValue(evt_json, "AudioUrl", audio_url, sizeof(audio_url));
                OQ_ExtractJsonValue(evt_json, "AudioTitle", audio_title, sizeof(audio_title));
                oasis_open_url(audio_url);
                if (audio_title[0]) OQ_SetToastMessage(audio_title);
                oglib_log(OGLIB_LOG_INFO, "OASIS PlayAudio: %s -> %s", audio_title, audio_url);
            }
            else if (strcmp(evt_type, "PlayVideo") == 0)
            {
                OQ_ExtractJsonValue(evt_json, "VideoUrl", video_url, sizeof(video_url));
                OQ_ExtractJsonValue(evt_json, "VideoTitle", video_title, sizeof(video_title));
                oasis_open_url(video_url);
                if (video_title[0]) OQ_SetToastMessage(video_title);
                oglib_log(OGLIB_LOG_INFO, "OASIS PlayVideo: %s -> %s", video_title, video_url);
            }
            else if (strcmp(evt_type, "OpenWebsite") == 0)
            {
                OQ_ExtractJsonValue(evt_json, "WebsiteUrl", website_url, sizeof(website_url));
                oasis_open_url(website_url);
                oglib_log(OGLIB_LOG_INFO, "OASIS OpenWebsite: %s", website_url);
            }
            else if (strcmp(evt_type, "UnlockPortal") == 0)
            {
                OQ_ExtractJsonValue(evt_json, "PortalId", portal_id, sizeof(portal_id));
                ogengine_notify_portal_unlock(portal_id);
                OQ_SetToastMessage("Portal unlocked!");
                oglib_log(OGLIB_LOG_INFO, "OASIS UnlockPortal: %s", portal_id);
            }
        }
    }

    /* --- inventory grant poll (objective/quest completion rewards) --- */
    {
        char item_guid[64];
        while (ogengine_poll_inventory_grant(item_guid, sizeof(item_guid)))
        {
            oglib_log(OGLIB_LOG_INFO, "OASIS InventoryGrant: %s — inventory refresh triggered", item_guid);
            /* Trigger inventory cache refresh so the new item appears in the HUD. */
            ogengine_get_inventory(NULL); /* NULL: fire-and-forget refresh using existing callback. */
        }
    }

    /* Keep movement bind capture in sync every frame so closing a popup still restores WASD if the HUD draw path did not run (Linux / loading / menu). */
    OQ_UpdatePopupInputCapture();

    /* When profile refresh (XP + active quest/objective) completed, restore tracker from cache and invalidate quest list so it refetches. */
    if (Atomic_LoadUInt32(&g_star_profile_loaded_pending)) {
        Atomic_StoreUInt32(&g_star_profile_loaded_pending, 0);
        g_star_beamed_in = 1;  /* Validated profile and Edge composition completed. */
        ogengine_get_current_username(g_star_username, sizeof(g_star_username));
        OQ_ApplyBeamFacePreference();
        OQ_SaveStarConfigToFiles();
        {
            char qid[64] = {0};
            char oid[64] = {0};
            if (ogengine_get_active_quest_id(qid, sizeof(qid)) && qid[0]) {
                q_strlcpy(g_quest_tracker_id, qid, sizeof(g_quest_tracker_id));
                g_quest_tracker_name[0] = '\0';  /* Filled by tracker draw from quest list when available */
                g_quest_tracker_show = 1;
                g_quest_tracker_active_display_index = -1;  /* Resolve from objective id in tracker draw */
                ogengine_log_to_file("[OQuake] Profile loaded: restored quest tracker from cache");
            } else {
                /* Clear tracker so HUD shows current state (no quest), not stale data from previous session. */
                g_quest_tracker_id[0] = '\0';
                g_quest_tracker_name[0] = '\0';
                g_quest_tracker_active_objective_id[0] = '\0';
                g_quest_tracker_show = 1;
                g_quest_tracker_active_display_index = -1;
                ogengine_log_to_file("[OQuake] Profile loaded: no active quest in cache");
            }
            if (ogengine_get_active_objective_id(oid, sizeof(oid)) && oid[0]) {
                q_strlcpy(g_quest_tracker_active_objective_id, oid, sizeof(g_quest_tracker_active_objective_id));
                g_quest_tracker_active_display_index = -1;
            }
            {
                static char load_log[512];
                q_snprintf(load_log, sizeof(load_log), "[Quest] LOAD (beam-in from API) quest_id=%s objective_id=%s (names filled when list loads)", qid[0] ? qid : "(none)", oid[0] ? oid : "(none)");
                ogengine_log_to_file(load_log);
            }
        }
        ogengine_invalidate_quest_cache();
        ogengine_refresh_quest_cache_in_background();  /* Start loading quest list so tracker can show name without opening popup */
        ogengine_request_inventory_in_background();    /* Start loading inventory so overlay and door checks have cache */
        ogengine_log_to_file("[OQuake] Profile loaded: quest cache invalidated, list will refetch");
        /* Persist session to oasisstar.json now so we stay logged in even if the game crashes before exit. */
        OQ_SaveStarConfigToFiles();
    }

    /* Show mint result in console when background pickup-with-mint completes (NFT ID + Hash). */
    {
        char item_buf[256] = {0}, nft_buf[128] = {0}, hash_buf[256] = {0};
        if (ogengine_consume_last_mint_result(item_buf, sizeof(item_buf), nft_buf, sizeof(nft_buf), hash_buf, sizeof(hash_buf)))
            Con_Printf("NFT minted: %s | ID: %s | Hash: %s\n", item_buf, nft_buf, hash_buf[0] ? hash_buf : "(none)");
    }
    /* Show any background errors (mint/add_item failure or pickup not queued) in console. */
    {
        char err_buf[512] = {0};
        if (ogengine_consume_last_background_error(err_buf, sizeof(err_buf)))
            Con_Printf("%s\n", err_buf);
    }
    /* Show STAR log messages in console when star debug is on (quests, XP refresh, monster kill, etc.). */
    {
        char log_buf[1024] = {0};
        int i;
        /* Never spin-drain unbounded logs in one frame; large bursts can stall the game loop. */
        const int max_logs_per_frame = g_star_debug_logging ? 25 : 64;
        for (i = 0; i < max_logs_per_frame; i++) {
            if (!ogengine_consume_console_log(log_buf, sizeof(log_buf)))
                break;
            if (g_star_debug_logging)
                Con_Printf("[STAR] %s\n", log_buf);
        }
    }

    /* Re-apply oasisstar.json after a short delay so mint/stack from JSON override any config.cfg load. */
    if (g_oq_reapply_json_frames == 0) {
        g_oq_reapply_json_frames = -1;
        if (g_json_config_path[0] && OQ_LoadJsonConfig(g_json_config_path)) {
            const char* config_url = oquake_ogengine_url.string;
            if (config_url && config_url[0])
                g_star_config.base_url = config_url;
        }
    } else if (g_oq_reapply_json_frames > 0) {
        g_oq_reapply_json_frames--;
    }

    if (g_oq_toast_frames > 0)
        g_oq_toast_frames--;

    /* XP refresh is done once in auth-done or API-key path; no delayed second call. */

    if (!sv.active || cls.demoplayback) {
        /* Leaving a map / demo: close overlays so movement bind capture always restores (Linux stuck WASD if HUD path skipped). */
        if (g_quest_popup_open) {
            g_quest_popup_open = false;
            OQ_OnQuestPopupClosed();
        }
        if (g_inventory_open) {
            g_inventory_open = false;
            g_inventory_send_popup = OQ_SEND_POPUP_NONE;
            OQ_UpdateSendPopupBindingCapture();
        }
        OQ_UpdatePopupInputCapture();
        /* Next time we are in-game, do not diff against menu/loading cl.* — that looks like mass pickups (spawn kit). */
        poll_need_spawn_baseline = true;
        OQ_PollCaptureItemStatsBaseline(
            &poll_prev_items, &poll_prev_shells, &poll_prev_nails, &poll_prev_rockets, &poll_prev_cells,
            &poll_prev_health, &poll_prev_armor, &poll_prev_valid);
        return;
    }
    /* Mid-signon: cl wiped/filling after serverinfo; never emit pickup deltas vs stale poll_prev. */
    if (cls.signon < OQ_VKQUAKE_SIGNONS) {
        OQ_PollCaptureItemStatsBaseline(
            &poll_prev_items, &poll_prev_shells, &poll_prev_nails, &poll_prev_rockets, &poll_prev_cells,
            &poll_prev_health, &poll_prev_armor, &poll_prev_valid);
        return;
    }
    /* New map (CL_ParseServerInfo → CL_ClearState) or first frame after menu: baseline = current spawn kit, no fake pickups. */
    if (poll_need_spawn_baseline || q_strcasecmp(cl.mapname, poll_map_baseline) != 0) {
        q_strlcpy(poll_map_baseline, cl.mapname, sizeof(poll_map_baseline));
        poll_need_spawn_baseline = false;
        /* Retry Doom→Quake grants each map; avoids transfer_done stuck after an early empty inventory. */
        OQ_ResetCrossGameBeamTransferState();
        OQ_PollCaptureItemStatsBaseline(
            &poll_prev_items, &poll_prev_shells, &poll_prev_nails, &poll_prev_rockets, &poll_prev_cells,
            &poll_prev_health, &poll_prev_armor, &poll_prev_valid);
        if (OQ_TryApplyCrossGameBeamInTransfers()) {
            OQ_PollCaptureItemStatsBaseline(
                &poll_prev_items, &poll_prev_shells, &poll_prev_nails, &poll_prev_rockets, &poll_prev_cells,
                &poll_prev_health, &poll_prev_armor, &poll_prev_valid);
        }
        return;
    }
    if (OQ_TryApplyCrossGameBeamInTransfers()) {
        OQ_PollCaptureItemStatsBaseline(
            &poll_prev_items, &poll_prev_shells, &poll_prev_nails, &poll_prev_rockets, &poll_prev_cells,
            &poll_prev_health, &poll_prev_armor, &poll_prev_valid);
    }
    OQuake_STAR_OnItemsChangedEx(poll_prev_items, (unsigned int)cl.items, 1);
    poll_prev_items = (unsigned int)cl.items;
    if (poll_prev_valid) {
        OQuake_STAR_OnStatsChangedEx(
            poll_prev_shells, cl.stats[STAT_SHELLS],
            poll_prev_nails, cl.stats[STAT_NAILS],
            poll_prev_rockets, cl.stats[STAT_ROCKETS],
            poll_prev_cells, cl.stats[STAT_CELLS],
            poll_prev_health, cl.stats[STAT_HEALTH],
            poll_prev_armor, cl.stats[STAT_ARMOR], 1);
    }
    poll_prev_shells = cl.stats[STAT_SHELLS];
    poll_prev_nails = cl.stats[STAT_NAILS];
    poll_prev_rockets = cl.stats[STAT_ROCKETS];
    poll_prev_cells = cl.stats[STAT_CELLS];
    poll_prev_health = cl.stats[STAT_HEALTH];
    poll_prev_armor = cl.stats[STAT_ARMOR];
    poll_prev_valid = 1;
}

/** Called from main thread by ogengine_sync_pump() when use-item (door key) completes. */
static void OQ_OnUseItemDone(void* user_data) {
    int success = 0;
    char err_buf[384] = {0};
    (void)user_data;
    if (!ogengine_sync_use_item_get_result(&success, err_buf, sizeof(err_buf)))
        return;
    if (!oq_door.pending) return;
    oq_door.pending = 0;
    if (!g_star_initialized || strcmp(oq_door.map, cl.mapname) ||
        strcmp(oq_door.player, g_star_username)) {
        oq_door.approved = 0;
        return;
    }
    if (success) {
        oq_door.approved = 1;
        OQ_RefreshOverlayFromClient();
        OQ_SetToastMessage("Key accepted. Use the door again to enter.");
        Con_Printf("Key accepted. Use the door again to enter.\n");
    } else {
        OQ_SetToastMessage(oq_door.silver ? "Check your Silver Key and connection." : "Check your connection and open the silver door first.");
        Con_Printf("Door locked. Check your keys and connection.\n");
    }
}

/* Only explicit campaign key names may request or redeem a spend. */
static int OQ_DoorKeyKind(const char* name) {
    if (!name) return 0;
    if (!q_strcasecmp(name, OQUAKE_ITEM_SILVER_KEY) || !q_strcasecmp(name, "Silver Key")) return 1;
    if (!q_strcasecmp(name, OQUAKE_ITEM_GOLD_KEY) || !q_strcasecmp(name, "Gold Key")) return 2;
    return 0;
}

/** Silver doors: only silver_key. Gold doors: only gold_key. No Doom keycards. */
static int OQ_FindKeyForDoor(int kind, char* out_name, size_t out_size) {
    ogengine_item_list_t* list = NULL;
    size_t i;
    if (!kind || !out_name || out_size < 2) return 0;
    out_name[0] = '\0';
    if (ogengine_get_inventory(&list) != OGENGINE_SUCCESS || !list || !list->items)
        return 0;
    for (i = 0; i < list->count; i++) {
        const char* n = list->items[i].name;
        if (!n || !n[0]) continue;
        /* Legacy Our World inventory uses both spellings. Keep map requests canonical. */
        if (OQ_DoorKeyKind(n) == kind ||
            (kind == 2 && (!q_strcasecmp(n, "Golden Key") || !q_strcasecmp(n, "golden_key")))) {
            q_strlcpy(out_name, n, out_size);
            ogengine_free_item_list(list);
            return 1;
        }
    }
    ogengine_free_item_list(list);
    return 0;
}

/** Door access: only open and consume when we have a key that matches this door. Uses actual item name from inventory for consumption (like ODOOM). QuakeC should call only when player presses use on the door, not on touch. */
int OQuake_STAR_CheckDoorAccess(const char* door_targetname, const char* required_key_name) {
    char actual_name[256];
    const char *target = door_targetname ? door_targetname : "";
    const char *context;
    int silver;
    if (!g_star_initialized || !required_key_name || !g_star_username[0] ||
        !cl.mapname[0] || strlen(g_star_username) >= sizeof(oq_door.player) ||
        strlen(target) >= sizeof(oq_door.target) || strlen(cl.mapname) >= sizeof(oq_door.map))
        return 0;
    int echo = !strcmp(required_key_name,"oasis_echo_silver") ? 1 :
               !strcmp(required_key_name,"oasis_echo_gold") ? 2 : 0;
    int kind = echo ? echo : OQ_DoorKeyKind(required_key_name);
    if (!kind) return 0;
    silver = kind == 1;
    if (oq_door.pending) return 0;
    if (oq_door.approved) {
        if (!strcmp(oq_door.map, cl.mapname) && !strcmp(oq_door.player, g_star_username)) {
            if (silver != oq_door.silver || echo != oq_door.echo || strcmp(oq_door.target, target)) return 0;
            oq_door.approved = 0;
            return 1;
        }
        oq_door.approved = 0;
    }
    if (ogengine_sync_use_item_in_progress()) return 0;
    /* Only the two campaign relays may ask the authenticated worker to
       recover an existing story milestone when the key has been spent. */
    if (echo) q_strlcpy(actual_name, required_key_name, sizeof(actual_name));
    else if (!OQ_FindKeyForDoor(kind, actual_name, sizeof(actual_name)))
        return 0;
    oq_door.pending = 1;
    oq_door.echo = echo;
    oq_door.silver = silver;
    q_strlcpy(oq_door.target, target, sizeof(oq_door.target));
    q_strlcpy(oq_door.map, cl.mapname, sizeof(oq_door.map));
    q_strlcpy(oq_door.player, g_star_username, sizeof(oq_door.player));
    context = silver ? "oquake_door_silver" : "oquake_door_gold";
    OQ_SetToastMessage("Checking key...");
    ogengine_sync_use_item_start(actual_name, context, OQ_OnUseItemDone, NULL);
    return 0;
}

/*-----------------------------------------------------------------------------
 * Debug mode toggle command (debugmode on/off)
 *-----------------------------------------------------------------------------*/
/*
static void OQ_DebugMode_f(void) {
    extern cvar_t developer;
    int argc = Cmd_Argc();
    
    if (argc < 2) {
        Con_Printf("Debug mode is currently %s\n", developer.value > 0.5f ? "ON" : "OFF");
        Con_Printf("Usage: debugmode <on|off>\n");
        return;
    }
    
    const char* arg = Cmd_Argv(1);
    if (strcmp(arg, "on") == 0 || strcmp(arg, "1") == 0) {
        Cvar_SetValueQuick(&developer, 1);
        Con_Printf("Debug mode enabled (developer messages will be shown)\n");
    } else if (strcmp(arg, "off") == 0 || strcmp(arg, "0") == 0) {
        Cvar_SetValueQuick(&developer, 0);
        Con_Printf("Debug mode disabled (developer messages hidden)\n");
    } else {
        Con_Printf("Usage: debugmode <on|off>\n");
    }
}
*/

/*-----------------------------------------------------------------------------
 * STAR console command (star <subcmd> [args...]) - same style as ODOOM
 *-----------------------------------------------------------------------------*/
void OQuake_STAR_Console_f(void) {
    int argc = Cmd_Argc();
    if (argc < 2) {
        Con_Printf("\n");
        Con_Printf("STAR API console commands (OQuake):\n");
        Con_Printf("\n");
        Con_Printf("  star version        - Show integration and API status\n");
        Con_Printf("  star status         - Show init state and last error\n");
        Con_Printf("  star cup [join|clan <name>|league|sprint|monsters|pvp|phone|weekly|monthly|quarterly|annual|ongoing|off] (append clan to a score view) - read first. Solo or clan entry lasts all week.\n");
        Con_Printf("  star inventory      - List items in STAR inventory\n");
        Con_Printf("  star lastpickup     - Show most recent synced pickup\n");
        Con_Printf("  star has <item>     - Check if you have an item (e.g. silver_key)\n");
        Con_Printf("  star add <item> [desc] [type] - Add item (dellams/anorak only)\n");
        Con_Printf("  star use <item> [context]     - Use item\n");
        Con_Printf("  star quest start|objective|complete ... - Quest progress\n");
        Con_Printf("  star bossnft <name> [desc]    - Create boss NFT (dellams/anorak only)\n");
        Con_Printf("  star deploynft <nft_id> <game> [loc] - Deploy boss NFT\n");
        Con_Printf("  star pickup ifmax <0|1> - At max: 1=pick up into STAR, 0=original Quake (leave on floor)\n");
        Con_Printf("  star pickup all <0|1> - 1=always add to STAR even when engine uses it, 0=only when at max\n");
        Con_Printf("  star pickup keycard <silver|gold> - Add key to STAR inventory (admin only)\n");
        Con_Printf("  star debug on|off|status - Toggle STAR debug logging\n");
        Con_Printf("  CVAR oquake_star_cross_game_log 1 - Log Doom->Quake beam transfer (console + star log)\n");
        Con_Printf("  Keys X / B - Toggle XP HUD / Beamed In line (like ODOOM; B N/A while quest popup open)\n");
        Con_Printf("  star send_avatar <user> <item_class> - Send item to avatar\n");
        Con_Printf("  star send_clan <clan> <item_class>   - Send item to clan\n");
        Con_Printf("  star beamin <username> <password> - Log in inside Quake\n");
        Con_Printf("  star beamed in <username> <password> - Alias for beamin\n");
        Con_Printf("  star beamin   - Log in using STAR_USERNAME/STAR_PASSWORD or API key\n");
        Con_Printf("  star beamout  - Log out / disconnect from STAR\n");
        Con_Printf("  star face on|off|status - Toggle beam-in face switch\n");
        Con_Printf("  star config        - Show current config (URLs, stack, mint options)\n");
        Con_Printf("  starconfig / star_config - Same as 'star config' (use if 'star config' is unrecognised)\n");
        Con_Printf("  star config save   - Write config to files now (also saved on exit)\n");
        Con_Printf("  star stack <armor|weapons|powerups|keys|sigils> <0|1> - Stack (1) or unlock (0)\n");
        Con_Printf("  star mint <armor|weapons|powerups|keys> <0|1> - Mint NFT when collecting (1=on, 0=off)\n");
        Con_Printf("  star mint monster <name> <0|1> - Mint NFT when killing monster (e.g. oquake_ogre)\n");
        Con_Printf("  star nftprovider <name> - Set NFT mint provider (e.g. SolanaOASIS)\n");
        Con_Printf("  star seturl <url>       - Set STAR API URL (saved to config)\n");
        Con_Printf("  star setoasisurl <url>  - Set OASIS API URL (saved to config)\n");
        Con_Printf("  star configfile json|cfg - Prefer oasisstar.json or config.cfg\n");
        Con_Printf("  star reloadconfig  - Reload from oasisstar.json\n");
        Con_Printf("\n");
        return;
    }
    const char* sub = Cmd_Argv(1);
    if (strcmp(sub, "offline") == 0) {
        OQuake_STAR_OfflineSyncCommand(argc > 2 ? Cmd_Argv(2) : "status");
        return;
    }
    if (!sub) {
        Con_Printf("Error: No subcommand provided.\n");
        return;
    }
    if (strcmp(sub, "pickup") == 0) {
        if (argc >= 4 && strcmp(Cmd_Argv(2), "ifmax") == 0) {
            int on = (Cmd_Argv(3)[0] == '1' && Cmd_Argv(3)[1] == '\0') ? 1 : 0;
            Cvar_Set("oquake_star_always_allow_pickup_if_max", on ? "1" : "0");
            OQ_SaveStarConfigToFiles();
            Con_Printf("Pick up when at max (always_allow_pickup_if_max) set to %s. Config saved.\n", on ? "1" : "0");
            return;
        }
        if (argc >= 4 && strcmp(Cmd_Argv(2), "all") == 0) {
            int on = (Cmd_Argv(3)[0] == '1' && Cmd_Argv(3)[1] == '\0') ? 1 : 0;
            Cvar_Set("oquake_star_always_add_items_to_inventory", on ? "1" : "0");
            OQ_SaveStarConfigToFiles();
            Con_Printf("Always add to STAR (always_add_items_to_inventory) set to %s. Config saved.\n", on ? "1" : "0");
            return;
        }
        if (argc < 4 || strcmp(Cmd_Argv(2), "keycard") != 0) {
            Con_Printf("Usage: star pickup ifmax <0|1> - At max: 1=pick up into STAR, 0=original Quake (leave on floor)\n");
            Con_Printf("       star pickup all <0|1> - 1=always add to STAR even when engine uses it, 0=only when at max\n");
            Con_Printf("       star pickup keycard <silver|gold> - Add key to STAR inventory (admin only)\n");
            return;
        }
        if (!OQ_AllowPrivilegedCommands()) { Con_Printf("Only dellams or anorak can use star pickup keycard.\n"); return; }
        const char* color = Cmd_Argv(3);
        const char* name = NULL;
        const char* desc = NULL;
        if (strcmp(color, "silver") == 0) { name = OQUAKE_ITEM_SILVER_KEY; desc = get_key_description(name); }
        else if (strcmp(color, "gold") == 0) { name = OQUAKE_ITEM_GOLD_KEY; desc = get_key_description(name); }
        else { Con_Printf("Unknown keycard: %s. Use silver|gold.\n", color); return; }
        ogengine_queue_pickup_with_mint(name, desc, "Quake", "KeyItem", 1, NULL, NULL, 1);
        ogengine_result_t r = ogengine_flush_add_item_jobs();
        if (r == OGENGINE_SUCCESS) {
            Con_Printf("Added %s to STAR inventory.\n", name);
            q_strlcpy(g_star_last_pickup_name, name, sizeof(g_star_last_pickup_name));
            q_strlcpy(g_star_last_pickup_desc, desc ? desc : "", sizeof(g_star_last_pickup_desc));
            q_strlcpy(g_star_last_pickup_type, "KeyItem", sizeof(g_star_last_pickup_type));
            g_star_has_last_pickup = true;
        } else Con_Printf("Failed: %s\n", ogengine_get_last_error());
        return;
    }
    if (strcmp(sub, "version") == 0) {
        Con_Printf("STAR API integration 1.0 (OQuake)\n");
        Con_Printf("  Initialized: %s\n", star_initialized() ? "yes" : "no");
        if (!star_initialized()) Con_Printf("  Last error: %s\n", ogengine_get_last_error());
        return;
    }
    if (strcmp(sub, "status") == 0) {
        Con_Printf("STAR API initialized: %s\n", star_initialized() ? "yes" : "no");
        Con_Printf("Last error: %s\n", ogengine_get_last_error());
        return;
    }
    if (strcmp(sub, "cup") == 0 || strcmp(sub, "phone") == 0) {
        const char* option = !strcmp(sub, "phone") && argc == 2 ? "phone" : argc > 2 ? Cmd_Argv(2) : "";
        if (!strcmp(sub, "phone") && strcmp(option, "phone") && strcmp(option, "off")) return;
        int action = !*option ? 1 : !strcmp(option, "join") ? 2 : !strcmp(option, "off") ? 3 : !strcmp(option, "league") ? 4 :
            !strcmp(option, "weekly") ? 17 :
            !strcmp(option, "monthly") ? 18 :
            !strcmp(option, "quarterly") ? 19 :
            !strcmp(option, "annual") ? 20 :
            !strcmp(option, "ongoing") ? 21 :
            (!strcmp(option, "phone") || !strcmp(option, "radio")) ? 16 : !strcmp(option, "sprint") ? 5 : !strcmp(option, "monsters") ? 8 : !strcmp(option, "pvp") ? 9 : 0;
        const char* clan = !strcmp(option, "clan") && argc == 4 ? Cmd_Argv(3) : NULL;
        if (clan && *clan) action = 10;
        if (action >= 5 && action <= 9 && argc == 4 && !strcmp(Cmd_Argv(3), "clan"))
            action += 6;  /* Read the clan board without changing enrolment. */
        if (!action || (action < 10 && argc > 3)) {
            Con_Printf("Use star cup [join|clan <name>|league|sprint|monsters|pvp|phone|weekly|monthly|quarterly|annual|ongoing|off] (append clan to a score view). Quote names with spaces.\n");
            return;
        }
        if (action != 3 && !g_star_beamed_in) {
            Con_Printf("Beam in before checking the Rescue Cup.\n");
            return;
        }
        char cup[96] = {0};
        int n = action == 10 ? ogengine_rescue_cup_clan(clan, strlen(clan), cup, sizeof(cup))
                            : ogengine_rescue_cup_hud(action, cup, sizeof(cup));
        Con_Printf("%s\n", action == 3 ? "Cup hidden" : n > 0 ? cup : "Cup unavailable");
        if (action == 1)
            Con_Printf("Weekly Rescue Cup: join before saving the Shadow Titan in Our World.\n"
                "Celebrate for one point per UTC day. Resets Sunday. See HUD for rank.\n");
        return;
    }
    if (strcmp(sub, "inventory") == 0) {
        if (!star_initialized()) { Con_Printf("STAR API not initialized. %s\n", ogengine_get_last_error()); return; }
        if (ogengine_sync_inventory_in_progress()) {
            Con_Printf("Inventory sync in progress. Run 'star inventory' again in a moment.\n");
            return;
        }
        /* Refresh from client cache (one get_inventory); then print. */
        OQ_RefreshOverlayFromClient();
        if (g_inventory_count > 0) {
            size_t i;
            Con_Printf("STAR inventory (%d items):\n", g_inventory_count);
            for (i = 0; i < (size_t)g_inventory_count; i++) {
                const char *type = g_inventory_entries[i].item_type[0] ? g_inventory_entries[i].item_type : "n/a";
                int qty = g_inventory_entries[i].quantity > 0 ? g_inventory_entries[i].quantity : 1;
                Con_Printf("  %s - %s (type=%s, qty=%d)\n",
                    g_inventory_entries[i].name,
                    g_inventory_entries[i].description,
                    type,
                    qty);
            }
        } else {
            Con_Printf("STAR inventory is empty.\n");
        }
        return;
    }
    if (strcmp(sub, "has") == 0) {
        if (argc < 3) { Con_Printf("Usage: star has <item_name>\n"); return; }
        int has = ogengine_has_item(Cmd_Argv(2));
        Con_Printf("Has '%s': %s\n", Cmd_Argv(2), has ? "yes" : "no");
        return;
    }
    if (strcmp(sub, "add") == 0) {
        if (!OQ_AllowPrivilegedCommands()) { Con_Printf("Only dellams or anorak can use star add.\n"); return; }
        if (argc < 3) { Con_Printf("Usage: star add <item_name> [description] [item_type]\n"); return; }
        const char* name = Cmd_Argv(2);
        const char* desc = argc > 3 ? Cmd_Argv(3) : "Added from console";
        const char* type = argc > 4 ? Cmd_Argv(4) : "Miscellaneous";
        ogengine_queue_pickup_with_mint(name, desc, "Quake", type, 1, NULL, NULL, 1);
        ogengine_result_t r = ogengine_flush_add_item_jobs();
        if (r == OGENGINE_SUCCESS) {
            Con_Printf("Added '%s' to STAR inventory.\n", name);
            q_strlcpy(g_star_last_pickup_name, name, sizeof(g_star_last_pickup_name));
            q_strlcpy(g_star_last_pickup_desc, desc ? desc : "", sizeof(g_star_last_pickup_desc));
            q_strlcpy(g_star_last_pickup_type, type ? type : "Miscellaneous", sizeof(g_star_last_pickup_type));
            g_star_has_last_pickup = true;
        } else Con_Printf("Failed to add '%s': %s\n", name, ogengine_get_last_error());
        return;
    }
    if (strcmp(sub, "use") == 0) {
        if (argc < 3) { Con_Printf("Usage: star use <item_name> [context]\n"); return; }
        const char* ctx = argc > 3 ? Cmd_Argv(3) : "console";
        // ogengine_queue_use_item(Cmd_Argv(2), ctx);
        // int r = ogengine_flush_use_item_jobs();
        int ok = ogengine_use_item(Cmd_Argv(2), ctx);
        Con_Printf("Use '%s' (context %s): %s\n", Cmd_Argv(2), ctx, ok ? "ok" : "failed");
        if (!ok) Con_Printf("  %s\n", ogengine_get_last_error());
        return;
    }
    if (strcmp(sub, "lastpickup") == 0) {
        if (!g_star_has_last_pickup) {
            Con_Printf("No pickup has been synced to STAR yet in this session.\n");
            return;
        }
        Con_Printf("Last STAR-synced pickup:\n  name: %s\n  type: %s\n  desc: %s\n", g_star_last_pickup_name, g_star_last_pickup_type, g_star_last_pickup_desc);
        return;
    }
    if (strcmp(sub, "quest") == 0) {
        if (argc < 3) { Con_Printf("Usage: star quest start|objective|complete ...\n"); return; }
        const char* qsub = Cmd_Argv(2);
        if (strcmp(qsub, "start") == 0) {
            if (argc < 4) { Con_Printf("Usage: star quest start <quest_id>\n"); return; }
            ogengine_result_t r = ogengine_start_quest(Cmd_Argv(3));
            Con_Printf(r == OGENGINE_SUCCESS ? "Quest started.\n" : "Failed: %s\n", ogengine_get_last_error());
            return;
        }
        if (strcmp(qsub, "objective") == 0) {
            if (argc < 5) { Con_Printf("Usage: star quest objective <quest_id> <objective_id>\n"); return; }
            Con_Printf("[Quests] Quake: completing objective quest=%s objective=%s (console)\n", Cmd_Argv(3), Cmd_Argv(4));
            ogengine_result_t r = ogengine_complete_quest_objective(Cmd_Argv(3), Cmd_Argv(4), "Quake");
            if (r == OGENGINE_SUCCESS)
                g_quest_tracker_needs_refresh = 1;
            Con_Printf(r == OGENGINE_SUCCESS ? "Objective completed.\n" : "Failed: %s\n", ogengine_get_last_error());
            return;
        }
        if (strcmp(qsub, "complete") == 0) {
            if (argc < 4) { Con_Printf("Usage: star quest complete <quest_id>\n"); return; }
            ogengine_result_t r = ogengine_complete_quest(Cmd_Argv(3));
            Con_Printf(r == OGENGINE_SUCCESS ? "Quest completed.\n" : "Failed: %s\n", ogengine_get_last_error());
            return;
        }
        Con_Printf("Unknown: star quest %s. Use start|objective|complete.\n", qsub);
        return;
    }
    if (strcmp(sub, "bossnft") == 0) {
        if (!OQ_AllowPrivilegedCommands()) { Con_Printf("Only dellams or anorak can use star bossnft.\n"); return; }
        if (argc < 3) { Con_Printf("Usage: star bossnft <boss_name> [description]\n"); return; }
        const char* name = Cmd_Argv(2);
        const char* desc = argc > 3 ? Cmd_Argv(3) : "Boss from OQuake";
        char nft_id[64] = {0};
        const char* prov = oquake_star_nft_provider.string && oquake_star_nft_provider.string[0] ? oquake_star_nft_provider.string : NULL;
        ogengine_result_t r = ogengine_create_monster_nft(name, desc, "Quake", "{}", prov, nft_id);
        if (r == OGENGINE_SUCCESS) Con_Printf("Boss NFT created. ID: %s\n", nft_id[0] ? nft_id : "(none)");
        else Con_Printf("Failed: %s\n", ogengine_get_last_error());
        return;
    }
    if (strcmp(sub, "deploynft") == 0) {
        if (argc < 4) { Con_Printf("Usage: star deploynft <nft_id> <target_game> [location]\n"); return; }
        const char* loc = argc > 4 ? Cmd_Argv(4) : "";
        ogengine_result_t r = ogengine_deploy_boss_nft(Cmd_Argv(2), Cmd_Argv(3), loc);
        Con_Printf(r == OGENGINE_SUCCESS ? "NFT deploy requested.\n" : "Failed: %s\n", ogengine_get_last_error());
        return;
    }
    if (strcmp(sub, "debug") == 0) {
        if (argc < 3 || !Cmd_Argv(2) || strcmp(Cmd_Argv(2), "status") == 0) {
            Con_Printf("STAR debug logging is %s\n", g_star_debug_logging ? "on" : "off");
            Con_Printf("Usage: star debug on|off|status\n");
            return;
        }
        if (strcmp(Cmd_Argv(2), "on") == 0) {
            g_star_debug_logging = true;
            ogengine_set_debug(1);
            Con_Printf("STAR debug logging enabled. Check console and star_api.log (in id1 or exe dir).\n");
            OQ_StarDebugLog("STAR debug ON | max_health=%s max_armor=%s always_add=%s allow_pickup_if_max=%s use_health_on_pickup=%s use_armor_on_pickup=%s use_powerup_on_pickup=%s",
                oquake_star_max_health.string, oquake_star_max_armor.string,
                oquake_star_always_add_items_to_inventory.string, oquake_star_always_allow_pickup_if_max.string,
                oquake_star_use_health_on_pickup.string, oquake_star_use_armor_on_pickup.string, oquake_star_use_powerup_on_pickup.string);
            return;
        }
        if (strcmp(Cmd_Argv(2), "off") == 0) { g_star_debug_logging = false; ogengine_set_debug(0); Con_Printf("STAR debug logging disabled.\n"); return; }
        Con_Printf("Unknown debug option: %s. Use on|off|status.\n", Cmd_Argv(2));
        return;
    }
    if (strcmp(sub, "send_avatar") == 0) {
        if (argc < 4) { Con_Printf("Usage: star send_avatar <username> <item_class>\n"); return; }
        Con_Printf("Send to avatar: \"%s\" item \"%s\" (STAR send API not yet implemented).\n", Cmd_Argv(2), Cmd_Argv(3));
        return;
    }
    if (strcmp(sub, "send_clan") == 0) {
        if (argc < 4) { Con_Printf("Usage: star send_clan <clan_name> <item_class>\n"); return; }
        Con_Printf("Send to clan: \"%s\" item \"%s\" (STAR send API not yet implemented).\n", Cmd_Argv(2), Cmd_Argv(3));
        return;
    }
    if (strcmp(sub, "beamin") == 0 || (strcmp(sub, "beamed") == 0 && argc >= 3 && strcmp(Cmd_Argv(2), "in") == 0)) {
        const char* runtime_user = NULL;
        const char* runtime_pass = NULL;
        int arg_shift = (strcmp(sub, "beamed") == 0) ? 1 : 0;
        if (argc >= (4 + arg_shift) && strcmp(Cmd_Argv(2 + arg_shift), "jwt") != 0) {
            runtime_user = Cmd_Argv(2 + arg_shift);
            runtime_pass = Cmd_Argv(3 + arg_shift);
        }

        if (star_initialized() && !runtime_user) { Con_Printf("Already logged in. Use 'star beamout' first.\n"); return; }
        if (star_initialized() && runtime_user) {
        ogengine_cleanup();
        memset(&oq_door, 0, sizeof(oq_door));
        g_star_initialized = 0;
        oq_kills = 0;
        g_star_beamed_in = 0;
        OQ_ResetCrossGameBeamTransferState();
        }

        if (runtime_user && runtime_pass && OQ_IsMockAnorakCredentials(runtime_user, runtime_pass)) {
            g_star_initialized = 1;
            q_strlcpy(g_star_username, runtime_user, sizeof(g_star_username));
            /* Save to CVARs */
            Cvar_Set("oquake_star_username", runtime_user);
            Cvar_Set("oquake_star_password", runtime_pass);
            OQ_ApplyBeamFacePreference();
            Con_Printf("Beam-in successful (mock). Welcome, %s.\n", runtime_user);
            return;
        }

        Cvar_SetValueQuick(&oasis_star_anorak_face, 0);
        
        /* Load API URL: CVAR -> env -> default */
        const char* api_url = oquake_ogengine_url.string;
        if (!api_url || !api_url[0]) {
            api_url = getenv("OGENGINE_URL");
            if (!api_url || !api_url[0]) {
                api_url = "https://star-api.oasisplatform.world/api";
            }
        }
        g_star_config.base_url = api_url;
        
        /* Load API key: runtime -> CVAR -> env */
        const char* api_key = NULL;
        if (runtime_user && runtime_pass) {
            /* If username/password provided, use CVAR or env for API key */
            api_key = oquake_ogengine_key.string;
            if (!api_key || !api_key[0]) {
                api_key = getenv("OGENGINE_KEY");
            }
        } else {
            api_key = oquake_ogengine_key.string;
            if (!api_key || !api_key[0]) {
                api_key = getenv("OGENGINE_KEY");
            }
        }
        g_star_config.api_key = api_key;
        
        /* Load Avatar ID: CVAR -> env */
        const char* avatar_id = oquake_star_avatar_id.string;
        if (!avatar_id || !avatar_id[0]) {
            avatar_id = getenv("STAR_AVATAR_ID");
        }
        g_star_config.avatar_id = avatar_id;
        g_star_config.timeout_seconds = 30;
        {
            const char *tr = oquake_star_transport.string;
            g_star_config.transport = (tr && q_strcasecmp(tr, "native") == 0) ? 1 : 0;
        }
        g_star_config.oasis_dna_path = (oquake_oasis_dna_path.string && oquake_oasis_dna_path.string[0]) ? oquake_oasis_dna_path.string : NULL;
        ogengine_result_t r = oglib_edge_configure(&g_edge_settings);
        if (r == OGENGINE_SUCCESS) r = ogengine_init(&g_star_config);
        if (r != OGENGINE_SUCCESS) {
            Con_Printf("Beamin failed - init: %s\n", ogengine_get_last_error());
            return;
        }
        /* SSO POST /api/avatar/authenticate goes to WEB4 (_oasisBaseUrl), not ogengine_url (WEB5). Apply from game config when set. */
        {
            const char *oasis_apply = NULL;
            if (oquake_oasis_api_url.string && oquake_oasis_api_url.string[0])
                oasis_apply = oquake_oasis_api_url.string;
            else
                oasis_apply = getenv("OASIS_WEB4_API_BASE_URL");
            if (oasis_apply && oasis_apply[0])
                ogengine_set_oasis_base_url(oasis_apply);
            else
                ogengine_log_to_file("[OQuake] Beamin: no oasis_api_url in cvars/json and no OASIS_WEB4_API_BASE_URL; STAR Init may still set WEB4 (e.g. localhost STAR :7777 -> OASIS :8888).");
        }
        /* Load username: runtime -> CVAR -> env */
        const char* username = runtime_user;
        if (!username || !username[0]) {
            username = oquake_star_username.string;
            if (!username || !username[0]) {
                username = getenv("STAR_USERNAME");
            }
        }
        
        /* Load password: runtime -> CVAR -> env */
        const char* password = runtime_pass;
        if (!password || !password[0]) {
            password = oquake_star_password.string;
            if (!password || !password[0]) {
                password = getenv("STAR_PASSWORD");
            }
        }
        
        if (username && password) {
            if (ogengine_sync_auth_in_progress()) {
                Con_Printf("Authentication already in progress. Please wait...\n");
                return;
            }
            g_star_auth_timed_out = 0;
            {
                extern double realtime;
                g_star_async_auth_start_realtime = realtime;
            }
            ogengine_sync_auth_start(username, password, OQ_OnAuthDone, NULL);
            g_star_async_auth_pending = 1;
            {
                char logb[640];
                const char *ou = (oquake_oasis_api_url.string && oquake_oasis_api_url.string[0]) ? oquake_oasis_api_url.string : "(not set)";
                q_snprintf(logb, sizeof(logb),
                    "[OQuake] Beamin: async SSO user=%s ogengine_url=%s oasis_api_url=%s (wall timeout %.0fs; HttpClient %ds). WEB4 POST /api/avatar/authenticate uses oasis, not ogengine_url.",
                    username, api_url, ou, OQ_BEAMIN_ASYNC_TIMEOUT_SEC, g_star_config.timeout_seconds > 0 ? g_star_config.timeout_seconds : 30);
                ogengine_log_to_file(logb);
            }
            Con_Printf("Authenticating... Please wait...\n");
            if (runtime_user) Cvar_Set("oquake_star_username", runtime_user);
            if (runtime_pass) Cvar_Set("oquake_star_password", runtime_pass);
            return;
        }
        if (g_star_config.api_key && g_star_config.avatar_id) {
            g_star_initialized = 1;
            oq_kills = 0;
            g_star_beamed_in = 0;
            q_strlcpy(g_star_username, "Beaming in...", sizeof(g_star_username));
            if (ogengine_restore_session() != OGENGINE_SUCCESS)
                Con_Printf("Beam-in failed: %s\n", ogengine_get_last_error());
            return;
        }
        Con_Printf("Set STAR_USERNAME/STAR_PASSWORD or OGENGINE_KEY/STAR_AVATAR_ID and try again.\n");
        return;
    }
    if (strcmp(sub, "beamout") == 0) {
        if (!star_initialized()) { Con_Printf("Not logged in. Use 'star beamin' to log in.\n"); return; }
        ogengine_cleanup();
        memset(&oq_door, 0, sizeof(oq_door));
        g_star_initialized = 0;
        oq_kills = 0;
        g_star_beamed_in = 0;
        OQ_ResetCrossGameBeamTransferState();
        g_star_refresh_xp_called_this_session = 0;  /* Next beam-in will call refresh once. */
        memset(&oq_door, 0, sizeof(oq_door));
        g_star_username[0] = 0;
        Cvar_SetValueQuick(&oasis_star_anorak_face, 0);
        Con_Printf("Logged out (beamout). Use 'star beamin' to log in again.\n");
        return;
    }
    if (strcmp(sub, "face") == 0) {
        Con_Printf("\n");
        if (argc < 3 || !Cmd_Argv(2) || strcmp(Cmd_Argv(2), "status") == 0) {
            Con_Printf("Beam-in face switch is %s\n", oasis_star_beam_face.value > 0.5f ? "on" : "off");
            Con_Printf("Usage: star face on|off|status\n");
            Con_Printf("\n");
            return;
        }
        if (Cmd_Argv(2) && strcmp(Cmd_Argv(2), "on") == 0) {
            Cvar_SetValueQuick(&oasis_star_beam_face, 1);
            OQ_ApplyBeamFacePreference();
            OQ_SaveStarConfigToFiles();
            Con_Printf("Beam-in face switch enabled.\n");
            Con_Printf("\n");
            return;
        }
        if (Cmd_Argv(2) && strcmp(Cmd_Argv(2), "off") == 0) {
            Cvar_SetValueQuick(&oasis_star_beam_face, 0);
            Cvar_SetValueQuick(&oasis_star_anorak_face, 0);
            OQ_SaveStarConfigToFiles();
            Con_Printf("Beam-in face switch disabled.\n");
            Con_Printf("\n");
            return;
        }
        Con_Printf("Unknown face option: %s. Use on|off|status.\n", Cmd_Argv(2) ? Cmd_Argv(2) : "(none)");
        Con_Printf("\n");
        return;
    }
    if (sub && q_strcasecmp(sub, "config") == 0) {
        const char* save_arg = (argc >= 3) ? Cmd_Argv(2) : NULL;
        if (save_arg && strcmp(save_arg, "save") == 0) {
            OQ_SaveStarConfigToFiles();
            Con_Printf("Config saved to oasisstar.json and config.cfg (if paths found).\n");
            return;
        }
        OQ_StarConfig_f();
        return;
    }
    if (strcmp(sub, "stack") == 0) {
        if (argc < 4) {
            Con_Printf("Usage: star stack <armor|weapons|powerups|keys|sigils> <0|1>\n");
            Con_Printf("  1 = stack (each pickup adds quantity), 0 = unlock (one per type). Ammo always stacks.\n");
            return;
        }
        const char* cat = Cmd_Argv(2);
        const char* val = Cmd_Argv(3);
        int on = (val[0] == '1' && val[1] == '\0') ? 1 : 0;
        const char* cvar = NULL;
        if (strcmp(cat, "armor") == 0) cvar = "oquake_star_stack_armor";
        else if (strcmp(cat, "weapons") == 0) cvar = "oquake_star_stack_weapons";
        else if (strcmp(cat, "powerups") == 0) cvar = "oquake_star_stack_powerups";
        else if (strcmp(cat, "keys") == 0) cvar = "oquake_star_stack_keys";
        else if (strcmp(cat, "sigils") == 0) cvar = "oquake_star_stack_sigils";
        if (!cvar) {
            Con_Printf("Unknown category: %s. Use armor|weapons|powerups|keys|sigils\n", cat);
            return;
        }
        Cvar_Set(cvar, on ? "1" : "0");
        OQ_SaveStarConfigToFiles();
        Con_Printf("%s set to %s (%s). Config files updated.\n", cvar, on ? "1" : "0", on ? "stack" : "unlock");
        return;
    }
    if (strcmp(sub, "mint") == 0) {
        if (argc >= 5 && strcmp(Cmd_Argv(2), "monster") == 0) {
            const char* name_arg = Cmd_Argv(3);
            const char* val = Cmd_Argv(4);
            int on = (val[0] == '1' && val[1] == '\0') ? 1 : 0;
            int i;
            const oquake_monster_entry_t* chosen = NULL;
            int chosen_idx = -1;
            for (i = 0; i < OQ_MONSTER_COUNT; i++) {
                if (q_strcasecmp(OQUAKE_MONSTERS[i].config_key, name_arg) == 0) { chosen = &OQUAKE_MONSTERS[i]; chosen_idx = i; break; }
                if (q_strcasecmp(OQUAKE_MONSTERS[i].display_name, name_arg) == 0) { chosen = &OQUAKE_MONSTERS[i]; chosen_idx = i; break; }
                if (OQUAKE_MONSTERS[i].engine_name && q_strcasecmp(OQUAKE_MONSTERS[i].engine_name, name_arg) == 0) { chosen = &OQUAKE_MONSTERS[i]; chosen_idx = i; break; }
            }
            if (!chosen || chosen_idx < 0 || chosen_idx >= OQ_MONSTER_FLAGS_MAX) {
                Con_Printf("Unknown monster: %s. Use star config to see list (e.g. oquake_ogre, Shambler).\n", name_arg);
                return;
            }
            for (i = 0; i < OQ_MONSTER_COUNT && i < OQ_MONSTER_FLAGS_MAX; i++)
                if (strcmp(OQUAKE_MONSTERS[i].config_key, chosen->config_key) == 0)
                    g_oq_mint_monster_flags[i] = on ? 1 : 0;
            OQ_SaveStarConfigToFiles();
            Con_Printf("Mint NFT for %s (mint_monster_%s) set to %s. Config saved.\n", chosen->display_name, chosen->config_key, on ? "on" : "off");
            return;
        }
        if (argc < 4) {
            Con_Printf("Usage: star mint <armor|weapons|powerups|keys> <0|1>\n");
            Con_Printf("       star mint monster <name> <0|1>\n");
            Con_Printf("  1 = mint NFT when collecting/killing that category, 0 = off.\n");
            return;
        }
        const char* cat = Cmd_Argv(2);
        const char* val = Cmd_Argv(3);
        int on = (val[0] == '1' && val[1] == '\0') ? 1 : 0;
        const char* cvar = NULL;
        if (strcmp(cat, "armor") == 0) cvar = "oquake_star_mint_armor";
        else if (strcmp(cat, "weapons") == 0) cvar = "oquake_star_mint_weapons";
        else if (strcmp(cat, "powerups") == 0) cvar = "oquake_star_mint_powerups";
        else if (strcmp(cat, "keys") == 0) cvar = "oquake_star_mint_keys";
        if (!cvar) {
            Con_Printf("Unknown category: %s. Use armor|weapons|powerups|keys or star mint monster <name> <0|1>.\n", cat);
            return;
        }
        Cvar_Set(cvar, on ? "1" : "0");
        OQ_SaveStarConfigToFiles();
        Con_Printf("%s set to %s. Config files updated.\n", cvar, on ? "1" : "0");
        return;
    }
    if (strcmp(sub, "nftprovider") == 0) {
        if (argc < 3) {
            Con_Printf("Usage: star nftprovider <name>\n");
            Con_Printf("  e.g. SolanaOASIS (default). Used when minting inventory item NFTs.\n");
            return;
        }
        Cvar_Set("oquake_star_nft_provider", Cmd_Argv(2));
        OQ_SaveStarConfigToFiles();
        Con_Printf("NFT provider set to: %s. Config files updated.\n", Cmd_Argv(2));
        return;
    }
    if (strcmp(sub, "seturl") == 0) {
        if (argc < 3) {
            Con_Printf("Usage: star seturl <ogengine_url>\n");
            return;
        }
        Cvar_Set("oquake_ogengine_url", Cmd_Argv(2));
        OQ_SaveStarConfigToFiles();
        Con_Printf("STAR API URL set to: %s. Config files updated.\n", Cmd_Argv(2));
        return;
    }
    if (strcmp(sub, "setoasisurl") == 0) {
        if (argc < 3) {
            Con_Printf("Usage: star setoasisurl <oasis_api_url>\n");
            return;
        }
        Cvar_Set("oquake_oasis_api_url", Cmd_Argv(2));
        if (g_star_initialized)
            ogengine_set_oasis_base_url(Cmd_Argv(2));
        OQ_SaveStarConfigToFiles();
        Con_Printf("OASIS API URL set to: %s. Config files updated.\n", Cmd_Argv(2));
        return;
    }
    if (strcmp(sub, "configfile") == 0) {
        if (argc < 3) {
            Con_Printf("Usage: star configfile json|cfg\n");
            Con_Printf("  json - prefer oasisstar.json (default)\n");
            Con_Printf("  cfg  - prefer config.cfg\n");
            return;
        }
        const char* val = Cmd_Argv(2);
        if (q_strcasecmp(val, "json") == 0) {
            Cvar_Set("oquake_star_config_file", "json");
            OQ_SaveStarConfigToFiles();
            Con_Printf("Config file preference set to json. Config files updated.\n");
            return;
        }
        if (q_strcasecmp(val, "cfg") == 0) {
            Cvar_Set("oquake_star_config_file", "cfg");
            OQ_SaveStarConfigToFiles();
            Con_Printf("Config file preference set to cfg. Config files updated.\n");
            return;
        }
        Con_Printf("Unknown value: %s. Use json or cfg.\n", val);
        return;
    }
    if (strcmp(sub, "reloadconfig") == 0) {
        if (g_json_config_path[0] && OQ_LoadJsonConfig(g_json_config_path)) {
            Con_Printf("Reloaded config from: %s\n", g_json_config_path);
            return;
        }
        char path[512];
        if (OQ_FindConfigFile("oasisstar.json", path, sizeof(path)) && OQ_LoadJsonConfig(path)) {
            q_strlcpy(g_json_config_path, path, sizeof(g_json_config_path));
            Con_Printf("Reloaded config from: %s\n", path);
            return;
        }
        Con_Printf("Could not find or load oasisstar.json. Try exec config.cfg for config.cfg.\n");
        return;
    }
    Con_Printf("Unknown STAR subcommand: '%s'. Type 'star' for list.\n", sub ? sub : "(null)");
}

void OQuake_STAR_DrawInventoryOverlay(cb_context_t* cbx) {
    if (!cbx)
        return;
    int panel_w;
    int panel_h;
    int panel_x;
    int panel_y;
    int tab_y;
    int tab_slot_w;
    int tab;
    int draw_y;
    int row;
    int rep_indices[OQ_MAX_INVENTORY_ITEMS];
    char grouped_labels[OQ_MAX_INVENTORY_ITEMS][OQ_GROUP_LABEL_MAX];
    int grouped_modes[OQ_MAX_INVENTORY_ITEMS];
    int grouped_values[OQ_MAX_INVENTORY_ITEMS];
    qboolean grouped_pending[OQ_MAX_INVENTORY_ITEMS];
    int grouped_count;
    int visible_end;
    char line[512];

    /* When not beamed in we still draw the inventory popup (empty, with "Not beamed in" / "Offline - use STAR BEAMIN") so I key always shows the panel. */
    /* Report level time to STAR for quest time-limit objectives (same clock as scoreboard TAB). ~10s throttle. */
    if (g_star_initialized && sv.active && !cls.demoplayback) {
        static float s_oq_quest_level_time_last = -1e9f;
        float t = (float)cl.time;
        if (t - s_oq_quest_level_time_last >= 10.f) {
            s_oq_quest_level_time_last = t;
            ogengine_queue_quest_level_time("Quake", (int)(t + 0.5f));
        }
    }
    /* Draw toast first every frame (so it shows when C/F or E at max even if overlay is closed) */
    OQuake_STAR_DrawToast(cbx);
    /* Check if background operations completed */
    OQ_CheckAuthenticationComplete();
    OQ_CheckInventoryRefreshComplete();

    /* Q key: edge-triggered toggle for quest popup (same pattern as I for inventory - poll in draw path so it works regardless of binding) */
    {
        static int s_q_key = -1;
        if (s_q_key < 0)
            s_q_key = Key_StringToKeynum("q");
        if (s_q_key >= 0 && s_q_key < MAX_KEYS && key_dest != key_message && key_dest != key_console && key_dest != key_menu) {
            if (keydown[s_q_key] && !g_quest_key_was_down) {
                g_quest_popup_open = !g_quest_popup_open;
                if (g_quest_popup_open) {
                    /* STAR: no progress POST/merge and no quest-cache replace from GET while popup open (see ogengine_set_quest_popup_open). Cache stays client-merged during play; no GET on open (would be discarded while flag is set). */
                    ogengine_set_quest_popup_open(1);
                    g_quest_popup_sync_to_tracker = 1;  /* Sync selection to tracked quest once list is ready */
                    g_quest_popup_sync_objective_once = 1;  /* Sync objective selection to tracked objective once */
                    g_quest_popup_suppress_enter_frames = 0;  /* do not block Enter; Q is edge-triggered so accidental Enter is rare */
                    g_quest_selected_index = 0;
                    g_quest_scroll = 0;
                    g_quest_focus = OQ_QUEST_FOCUS_MAIN;
                    g_quest_prereq_selected = 0;
                    g_quest_prereq_scroll = 0;
                    g_quest_objectives_selected = 0;
                    g_quest_objectives_scroll = 0;
                    g_quest_subquest_selected = 0;
                    g_quest_subquest_scroll = 0;
                } else {
                    OQ_OnQuestPopupClosed();
                }
                g_quest_key_was_down = true;
            }
            if (!keydown[s_q_key])
                g_quest_key_was_down = false;
        }
    }

    /* I key: poll like Q when 'i' is not bound to oasis_inventory_toggle (menu "reset keys" restores vanilla binds; Q worked because it is polled). */
    {
        static int s_i_hud_key = -1;
        if (s_i_hud_key < 0)
            s_i_hud_key = Key_StringToKeynum("i");
        if (s_i_hud_key >= 0 && s_i_hud_key < MAX_KEYS && key_dest != key_message && key_dest != key_console && key_dest != key_menu &&
            !OQ_KeybindingReferencesCommand(s_i_hud_key, "oasis_inventory_toggle")) {
            if (keydown[s_i_hud_key] && !g_inventory_i_key_was_down) {
                g_inventory_i_key_was_down = true;
                if (g_quest_popup_open) {
                    g_quest_popup_open = false;
                    OQ_OnQuestPopupClosed();
                }
                OQ_InventoryToggle_f();
            }
            if (!keydown[s_i_hud_key])
                g_inventory_i_key_was_down = false;
        } else if (s_i_hud_key >= 0 && s_i_hud_key < MAX_KEYS && !keydown[s_i_hud_key])
            g_inventory_i_key_was_down = false;
    }

    /* C = use health, F = use armor (like ODOOM): poll in draw path so they work regardless of key bindings. */
    if (key_dest != key_message && key_dest != key_console && key_dest != key_menu && g_star_initialized) {
        static int s_c_key = -1, s_f_key = -1;
        if (s_c_key < 0) s_c_key = Key_StringToKeynum("c");
        if (s_f_key < 0) s_f_key = Key_StringToKeynum("f");
        if (s_c_key >= 0 && s_c_key < MAX_KEYS && keydown[s_c_key] && !g_c_key_was_down) {
            g_c_key_was_down = true;
            OQ_UseHealth_f();
        }
        if (!(s_c_key >= 0 && s_c_key < MAX_KEYS && keydown[s_c_key]))
            g_c_key_was_down = false;
        if (s_f_key >= 0 && s_f_key < MAX_KEYS && keydown[s_f_key] && !g_f_key_was_down) {
            g_f_key_was_down = true;
            OQ_UseArmor_f();
        }
        if (!(s_f_key >= 0 && s_f_key < MAX_KEYS && keydown[s_f_key]))
            g_f_key_was_down = false;
    }

    /* X = toggle XP HUD, B = Beamed In line (same as ODOOM raw-key path; B does not toggle while quest popup open). */
    if (key_dest != key_message && key_dest != key_console && key_dest != key_menu && g_star_initialized) {
        static int s_hud_x_key = -1, s_hud_b_key = -1;
        static qboolean s_hud_x_was_down = false, s_hud_b_was_down = false;
        if (s_hud_x_key < 0) s_hud_x_key = Key_StringToKeynum("x");
        if (s_hud_b_key < 0) s_hud_b_key = Key_StringToKeynum("b");
        if (s_hud_x_key >= 0 && s_hud_x_key < MAX_KEYS && keydown[s_hud_x_key] && !s_hud_x_was_down) {
            int on = (oquake_hud_show_xp.string && atoi(oquake_hud_show_xp.string));
            Cvar_Set("oquake_hud_show_xp", on ? "0" : "1");
            s_hud_x_was_down = true;
        }
        if (!(s_hud_x_key >= 0 && s_hud_x_key < MAX_KEYS && keydown[s_hud_x_key]))
            s_hud_x_was_down = false;
        if (s_hud_b_key >= 0 && s_hud_b_key < MAX_KEYS && keydown[s_hud_b_key] && !s_hud_b_was_down && !g_quest_popup_open) {
            int on = (oquake_hud_show_beamed.string && atoi(oquake_hud_show_beamed.string));
            Cvar_Set("oquake_hud_show_beamed", on ? "0" : "1");
            s_hud_b_was_down = true;
        }
        if (!(s_hud_b_key >= 0 && s_hud_b_key < MAX_KEYS && keydown[s_hud_b_key]))
            s_hud_b_was_down = false;
    }

    /* When quest popup is closed: O = cycle tracker (obj 1, 2, 3, ..., All, Hide, then repeat). Same behaviour as ODOOM. */
    if (!g_quest_popup_open && key_dest != key_message && key_dest != key_console && key_dest != key_menu && g_quest_tracker_id[0] && g_star_initialized) {
        static int s_o_key = -1;
        static qboolean g_quest_o_key_was_down = false;
        if (s_o_key < 0) s_o_key = Key_StringToKeynum("o");
        if (s_o_key >= 0 && s_o_key < MAX_KEYS) {
            if (keydown[s_o_key] && !g_quest_o_key_was_down) {
                char tr_buf[1024];
                int nr = ogengine_get_quest_tracker_objectives_string(g_quest_tracker_id, tr_buf, sizeof(tr_buf));
                if (nr > 0 && nr < (int)sizeof(tr_buf)) tr_buf[nr] = '\0';
                else tr_buf[0] = '\0';
                int n_obj = 0;
                if (tr_buf[0]) {
                    const char* p = tr_buf;
                    while (*p) { if (*p == '\n') n_obj++; p++; }
                    if (nr > 0 && p > tr_buf && tr_buf[nr - 1] != '\n') n_obj++;
                }
                /* Fallback: if tracker API returned no lines, count objectives from get_quest_objectives_string so cycle has correct steps */
                if (n_obj == 0) {
                    static char obj_buf[1024];
                    int no = ogengine_get_quest_objectives_string(g_quest_tracker_id, obj_buf, sizeof(obj_buf));
                    if (no > 0 && no < (int)sizeof(obj_buf)) obj_buf[no] = '\0';
                    else obj_buf[0] = '\0';
                    if (obj_buf[0]) {
                        const char* obj_line = obj_buf;
                        while (obj_line[0]) {
                            const char* eol = strchr(obj_line, '\n');
                            size_t line_len = eol ? (size_t)(eol - obj_line) : strlen(obj_line);
                            if (line_len >= (size_t)3 && (obj_line[0] == 'Q' || obj_line[0] == 'O') && obj_line[1] == '\t')
                                n_obj++;
                            obj_line = eol ? eol + 1 : obj_line + line_len;
                        }
                    }
                }
                /* Use cached count when API returned empty so cycle stays 1,2,3,All,Hide instead of reverting to on/off */
                if (n_obj == 0 && strcmp(g_quest_tracker_id, g_quest_tracker_last_n_obj_id) == 0 && g_quest_tracker_last_n_obj > 0)
                    n_obj = g_quest_tracker_last_n_obj;
                /* choices: 0..n_obj-1 = single, n_obj = All, n_obj+1 = Hide. Always cycle 1,2,3,...,All,Hide,1,... */
                int choices = n_obj + 2;
                if (choices < 2) choices = 2;
                g_quest_tracker_objective_index = (g_quest_tracker_objective_index + 1) % choices;
                g_quest_tracker_show = (g_quest_tracker_objective_index == n_obj + 1) ? 0 : 1;
                g_quest_o_key_was_down = true;
            }
            if (!keydown[s_o_key]) g_quest_o_key_was_down = false;
        }
    }

    /* Placeholder: movement blocking is vkQuake cl_input.c (OQuake patch); do not strip keybindings here (Linux first-load dead WASD). */
    OQ_UpdatePopupInputCapture();

    if (g_inventory_open)
        OQ_PollInventoryHotkeys();

    static qboolean rescue_cup_open = false;
    static int adventure_period = 0;
    if (!g_quest_popup_open || !g_star_beamed_in) rescue_cup_open = false;
    if (!g_inventory_open && !g_quest_popup_open)
        return;

    if (g_inventory_open) {
    /* Refresh list from client every frame while overlay is open (merge is in-memory, so pickups show immediately). */
    OQ_RefreshOverlayFromClient();

#ifdef _WIN32
    panel_w = q_min(glwidth - 24, 720);
    panel_h = q_min(glheight - 24, 380);
    if (panel_w < 500) panel_w = 500;
    if (panel_h < 180) panel_h = 180;
#else
    panel_w = q_min(glwidth - 24, 1440);
    panel_h = q_min(glheight - 24, 760);
    if (panel_w < 1000) panel_w = 1000;
    if (panel_h < 360) panel_h = 360;
#endif
    panel_x = (glwidth - panel_w) / 2;
    panel_y = (glheight - panel_h) / 2;
    if (panel_x < 0) panel_x = 0;
    if (panel_y < 0) panel_y = 0;

    Draw_Fill(cbx, panel_x, panel_y, panel_w, panel_h, 0, 0.70f);
    {
        const char* header = "OASIS INVENTORY ";
        int header_len = strlen(header);
        int header_x = panel_x + (panel_w - OQ_TEXT_W_CHARS(header_len)) / 2;
        if (header_x < panel_x + 6) header_x = panel_x + 6;
        OQ_DrawStr(cbx, header_x, panel_y + OQ_PY(6), header);
    }
    tab_y = panel_y + OQ_PY(34);
    tab_slot_w = (panel_w - 24) / OQ_TAB_COUNT;
    for (tab = 0; tab < OQ_TAB_COUNT; tab++) {
        int slot_x = panel_x + 12 + tab * tab_slot_w;
        const char* tab_name = OQ_TabShortName(tab);
        int tab_name_w = OQ_TEXT_W_CHARS((int)strlen(tab_name));
        int tab_name_x = slot_x + (tab_slot_w - tab_name_w) / 2;
        if (tab == g_inventory_active_tab)
            Draw_Fill(cbx, slot_x + 1, tab_y - 1, tab_slot_w - 2, OQ_PY(10), 224, 0.60f);
        OQ_DrawStr(cbx, tab_name_x, tab_y, tab_name);
    }
    OQ_DrawStr(cbx, panel_x + 6, panel_y + panel_h - OQ_PY(16), "Arrows=Select  E=Use  C=Health  F=Armor  Z/X=Send  I=Toggle  O/P=Tabs");

    draw_y = panel_y + OQ_PY(54);
    grouped_count = OQ_BuildGroupedRows(
        rep_indices, grouped_labels, grouped_modes, grouped_values, grouped_pending, OQ_MAX_INVENTORY_ITEMS);
    OQ_ClampSelection(grouped_count);
    visible_end = q_min(grouped_count, g_inventory_scroll_row + OQ_MAX_OVERLAY_ROWS);
    for (row = g_inventory_scroll_row; row < visible_end; row++) {
        if (row == g_inventory_selected_row)
            Draw_Fill(cbx, panel_x + 5, draw_y - 1, panel_w - 10, OQ_PY(10), 224, 0.50f);
        if (grouped_modes[row] == OQ_GROUP_MODE_SUM)
            q_snprintf(line, sizeof(line), "%s +%d", grouped_labels[row], grouped_values[row]);
        else
            q_snprintf(line, sizeof(line), "%s x%d", grouped_labels[row], grouped_values[row]);
        if (grouped_pending[row] && strlen(line) < sizeof(line) - 8)
            q_strlcat(line, " [LOCAL]", sizeof(line));
        OQ_DrawStr(cbx, panel_x + 8, draw_y, line);
        draw_y += OQ_PY(8);
    }

    /* Draw status message in bottom right corner */
    if (g_inventory_status[0] && strcmp(g_inventory_status, "STAR inventory unavailable.") != 0) {
        int status_len = (int)strlen(g_inventory_status);
        int status_x = panel_x + panel_w - OQ_TEXT_W_CHARS(status_len) - 6;
        int status_y = panel_y + panel_h - OQ_PY(16);
        OQ_DrawStr(cbx, status_x, status_y, g_inventory_status);
    }
    
    if (grouped_count == 0)
        OQ_DrawStr(cbx, panel_x + 6, draw_y, "No items");

    if (g_inventory_send_popup != OQ_SEND_POPUP_NONE) {
        int popup_w = q_min(panel_w - OQ_PY(80), OQ_PY(420));
        int popup_h = OQ_PY(140);
        int popup_x = panel_x + (panel_w - popup_w) / 2;
        int popup_y = panel_y + (panel_h - popup_h) / 2;
        const char* title = g_inventory_send_popup == OQ_SEND_POPUP_CLAN ? "SEND TO CLAN" : "SEND TO AVATAR";
        const char* label = g_inventory_send_popup == OQ_SEND_POPUP_CLAN ? "Clan" : "Username";
        int mode = OQ_GROUP_MODE_COUNT;
        int available = 1;
        char send_item_label[OQ_GROUP_LABEL_MAX];

        Draw_Fill(cbx, popup_x, popup_y, popup_w, popup_h, 0, 0.9f);
        OQ_DrawStr(cbx, popup_x + OQ_PY(8), popup_y + OQ_PY(8), title);
        /* Show which item we are sending above the name box */
        send_item_label[0] = '\0';
        if (OQ_GetSelectedItem()) {
            OQ_GetGroupedDisplayInfo(OQ_GetSelectedItem(), send_item_label, sizeof(send_item_label), &mode, &available);
            if (mode != OQ_GROUP_MODE_COUNT && available > 1)
                q_snprintf(line, sizeof(line), "Sending: %s x%d", send_item_label, g_inventory_send_quantity);
            else
                q_snprintf(line, sizeof(line), "Sending: %s", send_item_label);
            OQ_DrawStr(cbx, popup_x + OQ_PY(8), popup_y + OQ_PY(18), line);
        }
        q_snprintf(line, sizeof(line), "%s: %s%s", label, g_inventory_send_target, ((int)(realtime * 2) & 1) ? "_" : "");
        OQ_DrawStr(cbx, popup_x + OQ_PY(8), popup_y + OQ_PY(30), line);
        OQ_GetSelectedGroupInfo(NULL, &mode, &available, NULL, 0);
        if (mode != OQ_GROUP_MODE_COUNT)
            available = 1;
        if (available < 1)
            available = 1;
        if (g_inventory_send_quantity < 1)
            g_inventory_send_quantity = 1;
        if (g_inventory_send_quantity > available)
            g_inventory_send_quantity = available;
        q_snprintf(line, sizeof(line), "Quantity: %d / %d (Up/Down)", g_inventory_send_quantity, available);
        OQ_DrawStr(cbx, popup_x + OQ_PY(8), popup_y + OQ_PY(42), line);
        OQ_DrawStr(cbx, popup_x + OQ_PY(8), popup_y + OQ_PY(54), "Left=Send  Right=Cancel");

        if (g_inventory_send_button == 0)
            Draw_Fill(cbx, popup_x + OQ_PY(8), popup_y + OQ_PY(78), OQ_PY(64), OQ_PY(10), 224, 0.65f);
        OQ_DrawStr(cbx, popup_x + OQ_PY(16), popup_y + OQ_PY(79), "SEND");

        if (g_inventory_send_button == 1)
            Draw_Fill(cbx, popup_x + OQ_PY(84), popup_y + OQ_PY(78), OQ_PY(72), OQ_PY(10), 224, 0.65f);
        OQ_DrawStr(cbx, popup_x + OQ_PY(92), popup_y + OQ_PY(79), "CANCEL");
    }
    } /* end if (g_inventory_open) */

    if (g_quest_popup_open && g_star_beamed_in) {
        qboolean input = key_dest != key_console && key_dest != key_message && key_dest != key_menu;
        qboolean toggle = input && OQ_KeyPressed('p');
        if (toggle) rescue_cup_open = !rescue_cup_open;
        if (rescue_cup_open) {
            char cup[96] = {0};
            int action = (toggle || (input && OQ_KeyPressed('c'))) ? 1 :
                input && OQ_KeyPressed('b') ? 4 : input && OQ_KeyPressed('s') ? 5 :
                input && OQ_KeyPressed('m') ? 8 : input && OQ_KeyPressed('o') ? 9 :
                input && OQ_KeyPressed('t') ? 11 : input && OQ_KeyPressed('a') ? 14 :
                input && OQ_KeyPressed('d') ? 15 : input && OQ_KeyPressed('k') ? 2 : input && OQ_KeyPressed('n') ? 3 : 0;
            if (action == 1) adventure_period = 0;
            if (!action && input && OQ_KeyPressed(K_UPARROW)) action = 16;
            if (!action && input) {
                int right = OQ_KeyPressed(K_RIGHTARROW);
                int left = OQ_KeyPressed(K_LEFTARROW);
                if (right || left) {
                    adventure_period = right ? adventure_period % 5 + 1 : (adventure_period <= 1 ? 5 : adventure_period - 1);
                    action = 16 + adventure_period;
                }
            }
            int width = q_min(glwidth - 12, OQ_TEXT_W_CHARS(46));
            int x = (glwidth - width) / 2, y = (glheight - OQ_PY(128)) / 2;
            ogengine_rescue_cup_hud(action, cup, sizeof(cup));
            Draw_Fill(cbx, x, y, width, OQ_PY(128), 0, 0.90f);
            OQ_DrawStrCol(cbx, x+8, y+OQ_PY(12), "PHASE SHIFT DEVICE | star phone", 255, 212, 80);
            OQ_DrawStr(cbx, x+8, y+OQ_PY(34), cup[0] ? cup : "HUD hidden");
            OQ_DrawStr(cbx, x+8, y+OQ_PY(110), "Up: Phone   Left/Right: Adventures");
            OQ_DrawStr(cbx, x+8, y+OQ_PY(54), "Clan entry: star cup clan <name>");
            OQ_DrawStr(cbx, x+8, y+OQ_PY(68), "You: S Shared  M Cycle monsters  O PvP");
            OQ_DrawStr(cbx, x+8, y+OQ_PY(82), "Clan: T Shared  A Cycle monsters  D PvP");
            OQ_DrawStrCol(cbx, x+8, y+OQ_PY(96), "C Cup  B League  K Solo  N Hide  P Back", 255, 212, 80);
            return;
        }
        if (toggle) return;
    }
    /* Quest popup (Q key): filter (B/N/M), list nav, Enter = focus details (ODOOM), K = Start quest / Set tracker (ODOOM). */
    if (g_quest_popup_open) {
        if (g_quest_popup_suppress_enter_frames > 0)
            g_quest_popup_suppress_enter_frames--;

        static char quest_buf[65536];
        static char q_id[OQ_QUEST_MAX][64];
        static char q_name[OQ_QUEST_MAX][128];
        static char q_desc[OQ_QUEST_MAX][256];
        static char q_status[OQ_QUEST_MAX][24];
        static char q_pct[OQ_QUEST_MAX][8];
        static char q_prereq_ids[OQ_QUEST_MAX][OQ_LINKS_MAX][64];
        static int q_prereq_count[OQ_QUEST_MAX];
        static char q_obj_id[OQ_QUEST_MAX][OQ_OBJ_MAX][64];
        static char q_obj_desc[OQ_QUEST_MAX][OQ_OBJ_MAX][128];
        static int q_obj_done[OQ_QUEST_MAX][OQ_OBJ_MAX] __attribute__((unused));
        static int q_obj_count[OQ_QUEST_MAX];
        static int q_count;
        static int q_filtered_indices[OQ_QUEST_MAX];
        static int q_filtered_count;

        /* Left list: top-level quests only (no sub-quests). Same format so parsing unchanged. */
        int n = ogengine_get_top_level_quests_string(quest_buf, sizeof(quest_buf));
        if (n < 0) n = 0;
        if (n >= (int)sizeof(quest_buf)) n = (int)sizeof(quest_buf) - 1;
        quest_buf[n] = '\0';

        q_count = 0;
        if (n > 0 && quest_buf[0] && (n < 9 || memcmp(quest_buf, "Loading...", 9) != 0) && (n < 6 || memcmp(quest_buf, "Error:", 6) != 0)) {
            /* Parse line by line: every line starting with Q\t is a quest (id, name, desc, status, pct) */
            const char* p = quest_buf;
            const char* end = quest_buf + n;
            /* Skip UTF-8 BOM and leading newlines */
            if (p + 3 <= end && (unsigned char)p[0] == 0xEF && (unsigned char)p[1] == 0xBB && (unsigned char)p[2] == 0xBF)
                p += 3;
            while (p < end && (*p == '\n' || *p == '\r')) p++;
            while (p < end) {
                const char* eol = (const char*)memchr(p, '\n', (size_t)(end - p));
                if (!eol) eol = end;
                /* Line may start with "Q\t", "---Q\t", "O\t", "P\t", "S\t", or "---" */
                const char* lstart = p;
                if (eol - p >= 5 && p[0] == '-' && p[1] == '-' && p[2] == '-') {
                    lstart = p + 3;
                    while (lstart < eol && (*lstart == ' ' || *lstart == '\t')) lstart++;
                }
                if (eol - lstart >= 2 && lstart[0] == 'Q' && lstart[1] == '\t' && q_count < OQ_QUEST_MAX) {
                    const char* f = lstart + 2;
                    const char* fe = eol;
                    const char* t;
                    q_prereq_count[q_count] = 0;
                    q_obj_count[q_count] = 0;
                    t = (const char*)memchr(f, '\t', (size_t)(fe - f));
                    if (t && t - f < 63) {
                        int id_len = (int)(t - f);
                        memcpy(q_id[q_count], f, (size_t)id_len);
                        q_id[q_count][id_len] = '\0';
                        f = t + 1;
                    } else { q_id[q_count][0] = '\0'; f = fe; }
                    t = f < fe ? (const char*)memchr(f, '\t', (size_t)(fe - f)) : NULL;
                    if (t && t - f < 127) {
                        int name_len = (int)(t - f);
                        memcpy(q_name[q_count], f, (size_t)name_len);
                        q_name[q_count][name_len] = '\0';
                        f = t + 1;
                    } else { q_name[q_count][0] = '\0'; if (f < fe) f = fe; }
                    t = f < fe ? (const char*)memchr(f, '\t', (size_t)(fe - f)) : NULL;
                    if (t && t - f < 255) {
                        int desc_len = (int)(t - f);
                        if (desc_len > 255) desc_len = 255;
                        memcpy(q_desc[q_count], f, (size_t)desc_len);
                        q_desc[q_count][desc_len] = '\0';
                        f = t + 1;
                    } else { q_desc[q_count][0] = '\0'; if (f < fe && t) f = t + 1; else f = fe; }
                    t = f < fe ? (const char*)memchr(f, '\t', (size_t)(fe - f)) : NULL;
                    if (t && t - f < 23) {
                        int st_len = (int)(t - f);
                        memcpy(q_status[q_count], f, (size_t)st_len);
                        q_status[q_count][st_len] = '\0';
                        { int j, k; for (j = 0, k = 0; q_status[q_count][j]; j++) { if (q_status[q_count][j] == '\r') break; if (q_status[q_count][j] != ' ') q_status[q_count][k++] = q_status[q_count][j]; } q_status[q_count][k] = '\0'; }
                        f = t + 1;
                    } else { q_status[q_count][0] = '\0'; if (f < fe) f = fe; }
                    if (fe - f < 7)
                        memcpy(q_pct[q_count], f, (size_t)(fe - f)), q_pct[q_count][(int)(fe - f)] = '\0';
                    else
                        q_pct[q_count][0] = '\0';
                    q_count++;
                } else if (eol - lstart >= 2 && lstart[0] == 'O' && lstart[1] == '\t' && q_count > 0) {
                    int ci = q_count - 1;
                    if (q_obj_count[ci] < OQ_OBJ_MAX) {
                        const char* f = lstart + 2;
                        const char* fe = eol;
                        const char* t = (const char*)memchr(f, '\t', (size_t)(fe - f));
                        if (t && t - f < 63) {
                            int len = (int)(t - f);
                            memcpy(q_obj_id[ci][q_obj_count[ci]], f, (size_t)len);
                            q_obj_id[ci][q_obj_count[ci]][len] = '\0';
                            f = t + 1;
                        } else { q_obj_id[ci][q_obj_count[ci]][0] = '\0'; f = fe; }
                        t = f < fe ? (const char*)memchr(f, '\t', (size_t)(fe - f)) : NULL;
                        if (t && t - f < 127) {
                            int len = (int)(t - f);
                            memcpy(q_obj_desc[ci][q_obj_count[ci]], f, (size_t)len);
                            q_obj_desc[ci][q_obj_count[ci]][len] = '\0';
                            f = t + 1;
                        } else { q_obj_desc[ci][q_obj_count[ci]][0] = '\0'; if (f < fe) f = fe; }
                        q_obj_done[ci][q_obj_count[ci]] = (f < fe && *f == '1') ? 1 : 0;
                        q_obj_count[ci]++;
                    }
                } else if (eol - lstart >= 2 && lstart[0] == 'P' && lstart[1] == '\t' && q_count > 0) {
                    int ci = q_count - 1;
                    const char* f = lstart + 2;
                    const char* fe = eol;
                    while (f < fe && q_prereq_count[ci] < OQ_LINKS_MAX) {
                        const char* t = (const char*)memchr(f, '\t', (size_t)(fe - f));
                        if (!t) t = fe;
                        if (t - f >= 63) { f = t + (t < fe ? 1 : 0); continue; }
                        memcpy(q_prereq_ids[ci][q_prereq_count[ci]], f, (size_t)(t - f));
                        q_prereq_ids[ci][q_prereq_count[ci]][(int)(t - f)] = '\0';
                        q_prereq_count[ci]++;
                        f = t + (t < fe ? 1 : 0);
                    }
                }
                p = eol + (eol < end && *eol == '\n' ? 1 : 0);
            }
        }

        /* Build filtered list (accept status "0"/"1"/"2" or "NotStarted"/"InProgress"/"Completed") */
        q_filtered_count = 0;
        for (int i = 0; i < q_count && q_filtered_count < OQ_QUEST_MAX; i++) {
            qboolean show = false;
            if (q_status[i][0]) {
                if ((strcmp(q_status[i], "NotStarted") == 0 || strcmp(q_status[i], "0") == 0) && g_quest_filter_not_started) show = true;
                else if ((strcmp(q_status[i], "InProgress") == 0 || strcmp(q_status[i], "1") == 0) && g_quest_filter_in_progress) show = true;
                else if ((strcmp(q_status[i], "Completed") == 0 || strcmp(q_status[i], "2") == 0) && g_quest_filter_completed) show = true;
            }
            if (show)
                q_filtered_indices[q_filtered_count++] = i;
        }
        /* No fallback: when filters hide all quests, list stays empty so toggles actually filter the list. */

        /* ODOOM-style: when the list buffer/filter layout changes, the same filtered row index can point at a different quest after reload/refetch — re-sync highlight to the tracked quest (g_quest_popup_sync_to_tracker). Enter still uses g_quest_selected_index only (no idx_below). */
        {
            unsigned sig = OQ_QuestListLayoutSig(quest_buf, n, q_count, q_filtered_count);
            if (!g_quest_drill_parent_id[0] && s_oq_quest_list_layout_sig_prev != 0u && sig != s_oq_quest_list_layout_sig_prev && g_quest_tracker_id[0] &&
                s_oq_quest_sel_idx_for_sig >= 0 && g_quest_selected_index == s_oq_quest_sel_idx_for_sig && s_oq_quest_sel_id_for_sig[0]) {
                int qi_now = -1;
                if (g_quest_selected_index >= 0 && g_quest_selected_index < q_filtered_count)
                    qi_now = q_filtered_indices[g_quest_selected_index];
                {
                    const char* id_now = (qi_now >= 0 && qi_now < q_count && q_id[qi_now][0]) ? q_id[qi_now] : "";
                    if (id_now[0] && q_strcasecmp(id_now, s_oq_quest_sel_id_for_sig) != 0)
                        g_quest_popup_sync_to_tracker = 1;
                }
            }
            s_oq_quest_list_layout_sig_prev = sig;
        }

        /* When tracker was restored from profile (id set, name empty), fill name from quest list once it loads */
        if (g_quest_tracker_id[0] && !g_quest_tracker_name[0]) {
            int si;
            for (si = 0; si < q_count; si++) {
                if (strcmp(q_id[si], g_quest_tracker_id) == 0) {
                    q_strlcpy(g_quest_tracker_name, q_name[si][0] ? q_name[si] : "", sizeof(g_quest_tracker_name));
                    break;
                }
            }
        }

        /* Drill mode: when g_quest_drill_parent_id is set, left list shows that quest's children (objectives + sub-quests). */
        static char drill_obj_buf[16384];
        static char drill_sub_buf[16384];
        static char drill_q_id[OQ_QUEST_MAX][64];
        static char drill_q_name[OQ_QUEST_MAX][128];
        static char drill_q_desc[OQ_QUEST_MAX][256];
        static char drill_q_status[OQ_QUEST_MAX][24];
        static char drill_q_pct[OQ_QUEST_MAX][8];
        static int drill_q_is_subquest[OQ_QUEST_MAX] __attribute__((unused));
        static int drill_q_count;
        static int drill_q_filtered_indices[OQ_QUEST_MAX];
        static int drill_q_filtered_count;
        drill_q_count = 0;
        drill_q_filtered_count = 0;
        if (g_quest_drill_parent_id[0]) {
            int di;
            int dno = ogengine_get_quest_objectives_string(g_quest_drill_parent_id, drill_obj_buf, sizeof(drill_obj_buf));
            if (dno > 0) drill_obj_buf[dno] = '\0';
            int dns = ogengine_get_quest_sub_quests_string(g_quest_drill_parent_id, drill_sub_buf, sizeof(drill_sub_buf));
            if (dns > 0) drill_sub_buf[dns] = '\0';
            {
                const char* bufs[2] = { drill_obj_buf, drill_sub_buf };
                const int buf_lens[2] = { dno > 0 ? dno : 0, dns > 0 ? dns : 0 };
                const int is_sub[2] = { 0, 1 };
                int bi;
                for (bi = 0; bi < 2 && drill_q_count < OQ_QUEST_MAX; bi++) {
                    const char* p = bufs[bi];
                    const char* end = p + buf_lens[bi];
                    while (p < end && drill_q_count < OQ_QUEST_MAX) {
                        const char* eol = (const char*)memchr(p, '\n', (size_t)(end - p));
                        if (!eol) eol = end;
                        if (eol - p >= 5 && p[0] == '-' && p[1] == '-' && p[2] == '-') { p = eol + (eol < end && *eol == '\n' ? 1 : 0); continue; }
                        const char* lstart = p;
                        if (eol - lstart >= 3 && lstart[0] == 'Q' && lstart[1] == '\t') {
                            const char* f = lstart + 2;
                            const char* fe = eol;
                            const char* t = (const char*)memchr(f, '\t', (size_t)(fe - f));
                            if (t && t - f < 63) {
                                int len = (int)(t - f);
                                memcpy(drill_q_id[drill_q_count], f, (size_t)len);
                                drill_q_id[drill_q_count][len] = '\0';
                                f = t + 1;
                            } else { drill_q_id[drill_q_count][0] = '\0'; f = fe; }
                            t = f < fe ? (const char*)memchr(f, '\t', (size_t)(fe - f)) : NULL;
                            if (t && t - f < 127) {
                                int len = (int)(t - f);
                                memcpy(drill_q_name[drill_q_count], f, (size_t)len);
                                drill_q_name[drill_q_count][len] = '\0';
                                f = t + 1;
                            } else { drill_q_name[drill_q_count][0] = '\0'; if (f < fe) f = fe; }
                            t = f < fe ? (const char*)memchr(f, '\t', (size_t)(fe - f)) : NULL;
                            if (t && t - f < 255) {
                                int len = (int)(t - f);
                                if (len > 255) len = 255;
                                memcpy(drill_q_desc[drill_q_count], f, (size_t)len);
                                drill_q_desc[drill_q_count][len] = '\0';
                                f = t + 1;
                            } else { drill_q_desc[drill_q_count][0] = '\0'; if (f < fe && t) f = t + 1; else f = fe; }
                            t = f < fe ? (const char*)memchr(f, '\t', (size_t)(fe - f)) : NULL;
                            if (t && t - f < 23) {
                                int st_len = (int)(t - f);
                                memcpy(drill_q_status[drill_q_count], f, (size_t)st_len);
                                drill_q_status[drill_q_count][st_len] = '\0';
                                f = t + 1;
                            } else { drill_q_status[drill_q_count][0] = '\0'; if (f < fe) f = fe; }
                            if (fe - f < 7)
                                memcpy(drill_q_pct[drill_q_count], f, (size_t)(fe - f)), drill_q_pct[drill_q_count][(int)(fe - f)] = '\0';
                            else
                                drill_q_pct[drill_q_count][0] = '\0';
                            drill_q_is_subquest[drill_q_count] = is_sub[bi];
                            drill_q_count++;
                        }
                        p = eol + (eol < end && *eol == '\n' ? 1 : 0);
                    }
                }
            }
            for (di = 0; di < drill_q_count && drill_q_filtered_count < OQ_QUEST_MAX; di++) {
                qboolean show = false;
                if (drill_q_status[di][0]) {
                    if ((strcmp(drill_q_status[di], "NotStarted") == 0 || strcmp(drill_q_status[di], "0") == 0) && g_quest_filter_not_started) show = true;
                    else if ((strcmp(drill_q_status[di], "InProgress") == 0 || strcmp(drill_q_status[di], "1") == 0) && g_quest_filter_in_progress) show = true;
                    else if ((strcmp(drill_q_status[di], "Completed") == 0 || strcmp(drill_q_status[di], "2") == 0) && g_quest_filter_completed) show = true;
                }
                if (show)
                    drill_q_filtered_indices[drill_q_filtered_count++] = di;
            }
            /* Tracker restored from profile: fill name from drill list if tracker quest is a sub-quest here */
            if (g_quest_tracker_id[0] && !g_quest_tracker_name[0]) {
                for (di = 0; di < drill_q_count; di++) {
                    if (strcmp(drill_q_id[di], g_quest_tracker_id) == 0) {
                        q_strlcpy(g_quest_tracker_name, drill_q_name[di][0] ? drill_q_name[di] : "", sizeof(g_quest_tracker_name));
                        break;
                    }
                }
            }
        }

        /* Compute left list count and sync selection to tracked quest *before* setting panel_quest_id, so right-panel fetch uses the correct quest. */
        int left_list_count = g_quest_drill_parent_id[0] ? drill_q_filtered_count : q_filtered_count;
        static char panel_quest_id[64];
        static char panel_quest_status[32];
        static char panel_quest_name[128];
        static int s_key_debounce_frames = 0;  /* ignore Up/Down/Mwheel for this many frames after sync/open so key repeat does not move selection */
        panel_quest_id[0] = '\0';
        panel_quest_status[0] = '\0';
        panel_quest_name[0] = '\0';
        if (g_quest_popup_sync_to_tracker && s_key_debounce_frames <= 0)
            s_key_debounce_frames = 3;  /* debounce as soon as popup opened (sync pending) */
        if (s_key_debounce_frames > 0)
            s_key_debounce_frames--;
        /* One-shot list sync to restored tracker. Clear the flag even when there is nothing to sync or the quest is not in the filtered list — otherwise Enter stays blocked forever. */
        if (g_quest_popup_sync_to_tracker && (!g_quest_tracker_id[0] || left_list_count <= 0))
            g_quest_popup_sync_to_tracker = 0;
        else if (g_quest_popup_sync_to_tracker && g_quest_tracker_id[0] && left_list_count > 0) {
            int fi;
            if (g_quest_drill_parent_id[0]) {
                for (fi = 0; fi < drill_q_filtered_count; fi++) {
                    int di = drill_q_filtered_indices[fi];
                    if (di >= 0 && di < drill_q_count && q_strcasecmp(drill_q_id[di], g_quest_tracker_id) == 0) {
                        int mr_sync = OQ_QuestPopupListMaxRowsForQh(OQ_QuestPopupPanelQh());
                        g_quest_selected_index = fi;
                        g_quest_scroll = (fi >= mr_sync) ? fi - mr_sync + 1 : 0;
                        if (g_quest_scroll < 0) g_quest_scroll = 0;
                        q_strlcpy(panel_quest_id, drill_q_id[di], sizeof(panel_quest_id));
                        s_key_debounce_frames = 3;  /* ignore Up/Down for 3 frames to avoid key repeat moving selection */
                        break;
                    }
                }
            } else {
                for (fi = 0; fi < q_filtered_count; fi++) {
                    int qi = q_filtered_indices[fi];
                    if (qi >= 0 && qi < q_count && q_strcasecmp(q_id[qi], g_quest_tracker_id) == 0) {
                        int mr_sync = OQ_QuestPopupListMaxRowsForQh(OQ_QuestPopupPanelQh());
                        g_quest_selected_index = fi;
                        g_quest_scroll = (fi >= mr_sync) ? fi - mr_sync + 1 : 0;
                        if (g_quest_scroll < 0) g_quest_scroll = 0;
                        q_strlcpy(panel_quest_id, q_id[qi], sizeof(panel_quest_id));
                        s_key_debounce_frames = 3;  /* ignore Up/Down for 3 frames to avoid key repeat moving selection */
                        {
                            static char sync_log[128];
                            q_snprintf(sync_log, sizeof(sync_log), "[Quest] Popup sync: fi=%d id=%.36s", fi, g_quest_tracker_id);
                            ogengine_log_to_file(sync_log);
                        }
                        break;
                    }
                }
            }
            g_quest_popup_sync_to_tracker = 0;
        }

        /* Clear "Starting quest..." when list shows the quest as InProgress (cache updated). */
        if (g_quest_start_pending_id[0]) {
            int ii;
            for (ii = 0; ii < q_count; ii++) {
                if (strcmp(q_id[ii], g_quest_start_pending_id) == 0 &&
                    (strcmp(q_status[ii], "InProgress") == 0 || strcmp(q_status[ii], "1") == 0)) {
                    g_quest_status_message[0] = '\0';
                    g_quest_status_frames = 0;
                    g_quest_start_pending_id[0] = '\0';
                    break;
                }
            }
            if (g_quest_start_pending_id[0]) {
                for (ii = 0; ii < drill_q_count; ii++) {
                    if (strcmp(drill_q_id[ii], g_quest_start_pending_id) == 0 &&
                        (strcmp(drill_q_status[ii], "InProgress") == 0 || strcmp(drill_q_status[ii], "1") == 0)) {
                        g_quest_status_message[0] = '\0';
                        g_quest_status_frames = 0;
                        g_quest_start_pending_id[0] = '\0';
                        break;
                    }
                }
            }
        }

        /* If sync did not set panel_quest_id, set from current selection (drill or top-level). */
        if (panel_quest_id[0] == '\0') {
            if (g_quest_drill_parent_id[0]) {
                if (drill_q_filtered_count > 0 && g_quest_selected_index >= 0 && g_quest_selected_index < drill_q_filtered_count)
                    q_strlcpy(panel_quest_id, drill_q_id[drill_q_filtered_indices[g_quest_selected_index]], sizeof(panel_quest_id));
                else
                    q_strlcpy(panel_quest_id, g_quest_drill_parent_id, sizeof(panel_quest_id));
            } else {
                int sel_for_panel = (g_quest_selected_index >= 0 && g_quest_selected_index < q_filtered_count) ? q_filtered_indices[g_quest_selected_index] : -1;
                if (sel_for_panel >= 0 && sel_for_panel < q_count && q_id[sel_for_panel][0])
                    q_strlcpy(panel_quest_id, q_id[sel_for_panel], sizeof(panel_quest_id));
            }
        }
        /* Status + display name for panel quest (main list row or drill child); used for ODOOM-parity Enter/K on objectives. */
        if (panel_quest_id[0]) {
            int pqi;
            for (pqi = 0; pqi < q_count; pqi++) {
                if (strcmp(q_id[pqi], panel_quest_id) == 0) {
                    q_strlcpy(panel_quest_status, q_status[pqi], sizeof(panel_quest_status));
                    q_strlcpy(panel_quest_name, q_name[pqi][0] ? q_name[pqi] : "", sizeof(panel_quest_name));
                    break;
                }
            }
            if (!panel_quest_status[0]) {
                for (pqi = 0; pqi < drill_q_count; pqi++) {
                    if (strcmp(drill_q_id[pqi], panel_quest_id) == 0) {
                        q_strlcpy(panel_quest_status, drill_q_status[pqi], sizeof(panel_quest_status));
                        q_strlcpy(panel_quest_name, drill_q_name[pqi][0] ? drill_q_name[pqi] : "", sizeof(panel_quest_name));
                        break;
                    }
                }
            }
        }

        /* Right panel: prereqs and objectives+sub-quests from API for selected quest. Objectives and sub-quests merged into one list; sub-quests get "(SubQuest)" suffix. */
        static char prereq_buf[16384];
        static char objectives_buf[16384];
        static char subquest_buf[16384];
        static char pr_id[OQ_LINKS_MAX][64];
        static char pr_name[OQ_LINKS_MAX][128];
        static char pr_desc[OQ_LINKS_MAX][256];
        static int pr_count;
        static char obj_id[OQ_LINKS_MAX][64];
        static char obj_name[OQ_LINKS_MAX][128];
        static char obj_desc[OQ_LINKS_MAX][256];
        static int obj_count;
        static char sq_id[OQ_LINKS_MAX][64];
        static char sq_name[OQ_LINKS_MAX][128];
        static char sq_desc[OQ_LINKS_MAX][256];
        static int sq_count;
        static int s_quest_objectives_cache_version = -1;
        pr_count = 0;
        obj_count = 0;
        sq_count = 0;
        if (panel_quest_id[0]) {
            int nr = ogengine_get_quest_prereqs_string(panel_quest_id, prereq_buf, sizeof(prereq_buf));
            if (nr > 0) prereq_buf[nr] = '\0';
            int no = ogengine_get_quest_objectives_string(panel_quest_id, objectives_buf, sizeof(objectives_buf));
            if (no > 0) objectives_buf[no] = '\0';
            /* When objectives cache version changes (on-demand fetch merged), re-fetch so the list refreshes immediately. */
            {
                int obj_ver = ogengine_get_quest_objectives_cache_version();
                if (obj_ver != s_quest_objectives_cache_version) {
                    s_quest_objectives_cache_version = obj_ver;
                    no = ogengine_get_quest_objectives_string(panel_quest_id, objectives_buf, sizeof(objectives_buf));
                    if (no > 0) objectives_buf[no] = '\0';
                }
            }
            int ns = ogengine_get_quest_sub_quests_string(panel_quest_id, subquest_buf, sizeof(subquest_buf));
            if (ns > 0) subquest_buf[ns] = '\0';
            /* Parse prereq_buf: lines "Q\tid\tname\tdesc\tstatus\tpct" */
            {
                const char* p = prereq_buf;
                const char* end = p + (nr > 0 ? nr : 0);
                while (p < end && pr_count < OQ_LINKS_MAX) {
                    const char* eol = (const char*)memchr(p, '\n', (size_t)(end - p));
                    if (!eol) eol = end;
                    if (eol - p >= 2 && p[0] == 'Q' && p[1] == '\t') {
                        const char* f = p + 2;
                        const char* fe = eol;
                        const char* t = (const char*)memchr(f, '\t', (size_t)(fe - f));
                        if (t && t - f < 63) {
                            int len = (int)(t - f);
                            memcpy(pr_id[pr_count], f, (size_t)len);
                            pr_id[pr_count][len] = '\0';
                            f = t + 1;
                        }
                        t = f < fe ? (const char*)memchr(f, '\t', (size_t)(fe - f)) : NULL;
                        if (t && t - f < 127) {
                            int len = (int)(t - f);
                            memcpy(pr_name[pr_count], f, (size_t)len);
                            pr_name[pr_count][len] = '\0';
                            f = t + 1;
                        }
                        t = f < fe ? (const char*)memchr(f, '\t', (size_t)(fe - f)) : NULL;
                        if (t && t - f < 255) {
                            int len = (int)(t - f);
                            if (len > 255) len = 255;
                            memcpy(pr_desc[pr_count], f, (size_t)len);
                            pr_desc[pr_count][len] = '\0';
                        } else
                            pr_desc[pr_count][0] = '\0';
                        pr_count++;
                    }
                    p = eol + (eol < end && *eol == '\n' ? 1 : 0);
                }
            }
            /* Parse objectives_buf into obj_* (objectives list only). */
            {
                const char* p = objectives_buf;
                const char* end = p + (no > 0 ? no : 0);
                while (p < end && obj_count < OQ_LINKS_MAX) {
                    const char* eol = (const char*)memchr(p, '\n', (size_t)(end - p));
                    if (!eol) eol = end;
                    if (eol - p >= 5 && p[0] == '-' && p[1] == '-' && p[2] == '-') { p = eol + (eol < end && *eol == '\n' ? 1 : 0); continue; }
                    if (eol - p >= 3 && p[0] == 'Q' && p[1] == '\t') {
                        const char* f = p + 2;
                        const char* fe = eol;
                        const char* t = (const char*)memchr(f, '\t', (size_t)(fe - f));
                        if (t && t - f < 63) {
                            int len = (int)(t - f);
                            memcpy(obj_id[obj_count], f, (size_t)len);
                            obj_id[obj_count][len] = '\0';
                            f = t + 1;
                        }
                        t = f < fe ? (const char*)memchr(f, '\t', (size_t)(fe - f)) : NULL;
                        if (t && t - f < 127) {
                            int len = (int)(t - f);
                            memcpy(obj_name[obj_count], f, (size_t)len);
                            obj_name[obj_count][len] = '\0';
                            f = t + 1;
                        }
                        t = f < fe ? (const char*)memchr(f, '\t', (size_t)(fe - f)) : NULL;
                        if (t && t - f < 255) {
                            int len = (int)(t - f);
                            if (len > 255) len = 255;
                            memcpy(obj_desc[obj_count], f, (size_t)len);
                            obj_desc[obj_count][len] = '\0';
                        } else
                            obj_desc[obj_count][0] = '\0';
                        obj_count++;
                    }
                    p = eol + (eol < end && *eol == '\n' ? 1 : 0);
                }
            }
            /* Parse subquest_buf into sq_* (sub-quests list only). */
            {
                const char* p = subquest_buf;
                const char* end = p + (ns > 0 ? ns : 0);
                while (p < end && sq_count < OQ_LINKS_MAX) {
                    const char* eol = (const char*)memchr(p, '\n', (size_t)(end - p));
                    if (!eol) eol = end;
                    if (eol - p >= 5 && p[0] == '-' && p[1] == '-' && p[2] == '-') { p = eol + (eol < end && *eol == '\n' ? 1 : 0); continue; }
                    if (eol - p >= 3 && p[0] == 'Q' && p[1] == '\t') {
                        const char* f = p + 2;
                        const char* fe = eol;
                        const char* t = (const char*)memchr(f, '\t', (size_t)(fe - f));
                        if (t && t - f < 63) {
                            int len = (int)(t - f);
                            memcpy(sq_id[sq_count], f, (size_t)len);
                            sq_id[sq_count][len] = '\0';
                            f = t + 1;
                        }
                        t = f < fe ? (const char*)memchr(f, '\t', (size_t)(fe - f)) : NULL;
                        if (t && t - f < 127) {
                            int len = (int)(t - f);
                            memcpy(sq_name[sq_count], f, (size_t)len);
                            sq_name[sq_count][len] = '\0';
                            f = t + 1;
                        }
                        t = f < fe ? (const char*)memchr(f, '\t', (size_t)(fe - f)) : NULL;
                        if (t && t - f < 255) {
                            int len = (int)(t - f);
                            if (len > 255) len = 255;
                            memcpy(sq_desc[sq_count], f, (size_t)len);
                            sq_desc[sq_count][len] = '\0';
                        } else
                            sq_desc[sq_count][0] = '\0';
                        sq_count++;
                    }
                    p = eol + (eol < end && *eol == '\n' ? 1 : 0);
                }
            }
        }

        /* Debug: log what we received and parsed (once per popup open, when we have data) */
        {
            static int s_last_log_n = -1;
            static int s_last_log_count = -1;
            if (n != s_last_log_n || q_count != s_last_log_count) {
                s_last_log_n = n;
                s_last_log_count = q_count;
                OQ_StarDebugLog("Quest popup: bytes_from_api=%d q_parsed=%d q_filtered=%d", n, q_count, q_filtered_count);
                if (q_count > 0) {
                    int log_max = q_count > 24 ? 24 : q_count;
                    int ii;
                    for (ii = 0; ii < log_max; ii++)
                        OQ_StarDebugLog("  [%d] id=%s name=%.60s status=%s", ii, q_id[ii], q_name[ii][0] ? q_name[ii] : "(null)", q_status[ii][0] ? q_status[ii] : "(null)");
                } else if (n > 20) {
                    char prev[420];
                    int pi = 0;
                    int ni = 0;
                    prev[0] = '\0';
                    for (ni = 0; ni < n && pi < 400; ni++) {
                        char c = quest_buf[ni];
                        if (c == '\n') { if (pi + 2 < (int)sizeof(prev)) { prev[pi++] = '\\'; prev[pi++] = 'n'; } }
                        else if (c == '\r') { if (pi + 2 < (int)sizeof(prev)) { prev[pi++] = '\\'; prev[pi++] = 'r'; } }
                        else if (c == '\t') { if (pi + 1 < (int)sizeof(prev)) prev[pi++] = '|'; }
                        else if (c >= 32 && c < 127) { if (pi + 1 < (int)sizeof(prev)) prev[pi++] = c; }
                        else { if (pi + 4 < (int)sizeof(prev)) pi += q_snprintf(prev + pi, (int)sizeof(prev) - pi, "\\x%02x", (unsigned char)c); }
                    }
                    prev[pi] = '\0';
                    OQ_StarDebugLog("Quest buffer preview (q_count=0): %s", prev);
                }
            }
        }

        int sel_quest_idx = (!g_quest_drill_parent_id[0] && g_quest_selected_index >= 0 && g_quest_selected_index < q_filtered_count) ? q_filtered_indices[g_quest_selected_index] : -1;
        int n_prereq = 0; /* Hide prereq panel per UX parity request. */
        int n_objectives = obj_count;
        int n_subquest_list = sq_count;
        if (g_quest_focus == OQ_QUEST_FOCUS_PREREQ)
            g_quest_focus = (n_objectives > 0) ? OQ_QUEST_FOCUS_OBJECTIVES : OQ_QUEST_FOCUS_MAIN;

        /* When right panel shows the tracked quest, sync objective selection to tracked objective once (so popup "remembers" the right objective). */
        if (g_quest_popup_sync_objective_once && g_quest_tracker_id[0] && panel_quest_id[0] && strcmp(panel_quest_id, g_quest_tracker_id) == 0 &&
            g_quest_tracker_active_objective_id[0] && n_objectives > 0) {
            int oi;
            for (oi = 0; oi < obj_count && oi < n_objectives; oi++) {
                if (strcmp(obj_id[oi], g_quest_tracker_active_objective_id) == 0) {
                    g_quest_objectives_selected = oi;
                    break;
                }
            }
            g_quest_popup_sync_objective_once = 0;
        } else if (g_quest_popup_sync_objective_once) {
            /* No active objective on profile, wrong panel, or no objectives — do not block Enter on objectives row forever. */
            if (!g_quest_tracker_id[0] || !g_quest_tracker_active_objective_id[0] || n_objectives <= 0 ||
                !panel_quest_id[0] || strcmp(panel_quest_id, g_quest_tracker_id) != 0)
                g_quest_popup_sync_objective_once = 0;
        }

        /* Key handling: Tab switches between main list and right-side lists (only if at least one has content); Up/Down/Enter act on focused panel. Tab is blocked from engine while popup is open. */
        {
            static int s_tab_key = -2;
            static int s_k_quest_action = -2;
            const int q_enter_main = K_ENTER;
            const int q_enter_kp = K_KP_ENTER;
            if (s_tab_key == -2) s_tab_key = Key_StringToKeynum("tab");
            if (s_tab_key < 0) s_tab_key = 9;  /* K_TAB fallback if key lookup fails */
            if (s_k_quest_action == -2) {
                s_k_quest_action = Key_StringToKeynum("k");
                if (s_k_quest_action < 0)
                    s_k_quest_action = 'k';
            }
            if (g_quest_drill_parent_id[0] && OQ_KeyPressed(K_ESCAPE)) {
                g_quest_drill_parent_id[0] = '\0';
                g_quest_selected_index = 0;
                g_quest_scroll = 0;
            }
            if (OQ_KeyPressed(s_tab_key) && (n_prereq > 0 || n_objectives > 0 || n_subquest_list > 0)) {
                for (;;) {
                    g_quest_focus++;
                    if (g_quest_focus > OQ_QUEST_FOCUS_SUBQUEST) g_quest_focus = OQ_QUEST_FOCUS_MAIN;
                    if (g_quest_focus == OQ_QUEST_FOCUS_MAIN) break;
                    if (g_quest_focus == OQ_QUEST_FOCUS_PREREQ && n_prereq > 0) break;
                    if (g_quest_focus == OQ_QUEST_FOCUS_OBJECTIVES && n_objectives > 0) break;
                    if (g_quest_focus == OQ_QUEST_FOCUS_SUBQUEST && n_subquest_list > 0) break;
                }
            }
            {
            int npr = n_prereq;
            int nobj = n_objectives;
            int nsq = n_subquest_list;
            const qboolean enter_edge = OQ_QuestEnterRisingEdge(q_enter_main, q_enter_kp);

            if (g_quest_focus == OQ_QUEST_FOCUS_PREREQ) {
                if (OQ_KeyPressed(K_UPARROW)) { g_quest_prereq_selected--; if (g_quest_prereq_selected < 0) g_quest_prereq_selected = 0; }
                if (OQ_KeyPressed(K_DOWNARROW)) { g_quest_prereq_selected++; if (g_quest_prereq_selected >= npr) g_quest_prereq_selected = npr > 0 ? npr - 1 : 0; }
                if (enter_edge && npr > 0 && g_quest_prereq_selected >= 0 && g_quest_prereq_selected < npr) {
                    const char* want_id = pr_id[g_quest_prereq_selected];
                    int fi;
                    if (g_quest_drill_parent_id[0]) {
                        for (fi = 0; fi < drill_q_filtered_count; fi++) {
                            int di = drill_q_filtered_indices[fi];
                            if (di >= 0 && di < drill_q_count && strcmp(drill_q_id[di], want_id) == 0) {
                                g_quest_selected_index = fi;
                                g_quest_focus = OQ_QUEST_FOCUS_MAIN;
                                break;
                            }
                        }
                    } else {
                        for (fi = 0; fi < q_filtered_count; fi++) {
                            int qi = q_filtered_indices[fi];
                            if (qi >= 0 && qi < q_count && strcmp(q_id[qi], want_id) == 0) {
                                g_quest_selected_index = fi;
                                g_quest_focus = OQ_QUEST_FOCUS_MAIN;
                                break;
                            }
                        }
                    }
                }
            } else if (g_quest_focus == OQ_QUEST_FOCUS_OBJECTIVES) {
                if (OQ_KeyPressed(K_UPARROW)) { g_quest_objectives_selected--; if (g_quest_objectives_selected < 0) g_quest_objectives_selected = 0; }
                if (OQ_KeyPressed(K_DOWNARROW)) { g_quest_objectives_selected++; if (g_quest_objectives_selected >= nobj) g_quest_objectives_selected = nobj > 0 ? nobj - 1 : 0; }
                /* ODOOM: K = Start / Set tracker for the quest you are viewing, even when focus is on objectives. */
                if (OQ_KeyPressed(s_k_quest_action) && panel_quest_id[0] && panel_quest_status[0])
                    OQ_QuestApplyKForQuestRow(panel_quest_id, panel_quest_status, panel_quest_name);
                /* Enter on objective: if tracker quest != panel quest, activate panel quest first (start or track) then objective (odoom_inventory_popup.zs). */
                if (enter_edge && nobj > 0 && g_quest_objectives_selected >= 0 && g_quest_objectives_selected < nobj && obj_id[g_quest_objectives_selected][0] && panel_quest_id[0]) {
                    const char* sel_obj = obj_id[g_quest_objectives_selected];
                    int same_tracked = (g_quest_tracker_id[0] && strcmp(panel_quest_id, g_quest_tracker_id) == 0);
                    int not_started = (panel_quest_status[0] && (strcmp(panel_quest_status, "NotStarted") == 0 || strcmp(panel_quest_status, "0") == 0));
                    int inprog = (panel_quest_status[0] && (strcmp(panel_quest_status, "InProgress") == 0 || strcmp(panel_quest_status, "1") == 0));
                    int can_activate = not_started || inprog;
                    int used_start_then = 0;

                    if (!same_tracked && can_activate && not_started) {
                        q_strlcpy(g_quest_status_message, "Starting quest...", sizeof(g_quest_status_message));
                        g_quest_status_frames = 600;
                        q_strlcpy(g_quest_start_pending_id, panel_quest_id, sizeof(g_quest_start_pending_id));
                        q_strlcpy(g_quest_tracker_id, panel_quest_id, sizeof(g_quest_tracker_id));
                        q_strlcpy(g_quest_tracker_name, panel_quest_name, sizeof(g_quest_tracker_name));
                        g_quest_tracker_show = 1;
                        g_quest_tracker_objective_index = g_quest_objectives_selected;
                        g_quest_tracker_active_display_index = g_quest_objectives_selected;
                        {
                            char persist_obj[64];
                            if (OQ_SelectPersistableObjectiveId(panel_quest_id, sel_obj, persist_obj, sizeof(persist_obj)))
                                q_strlcpy(g_quest_tracker_active_objective_id, persist_obj, sizeof(g_quest_tracker_active_objective_id));
                            else
                                q_strlcpy(g_quest_tracker_active_objective_id, sel_obj, sizeof(g_quest_tracker_active_objective_id));
                        }
                        ogengine_start_quest_then_set_active_objective(panel_quest_id, sel_obj);
                        used_start_then = 1;
                        ogengine_log_to_file("[Quest] Enter objective: start_then_set_active_objective (ODOOM parity)");
                    } else if (!same_tracked && inprog) {
                        if (strcmp(panel_quest_id, g_quest_tracker_id) != 0) {
                            g_quest_tracker_active_objective_id[0] = '\0';
                            g_quest_tracker_active_display_index = -1;
                            g_quest_tracker_objective_index = 0;
                        }
                        q_strlcpy(g_quest_tracker_id, panel_quest_id, sizeof(g_quest_tracker_id));
                        q_strlcpy(g_quest_tracker_name, panel_quest_name, sizeof(g_quest_tracker_name));
                        g_quest_tracker_show = 1;
                    }

                    if (!used_start_then && (same_tracked || can_activate)) {
                        q_strlcpy(g_quest_tracker_active_objective_id, sel_obj, sizeof(g_quest_tracker_active_objective_id));
                        g_quest_tracker_objective_index = g_quest_objectives_selected;
                        g_quest_tracker_active_display_index = g_quest_objectives_selected;
                        {
                            static char log_buf[512];
                            const char* qn = g_quest_tracker_name[0] ? g_quest_tracker_name : "(none)";
                            const char* on = (g_quest_objectives_selected >= 0 && g_quest_objectives_selected < obj_count && obj_name[g_quest_objectives_selected][0]) ? obj_name[g_quest_objectives_selected] : "(none)";
                            q_snprintf(log_buf, sizeof(log_buf), "[Quest] SAVE (Enter on objective) quest_id=%s objective_id=%s quest_name=%s objective_name=%s", g_quest_tracker_id, g_quest_tracker_active_objective_id, qn, on);
                            ogengine_log_to_file(log_buf);
                        }
                        {
                            char persist_obj[64];
                            const char* persist_ptr = NULL;
                            if (OQ_SelectPersistableObjectiveId(panel_quest_id, g_quest_tracker_active_objective_id, persist_obj, sizeof(persist_obj))) {
                                q_strlcpy(g_quest_tracker_active_objective_id, persist_obj, sizeof(g_quest_tracker_active_objective_id));
                                persist_ptr = g_quest_tracker_active_objective_id;
                            } else
                                persist_ptr = g_quest_tracker_active_objective_id;
                            ogengine_set_active_quest(g_quest_tracker_id, persist_ptr);
                        }
                    }
                }
            } else if (g_quest_focus == OQ_QUEST_FOCUS_SUBQUEST) {
                if (OQ_KeyPressed(K_UPARROW)) { g_quest_subquest_selected--; if (g_quest_subquest_selected < 0) g_quest_subquest_selected = 0; }
                if (OQ_KeyPressed(K_DOWNARROW)) { g_quest_subquest_selected++; if (g_quest_subquest_selected >= nsq) g_quest_subquest_selected = nsq > 0 ? nsq - 1 : 0; }
                if (enter_edge && nsq > 0 && g_quest_subquest_selected >= 0 && g_quest_subquest_selected < nsq) {
                    q_strlcpy(g_quest_drill_parent_id, sq_id[g_quest_subquest_selected], sizeof(g_quest_drill_parent_id));
                    g_quest_selected_index = 0;
                    g_quest_scroll = 0;
                    g_quest_focus = OQ_QUEST_FOCUS_MAIN;
                }
            } else {
                int left_count = g_quest_drill_parent_id[0] ? drill_q_filtered_count : q_filtered_count;
                if (left_count > 0) {
                    /* Skip Up/Down/Mwheel for a few frames after sync so key repeat does not move selection off tracked quest */
                    if (s_key_debounce_frames <= 0) {
                        if (OQ_KeyPressed(K_UPARROW) || OQ_KeyPressed(K_MWHEELUP)) {
                            g_quest_selected_index--;
                            if (g_quest_selected_index < 0) g_quest_selected_index = 0;
                        }
                        if (OQ_KeyPressed(K_DOWNARROW) || OQ_KeyPressed(K_MWHEELDOWN)) {
                            g_quest_selected_index++;
                            if (g_quest_selected_index >= left_count) g_quest_selected_index = left_count - 1;
                        }
                    }
                    if (enter_edge) {
                        /* ODOOM (odoom_inventory_popup.zs): Enter opens detail flow — here focus right panel (objectives / sub-quests). */
                        if (n_objectives > 0)
                            g_quest_focus = OQ_QUEST_FOCUS_OBJECTIVES;
                        else if (n_subquest_list > 0)
                            g_quest_focus = OQ_QUEST_FOCUS_SUBQUEST;
                    }
                    if (OQ_KeyPressed(s_k_quest_action)) {
                        if (g_quest_drill_parent_id[0]) {
                            int di = drill_q_filtered_indices[g_quest_selected_index];
                            if (di >= 0 && di < drill_q_count && drill_q_id[di][0])
                                OQ_QuestApplyKForQuestRow(drill_q_id[di], drill_q_status[di], drill_q_name[di][0] ? drill_q_name[di] : "");
                        } else {
                            int idx = q_filtered_indices[g_quest_selected_index];
                            if (idx >= 0 && idx < q_count && q_id[idx][0])
                                OQ_QuestApplyKForQuestRow(q_id[idx], q_status[idx], q_name[idx][0] ? q_name[idx] : "");
                        }
                    }
                }
            }
            if (enter_edge)
                OQ_QuestEnterCommit(q_enter_main, q_enter_kp);
            OQ_QuestEnterReleaseTick(q_enter_main, q_enter_kp);
            }
        }
        /* Toggles: 1=Not Started, 2=In Progress, 3=Completed */
        {
            static int s_kb = -2, s_kn = -2, s_km = -2;
            if (s_kb == -2) s_kb = Key_StringToKeynum("b");
            if (s_kb < 0) s_kb = 'b';
            if (s_kn == -2) s_kn = Key_StringToKeynum("n");
            if (s_kn < 0) s_kn = 'n';
            if (s_km == -2) s_km = Key_StringToKeynum("m");
            if (s_km < 0) s_km = 'm';
            if (OQ_KeyPressed(s_kb)) g_quest_filter_not_started = !g_quest_filter_not_started;
            if (OQ_KeyPressed(s_kn)) g_quest_filter_in_progress = !g_quest_filter_in_progress;
            if (OQ_KeyPressed(s_km)) g_quest_filter_completed = !g_quest_filter_completed;
        }
        /* List navigation: Home=first, End=last, PgUp/PgDn=one screen (qh/max rows = draw path; ODOOM uses one row count for keys + overlay). */
        if (g_quest_focus == OQ_QUEST_FOCUS_MAIN && left_list_count > 0) {
            int qh_key = OQ_QuestPopupPanelQh();
            int max_rows_key = OQ_QuestPopupListMaxRowsForQh(qh_key);
            if (OQ_KeyPressed(K_HOME)) {
                g_quest_selected_index = 0;
                g_quest_scroll = 0;
            }
            if (OQ_KeyPressed(K_END)) {
                g_quest_selected_index = left_list_count - 1;
                g_quest_scroll = (g_quest_selected_index - max_rows_key + 1) > 0 ? (g_quest_selected_index - max_rows_key + 1) : 0;
            }
            if (OQ_KeyPressed(K_PGUP)) {
                g_quest_selected_index -= max_rows_key;
                if (g_quest_selected_index < 0) g_quest_selected_index = 0;
                g_quest_scroll = g_quest_selected_index;
            }
            if (OQ_KeyPressed(K_PGDN)) {
                g_quest_selected_index += max_rows_key;
                if (g_quest_selected_index >= left_list_count) g_quest_selected_index = left_list_count - 1;
                if (g_quest_scroll + max_rows_key <= g_quest_selected_index) g_quest_scroll = g_quest_selected_index - max_rows_key + 1;
                if (g_quest_scroll < 0) g_quest_scroll = 0;
            }
        }
        /* Tab is used for list switch above. The engine (keys.c) skips executing the Tab binding when the quest or inventory popup is open, so the scoreboard does not open; same technique as arrow keys in cl_input.c (engine does not use the key). */

        if (g_quest_selected_index >= left_list_count && left_list_count > 0)
            g_quest_selected_index = left_list_count - 1;
        if (g_quest_selected_index < 0) g_quest_selected_index = 0;
        /* Track row identity for list-layout drift detection (top-level list only). */
        if (!g_quest_drill_parent_id[0]) {
            s_oq_quest_sel_idx_for_sig = g_quest_selected_index;
            if (g_quest_selected_index >= 0 && g_quest_selected_index < q_filtered_count) {
                int sqi = q_filtered_indices[g_quest_selected_index];
                if (sqi >= 0 && sqi < q_count && q_id[sqi][0])
                    q_strlcpy(s_oq_quest_sel_id_for_sig, q_id[sqi], sizeof(s_oq_quest_sel_id_for_sig));
                else
                    s_oq_quest_sel_id_for_sig[0] = '\0';
            } else
                s_oq_quest_sel_id_for_sig[0] = '\0';
        }
        sel_quest_idx = (!g_quest_drill_parent_id[0] && g_quest_selected_index >= 0 && g_quest_selected_index < q_filtered_count) ? q_filtered_indices[g_quest_selected_index] : -1;
        if (g_quest_prereq_selected >= n_prereq && n_prereq > 0) g_quest_prereq_selected = n_prereq - 1;
        if (g_quest_objectives_selected >= n_objectives && n_objectives > 0) g_quest_objectives_selected = n_objectives - 1;
        if (g_quest_subquest_selected >= n_subquest_list && n_subquest_list > 0) g_quest_subquest_selected = n_subquest_list - 1;

        /* Draw: same size as inventory (900x480), slightly taller (540) for right panel; left = list (half name col), right = desc + prereq + subquest */
#ifdef _WIN32
        int qw = q_min(glwidth - 24, 720);
        int qh = OQ_QuestPopupPanelQh();
        if (qw < 500) qw = 500;
#else
        int qw = q_min(glwidth - 24, 1440);
        int qh = OQ_QuestPopupPanelQh();
        if (qw < 1000) qw = 1000;
#endif
        int qx = (glwidth - qw) / 2;
        int qy = (glheight - qh) / 2;
        if (qx < 0) qx = 0;
        if (qy < 0) qy = 0;
        Draw_Fill(cbx, qx, qy, qw, qh, 0, 0.75f);
        OQ_DrawStr(cbx, qx + (qw - OQ_TEXT_W_CHARS(6)) / 2, qy + OQ_PY(6), "QUESTS");
        /* Space beneath Quests heading */

        /* Toggles always visible, centre-aligned */
        {
            char cb[128];
            int cb_len;
            q_snprintf(cb, sizeof(cb), "%s Not Started  %s In Progress  %s Completed",
                g_quest_filter_not_started ? "[X]" : "[ ]",
                g_quest_filter_in_progress ? "[X]" : "[ ]",
                g_quest_filter_completed ? "[X]" : "[ ]");
            cb_len = (int)strlen(cb);
            OQ_DrawStr(cbx, qx + (qw - OQ_TEXT_W_CHARS(cb_len)) / 2, qy + OQ_PY(24), cb);
        }

        if (n >= 9 && memcmp(quest_buf, "Loading...", 9) == 0) {
            const char *load_msg = "Loading quests...";
            int load_len = (int)strlen(load_msg);
            OQ_DrawStr(cbx, qx + (qw - OQ_TEXT_W_CHARS(load_len)) / 2, qy + (qh - OQ_PY(8)) / 2, load_msg);
        } else if (n >= 6 && memcmp(quest_buf, "Error:", 6) == 0) {
            OQ_DrawStr(cbx, qx + OQ_PY(30), qy + OQ_PY(48), "Error loading quests. Check console or star_api.log for details.");
        } else if (left_list_count > 0 || g_quest_drill_parent_id[0]) {
            /* Left: table Name | % | Status (half name column: 27 chars) */
            char name_buf[64];
            char status_display[20];
            const char* status_str;
            int i, dy, max_rows, row_h;
            int idx;
            qboolean sel;
            int col1_x, col2_x, col3_x;
            int col1_chars = 20;    /* 2x text: tighter name column */
            int col2_chars = 6;
            int list_left_w = OQ_TEXT_W_CHARS(col1_chars + col2_chars + 14);
            dy = qy + OQ_PY(48);
            row_h = OQ_PY(12);
            max_rows = OQ_QuestPopupListMaxRowsForQh(qh);
            col1_x = qx + 10;
            col2_x = qx + 10 + OQ_TEXT_W_CHARS(col1_chars);
            col3_x = qx + 10 + OQ_TEXT_W_CHARS(col1_chars + col2_chars);

            OQ_DrawStr(cbx, col1_x, dy, "Name");
            OQ_DrawStr(cbx, col2_x, dy, "%");
            OQ_DrawStr(cbx, col3_x, dy, "Status");
            dy += row_h;

            if (g_quest_selected_index < g_quest_scroll) g_quest_scroll = g_quest_selected_index;
            if (g_quest_selected_index >= g_quest_scroll + max_rows) g_quest_scroll = g_quest_selected_index - max_rows + 1;
            if (g_quest_scroll < 0) g_quest_scroll = 0;

            for (i = 0; i < max_rows && g_quest_scroll + i < left_list_count; i++) {
                if (g_quest_drill_parent_id[0]) {
                    idx = drill_q_filtered_indices[g_quest_scroll + i];
                    sel = (g_quest_scroll + i == g_quest_selected_index);
                    if (g_quest_tracker_id[0] && strcmp(drill_q_id[idx], g_quest_tracker_id) == 0)
                        Draw_Fill(cbx, qx + 6, dy - 1, list_left_w - 16, row_h, 56, 0.55f);  /* Quake palette green: active quest */
                    if (sel)
                        Draw_Fill(cbx, qx + 6, dy - 1, list_left_w - 16, row_h, 224, 0.50f);
                    status_str = drill_q_status[idx];
                    if (strcmp(status_str, "NotStarted") == 0 || strcmp(status_str, "0") == 0)
                        status_str = "Not Started";
                    else if (strcmp(status_str, "InProgress") == 0 || strcmp(status_str, "1") == 0)
                        status_str = "In Progress";
                    else if (strcmp(status_str, "Completed") == 0 || strcmp(status_str, "2") == 0)
                        status_str = "Completed";
                    else
                        status_str = status_str[0] ? status_str : "-";
                    q_strlcpy(status_display, status_str, sizeof(status_display));
                    q_strlcpy(name_buf, drill_q_name[idx][0] ? drill_q_name[idx] : "-", sizeof(name_buf));
                    if ((int)strlen(name_buf) > col1_chars - 2) {
                        name_buf[col1_chars - 3] = '.';
                        name_buf[col1_chars - 2] = '.';
                        name_buf[col1_chars - 1] = '\0';
                    }
                    OQ_DrawStr(cbx, col1_x, dy, name_buf);
                    q_snprintf(name_buf, sizeof(name_buf), "%s%%", drill_q_pct[idx][0] ? drill_q_pct[idx] : "0");
                    OQ_DrawStr(cbx, col2_x, dy, name_buf);
                    OQ_DrawStr(cbx, col3_x, dy, status_display);
                } else {
                    idx = q_filtered_indices[g_quest_scroll + i];
                    sel = (g_quest_scroll + i == g_quest_selected_index);
                    if (g_quest_tracker_id[0] && strcmp(q_id[idx], g_quest_tracker_id) == 0)
                        Draw_Fill(cbx, qx + 6, dy - 1, list_left_w - 16, row_h, 56, 0.55f);  /* Quake palette green: active quest */
                    if (sel)
                        Draw_Fill(cbx, qx + 6, dy - 1, list_left_w - 16, row_h, 224, 0.50f);
                    status_str = q_status[idx];
                    if (strcmp(status_str, "NotStarted") == 0 || strcmp(status_str, "0") == 0)
                        status_str = "Not Started";
                    else if (strcmp(status_str, "InProgress") == 0 || strcmp(status_str, "1") == 0)
                        status_str = "In Progress";
                    else if (strcmp(status_str, "Completed") == 0 || strcmp(status_str, "2") == 0)
                        status_str = "Completed";
                    else
                        status_str = status_str[0] ? status_str : "-";
                    q_strlcpy(status_display, status_str, sizeof(status_display));
                    q_strlcpy(name_buf, q_name[idx][0] ? q_name[idx] : "-", sizeof(name_buf));
                    if ((int)strlen(name_buf) > col1_chars - 2) {
                        name_buf[col1_chars - 3] = '.';
                        name_buf[col1_chars - 2] = '.';
                        name_buf[col1_chars - 1] = '\0';
                    }
                    OQ_DrawStr(cbx, col1_x, dy, name_buf);
                    q_snprintf(name_buf, sizeof(name_buf), "%s%%", q_pct[idx][0] ? q_pct[idx] : "0");
                    OQ_DrawStr(cbx, col2_x, dy, name_buf);
                    OQ_DrawStr(cbx, col3_x, dy, status_display);
                }
                dy += row_h;
            }
            if (left_list_count == 0 && g_quest_drill_parent_id[0])
                OQ_DrawStr(cbx, col1_x, dy, "(No objectives or sub-quests)");

            /* Right panel: description + objectives + objective progress + sub-quests. */
            int rx = qx + list_left_w + 20;
            int rw = qw - list_left_w - 30;
            int right_panel_top = qy + OQ_PY(48);
            int right_panel_height = qh - OQ_PY(48) - OQ_PY(40);
            if (right_panel_height < 0) right_panel_height = 0;
            int line_h = OQ_PY(10);
            int section_height = right_panel_height / 4;
            if (section_height < 0) section_height = 0;
            int desc_lines = section_height / line_h;
            if (desc_lines < 1) desc_lines = 1;
            int section_list_h = section_height - (line_h + 2);
            if (section_list_h < 0) section_list_h = 0;
            int section_vis = section_list_h / line_h;
            if (section_vis < 0) section_vis = 0;
            int obj_vis = section_vis;
            int sq_vis = section_vis;
            int prog_vis = section_vis;

            if (rx + rw <= qx + qw) {
                int ry = right_panel_top;
                const char* desc_text = "(No description)";
                if (g_quest_focus == OQ_QUEST_FOCUS_PREREQ && n_prereq > 0 && g_quest_prereq_selected >= 0 && g_quest_prereq_selected < n_prereq && pr_desc[g_quest_prereq_selected][0])
                    desc_text = pr_desc[g_quest_prereq_selected];
                else if (g_quest_focus == OQ_QUEST_FOCUS_OBJECTIVES && n_objectives > 0 && g_quest_objectives_selected >= 0 && g_quest_objectives_selected < n_objectives && obj_desc[g_quest_objectives_selected][0])
                    desc_text = obj_desc[g_quest_objectives_selected];
                else if (g_quest_focus == OQ_QUEST_FOCUS_SUBQUEST && n_subquest_list > 0 && g_quest_subquest_selected >= 0 && g_quest_subquest_selected < n_subquest_list && sq_desc[g_quest_subquest_selected][0])
                    desc_text = sq_desc[g_quest_subquest_selected];
                else if (g_quest_drill_parent_id[0] && g_quest_selected_index >= 0 && g_quest_selected_index < drill_q_filtered_count) {
                    int di = drill_q_filtered_indices[g_quest_selected_index];
                    if (di >= 0 && di < drill_q_count && drill_q_desc[di][0])
                        desc_text = drill_q_desc[di];
                } else if (sel_quest_idx >= 0 && sel_quest_idx < q_count && q_desc[sel_quest_idx][0])
                    desc_text = q_desc[sel_quest_idx];
                {
                    int chars_per_line = rw / OQ_TEXT_W_CHARS(1);
                    if (chars_per_line < 10) chars_per_line = 10;
                    const char* p = desc_text;
                    int line_num = 0;
                    char line_buf[128];
                    while (*p && line_num < desc_lines) {
                        int c = 0;
                        while (c < chars_per_line && p[c] && p[c] != '\n') c++;
                        if (c > (int)sizeof(line_buf) - 1) c = (int)sizeof(line_buf) - 1;
                        memcpy(line_buf, p, (size_t)c);
                        line_buf[c] = '\0';
                        OQ_DrawStr(cbx, rx, ry + line_num * line_h, line_buf);
                        p += c;
                        if (*p == '\n') p++;
                        line_num++;
                    }
                }
                ry += section_height;

                /* Section 2: Objectives (moved up to prereq position) */
                {
                    int sect_y = ry;
                    OQ_DrawStr(cbx, rx, sect_y, "Objectives");
                    sect_y += line_h + 2;
                    if (n_objectives == 0)
                        OQ_DrawStr(cbx, rx, sect_y, "(none)");
                    else {
                        int obj_vis_use = obj_vis > n_objectives ? n_objectives : obj_vis;
                        if (g_quest_objectives_selected < g_quest_objectives_scroll) g_quest_objectives_scroll = g_quest_objectives_selected;
                        if (g_quest_objectives_selected >= g_quest_objectives_scroll + obj_vis_use && obj_vis_use > 0) g_quest_objectives_scroll = g_quest_objectives_selected - obj_vis_use + 1;
                        if (g_quest_objectives_scroll + obj_vis_use > n_objectives) g_quest_objectives_scroll = n_objectives - obj_vis_use;
                        if (g_quest_objectives_scroll < 0) g_quest_objectives_scroll = 0;
                        for (i = 0; i < obj_vis_use && g_quest_objectives_scroll + i < n_objectives; i++) {
                            int oi = g_quest_objectives_scroll + i;
                            const char* oname = obj_name[oi][0] ? obj_name[oi] : (obj_id[oi][0] ? obj_id[oi] : "(unknown)");
                            /* Active objective (tracked quest + Enter-selected): green highlight like active quest in list */
                            if (g_quest_tracker_id[0] && panel_quest_id[0] && strcmp(panel_quest_id, g_quest_tracker_id) == 0 &&
                                obj_id[oi][0] && strcmp(obj_id[oi], g_quest_tracker_active_objective_id) == 0)
                                Draw_Fill(cbx, rx - 2, sect_y - 1, rw + 4, line_h, 56, 0.55f);
                            if (oi == g_quest_objectives_selected && g_quest_focus == OQ_QUEST_FOCUS_OBJECTIVES)
                                Draw_Fill(cbx, rx - 2, sect_y - 1, rw + 4, line_h, 180, 0.45f);
                            OQ_DrawStr(cbx, rx, sect_y, oname);
                            sect_y += line_h;
                        }
                    }
                }
                ry += section_height;

                /* Section 3: Progress (same data source as tracker / ODOOM objective progress pane). */
                {
                    int sect_y = ry;
                    static char progress_buf[2048];
                    const char* selected_obj_id = NULL;
                    if (g_quest_objectives_selected >= 0 && g_quest_objectives_selected < n_objectives && obj_id[g_quest_objectives_selected][0])
                        selected_obj_id = obj_id[g_quest_objectives_selected];
                    OQ_DrawStr(cbx, rx, sect_y, "Progress");
                    sect_y += line_h + 2;
                    progress_buf[0] = '\0';
                    if (panel_quest_id[0] && selected_obj_id) {
                        int np = ogengine_get_quest_objective_requirements_string(panel_quest_id, selected_obj_id, progress_buf, sizeof(progress_buf));
                        if (np > 0 && np < (int)sizeof(progress_buf)) progress_buf[np] = '\0';
                        else progress_buf[0] = '\0';
                    }
                    if (!progress_buf[0]) {
                        OQ_DrawStr(cbx, rx, sect_y, "(none)");
                    } else {
                        const char* p = progress_buf;
                        int shown = 0;
                        while (*p && shown < prog_vis) {
                            const char* eol = strchr(p, '\n');
                            size_t ll = eol ? (size_t)(eol - p) : strlen(p);
                            char line_buf[256];
                            if (ll >= sizeof(line_buf)) ll = sizeof(line_buf) - 1;
                            memcpy(line_buf, p, ll);
                            line_buf[ll] = '\0';
                            OQ_DrawStr(cbx, rx, sect_y, line_buf);
                            sect_y += line_h;
                            shown++;
                            p = eol ? eol + 1 : p + ll;
                        }
                    }
                }
                ry += section_height;

                /* Section 4: Sub-quests (kept). */
                {
                    int sect_y = ry;
                    OQ_DrawStr(cbx, rx, sect_y, "Sub-quests (Enter=drill down)");
                    sect_y += line_h + 2;
                    if (n_subquest_list == 0)
                        OQ_DrawStr(cbx, rx, sect_y, "(none)");
                    else {
                        int sq_vis_use = sq_vis > n_subquest_list ? n_subquest_list : sq_vis;
                        if (g_quest_subquest_selected < g_quest_subquest_scroll) g_quest_subquest_scroll = g_quest_subquest_selected;
                        if (g_quest_subquest_selected >= g_quest_subquest_scroll + sq_vis_use && sq_vis_use > 0) g_quest_subquest_scroll = g_quest_subquest_selected - sq_vis_use + 1;
                        if (g_quest_subquest_scroll + sq_vis_use > n_subquest_list) g_quest_subquest_scroll = n_subquest_list - sq_vis_use;
                        if (g_quest_subquest_scroll < 0) g_quest_subquest_scroll = 0;
                        for (i = 0; i < sq_vis_use && g_quest_subquest_scroll + i < n_subquest_list; i++) {
                            int si = g_quest_subquest_scroll + i;
                            const char* sq_display = sq_name[si][0] ? sq_name[si] : (sq_id[si][0] ? sq_id[si] : "(unknown)");
                            if (si == g_quest_subquest_selected && g_quest_focus == OQ_QUEST_FOCUS_SUBQUEST)
                                Draw_Fill(cbx, rx - 2, sect_y - 1, rw + 4, line_h, 180, 0.45f);
                            OQ_DrawStr(cbx, rx, sect_y, sq_display);
                            sect_y += line_h;
                        }
                    }
                }
            }
        } else {
            OQ_DrawStr(cbx, qx + OQ_PY(10), qy + OQ_PY(48), "No Quests Found");
        }

        /* Bottom info text: main list = centre minus 10 (left 10); detail/drill = centre plus 10 (right 10) */
        {
            const char* footer = g_quest_drill_parent_id[0]
                ? "B/N/M=Filter  Tab=Switch  PgUp/PgDn  Home/End  Enter=Details  K=Start/Set  Esc=Back  Q=Close"
                : "P=Rescue Cup  B/N/M=Filter  Tab=Switch  Enter=Details  K=Start/Set  Q=Close";
            int footer_len = (int)strlen(footer);
            int footer_x = qx + (qw - OQ_TEXT_W_CHARS(footer_len)) / 2;
            if (g_quest_drill_parent_id[0])
                footer_x += 10;   /* detail quest popup: hint right 10 */
            else
                footer_x -= 10;   /* main list: hint left 10 */
            OQ_DrawStr(cbx, footer_x, qy + qh - OQ_PY(20), footer);
        }
        /* Status message in bottom-right (e.g. "Starting quest..."); stays until list updates or timeout */
        if (g_quest_status_frames > 0 && g_quest_status_message[0]) {
            int status_len = (int)strlen(g_quest_status_message);
            int status_x = qx + qw - OQ_TEXT_W_CHARS(status_len) - 8;
            int status_y = qy + qh - OQ_PY(41);  /* 2x text-safe bottom offset */
            if (status_x < qx + 8) status_x = qx + 8;
            OQ_DrawStr(cbx, status_x, status_y, g_quest_status_message);
            /* Decrement timeout only once per game frame (draw can run multiple times per frame). */
            {
                extern int host_framecount;
                static int s_quest_status_last_frame = -1;
                if (host_framecount != s_quest_status_last_frame) {
                    s_quest_status_last_frame = host_framecount;
                    g_quest_status_frames--;
                    if (g_quest_status_frames <= 0) {
                        g_quest_status_message[0] = '\0';
                        g_quest_start_pending_id[0] = '\0';
                    }
                }
            }
        }

        /* Movement/look blocking is done by the engine: when OQuake_STAR_IsQuestPopupOpen() returns 1, the engine should not apply movement so keys are never cleared and work immediately after close. */
    }
}

/** ODOOM OdoomTrackerLineIsCompleted: grey when every " and "-joined segment ends with "(100%)". */
static qboolean OQ_TrackerLineIsCompleted(const char* line) {
	const char* p;
	size_t seglen;
	if (!line || !line[0])
		return false;
	if (!strstr(line, "(100%)"))
		return false;
	p = line;
	for (;;) {
		const char* andp = strstr(p, " and ");
		seglen = andp ? (size_t)(andp - p) : strlen(p);
		while (seglen > 0 && (p[seglen - 1] == ' ' || p[seglen - 1] == '\t'))
			seglen--;
		if (seglen < 6 || strncmp(p + seglen - 6, "(100%)", 6) != 0)
			return false;
		if (!andp)
			return true;
		p = andp + 5;
	}
}

/** Q line: append " (pct%)" from last tab field (same as ODOOM_AppendQuestPctFromQLine). */
static void OQ_AppendQuestPctFromQLine(const char* line, size_t lineLen, char* title, size_t titleSize) {
	const char* end = line + lineLen;
	const char* lastTab = NULL;
	const char* c;
	size_t pctLen;
	const char* pctStart;
	size_t i;
	if (!title || !title[0] || lineLen < 4 || line[0] != 'Q' || line[1] != '\t')
		return;
	for (c = line + 2; c < end; ++c) {
		if (*c == '\t')
			lastTab = c;
	}
	if (!lastTab || lastTab + 1 >= end)
		return;
	pctStart = lastTab + 1;
	pctLen = (size_t)(end - pctStart);
	while (pctLen > 0 && (pctStart[pctLen - 1] == ' ' || pctStart[pctLen - 1] == '\r'))
		pctLen--;
	if (pctLen == 0)
		return;
	for (i = 0; i < pctLen; ++i) {
		if (pctStart[i] < '0' || pctStart[i] > '9')
			return;
	}
	{
		char suffix[64];
		q_snprintf(suffix, sizeof(suffix), " (%.*s%%)", (int)pctLen, pctStart);
		q_strlcat(title, suffix, titleSize);
	}
}

/** Build "Quest: Name (N%)" from top-level quest list Q line (ODOOM odoom_quest_tracker_title parity). */
static void OQ_BuildTrackerQuestTitleLine(char* out, size_t outsz) {
	char		 base[160];
	static char	 qbuf[65536];
	int			 n;
	const char*	 p;
	const char*	 end;
	if (g_quest_tracker_name[0])
		q_snprintf(base, sizeof(base), "Quest: %.120s", g_quest_tracker_name);
	else
		q_strlcpy(base, "Loading...", sizeof(base));
	q_strlcpy(out, base, outsz);
	n = ogengine_get_top_level_quests_string(qbuf, sizeof(qbuf));
	if (n <= 0 || n >= (int)sizeof(qbuf))
		return;
	qbuf[n] = '\0';
	p = qbuf;
	end = qbuf + n;
	while (p < end && *p) {
		const char* lineEnd = strchr(p, '\n');
		size_t		lineLen = lineEnd ? (size_t)(lineEnd - p) : (size_t)(end - p);
		if (lineLen >= 2 && p[0] == 'Q' && p[1] == '\t') {
			char		 qid[64];
			const char*	 f = p + 2;
			const char*	 lineEndQ = p + lineLen;
			const char*	 t0 = (const char*)memchr(f, '\t', (size_t)(lineEndQ - f));
			if (t0 && t0 - f > 0) {
				size_t idlen = (size_t)(t0 - f);
				if (idlen < sizeof(qid)) {
					memcpy(qid, f, idlen);
					qid[idlen] = '\0';
					if (q_strcasecmp(qid, g_quest_tracker_id) == 0) {
						q_strlcpy(out, base, outsz);
						OQ_AppendQuestPctFromQLine(p, lineLen, out, outsz);
						return;
					}
				}
			}
		}
		p = lineEnd ? lineEnd + 1 : p + lineLen;
	}
}

/* Pick an objective id safe to persist as active: prefer preferred_id if incomplete, else first incomplete objective. */
static int OQ_SelectPersistableObjectiveId(const char* quest_id, const char* preferred_id, char* out_id, size_t out_size) {
	static char obj_buf[4096];
	char		first_incomplete[64];
	int			no;
	const char* line;
	const char* end;
	first_incomplete[0] = '\0';
	if (!quest_id || !quest_id[0] || !out_id || out_size == 0)
		return 0;
	no = ogengine_get_quest_objectives_string(quest_id, obj_buf, sizeof(obj_buf));
	if (no <= 0 || no >= (int)sizeof(obj_buf))
		return 0;
	obj_buf[no] = '\0';
	line = obj_buf;
	end = obj_buf + no;
	while (line < end && *line) {
		const char* eol = strchr(line, '\n');
		size_t		line_len = eol ? (size_t)(eol - line) : strlen(line);
		if (line_len >= 3 && line[0] == 'Q' && line[1] == '\t') {
			const char* f = line + 2;
			const char* fe = line + line_len;
			const char* t = (const char*)memchr(f, '\t', (size_t)(fe - f));
			char		oid[64];
			char		status[24];
			char		pct[8];
			oid[0] = status[0] = pct[0] = '\0';
			if (t && t - f > 0) {
				int len = (int)(t - f);
				if (len > 63) len = 63;
				memcpy(oid, f, (size_t)len);
				oid[len] = '\0';
				f = t + 1;
			}
			t = f < fe ? (const char*)memchr(f, '\t', (size_t)(fe - f)) : NULL; /* name */
			f = t && t < fe ? t + 1 : fe;
			t = f < fe ? (const char*)memchr(f, '\t', (size_t)(fe - f)) : NULL; /* desc */
			f = t && t < fe ? t + 1 : fe;
			t = f < fe ? (const char*)memchr(f, '\t', (size_t)(fe - f)) : NULL; /* status */
			if (t && t - f > 0) {
				int len = (int)(t - f);
				if (len > 23) len = 23;
				memcpy(status, f, (size_t)len);
				status[len] = '\0';
				f = t + 1;
			}
			if (f < fe) {
				int len = (int)(fe - f);
				if (len > 7) len = 7;
				memcpy(pct, f, (size_t)len);
				pct[len] = '\0';
			}
			{
				qboolean completed = (q_strcasecmp(status, "Completed") == 0 || strcmp(status, "2") == 0 || strcmp(pct, "100") == 0);
				if (!completed && !first_incomplete[0] && oid[0])
					q_strlcpy(first_incomplete, oid, sizeof(first_incomplete));
				if (!completed && preferred_id && preferred_id[0] && oid[0] && q_strcasecmp(oid, preferred_id) == 0) {
					q_strlcpy(out_id, oid, out_size);
					return 1;
				}
			}
		}
		line = eol ? eol + 1 : line + line_len;
	}
	if (first_incomplete[0]) {
		q_strlcpy(out_id, first_incomplete, out_size);
		return 1;
	}
	return 0;
}

/** Draw current quest tracker on HUD at top-left when user has set a tracked quest. O cycles: single obj 1..n, All, Hide. Same behaviour as ODOOM. */
void OQuake_STAR_DrawQuestTracker(cb_context_t* cbx) {
    extern qboolean sb_showscores;
    if (!g_star_initialized || !cbx)
        return;
    /* vkQuake sbar.c: +showscores / Tab — same HUD path still calls us; skip duplicate large tracker over the scoreboard. */
    if (sb_showscores)
        return;
    if (!g_quest_tracker_id[0])
        return;
    if (!g_quest_tracker_show)
        return;

    /* When an objective was just completed, request cache refresh and clear stale fallback so tracker updates. */
    if (g_quest_tracker_needs_refresh) {
        g_quest_tracker_needs_refresh = 0;
        ogengine_refresh_quest_cache_in_background();
        g_quest_tracker_last_n_obj = 0;
        g_quest_tracker_last_n_obj_id[0] = '\0';
    }

    /* When tracker was set on beam-in (name empty), fill name so HUD shows correct name as soon as quest list loads (without opening popup). */
    if (g_quest_tracker_name[0] == '\0') {
        /* Prefer name from cache API so tracker updates as soon as quest list has loaded. */
        int nr = ogengine_get_tracker_quest_name(g_quest_tracker_name, sizeof(g_quest_tracker_name));
        if (nr > 0 && nr < (int)sizeof(g_quest_tracker_name))
            g_quest_tracker_name[nr] = '\0';
        else
            g_quest_tracker_name[0] = '\0';
    }

    if (strcmp(g_quest_tracker_id, g_quest_tracker_last_n_obj_id) != 0)
        g_quest_tracker_last_n_obj = 0;

    static char tr_buf[1024];
    int n_obj = 0;
    int active_idx = 0;
    /* Refresh every frame: STAR client cache is in-memory (ODOOM updates tracker CVars each frame). */
    {
        int nr = ogengine_get_quest_tracker_objectives_string(g_quest_tracker_id, tr_buf, sizeof(tr_buf));
        if (nr > 0 && nr < (int)sizeof(tr_buf)) tr_buf[nr] = '\0';
        else tr_buf[0] = '\0';

        if (tr_buf[0]) {
            const char* p = tr_buf;
            while (*p) { if (*p == '\n') n_obj++; p++; }
            if (nr > 0 && p > tr_buf && tr_buf[nr - 1] != '\n') n_obj++;
        }

        /* Fallback: if tracker API returned no lines, use quest objectives string and show objective names. */
        if (n_obj == 0) {
            static char obj_buf[1024];
            int no = ogengine_get_quest_objectives_string(g_quest_tracker_id, obj_buf, sizeof(obj_buf));
            if (no > 0 && no < (int)sizeof(obj_buf)) obj_buf[no] = '\0';
            else obj_buf[0] = '\0';
            if (obj_buf[0]) {
                char* out = tr_buf;
                size_t out_left = sizeof(tr_buf);
                const char* line = obj_buf;
                n_obj = 0;
                while (line[0] && out_left > 1) {
                    const char* eol = strchr(line, '\n');
                    size_t line_len = eol ? (size_t)(eol - line) : strlen(line);
                    if (line_len >= 3 && (line[0] == 'Q' || line[0] == 'O') && line[1] == '\t') {
                        const char* col0 = line + 2;
                        const char* col1 = (const char*)memchr(col0, '\t', line_len - (col0 - line));
                        const char* col2 = col1 && col1 + 1 < line + line_len ? col1 + 1 : col0;
                        const char* col2_end = col2;
                        if (col2_end < line + line_len) {
                            col2_end = (const char*)memchr(col2, '\t', (size_t)((line + line_len) - col2));
                            if (!col2_end) col2_end = line + line_len;
                        }
                        const char* col3 = (col2_end && col2_end < line + line_len) ? col2_end + 1 : col2;
                        const char* col3_end = col3;
                        if (col3 < line + line_len) {
                            col3_end = (const char*)memchr(col3, '\t', (size_t)((line + line_len) - col3));
                            if (!col3_end) col3_end = line + line_len;
                        }
                        size_t name_len = (size_t)(col2_end - col2);
                        size_t desc_len = (size_t)(col3_end - col3);
                        const char* use = col2;
                        size_t use_len = name_len;
                        if (use_len == 0 && desc_len > 0) { use = col3; use_len = desc_len; }
                        if (use_len > 0 && use_len < out_left - 1) {
                            if (n_obj > 0) { *out++ = '\n'; out_left--; }
                            if (use_len >= out_left) use_len = out_left - 1;
                            memcpy(out, use, use_len);
                            out += use_len;
                            out_left -= use_len;
                            n_obj++;
                        }
                    }
                    line = eol ? eol + 1 : line + line_len;
                }
                if (out_left > 0) *out = '\0';
            }
        }

        if (g_quest_tracker_active_objective_id[0] && g_quest_tracker_id[0] &&
            (g_quest_tracker_active_display_index < 0 || (n_obj > 0 && g_quest_tracker_active_display_index >= n_obj))) {
            static char obuf[1024];
            int no = ogengine_get_quest_objectives_string(g_quest_tracker_id, obuf, sizeof(obuf));
            if (no > 0 && no < (int)sizeof(obuf)) obuf[no] = '\0';
            else obuf[0] = '\0';
            if (obuf[0]) {
                const char* line = obuf;
                int idx = 0;
                while (line[0]) {
                    const char* eol = strchr(line, '\n');
                    size_t line_len = eol ? (size_t)(eol - line) : strlen(line);
                    if (line_len >= 3 && (line[0] == 'O' || line[0] == 'Q') && line[1] == '\t') {
                        const char* col0 = line + 2;
                        const char* col1 = (const char*)memchr(col0, '\t', line_len - 2);
                        if (col1 && (int)(col1 - col0) < 63) {
                            char oid[64];
                            int len = (int)(col1 - col0);
                            if (len >= 63) len = 62;
                            memcpy(oid, col0, (size_t)len);
                            oid[len] = '\0';
                            if (strcmp(oid, g_quest_tracker_active_objective_id) == 0) {
                                g_quest_tracker_active_display_index = idx;
                                g_quest_tracker_objective_index = idx;
                                break;
                            }
                        }
                        idx++;
                    }
                    line = eol ? eol + 1 : line + line_len;
                }
            }
        }

        if (g_quest_tracker_active_objective_id[0] && g_quest_tracker_active_display_index >= 0 && g_quest_tracker_active_display_index < n_obj)
            active_idx = g_quest_tracker_active_display_index;
        else {
            active_idx = ogengine_get_quest_tracker_active_objective_index(g_quest_tracker_id);
            if (active_idx < 0) active_idx = 0;
            if (active_idx >= n_obj && n_obj > 0) active_idx = n_obj - 1;
        }

    }

    if (n_obj > 0) {
        g_quest_tracker_last_n_obj = n_obj;
        q_strlcpy(g_quest_tracker_last_n_obj_id, g_quest_tracker_id, sizeof(g_quest_tracker_last_n_obj_id));
    }

    int disp_idx = g_quest_tracker_objective_index;
    if (disp_idx > n_obj + 1) disp_idx = n_obj + 1;
    if (disp_idx == n_obj + 1) return;  /* Hide */

    {
        extern int glwidth, glheight;
        char	 title_buf[192];
        int		 line_step = OQ_PY(10);
        qboolean title_done;
        int		 y = 8;
        int		 max_y;

        OQ_BuildTrackerQuestTitleLine(title_buf, sizeof(title_buf));
        title_done = OQ_TrackerLineIsCompleted(title_buf);
        if (title_done)
            OQ_DrawStrCol(cbx, 8, (float)y, title_buf, 110, 110, 110);
        else
            OQ_DrawStrCol(cbx, 8, (float)y, title_buf, 255, 210, 64);
        y += line_step;

        max_y = (glheight > 0) ? (int)(glheight * 0.45f) : 200;

        if (disp_idx >= n_obj) {
            const char* pline = tr_buf;
            int			idx = 0;
            while (pline[0] && y < max_y) {
                const char* eol = strchr(pline, '\n');
                size_t		len = eol ? (size_t)(eol - pline) : strlen(pline);
                char		obuf[256];
                qboolean	done;
                if (len >= sizeof(obuf)) len = sizeof(obuf) - 1;
                memcpy(obuf, pline, len);
                obuf[len] = '\0';
                done = OQ_TrackerLineIsCompleted(obuf);
                if (done)
                    OQ_DrawStrCol(cbx, 8, (float)y, obuf, 110, 110, 110);
                else if (idx == active_idx)
                    OQ_DrawStrCol(cbx, 8, (float)y, obuf, 64, 255, 100);
                else
                    OQ_DrawStr(cbx, 8, (float)y, obuf);
                y += line_step;
                idx++;
                pline = eol ? eol + 1 : pline + len;
            }
        } else {
            const char* pline = tr_buf;
            int			idx = 0;
            while (pline[0] && idx <= disp_idx) {
                const char* eol = strchr(pline, '\n');
                size_t		len = eol ? (size_t)(eol - pline) : strlen(pline);
                char		obuf[256];
                qboolean	done;
                if (len >= sizeof(obuf)) len = sizeof(obuf) - 1;
                memcpy(obuf, pline, len);
                obuf[len] = '\0';
                if (idx == disp_idx) {
                    done = OQ_TrackerLineIsCompleted(obuf);
                    if (done)
                        OQ_DrawStrCol(cbx, 8, (float)y, obuf, 110, 110, 110);
                    else if (idx == active_idx)
                        OQ_DrawStrCol(cbx, 8, (float)y, obuf, 64, 255, 100);
                    else
                        OQ_DrawStr(cbx, 8, (float)y, obuf);
                    break;
                }
                idx++;
                pline = eol ? eol + 1 : pline + len;
            }
        }
    }
}

void OQuake_STAR_DrawBeamedInStatus(cb_context_t* cbx) {
    extern int glheight;

    if (!g_star_initialized)
        return;
    /* Poll for async beam-in completion every frame so login state and "Beamed In" update
     * even when the inventory overlay is never opened. Face is correct because
     * OQuake_STAR_ShouldUseAnorakFace() returns the live value. */
    OQ_CheckAuthenticationComplete();

    if (!cbx)
        return;

    if (glheight <= 0)
        return;

    if (!g_star_beamed_in || !oq_practice.value || realtime >= oq_run_end + 5)
        oq_kills = 0;
    if (g_star_beamed_in && !g_inventory_open && !g_quest_popup_open && glheight > OQ_PY(140)) {
        char cup[96] = {0};
        if (ogengine_rescue_cup_hud(0, cup, sizeof(cup)) > 0)
            OQ_DrawStrCol(cbx, 8, glheight - OQ_PY(60), cup, 255, 212, 80);
    }
    if (oq_kills && glheight > OQ_PY(100)) {
        char run[64];
        int left = realtime < oq_run_end ? (int)(oq_run_end - realtime + 0.999999) : 0;
        snprintf(run, sizeof(run), "Practice  %ds  %d kills", left, oq_kills);
        OQ_DrawStr(cbx, 8, glheight - OQ_PY(48), run);
    }
    /* Quest tracker (when set from quest popup) above "Beamed In" */
    OQuake_STAR_DrawQuestTracker(cbx);

    if (!oquake_hud_show_beamed.string || !atoi(oquake_hud_show_beamed.string))
        return;

    const char* username = OQuake_STAR_GetUsername();
    char status[128];
    if (username && username[0]) {
        q_snprintf(status, sizeof(status), "Beamed In Avatar: %s", username);
    } else {
        q_strlcpy(status, "Beamed In Avatar: None", sizeof(status));
    }
    /* Draw at bottom-left; label is "Beamed In Avatar:" (not "Beamed In Avatar 2") */
    OQ_DrawStr(cbx, 8, glheight - OQ_PY(24), status);
    if (g_star_beamed_in) {
        char edge_status[96];
        oglib_edge_status_text(&g_edge_status, ogengine_get_edge_capabilities(), edge_status, sizeof(edge_status));
        OQ_DrawStr(cbx, 8, glheight - OQ_PY(36), edge_status);
    }
}

void OQuake_STAR_DrawVersionStatus(cb_context_t* cbx) {
    extern int glwidth, glheight;
    const char* text = "OQUAKE " OQUAKE_VERSION " (BUILD " OQUAKE_BUILD ")";
    int text_w;
    int x;
    int y;

    if (!cbx || glwidth <= 0 || glheight <= 0)
        return;

    text_w = OQ_TEXT_W_CHARS((int)strlen(text));
    x = glwidth - text_w - 8;
    y = glheight - OQ_PY(24);
    if (x < 8)
        x = 8;
    if (y < 8)
        y = 8;
    OQ_DrawStr(cbx, x, y, text);
}

void OQuake_STAR_DrawXpStatus(cb_context_t* cbx) {
    extern int glwidth, glheight;
    int xp = 0;
    int64_t karma = 0;
    char buf[128];
    int x, y;

    if (!cbx || glwidth <= 0 || glheight <= 0)
        return;
    if (realtime < oq_shared_stats_until || !oquake_hud_show_xp.string || !atoi(oquake_hud_show_xp.string))
        return;
    if (!g_star_initialized || !g_star_beamed_in)
        return;
    if (!ogengine_get_avatar_xp(&xp))
        return;

    /* Show XP and karma on the same line: "XP: 1234  Karma: 56" */
    if (ogengine_get_avatar_karma(&karma) && karma != 0)
        q_snprintf(buf, sizeof(buf), "XP: %d  Karma: %lld", xp, (long long)karma);
    else
        q_snprintf(buf, sizeof(buf), "XP: %d", xp);

    /* Top right: same horizontal alignment as version, a bit below top edge */
    x = glwidth - OQ_TEXT_W_CHARS((int)strlen(buf)) * 2 - 8;
    y = OQ_PY(12);
    if (x < 8) x = 8;
    {
        byte gold[4] = {255, 210, 64, 255};
        OQ_DrawStrScale(cbx, (float)x, (float)y, OQ_UI_TEXT_SCALE * 2.0f, buf, gold);
    }
}

void OQuake_STAR_DrawToast(cb_context_t* cbx) {
    extern int glwidth, glheight;
    int len, x, y;

    if (!cbx || glwidth <= 0 || glheight <= 0 || g_oq_toast_frames <= 0 || !g_oq_toast_message[0])
        return;
    len = (int)strlen(g_oq_toast_message);
    if (len <= 0) return;
    x = (glwidth - OQ_TEXT_W_CHARS(len)) / 2;
    if (x < 8) x = 8;
    y = OQ_PY(12);
    OQ_DrawStr(cbx, x, y, g_oq_toast_message);
}

int OQuake_STAR_ShouldUseAnorakFace(void) {
    /* Return live result so the engine always sees current state (e.g. after async beam-in) */
    return g_star_initialized && OQ_ShouldUseAnorakFace();
}

const char* OQuake_STAR_GetUsername(void) {
    if (g_star_initialized && g_star_username[0])
        return g_star_username;
    return NULL;
}

/*=============================================================================
 * OASIS Portal / Teleport — incoming warp from another OGame
 * Call from CL_ParseServerMessage or map-load path (e.g. CL_SignonReply).
 *===========================================================================*/

void OQuake_STAR_CheckIncomingTeleport(void)
{
    char map[256];
    float x = 0, y = 0, z = 64;
    if (!ogengine_poll_teleport_request(map, sizeof(map), &x, &y, &z))
        return;
    oglib_log(OGLIB_LOG_INFO, "OASIS Teleport arrive: map=%s pos=%.0f/%.0f/%.0f", map, x, y, z);
    {
        edict_t *pl = EDICT_NUM(1);
        pl->v.origin[0] = x; pl->v.origin[1] = y; pl->v.origin[2] = z;
        pl->v.velocity[0] = pl->v.velocity[1] = pl->v.velocity[2] = 0;
        SV_LinkEdict(pl, false);
    }
    ogengine_confirm_teleport_arrival();
}
