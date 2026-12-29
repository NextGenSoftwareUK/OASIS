/**
 * ODOOM - OASIS STAR API Integration Implementation
 *
 * Build this file as part of ODOOM (UZDoom) with STAR API from OGEngineClient.
 * Keycard pickups are reported to STAR; door/lock checks can use cross-game inventory.
 * In-game console: "star" command for testing (star version, star inventory, star add, etc.).
 *
 * Minimal hooks: pickups call ogengine_queue_add_item; overlay calls ogengine_get_inventory.
 * All sync, local delta, and background flush are in the C# StarApiClient.
 *
 * BUILD SYNC: BUILD_ODOOM.sh / BUILD ODOOM.bat copies this file to $UZDOOM_SRC/src/ before compiling.
 * Building UZDoom against an old copy here gives wrong STAR/HUD behaviour (toggles, quests) vs what you edited in OASIS.
 */

#include <chrono>
#include "uzdoom_ogengine_integration.h"
#include "ogengine.h"
#include "ogengine_sync.h"
/* C linkage for deliver_result (from star_sync; ensure visible when header is from alternate path). */
extern "C" void ogengine_sync_inventory_deliver_result(ogengine_item_list_t* list, ogengine_result_t result, const char* error_msg);
#include "odoom_branding.h"

#include <cstdlib>
#include <cstdio>
#include <cstring>
#include <cstdarg>
#include <string>
#include <vector>
#include <algorithm>
#include <cctype>
#include <map>
#include <thread>
#include <mutex>

// Windows / MSVC portability
#ifdef _MSC_VER
#  ifndef NOMINMAX
#    define NOMINMAX  // prevent windows.h from defining min/max macros
#  endif
#  define strcasecmp  _stricmp
#  define strncasecmp _strnicmp
#endif
#include <atomic>

/* ODOOM (UZDoom) headers for key detection */
#include "gamedata/a_keys.h"
#include "playsim/actor.h"
#include "playsim/a_pickups.h"
#include "playsim/p_local.h"
#include "gamedata/info.h"
#include "vm.h"
#include "c_dispatch.h"
#include "c_console.h"
#include "c_cvars.h"
#include "m_argv.h"
#include "printf.h"
#include "i_time.h"
#include "g_levellocals.h"
#include "i_interface.h"
#include "playsim/d_player.h"
#include "gi.h"
#include "gametype.h"

#ifndef _WIN32
#include <SDL2/SDL.h>
#if defined(__linux__)
#include <unistd.h>
#elif defined(__APPLE__)
#include <mach-o/dyld.h>
#include <cstdint>
#endif
#endif

#ifdef _WIN32
#include <windows.h>
#include <wincred.h>
#pragma comment(lib, "Credui.lib")
/* Use Windows virtual key codes for ODOOM_GetRawKeyDown(GetAsyncKeyState). */
#define ODOOM_K_UP        VK_UP
#define ODOOM_K_DOWN      VK_DOWN
#define ODOOM_K_LEFT      VK_LEFT
#define ODOOM_K_RIGHT     VK_RIGHT
#define ODOOM_K_RETURN    VK_RETURN
#define ODOOM_K_PAGEUP    VK_PRIOR
#define ODOOM_K_PAGEDOWN  VK_NEXT
#define ODOOM_K_HOME      VK_HOME
#define ODOOM_K_END       VK_END
#define ODOOM_K_BACKSPACE VK_BACK
#else
/* Use engine key codes (GK_*) so code compiles on Linux and macOS. Provided by engine keydef headers. */
#define ODOOM_K_UP        GK_UP
#define ODOOM_K_DOWN      GK_DOWN
#define ODOOM_K_LEFT      GK_LEFT
#define ODOOM_K_RIGHT     GK_RIGHT
#define ODOOM_K_RETURN    GK_RETURN
#if defined(GK_PAGEUP) && defined(GK_PAGEDOWN)
#define ODOOM_K_PAGEUP    GK_PAGEUP
#define ODOOM_K_PAGEDOWN  GK_PAGEDOWN
#elif defined(GK_PGUP) && defined(GK_PGDN)
/* ZDoom-style menu keys (see zdefs.acs: GK_PGUP=2, GK_PGDN=1). */
#define ODOOM_K_PAGEUP    GK_PGUP
#define ODOOM_K_PAGEDOWN  GK_PGDN
#elif defined(GK_PRIOR) && defined(GK_NEXT)
#define ODOOM_K_PAGEUP    GK_PRIOR
#define ODOOM_K_PAGEDOWN  GK_NEXT
#else
/* Match d_gui.h legacy numeric codes used by ODOOM_GetRawKeyDown SDL mapping (PGUP=2, PGDN=1). Never use 0 — GetRawKeyDown(0) does not map to any key. */
#define ODOOM_K_PAGEUP    2
#define ODOOM_K_PAGEDOWN  1
#endif
#define ODOOM_K_HOME      GK_HOME
#define ODOOM_K_END       GK_END
/* Always use d_gui.h ASCII control value 8 for backspace on POSIX. GK_BACKSPACE can differ from 8 on some engine builds, which broke SDL mapping in ODOOM_GetRawKeyDown. */
#define ODOOM_K_BACKSPACE 8
#endif

/* Forward declaration so code before the definition (e.g. ODOOM_SaveJsonConfig) can call StarLogInfo. */
static void StarLogInfo(const char* fmt, ...);

/* Mandatory native exports are linked from the matching OGEngineClient import library. */
#include "oglib.h"
#include "oglib_edge.h"
#include <atomic>

static void oasis_open_url(const char* url);

static ogengine_config_t g_star_config;
static oglib_edge_settings_t g_edge_settings = OGLIB_EDGE_SETTINGS_DEFAULT;
static ogengine_edge_status_t g_edge_status = {};
static bool g_star_restore_pending = false;
static std::atomic<int> g_star_profile_error_pending{0};
CVAR(String, odoom_star_edge_status, "", 0)
CVAR(Bool, odoom_hud_practice, false, CVAR_ARCHIVE | CVAR_GLOBALCONFIG)
CVAR(String, odoom_practice_status, "", 0)
CVAR(String, odoom_cup_status, "", 0)
CVAR(Int, odoom_cup_action, 0, 0)
static int owKills;
static std::chrono::steady_clock::time_point owRunEnd;
static void ODOOM_SetToastMessage(const char* msg);
/** 0 = merge quest progress into local STAR client cache (no GET). 1 = full GET all quests after each progress. From oasisstar.json quest_progress_refresh. */
static int g_odoom_quest_progress_cache_refresh = 0;
static bool g_star_initialized = false;
static bool g_star_client_ready = false;
/** When true, user explicitly beamed out; do not auto re-auth on door/touch until they run "star beamin" again. */
static bool g_star_user_beamed_out = false;
/** Obsolete: was used to avoid calling ogengine_refresh_avatar_xp() twice; now we only call ogengine_refresh_avatar_profile() once on beam-in. */
static bool g_star_refresh_xp_called_this_session = false;
/* Verbose quest list chunk lines go to console only when true; star_api.log still gets full diagnostics from C#. Default on so tracker/quest issues are diagnosable without editing json. */
static bool g_star_debug_logging = true;
static bool g_star_logged_runtime_auth_failure = false;
static bool g_star_logged_missing_auth_config = false;
/** Set true when restore-session path runs; frame pump sets tracker to "Loading..." once CVars are safe. */
static bool g_odoom_pending_loading_tracker = false;
/** Set true when STAR API invokes operation callback with ProfileLoaded success; frame pump then fills tracker from cache (audit: single source of truth for "profile loaded"). */
static std::atomic<bool> g_odoom_profile_loaded_pending{false};
/** Set true when operation_callback(OGENGINE_OP_GET_INVENTORY) fires; frame pump then applies cache to CVars. */
static bool g_odoom_inventory_refresh_pending = false;
/** Set true when an objective was just completed (keycard/console); frame pump refreshes tracker on next frame. */
static bool g_odoom_quest_tracker_needs_refresh = false;
/** Set when C# finishes a quest cache GET after progress/refresh; frame pump re-pushes tracker + detail CVars. */
static bool g_odoom_quests_cache_refresh_pending = false;
static bool g_star_cli_loaded = false;
static std::string g_star_override_username;
static std::string g_star_override_password;
static std::string g_star_override_jwt;
static std::string g_star_override_api_key;
static std::string g_star_override_avatar_id;
static std::string g_star_effective_api_key;
static std::string g_star_effective_avatar_id;
static std::string g_star_effective_username;
static std::string g_star_effective_password;
static const int OGENGINE_PICKUP_OQUAKE_GOLD_KEY = 5005;
static const int OGENGINE_PICKUP_OQUAKE_SILVER_KEY = 5013;
/* OGENGINE_PICKUP_GENERIC_ITEM is from uzdoom_ogengine_integration.h (#define 9001) */
static std::string g_star_pending_item_name;
static std::string g_star_pending_item_desc;
static std::string g_star_pending_item_type;
static int g_star_pending_item_amount = 1;
static bool g_star_has_pending_item = false;
static std::string g_star_last_pickup_name;
static std::string g_star_last_pickup_type;
static std::string g_star_last_pickup_desc;
static bool g_star_has_last_pickup = false;
/** Debounce generic pickups: avoid spamming when standing on health/items at full. Only queue same (name,type) once per 0.5s. */
static std::string g_star_last_generic_key;
static int g_star_last_generic_tic = -99999;
static const int g_star_generic_debounce_ticks = 18;  /* ~0.5s at 35 tics/sec */
/** Player stats before touch: only add to STAR when engine would leave item on floor (did not apply to player). */
static int g_star_pre_touch_health = -1;
static int g_star_pre_touch_armor = -1;
/** When user presses E on a STAR item in inventory, we store name/type/description for the use-item callback to apply Health/Armor. */
static std::string g_star_use_pending_name;
static std::string g_star_use_pending_type;
static std::string g_star_use_pending_description;
/** Deferred apply: set when use-item succeeds; applied at start of next frame. Re-apply for several frames so HUD/status bar sees the update. */
static std::string g_star_deferred_apply_name;
static std::string g_star_deferred_apply_type;
static std::string g_star_deferred_apply_description;
static int g_star_deferred_apply_frames = 0;  /* number of frames left to re-apply (e.g. 3) */
static int g_star_deferred_health_value = -1; /* target health to re-assign on next frames (avoids engine overwrite) */
static int g_star_deferred_armor_value = -1;
static bool g_star_deferred_apply_health = false;
static bool g_star_deferred_apply_armor = false;
static bool g_star_face_suppressed_for_session = false;
/** Single source of truth for status bar face; only set by star face on/off and beam-in/out. */
static bool g_star_show_anorak_face = false;

/* Cross-game beam-in: apply Quake STAR ammo (and weapons) to local player once per session. Maps loaded from oasisstar.json. */
static constexpr int ODOOM_CROSS_PAIR_MAX = 48;
using ODOOMCrossPairs = std::vector<std::pair<std::string, std::string>>;
static ODOOMCrossPairs g_odoom_cross_doom_ammo_to_quake;
static ODOOMCrossPairs g_odoom_cross_quake_ammo_to_doom;
static ODOOMCrossPairs g_odoom_cross_doom_weapon_to_quake;
static ODOOMCrossPairs g_odoom_cross_quake_weapon_to_doom;
static bool g_odoom_cross_game_beam_transfer_done = false;
static int g_odoom_cross_empty_inventory_wait_frames = 0;

/** True when we started async SSO auth so beamin command can show "Authenticating..." instead of "Beam-in failed". */
static bool g_star_async_auth_pending = false;
/** Frames since async auth started; used to show timeout error if callback never fires (e.g. 30 s). */
static int g_star_async_auth_pending_frames = 0;
/** True after we showed timeout once this pending attempt; reset when starting a new async auth. */
static bool g_star_beamin_timeout_was_shown = false;
static bool StarInitialized(void);
CVAR(Bool, oasis_star_anorak_face, false, CVAR_ARCHIVE | CVAR_GLOBALCONFIG)
CVAR(Bool, oasis_star_beam_face, true, CVAR_ARCHIVE | CVAR_GLOBALCONFIG)
CVAR(String, odoom_ogengine_url, "https://star-api.oasisplatform.world/api", CVAR_ARCHIVE | CVAR_GLOBALCONFIG)
CVAR(Int, odoom_oq_monster_yoffset, -50, CVAR_ARCHIVE | CVAR_GLOBALCONFIG)
CVAR(Float, odoom_oq_monster_scale_global, 1.0f, CVAR_ARCHIVE | CVAR_GLOBALCONFIG)
CVAR(Float, odoom_oq_monster_scale_dog, 0.50f, CVAR_ARCHIVE | CVAR_GLOBALCONFIG)
CVAR(Float, odoom_oq_monster_scale_zombie, 0.33f, CVAR_ARCHIVE | CVAR_GLOBALCONFIG)
CVAR(Float, odoom_oq_monster_scale_demon, 1.00f, CVAR_ARCHIVE | CVAR_GLOBALCONFIG)
CVAR(Float, odoom_oq_monster_scale_shambler, 1.00f, CVAR_ARCHIVE | CVAR_GLOBALCONFIG)
CVAR(Float, odoom_oq_monster_scale_grunt, 0.40f, CVAR_ARCHIVE | CVAR_GLOBALCONFIG)
CVAR(Float, odoom_oq_monster_scale_fish, 1.00f, CVAR_ARCHIVE | CVAR_GLOBALCONFIG)
CVAR(Float, odoom_oq_monster_scale_ogre, 1.00f, CVAR_ARCHIVE | CVAR_GLOBALCONFIG)
CVAR(Float, odoom_oq_monster_scale_enforcer, 1.00f, CVAR_ARCHIVE | CVAR_GLOBALCONFIG)
CVAR(Float, odoom_oq_monster_scale_spawn, 1.00f, CVAR_ARCHIVE | CVAR_GLOBALCONFIG)
CVAR(Float, odoom_oq_monster_scale_knight, 0.60f, CVAR_ARCHIVE | CVAR_GLOBALCONFIG)
CVAR(Float, odoom_oq_monster_scale_scrag, 1.00f, CVAR_ARCHIVE | CVAR_GLOBALCONFIG)
CVAR(Float, odoom_oq_monster_scale_shub, 1.00f, CVAR_ARCHIVE | CVAR_GLOBALCONFIG)
CVAR(String, odoom_star_username, "", 0)
/** 1 = show status-bar / HUD "Beamed In" line (engine patch reads this). Toggled from C++ / CCMD in play — not CVAR_GLOBALCONFIG (that blocks writes outside menu in some builds). */
CVAR(Int, odoom_hud_show_beamed, 1, CVAR_ARCHIVE)
/** 1 = show XP text (top right) in ZScript overlay. */
CVAR(Int, odoom_hud_show_xp, 1, CVAR_ARCHIVE)
CVAR(Int, odoom_hub_stats, 0, 0)
/** 1 = show level timer (bottom area). */
CVAR(Int, odoom_hud_show_timer, 1, CVAR_ARCHIVE)
CVAR(String, odoom_oasis_api_url, "https://api.oasisplatform.world", CVAR_ARCHIVE | CVAR_GLOBALCONFIG)
CVAR(String, odoom_star_transport, "remote", CVAR_ARCHIVE | CVAR_GLOBALCONFIG)
CVAR(String, odoom_oasis_dna_path, "", CVAR_ARCHIVE | CVAR_GLOBALCONFIG)
/* Stack (1) = each pickup adds quantity; Unlock (0) = one per type. Ammo always stacks. Shared with OQuake; sigils are OQuake-only. */
CVAR(Int, odoom_star_stack_armor, 1, CVAR_ARCHIVE | CVAR_GLOBALCONFIG)
CVAR(Int, odoom_star_stack_weapons, 1, CVAR_ARCHIVE | CVAR_GLOBALCONFIG)
CVAR(Int, odoom_star_stack_powerups, 1, CVAR_ARCHIVE | CVAR_GLOBALCONFIG)
CVAR(Int, odoom_star_stack_keys, 1, CVAR_ARCHIVE | CVAR_GLOBALCONFIG)
/* Mint NFT when collecting: 1 = on, 0 = off. Not archived so oasisstar.json wins over ini. */
CVAR(Int, odoom_star_mint_weapons, 0, CVAR_GLOBALCONFIG)
CVAR(Int, odoom_star_mint_armor, 0, CVAR_GLOBALCONFIG)
CVAR(Int, odoom_star_mint_powerups, 0, CVAR_GLOBALCONFIG)
CVAR(Int, odoom_star_mint_keys, 0, CVAR_GLOBALCONFIG)
CVAR(String, odoom_star_nft_provider, "SolanaOASIS", CVAR_GLOBALCONFIG)
CVAR(String, odoom_star_send_to_address_after_minting, "", CVAR_GLOBALCONFIG)
/** 1 = always allow pickup (add to STAR inventory and remove from floor even when full); 0 = original Doom (full health/armor = can't pick up). */
CVAR(Int, odoom_star_always_allow_pickup_if_max, 1, CVAR_ARCHIVE | CVAR_GLOBALCONFIG)
/** 1 = always add pickups to STAR even when engine uses them (player gets both); 0 = only add when engine doesn't use (e.g. at max). Same as OQuake. */
CVAR(Int, odoom_star_always_add_items_to_inventory, 0, CVAR_ARCHIVE | CVAR_GLOBALCONFIG)
/** Max health/armor when using items from inventory (e.g. 200). Can set higher if desired. */
CVAR(Int, odoom_star_max_health, 200, CVAR_ARCHIVE | CVAR_GLOBALCONFIG)
CVAR(Int, odoom_star_max_armor, 200, CVAR_ARCHIVE | CVAR_GLOBALCONFIG)
/** 0 = below max: send to STAR inventory only (don't let engine use). 1 = standard. At max: use always_allow_pickup_if_max. Same as OQuake. */
CVAR(Int, odoom_star_use_health_on_pickup, 0, CVAR_ARCHIVE | CVAR_GLOBALCONFIG)
CVAR(Int, odoom_star_use_armor_on_pickup, 0, CVAR_ARCHIVE | CVAR_GLOBALCONFIG)
CVAR(Int, odoom_star_use_powerup_on_pickup, 0, CVAR_ARCHIVE | CVAR_GLOBALCONFIG)

/** Per-monster mint flag: 1 = mint NFT when killed, 0 = off. Keys = normalized config key (e.g. odoom_zombieman, oquake_ogre). */
static std::map<std::string, int> g_odoom_mint_monster_flags;
/** UZDoom runs Doom, Heretic, Hexen and Strife: report the game actually loaded so
 *  OHeretic/OHexen/OStrife show up as their own game in OASIS (like ODOOM/OQUAKE). */
static const char* ODOOM_GameSource(void) {
	if (gameinfo.gametype & GAME_Heretic) return "OHERETIC";
	if (gameinfo.gametype & GAME_Hexen) return "OHEXEN";
	if (gameinfo.gametype & GAME_Strife) return "OSTRIFE";
	return "ODOOM";
}

struct ODOOM_MonsterEntry { const char* engineName; const char* configKey; const char* displayName; int xp; int isBoss; };
/** Engine class name, config key, display name (no (ODOOM) prefix; shown elsewhere), XP on kill, isBoss. See Docs/MONSTER_XP_TABLE.md. */
static const ODOOM_MonsterEntry ODOOM_MONSTERS[] = {
	{ "ZombieMan",           "odoom_zombieman",           "ZombieMan",        10, 0 },
	{ "ShotgunGuy",          "odoom_shotgunguy",          "ShotgunGuy",       15, 0 },
	{ "ChaingunGuy",         "odoom_chaingunguy",         "ChaingunGuy",      15, 0 },
	{ "Demon",               "odoom_demon",               "Demon",           25, 0 },
	{ "Spectre",             "odoom_spectre",             "Spectre",         30, 0 },
	{ "DoomImp",             "odoom_doomimp",             "DoomImp",        20, 0 },
	{ "Imp",                 "odoom_imp",                 "Imp",            20, 0 },
	{ "Cacodemon",           "odoom_cacodemon",           "Cacodemon",      50, 0 },
	{ "BaronOfHell",         "odoom_baronofhell",         "BaronOfHell",    150, 1 },
	{ "HellKnight",          "odoom_hellknight",          "HellKnight",     80, 0 },
	{ "LostSoul",            "odoom_lostsoul",             "LostSoul",       10, 0 },
	{ "PainElemental",       "odoom_painelemental",       "PainElemental",  45, 0 },
	{ "Revenant",            "odoom_revenant",            "Revenant",      60, 0 },
	{ "Mancubus",            "odoom_mancubus",            "Mancubus",      90, 0 },
	{ "Arachnotron",         "odoom_arachnotron",         "Arachnotron",     80, 0 },
	{ "Archvile",            "odoom_archvile",             "Archvile",     120, 0 },
	{ "SpiderMastermind",    "odoom_spidermastermind",    "SpiderMastermind", 800, 1 },
	{ "Cyberdemon",          "odoom_cyberdemon",          "Cyberdemon",   1000, 1 },
	/* OQ* entries: display names match Quake canonical names so inventory is consistent across games (per-game stacking via (ODOOM)/(OQUAKE) in name). */
	/* Heretic (OHERETIC) — UZDoom class names */
	{ "HereticImp"          , "oheretic_gargoyle"           , "Gargoyle"            ,   10, 0 },
	{ "HereticImpLeader"    , "oheretic_fire_gargoyle"      , "Fire Gargoyle"       ,   20, 0 },
	{ "Mummy"               , "oheretic_golem"              , "Golem"               ,   15, 0 },
	{ "MummyGhost"          , "oheretic_golem_ghost"        , "Golem Ghost"         ,   15, 0 },
	{ "MummyLeader"         , "oheretic_nitrogolem"         , "Nitrogolem"          ,   20, 0 },
	{ "MummyLeaderGhost"    , "oheretic_nitrogolem_ghost"   , "Nitrogolem Ghost"    ,   20, 0 },
	{ "Knight"              , "oheretic_undead_warrior"     , "Undead Warrior"      ,   25, 0 },
	{ "KnightGhost"         , "oheretic_undead_ghost"       , "Undead Warrior Ghost",   25, 0 },
	{ "Wizard"              , "oheretic_disciple"           , "Disciple of D'Sparil",   30, 0 },
	{ "Beast"               , "oheretic_weredragon"         , "Weredragon"          ,   40, 0 },
	{ "Clink"               , "oheretic_sabreclaw"          , "Sabreclaw"           ,   25, 0 },
	{ "Snake"               , "oheretic_ophidian"           , "Ophidian"            ,   50, 0 },
	{ "Ironlich"            , "oheretic_iron_lich"          , "Iron Lich"           ,  120, 1 },
	{ "Minotaur"            , "oheretic_maulotaur"          , "Maulotaur"           ,  200, 1 },
	{ "Sorcerer1"           , "oheretic_dsparil"            , "D'Sparil"            ,  400, 1 },
	{ "Sorcerer2"           , "oheretic_dsparil_unmounted"  , "D'Sparil (unmounted)",  400, 1 },
	/* Hexen (OHEXEN) */
	{ "Ettin"               , "ohexen_ettin"                , "Ettin"               ,   25, 0 },
	{ "Centaur"             , "ohexen_centaur"              , "Centaur"             ,   30, 0 },
	{ "CentaurLeader"       , "ohexen_slaughtaur"           , "Slaughtaur"          ,   40, 0 },
	{ "FireDemon"           , "ohexen_afrit"                , "Afrit"               ,   35, 0 },
	{ "IceGuy"              , "ohexen_wendigo"              , "Wendigo"             ,   40, 0 },
	{ "Serpent"             , "ohexen_stalker"              , "Stalker"             ,   20, 0 },
	{ "SerpentLeader"       , "ohexen_stalker_boss"         , "Stalker Boss"        ,   50, 0 },
	{ "Demon1"              , "ohexen_chaos_serpent"        , "Chaos Serpent"       ,   45, 0 },
	{ "Demon2"              , "ohexen_chaos_serpent_brown"  , "Chaos Serpent (brown)",   45, 0 },
	{ "Bishop"              , "ohexen_dark_bishop"          , "Dark Bishop"         ,  120, 0 },
	{ "Wraith"              , "ohexen_reiver"               , "Reiver"              ,   20, 0 },
	{ "WraithBuried"        , "ohexen_reiver_buried"        , "Reiver (buried)"     ,   20, 0 },
	{ "Dragon"              , "ohexen_death_wyvern"         , "Death Wyvern"        ,  300, 1 },
	{ "ClericBoss"          , "ohexen_traductus"            , "Traductus"           ,  250, 1 },
	{ "FighterBoss"         , "ohexen_zedek"                , "Zedek"               ,  250, 1 },
	{ "MageBoss"            , "ohexen_menelkir"             , "Menelkir"            ,  250, 1 },
	{ "Heresiarch"          , "ohexen_heresiarch"           , "Heresiarch"          ,  350, 1 },
	{ "Korax"               , "ohexen_korax"                , "Korax"               ,  400, 1 },
	/* Strife (OSTRIFE) */
	{ "Acolyte"             , "ostrife_acolyte"             , "Acolyte"             ,   15, 0 },
	{ "AcolyteTan"          , "ostrife_acolyte_tan"         , "Acolyte"             ,   15, 0 },
	{ "AcolyteRed"          , "ostrife_acolyte_red"         , "Acolyte"             ,   15, 0 },
	{ "AcolyteRust"         , "ostrife_acolyte_rust"        , "Acolyte"             ,   15, 0 },
	{ "AcolyteGray"         , "ostrife_acolyte_gray"        , "Acolyte"             ,   15, 0 },
	{ "AcolyteDGreen"       , "ostrife_acolyte_dgreen"      , "Acolyte"             ,   15, 0 },
	{ "AcolyteGold"         , "ostrife_acolyte_gold"        , "Acolyte"             ,   15, 0 },
	{ "AcolyteLGreen"       , "ostrife_acolyte_lgreen"      , "Acolyte"             ,   15, 0 },
	{ "AcolyteBlue"         , "ostrife_acolyte_blue"        , "Acolyte"             ,   15, 0 },
	{ "AcolyteShadow"       , "ostrife_acolyte_shadow"      , "Shadow Acolyte"      ,   20, 0 },
	{ "Templar"             , "ostrife_templar"             , "Templar"             ,   30, 0 },
	{ "Stalker"             , "ostrife_stalker"             , "Stalker"             ,   20, 0 },
	{ "Reaver"              , "ostrife_reaver"              , "Reaver"              ,   30, 0 },
	{ "Crusader"            , "ostrife_crusader"            , "Crusader"            ,   60, 0 },
	{ "Sentinel"            , "ostrife_sentinel"            , "Sentinel"            ,   20, 0 },
	{ "Inquisitor"          , "ostrife_inquisitor"          , "Inquisitor"          ,  150, 1 },
	{ "StrifeBishop"        , "ostrife_bishop"              , "Bishop"              ,  120, 1 },
	{ "Programmer"          , "ostrife_programmer"          , "Programmer"          ,  300, 1 },
	{ "Loremaster"          , "ostrife_loremaster"          , "Loremaster"          ,  300, 1 },
	{ "AlienSpectre1"       , "ostrife_spectre1"            , "Spectre"             ,  200, 1 },
	{ "AlienSpectre2"       , "ostrife_spectre2"            , "Spectre"             ,  200, 1 },
	{ "AlienSpectre3"       , "ostrife_spectre3"            , "Spectre"             ,  200, 1 },
	{ "AlienSpectre4"       , "ostrife_spectre4"            , "Spectre"             ,  200, 1 },
	{ "AlienSpectre5"       , "ostrife_spectre5"            , "Spectre"             ,  200, 1 },
	{ "EntityBoss"          , "ostrife_entity"              , "The Entity"          ,  500, 1 },
	{ "OQMonsterDog",        "oquake_dog",                "Rottweiler",     15, 0 },
	{ "OQMonsterZombie",     "oquake_zombie",             "Zombie",         20, 0 },
	{ "OQMonsterDemon",      "oquake_demon",              "Fiend",          40, 0 },
	{ "OQMonsterShambler",   "oquake_shambler",           "Shambler",      200, 1 },
	{ "OQMonsterGrunt",      "oquake_grunt",              "Grunt",          25, 0 },
	{ "OQMonsterFish",       "oquake_fish",               "Rotfish",        30, 0 },
	{ "OQMonsterOgre",       "oquake_ogre",               "Ogre",           70, 0 },
	{ "OQMonsterEnforcer",   "oquake_enforcer",           "Enforcer",       60, 0 },
	{ "OQMonsterSpawn",      "oquake_spawn",              "Spawn",         100, 0 },
	{ "OQMonsterKnight",     "oquake_knight",             "Knight",         80, 0 },
	{ "OQMonsterScrag",      "oquake_scrag",              "Scrag",          60, 0 },
	{ "OQMonsterShub",       "oquake_shub",               "Shub-Niggurath", 500, 1 },
	{ nullptr, nullptr, nullptr, 0, 0 }
};

/* Config: ODOOM stores STAR options in the engine config. Typical path: Documents\\My Games\\UZDoom
 * (or OneDrive\\Documents\\My Games\\UZDoom) - ini file there is written on exit. STAR cvars use
 * CVAR_ARCHIVE so they should appear in that ini; if not visible, use oasisstar.json (loaded/saved
 * when found) for parity with OQuake and cross-game config sharing. */
static std::string g_odoom_json_config_path;
/** Frames until we re-apply oasisstar.json so mint etc. override ini. Set in Init when json loaded. */
static int g_odoom_reapply_json_frames = -1;
/** Persisted session for restore on next launch (loaded/saved from oasisstar.json). JWT not logged. */
static char g_odoom_saved_username[128] = {};
static char g_odoom_saved_jwt[2048] = {};
static char g_odoom_saved_refresh_token[2048] = {};

/** When init (e.g. ogengine_init) has failed, we skip retrying until user runs beamin again to avoid spamming "couldn't find the host". */
static bool g_star_init_failed_this_session = false;

/** Frames since beam-in (or STAR became initialized). Used to avoid consuming key when opening door for a short time after beam-in. */
static int g_star_frames_since_beamin = 99999;
/** Always consume key when opening door (was 300-frame grace after beam-in; now 0 so key is used and HUD updates). */
static const int STAR_DOOR_CONSUME_GRACE_FRAMES = 0;
/** Set true in OnAuthDone when beam-in succeeds; next frame we refresh gold/silver key CVars once so they appear with Doom keycards. */
static bool g_star_just_beamed_in = false;

/* Inventory overlay: when open, temporarily clear key bindings (OQuake-style) so arrows/keys only drive the popup.
 * We read raw key state here and set odoom_key_* CVars so ZScript can drive selection/use/send/tabs. */
static bool g_odoom_inventory_bindings_captured = false;

/* Send popup (OQuake-style): text input buffer for username/clan name */
static const int ODOOM_SEND_INPUT_MAX = 64;
static std::string g_odoom_send_input_buffer;
static bool g_odoom_send_key_was_down[256];
static bool g_odoom_send_popup_was_open = false;
/* Last send item name/qty so we can update local cache on success without hitting the API */
static std::string g_odoom_last_sent_item_name;
static int g_odoom_last_sent_qty = 0;

static void StarApplyBeamFacePreference(void);

/*-----------------------------------------------------------------------------
 * OASIS STAR Config - oasisstar.json (parity with OQuake)
 *-----------------------------------------------------------------------------*/
static bool ODOOM_FindConfigFile(const char* filename, std::string& out_path) {
	FILE* test = fopen(filename, "r");
	if (test) { fclose(test); out_path = filename; return true; }
	const char* locations[] = { "build/", "../build/", "OASIS Omniverse/ODOOM/build/", nullptr };
	for (int i = 0; locations[i]; i++) {
		char buf[512];
		snprintf(buf, sizeof(buf), "%s%s", locations[i], filename);
		test = fopen(buf, "r");
		if (test) { fclose(test); out_path = buf; return true; }
	}
#ifdef _WIN32
	char exe_path[MAX_PATH] = {0};
	if (GetModuleFileNameA(nullptr, exe_path, sizeof(exe_path))) {
		std::string exe_dir(exe_path);
		size_t last = exe_dir.find_last_of("\\/");
		if (last != std::string::npos) {
			exe_dir.resize(last);
			out_path = exe_dir + "\\"; out_path += filename;
			test = fopen(out_path.c_str(), "r");
			if (test) { fclose(test); return true; }
			out_path = exe_dir + "\\build\\"; out_path += filename;
			test = fopen(out_path.c_str(), "r");
			if (test) { fclose(test); return true; }
		}
	}
#endif
	return false;
}

static bool ODOOM_ExtractJsonValue(const char* json, const char* key, char* value, int maxlen) {
	return oglib_json_extract(json, key, value, maxlen) != 0;
}

static std::string ODOOM_TrimAscii(const std::string& s) {
	size_t a = 0;
	size_t b = s.size();
	while (a < b && std::isspace(static_cast<unsigned char>(s[a]))) a++;
	while (b > a && std::isspace(static_cast<unsigned char>(s[b - 1]))) b--;
	return s.substr(a, b - a);
}

static void ODOOM_CrossGameInitDefaults(void) {
	g_odoom_cross_doom_ammo_to_quake = {
		{"Bullets", "Nails"}, {"Shells", "Shells"}, {"Rockets", "Rockets"}, {"Cells", "Cells"}
	};
	g_odoom_cross_quake_ammo_to_doom = {
		{"Nails", "Bullets"}, {"Shells", "Shells"}, {"Rockets", "Rockets"}, {"Cells", "Cells"}
	};
	g_odoom_cross_doom_weapon_to_quake = {
		{"Chaingun", "Nailgun"}, {"Shotgun", "Shotgun"}, {"BFG9000", "Lightning Gun"},
		{"Plasma Rifle", "Super Nailgun"}, {"Rocket Launcher", "Rocket Launcher"}, {"Super Shotgun", "Super Shotgun"}
	};
	g_odoom_cross_quake_weapon_to_doom = {
		{"Nailgun", "Chaingun"}, {"Shotgun", "Shotgun"}, {"Super Nailgun", "PlasmaRifle"},
		{"Lightning Gun", "BFG9000"}, {"Grenade Launcher", "PlasmaRifle"}, {"Rocket Launcher", "RocketLauncher"},
		{"Super Shotgun", "SuperShotgun"}
	};
}

static void ODOOM_ParseCrossGamePairList(const char* list, ODOOMCrossPairs* out) {
	if (!out) return;
	out->clear();
	if (!list || !list[0]) return;
	std::string L(list);
	size_t pos = 0;
	while (pos < L.size() && out->size() < (size_t)ODOOM_CROSS_PAIR_MAX) {
		size_t comma = L.find(',', pos);
		std::string seg = ODOOM_TrimAscii(L.substr(pos, comma == std::string::npos ? std::string::npos : comma - pos));
		if (!seg.empty()) {
			size_t eq = seg.find('=');
			if (eq != std::string::npos) {
				std::string k = ODOOM_TrimAscii(seg.substr(0, eq));
				std::string v = ODOOM_TrimAscii(seg.substr(eq + 1));
				if (!k.empty() && !v.empty())
					out->emplace_back(std::move(k), std::move(v));
			}
		}
		if (comma == std::string::npos) break;
		pos = comma + 1;
	}
}

static const char* ODOOM_CrossMapLookup(const ODOOMCrossPairs& m, const char* key) {
	if (!key || !key[0]) return nullptr;
	for (const auto& p : m) {
#ifdef _WIN32
		if (_stricmp(p.first.c_str(), key) == 0)
#else
		if (strcasecmp(p.first.c_str(), key) == 0)
#endif
			return p.second.c_str();
	}
	return nullptr;
}

static bool ODOOM_ItemGameSourceIsQuake(const char* gs) {
	if (!gs || !gs[0]) return false;
	std::string g(gs);
	for (auto& c : g) c = static_cast<char>(std::tolower(static_cast<unsigned char>(c)));
	return g.find("quake") != std::string::npos || g == "oquake";
}

static std::string ODOOM_StripStarStorageGameSuffix(const std::string& name) {
	static const char* suf[] = {" (ODOOM)", " (OQUAKE)", " (QUAKE)"};
	for (const char* s : suf) {
		size_t n = strlen(s);
		if (name.size() >= n && !strcasecmp(name.c_str() + name.size() - n, s))
			return name.substr(0, name.size() - n);
	}
	return name;
}

static void ODOOM_ReloadCrossGameMapsFromJson(const char* json) {
	char mapbuf[4096];
	if (!json) return;
	ODOOM_CrossGameInitDefaults();
	if (ODOOM_ExtractJsonValue(json, "cross_game_doom_ammo_to_quake", mapbuf, (int)sizeof(mapbuf)) && mapbuf[0])
		ODOOM_ParseCrossGamePairList(mapbuf, &g_odoom_cross_doom_ammo_to_quake);
	if (ODOOM_ExtractJsonValue(json, "cross_game_quake_ammo_to_doom", mapbuf, (int)sizeof(mapbuf)) && mapbuf[0])
		ODOOM_ParseCrossGamePairList(mapbuf, &g_odoom_cross_quake_ammo_to_doom);
	if (ODOOM_ExtractJsonValue(json, "cross_game_doom_weapon_to_quake", mapbuf, (int)sizeof(mapbuf)) && mapbuf[0])
		ODOOM_ParseCrossGamePairList(mapbuf, &g_odoom_cross_doom_weapon_to_quake);
	if (ODOOM_ExtractJsonValue(json, "cross_game_quake_weapon_to_doom", mapbuf, (int)sizeof(mapbuf)) && mapbuf[0])
		ODOOM_ParseCrossGamePairList(mapbuf, &g_odoom_cross_quake_weapon_to_doom);
}

static void ODOOM_ResetCrossGameBeamTransferState(void) {
	g_odoom_cross_game_beam_transfer_done = false;
	g_odoom_cross_empty_inventory_wait_frames = 0;
}

static bool ODOOM_InDeathmatch(void) {
	FBaseCVar* d = FindCVar("deathmatch", nullptr);
	return d && d->GetRealType() == CVAR_Int && d->GetGenericRep(CVAR_Int).Int != 0;
}

static void ODOOM_ApplyCrossGameAmmo(player_t* player, const char* logicalDoomAmmo, int delta) {
	if (!player || !player->mo || delta <= 0 || !logicalDoomAmmo || !logicalDoomAmmo[0]) return;
	const char* invClass = nullptr;
	if (!strcasecmp(logicalDoomAmmo, "Bullets")) invClass = "Clip";
	else if (!strcasecmp(logicalDoomAmmo, "Shells")) invClass = "Shell";
	else if (!strcasecmp(logicalDoomAmmo, "Rockets")) invClass = "RocketAmmo";
	else if (!strcasecmp(logicalDoomAmmo, "Cells")) invClass = "Cell";
	if (!invClass) return;
	FName fn(invClass);
	AActor* a = player->mo->FindInventory(fn, true);
	if (!a) {
		/* Deathmatch: console `give` often requires sv_cheats; still try — if it fails, direct Amount add runs only when inventory exists after pickup. */
		FString cmd;
		cmd.Format("give %s", invClass);
		C_DoCommand(cmd.GetChars());
		a = player->mo->FindInventory(fn, true);
	}
	if (!a) {
		if (ODOOM_InDeathmatch() && g_star_debug_logging)
			Printf(PRINT_HIGH, "[STAR] Cross-game ammo: no %s inventory yet; `give %s` did not apply (deathmatch/cheats). Pick up ammo once or enable sv_cheats.\n", invClass, invClass);
		return;
	}
	int& amount = a->IntVar(FName("Amount"));
	int maxAmt = a->IntVar(FName("MaxAmount"));
	int newv = amount + delta;
	if (maxAmt > 0 && newv > maxAmt) newv = maxAmt;
	amount = newv;
}

static void ODOOM_GiveWeaponClassIfMissing(player_t* player, const char* className) {
	if (!player || !player->mo || !className || !className[0]) return;
	FName fn(className);
	if (player->mo->FindInventory(fn, true)) return;
	FString cmd;
	cmd.Format("give %s", className);
	C_DoCommand(cmd.GetChars());
	if (!player->mo->FindInventory(fn, true) && ODOOM_InDeathmatch() && g_star_debug_logging)
		Printf(PRINT_HIGH, "[STAR] Cross-game weapon: `give %s` did not apply (deathmatch / netgame may block cheats).\n", className);
}

/** Returns true if this frame applied Quake-sourced ammo or weapons (caller may refresh HUD). */
static bool ODOOM_TryApplyCrossGameBeamInTransfers(void) {
	if (!g_star_initialized) return false;
	FLevelLocals* level = primaryLevel;
	player_t* player = level ? level->GetConsolePlayer() : nullptr;
	if (!player || !player->mo) return false;
	if (g_odoom_cross_game_beam_transfer_done) return false;
	if (g_odoom_cross_quake_ammo_to_doom.empty())
		ODOOM_CrossGameInitDefaults();
	ogengine_item_list_t* list = nullptr;
	if (ogengine_get_inventory(&list) != OGENGINE_SUCCESS || !list) return false;
	if (list->count == 0) {
		g_odoom_cross_empty_inventory_wait_frames++;
		ogengine_free_item_list(list);
		if (g_odoom_cross_empty_inventory_wait_frames < 300) return false;
		g_odoom_cross_game_beam_transfer_done = true;
		g_odoom_cross_empty_inventory_wait_frames = 0;
		return false;
	}
	g_odoom_cross_empty_inventory_wait_frames = 0;
	bool applied = false;
	for (size_t i = 0; i < list->count; i++) {
		const char* gs = list->items[i].game_source;
		const char* rawName = list->items[i].name;
		const char* itype = list->items[i].item_type;
		if (!ODOOM_ItemGameSourceIsQuake(gs)) continue;
		if (!rawName || !itype) continue;
		std::string base = ODOOM_StripStarStorageGameSuffix(std::string(rawName));
		int qty = list->items[i].quantity;
		if (qty <= 0) qty = 1;
		if (strstr(itype, "Ammo") != nullptr || strstr(itype, "ammo") != nullptr) {
			const char* toLogical = ODOOM_CrossMapLookup(g_odoom_cross_quake_ammo_to_doom, base.c_str());
			if (!toLogical) continue;
			ODOOM_ApplyCrossGameAmmo(player, toLogical, qty);
			applied = true;
			if (g_star_debug_logging)
				Printf(PRINT_HIGH, "[STAR] Cross-game beam-in: +%d %s (from Quake \"%s\") -> Doom %s\n", qty, base.c_str(), rawName, toLogical);
		} else if (strstr(itype, "Weapon") != nullptr || strstr(itype, "weapon") != nullptr) {
			const char* zclass = ODOOM_CrossMapLookup(g_odoom_cross_quake_weapon_to_doom, base.c_str());
			if (!zclass) continue;
			ODOOM_GiveWeaponClassIfMissing(player, zclass);
			applied = true;
			if (g_star_debug_logging)
				Printf(PRINT_HIGH, "[STAR] Cross-game beam-in: weapon %s -> give %s\n", base.c_str(), zclass);
		}
	}
	g_odoom_cross_game_beam_transfer_done = true;
	ogengine_free_item_list(list);
	return applied;
}

static bool ODOOM_LoadJsonConfig(const char* json_path) {
	FILE* f = fopen(json_path, "r");
	if (!f) return false;
	char json[32768] = {0};
	size_t len = fread(json, 1, sizeof(json) - 1, f);
	if (len == sizeof(json) - 1 && fgetc(f) != EOF) {
		fclose(f);
		StarLogInfo("ODOOM: oasisstar.json exceeds the supported 32 KiB configuration size.");
		return false;
	}
	fclose(f);
	if (len == 0) return false;
	json[len] = '\0';
	oglib_edge_load_json(&g_edge_settings, json);
	bool loaded = false;
	char value[256];
	if (ODOOM_ExtractJsonValue(json, "ogengine_url", value, (int)sizeof(value))) {
		odoom_ogengine_url = value;
		loaded = true;
	}
	if (ODOOM_ExtractJsonValue(json, "oasis_api_url", value, (int)sizeof(value))) {
		odoom_oasis_api_url = value;
		loaded = true;
	}
	if (ODOOM_ExtractJsonValue(json, "star_transport", value, (int)sizeof(value))) {
		odoom_star_transport = value;
		loaded = true;
	}
	if (ODOOM_ExtractJsonValue(json, "oasis_dna_path", value, (int)sizeof(value))) {
		odoom_oasis_dna_path = value;
		loaded = true;
	}
	if (ODOOM_ExtractJsonValue(json, "beam_face", value, (int)sizeof(value))) {
		oasis_star_beam_face = (atoi(value) != 0);
		loaded = true;
	}
	if (ODOOM_ExtractJsonValue(json, "star_debug", value, (int)sizeof(value))) {
		g_star_debug_logging = (atoi(value) != 0);
		loaded = true;
	}
	if (ODOOM_ExtractJsonValue(json, "stack_armor", value, (int)sizeof(value))) {
		odoom_star_stack_armor = (atoi(value) != 0) ? 1 : 0;
		loaded = true;
	}
	if (ODOOM_ExtractJsonValue(json, "stack_weapons", value, (int)sizeof(value))) {
		odoom_star_stack_weapons = (atoi(value) != 0) ? 1 : 0;
		loaded = true;
	}
	if (ODOOM_ExtractJsonValue(json, "stack_powerups", value, (int)sizeof(value))) {
		odoom_star_stack_powerups = (atoi(value) != 0) ? 1 : 0;
		loaded = true;
	}
	if (ODOOM_ExtractJsonValue(json, "stack_keys", value, (int)sizeof(value))) {
		odoom_star_stack_keys = (atoi(value) != 0) ? 1 : 0;
		loaded = true;
	}
	if (ODOOM_ExtractJsonValue(json, "mint_weapons", value, (int)sizeof(value))) {
		odoom_star_mint_weapons = (atoi(value) != 0) ? 1 : 0;
		loaded = true;
	}
	if (ODOOM_ExtractJsonValue(json, "mint_armor", value, (int)sizeof(value))) {
		odoom_star_mint_armor = (atoi(value) != 0) ? 1 : 0;
		loaded = true;
	}
	if (ODOOM_ExtractJsonValue(json, "mint_powerups", value, (int)sizeof(value))) {
		odoom_star_mint_powerups = (atoi(value) != 0) ? 1 : 0;
		loaded = true;
	}
	if (ODOOM_ExtractJsonValue(json, "mint_keys", value, (int)sizeof(value))) {
		odoom_star_mint_keys = (atoi(value) != 0) ? 1 : 0;
		loaded = true;
	}
	if (ODOOM_ExtractJsonValue(json, "nft_provider", value, (int)sizeof(value))) {
		odoom_star_nft_provider = value;
		loaded = true;
	}
	if (ODOOM_ExtractJsonValue(json, "send_to_address_after_minting", value, (int)sizeof(value))) {
		odoom_star_send_to_address_after_minting = value;
		loaded = true;
	}
	if (ODOOM_ExtractJsonValue(json, "always_allow_pickup_if_max", value, (int)sizeof(value))) {
		odoom_star_always_allow_pickup_if_max = (atoi(value) != 0) ? 1 : 0;
		loaded = true;
	}
	if (ODOOM_ExtractJsonValue(json, "always_add_items_to_inventory", value, (int)sizeof(value))) {
		odoom_star_always_add_items_to_inventory = (atoi(value) != 0) ? 1 : 0;
		loaded = true;
	}
	if (ODOOM_ExtractJsonValue(json, "max_health", value, (int)sizeof(value))) {
		int v = atoi(value);
		odoom_star_max_health = (v > 0) ? v : 200;
		loaded = true;
	}
	if (ODOOM_ExtractJsonValue(json, "max_armor", value, (int)sizeof(value))) {
		int v = atoi(value);
		odoom_star_max_armor = (v > 0) ? v : 200;
		loaded = true;
	}
	if (ODOOM_ExtractJsonValue(json, "use_health_on_pickup", value, (int)sizeof(value))) {
		odoom_star_use_health_on_pickup = (atoi(value) != 0) ? 1 : 0;
		loaded = true;
	}
	if (ODOOM_ExtractJsonValue(json, "use_armor_on_pickup", value, (int)sizeof(value))) {
		odoom_star_use_armor_on_pickup = (atoi(value) != 0) ? 1 : 0;
		loaded = true;
	}
	if (ODOOM_ExtractJsonValue(json, "use_powerup_on_pickup", value, (int)sizeof(value))) {
		odoom_star_use_powerup_on_pickup = (atoi(value) != 0) ? 1 : 0;
		loaded = true;
	}
	if (ODOOM_ExtractJsonValue(json, "quest_progress_refresh", value, (int)sizeof(value)) && value[0]) {
		if (!strcasecmp(value, "server") || !strcasecmp(value, "full") || atoi(value) == 1)
			g_odoom_quest_progress_cache_refresh = 1;
		else
			g_odoom_quest_progress_cache_refresh = 0;
		loaded = true;
	}
	/* Per-monster mint: mint_monster_odoom_zombieman, mint_monster_oquake_ogre, etc. Default 1 if key missing. */
	for (int i = 0; ODOOM_MONSTERS[i].engineName; i++) {
		char key[128];
		std::snprintf(key, sizeof(key), "mint_monster_%s", ODOOM_MONSTERS[i].configKey);
		if (ODOOM_ExtractJsonValue(json, key, value, (int)sizeof(value)))
			g_odoom_mint_monster_flags[ODOOM_MONSTERS[i].configKey] = (atoi(value) != 0) ? 1 : 0;
		else
			g_odoom_mint_monster_flags[ODOOM_MONSTERS[i].configKey] = 1;  /* default 1 */
		loaded = true;
	}
	/* Persisted session for autologin (beamedin_avatar + jwt_token). Fallback to old keys for compatibility. */
	if (((ODOOM_ExtractJsonValue(json, "beamedin_avatar", value, (int)sizeof(value)) || ODOOM_ExtractJsonValue(json, "saved_username", value, (int)sizeof(value))) && value[0])) {
		std::strncpy(g_odoom_saved_username, value, sizeof(g_odoom_saved_username) - 1);
		g_odoom_saved_username[sizeof(g_odoom_saved_username) - 1] = '\0';
		loaded = true;
	}
	{
		char value_jwt[2048];
		value_jwt[0] = '\0';
		if ((ODOOM_ExtractJsonValue(json, "jwt_token", value_jwt, (int)sizeof(value_jwt)) || ODOOM_ExtractJsonValue(json, "saved_jwt", value_jwt, (int)sizeof(value_jwt))) && value_jwt[0]) {
			std::strncpy(g_odoom_saved_jwt, value_jwt, sizeof(g_odoom_saved_jwt) - 1);
			g_odoom_saved_jwt[sizeof(g_odoom_saved_jwt) - 1] = '\0';
			loaded = true;
		}
	}
	{
		char value_refresh[2048];
		value_refresh[0] = '\0';
		if (ODOOM_ExtractJsonValue(json, "refresh_token", value_refresh, (int)sizeof(value_refresh)) && value_refresh[0]) {
			std::strncpy(g_odoom_saved_refresh_token, value_refresh, sizeof(g_odoom_saved_refresh_token) - 1);
			g_odoom_saved_refresh_token[sizeof(g_odoom_saved_refresh_token) - 1] = '\0';
			loaded = true;
		}
	}
	if (loaded) {
		/* Apply mint and nft_provider to engine cvars so they persist (ini may have loaded 0 before this). */
		UCVarValue u;
		FBaseCVar* v = nullptr;
		u.Int = odoom_star_mint_weapons ? 1 : 0; v = FindCVar("odoom_star_mint_weapons", nullptr); if (v && v->GetRealType() == CVAR_Int) v->SetGenericRep(u, CVAR_Int);
		u.Int = odoom_star_mint_armor ? 1 : 0; v = FindCVar("odoom_star_mint_armor", nullptr); if (v && v->GetRealType() == CVAR_Int) v->SetGenericRep(u, CVAR_Int);
		u.Int = odoom_star_mint_powerups ? 1 : 0; v = FindCVar("odoom_star_mint_powerups", nullptr); if (v && v->GetRealType() == CVAR_Int) v->SetGenericRep(u, CVAR_Int);
		u.Int = odoom_star_mint_keys ? 1 : 0; v = FindCVar("odoom_star_mint_keys", nullptr); if (v && v->GetRealType() == CVAR_Int) v->SetGenericRep(u, CVAR_Int);
		v = FindCVar("odoom_star_nft_provider", nullptr);
		if (v && v->GetRealType() == CVAR_String) {
			UCVarValue vs; vs.String = (char*)(const char*)odoom_star_nft_provider;
			v->SetGenericRep(vs, CVAR_String);
		}
		v = FindCVar("odoom_star_send_to_address_after_minting", nullptr);
		if (v && v->GetRealType() == CVAR_String) {
			UCVarValue vs; vs.String = (char*)(const char*)odoom_star_send_to_address_after_minting;
			v->SetGenericRep(vs, CVAR_String);
		}
		u.Int = odoom_star_always_add_items_to_inventory ? 1 : 0; v = FindCVar("odoom_star_always_add_items_to_inventory", nullptr); if (v && v->GetRealType() == CVAR_Int) v->SetGenericRep(u, CVAR_Int);
		u.Int = odoom_star_max_health; v = FindCVar("odoom_star_max_health", nullptr); if (v && v->GetRealType() == CVAR_Int) v->SetGenericRep(u, CVAR_Int);
		u.Int = odoom_star_max_armor; v = FindCVar("odoom_star_max_armor", nullptr); if (v && v->GetRealType() == CVAR_Int) v->SetGenericRep(u, CVAR_Int);
		u.Int = odoom_star_use_health_on_pickup ? 1 : 0; v = FindCVar("odoom_star_use_health_on_pickup", nullptr); if (v && v->GetRealType() == CVAR_Int) v->SetGenericRep(u, CVAR_Int);
		u.Int = odoom_star_use_armor_on_pickup ? 1 : 0; v = FindCVar("odoom_star_use_armor_on_pickup", nullptr); if (v && v->GetRealType() == CVAR_Int) v->SetGenericRep(u, CVAR_Int);
		u.Int = odoom_star_use_powerup_on_pickup ? 1 : 0; v = FindCVar("odoom_star_use_powerup_on_pickup", nullptr); if (v && v->GetRealType() == CVAR_Int) v->SetGenericRep(u, CVAR_Int);
	}
	if (g_star_client_ready)
		ogengine_set_quest_progress_cache_refresh(g_odoom_quest_progress_cache_refresh);
	ODOOM_ReloadCrossGameMapsFromJson(json);
	return loaded;
}

static bool ODOOM_SaveJsonConfig(const char* json_path) {
	FILE* f = fopen(json_path, "w");
	if (!f) return false;
	const char* star_url = (const char*)odoom_ogengine_url;
	const char* oasis_url = (const char*)odoom_oasis_api_url;
	fprintf(f, "{\n");
	oglib_edge_save_json(f, &g_edge_settings);
	fprintf(f, "  \"star_transport\": \"%s\",\n", (const char*)odoom_star_transport && ((const char*)odoom_star_transport)[0] ? (const char*)odoom_star_transport : "remote");
	fprintf(f, "  \"ogengine_url\": \"%s\",\n", star_url ? star_url : "");
	fprintf(f, "  \"oasis_api_url\": \"%s\",\n", oasis_url ? oasis_url : "");
	{
		const char* dna = (const char*)odoom_oasis_dna_path;
		if (!dna) dna = "";
		fprintf(f, "  \"oasis_dna_path\": \"");
		for (; *dna; dna++) {
			if (*dna == '"' || *dna == '\\') fputc('\\', f);
			fputc((unsigned char)*dna, f);
		}
		fprintf(f, "\",\n");
	}
	fprintf(f, "  \"beam_face\": %d,\n", oasis_star_beam_face ? 1 : 0);
	fprintf(f, "  \"star_debug\": %d,\n", g_star_debug_logging ? 1 : 0);
	fprintf(f, "  \"quest_progress_refresh\": \"%s\",\n", g_odoom_quest_progress_cache_refresh ? "server" : "client");
	fprintf(f, "  \"stack_armor\": %d,\n", odoom_star_stack_armor ? 1 : 0);
	fprintf(f, "  \"stack_weapons\": %d,\n", odoom_star_stack_weapons ? 1 : 0);
	fprintf(f, "  \"stack_powerups\": %d,\n", odoom_star_stack_powerups ? 1 : 0);
	fprintf(f, "  \"stack_keys\": %d,\n", odoom_star_stack_keys ? 1 : 0);
	fprintf(f, "  \"mint_weapons\": %d,\n", odoom_star_mint_weapons ? 1 : 0);
	fprintf(f, "  \"mint_armor\": %d,\n", odoom_star_mint_armor ? 1 : 0);
	fprintf(f, "  \"mint_powerups\": %d,\n", odoom_star_mint_powerups ? 1 : 0);
	fprintf(f, "  \"mint_keys\": %d,\n", odoom_star_mint_keys ? 1 : 0);
	{
		const char* prov = (const char*)odoom_star_nft_provider;
		if (!prov) prov = "";
		fprintf(f, "  \"nft_provider\": \"");
		for (; *prov; prov++) {
			if (*prov == '"' || *prov == '\\') fputc('\\', f);
			fputc((unsigned char)*prov, f);
		}
		fprintf(f, "\",\n");
	}
	{
		const char* send_addr = (const char*)odoom_star_send_to_address_after_minting;
		if (!send_addr) send_addr = "";
		fprintf(f, "  \"send_to_address_after_minting\": \"");
		for (; *send_addr; send_addr++) {
			if (*send_addr == '"' || *send_addr == '\\') fputc('\\', f);
			fputc((unsigned char)*send_addr, f);
		}
		fprintf(f, "\",\n");
	}
	{
		int ap = 1, aa = 0, mh = 200, ma = 200;
		FBaseCVar* v = FindCVar("odoom_star_always_allow_pickup_if_max", nullptr);
		if (v && v->GetRealType() == CVAR_Int) ap = v->GetGenericRep(CVAR_Int).Int ? 1 : 0;
		v = FindCVar("odoom_star_always_add_items_to_inventory", nullptr);
		if (v && v->GetRealType() == CVAR_Int) aa = v->GetGenericRep(CVAR_Int).Int ? 1 : 0;
		v = FindCVar("odoom_star_max_health", nullptr);
		if (v && v->GetRealType() == CVAR_Int) mh = v->GetGenericRep(CVAR_Int).Int;
		v = FindCVar("odoom_star_max_armor", nullptr);
		if (v && v->GetRealType() == CVAR_Int) ma = v->GetGenericRep(CVAR_Int).Int;
		if (mh <= 0) mh = 200;
		if (ma <= 0) ma = 200;
		fprintf(f, "  \"always_allow_pickup_if_max\": %d,\n", ap);
		fprintf(f, "  \"always_add_items_to_inventory\": %d,\n", aa);
		fprintf(f, "  \"max_health\": %d,\n", mh);
		fprintf(f, "  \"max_armor\": %d,\n", ma);
		fprintf(f, "  \"use_health_on_pickup\": %d,\n", odoom_star_use_health_on_pickup ? 1 : 0);
		fprintf(f, "  \"use_armor_on_pickup\": %d,\n", odoom_star_use_armor_on_pickup ? 1 : 0);
	}
	/* mint_monster_* next (before session so session is at bottom like Quake). */
	int nmonsters = 0;
	while (ODOOM_MONSTERS[nmonsters].engineName) nmonsters++;
	const bool have_session = g_odoom_saved_username[0] || g_odoom_saved_jwt[0];
	const bool more_after_use_powerup = (nmonsters > 0) || have_session;
	fprintf(f, "  \"use_powerup_on_pickup\": %d%s\n", odoom_star_use_powerup_on_pickup ? 1 : 0,
		more_after_use_powerup ? "," : "");
	for (int i = 0; i < nmonsters; i++) {
		const char* ckey = ODOOM_MONSTERS[i].configKey;
		auto it = g_odoom_mint_monster_flags.find(ckey);
		int v = (it != g_odoom_mint_monster_flags.end()) ? it->second : 1;
		const bool comma_after = (i < nmonsters - 1) || have_session;
		fprintf(f, "  \"mint_monster_%s\": %d%s\n", ckey, v ? 1 : 0, comma_after ? "," : "");
	}
	/* Persisted session at bottom (beamedin_avatar, jwt_token, refresh_token) for autologin – same order as Quake. */
	if (g_star_initialized) {
		/* If JWT expired and refresh failed, clear saved tokens so we don't persist dead session to file. */
		if (ogengine_is_session_expired()) {
			g_odoom_saved_jwt[0] = '\0';
			g_odoom_saved_refresh_token[0] = '\0';
		}
		char uname[128] = {};
		char jwt[2048] = {};
		if (ogengine_get_current_username(uname, sizeof(uname)) > 0 && uname[0]) {
			std::strncpy(g_odoom_saved_username, uname, sizeof(g_odoom_saved_username) - 1);
			g_odoom_saved_username[sizeof(g_odoom_saved_username) - 1] = '\0';
		} else if (!g_star_effective_username.empty()) {
			std::strncpy(g_odoom_saved_username, g_star_effective_username.c_str(), sizeof(g_odoom_saved_username) - 1);
			g_odoom_saved_username[sizeof(g_odoom_saved_username) - 1] = '\0';
		}
		if (ogengine_get_current_jwt(jwt, sizeof(jwt)) > 0 && jwt[0]) {
			std::strncpy(g_odoom_saved_jwt, jwt, sizeof(g_odoom_saved_jwt) - 1);
			g_odoom_saved_jwt[sizeof(g_odoom_saved_jwt) - 1] = '\0';
		} else if (g_odoom_saved_username[0]) {
			static int s_odoom_jwt_missing_logged = 0;
			if (s_odoom_jwt_missing_logged++ == 0)
				StarLogInfo("ODOOM: Could not get JWT from STAR API (autologin may not work). Rebuild OGEngineClient and run BUILD_AND_DEPLOY_STAR_CLIENT.bat so ogengine.dll exports session APIs.");
		}
		char refresh_buf[2048] = {};
		if (ogengine_get_current_refresh_token(refresh_buf, sizeof(refresh_buf)) > 0 && refresh_buf[0]) {
			std::strncpy(g_odoom_saved_refresh_token, refresh_buf, sizeof(g_odoom_saved_refresh_token) - 1);
			g_odoom_saved_refresh_token[sizeof(g_odoom_saved_refresh_token) - 1] = '\0';
		}
	}
	if (have_session) {
		if (g_odoom_saved_username[0]) {
			fprintf(f, "  \"beamedin_avatar\": \"");
			for (const char* p = g_odoom_saved_username; *p; p++) {
				if (*p == '"' || *p == '\\') fputc('\\', f);
				fputc((unsigned char)*p, f);
			}
			fprintf(f, "\"%s\n", (g_odoom_saved_jwt[0] || g_odoom_saved_refresh_token[0]) ? "," : "");
		}
		if (g_odoom_saved_jwt[0]) {
			fprintf(f, "  \"jwt_token\": \"");
			for (const char* p = g_odoom_saved_jwt; *p; p++) {
				if (*p == '"' || *p == '\\') fputc('\\', f);
				fputc((unsigned char)*p, f);
			}
			fprintf(f, "\"%s\n", g_odoom_saved_refresh_token[0] ? "," : "");
		}
		if (g_odoom_saved_refresh_token[0]) {
			fprintf(f, "  \"refresh_token\": \"");
			for (const char* p = g_odoom_saved_refresh_token; *p; p++) {
				if (*p == '"' || *p == '\\') fputc('\\', f);
				fputc((unsigned char)*p, f);
			}
			fprintf(f, "\"\n");
		}
	}
	fprintf(f, "\n}\n");
	fclose(f);
	return true;
}

/** Write current STAR cvars to oasisstar.json. Used on exit, star config save, star seturl/setoasisurl, star face. */
static void ODOOM_SaveStarConfigToFiles(void) {
	std::string path;
	if (!g_odoom_json_config_path.empty())
		path = g_odoom_json_config_path;
	else if (ODOOM_FindConfigFile("oasisstar.json", path))
		g_odoom_json_config_path = path;
	else {
		/* Prefer exe dir for new file */
#ifdef _WIN32
		char exe_path[MAX_PATH] = {0};
		if (GetModuleFileNameA(nullptr, exe_path, sizeof(exe_path))) {
			std::string exe_dir(exe_path);
			size_t last = exe_dir.find_last_of("\\/");
			if (last != std::string::npos) {
				exe_dir.resize(last);
				path = exe_dir + "\\oasisstar.json";
			}
		}
#endif
		if (path.empty()) path = "oasisstar.json";
	}
	if (!path.empty() && ODOOM_SaveJsonConfig(path.c_str()))
		g_odoom_json_config_path = path;
}

/** Prefer exe directory so config stays next to ODOOM after clean builds (parity with OQuake default path on Windows). */
static std::string ODOOM_DefaultOasisstarJsonPathForCreate(void) {
#ifdef _WIN32
	char exe_path[MAX_PATH] = {0};
	if (GetModuleFileNameA(nullptr, exe_path, sizeof(exe_path))) {
		std::string ed(exe_path);
		size_t last = ed.find_last_of("\\/");
		if (last != std::string::npos) {
			ed.resize(last + 1);
			return ed + "oasisstar.json";
		}
	}
#elif defined(__linux__)
	char self[512];
	const ssize_t n = readlink("/proc/self/exe", self, sizeof(self) - 1);
	if (n > 0) {
		self[n] = '\0';
		char* slash = strrchr(self, '/');
		if (slash) {
			*slash = '\0';
			return std::string(self) + "/oasisstar.json";
		}
	}
#elif defined(__APPLE__)
	char buf[1024];
	uint32_t sz = sizeof(buf);
	if (_NSGetExecutablePath(buf, &sz) == 0) {
		char* slash = strrchr(buf, '/');
		if (slash) {
			*slash = '\0';
			return std::string(buf) + "/oasisstar.json";
		}
	}
#endif
	return std::string("oasisstar.json");
}

static bool ODOOM_TryCreateDefaultOasisstarJson(std::string& outPath) {
	const std::string p1 = ODOOM_DefaultOasisstarJsonPathForCreate();
	if (ODOOM_SaveJsonConfig(p1.c_str())) {
		outPath = p1;
		return true;
	}
	static const char* extras[] = { "build/oasisstar.json", "oasisstar.json" };
	for (const char* e : extras) {
		if (p1 == e) continue;
		if (ODOOM_SaveJsonConfig(e)) {
			outPath = e;
			return true;
		}
	}
	return false;
}

/** If oasisstar.json is missing on disk, create it (covers load failure + empty g_odoom_json_config_path). */
static void ODOOM_EnsureOasisstarJsonOnDisk(void) {
	if (!g_odoom_json_config_path.empty()) {
		FILE* t = fopen(g_odoom_json_config_path.c_str(), "r");
		if (t) {
			fclose(t);
			return;
		}
	}
	std::string found;
	if (ODOOM_FindConfigFile("oasisstar.json", found)) {
		FILE* t = fopen(found.c_str(), "r");
		if (t) {
			fclose(t);
			g_odoom_json_config_path = found;
			(void)ODOOM_LoadJsonConfig(found.c_str());
			return;
		}
	}
	std::string created;
	if (ODOOM_TryCreateDefaultOasisstarJson(created)) {
		g_odoom_json_config_path = created;
		(void)ODOOM_LoadJsonConfig(created.c_str());
		StarLogInfo("Created default oasisstar.json: %s", created.c_str());
	} else {
		StarLogInfo("STAR: oasisstar.json missing and could not be created (write permissions?).");
	}
}

/** Return 1 if key is currently down, 0 otherwise.
 *  Windows: GetAsyncKeyState(VK_*) - do not change; Windows behavior is correct.
 *  Linux/macOS: SDL_GetKeyboardState so inventory/quest popup keys (I, O, P, arrows, etc.) work when bindings are cleared. */
static int ODOOM_GetRawKeyDown(int vk_or_ascii)
{
#ifdef _WIN32
	/* Windows: unchanged; keep using GetAsyncKeyState. */
	SHORT s = GetAsyncKeyState(vk_or_ascii);
	return (s & 0x8000) ? 1 : 0;
#else
	/* Linux/macOS: use SDL2 keyboard state. Map engine GK_* (d_gui.h) and ASCII to SDL scancodes so arrows, A/C/O, etc. work in popups. */
	SDL_PumpEvents();
	const Uint8 *state = SDL_GetKeyboardState(nullptr);
	if (!state) return 0;
	int scancode = -1;
	if (vk_or_ascii >= 'A' && vk_or_ascii <= 'Z')
		scancode = SDL_SCANCODE_A + (vk_or_ascii - 'A');
	else if (vk_or_ascii >= 'a' && vk_or_ascii <= 'z')
		scancode = SDL_SCANCODE_A + (vk_or_ascii - 'a');
	else if (vk_or_ascii >= '0' && vk_or_ascii <= '9')
		scancode = SDL_SCANCODE_0 + (vk_or_ascii - '0');
	else if (vk_or_ascii == ' ')
		scancode = SDL_SCANCODE_SPACE;
	else if (vk_or_ascii == '-' || vk_or_ascii == 0x2D)
		scancode = SDL_SCANCODE_MINUS;
	else if (vk_or_ascii == '.' || vk_or_ascii == 0x2E)
		scancode = SDL_SCANCODE_PERIOD;
	/* Engine key codes from d_gui.h: PGDN=1, PGUP=2, HOME=3, END=4, LEFT=5, RIGHT=6, BACKSPACE=8, DOWN=10, UP=11, RETURN=13 */
	else if (vk_or_ascii == 1)  scancode = SDL_SCANCODE_PAGEDOWN;
	else if (vk_or_ascii == 2)  scancode = SDL_SCANCODE_PAGEUP;
	else if (vk_or_ascii == 3)  scancode = SDL_SCANCODE_HOME;
	else if (vk_or_ascii == 4)  scancode = SDL_SCANCODE_END;
	else if (vk_or_ascii == 5)  scancode = SDL_SCANCODE_LEFT;
	else if (vk_or_ascii == 6)  scancode = SDL_SCANCODE_RIGHT;
	else if (vk_or_ascii == 8)  scancode = SDL_SCANCODE_BACKSPACE;
	else if (vk_or_ascii == 10) scancode = SDL_SCANCODE_DOWN;
	else if (vk_or_ascii == 11) scancode = SDL_SCANCODE_UP;
	else if (vk_or_ascii == 13) scancode = SDL_SCANCODE_RETURN;
#if defined(GK_BACKSPACE)
	else if (vk_or_ascii == GK_BACKSPACE) scancode = SDL_SCANCODE_BACKSPACE;
#endif
	return (scancode >= 0 && scancode < SDL_NUM_SCANCODES && state[scancode]) ? 1 : 0;
#endif
}

/** Max bytes to pass to the inventory list CVar. Engine string CVars can have a small fixed buffer; exceeding it causes "attempted to write past end of stream". Use 1K to stay under typical limits. */
static const size_t ODOOM_INVENTORY_CVAR_MAX_BYTES = 1024;
/** Max UTF-8 bytes safe to assign to any ZScript-facing CVAR_String (matches ODOOM_INVENTORY_CVAR_MAX_BYTES-1; longer values hang / error in UZDoom). */
static const size_t ODOOM_ZSCRIPT_CVAR_STRING_MAX_UTF8 =
	(ODOOM_INVENTORY_CVAR_MAX_BYTES > 1) ? (ODOOM_INVENTORY_CVAR_MAX_BYTES - 1) : 1u;
/** Quest list window: pack compact Q-only lines under SetGenericRep cap (full O/P blocks are too large for ~6 rows). */
static const size_t ODOOM_QUEST_LIST_CVAR_WINDOW_BUDGET = ODOOM_ZSCRIPT_CVAR_STRING_MAX_UTF8;
/** Hard max UTF-8 bytes per compact Q line (~6 lines must fit in ODOOM_ZSCRIPT_CVAR_STRING_MAX_UTF8). */
static const size_t ODOOM_QUEST_COMPACT_Q_LINE_MAX_UTF8 = 168;
/** Max bytes from ogengine_get_top_level_quests_string (full serialized cache before windowing). Large so many quests fit; list CVar is windowed separately. */
static const size_t ODOOM_QUEST_LIST_MAX_BYTES = 256 * 1024;
/** Max UTF-8 bytes for odoom_quest_tracker_objectives (must stay within ODOOM_ZSCRIPT_CVAR_STRING_MAX_UTF8). */
static const size_t ODOOM_QUEST_TRACKER_OBJECTIVES_CVAR_MAX = ODOOM_ZSCRIPT_CVAR_STRING_MAX_UTF8;
/** Tracker title CVar: quest name + optional " (pct%)" from Q-line; keep short for HUD. */
static const size_t ODOOM_QUEST_TRACKER_TITLE_MAX_UTF8 = 160;

/** Truncate UTF-8 so len <= maxBytes without splitting a multibyte character (ZScript string CVars). */
static void ODOOM_TruncateUtf8ForZScriptCVar(std::string& s, size_t maxBytes) {
	if (s.size() <= maxBytes) return;
	size_t n = maxBytes;
	while (n > 0 && (static_cast<unsigned char>(s[n - 1]) & 0xC0) == 0x80)
		n--;
	if (n == 0) {
		s.clear();
		return;
	}
	s.resize(n);
}

/* Canonical STAR inventory ids (aligned with OQuake; see Docs/CROSS_GAME_POWERUP_WEAPON_MAP.md). */
namespace {
constexpr const char kOasisMegaHealth[] = "OASIS.MegaHealth";
constexpr const char kOasisMegaHealthArmor[] = "OASIS.MegaHealthArmor";
constexpr const char kOasisQuadDamage[] = "OASIS.QuadDamage";
constexpr const char kOasisInvuln[] = "OASIS.Invulnerability";
constexpr const char kOasisEnvSuit[] = "OASIS.EnvironmentSuit";
constexpr const char kOasisRingShadows[] = "OASIS.RingShadows";

static bool ODOOM_NameEqualsCanon(const char* n, const char* canon) {
	if (!n || !canon) return false;
	while (*n && *canon) {
		if (std::tolower(static_cast<unsigned char>(*n)) != std::tolower(static_cast<unsigned char>(*canon)))
			return false;
		++n;
		++canon;
	}
	return *n == *canon;
}
static bool ODOOM_NameEqualsCanon(const std::string& n, const char* canon) {
	return ODOOM_NameEqualsCanon(n.c_str(), canon);
}

/** Powerups tab / debounce: canonical OASIS.* (cross-game) or Doom-facing display names from ToStarItemName. */
static bool ODOOM_ItemNameIsCanonicalPhase1Powerup(const char* name) {
	if (!name || !name[0]) return false;
	if (ODOOM_NameEqualsCanon(name, kOasisMegaHealth)
		|| ODOOM_NameEqualsCanon(name, kOasisMegaHealthArmor)
		|| ODOOM_NameEqualsCanon(name, kOasisQuadDamage)
		|| ODOOM_NameEqualsCanon(name, kOasisInvuln)
		|| ODOOM_NameEqualsCanon(name, kOasisEnvSuit)
		|| ODOOM_NameEqualsCanon(name, kOasisRingShadows))
		return true;
	return ODOOM_NameEqualsCanon(name, "Soul Sphere")
		|| ODOOM_NameEqualsCanon(name, "Mega Sphere")
		|| ODOOM_NameEqualsCanon(name, "Invulnerability")
		|| ODOOM_NameEqualsCanon(name, "Radiation Suit")
		|| ODOOM_NameEqualsCanon(name, "Blur Sphere")
		|| ODOOM_NameEqualsCanon(name, "Quad Damage");
}
} // namespace

/** Max items in one window so we stay under the byte limit; ZScript scrolls by requesting different scroll_offset. */
static const size_t ODOOM_INVENTORY_WINDOW_ITEMS = 24;

/** Tab indices matching ZScript TAB_KEYS etc. Used to filter items per tab. Items=5, Monsters=6 (last). */
static const int ODOOM_TAB_KEYS = 0, ODOOM_TAB_POWERUPS = 1, ODOOM_TAB_WEAPONS = 2, ODOOM_TAB_AMMO = 3, ODOOM_TAB_ARMOR = 4, ODOOM_TAB_ITEMS = 5, ODOOM_TAB_MONSTERS = 6;

/** Return true if item matches the given tab (same logic as ZScript IsStarItemInTab). */
static bool ODOOM_ItemMatchesTab(const char* item_type, const char* name, int tab) {
	auto contains = [](const char* haystack, const char* needle) {
		return haystack && needle && std::strstr(haystack, needle) != nullptr;
	};
	auto containsKey = [&](const char* s) {
		return contains(s, "Key") || contains(s, "key");
	};
	if (tab == ODOOM_TAB_KEYS) return containsKey(item_type) || containsKey(name);
	if (tab == ODOOM_TAB_POWERUPS)
		return contains(item_type, "Powerup") || ODOOM_ItemNameIsCanonicalPhase1Powerup(name);
	if (tab == ODOOM_TAB_WEAPONS) {
		/* Holon ItemType from API may be *Weapon* for monster NFTs; monster kills use "Monster defeated in ..." description (normalized in STARAPI GetNativeItemType). */
		if (contains(item_type, "Monster"))
			return false;
		return contains(item_type, "Weapon");
	}
	if (tab == ODOOM_TAB_AMMO) return contains(item_type, "Ammo");
	if (tab == ODOOM_TAB_ARMOR) return contains(item_type, "Armor");
	if (tab == ODOOM_TAB_MONSTERS) return contains(item_type, "Monster");
	if (tab == ODOOM_TAB_ITEMS) {
		return !containsKey(item_type) && !containsKey(name)
			&& !contains(item_type, "Powerup") && !contains(item_type, "Weapon")
			&& !contains(item_type, "Ammo") && !contains(item_type, "Armor")
			&& !contains(item_type, "Monster")
			&& !ODOOM_ItemNameIsCanonicalPhase1Powerup(name);
	}
	return true; /* unknown tab: show all */
}

/** Health/armor amount for (+X) description. Returns 0 if not health/armor. Implemented later in file. */
static int GetHealthOrArmorAmount(const char* className);
/** Hardcoded Doom ammo amount for (+X) description. Returns 0 to use default 1. Implemented later in file. */
static int GetHardcodedAmmoAmount(const char* className);

/** Push inventory list to CVars for ZScript overlay. list may be null (clears overlay). Caller keeps ownership.
 * Filters by current tab (odoom_star_inventory_tab), then sends total filtered count and a window [scroll_offset, scroll_offset+N)
 * so all items in that tab are reachable by scrolling. ZScript sets scroll_offset and tab each frame. */
static void ODOOM_PushInventoryToCVars(const ogengine_item_list_t* list) {
	static char listBuf[ODOOM_INVENTORY_CVAR_MAX_BYTES];
	FBaseCVar* countVar = FindCVar("odoom_star_inventory_count", nullptr);
	FBaseCVar* listVar = FindCVar("odoom_star_inventory_list", nullptr);
	FBaseCVar* scrollVar = FindCVar("odoom_star_inventory_scroll_offset", nullptr);
	FBaseCVar* tabVar = FindCVar("odoom_star_inventory_tab", nullptr);
	if (!countVar || !listVar) return;

	if (!list || !list->items || list->count == 0) {
		UCVarValue u; u.Int = 0;
		countVar->SetGenericRep(u, CVAR_Int);
		UCVarValue v; v.String = (char*)("");
		listVar->SetGenericRep(v, CVAR_String);
		return;
	}

	int scrollOffset = 0;
	int tab = ODOOM_TAB_KEYS;
	if (scrollVar && scrollVar->GetRealType() == CVAR_Int)
		scrollOffset = scrollVar->GetGenericRep(CVAR_Int).Int;
	if (tabVar && tabVar->GetRealType() == CVAR_Int)
		tab = tabVar->GetGenericRep(CVAR_Int).Int;
	if (scrollOffset < 0) scrollOffset = 0;
	if (tab < 0 || tab > ODOOM_TAB_MONSTERS) tab = ODOOM_TAB_KEYS;

	size_t n = list->count;
	size_t filteredCount = 0;
	for (size_t i = 0; i < n; i++) {
		const ogengine_item_t* it = &list->items[i];
		if (ODOOM_ItemMatchesTab(it->item_type, it->name, tab))
			filteredCount++;
	}

	UCVarValue u; u.Int = (int)filteredCount;
	countVar->SetGenericRep(u, CVAR_Int);

	size_t off = 0;
	size_t maxOff = sizeof(listBuf) - 320;
	if (maxOff > ODOOM_INVENTORY_CVAR_MAX_BYTES - 1)
		maxOff = ODOOM_INVENTORY_CVAR_MAX_BYTES - 1;

	auto copySafe = [](char* dst, const char* src, int maxLen) {
		int j = 0;
		while (src[j] && j < maxLen - 1) {
			char c = src[j];
			if (c == '\t' || c == '\n' || c == '\r') c = ' ';
			dst[j++] = c;
		}
		dst[j] = '\0';
	};

	size_t filteredIndex = 0;
	for (size_t i = 0; i < n && off < maxOff; i++) {
		const ogengine_item_t* it = &list->items[i];
		if (!ODOOM_ItemMatchesTab(it->item_type, it->name, tab)) continue;
		if (filteredIndex < (size_t)scrollOffset) {
			filteredIndex++;
			continue;
		}
		if ((filteredIndex - (size_t)scrollOffset) >= ODOOM_INVENTORY_WINDOW_ITEMS) break;

		char name[320], desc[256], type[64], game[64];
		bool isGeoNft = (it->geo_nft_id[0] != '\0');
		bool isNft = (it->nft_id[0] != '\0');
		if (isGeoNft) {
			snprintf(name, sizeof(name), "[GEONFT] %s", it->name);
			copySafe(name, name, 320);
		} else if (isNft) {
			snprintf(name, sizeof(name), "[NFT] %s", it->name);
			copySafe(name, name, 320);
		} else {
			copySafe(name, it->name, 256);
		}
		copySafe(desc, it->description, 256);
		/* OQUAKE-style: ensure health/armor/ammo show (+X) in description when missing */
		if (it->item_type[0] && (!it->description[0] || !strstr(it->description, "(+"))) {
			int amt = GetHealthOrArmorAmount(it->name);
			if (amt <= 0 && (strstr(it->item_type, "Ammo") || strstr(it->item_type, "ammo")))
				amt = GetHardcodedAmmoAmount(it->name);
			if (amt > 0) {
				const char* label = it->name[0] ? it->name : "Item";
				/* Cap name length so "%s (+%d)" fits in desc[256] (name at most 240 + " (+%d)" ~12) */
				(void)snprintf(desc, sizeof(desc), "%.240s (+%d)", label, amt);
				copySafe(desc, desc, 256);
			}
		}
		copySafe(type, it->item_type, 64);
		copySafe(game, it->game_source, 64);
		int qty = (it->quantity > 0) ? it->quantity : 1;
		int wr = snprintf(listBuf + off, (size_t)(sizeof(listBuf) - off), "%s\t%s\t%s\t%s\t%d\n", name, desc, type, game, qty);
		if (wr > 0 && (size_t)wr < sizeof(listBuf) - off)
			off += (size_t)wr;
		else
			break;
		filteredIndex++;
	}
	listBuf[off] = '\0';
	UCVarValue v; v.String = listBuf;
	listVar->SetGenericRep(v, CVAR_String);
}

/** Set odoom_star_has_gold_key / odoom_star_has_silver_key from inventory list so ZScript can give OQ keys for HUD. When !initialized or list==null, clear to 0. Also updates odoom_star_avatar_xp from ogengine_get_avatar_xp. */
static void ODOOM_UpdateStarKeyHudCVars(const ogengine_item_list_t* list) {
	if (!g_star_initialized || !list) {
		FBaseCVar* g = FindCVar("odoom_star_has_gold_key", nullptr);
		FBaseCVar* s = FindCVar("odoom_star_has_silver_key", nullptr);
		FBaseCVar* xpVar    = FindCVar("odoom_star_avatar_xp", nullptr);
		FBaseCVar* karmaVar = FindCVar("odoom_star_avatar_karma", nullptr);
		if (g && g->GetRealType() == CVAR_Int)       { UCVarValue u; u.Int = 0; g->SetGenericRep(u, CVAR_Int); }
		if (s && s->GetRealType() == CVAR_Int)       { UCVarValue u; u.Int = 0; s->SetGenericRep(u, CVAR_Int); }
		if (xpVar && xpVar->GetRealType() == CVAR_Int)       { UCVarValue u; u.Int = 0; xpVar->SetGenericRep(u, CVAR_Int); }
		if (karmaVar && karmaVar->GetRealType() == CVAR_Int)  { UCVarValue u; u.Int = 0; karmaVar->SetGenericRep(u, CVAR_Int); }
		return;
	}
	int hasGold = 0, hasSilver = 0;
	if (list->items) {
		for (size_t i = 0; i < list->count; i++) {
			const char* n = list->items[i].name;
			if (!n) continue;
			std::string lower;
			for (const char* p = n; *p; ++p)
				lower.push_back(static_cast<char>(std::tolower(static_cast<unsigned char>(*p == '_' ? ' ' : *p))));
			if (lower.find("gold") != std::string::npos && (lower.find("key") != std::string::npos || lower.find("keycard") != std::string::npos))
				hasGold = 1;
			if (lower.find("silver") != std::string::npos && (lower.find("key") != std::string::npos || lower.find("keycard") != std::string::npos))
				hasSilver = 1;
		}
	}
	FBaseCVar* g = FindCVar("odoom_star_has_gold_key", nullptr);
	FBaseCVar* s = FindCVar("odoom_star_has_silver_key", nullptr);
	if (g && g->GetRealType() == CVAR_Int) { UCVarValue u; u.Int = hasGold; g->SetGenericRep(u, CVAR_Int); }
	if (s && s->GetRealType() == CVAR_Int) { UCVarValue u; u.Int = hasSilver; s->SetGenericRep(u, CVAR_Int); }
	int xp = 0;
	if (ogengine_get_avatar_xp(&xp))
	{
		FBaseCVar* xpVar = FindCVar("odoom_star_avatar_xp", nullptr);
		if (xpVar && xpVar->GetRealType() == CVAR_Int) { UCVarValue u; u.Int = xp; xpVar->SetGenericRep(u, CVAR_Int); }
	}
	int64_t karma = 0;
	if (ogengine_get_avatar_karma(&karma))
	{
		FBaseCVar* karmaVar = FindCVar("odoom_star_avatar_karma", nullptr);
		if (karmaVar && karmaVar->GetRealType() == CVAR_Int) { UCVarValue u; u.Int = (int)karma; karmaVar->SetGenericRep(u, CVAR_Int); }
	}
}

/** Refresh overlay from client (get_inventory returns API + pending merged in C#). When not beamed in, push empty so no phantom inventory/keys. */
static void ODOOM_RefreshOverlayFromClient(void) {
	if (!g_star_initialized) {
		ODOOM_UpdateStarKeyHudCVars(nullptr);  /* clears gold/silver CVars */
		ODOOM_PushInventoryToCVars(nullptr);  /* empty list, count 0 */
		return;
	}
	/* Non-blocking: if inventory callback already fired, apply cache to CVars. Otherwise request in background. */
	if (g_odoom_inventory_refresh_pending) {
		g_odoom_inventory_refresh_pending = false;
		ogengine_item_list_t* list = nullptr;
		if (ogengine_get_inventory(&list) == OGENGINE_SUCCESS && list) {
			ODOOM_UpdateStarKeyHudCVars(list);
			ODOOM_PushInventoryToCVars(list);
			ogengine_free_item_list(list);
		}
	} else {
		ogengine_request_inventory_in_background();
	}
}

static void StarLogInfo(const char* fmt, ...);
static void StarLogQuestListPayloadChunks(const char* buf, int len);

/** GUID / id compare (API may return mixed case; CVars may differ). */
static bool ODOOM_QuestIdEqInsensitive(const std::string& a, const std::string& b) {
	if (a.size() != b.size()) return false;
	for (size_t i = 0; i < a.size(); ++i) {
		unsigned char ca = (unsigned char)a[i], cb = (unsigned char)b[i];
		if (ca != cb && tolower(ca) != tolower(cb)) return false;
	}
	return true;
}

static bool ODOOM_StreqI(const char* a, const char* b) {
	if (!a || !b) return false;
#ifdef _WIN32
	return _stricmp(a, b) == 0;
#else
	return strcasecmp(a, b) == 0;
#endif
}

/** 4th tab-separated field after Q\t = status (id, name, desc, status, ...). */
static bool ODOOM_ParseStatusFromQuestQLine(const char* line, size_t lineLen, std::string& outStatus) {
	if (lineLen < 4 || line[0] != 'Q' || line[1] != '\t') return false;
	const char* p = line + 2;
	const char* end = line + lineLen;
	int field = 0;
	const char* fs = p;
	for (const char* q = p; q <= end; ++q) {
		if (q == end || *q == '\t') {
			if (field == 3) {
				outStatus.assign(fs, static_cast<size_t>(q - fs));
				return true;
			}
			field++;
			fs = q + 1;
		}
	}
	return false;
}

static bool ODOOM_QuestStatusPassesPopupFilter(const std::string& st, int fn, int fi, int fc) {
	if (st.empty()) return fi != 0;
	const char* s = st.c_str();
	const bool ns = ODOOM_StreqI(s, "NotStarted") || ODOOM_StreqI(s, "Not Started");
	const bool ip = ODOOM_StreqI(s, "InProgress") || ODOOM_StreqI(s, "In Progress");
	const bool done = ODOOM_StreqI(s, "Completed");
	return (ns && fn != 0) || (ip && fi != 0) || (done && fc != 0);
}

static bool ODOOM_ParseQuestIdFromQLine(const char* line, size_t lineLen, std::string& outId) {
	if (lineLen < 4 || line[0] != 'Q' || line[1] != '\t') return false;
	const char* p = line + 2;
	const char* end = line + lineLen;
	const char* t0 = (const char*)memchr(p, '\t', static_cast<size_t>(end - p));
	if (!t0 || t0 == p) return false;
	outId.assign(p, static_cast<size_t>(t0 - p));
	return true;
}

/** Each range [first, second) is one top-level quest block (from its Q line through the byte before the next Q line). */
static void ODOOM_CollectQuestBlockRanges(const char* buf, int n, std::vector<std::pair<size_t, size_t>>& outRanges) {
	outRanges.clear();
	if (!buf || n <= 0) return;
	size_t pos = 0;
	const size_t endPos = static_cast<size_t>(n);
	while (pos < endPos) {
		const char* lineStart = buf + pos;
		const char* nl = (const char*)memchr(lineStart, '\n', endPos - pos);
		size_t lineLen = nl ? static_cast<size_t>(nl - lineStart) : (endPos - pos);
		if (lineLen >= 2 && lineStart[0] == 'Q' && lineStart[1] == '\t') {
			size_t blockStart = pos;
			pos = nl ? static_cast<size_t>(nl - buf) + 1 : endPos;
			while (pos < endPos) {
				const char* ls2 = buf + pos;
				const char* nl2 = (const char*)memchr(ls2, '\n', endPos - pos);
				size_t ll2 = nl2 ? static_cast<size_t>(nl2 - ls2) : (endPos - pos);
				if (ll2 >= 2 && ls2[0] == 'Q' && ls2[1] == '\t')
					break;
				pos = nl2 ? static_cast<size_t>(nl2 - buf) + 1 : endPos;
			}
			outRanges.emplace_back(blockStart, pos);
		} else {
			pos = nl ? static_cast<size_t>(nl - buf) + 1 : endPos;
		}
	}
}

/** One compact Q line for odoom_quest_list (main list uses Q rows only). Shrinks name/desc caps until the line fits ODOOM_QUEST_COMPACT_Q_LINE_MAX_UTF8 (keeps tab structure; avoids whole-line chop when possible). */
static void ODOOM_FormatCompactQuestQLineForCVarShrink(const char* line, size_t lineLen, size_t maxNameUtf8, size_t maxDescUtf8, std::string& out) {
	out.clear();
	if (lineLen < 4 || !line || line[0] != 'Q' || line[1] != '\t') return;
	const char* end = line + lineLen;
	const char* p = line + 2;
	const char* t1 = (const char*)memchr(p, '\t', static_cast<size_t>(end - p));
	if (!t1 || t1 == p) return;
	std::string id(p, static_cast<size_t>(t1 - p));
	p = t1 + 1;
	const char* t2 = (const char*)memchr(p, '\t', static_cast<size_t>(end - p));
	if (!t2) return;
	std::string name(p, static_cast<size_t>(t2 - p));
	p = t2 + 1;
	const char* t3 = (const char*)memchr(p, '\t', static_cast<size_t>(end - p));
	if (!t3) return;
	std::string desc(p, static_cast<size_t>(t3 - p));
	p = t3 + 1;
	const char* t4 = (const char*)memchr(p, '\t', static_cast<size_t>(end - p));
	if (!t4) return;
	std::string status(p, static_cast<size_t>(t4 - p));
	p = t4 + 1;
	std::string pct(p, static_cast<size_t>(end - p));

	size_t maxName = maxNameUtf8;
	size_t maxDesc = maxDescUtf8;
	for (int iter = 0; iter < 32; ++iter) {
		std::string nameC = name;
		std::string descC = desc;
		ODOOM_TruncateUtf8ForZScriptCVar(nameC, maxName);
		ODOOM_TruncateUtf8ForZScriptCVar(descC, maxDesc);
		out.clear();
		out.push_back('Q');
		out.push_back('\t');
		out += id;
		out.push_back('\t');
		out += nameC;
		out.push_back('\t');
		out += descC;
		out.push_back('\t');
		out += status;
		out.push_back('\t');
		out += pct;
		out.push_back('\n');
		if (out.size() <= ODOOM_QUEST_COMPACT_Q_LINE_MAX_UTF8)
			return;
		if (maxDesc > 16)
			maxDesc -= 8;
		else if (maxName > 12)
			maxName -= 6;
		else
			break;
	}
	ODOOM_TruncateUtf8ForZScriptCVar(out, ODOOM_QUEST_COMPACT_Q_LINE_MAX_UTF8);
}

/** Q line: Q, id, name, desc, status, pct — append " (pct%)" to tracker title from last tab field when present (matches list progress). */
static void ODOOM_AppendQuestPctFromQLine(const char* line, size_t lineLen, std::string& trackerTitle) {
	if (trackerTitle.empty() || lineLen < 4 || line[0] != 'Q' || line[1] != '\t')
		return;
	const char* end = line + lineLen;
	const char* lastTab = nullptr;
	for (const char* c = line + 2; c < end; ++c) {
		if (*c == '\t')
			lastTab = c;
	}
	if (!lastTab || lastTab + 1 >= end)
		return;
	const char* pctStart = lastTab + 1;
	size_t pctLen = (size_t)(end - pctStart);
	while (pctLen > 0 && (pctStart[pctLen - 1] == ' ' || pctStart[pctLen - 1] == '\r'))
		pctLen--;
	if (pctLen == 0)
		return;
	for (size_t i = 0; i < pctLen; ++i) {
		if (!std::isdigit(static_cast<unsigned char>(pctStart[i])))
			return;
	}
	trackerTitle += " (";
	trackerTitle.append(pctStart, pctLen);
	trackerTitle += "%)";
}

/**
 * Parse O-line for odoom_quest_tracker_objective fallback from quest list payload.
 * Extended rows (6+ tab-separated fields after O): id, name, desc, ProgressSummary, …, done — use ProgressSummary (field index 3) when last field is 0.
 * Compact rows (current OGEngineClient): id, title, done — use title when done is 0.
 */
static void ODOOM_ParseOlineTrackerProgress(const char* line, size_t lineLen, std::string& outProgress) {
	if (lineLen < 4 || line[0] != 'O' || line[1] != '\t')
		return;
	const char* p = line + 2;
	const char* end = line + lineLen;
	const char* seg[16];
	int ns = 0;
	seg[ns++] = p;
	for (const char* c = p; c < end && ns < 16; ++c) {
		if (*c == '\t')
			seg[ns++] = c + 1;
	}
	if (ns < 3)
		return;
	auto fieldLen = [&](int i) -> size_t {
		const char* s = seg[i];
		const char* t = (i + 1 < ns) ? seg[i + 1] : end;
		return (size_t)(t - s);
	};
	size_t lastLen = fieldLen(ns - 1);
	const char* last = seg[ns - 1];
	if (lastLen != 1 || *last != '0')
		return;
	if (ns >= 6) {
		size_t L = fieldLen(3);
		if (L > 0)
			outProgress.assign(seg[3], L);
	}
	if (outProgress.empty()) {
		size_t L = fieldLen(1);
		if (L > 0)
			outProgress.assign(seg[1], L);
	}
}

/** Update tracker progress lines + active index from STAR cache (no full quest list parse). Call every frame while tracker is visible so Need and Progress dictionary merges show immediately after kills/pickups. */
static void ODOOM_PushTrackerProgressCvars(const char* wantIdCStr) {
	if (!wantIdCStr || !wantIdCStr[0] || std::strcmp(wantIdCStr, "...") == 0) return;
	FBaseCVar* trackerObjLinesVar = FindCVar("odoom_quest_tracker_objectives", nullptr);
	FBaseCVar* trackerActiveVar = FindCVar("odoom_quest_tracker_active_index", nullptr);
	static char trackerObjBuf[4096];
	int nObj = ogengine_get_quest_tracker_objectives_string(wantIdCStr, trackerObjBuf, sizeof(trackerObjBuf));
	if (nObj < 0) nObj = 0;
	if (nObj >= (int)sizeof(trackerObjBuf)) nObj = (int)sizeof(trackerObjBuf) - 1;
	trackerObjBuf[nObj] = '\0';
	static std::string s_tracker_objectives;
	s_tracker_objectives.assign(trackerObjBuf, (size_t)nObj);
	ODOOM_TruncateUtf8ForZScriptCVar(s_tracker_objectives, ODOOM_QUEST_TRACKER_OBJECTIVES_CVAR_MAX);
	if (trackerObjLinesVar && trackerObjLinesVar->GetRealType() == CVAR_String) {
		UCVarValue vo; vo.String = (char*)s_tracker_objectives.c_str();
		trackerObjLinesVar->SetGenericRep(vo, CVAR_String);
	}
	if (trackerActiveVar && trackerActiveVar->GetRealType() == CVAR_Int) {
		int activeIdx = ogengine_get_quest_tracker_active_objective_index(wantIdCStr);
		if (activeIdx >= 0) {
			UCVarValue va; va.Int = activeIdx;
			trackerActiveVar->SetGenericRep(va, CVAR_Int);
		}
	}
}

/** Fetch quests from API and push to CVars. Sets odoom_quest_list, odoom_quest_count. Uses top-level quests only (like Quake) so main list shows parents; sub-quests appear in detail panel. Tracker shows quest only when odoom_quest_tracker_quest_id is set. */
static void ODOOM_RefreshQuestCVars(void) {
	FBaseCVar* listVar = FindCVar("odoom_quest_list", nullptr);
	FBaseCVar* countVar = FindCVar("odoom_quest_count", nullptr);
	FBaseCVar* trackerTitleVar = FindCVar("odoom_quest_tracker_title", nullptr);
	FBaseCVar* trackerObjVar = FindCVar("odoom_quest_tracker_objective", nullptr);
	FBaseCVar* trackerIdVar = FindCVar("odoom_quest_tracker_quest_id", nullptr);
	if (!listVar || !countVar) return;

	static char questBuf[ODOOM_QUEST_LIST_MAX_BYTES];
	int n = ogengine_get_top_level_quests_string(questBuf, sizeof(questBuf));
	if (n < 0 || !g_star_initialized) {
		UCVarValue v; v.String = (char*)"";
		listVar->SetGenericRep(v, CVAR_String);
		UCVarValue c; c.Int = 0;
		countVar->SetGenericRep(c, CVAR_Int);
		if (trackerTitleVar && trackerTitleVar->GetRealType() == CVAR_String) { UCVarValue t; t.String = (char*)""; trackerTitleVar->SetGenericRep(t, CVAR_String); }
		if (trackerObjVar && trackerObjVar->GetRealType() == CVAR_String) { UCVarValue o; o.String = (char*)""; trackerObjVar->SetGenericRep(o, CVAR_String); }
		return;
	}
	if (n >= (int)sizeof(questBuf))
		n = (int)sizeof(questBuf) - 1;
	questBuf[n] = '\0';

	std::vector<std::pair<size_t, size_t>> questRanges;
	ODOOM_CollectQuestBlockRanges(questBuf, n, questRanges);
	const int totalTopLevelBlocks = (int)questRanges.size();

	int fn = 1, fi = 1, fc = 1;
	{
		FBaseCVar* fnV = FindCVar("odoom_quest_filter_not_started", nullptr);
		FBaseCVar* fiV = FindCVar("odoom_quest_filter_in_progress", nullptr);
		FBaseCVar* fcV = FindCVar("odoom_quest_filter_completed", nullptr);
		if (fnV && fnV->GetRealType() == CVAR_Int) fn = fnV->GetGenericRep(CVAR_Int).Int != 0 ? 1 : 0;
		if (fiV && fiV->GetRealType() == CVAR_Int) fi = fiV->GetGenericRep(CVAR_Int).Int != 0 ? 1 : 0;
		if (fcV && fcV->GetRealType() == CVAR_Int) fc = fcV->GetGenericRep(CVAR_Int).Int != 0 ? 1 : 0;
	}

	std::vector<size_t> filteredIdx;
	filteredIdx.reserve(questRanges.size());
	for (size_t ri = 0; ri < questRanges.size(); ++ri) {
		const auto& rg = questRanges[ri];
		const char* firstLine = questBuf + rg.first;
		const char* nl = (const char*)memchr(firstLine, '\n', rg.second - rg.first);
		size_t ll = nl ? static_cast<size_t>(nl - firstLine) : (rg.second - rg.first);
		std::string st;
		if (!ODOOM_ParseStatusFromQuestQLine(firstLine, ll, st)) continue;
		if (ODOOM_QuestStatusPassesPopupFilter(st, fn, fi, fc))
			filteredIdx.push_back(ri);
	}
	const int totalFiltered = (int)filteredIdx.size();

	FBaseCVar* scrollVar = FindCVar("odoom_quest_scroll_offset", nullptr);
	FBaseCVar* scrollToIdVar = FindCVar("odoom_quest_scroll_to_id", nullptr);
	FBaseCVar* pendSelVar = FindCVar("odoom_quest_pending_select_filtered_index", nullptr);
	if (scrollToIdVar && scrollToIdVar->GetRealType() == CVAR_String) {
		const char* gid = scrollToIdVar->GetGenericRep(CVAR_String).String;
		if (gid && gid[0]) {
			std::string wantG(gid);
			for (int fiq = 0; fiq < totalFiltered; ++fiq) {
				size_t ri = filteredIdx[static_cast<size_t>(fiq)];
				const auto& rg = questRanges[ri];
				const char* fl = questBuf + rg.first;
				const char* nl2 = (const char*)memchr(fl, '\n', rg.second - rg.first);
				size_t ll2 = nl2 ? static_cast<size_t>(nl2 - fl) : (rg.second - rg.first);
				std::string qid;
				if (ODOOM_ParseQuestIdFromQLine(fl, ll2, qid) && ODOOM_QuestIdEqInsensitive(qid, wantG)) {
					if (scrollVar && scrollVar->GetRealType() == CVAR_Int) {
						UCVarValue sv;
						sv.Int = fiq;
						scrollVar->SetGenericRep(sv, CVAR_Int);
					}
					if (pendSelVar && pendSelVar->GetRealType() == CVAR_Int) {
						UCVarValue pv;
						pv.Int = fiq;
						pendSelVar->SetGenericRep(pv, CVAR_Int);
					}
					break;
				}
			}
			UCVarValue es;
			es.String = (char*)"";
			scrollToIdVar->SetGenericRep(es, CVAR_String);
		}
	}

	int scrollIdx = 0;
	if (scrollVar && scrollVar->GetRealType() == CVAR_Int)
		scrollIdx = scrollVar->GetGenericRep(CVAR_Int).Int;
	if (scrollIdx < 0) scrollIdx = 0;
	if (totalFiltered > 0 && scrollIdx >= totalFiltered) scrollIdx = totalFiltered - 1;

	static std::string s_questListValue;
	const size_t cvarBudget = ODOOM_QUEST_LIST_CVAR_WINDOW_BUDGET;
	const int remainingFiltered = std::max(0, totalFiltered - scrollIdx);
	const int needMinWindow = std::min(6, remainingFiltered);
	size_t nameCap = 80;
	size_t descCap = 96;
	int windowQuestCount = 0;
	for (int shrinkRound = 0; shrinkRound < 16; ++shrinkRound) {
		s_questListValue.clear();
		windowQuestCount = 0;
		for (int i = scrollIdx; i < totalFiltered; ++i) {
			size_t ri = filteredIdx[static_cast<size_t>(i)];
			const auto& rg = questRanges[ri];
			if (rg.second <= rg.first) continue;
			const char* block = questBuf + rg.first;
			size_t blockLen = rg.second - rg.first;
			const char* nl = (const char*)memchr(block, '\n', blockLen);
			size_t qll = nl ? static_cast<size_t>(nl - block) : blockLen;
			if (qll < 4) continue;
			std::string one;
			ODOOM_FormatCompactQuestQLineForCVarShrink(block, qll, nameCap, descCap, one);
			if (one.empty()) continue;
			if (s_questListValue.size() + one.size() > cvarBudget)
				break;
			s_questListValue += one;
			windowQuestCount++;
		}
		if (needMinWindow <= 0 || windowQuestCount >= needMinWindow)
			break;
		if (descCap > 20)
			descCap -= 12;
		else if (nameCap > 16)
			nameCap -= 8;
		else
			break;
	}
	const size_t assignLen = s_questListValue.size();

	/* Debug: log bytes received and quest counts (throttle to avoid spam) */
	{
		static int s_last_n = -1;
		static int s_last_total_f = -1;
		static int s_last_win = -1;
		if (n != s_last_n || totalFiltered != s_last_total_f || windowQuestCount != s_last_win) {
			s_last_n = n;
			s_last_total_f = totalFiltered;
			s_last_win = windowQuestCount;
			if (g_star_debug_logging) {
				StarLogInfo("[Quests] ODOOM: bytes_from_api=%d list_cvar_bytes=%zu top_level=%d filtered_total=%d window_q=%d scroll=%d (STAR debug: full payload in chunk lines)",
					n, assignLen, totalTopLevelBlocks, totalFiltered, windowQuestCount, scrollIdx);
				StarLogQuestListPayloadChunks(questBuf, n);
			} else {
				std::string preview;
				for (int i = 0; i < n && i < 240; i++) {
					char ch = questBuf[i];
					if (ch == '\n') preview += "\\n";
					else if (ch == '\r') preview += "\\r";
					else if (ch == '\t') preview += "|";
					else if (ch >= 32 && ch < 127) preview += ch;
					else preview += ".";
				}
				StarLogInfo("[Quests] ODOOM: bytes_from_api=%d list_cvar_bytes=%zu top_level=%d filtered_total=%d window_q=%d scroll=%d preview=%.220s",
					n, assignLen, totalTopLevelBlocks, totalFiltered, windowQuestCount, scrollIdx, preview.c_str());
			}
		}
	}

	ODOOM_TruncateUtf8ForZScriptCVar(s_questListValue, ODOOM_ZSCRIPT_CVAR_STRING_MAX_UTF8);

	UCVarValue v;
	v.String = s_questListValue.empty() ? (char*)"" : (char*)s_questListValue.c_str();
	listVar->SetGenericRep(v, CVAR_String);

	std::string wantId;
	if (trackerIdVar && trackerIdVar->GetRealType() == CVAR_String) {
		const char* sid = trackerIdVar->GetGenericRep(CVAR_String).String;
		if (sid && sid[0]) wantId.assign(sid);
	}

	std::string trackerTitle, trackerObjective;
	std::string currentId, currentTitle;
	bool inTargetBlock = false;
	const char* p = questBuf;
	const char* endBuf = questBuf + n;
	while (p < endBuf && *p) {
		const char* lineEnd = (const char*)memchr(p, '\n', (size_t)(endBuf - p));
		size_t lineLen = lineEnd ? (size_t)(lineEnd - p) : (size_t)(endBuf - p);
		if (lineLen >= 3 && p[0] == '-' && p[1] == '-' && p[2] == '-') {
			inTargetBlock = false;
			p += 3;
			if (p < endBuf && *p == '\n') p++;
			continue;
		}
		if (lineLen >= 2 && p[0] == 'Q' && p[1] == '\t') {
			currentId.clear();
			currentTitle.clear();
			/* Q, id, name, desc, status, pct */
			const char* f = p + 2;
			const char* lineEndQ = p + lineLen;
			const char* t0 = (const char*)memchr(f, '\t', (size_t)(lineEndQ - f));
			const char* t1 = nullptr;
			if (t0 && t0 - f > 0) currentId.assign(f, (size_t)(t0 - f));
			if (t0 && t0 + 1 < lineEndQ) {
				t1 = (const char*)memchr(t0 + 1, '\t', (size_t)(lineEndQ - (t0 + 1)));
				if (t1 && t1 - (t0 + 1) > 0) currentTitle.assign(t0 + 1, (size_t)(t1 - (t0 + 1)));
			}
			inTargetBlock = !wantId.empty() && wantId != "..." && ODOOM_QuestIdEqInsensitive(currentId, wantId);
			if (inTargetBlock) {
				trackerTitle = currentTitle;
				ODOOM_AppendQuestPctFromQLine(p, lineLen, trackerTitle);
				ODOOM_TruncateUtf8ForZScriptCVar(trackerTitle, ODOOM_QUEST_TRACKER_TITLE_MAX_UTF8);
				trackerObjective.clear();
			}
			p = lineEnd ? lineEnd + 1 : p + lineLen;
			continue;
		}
		if (lineLen >= 2 && p[0] == 'O' && p[1] == '\t' && inTargetBlock && trackerObjective.empty())
			ODOOM_ParseOlineTrackerProgress(p, lineLen, trackerObjective);
		p = lineEnd ? lineEnd + 1 : p + lineLen;
	}

	/* Profile ActiveQuestId may be stale (deleted quest), a sub-quest id not in top-level lines, or differ only by case — then trackerTitle stays empty and HUD stuck on "Loading...". Fall back to first top-level quest for display + progress. */
	if (!wantId.empty() && wantId != "..." && trackerTitle.empty() && totalTopLevelBlocks > 0) {
		const char* fp = questBuf;
		const char* fend = questBuf + n;
		std::string firstId, firstTitle;
		while (fp < fend && *fp) {
			const char* lineEnd = (const char*)memchr(fp, '\n', (size_t)(fend - fp));
			size_t lineLen = lineEnd ? (size_t)(lineEnd - fp) : (size_t)(fend - fp);
			if (lineLen >= 2 && fp[0] == 'Q' && fp[1] == '\t') {
				const char* f = fp + 2;
				const char* lineEndQ = fp + lineLen;
				const char* t0 = (const char*)memchr(f, '\t', (size_t)(lineEndQ - f));
				if (t0 && t0 - f > 0) firstId.assign(f, (size_t)(t0 - f));
				if (t0 && t0 + 1 < lineEndQ) {
					const char* t1 = (const char*)memchr(t0 + 1, '\t', (size_t)(lineEndQ - (t0 + 1)));
					if (t1 && t1 - (t0 + 1) > 0) firstTitle.assign(t0 + 1, (size_t)(t1 - (t0 + 1)));
				}
				break;
			}
			fp = lineEnd ? lineEnd + 1 : fp + lineLen;
		}
		if (!firstTitle.empty()) {
			trackerTitle = std::move(firstTitle);
			{
				const char* fp2 = questBuf;
				const char* fend2 = questBuf + n;
				while (fp2 < fend2 && *fp2) {
					const char* lineEnd = (const char*)memchr(fp2, '\n', (size_t)(fend2 - fp2));
					size_t lineLen = lineEnd ? (size_t)(lineEnd - fp2) : (size_t)(fend2 - fp2);
					if (lineLen >= 2 && fp2[0] == 'Q' && fp2[1] == '\t') {
						ODOOM_AppendQuestPctFromQLine(fp2, lineLen, trackerTitle);
						break;
					}
					fp2 = lineEnd ? lineEnd + 1 : fp2 + lineLen;
				}
			}
			ODOOM_TruncateUtf8ForZScriptCVar(trackerTitle, ODOOM_QUEST_TRACKER_TITLE_MAX_UTF8);
			wantId = firstId;
			if (trackerIdVar && trackerIdVar->GetRealType() == CVAR_String) {
				static std::string s_tracker_id_fallback;
				s_tracker_id_fallback = firstId;
				UCVarValue q; q.String = (char*)s_tracker_id_fallback.c_str();
				trackerIdVar->SetGenericRep(q, CVAR_String);
			}
		}
	}

	UCVarValue c;
	c.Int = totalFiltered;
	countVar->SetGenericRep(c, CVAR_Int);
	/* Only update tracker title when we have real data; empty list + no wantId => "No Active Quest Found"; empty list + wantId => "Loading quests..." (keep ids until data arrives). */
	if (trackerTitleVar && trackerTitleVar->GetRealType() == CVAR_String) {
		if (!trackerTitle.empty())
			{ UCVarValue t; t.String = (char*)trackerTitle.c_str(); trackerTitleVar->SetGenericRep(t, CVAR_String); }
		else if (wantId.empty())
		{
			UCVarValue t;
			if (totalTopLevelBlocks == 0)
				t.String = (char*)"No Active Quest Found";
			else
				t.String = (char*)"";
			trackerTitleVar->SetGenericRep(t, CVAR_String);
			if (totalTopLevelBlocks == 0)
			{
				if (trackerIdVar && trackerIdVar->GetRealType() == CVAR_String)
				{
					UCVarValue q; q.String = (char*)"";
					trackerIdVar->SetGenericRep(q, CVAR_String);
				}
				FBaseCVar* trackerActiveIdVar = FindCVar("odoom_quest_tracker_active_objective_id", nullptr);
				if (trackerActiveIdVar && trackerActiveIdVar->GetRealType() == CVAR_String)
				{
					UCVarValue o; o.String = (char*)"";
					trackerActiveIdVar->SetGenericRep(o, CVAR_String);
				}
			}
		}
		else if (totalTopLevelBlocks == 0)
		{
			UCVarValue t; t.String = (char*)"Loading quests...";
			trackerTitleVar->SetGenericRep(t, CVAR_String);
		}
	}
	if (trackerObjVar && trackerObjVar->GetRealType() == CVAR_String) {
		UCVarValue o; o.String = (char*)(trackerObjective.empty() ? "" : trackerObjective.c_str());
		trackerObjVar->SetGenericRep(o, CVAR_String);
	}
	/* Tracker objectives (Need/Progress dict lines) and active index for HUD cycle (O key). Skip when placeholder "..." (loading). */
	if (!wantId.empty() && wantId != "...") {
		FBaseCVar* trackerActiveIdVar = FindCVar("odoom_quest_tracker_active_objective_id", nullptr);
		ODOOM_PushTrackerProgressCvars(wantId.c_str());
		/* Persist tracker state to API only when ZScript sets odoom_quest_persist_active_now=1 (user pressed Enter on objective or K to set tracker). Avoids persisting wrong value from UI sync or CVar restore. */
		{
			FBaseCVar* persistNowVar = FindCVar("odoom_quest_persist_active_now", nullptr);
			if (persistNowVar && persistNowVar->GetRealType() == CVAR_Int && persistNowVar->GetGenericRep(CVAR_Int).Int != 0) {
				std::string cur_q, cur_o;
				if (trackerIdVar && trackerIdVar->GetRealType() == CVAR_String) {
					const char* c = trackerIdVar->GetGenericRep(CVAR_String).String;
					if (c) cur_q = c;
				}
				if (trackerActiveIdVar && trackerActiveIdVar->GetRealType() == CVAR_String) {
					const char* c = trackerActiveIdVar->GetGenericRep(CVAR_String).String;
					if (c) cur_o = c;
				}
				StarLogInfo("[Quests] ODOOM: Persisting tracker to API (user action): questId=%s objectiveId=%s", cur_q.c_str(), cur_o.c_str());
				ogengine_set_active_quest(cur_q.empty() ? nullptr : cur_q.c_str(), cur_o.empty() ? nullptr : cur_o.c_str());
				UCVarValue zero; zero.Int = 0;
				persistNowVar->SetGenericRep(zero, CVAR_Int);
			}
		}
	}
}

/** Max bytes for each quest detail list CVar (prereqs, objectives, subquests). */
static const size_t ODOOM_QUEST_DETAIL_CVAR_MAX = ODOOM_ZSCRIPT_CVAR_STRING_MAX_UTF8;
/** Requirements/progress can be many Need rows; same hard cap as other ZScript string CVars. */
static const size_t ODOOM_QUEST_DETAIL_REQUIREMENTS_CVAR_MAX = ODOOM_ZSCRIPT_CVAR_STRING_MAX_UTF8;

/** When odoom_quest_detail_quest_id is set, fill prereqs/objectives/subquests CVars from STAR API for the 2nd (detail) popup. */
static void ODOOM_RefreshQuestDetailCVars(void) {
	FBaseCVar* idVar = FindCVar("odoom_quest_detail_quest_id", nullptr);
	if (!idVar || idVar->GetRealType() != CVAR_String) return;
	const char* id = idVar->GetGenericRep(CVAR_String).String;
	if (!id || !id[0]) return;

	FBaseCVar* prereqVar = FindCVar("odoom_quest_detail_prereqs", nullptr);
	FBaseCVar* objVar = FindCVar("odoom_quest_detail_objectives", nullptr);
	FBaseCVar* subVar = FindCVar("odoom_quest_detail_subquests", nullptr);
	FBaseCVar* reqVar = FindCVar("odoom_quest_detail_requirements", nullptr);
	FBaseCVar* selObjVar = FindCVar("odoom_quest_detail_selected_objective_id", nullptr);
	if (!prereqVar || !objVar || !subVar || !reqVar || !selObjVar) return;

	static char buf[1024];
	int nr = ogengine_get_quest_prereqs_string(id, buf, sizeof(buf));
	if (nr < 0) nr = 0;
	if (nr >= (int)sizeof(buf)) nr = (int)sizeof(buf) - 1;
	buf[nr] = '\0';
	size_t len = (size_t)nr;
	if (len > ODOOM_QUEST_DETAIL_CVAR_MAX) len = ODOOM_QUEST_DETAIL_CVAR_MAX;
	static std::string s_prereqs;
	s_prereqs.assign(buf, len);
	UCVarValue vp; vp.String = (char*)s_prereqs.c_str();
	prereqVar->SetGenericRep(vp, CVAR_String);

	int no = ogengine_get_quest_objectives_string(id, buf, sizeof(buf));
	if (no < 0) no = 0;
	if (no >= (int)sizeof(buf)) no = (int)sizeof(buf) - 1;
	buf[no] = '\0';
	len = (size_t)no;
	if (len > ODOOM_QUEST_DETAIL_CVAR_MAX) len = ODOOM_QUEST_DETAIL_CVAR_MAX;
	static std::string s_obj;
	s_obj.assign(buf, len);
	UCVarValue vo; vo.String = (char*)s_obj.c_str();
	objVar->SetGenericRep(vo, CVAR_String);

	int ns = ogengine_get_quest_sub_quests_string(id, buf, sizeof(buf));
	if (ns < 0) ns = 0;
	if (ns >= (int)sizeof(buf)) ns = (int)sizeof(buf) - 1;
	buf[ns] = '\0';
	len = (size_t)ns;
	if (len > ODOOM_QUEST_DETAIL_CVAR_MAX) len = ODOOM_QUEST_DETAIL_CVAR_MAX;
	static std::string s_sub;
	s_sub.assign(buf, len);
	UCVarValue vs; vs.String = (char*)s_sub.c_str();
	subVar->SetGenericRep(vs, CVAR_String);

	const char* selObj = selObjVar->GetRealType() == CVAR_String ? selObjVar->GetGenericRep(CVAR_String).String : nullptr;
	if (!selObj) selObj = "";
	static char reqBuf[4096];
	int nreq = ogengine_get_quest_objective_requirements_string(id, selObj, reqBuf, sizeof(reqBuf));
	if (nreq < 0) nreq = 0;
	if (nreq >= (int)sizeof(reqBuf)) nreq = (int)sizeof(reqBuf) - 1;
	reqBuf[nreq] = '\0';
	len = (size_t)nreq;
	if (len > ODOOM_QUEST_DETAIL_REQUIREMENTS_CVAR_MAX) len = ODOOM_QUEST_DETAIL_REQUIREMENTS_CVAR_MAX;
	static std::string s_req;
	s_req.assign(reqBuf, len);
	UCVarValue vr; vr.String = (char*)s_req.c_str();
	reqVar->SetGenericRep(vr, CVAR_String);
}

static void ODOOM_OnAuthDone(void* user_data);
static void ODOOM_OnSendItemDone(void* user_data);
static void ODOOM_OnUseItemDone(void* user_data);

static void StarLogInfo(const char* fmt, ...);
static void StarLogError(const char* fmt, ...);

/** C# client flushes add_item queue in background; no sync started from ODOOM. */
static void ODOOM_StartInventorySyncIfNeeded(void) {
	/* No-op: heavy lifting (sync, local delta, multithreading) is in C# StarApiClient. */
}

/** Called from C# client when an async operation completes (e.g. ProfileLoaded after restore or refresh). Run on client thread; we only set a flag and let the frame pump apply it on the main thread. */
static void ODOOM_StarApiOperationCallback(ogengine_result_t result, int operation_type, void* user_data) {
	(void)user_data;
	if (operation_type == OGENGINE_OP_PROFILE_LOADED && result == OGENGINE_SUCCESS)
		g_odoom_profile_loaded_pending = true;
	if (operation_type == OGENGINE_OP_PROFILE_LOADED && result != OGENGINE_SUCCESS)
		g_star_profile_error_pending = (int)result;
	if (operation_type == OGENGINE_OP_GET_INVENTORY) {
		ogengine_item_list_t* list = nullptr;
		if (result == OGENGINE_SUCCESS)
			ogengine_get_inventory(&list);
		ogengine_sync_inventory_deliver_result(list, result, result != OGENGINE_SUCCESS ? ogengine_get_last_error() : nullptr);
		g_odoom_inventory_refresh_pending = true;
	}
	if (operation_type == OGENGINE_OP_QUESTS_CACHE_REFRESHED && result == OGENGINE_SUCCESS)
		g_odoom_quests_cache_refresh_pending = true;
}

/** Called from main thread by ogengine_sync_pump() when auth completes. */
static void ODOOM_OnAuthDone(void* user_data) {
	(void)user_data;
	int success = 0;
	char username_buf[64] = {};
	char avatar_id_buf[64] = {};
	char error_buf[256] = {};
	if (!ogengine_sync_auth_get_result(&success, username_buf, sizeof(username_buf), avatar_id_buf, sizeof(avatar_id_buf), error_buf, sizeof(error_buf)))
		return;
	char jwt_buf[2048] = {};
	ogengine_sync_auth_get_result_jwt(jwt_buf, sizeof(jwt_buf));
	g_star_async_auth_pending = false;
	if (success) {
		/* Persist JWT from auth result so oasisstar.json has jwt_token for autobeamin (avoids relying on get_current_jwt export). */
		if (jwt_buf[0]) {
			std::strncpy(g_odoom_saved_jwt, jwt_buf, sizeof(g_odoom_saved_jwt) - 1);
			g_odoom_saved_jwt[sizeof(g_odoom_saved_jwt) - 1] = '\0';
		}
		g_star_initialized = true;
		g_star_frames_since_beamin = 0;  /* Grace period: don't consume keys on door checks for a few seconds after beamin. */
		g_star_just_beamed_in = true;    /* Next frame: refresh gold/silver key CVars so OQ keys appear with Doom keycards. */
		ODOOM_ResetCrossGameBeamTransferState();
		g_star_logged_runtime_auth_failure = false;
		g_star_logged_missing_auth_config = false;
		g_star_effective_username = username_buf;
		g_star_effective_avatar_id = avatar_id_buf;
		g_star_config.avatar_id = g_star_effective_avatar_id.empty() ? nullptr : g_star_effective_avatar_id.c_str();
		odoom_star_username = g_star_effective_username.c_str();
		StarApplyBeamFacePreference();
		/* Obsolete: ogengine_refresh_avatar_xp() redundant with ogengine_refresh_avatar_profile() which does same GET and also loads quest/objective + callback. */
		// if (!g_star_refresh_xp_called_this_session) {
		// 	g_star_refresh_xp_called_this_session = true;
		// 	ogengine_refresh_avatar_xp();
		// }
		/* Load avatar (XP + active quest/objective) so we can restore tracker state. Profile load is async so get_active_quest_id is not ready yet; show "Loading..." immediately so tracker appears (like Quake). */
		ogengine_refresh_avatar_profile();
		{
			/* Placeholder tracker id so HUD shows "Loading..." before profile returns; frame pump will replace with real id when get_active_quest_id returns. */
			static const char s_tracker_loading_placeholder[] = "...";
			FBaseCVar* trackerIdVar = FindCVar("odoom_quest_tracker_quest_id", nullptr);
			if (trackerIdVar && trackerIdVar->GetRealType() == CVAR_String) {
				UCVarValue u; u.String = (char*)s_tracker_loading_placeholder;
				trackerIdVar->SetGenericRep(u, CVAR_String);
			}
			FBaseCVar* titleVar = FindCVar("odoom_quest_tracker_title", nullptr);
			if (titleVar && titleVar->GetRealType() == CVAR_String) {
				UCVarValue t; t.String = (char*)"Loading...";
				titleVar->SetGenericRep(t, CVAR_String);
			}
			char qid[64] = {};
			char oid[64] = {};
			if (ogengine_get_active_quest_id(qid, sizeof(qid)) && qid[0]) {
				if (trackerIdVar && trackerIdVar->GetRealType() == CVAR_String) {
					UCVarValue u; u.String = qid;
					trackerIdVar->SetGenericRep(u, CVAR_String);
				}
				if (ogengine_get_active_objective_id(oid, sizeof(oid)) && oid[0]) {
					FBaseCVar* v = FindCVar("odoom_quest_tracker_active_objective_id", nullptr);
					if (v && v->GetRealType() == CVAR_String) {
						UCVarValue u; u.String = oid;
						v->SetGenericRep(u, CVAR_String);
					}
				}
			}
			/* Quest list fetch: avoid duplicate GET — AuthenticateAsync already Invalidate+Request; JWT restore uses profile-loaded path below. */
			ODOOM_RefreshQuestCVars();  /* push once immediately in case cache already has data */
		}
		/* Persist session to oasisstar.json immediately so we stay logged in after restart (or if game crashes before exit). */
		ODOOM_SaveStarConfigToFiles();
		/* C# client flushes queued add_item jobs in background; overlay will refresh from get_inventory when opened. */
		Printf(PRINT_NONOTIFY, "Beam-in successful. Cross-game features enabled.\n");
	} else {
		g_star_init_failed_this_session = true;  /* Stop per-tic ogengine_sync_auth_start from PlayerHasKey / doors until explicit "star beamin". */
		const char* err = error_buf[0] ? error_buf : ogengine_get_last_error();
		const char* msg = err && err[0] ? err : "(unknown)";
		odoom_star_username = "";  /* Clear "Beaming in..." so status bar shows "Beamed In: None". */
		/* Show error in console once. */
		static std::string s_last_beam_in_error;
		std::string current(msg);
		if (current != s_last_beam_in_error) {
			s_last_beam_in_error = current;
			Printf(PRINT_NONOTIFY, "Beam-in failed: %s\n", msg);
		}
		/* Show error on screen once via toast so user sees it even if console is closed. */
		FBaseCVar* toastMsgCv = FindCVar("odoom_star_toast_message", nullptr);
		FBaseCVar* toastFramesCv = FindCVar("odoom_star_toast_frames", nullptr);
		if (toastMsgCv && toastMsgCv->GetRealType() == CVAR_String && toastFramesCv && toastFramesCv->GetRealType() == CVAR_Int) {
			char toastBuf[256];
			std::snprintf(toastBuf, sizeof(toastBuf), "Beam-in failed: %s", msg);
			UCVarValue vMsg; vMsg.String = toastBuf;
			toastMsgCv->SetGenericRep(vMsg, CVAR_String);
			UCVarValue vFrames; vFrames.Int = 175;  /* ~5 s at 35 fps */
			toastFramesCv->SetGenericRep(vFrames, CVAR_Int);
		}
	}
}

/** Called from main thread by ogengine_sync_pump() when send-item completes (same pattern as Quake). */
static void ODOOM_OnSendItemDone(void* user_data) {
	(void)user_data;
	int success = 0;
	char err_buf[384] = {};
	if (!ogengine_sync_send_item_get_result(&success, err_buf, sizeof(err_buf)))
		return;
	static char s_send_status_buf[384];
	if (success) {
		std::strncpy(s_send_status_buf, "Item sent.", sizeof(s_send_status_buf) - 1);
		s_send_status_buf[sizeof(s_send_status_buf) - 1] = '\0';
		Printf(PRINT_NONOTIFY, "Item sent.\n");
		ODOOM_RefreshOverlayFromClient();
		g_odoom_last_sent_item_name.clear();
		g_odoom_last_sent_qty = 0;
	} else {
		std::snprintf(s_send_status_buf, sizeof(s_send_status_buf), "Send failed: %s", err_buf[0] ? err_buf : "Unknown error");
		Printf(PRINT_NONOTIFY, "Send failed: %s\n", err_buf[0] ? err_buf : "Unknown error");
		g_odoom_last_sent_item_name.clear();
		g_odoom_last_sent_qty = 0;
	}
	FBaseCVar* statusVar = FindCVar("odoom_send_status", nullptr);
	if (statusVar && statusVar->GetRealType() == CVAR_String) {
		UCVarValue val; val.String = s_send_status_buf;
		statusVar->SetGenericRep(val, CVAR_String);
	}
	/* Do NOT refetch inventory here; we updated the cache above. Keeps API hits to minimum. */
}

/** Strip UI-only [NFT] / [BOSSNFT] prefix so we match API-stored names. */
static std::string ODOOM_StripNftDisplayPrefix(const std::string& name) {
	const size_t np = (size_t)(-1);
	if (name.empty()) return name;
	size_t start = name.find_first_not_of(" \t");
	if (start == np) return name;
	size_t len = name.size() - start;
	if (len >= 6 && name.compare(start, 6, "[NFT] ") == 0)
		return name.substr(start + 6);
	if (len >= 10 && name.compare(start, 10, "[BOSSNFT] ") == 0)
		return name.substr(start + 10);
	return name;
}

/** Parse (+X) from name/description (like OQUAKE). Returns 0 if not found. */
static int ODOOM_ParseAmountFromDescription(const std::string& s) {
	size_t pos = s.find(" (+");
	if (pos == std::string::npos) return 0;
	pos += 3;
	if (pos >= s.size()) return 0;
	char* end = nullptr;
	long v = strtol(s.c_str() + pos, &end, 10);
	if (end == s.c_str() + pos || v <= 0 || v > 9999) return 0;
	return (int)v;
}

/** Returns true if using this item would exceed config max health/armor (or already at max). Sets *out_msg to the message to show.
 *  If description is non-empty and contains (+X), that amount is used; otherwise name-based heuristics. */
static bool ODOOM_WouldUseExceedMax(const std::string& name, const std::string& type, const char** out_msg, const char* description = nullptr) {
	*out_msg = nullptr;
	FLevelLocals* level = primaryLevel;
	if (!level) return false;
	player_t* player = level->GetConsolePlayer();
	if (!player || !player->mo) return false;
	const size_t np = (size_t)(-1);
	std::string n = ODOOM_StripNftDisplayPrefix(name);
	/* Megasphere / OASIS.MegaHealthArmor: +200 HP and +200 armor in one STAR row */
	if (ODOOM_NameEqualsCanon(n, kOasisMegaHealthArmor) || n.find("Mega Sphere") != np) {
		int configMaxH = 200, configMaxA = 200;
		{ FBaseCVar* v = FindCVar("odoom_star_max_health", nullptr); if (v && v->GetRealType() == CVAR_Int) configMaxH = v->GetGenericRep(CVAR_Int).Int; if (configMaxH <= 0) configMaxH = 200; }
		{ FBaseCVar* v = FindCVar("odoom_star_max_armor", nullptr); if (v && v->GetRealType() == CVAR_Int) configMaxA = v->GetGenericRep(CVAR_Int).Int; if (configMaxA <= 0) configMaxA = 200; }
		const int dh = 200, da = 200;
		int curH = player->mo->health;
		AActor* arm = player->mo->FindInventory(FName("BasicArmor"), true);
		int curA = arm ? arm->IntVar(FName("Amount")) : 0;
		if (curH >= configMaxH) { *out_msg = "You cannot use this because you are already at max health."; return true; }
		if (curH + dh > configMaxH) { *out_msg = "You cannot use this because you are already at max health."; return true; }
		if (curA >= configMaxA) { *out_msg = "You cannot use this because you are already at max armor."; return true; }
		if (curA + da > configMaxA) { *out_msg = "You cannot use this because you are already at max armor."; return true; }
		return false;
	}
	const bool isHealth = (type.find("Health") != np || type.find("health") != np ||
		n.find("Stimpack") != np || n.find("Medikit") != np || n.find("Health Bonus") != np ||
		n.find("Soul") != np || n.find("Mega") != np || n.find("Health") != np);
	const bool isArmor = (type.find("Armor") != np || type.find("armor") != np ||
		n.find("Armor") != np || n.find("Blue") != np || n.find("Green") != np || n.find("Yellow") != np);
	int configMaxH = 200, configMaxA = 200;
	{ FBaseCVar* v = FindCVar("odoom_star_max_health", nullptr); if (v && v->GetRealType() == CVAR_Int) configMaxH = v->GetGenericRep(CVAR_Int).Int; if (configMaxH <= 0) configMaxH = 200; }
	{ FBaseCVar* v = FindCVar("odoom_star_max_armor", nullptr); if (v && v->GetRealType() == CVAR_Int) configMaxA = v->GetGenericRep(CVAR_Int).Int; if (configMaxA <= 0) configMaxA = 200; }
	if (isHealth) {
		int amount = (description && description[0]) ? ODOOM_ParseAmountFromDescription(std::string(description)) : 0;
		if (amount <= 0) amount = ODOOM_ParseAmountFromDescription(n);
		if (amount <= 0) {
			if (n.find("Stimpack") != np) amount = 10;
			else if (n.find("Medikit") != np) amount = 25;
			else if (n.find("Health Bonus") != np) amount = 1;
			else if (ODOOM_NameEqualsCanon(n, kOasisMegaHealth) || n.find("Soul Sphere") != np || n.find("Soul") != np) amount = 100;
			else if (n.find("Mega") != np && (n.find("Sphere") != np || n.find("Health") != np)) amount = 200;
			else if (n.find("Large Health") != np) amount = 50;
			else if (n.find("Mega Health") != np) amount = 100;
			else if (n.find("Health") != np) amount = 25;
		}
		int cur = player->mo->health;
		if (cur >= configMaxH) { *out_msg = "You cannot use this because you are already at max health."; return true; }
		if (cur + amount > configMaxH) { *out_msg = "You cannot use this because you are already at max health."; return true; }
	}
	if (isArmor) {
		int amount = ODOOM_ParseAmountFromDescription(n);
		if (amount <= 0) {
			if (n.find("Blue") != np || n.find("Mega") != np) amount = 200;
			else if (n.find("Green") != np || n.find("Yellow") != np) amount = 100;
			else amount = 100;
		}
		AActor* arm = player->mo->FindInventory(FName("BasicArmor"), true);
		int cur = arm ? arm->IntVar(FName("Amount")) : 0;
		if (cur >= configMaxA) { *out_msg = "You cannot use this because you are already at max armor."; return true; }
		if (cur + amount > configMaxA) { *out_msg = "You cannot use this because you are already at max armor."; return true; }
	}
	return false;
}

/** Apply health or armor to the console player when using a Health/Armor item from STAR inventory.
 *  Use-from-inventory ALWAYS adds the item's amount; (+X) in name/description overrides name-based amount (like OQUAKE). */
static void ODOOM_ApplyHealthOrArmor(const std::string& name, const std::string& type, const char* description = nullptr) {
	FLevelLocals* level = primaryLevel;
	if (!level) return;
	player_t* player = level->GetConsolePlayer();
	if (!player || !player->mo) return;
	g_star_deferred_apply_health = false;
	g_star_deferred_apply_armor = false;
	g_star_deferred_health_value = -1;
	g_star_deferred_armor_value = -1;
	const size_t np = (size_t)(-1);
	std::string n = ODOOM_StripNftDisplayPrefix(name);
	if (ODOOM_NameEqualsCanon(n, kOasisMegaHealthArmor) || n.find("Mega Sphere") != np) {
		int configMaxH = 200, configMaxA = 200;
		{ FBaseCVar* v = FindCVar("odoom_star_max_health", nullptr); if (v && v->GetRealType() == CVAR_Int) configMaxH = v->GetGenericRep(CVAR_Int).Int; if (configMaxH <= 0) configMaxH = 200; }
		{ FBaseCVar* v = FindCVar("odoom_star_max_armor", nullptr); if (v && v->GetRealType() == CVAR_Int) configMaxA = v->GetGenericRep(CVAR_Int).Int; if (configMaxA <= 0) configMaxA = 200; }
		const int dh = 200, da = 200;
		if (P_GiveBody(player->mo, dh, configMaxH)) {
			g_star_deferred_apply_health = true;
			g_star_deferred_health_value = player->mo->health;
			Printf(PRINT_HIGH, "STAR: used %s, health now %d\n", n.c_str(), player->mo->health);
		}
		AActor* arm = player->mo->FindInventory(FName("BasicArmor"), true);
		if (arm) {
			int& a = arm->IntVar(FName("Amount"));
			{ int newA = a + da; int cap = configMaxA; a = (newA < cap) ? newA : cap; }
			g_star_deferred_apply_armor = true;
			g_star_deferred_armor_value = a;
			Printf(PRINT_HIGH, "STAR: used %s, armor now %d\n", n.c_str(), a);
		}
		return;
	}
	const bool isHealth = (type.find("Health") != np || type.find("health") != np ||
		n.find("Stimpack") != np || n.find("Medikit") != np || n.find("Health Bonus") != np ||
		n.find("Soul") != np || n.find("Mega") != np || n.find("Health") != np);
	const bool isArmor = (type.find("Armor") != np || type.find("armor") != np ||
		n.find("Armor") != np || n.find("Blue") != np || n.find("Green") != np || n.find("Yellow") != np);
	int configMaxH = 200, configMaxA = 200;
	{ FBaseCVar* v = FindCVar("odoom_star_max_health", nullptr); if (v && v->GetRealType() == CVAR_Int) configMaxH = v->GetGenericRep(CVAR_Int).Int; if (configMaxH <= 0) configMaxH = 200; }
	{ FBaseCVar* v = FindCVar("odoom_star_max_armor", nullptr); if (v && v->GetRealType() == CVAR_Int) configMaxA = v->GetGenericRep(CVAR_Int).Int; if (configMaxA <= 0) configMaxA = 200; }
	if (isHealth) {
		int amount = (description && description[0]) ? ODOOM_ParseAmountFromDescription(std::string(description)) : 0;
		if (amount <= 0) amount = ODOOM_ParseAmountFromDescription(n);
		if (amount <= 0) {
			if (n.find("Stimpack") != np) amount = 10;
			else if (n.find("Medikit") != np) amount = 25;
			else if (n.find("Health Bonus") != np) amount = 1;
			else if (ODOOM_NameEqualsCanon(n, kOasisMegaHealth) || n.find("Soul Sphere") != np || n.find("Soul") != np) amount = 100;
			else if (n.find("Mega") != np && (n.find("Sphere") != np || n.find("Health") != np)) amount = 200;
			else if (n.find("Large Health") != np) amount = 50;
			else if (n.find("Mega Health") != np) amount = 100;
			else if (n.find("Health") != np) amount = 25;
		}
		/* Use engine path so HUD updates; config max allows over 200 when set higher. */
		if (P_GiveBody(player->mo, amount, configMaxH)) {
			g_star_deferred_apply_health = true;
			g_star_deferred_health_value = player->mo->health;
			Printf(PRINT_HIGH, "STAR: used %s, health now %d\n", n.c_str(), player->mo->health);
		}
	}
	if (isArmor) {
		int amount = (description && description[0]) ? ODOOM_ParseAmountFromDescription(std::string(description)) : 0;
		if (amount <= 0) amount = ODOOM_ParseAmountFromDescription(n);
		if (amount <= 0) {
			if (n.find("Blue") != np || n.find("Mega") != np) amount = 200;
			else if (n.find("Green") != np || n.find("Yellow") != np) amount = 100;
			else amount = 100;
		}
		AActor* arm = player->mo->FindInventory(FName("BasicArmor"), true);
		if (arm) {
			int& a = arm->IntVar(FName("Amount"));
			{ int newA = a + amount; int cap = configMaxA; a = (newA < cap) ? newA : cap; }
			g_star_deferred_apply_armor = true;
			g_star_deferred_armor_value = a;
			Printf(PRINT_HIGH, "STAR: used %s, armor now %d\n", n.c_str(), a);
		}
	}
}

/** Find first health (want_health true) or armor (want_health false) item in STAR inventory. Returns true if found and sets out_name/out_type. */
static bool ODOOM_FindFirstHealthOrArmorInInventory(bool want_health, std::string* out_name, std::string* out_type) {
	ogengine_item_list_t* list = nullptr;
	if (ogengine_get_inventory(&list) != OGENGINE_SUCCESS || !list || !list->items) return false;
	const size_t np = (size_t)(-1);
	for (size_t i = 0; i < list->count; i++) {
		const char* n = list->items[i].name;
		const char* t = list->items[i].item_type;
		if (!n || !t) continue;
		std::string name(n);
		std::string type(t);
		bool is_health = (type.find("Health") != np || type.find("health") != np ||
			name.find("Stimpack") != np || name.find("Medikit") != np || name.find("Health Bonus") != np ||
			name.find("Soul") != np || name.find("Mega") != np || name.find("Health") != np);
		bool is_armor = (type.find("Armor") != np || type.find("armor") != np ||
			name.find("Armor") != np || name.find("Blue") != np || name.find("Green") != np || name.find("Yellow") != np);
		bool is_mega_combo = ODOOM_NameEqualsCanon(name, kOasisMegaHealthArmor) || name.find("Mega Sphere") != np;
		if (want_health && is_health) { *out_name = name; *out_type = type; ogengine_free_item_list(list); return true; }
		if (!want_health && is_armor && !is_mega_combo) { *out_name = name; *out_type = type; ogengine_free_item_list(list); return true; }
	}
	ogengine_free_item_list(list);
	return false;
}

/** Called when use-item from inventory (E on STAR row) completes. Defer Health/Armor apply to next frame so the engine does not overwrite it. */
static void ODOOM_OnUseItemFromInventoryDone(void* user_data) {
	(void)user_data;
	int success = 0;
	char err_buf[384] = {};
	if (!ogengine_sync_use_item_get_result(&success, err_buf, sizeof(err_buf)))
		return;
	if (success && !g_star_use_pending_name.empty()) {
		g_star_deferred_apply_name = g_star_use_pending_name;
		g_star_deferred_apply_type = g_star_use_pending_type;
		g_star_deferred_apply_description = g_star_use_pending_description;
		g_star_deferred_apply_frames = 35; /* re-apply for ~1 sec so engine/voodoo overwrites don't revert health */
	}
	g_star_use_pending_name.clear();
	g_star_use_pending_type.clear();
	g_star_use_pending_description.clear();
	if (success)
		ODOOM_RefreshOverlayFromClient();
	else if (err_buf[0])
		StarLogError("ogengine_use_item failed: %s", err_buf);
}

/** Called from main thread by ogengine_sync_pump() when use-item (e.g. door key) completes. */
struct ODoorRequest {
    int lock = 0, remote = 0;
    bool approved = false;
    const FLevelLocals* level = nullptr;
    std::string map, avatar, username;

    bool Current() const {
        return lock && g_star_initialized && level && level == primaryLevel &&
            map == level->MapName.GetChars() && avatar == g_star_effective_avatar_id &&
            username == g_star_effective_username;
    }
};
static ODoorRequest sharedDoor;

static void ODOOM_OnUseItemDone(void* user_data) {
    (void)user_data;
    int success = 0;
    char error[384] = {};
    if (!ogengine_sync_use_item_get_result(&success, error, sizeof(error))) return;
    if (!sharedDoor.Current()) { sharedDoor = {}; return; }
    if (success) {
        sharedDoor.approved = true;
        ODOOM_RefreshOverlayFromClient();
        ODOOM_SetToastMessage("Key accepted. Use the door again.");
    } else {
        sharedDoor = {};
        ODOOM_SetToastMessage("Door locked. Check your key and connection.");
    }
}

static bool ODOOM_AnyStarPopupOpenForHudToggle(void);
static void ODOOM_FlipHudIntCVarImpl(const char* cvarName);
static void ODOOM_FlipHudIntCVar(const char* cvarName);


/*=============================================================================
 * OASIS Omniverse Hub — protocol lives in ogengine_hub_frame (OGEngineClient);
 * this only applies its decisions to the engine. See Docs/OMNIVERSE_HUB_IPC.md.
 *===========================================================================*/

static std::string g_hub_pending_map;
static float g_hub_pending_x = 0, g_hub_pending_y = 0, g_hub_pending_z = 0;
static bool g_hub_pending_spawn = false;

static void ODOOM_HubApplyPendingSpawn(void) {
	if (!g_hub_pending_spawn) return;
	FLevelLocals* level = primaryLevel;
	AActor* mo = players[consoleplayer].mo;
	if (!level || !mo) return;
	if (!g_hub_pending_map.empty() && strcasecmp(level->MapName.GetChars(), g_hub_pending_map.c_str()) != 0) return;
	if (g_hub_pending_x != 0 || g_hub_pending_y != 0 || g_hub_pending_z != 0)
		P_TeleportMove(mo, DVector3(g_hub_pending_x, g_hub_pending_y, g_hub_pending_z), false);
	g_hub_pending_spawn = false;
	g_hub_pending_map.clear();
}

static void ODOOM_HubBridgeFrame(void) {
	ODOOM_HubApplyPendingSpawn();
	if (!g_star_initialized) return;

	FLevelLocals* level = primaryLevel;
	ogengine_hub_frame_t hub;
	if (!paused && level && players[consoleplayer].mo && !g_hub_pending_spawn)
		ogengine_hub_position("ODOOM", level->MapName.GetChars(), (float)players[consoleplayer].mo->X(), (float)players[consoleplayer].mo->Y());
	static std::chrono::steady_clock::time_point statsUntil;
	const auto now = std::chrono::steady_clock::now();
    static std::chrono::steady_clock::time_point nextSectorCheck;
    if (now >= nextSectorCheck && !paused && !demoplayback && gamestate == GS_LEVEL &&
        level && !g_hub_pending_spawn && players[consoleplayer].playerstate == PST_LIVE)
    {
        nextSectorCheck = now + std::chrono::milliseconds(100);
        auto* actor = players[consoleplayer].mo;
        auto* tracker = FindCVar("odoom_quest_tracker_quest_id", nullptr);
        if (actor && actor->Sector && tracker && tracker->GetRealType() == CVAR_String)
        {
            const char* id = tracker->GetGenericRep(CVAR_String).String;
            if (id && *id)
            {
                int tag = ogengine_quest_sector(id, "ODOOM", level->MapName.GetChars(), 0);
                if (tag > 0 && level->SectorHasTag(actor->Sector, tag))
                    ogengine_quest_sector(id, "ODOOM", level->MapName.GetChars(), tag);
            }
        }
    }
	const int flags = ogengine_hub_frame("ODOOM", level ? level->MapName.GetChars() : "", paused ? 1 : 0, &hub);
	if (flags) statsUntil = (flags & 2) ? now + std::chrono::seconds(2) : now;
	const int shared = now < statsUntil ? 1 : 0;
	if (odoom_hub_stats != shared) odoom_hub_stats = shared;
	if (!flags) return;

	if ((hub.pause_change > 0 && !paused) || (hub.pause_change < 0 && paused))
		C_DoCommand("pause");

	if (hub.has_arrive) {
		g_hub_pending_x = hub.x; g_hub_pending_y = hub.y; g_hub_pending_z = hub.z;
		g_hub_pending_spawn = true;
		g_hub_pending_map = hub.arrive_map;
		if (hub.arrive_map[0]) {
			std::string cmd = std::string("map ") + hub.arrive_map;
			C_DoCommand(cmd.c_str());
		}
		StarLogInfo("Hub arrive: map=%s pos=%.0f/%.0f/%.0f", hub.arrive_map[0] ? hub.arrive_map : "(current)", hub.x, hub.y, hub.z);
	}
}

/** Called every frame from the main loop (see patch_uzdoom_engine.ps1: d_main and g_game). Must run so send/auth/inventory callbacks are invoked. */
void ODOOM_InventoryInputCaptureFrame(void)
{
	ODOOM_HubBridgeFrame();

	/* Deferred health/armor is applied in ODOOM_PostTic (after the tic) so the HUD is not overwritten. */

	/* Decrement toast frame counters so ZScript shows messages for their duration. */
	{
		FBaseCVar* toastFramesCv = FindCVar("odoom_star_toast_frames", nullptr);
		if (toastFramesCv && toastFramesCv->GetRealType() == CVAR_Int) {
			int f = toastFramesCv->GetGenericRep(CVAR_Int).Int;
			if (f > 0) {
				UCVarValue v; v.Int = f - 1;
				toastFramesCv->SetGenericRep(v, CVAR_Int);
			}
		}
		FBaseCVar* pickupFramesCv = FindCVar("odoom_star_pickup_toast_frames", nullptr);
		if (pickupFramesCv && pickupFramesCv->GetRealType() == CVAR_Int) {
			int f = pickupFramesCv->GetGenericRep(CVAR_Int).Int;
			if (f > 0) {
				UCVarValue v; v.Int = f - 1;
				pickupFramesCv->SetGenericRep(v, CVAR_Int);
			}
		}
	}

	ogengine_sync_pump();
	{
		char message[512];
		int changed = oglib_edge_finish_change(&g_edge_settings, message, sizeof(message));
		if (changed != 0) {
			if (changed == 1) ODOOM_SaveStarConfigToFiles();
			ODOOM_SetToastMessage(message);
			Printf(PRINT_NONOTIFY, "[OASIS] %s\n", message);
		}
	}
	if (g_star_profile_error_pending.exchange(0)) {
		g_star_restore_pending = false;
		owKills = 0;
		g_star_initialized = false;
		sharedDoor = {};
		g_star_init_failed_this_session = true;
		odoom_star_username = "";
		Printf(PRINT_NONOTIFY, "Beam-in failed: %s\n", ogengine_get_last_error());
	}
	if (g_star_restore_pending && g_odoom_profile_loaded_pending) {
		g_star_restore_pending = false;
		g_star_initialized = true;
		g_star_just_beamed_in = true;
		char name[256] = {};
		ogengine_get_current_username(name, sizeof(name));
		g_star_effective_username = name;
		odoom_star_username = name;
		ODOOM_SaveStarConfigToFiles();
	}
	if (g_star_client_ready) {
		ogengine_get_edge_status(&g_edge_status);
		char edge_status[96];
		oglib_edge_status_text(&g_edge_status, ogengine_get_edge_capabilities(), edge_status, sizeof(edge_status));
		odoom_star_edge_status = edge_status;
	}
	if (g_star_initialized && !g_star_async_auth_pending && !g_star_restore_pending) {
		char notification[256];
		if (ogengine_poll_edge_notification(notification, sizeof(notification)) == 1) {
			ODOOM_SetToastMessage(notification);
			Printf(PRINT_NONOTIFY, "[OASIS] %s\n", notification);
		}
	}

	/* --- cross-game spawn poll --- */
	{
		char entity_id[128];
		float sx, sy, sz;
		if (ogengine_poll_spawn_event(entity_id, sizeof(entity_id), &sx, &sy, &sz))
		{
			oglib_log(OGLIB_LOG_INFO, "OASIS SpawnEvent: %s at %.0f/%.0f/%.0f", entity_id, sx, sy, sz);
			FString summonCmd;
			summonCmd.Format("summon %s", entity_id);
			C_DoCommand(summonCmd.GetChars());
			ogengine_confirm_spawn(entity_id);
		}
	}

	/* --- cross-game event poll --- */
	{
		char evt_json[4096];
		while (ogengine_poll_cross_game_event(evt_json, sizeof(evt_json)))
		{
			char evt_type[64] = "";
			ODOOM_ExtractJsonValue(evt_json, "EventType", evt_type, sizeof(evt_type));
			if (strcmp(evt_type, "ShowNarration") == 0) {
				char narration[512] = "";
				ODOOM_ExtractJsonValue(evt_json, "NarrationText", narration, sizeof(narration));
				if (narration[0]) {
					FBaseCVar* toastMsgCv    = FindCVar("odoom_star_toast_message", nullptr);
					FBaseCVar* toastFramesCv = FindCVar("odoom_star_toast_frames",  nullptr);
					if (toastMsgCv && toastMsgCv->GetRealType() == CVAR_String &&
					    toastFramesCv && toastFramesCv->GetRealType() == CVAR_Int) {
						UCVarValue vMsg;    vMsg.String = narration;
						UCVarValue vFrames; vFrames.Int = 210; /* ~6 s at 35 fps */
						toastMsgCv->SetGenericRep(vMsg, CVAR_String);
						toastFramesCv->SetGenericRep(vFrames, CVAR_Int);
					}
				}
			} else if (strcmp(evt_type, "PlayAudio") == 0) {
				char audio_url[256] = "";
				char audio_title[128] = "";
				ODOOM_ExtractJsonValue(evt_json, "AudioUrl",   audio_url,   sizeof(audio_url));
				ODOOM_ExtractJsonValue(evt_json, "AudioTitle", audio_title, sizeof(audio_title));
				oasis_open_url(audio_url);
				if (audio_title[0]) ODOOM_SetToastMessage(audio_title);
				oglib_log(OGLIB_LOG_INFO, "OASIS PlayAudio: %s -> %s", audio_title, audio_url);
			} else if (strcmp(evt_type, "PlayVideo") == 0) {
				char video_url[256] = "";
				char video_title[128] = "";
				ODOOM_ExtractJsonValue(evt_json, "VideoUrl",   video_url,   sizeof(video_url));
				ODOOM_ExtractJsonValue(evt_json, "VideoTitle", video_title, sizeof(video_title));
				oasis_open_url(video_url);
				if (video_title[0]) ODOOM_SetToastMessage(video_title);
				oglib_log(OGLIB_LOG_INFO, "OASIS PlayVideo: %s -> %s", video_title, video_url);
			} else if (strcmp(evt_type, "OpenWebsite") == 0) {
				char website_url[256] = "";
				ODOOM_ExtractJsonValue(evt_json, "WebsiteUrl", website_url, sizeof(website_url));
				oasis_open_url(website_url);
				oglib_log(OGLIB_LOG_INFO, "OASIS OpenWebsite: %s", website_url);
			} else if (strcmp(evt_type, "UnlockPortal") == 0) {
				char portal_id[64] = "";
				ODOOM_ExtractJsonValue(evt_json, "PortalId", portal_id, sizeof(portal_id));
				ogengine_notify_portal_unlock(portal_id);
				ODOOM_SetToastMessage("Portal unlocked!");
				oglib_log(OGLIB_LOG_INFO, "OASIS UnlockPortal: %s", portal_id);
			}
		}
	}

	/* --- inventory grant poll --- */
	{
		char item_guid[64];
		while (ogengine_poll_inventory_grant(item_guid, sizeof(item_guid)))
		{
			oglib_log(OGLIB_LOG_INFO, "OASIS InventoryGrant: %s — inventory refresh triggered", item_guid);
			ogengine_get_inventory(NULL);
		}
	}

	/* Once STAR is initialized, force overlay/HUD keys (same as defaultbind path; overrides stale cfg e.g. B +user4). */
	if (g_star_initialized) {
		static bool s_odoom_star_overlay_keys_bound_once = false;
		if (!s_odoom_star_overlay_keys_bound_once) {
			C_DoCommand("bind Q \"odoom_quest_toggle\"");
			/* B/X/Z: leave unbound — HUD toggles run in C++ on raw-key rising edge (binds often fail for B/Z vs X on GZDoom/UZDoom; ZScript cannot SetInt GLOBALCONFIG). */
			C_DoCommand("bind B \"\"");
			C_DoCommand("bind X \"\"");
			C_DoCommand("bind Z \"\"");
			s_odoom_star_overlay_keys_bound_once = true;
		}
	}

	/* Show mint result in console when background pickup-with-mint completes (NFT ID + Hash). */
	{
		char item_buf[256] = {}, nft_buf[128] = {}, hash_buf[256] = {};
		if (ogengine_consume_last_mint_result(item_buf, sizeof(item_buf), nft_buf, sizeof(nft_buf), hash_buf, sizeof(hash_buf)))
			Printf(PRINT_HIGH, "NFT minted: %s | ID: %s | Hash: %s\n", item_buf, nft_buf, hash_buf[0] ? hash_buf : "(none)");
	}
	/* Show any background errors (mint/add_item failure or pickup not queued) in console. */
	{
		char err_buf[512] = {};
		if (ogengine_consume_last_background_error(err_buf, sizeof(err_buf)))
			Printf(PRINT_HIGH, "%s\n", err_buf);
	}
	/* Show STAR log messages in console only when star debug is on. Quest logs are file-only to avoid crashes when consuming. */
	ogengine_set_debug(g_star_debug_logging ? 1 : 0);
	if (g_star_debug_logging) {
		char log_buf[512] = {};
		for (int i = 0; i < 5; i++) {
			if (!ogengine_consume_console_log(log_buf, sizeof(log_buf)))
				break;
			Printf(PRINT_HIGH, "[STAR] %s\n", log_buf);
		}
	} else {
		char log_buf[512] = {};
		while (ogengine_consume_console_log(log_buf, sizeof(log_buf))) {}
	}

	if (g_star_frames_since_beamin < STAR_DOOR_CONSUME_GRACE_FRAMES)
		g_star_frames_since_beamin++;

	/* Re-apply oasisstar.json after a short delay so mint etc. override ini load. */
	if (g_odoom_reapply_json_frames == 0) {
		g_odoom_reapply_json_frames = -1;
		if (!g_odoom_json_config_path.empty())
			ODOOM_LoadJsonConfig(g_odoom_json_config_path.c_str());
	} else if (g_odoom_reapply_json_frames > 0) {
		g_odoom_reapply_json_frames--;
	}

	/* ZScript reads this so it only gives/shows OQuake keys when beamed in. */
	{
		auto now = std::chrono::steady_clock::now();
        if (!g_star_initialized || !odoom_hud_practice || now >= owRunEnd + std::chrono::seconds(5))
            owKills = 0;
        char cup[96] = {};
        int cupAction = odoom_cup_action;
        if (cupAction) odoom_cup_action = 0;
#ifdef ODOOM_LEGACY_CUP_CLIENT
        if (cupAction && cupAction != 3) ODOOM_SetToastMessage("Update OGEngineClient to open competitions.");
#else
        if (g_star_initialized) ogengine_rescue_cup_hud(cupAction, cup, sizeof(cup));
#endif
        if (strcmp(odoom_cup_status, cup)) odoom_cup_status = cup;
        char practice[64] = {};
        if (owKills) {
            auto left = now < owRunEnd ? std::chrono::ceil<std::chrono::seconds>(owRunEnd - now).count() : 0;
            snprintf(practice, sizeof(practice), "Practice  %ds  %d kills", (int)left, owKills);
        }
        if (strcmp(odoom_practice_status, practice)) odoom_practice_status = practice;
        FBaseCVar* beamedVar = FindCVar("odoom_star_beamed_in", nullptr);
		if (beamedVar && beamedVar->GetRealType() == CVAR_Int) {
			UCVarValue u; u.Int = g_star_initialized ? 1 : 0;
			beamedVar->SetGenericRep(u, CVAR_Int);
		}
	}

	/* Quest: start + set active objective (Not Started detail Enter). ogengine_start_quest_then_set_active_objective — deploy fresh star_api.* with ODOOM (see OASIS Omniverse/Docs/ODOOM_UZDoom_Build_Sync.md). */
	{
		FBaseCVar* chainVar = FindCVar("odoom_quest_start_then_track_do_it", nullptr);
		if (g_star_initialized && chainVar && chainVar->GetRealType() == CVAR_Int && chainVar->GetGenericRep(CVAR_Int).Int != 0) {
			FBaseCVar* tidVar = FindCVar("odoom_quest_tracker_quest_id", nullptr);
			FBaseCVar* oidVar = FindCVar("odoom_quest_tracker_active_objective_id", nullptr);
			const char* qid = (tidVar && tidVar->GetRealType() == CVAR_String) ? tidVar->GetGenericRep(CVAR_String).String : nullptr;
			const char* oid = (oidVar && oidVar->GetRealType() == CVAR_String) ? oidVar->GetGenericRep(CVAR_String).String : nullptr;
			if (qid && qid[0] && oid && oid[0])
				ogengine_start_quest_then_set_active_objective(qid, oid);
			g_odoom_quest_tracker_needs_refresh = true;
			UCVarValue z; z.Int = 0;
			chainVar->SetGenericRep(z, CVAR_Int);
		}
	}

	/* Quest: set active from popup first (ZScript set odoom_quest_set_active_id + odoom_quest_set_active_do_it=1 last frame). Process before key capture so we don't miss the one-frame edge. */
	{
		FBaseCVar* setActiveDoVar = FindCVar("odoom_quest_set_active_do_it", nullptr);
		FBaseCVar* setActiveIdVar = FindCVar("odoom_quest_set_active_id", nullptr);
		if (g_star_initialized && setActiveDoVar && setActiveDoVar->GetRealType() == CVAR_Int && setActiveDoVar->GetGenericRep(CVAR_Int).Int != 0) {
			const char* questId = nullptr;
			if (setActiveIdVar && setActiveIdVar->GetRealType() == CVAR_String)
				questId = setActiveIdVar->GetGenericRep(CVAR_String).String;
			if (questId && questId[0]) {
				ogengine_start_quest(questId);
				/* Do not refresh here: C# client updates cache when StartQuestAsync completes (UpdateQuestStatusInCache). Next 60-frame refresh or cache read will show updated list (like Quake). */
			}
			UCVarValue zero; zero.Int = 0;
			setActiveDoVar->SetGenericRep(zero, CVAR_Int);
			if (setActiveIdVar && setActiveIdVar->GetRealType() == CVAR_String) {
				UCVarValue empty; empty.String = (char*)"";
				setActiveIdVar->SetGenericRep(empty, CVAR_String);
			}
		}
	}

	FBaseCVar* openVar = FindCVar("odoom_inventory_open", nullptr);
	FBaseCVar* questPopupVar = FindCVar("odoom_quest_popup_open", nullptr);
	const bool open = (openVar && openVar->GetRealType() == CVAR_Int && openVar->GetGenericRep(CVAR_Int).Int != 0);
	const bool questPopupOpen = (questPopupVar && questPopupVar->GetRealType() == CVAR_Int && questPopupVar->GetGenericRep(CVAR_Int).Int != 0);
	const bool anyPopupOpen = open || questPopupOpen;

	/* Refresh overlay from client every frame while open (merge is in-memory, so pickups show immediately). When not beamed in we push empty. */
	if (open) {
		ODOOM_RefreshOverlayFromClient();
		/* Use STAR item from inventory (E on selected STAR row): ZScript set odoom_star_use_do_it=1, name and type. */
		if (!ogengine_sync_use_item_in_progress()) {
			FBaseCVar* doCv = FindCVar("odoom_star_use_do_it", nullptr);
			if (doCv && doCv->GetRealType() == CVAR_Int && doCv->GetGenericRep(CVAR_Int).Int != 0) {
				FBaseCVar* nameCv = FindCVar("odoom_star_use_item_name", nullptr);
				FBaseCVar* typeCv = FindCVar("odoom_star_use_item_type", nullptr);
				FBaseCVar* descCv = FindCVar("odoom_star_use_item_description", nullptr);
				const char* nameStr = (nameCv && nameCv->GetRealType() == CVAR_String) ? nameCv->GetGenericRep(CVAR_String).String : "";
				const char* typeStr = (typeCv && typeCv->GetRealType() == CVAR_String) ? typeCv->GetGenericRep(CVAR_String).String : "Item";
				const char* descStr = (descCv && descCv->GetRealType() == CVAR_String) ? descCv->GetGenericRep(CVAR_String).String : "";
				if (nameStr && nameStr[0]) {
					std::string nameS(nameStr);
					std::string typeS(typeStr ? typeStr : "");
					const char* blockMsg = nullptr;
					if (ODOOM_WouldUseExceedMax(nameS, typeS, &blockMsg, descStr && descStr[0] ? descStr : nullptr)) {
						if (blockMsg) {
							/* Show only in toast once; don't reset if already showing (avoids spam). */
							FBaseCVar* toastFramesCv = FindCVar("odoom_star_toast_frames", nullptr);
							int showFrames = (toastFramesCv && toastFramesCv->GetRealType() == CVAR_Int) ? toastFramesCv->GetGenericRep(CVAR_Int).Int : 0;
							if (showFrames <= 0) {
								FBaseCVar* toastMsgCv = FindCVar("odoom_star_toast_message", nullptr);
								if (toastMsgCv && toastMsgCv->GetRealType() == CVAR_String) {
									UCVarValue val; val.String = (char*)blockMsg;
									toastMsgCv->SetGenericRep(val, CVAR_String);
								}
								if (toastFramesCv && toastFramesCv->GetRealType() == CVAR_Int) {
									UCVarValue v; v.Int = 105; /* 3 sec at 35 fps */
									toastFramesCv->SetGenericRep(v, CVAR_Int);
								}
							}
						}
						UCVarValue u; u.Int = 0;
						doCv->SetGenericRep(u, CVAR_Int);
					} else {
						g_star_use_pending_name = nameStr;
						g_star_use_pending_type = typeStr ? typeStr : "";
						g_star_use_pending_description = (descStr && descStr[0]) ? descStr : "";
						ogengine_sync_use_item_start(nameStr, "odoom_use", ODOOM_OnUseItemFromInventoryDone, nullptr);
						UCVarValue u; u.Int = 0;
						doCv->SetGenericRep(u, CVAR_Int);
					}
				}
			}
		}
	} else if (g_star_initialized) {
		(void)ODOOM_TryApplyCrossGameBeamInTransfers();
		/* First frame after beam-in: refresh gold/silver key CVars immediately so OQ keys appear with Doom keycards (no wait for console close). */
		if (g_star_just_beamed_in) {
			g_star_just_beamed_in = false;
			ogengine_item_list_t* list = nullptr;
			if (ogengine_get_inventory(&list) == OGENGINE_SUCCESS && list) {
				ODOOM_UpdateStarKeyHudCVars(list);
				ogengine_free_item_list(list);
			}
		}
		/* When overlay closed, periodically refresh gold/silver key CVars so HUD shows OQuake keys after load.
		 * Use 10 frames (~0.3 s) so keys appear soon after beam-in; C# client serves from cache. */
		static int s_key_hud_frames = 0;
		if (++s_key_hud_frames >= 10) {
			s_key_hud_frames = 0;
			ogengine_item_list_t* list = nullptr;
			if (ogengine_get_inventory(&list) == OGENGINE_SUCCESS && list) {
				ODOOM_UpdateStarKeyHudCVars(list);
				ogengine_free_item_list(list);
			}
		}
	}

	/* Quest list CVar is windowed like inventory; refresh every frame while popup open so scroll/filter reach C++ before draw. */
	if (g_star_initialized && questPopupOpen)
		ODOOM_RefreshQuestCVars();

	if (anyPopupOpen && !g_odoom_inventory_bindings_captured)
	{
		/* Clear arrow, movement, and inventory key bindings so game doesn't receive them (OQuake-style). Also when quest popup is open so arrows/Enter drive quest list. */
		C_DoCommand("bind uparrow \"\"");
		C_DoCommand("bind downarrow \"\"");
		C_DoCommand("bind leftarrow \"\"");
		C_DoCommand("bind rightarrow \"\"");
		C_DoCommand("bind W \"\"");
		C_DoCommand("bind S \"\"");
		C_DoCommand("bind A \"\"");
		C_DoCommand("bind D \"\"");
		C_DoCommand("bind E \"\"");
		C_DoCommand("bind C \"\"");
		C_DoCommand("bind F \"\"");
		C_DoCommand("bind B \"\"");
		C_DoCommand("bind X \"\"");
		C_DoCommand("bind Z \"\"");
		C_DoCommand("bind Q \"\"");  /* Q = quest popup; prevent engine from using it (e.g. quit) */
		/* I, O, P cleared so they only affect popup; ZScript will read odoom_key_i/o/p from raw state */
		C_DoCommand("bind I \"\"");
		C_DoCommand("bind O \"\"");
		C_DoCommand("bind P \"\"");
		C_DoCommand("bind enter \"\"");
		C_DoCommand("bind \"KP-Enter\" \"\"");
		C_DoCommand("bind pgup \"\"");
		C_DoCommand("bind pgdn \"\"");
		C_DoCommand("bind home \"\"");
		C_DoCommand("bind end \"\"");
		C_DoCommand("bind K \"\"");  /* K = Start quest / Set tracker in quest popup; prevent engine from using it */
		C_DoCommand("bind backspace \"\"");
		C_DoCommand("bind \"1\" \"\"");
		C_DoCommand("bind \"2\" \"\"");
		C_DoCommand("bind \"3\" \"\"");
		g_odoom_inventory_bindings_captured = true;
	}
		else if (!anyPopupOpen && g_odoom_inventory_bindings_captured)
	{
		/* Restore bindings for keys we cleared when opening overlay or quest popup.
		 * Engine default is "slot N" (see commonbinds.txt / menudef), not "weapon N" — the latter is not a CCMD and poisons saved binds. */
		C_DoCommand("bind uparrow \"+forward\"");
		C_DoCommand("bind downarrow \"+back\"");
		C_DoCommand("bind leftarrow \"+left\"");
		C_DoCommand("bind rightarrow \"+right\"");
		C_DoCommand("bind W \"+forward\"");
		C_DoCommand("bind S \"+back\"");
		C_DoCommand("bind A \"+moveleft\"");
		C_DoCommand("bind D \"+moveright\"");
		C_DoCommand("bind E \"+use\"");
		C_DoCommand("bind C \"odoom_use_health\"");
		C_DoCommand("bind F \"odoom_use_armor\"");
		C_DoCommand("bind B \"\"");
		C_DoCommand("bind X \"\"");
		C_DoCommand("bind Z \"\"");
		C_DoCommand("bind I \"+user1\"");
		C_DoCommand("bind O \"+user2\"");
		C_DoCommand("bind P \"+user3\"");
		C_DoCommand("bind enter \"+use\"");
		C_DoCommand("bind \"KP-Enter\" \"+use\"");
		C_DoCommand("bind Q \"odoom_quest_toggle\"");  /* Q opens quest popup (fallback if raw key not available) */
		C_DoCommand("bind K \"\"");  /* leave K unbound so user can bind for quest Start/Set if desired */
		C_DoCommand("bind backspace \"\"");  /* engine default is often unbound; user may bind menu_main etc. in cfg */
		C_DoCommand("bind pgup \"\"");
		C_DoCommand("bind pgdn \"\"");
		C_DoCommand("bind home \"\"");
		C_DoCommand("bind end \"\"");
		C_DoCommand("bind \"1\" \"slot 1\"");
		C_DoCommand("bind \"2\" \"slot 2\"");
		C_DoCommand("bind \"3\" \"slot 3\"");
		g_odoom_inventory_bindings_captured = false;
	}

	/* Always feed raw key state into CVars so ZScript can open inventory with I (keyIPressed) when closed and drive popup when open. */
	{
		int up   = ODOOM_GetRawKeyDown(ODOOM_K_UP);
		int down = ODOOM_GetRawKeyDown(ODOOM_K_DOWN);
		int left = ODOOM_GetRawKeyDown(ODOOM_K_LEFT);
		int right= ODOOM_GetRawKeyDown(ODOOM_K_RIGHT);
		int use  = ODOOM_GetRawKeyDown('E');
		int a    = ODOOM_GetRawKeyDown('A');
		int c    = ODOOM_GetRawKeyDown('C');
		int z    = ODOOM_GetRawKeyDown('Z');
		int x    = ODOOM_GetRawKeyDown('X');
		int i    = ODOOM_GetRawKeyDown('I');
		int o    = ODOOM_GetRawKeyDown('O');
		int p    = ODOOM_GetRawKeyDown('P');
		int keyS = ODOOM_GetRawKeyDown('S');
		int keyT = ODOOM_GetRawKeyDown('T');
		int enter= ODOOM_GetRawKeyDown(ODOOM_K_RETURN);
		int pgup  = ODOOM_GetRawKeyDown(ODOOM_K_PAGEUP);
		int pgdown= ODOOM_GetRawKeyDown(ODOOM_K_PAGEDOWN);
		int home  = ODOOM_GetRawKeyDown(ODOOM_K_HOME);
		int endkey= ODOOM_GetRawKeyDown(ODOOM_K_END);
		int q     = ODOOM_GetRawKeyDown('Q');
		/* Use uppercase so GetAsyncKeyState gets correct VK (0x42/0x4E/0x4D on Windows) */
		int keyB  = ODOOM_GetRawKeyDown('B');
		int keyN  = ODOOM_GetRawKeyDown('N');
		int keyM  = ODOOM_GetRawKeyDown('M');
		int keyK  = ODOOM_GetRawKeyDown('K');
		int keyV  = ODOOM_GetRawKeyDown('V');
		int keyD  = ODOOM_GetRawKeyDown('D');
		int backspace = ODOOM_GetRawKeyDown(ODOOM_K_BACKSPACE);
		/* Merge Enter into use so ZScript sees keyUsePressed for both E and Enter (confirm/close) */
		use = (use || enter) ? 1 : 0;
		ODOOM_InventorySetKeyState(up, down, left, right, use, a, c, z, x, i, o, p, keyS, keyT, q, enter, pgup, pgdown, home, endkey, keyB, keyN, keyM, keyK, keyV, keyD, backspace);
		/* HUD X/B/Z: flip only here (same path as odoom_hud_toggle_* CCMDs). ZScript WorldTick cannot set odoom_hud_show_* — "outside menu code" abort in GZDoom. */
		{
			static int s_odoom_hud_x_raw_was_down = 0;
			static int s_odoom_hud_b_raw_was_down = 0;
			static int s_odoom_hud_z_raw_was_down = 0;
			if (g_star_initialized)
			{
				FBaseCVar* questPopupHudVar = FindCVar("odoom_quest_popup_open", nullptr);
				int questHudPopupOpen = (questPopupHudVar && questPopupHudVar->GetRealType() == CVAR_Int && questPopupHudVar->GetGenericRep(CVAR_Int).Int != 0);
				if (x && !s_odoom_hud_x_raw_was_down)
					ODOOM_FlipHudIntCVar("odoom_hud_show_xp");
				/* B toggles Not Started filter while quest list is open (ZScript); do not flip beamed HUD there. */
				if (keyB && !s_odoom_hud_b_raw_was_down && !questHudPopupOpen)
					ODOOM_FlipHudIntCVar("odoom_hud_show_beamed");
				if (z && !s_odoom_hud_z_raw_was_down)
					ODOOM_FlipHudIntCVar("odoom_hud_show_timer");
			}
			s_odoom_hud_x_raw_was_down = x ? 1 : 0;
			s_odoom_hud_b_raw_was_down = keyB ? 1 : 0;
			s_odoom_hud_z_raw_was_down = z ? 1 : 0;
		}
		/* K = Start/Set quest: drive from C++ using odoom_quest_selected_id (ZScript sets every frame) so we don't rely on one-frame CVar handoff. */
		{
			static int s_key_k_was_down = 0;
			if (g_star_initialized && keyK)
			{
				FBaseCVar* questPopupVar = FindCVar("odoom_quest_popup_open", nullptr);
				int qOpen = (questPopupVar && questPopupVar->GetRealType() == CVAR_Int && questPopupVar->GetGenericRep(CVAR_Int).Int != 0);
				if (!s_key_k_was_down && qOpen)
				{
					FBaseCVar* selIdVar = FindCVar("odoom_quest_selected_id", nullptr);
					if (selIdVar && selIdVar->GetRealType() == CVAR_String)
					{
						const char* id = selIdVar->GetGenericRep(CVAR_String).String;
						if (id && id[0])
						{
							ogengine_start_quest(id);
							ODOOM_RefreshQuestCVars();
						}
					}
				}
				s_key_k_was_down = 1;
			}
			else
				s_key_k_was_down = 0;
		}
		/* Quest popup is driven by ZScript only (same as inventory I key): ZScript reads odoom_key_q and toggles; C++ does not set odoom_quest_popup_open. */
	}

	/* Quest: cache invalidation callback; detail CVars every frame while popup open. Main list odoom_quest_list is refreshed every frame while popup open (see above). */
	if (g_star_initialized) {
		if (g_odoom_quests_cache_refresh_pending) {
			g_odoom_quests_cache_refresh_pending = false;
			ODOOM_RefreshQuestCVars();
			ODOOM_RefreshQuestDetailCVars();
		}
		FBaseCVar* questPopupVar = FindCVar("odoom_quest_popup_open", nullptr);
		int questPopupOpen = (questPopupVar && questPopupVar->GetRealType() == CVAR_Int) ? questPopupVar->GetGenericRep(CVAR_Int).Int : 0;
		static int s_quest_popup_was_open = 0;
		if (questPopupOpen && !s_quest_popup_was_open) {
#ifdef ODOOM_OGENGINE_HAS_REFRESH_QUEST_BACKGROUND
			ogengine_refresh_quest_cache_in_background();
#endif
		}
		s_quest_popup_was_open = questPopupOpen;
		if (questPopupOpen) {
			/* Refresh detail popup lists (prereqs, objectives, subquests) when 2nd popup is open (ZScript sets odoom_quest_detail_quest_id). */
			ODOOM_RefreshQuestDetailCVars();
		} else {
			/* Tracker HUD: when popup is closed, set tracker from API if we have active quest (e.g. after restore session) or replace "..." placeholder when profile loads. */
			/* Deferred "Loading..." for autobeam-in: set placeholder/title here so we never touch CVars during init. */
			if (g_odoom_pending_loading_tracker && g_star_initialized) {
				static const char s_loading_placeholder[] = "...";
				FBaseCVar* tidVar = FindCVar("odoom_quest_tracker_quest_id", nullptr);
				FBaseCVar* titleVar = FindCVar("odoom_quest_tracker_title", nullptr);
				if (tidVar && tidVar->GetRealType() == CVAR_String && titleVar && titleVar->GetRealType() == CVAR_String) {
					UCVarValue u; u.String = (char*)s_loading_placeholder;
					tidVar->SetGenericRep(u, CVAR_String);
					UCVarValue t; t.String = (char*)"Loading...";
					titleVar->SetGenericRep(t, CVAR_String);
				}
				g_odoom_pending_loading_tracker = false;
			}
			/* When client invoked ProfileLoaded (restore or refresh done), fill tracker from cache on next frame (audit: no timing dependency on polling). */
			if (g_odoom_profile_loaded_pending) {
				g_odoom_profile_loaded_pending = false;
				FBaseCVar* tidVar = FindCVar("odoom_quest_tracker_quest_id", nullptr);
				FBaseCVar* titleVar = FindCVar("odoom_quest_tracker_title", nullptr);
				char qid[64] = {};
				char oid[64] = {};
				if (ogengine_get_active_quest_id(qid, sizeof(qid)) && qid[0]) {
					if (tidVar && tidVar->GetRealType() == CVAR_String) {
						UCVarValue u; u.String = qid;
						tidVar->SetGenericRep(u, CVAR_String);
					}
					if (titleVar && titleVar->GetRealType() == CVAR_String) {
						UCVarValue t; t.String = (char*)"Loading...";
						titleVar->SetGenericRep(t, CVAR_String);
					}
					if (ogengine_get_active_objective_id(oid, sizeof(oid)) && oid[0]) {
						FBaseCVar* oidVar = FindCVar("odoom_quest_tracker_active_objective_id", nullptr);
						if (oidVar && oidVar->GetRealType() == CVAR_String) {
							UCVarValue u; u.String = oid;
							oidVar->SetGenericRep(u, CVAR_String);
						}
					}
					ogengine_refresh_quest_cache_in_background();
					ogengine_request_inventory_in_background();  /* non-blocking: cache ready for overlay/door checks */
					ODOOM_RefreshQuestCVars();
				}
			}
			if (g_odoom_inventory_refresh_pending) {
				g_odoom_inventory_refresh_pending = false;
				ogengine_item_list_t* inv_list = nullptr;
				if (ogengine_get_inventory(&inv_list) == OGENGINE_SUCCESS && inv_list) {
					ODOOM_UpdateStarKeyHudCVars(inv_list);
					ODOOM_PushInventoryToCVars(inv_list);
					ogengine_free_item_list(inv_list);
				}
			}
			FBaseCVar* trackerIdVar = FindCVar("odoom_quest_tracker_quest_id", nullptr);
			const char* trackerId = (trackerIdVar && trackerIdVar->GetRealType() == CVAR_String) ? trackerIdVar->GetGenericRep(CVAR_String).String : nullptr;
			bool trackerIsPlaceholder = (trackerId && std::strcmp(trackerId, "...") == 0);
			if (!trackerId || !trackerId[0] || trackerIsPlaceholder) {
				char qid[64] = {};
				char oid[64] = {};
				if (ogengine_get_active_quest_id(qid, sizeof(qid)) && qid[0]) {
					if (trackerIdVar && trackerIdVar->GetRealType() == CVAR_String) {
						UCVarValue u; u.String = qid;
						trackerIdVar->SetGenericRep(u, CVAR_String);
					}
					/* Show "Loading..." until RefreshQuestCVars fills real title (like Quake). */
					FBaseCVar* titleVar = FindCVar("odoom_quest_tracker_title", nullptr);
					if (titleVar && titleVar->GetRealType() == CVAR_String) {
						UCVarValue t; t.String = (char*)"Loading...";
						titleVar->SetGenericRep(t, CVAR_String);
					}
					if (ogengine_get_active_objective_id(oid, sizeof(oid)) && oid[0]) {
						FBaseCVar* oidVar = FindCVar("odoom_quest_tracker_active_objective_id", nullptr);
						if (oidVar && oidVar->GetRealType() == CVAR_String) {
							UCVarValue u; u.String = oid;
							oidVar->SetGenericRep(u, CVAR_String);
						}
					}
					/* Do not call ogengine_refresh_quest_cache_in_background here: that forces RequestQuestCacheRefreshInBackground
					 * (full GET all-for-avatar) every time this block runs. If the tracker CVar stayed empty/placeholder for
					 * multiple frames (ordering, ZScript), that spammed quest reload during play. Cold cache is filled via
					 * EnsureQuestsCacheInBackground when get_top_level_quests_string misses (ODOOM_RefreshQuestCVars). */
					ODOOM_RefreshQuestCVars();
				} else {
					/* No active quest: don't leave tracker stuck on "Loading...". */
					FBaseCVar* titleVar = FindCVar("odoom_quest_tracker_title", nullptr);
					if (titleVar && titleVar->GetRealType() == CVAR_String) {
						UCVarValue t; t.String = (char*)"No Active Quest Found";
						titleVar->SetGenericRep(t, CVAR_String);
					}
					FBaseCVar* objLinesVar = FindCVar("odoom_quest_tracker_objectives", nullptr);
					if (objLinesVar && objLinesVar->GetRealType() == CVAR_String) {
						UCVarValue o; o.String = (char*)"";
						objLinesVar->SetGenericRep(o, CVAR_String);
					}
				}
			} else {
				/* Tracker id already set: full quest list refresh periodically for title sync; progress lines every frame from cache (real-time kill counts after client merge). */
				if (g_odoom_quest_tracker_needs_refresh) {
					g_odoom_quest_tracker_needs_refresh = false;
					ODOOM_RefreshQuestCVars();
				}
				static int s_tracker_refresh_frames = 0;
				if (++s_tracker_refresh_frames >= 60) {
					s_tracker_refresh_frames = 0;
					ODOOM_RefreshQuestCVars();
				}
				ODOOM_PushTrackerProgressCvars(trackerId);
			}
		}
	}

	/* Send popup: text input buffer (OQuake-style) and execute send when ZScript requests */
	FBaseCVar* sendOpenVar = FindCVar("odoom_send_popup_open", nullptr);
	/* Capture typed name only while send popup is open. */
	bool sendOpen = false;
	if (sendOpenVar && sendOpenVar->GetRealType() == CVAR_Int)
		sendOpen = (sendOpenVar->GetGenericRep(CVAR_Int).Int != 0);
	if (sendOpen && !g_odoom_send_popup_was_open)
	{
		g_odoom_send_input_buffer.clear();
		for (int i = 0; i < 256; i++) g_odoom_send_key_was_down[i] = false;
		/* Suppress the opener key so A/C/Z/X don't get typed into name on popup open. */
		g_odoom_send_key_was_down['A'] = (ODOOM_GetRawKeyDown('A') != 0);
		g_odoom_send_key_was_down['C'] = (ODOOM_GetRawKeyDown('C') != 0);
		g_odoom_send_key_was_down['Z'] = (ODOOM_GetRawKeyDown('Z') != 0);
		g_odoom_send_key_was_down['X'] = (ODOOM_GetRawKeyDown('X') != 0);
		g_odoom_send_popup_was_open = true;
	}
	if (!sendOpen) {
		g_odoom_send_popup_was_open = false;
		g_odoom_send_input_buffer.clear();
	}

	/* Send status for ZScript: "Sending...", "Item sent.", or "Send failed: ...". Clear when popup closed. */
	FBaseCVar* statusVar = FindCVar("odoom_send_status", nullptr);
	if (statusVar && statusVar->GetRealType() == CVAR_String) {
		static char s_send_status_buf[384];
		if (!sendOpen) {
			s_send_status_buf[0] = '\0';
			UCVarValue val; val.String = s_send_status_buf;
			statusVar->SetGenericRep(val, CVAR_String);
		} else {
			/* Run pump again so send callback is processed as soon as the background thread finishes (keeps UI responsive). */
			if (ogengine_sync_send_item_in_progress())
				ogengine_sync_pump();
		}
		if (sendOpen && ogengine_sync_send_item_in_progress()) {
			std::strncpy(s_send_status_buf, "Sending...", sizeof(s_send_status_buf) - 1);
			s_send_status_buf[sizeof(s_send_status_buf) - 1] = '\0';
			UCVarValue val; val.String = s_send_status_buf;
			statusVar->SetGenericRep(val, CVAR_String);
		}
	}

	if (sendOpen)
	{
		int lastChar = 0;  /* one newly pressed char per frame for ZScript (0=none, 8=backspace, else ASCII) */
#ifdef _WIN32
		/* Backspace */
		{
			int vk = VK_BACK;
			int down = ODOOM_GetRawKeyDown(vk);
			if (down && !g_odoom_send_key_was_down[vk & 0xFF])
			{
				lastChar = 8;
				if (!g_odoom_send_input_buffer.empty())
					g_odoom_send_input_buffer.pop_back();
			}
			g_odoom_send_key_was_down[vk & 0xFF] = (down != 0);
		}
		if (lastChar == 0) {
		/* A-Z (lowercase) */
		for (int vk = 'A'; vk <= 'Z'; vk++)
		{
			int down = ODOOM_GetRawKeyDown(vk);
			if (down && !g_odoom_send_key_was_down[vk & 0xFF] && (int)g_odoom_send_input_buffer.size() < ODOOM_SEND_INPUT_MAX)
			{
				lastChar = (GetAsyncKeyState(VK_SHIFT) & 0x8000) ? vk : (vk - 'A' + 'a');
				g_odoom_send_input_buffer += (char)lastChar;
			}
			g_odoom_send_key_was_down[vk & 0xFF] = (down != 0);
		}
		}
		if (lastChar == 0) {
		/* 0-9 */
		for (int vk = '0'; vk <= '9'; vk++)
		{
			int down = ODOOM_GetRawKeyDown(vk);
			if (down && !g_odoom_send_key_was_down[vk & 0xFF] && (int)g_odoom_send_input_buffer.size() < ODOOM_SEND_INPUT_MAX)
			{
				lastChar = vk;
				g_odoom_send_input_buffer += (char)vk;
			}
			g_odoom_send_key_was_down[vk & 0xFF] = (down != 0);
		}
		}
		if (lastChar == 0) {
		/* Space */
		{
			int vk = VK_SPACE;
			int down = ODOOM_GetRawKeyDown(vk);
			if (down && !g_odoom_send_key_was_down[vk & 0xFF] && (int)g_odoom_send_input_buffer.size() < ODOOM_SEND_INPUT_MAX)
			{
				lastChar = ' ';
				g_odoom_send_input_buffer += ' ';
			}
			g_odoom_send_key_was_down[vk & 0xFF] = (down != 0);
		}
		}
		if (lastChar == 0) {
		/* - . */
		{
			int vk_minus = VK_OEM_MINUS;
			int vk_period = VK_OEM_PERIOD;
			int dmin = ODOOM_GetRawKeyDown(vk_minus);
			int dper = ODOOM_GetRawKeyDown(vk_period);
			if (dmin && !g_odoom_send_key_was_down[vk_minus & 0xFF] && (int)g_odoom_send_input_buffer.size() < ODOOM_SEND_INPUT_MAX)
			{
				lastChar = '-';
				g_odoom_send_input_buffer += '-';
			}
			else if (dper && !g_odoom_send_key_was_down[vk_period & 0xFF] && (int)g_odoom_send_input_buffer.size() < ODOOM_SEND_INPUT_MAX)
			{
				lastChar = '.';
				g_odoom_send_input_buffer += '.';
			}
			g_odoom_send_key_was_down[vk_minus & 0xFF] = (dmin != 0);
			g_odoom_send_key_was_down[vk_period & 0xFF] = (dper != 0);
		}
		}
#endif
		/* ZScript reads this and appends to its display string (string CVar may not work in all builds) */
		FBaseCVar* lastCharVar = FindCVar("odoom_send_last_char", nullptr);
		if (lastCharVar && lastCharVar->GetRealType() == CVAR_Int)
		{
			UCVarValue u; u.Int = lastChar;
			lastCharVar->SetGenericRep(u, CVAR_Int);
		}
		/* Also write full line to string CVar for display/send */
		FBaseCVar* lineVar = FindCVar("odoom_send_input_line", nullptr);
		if (lineVar && lineVar->GetRealType() == CVAR_String)
		{
			static char s_send_line_buf[ODOOM_SEND_INPUT_MAX + 1];
			size_t len = g_odoom_send_input_buffer.size();
			if (len > (size_t)ODOOM_SEND_INPUT_MAX) len = (size_t)ODOOM_SEND_INPUT_MAX;
			std::memcpy(s_send_line_buf, g_odoom_send_input_buffer.c_str(), len);
			s_send_line_buf[len] = '\0';
			UCVarValue val;
			val.String = s_send_line_buf;
			lineVar->SetGenericRep(val, CVAR_String);
		}
	}

	/* Execute send when ZScript set odoom_send_do_it=1 */
	FBaseCVar* doItVar = FindCVar("odoom_send_do_it", nullptr);
	if (doItVar && doItVar->GetRealType() == CVAR_Int && doItVar->GetGenericRep(CVAR_Int).Int != 0)
	{
		FBaseCVar* targetVar = FindCVar("odoom_send_target", nullptr);
		FBaseCVar* classVar = FindCVar("odoom_send_item_class", nullptr);
		FBaseCVar* qtyVar = FindCVar("odoom_send_quantity", nullptr);
		FBaseCVar* toClanVar = FindCVar("odoom_send_to_clan", nullptr);
		const char* target = (targetVar && targetVar->GetRealType() == CVAR_String) ? targetVar->GetGenericRep(CVAR_String).String : "";
		const char* itemClass = (classVar && classVar->GetRealType() == CVAR_String) ? classVar->GetGenericRep(CVAR_String).String : "";
		int qty = (qtyVar && qtyVar->GetRealType() == CVAR_Int) ? qtyVar->GetGenericRep(CVAR_Int).Int : 1;
		int toClan = (toClanVar && toClanVar->GetRealType() == CVAR_Int) ? toClanVar->GetGenericRep(CVAR_Int).Int : 0;
		if (qty < 1) qty = 1;
		if (target && target[0] && itemClass && itemClass[0])
		{
			const char* starItemName = (std::strncmp(itemClass, "STAR:", 5) == 0) ? (itemClass + 5) : nullptr;
			if (starItemName && starItemName[0])
			{
				/* STAR item send: use star_sync (background thread + callback via pump, same as Quake). */
				if (StarInitialized())
				{
					if (ogengine_sync_send_item_in_progress())
						Printf("Send already in progress; try again shortly.\n");
					else
					{
						g_odoom_last_sent_item_name = starItemName;
						g_odoom_last_sent_qty = qty;
						ogengine_sync_send_item_start(target, starItemName, qty, toClan ? 1 : 0, nullptr, ODOOM_OnSendItemDone, nullptr);
						/* Show "Sending..." in popup; keep popup open until callback sets result (ZScript shows status). */
						FBaseCVar* sv = FindCVar("odoom_send_status", nullptr);
						if (sv && sv->GetRealType() == CVAR_String) {
							static const char sending[] = "Sending...";
							UCVarValue val; val.String = (char*)sending;
							sv->SetGenericRep(val, CVAR_String);
						}
					}
				}
				else
					Printf("STAR API not initialized; cannot send item. Beam in first.\n");
			}
			else
			{
				/* Local (Doom) item send */
				if (toClan)
					Printf("Send to clan: \"%s\" item \"%s\" x%d (local send not yet implemented).\n", target, itemClass, qty);
				else
					Printf("Send to avatar: \"%s\" item \"%s\" x%d (local send not yet implemented).\n", target, itemClass, qty);
			}
		}
		{ UCVarValue u; u.Int = 0; doItVar->SetGenericRep(u, CVAR_Int); }
		/* Do not close send popup here; ZScript keeps it open and shows Sending.../result, then user closes. */
		g_odoom_send_popup_was_open = false;
	}
}

/** Re-apply stored health/armor to the console player. Called from PostTic (once per frame) and PostOneTic (every tic) so engine overwrites don't stick. */
static void ODOOM_ReapplyStoredHealthArmor(void) {
	FLevelLocals* level = primaryLevel;
	player_t* player = level ? level->GetConsolePlayer() : nullptr;
	if (!player || !player->mo || (!g_star_deferred_apply_health && !g_star_deferred_apply_armor)) return;
	if (g_star_deferred_apply_health && g_star_deferred_health_value >= 0) {
		player->health = g_star_deferred_health_value;
		player->mo->health = g_star_deferred_health_value;
	}
	if (g_star_deferred_apply_armor && g_star_deferred_armor_value >= 0) {
		AActor* arm = player->mo->FindInventory(FName("BasicArmor"), true);
		if (arm)
			arm->IntVar(FName("Amount")) = g_star_deferred_armor_value;
	}
}

/** Called after every game tic (inside TryRunTics loop). Re-applies stored health/armor so whatever overwrites it during the tic is corrected before the next tic. */
void ODOOM_PostOneTic(void) {
	if (g_star_deferred_apply_frames <= 0 || g_star_deferred_apply_frames >= 35) return;
	ODOOM_ReapplyStoredHealthArmor();
}

/** Called after TryRunTics so health/armor apply runs after the tic. First frame applies via engine; then we re-apply for ~1 s (PostOneTic does per-tic re-apply). */
void ODOOM_PostTic(void)
{
	if (g_star_deferred_apply_frames <= 0)
		return;
	FLevelLocals* level = primaryLevel;
	player_t* player = level ? level->GetConsolePlayer() : nullptr;
	if (g_star_deferred_apply_frames >= 34 && !g_star_deferred_apply_name.empty()) {
		/* First frame: apply via engine and store target values. (+X) from description when present. */
		const char* desc = g_star_deferred_apply_description.empty() ? nullptr : g_star_deferred_apply_description.c_str();
		ODOOM_ApplyHealthOrArmor(g_star_deferred_apply_name, g_star_deferred_apply_type, desc);
		g_star_deferred_apply_frames = 33; /* 33 more frames; PostOneTic re-applies every tic within each frame */
	} else if (player && player->mo && (g_star_deferred_apply_health || g_star_deferred_apply_armor)) {
		ODOOM_ReapplyStoredHealthArmor();
		g_star_deferred_apply_frames--;
	} else {
		g_star_deferred_apply_frames = 0;
	}
	if (g_star_deferred_apply_frames <= 0) {
		g_star_deferred_apply_name.clear();
		g_star_deferred_apply_type.clear();
		g_star_deferred_apply_description.clear();
		g_star_deferred_health_value = -1;
		g_star_deferred_armor_value = -1;
		g_star_deferred_apply_health = false;
		g_star_deferred_apply_armor = false;
		ODOOM_RefreshOverlayFromClient();
	}
}

/** Called from engine input code when building ticcmd: set key state CVars for ZScript. */
static void ODOOM_QueueQuestProgressForConsumedPickup(const char* item_name, const char* item_type)
{
	if (!item_name || !item_type) {
		Printf(PRINT_NONOTIFY, "[STAR] quest progress pickup: skip (null name/type)\n");
		return;
	}
	if (!g_star_initialized) {
		Printf(PRINT_NONOTIFY, "[STAR] quest progress pickup: skip (STAR not initialized) name=%s type=%s\n", item_name, item_type);
		return;
	}
	Printf(PRINT_NONOTIFY, "[STAR] quest progress pickup: queue name=%s type=%s\n", item_name, item_type);
	ogengine_queue_quest_progress_from_pickup(ODOOM_GameSource(), item_type, item_name);
}

static void ODOOM_FlipHudIntCVarImpl(const char* cvarName)
{
	FBaseCVar* hv = FindCVar(cvarName, nullptr);
	if (!hv || hv->GetRealType() != CVAR_Int) return;
	UCVarValue u = hv->GetGenericRep(CVAR_Int);
	u.Int = (u.Int != 0) ? 0 : 1;
	hv->SetGenericRep(u, CVAR_Int);
}

void ODOOM_InventorySetKeyState(int up, int down, int left, int right, int use, int a, int c, int z, int x, int i, int o, int p, int keyS, int keyT, int q, int enter, int pgup, int pgdown, int home, int endkey, int keyB, int keyN, int keyM, int keyK, int keyV, int keyD, int backspace)
{
	UCVarValue val;
	FBaseCVar* v;
#define SET_KEY_CVAR(name, vint) do { val.Int = (vint); v = FindCVar(name, nullptr); if (v && v->GetRealType() == CVAR_Int) v->SetGenericRep(val, CVAR_Int); } while(0)
	SET_KEY_CVAR("odoom_key_up", up);
	SET_KEY_CVAR("odoom_key_down", down);
	SET_KEY_CVAR("odoom_key_left", left);
	SET_KEY_CVAR("odoom_key_right", right);
	SET_KEY_CVAR("odoom_key_pgup", pgup);
	SET_KEY_CVAR("odoom_key_pgdown", pgdown);
	SET_KEY_CVAR("odoom_key_home", home);
	SET_KEY_CVAR("odoom_key_end", endkey);
	SET_KEY_CVAR("odoom_key_b", keyB);
	SET_KEY_CVAR("odoom_key_n", keyN);
	SET_KEY_CVAR("odoom_key_m", keyM);
	SET_KEY_CVAR("odoom_key_v", keyV);
	SET_KEY_CVAR("odoom_key_use", use);
	SET_KEY_CVAR("odoom_key_a", a);
	SET_KEY_CVAR("odoom_key_c", c);
	SET_KEY_CVAR("odoom_key_z", z);
	SET_KEY_CVAR("odoom_key_x", x);
	SET_KEY_CVAR("odoom_key_i", i);
	SET_KEY_CVAR("odoom_key_o", o);
	SET_KEY_CVAR("odoom_key_p", p);
	SET_KEY_CVAR("odoom_key_s", keyS);
	SET_KEY_CVAR("odoom_key_t", keyT);
	SET_KEY_CVAR("odoom_key_q", q);
	SET_KEY_CVAR("odoom_key_enter", enter);
	SET_KEY_CVAR("odoom_key_k", keyK);
	SET_KEY_CVAR("odoom_key_d", keyD);
	SET_KEY_CVAR("odoom_key_backspace", backspace);
#undef SET_KEY_CVAR
	/* B/X/Z: unbound for engine; raw odoom_key_* for ZScript; ZScript toggles odoom_hud_show_* when no STAR popup. */
}

int UZDoom_STAR_GetShowAnorakFace(void)
{
	return g_star_show_anorak_face ? 1 : 0;
}

static std::string TrimAscii(const std::string& s) {
	size_t start = 0;
	while (start < s.size() && std::isspace(static_cast<unsigned char>(s[start]))) start++;
	size_t end = s.size();
	while (end > start && std::isspace(static_cast<unsigned char>(s[end - 1]))) end--;
	return s.substr(start, end - start);
}

static bool EqualsNoCase(const std::string& a, const std::string& b) {
	if (a.size() != b.size()) return false;
	for (size_t i = 0; i < a.size(); i++) {
		unsigned char ca = static_cast<unsigned char>(a[i]);
		unsigned char cb = static_cast<unsigned char>(b[i]);
		if (std::tolower(ca) != std::tolower(cb)) return false;
	}
	return true;
}

/** Health/armor amount for (+X) description (same as ODOOM_ApplyHealthOrArmor). Returns 0 if not health/armor. */
static int GetHealthOrArmorAmount(const char* className) {
	if (!className || !className[0]) return 0;
	/* Health */
	if (strstr(className, "Stimpack")) return 10;
	if (strstr(className, "Medikit")) return 25;
	if (strstr(className, "HealthBonus")) return 1;
	if (strstr(className, "SoulSphere") || strstr(className, "Soul")) return 100;
	if (strstr(className, "Megasphere") || (strstr(className, "Mega") && !strstr(className, "Sphere"))) return 200;
	if (strstr(className, "Large") && strstr(className, "Health")) return 50;
	if (strstr(className, "Mega") && strstr(className, "Health")) return 100;
	if (strstr(className, "Health")) return 25;
	/* Armor */
	if (strstr(className, "Blue") || strstr(className, "Mega")) return 200;
	if (strstr(className, "Green") || strstr(className, "Yellow")) return 100;
	if (strstr(className, "Armor")) return 100;
	return 0;
}

/** Hardcoded Doom ammo pickup amounts for demo (from doomammo.zs / Doom Wiki). Returns 0 to use default 1. */
static int GetHardcodedAmmoAmount(const char* className) {
	if (!className || !className[0]) return 0;
	/* Bullets */
	if (strstr(className, "ClipBox") || strstr(className, "BoxOfBullets")) return 50;
	if (strstr(className, "Clip") || strstr(className, "Bullet")) return 10;
	/* Shells */
	if (strstr(className, "ShellBox") || strstr(className, "BoxOfShells")) return 20;
	if (strstr(className, "Shell") && !strstr(className, "Shotgun")) return 4;
	/* Rockets */
	if (strstr(className, "RocketBox") || strstr(className, "BoxOfRockets")) return 5;
	if (strstr(className, "Rocket")) return 1;
	/* Cells */
	if (strstr(className, "CellPack") || strstr(className, "BulkCell")) return 100;
	if (strstr(className, "Cell")) return 20;
	return 0;
}

/** Map Doom class name to short display/API name (game shown in brackets in UI). Same pattern as OQuake. */
static std::string ToStarItemName(const char* className) {
	if (!className || !className[0]) return "Item";
	const char* c = className;
	/*
	 * ODOOM odoom_oquake_items.zs: Quake-themed pickups in Doom. Returned strings are STAR *inventory names* (Doom side only).
	 * OQuake beam-in uses them as keys into cross_game_doom_weapon_to_quake — same left-hand names as vanilla Doom weapons:
	 * Chaingun→Nailgun, Plasma Rifle→Super Nailgun, BFG9000→Lightning Gun, etc. OQGrenadeLauncher/OQThunderbolt inherit
	 * RocketLauncher/PlasmaRifle in ZScript but use those canonical keys so cross-game matches quake_weapon_to_doom
	 * (Grenade Launcher↔PlasmaRifle, Lightning Gun↔BFG9000).
	 */
	if (strstr(c, "OQSuperShotgun")) return "Super Shotgun";
	if (strstr(c, "OQShotgun")) return "Shotgun";
	if (strstr(c, "OQSuperNailgun")) return "Plasma Rifle";
	if (strstr(c, "OQNailgun")) return "Chaingun";
	if (strstr(c, "OQGrenadeLauncher")) return "Plasma Rifle";
	if (strstr(c, "OQThunderbolt")) return "BFG9000";
	/* Ammo (check weapons first so "RocketLauncher" is not matched as "Rockets") */
	if (strstr(c, "Clip") || strstr(c, "Bullet")) return "Bullets";
	if (strstr(c, "Shell") && !strstr(c, "Shotgun")) return "Shells";
	if (strstr(c, "Cell")) return "Cells";
	/* Weapons before ammo so RocketLauncher -> Rocket Launcher, not Rockets */
	if (strstr(c, "RocketLauncher")) return "Rocket Launcher";
	if (strstr(c, "Rocket") && !strstr(c, "Launcher")) return "Rockets";
	/* Armor */
	if (strstr(c, "GreenArmor")) return "Green Armor";
	if (strstr(c, "BlueArmor") || strstr(c, "BlueSphere")) return "Blue Armor";
	/* Health */
	if (strstr(c, "Stimpack")) return "Stimpack";
	if (strstr(c, "Medikit")) return "Medikit";
	if (strstr(c, "HealthBonus")) return "Health Bonus";
	if (strstr(c, "SoulSphere")) return "Soul Sphere";
	if (strstr(c, "Megasphere")) return "Mega Sphere";
	/* Powerups — classic Doom-style STAR row names (OASIS.* still recognized when reading inventory). */
	if (strstr(c, "InvulnSphere") || strstr(c, "Invulnerability")) return "Invulnerability";
	if (strstr(c, "RadSuit")) return "Radiation Suit";
	if (strstr(c, "BlurSphere")) return "Blur Sphere";
	if (strstr(c, "QuadDamage") || (strstr(c, "Quad") && strstr(c, "Damage"))) return "Quad Damage";
	if (strstr(c, "Berserk")) return "Berserk";
	if (strstr(c, "Backpack")) return "Backpack";
	/* Weapons */
	if (strstr(c, "Fist")) return "Fist";
	if (strstr(c, "Pistol")) return "Pistol";
	if (strstr(c, "SuperShotgun")) return "Super Shotgun";
	if (strstr(c, "Shotgun")) return "Shotgun";
	if (strstr(c, "Chaingun")) return "Chaingun";
	/* RocketLauncher already handled above (before generic Rocket) */
	if (strstr(c, "PlasmaRifle")) return "Plasma Rifle";
	if (strstr(c, "BFG")) return "BFG9000";
	if (strstr(c, "Chainsaw")) return "Chainsaw";
	/* Fallback: title-case style from class name */
	std::string out;
	for (const char* p = className; *p; ++p) {
		unsigned char ch = static_cast<unsigned char>(*p);
		if (std::isalnum(ch)) out.push_back(static_cast<char>(p == className ? std::toupper(ch) : std::tolower(ch)));
		else if (ch == '_' || ch == ' ') out.push_back(' ');
	}
	while (!out.empty() && out.back() == ' ') out.pop_back();
	return out.empty() ? "Item" : out;
}

static bool IsMockAnorakCredentials(const std::string& username, const std::string& password) {
	return EqualsNoCase(TrimAscii(username), "anorak") && TrimAscii(password) == "test!";
}

static const char* StarAuthSourceLabel(void) {
	if (!g_star_override_username.empty() || !g_star_override_password.empty() ||
		!g_star_override_jwt.empty() || !g_star_override_api_key.empty() || !g_star_override_avatar_id.empty()) {
		return "cli";
	}
	return "env";
}

static bool ArgEquals(const char* a, const char* b) {
	if (!a || !b) return false;
#ifdef _WIN32
	return _stricmp(a, b) == 0;
#else
	return strcasecmp(a, b) == 0;
#endif
}

#ifdef _WIN32
static std::string WideToUtf8(const wchar_t* w) {
	if (!w || !w[0]) return std::string();
	int size = WideCharToMultiByte(CP_UTF8, 0, w, -1, nullptr, 0, nullptr, nullptr);
	if (size <= 1) return std::string();
	std::string out;
	out.resize(static_cast<size_t>(size - 1));
	WideCharToMultiByte(CP_UTF8, 0, w, -1, &out[0], size, nullptr, nullptr);
	return out;
}

static bool PromptForStarCredentials(std::string& usernameOut, std::string& passwordOut) {
	CREDUI_INFOW ui = {};
	ui.cbSize = sizeof(ui);
	ui.pszCaptionText = L"OASIS STAR Beam In";
	ui.pszMessageText = L"Enter your STAR username and password";

	wchar_t username[512] = {};
	wchar_t password[512] = {};
	BOOL save = FALSE;
	DWORD rc = CredUIPromptForCredentialsW(
		&ui,
		L"OASIS_STAR_API",
		nullptr,
		0,
		username,
		static_cast<ULONG>(sizeof(username) / sizeof(username[0])),
		password,
		static_cast<ULONG>(sizeof(password) / sizeof(password[0])),
		&save,
		CREDUI_FLAGS_GENERIC_CREDENTIALS |
		CREDUI_FLAGS_ALWAYS_SHOW_UI |
		CREDUI_FLAGS_DO_NOT_PERSIST |
		CREDUI_FLAGS_EXCLUDE_CERTIFICATES
	);

	if (rc != NO_ERROR) return false;

	usernameOut = WideToUtf8(username);
	passwordOut = WideToUtf8(password);
	SecureZeroMemory(password, sizeof(password));
	return !usernameOut.empty() && !passwordOut.empty();
}
#endif

static const char* GetCliOptionValue(const char* opt) {
	if (!Args || !opt) return nullptr;
	for (int i = 1; i < Args->NumArgs() - 1; i++) {
		const char* arg = Args->GetArg(i);
		if (!ArgEquals(arg, opt)) continue;
		const char* val = Args->GetArg(i + 1);
		if (!val || val[0] == '\0') return nullptr;
		return val;
	}
	return nullptr;
}

static void RefreshStarCliOverridesFromExeArgs(void) {
	if (g_star_cli_loaded) return;
	g_star_cli_loaded = true;

	const char* v = nullptr;
	v = GetCliOptionValue("-star_username"); if (!v) v = GetCliOptionValue("-star_user");
	if (v) g_star_override_username = v;
	v = GetCliOptionValue("-star_password"); if (!v) v = GetCliOptionValue("-star_pass");
	if (v) g_star_override_password = v;
	v = GetCliOptionValue("-star_jwt"); if (!v) v = GetCliOptionValue("-star_token");
	if (v) g_star_override_jwt = v;
	v = GetCliOptionValue("-ogengine_key");
	if (v) g_star_override_api_key = v;
	v = GetCliOptionValue("-star_avatar_id");
	if (v) g_star_override_avatar_id = v;
}

static void StarLogInfo(const char* fmt, ...) {
	char msg[1024];
	va_list args;
	va_start(args, fmt);
	vsnprintf(msg, sizeof(msg), fmt, args);
	va_end(args);
	std::printf("STAR API: %s\n", msg);
	Printf(PRINT_NONOTIFY, TEXTCOLOR_GREEN "STAR API: %s\n", msg);
	if (g_star_debug_logging) {
		char buf[1100];
		std::snprintf(buf, sizeof(buf), "STAR API: %s", msg);
		ogengine_log_to_file(buf);
	}
}

/** Log large quest list strings in multiple lines (StarLogInfo buffer is 1024; each chunk stays under that). */
static void StarLogQuestListPayloadChunks(const char* buf, int len) {
	if (!buf || len <= 0) return;
	const int maxRawChunk = 700;
	int part = 0;
	for (int pos = 0; pos < len; ) {
		int take = len - pos;
		if (take > maxRawChunk) take = maxRawChunk;
		char chunk[768];
		int w = 0;
		for (int i = 0; i < take && w < (int)sizeof(chunk) - 4; i++) {
			unsigned char c = (unsigned char)buf[pos + i];
			if (c == '\n') { chunk[w++] = '\\'; chunk[w++] = 'n'; }
			else if (c == '\r') { chunk[w++] = '\\'; chunk[w++] = 'r'; }
			else if (c == '\t') { chunk[w++] = '|'; }
			else if (c >= 32 && c < 127) chunk[w++] = (char)c;
			else { chunk[w++] = '.'; }
		}
		chunk[w] = '\0';
		part++;
		StarLogInfo("[Quests] ODOOM: list_payload part=%d off=%d len=%d: %s", part, pos, take, chunk);
		pos += take;
	}
}

static void StarLogError(const char* fmt, ...) {
	char msg[1024];
	va_list args;
	va_start(args, fmt);
	vsnprintf(msg, sizeof(msg), fmt, args);
	va_end(args);
	std::printf("STAR API ERROR: %s\n", msg);
	Printf(PRINT_NONOTIFY, TEXTCOLOR_RED "STAR API ERROR: %s\n", msg);
	{
		char buf[1100];
		std::snprintf(buf, sizeof(buf), "STAR API ERROR: %s", msg);
		ogengine_log_to_file(buf);
	}
}

static void StarLogRuntimeAuthFailureOnce(const char* reason) {
	if (g_star_logged_runtime_auth_failure) return;
	g_star_logged_runtime_auth_failure = true;
	/* Log to file only; avoid spamming console on every pickup/door when not authenticated. */
	char buf[512];
	std::snprintf(buf, sizeof(buf), "STAR API: Not authenticated. STAR sync disabled until beam-in succeeds. Reason: %s", reason ? reason : "(unknown)");
	ogengine_log_to_file(buf);
	if (g_star_debug_logging)
		StarLogError("Not authenticated. STAR sync disabled until beam-in succeeds. Reason: %s", reason ? reason : "(unknown)");
}

static bool HasValue(const char* s) {
	return s && s[0] != '\0';
}

static bool StarShouldUseAnorakFace(void) {
	const char* activeName = HasValue(odoom_star_username) ? odoom_star_username : "";
	std::string u = TrimAscii(activeName);
	return oasis_star_beam_face && !g_star_face_suppressed_for_session && (EqualsNoCase(u, "anorak") || EqualsNoCase(u, "dellams"));
}

/** True if current user is dellams or anorak (for add, bossnft, deploynft). */
static bool StarAllowPrivilegedCommands(void) {
	std::string u = HasValue((const char*)odoom_star_username) ? std::string((const char*)odoom_star_username) : "";
	if (u.empty() && !g_star_effective_username.empty()) u = g_star_effective_username;
	u = TrimAscii(u);
	return EqualsNoCase(u, "dellams") || EqualsNoCase(u, "anorak");
}

static void StarApplyBeamFacePreference(void) {
	g_star_show_anorak_face = g_star_initialized && StarShouldUseAnorakFace();
	oasis_star_anorak_face = g_star_show_anorak_face;
}

static bool StarTryInitializeAndAuthenticate(bool verbose) {
	const bool logVerbose = verbose;
	if (g_star_initialized)
		return true;
	if (g_star_restore_pending) return false;
	/* After explicit beam out, do not auto re-auth on door/touch; only "star beamin" or startup can auth again. */
	if (!logVerbose && g_star_user_beamed_out) {
		return false;
	}
	/* Avoid retrying init/auth on every tic (e.g. UZDoom_STAR_PlayerHasKey) when unreachable or beam-in failed.
	 * g_star_client_ready can be true while SSO still fails (STAR API up, WEB4 down); only explicit "star beamin" (verbose) clears the flag. */
	if (!logVerbose && g_star_init_failed_this_session) {
		return false;
	}
	if (logVerbose)
		g_star_init_failed_this_session = false;

	RefreshStarCliOverridesFromExeArgs();

	const char* env_username = getenv("STAR_USERNAME");
	const char* env_password = getenv("STAR_PASSWORD");
	const char* env_api_key = getenv("OGENGINE_KEY");
	const char* env_jwt = getenv("STAR_JWT_TOKEN");
	if (!HasValue(env_jwt)) env_jwt = getenv("STAR_JWT");
	const char* env_avatar_id = getenv("STAR_AVATAR_ID");

	g_star_effective_username =
		!g_star_override_username.empty() ? g_star_override_username :
		(HasValue(env_username) ? env_username : "");
	g_star_effective_password =
		!g_star_override_password.empty() ? g_star_override_password :
		(HasValue(env_password) ? env_password : "");
	g_star_effective_api_key =
		!g_star_override_api_key.empty() ? g_star_override_api_key :
		(!g_star_override_jwt.empty() ? g_star_override_jwt :
		(HasValue(env_api_key) ? env_api_key :
		(HasValue(env_jwt) ? env_jwt : "")));
	g_star_effective_avatar_id =
		!g_star_override_avatar_id.empty() ? g_star_override_avatar_id :
		(HasValue(env_avatar_id) ? env_avatar_id : "");

	const char* configuredBaseUrl = odoom_ogengine_url;
	g_star_config.base_url = HasValue(configuredBaseUrl) ? configuredBaseUrl : "https://star-api.oasisplatform.world/api";
	g_star_config.api_key = g_star_effective_api_key.empty() ? nullptr : g_star_effective_api_key.c_str();
	g_star_config.avatar_id = g_star_effective_avatar_id.empty() ? nullptr : g_star_effective_avatar_id.c_str();
	g_star_config.timeout_seconds = 30;
	/* STAR client uses this for quest tracker rows (PickQuestTrackerObjectiveDisplayLine vs multi-game keys). */
	g_star_config.client_game_source = ODOOM_GameSource();
	{
		const char* tr = (const char*)odoom_star_transport;
		g_star_config.transport = ODOOM_StreqI(tr, "native") ? 1 : 0;
	}
	{
		const char* dna = (const char*)odoom_oasis_dna_path;
		g_star_config.oasis_dna_path = (dna && dna[0]) ? dna : nullptr;
	}
	if (logVerbose) {
		StarLogInfo(
			"Init/auth start (base_url=%s, has_api_key=%s, has_avatar_id=%s, has_username=%s, has_password=%s)",
			g_star_config.base_url ? g_star_config.base_url : "(null)",
			HasValue(g_star_config.api_key) ? "yes" : "no",
			HasValue(g_star_config.avatar_id) ? "yes" : "no",
			!g_star_effective_username.empty() ? "yes" : "no",
			!g_star_effective_password.empty() ? "yes" : "no"
		);
	}

	if (!g_star_client_ready) {
		if (logVerbose) StarLogInfo("Calling ogengine_init...");
		ogengine_result_t init_result = oglib_edge_configure(&g_edge_settings);
		if (init_result == OGENGINE_SUCCESS) init_result = ogengine_init(&g_star_config);
		if (init_result != OGENGINE_SUCCESS) {
			g_star_init_failed_this_session = true;
			if (logVerbose) StarLogError("ogengine_init failed: %s", ogengine_get_last_error());
			return false;
		}
		g_star_client_ready = true;
		g_star_init_failed_this_session = false;
		if (logVerbose) StarLogInfo("ogengine_init succeeded (interop DLL/API ready).");
		ogengine_set_operation_callback(ODOOM_StarApiOperationCallback, nullptr);
		ogengine_set_quest_progress_cache_refresh(g_odoom_quest_progress_cache_refresh);
	}
	/* Always (re)apply WEB4 OASIS URL when set so auth/refresh use the correct host. Required for token refresh on restore (expired JWT). */
	{
		const char* oasis_url = (const char*)odoom_oasis_api_url;
		if (HasValue(oasis_url)) {
			ogengine_set_oasis_base_url(oasis_url);
			if (logVerbose) StarLogInfo("WEB4 OASIS API URL set to: %s (for mint/auth/refresh).", oasis_url);
		} else if (g_odoom_saved_jwt[0]) {
			/* Saved session but no OASIS URL: refresh will fall back to STAR API and likely fail. Tell user. */
			static bool s_logged_oasis_missing = false;
			if (!s_logged_oasis_missing) {
				s_logged_oasis_missing = true;
				StarLogInfo("STAR: oasis_api_url not set; token refresh may fail. Add \"oasis_api_url\": \"https://dev.api.web4.oasisomniverse.one\" to oasisstar.json for auto-renew.");
			}
		}
	}

	const char* username = g_star_effective_username.empty() ? nullptr : g_star_effective_username.c_str();
	const char* password = g_star_effective_password.empty() ? nullptr : g_star_effective_password.c_str();
	if (HasValue(username) && HasValue(password)) {
		/* Prevents duplicate AuthenticateAsync when the worker thread finished but ogengine_sync_pump has not run ODOOM_OnAuthDone yet (touch/init paths used to start a second SSO). */
		if (g_star_async_auth_pending) {
			if (logVerbose) StarLogInfo("SSO auth already in progress (awaiting main-thread completion).");
			return false;
		}
		if (ogengine_sync_auth_in_progress()) {
			if (logVerbose) StarLogInfo("SSO auth already in progress.");
			return false;
		}
		if (logVerbose) StarLogInfo("Beaming in... starting async SSO authentication.");
		ogengine_sync_auth_start(username, password, ODOOM_OnAuthDone, nullptr);
		g_star_async_auth_pending = true;
		g_star_async_auth_pending_frames = 0;
		g_star_beamin_timeout_was_shown = false;
		odoom_star_username = "Beaming in...";  /* Status bar shows this until success/fail. */
		return false; /* Result will be applied in ODOOM_OnAuthDone or timeout. */
	}

	// API-key sessions go through the same validated profile/Edge composition as saved sessions.
	if (HasValue(g_star_config.api_key) && HasValue(g_star_config.avatar_id)) {
		if (ogengine_restore_session() != OGENGINE_SUCCESS) {
			g_star_init_failed_this_session = true;
			StarLogError("Beam-in failed: %s", ogengine_get_last_error());
			return false;
		}
		g_star_restore_pending = true;
		odoom_star_username = "Beaming in...";
		return false;
	}
	// Restore session from oasisstar.json so user stays logged in between sessions.
	if (g_odoom_saved_jwt[0]) {
		if (logVerbose) StarLogInfo("\n********** OASIS SESSION RESTORE START **********");
		ogengine_result_t result = ogengine_set_saved_session(g_odoom_saved_jwt);
		if (result == OGENGINE_SUCCESS) {
			if (g_odoom_saved_refresh_token[0])
				ogengine_set_refresh_token(g_odoom_saved_refresh_token);
			result = ogengine_restore_session();
			if (result == OGENGINE_SUCCESS) {
				g_star_restore_pending = true;
				ODOOM_ResetCrossGameBeamTransferState();
				g_star_init_failed_this_session = false;
				g_star_logged_runtime_auth_failure = false;
				g_star_logged_missing_auth_config = false;
				if (g_odoom_saved_username[0])
					g_star_effective_username = g_odoom_saved_username;
				odoom_star_username = "Beaming in...";
				g_odoom_pending_loading_tracker = true;  /* Frame pump will set "Loading..." when CVars are ready */
				if (logVerbose) StarLogInfo("Restoring saved session for %s.", g_odoom_saved_username[0] ? g_odoom_saved_username : "(avatar)");
				return false;
			}
		}
		if (logVerbose) StarLogError("Saved session invalid: %s", ogengine_get_last_error());
		g_star_init_failed_this_session = true;  /* Prevent per-frame restore/auth attempts from HUD/touch paths. */
	}

	if (logVerbose && !g_star_logged_missing_auth_config) {
		g_star_logged_missing_auth_config = true;
		StarLogError("No authentication configured. Set STAR_USERNAME/STAR_PASSWORD or OGENGINE_KEY/STAR_AVATAR_ID.");
	}
	return false;
}

static const char* GetKeycardName(int keynum) {
	switch (keynum) {
		case 1: return "Red Keycard";
		case 2: return "Blue Keycard";
		case 3: return "Yellow Keycard";
		case 4: return "Skull Key";
		default: return nullptr;
	}
}

/** Name variants that the API or other games might store. Used so door check and HUD find keys regardless of name format. */
static const char* const* GetKeycardNameVariants(int keynum, int* outCount) {
	static const char* red[] = { "Red Keycard", "red_keycard", "Red keycard", "Red Key Card", "Red Key" };
	static const char* blue[] = { "Blue Keycard", "blue_keycard", "Blue keycard", "Blue Key Card", "Blue Key" };
	static const char* yellow[] = { "Yellow Keycard", "yellow_keycard", "Yellow keycard", "Yellow Key Card", "Yellow Key" };
	static const char* skull[] = { "Skull Key", "skull_key", "Skull key" };
	switch (keynum) {
		case 1: *outCount = 5; return red;
		case 2: *outCount = 5; return blue;
		case 3: *outCount = 5; return yellow;
		case 4: *outCount = 3; return skull;
		case 129: *outCount = 5; return red;    /* ZDoom extended lock 129 = red keycard */
		case 130: *outCount = 5; return blue;    /* ZDoom extended lock 130 = blue keycard */
		case 131: *outCount = 5; return yellow;  /* ZDoom extended lock 131 = yellow keycard */
		default: *outCount = 0; return nullptr;
	}
}

/** Substrings (lowercase) that must appear in item name for each key. Fallback when variant has_item fails (e.g. API name differs). */
static bool KeyNameContainsKeycard(int keynum, const char* itemName) {
	if (!itemName || !itemName[0]) return false;
	std::string lower;
	for (const char* p = itemName; *p; ++p) {
		char c = *p;
		lower.push_back(static_cast<char>(std::tolower(static_cast<unsigned char>(c == '_' ? ' ' : c))));
	}
	auto has = [&lower](const char* sub) {
		std::string s(sub);
		for (auto& c : s) c = static_cast<char>(std::tolower(static_cast<unsigned char>(c)));
		return lower.find(s) != std::string::npos;
	};
	switch (keynum) {
		case 1: case 129: return has("red") && (has("key") || has("keycard"));
		case 2: case 130: return has("blue") && (has("key") || has("keycard"));
		case 3: case 131: return has("yellow") && (has("key") || has("keycard"));
		case 4: return has("skull") && has("key");
		default: return false;
	}
}

/** Returns true if STAR inventory has this key (any name variant). If outName is non-null, set to the *actual* item name from the API list so use_item can find and consume it (C# matches by exact name). */
static bool ODOOM_STAR_HasKeycard(int keynum, const char** outName) {
	const char* engineKeyName = (keynum > 4) ? P_GetKeyNameForLock(keynum) : nullptr;
	ogengine_item_list_t* list = nullptr;
	if (ogengine_get_inventory(&list) != OGENGINE_SUCCESS || !list || !list->items) {
		/* No list: try variant names for has_item only (outName would be wrong for use_item). */
		if (!outName) {
			int n = 0;
			const char* const* names = GetKeycardNameVariants(keynum, &n);
			if (names && n > 0) {
				for (int i = 0; i < n; i++) {
					if (ogengine_has_item(names[i])) return true;
				}
			}
		}
		return false;
	}
	static char matched_name[256];
	matched_name[0] = '\0';
	bool found = false;
	for (size_t i = 0; i < list->count; i++) {
		const ogengine_item_t* it = &list->items[i];
		if (KeyNameContainsKeycard(keynum, it->name)) {
			std::strncpy(matched_name, it->name, sizeof(matched_name) - 1);
			matched_name[sizeof(matched_name) - 1] = '\0';
			found = true;
			break;
		}
		/* Engine key name fallback: only accept if item name contains engine key string AND matches this door's key type (red/blue/yellow), so e.g. "Keycard" never matches blue for a red door. */
		if (engineKeyName && it->name[0]) {
			std::string lowerItem;
			for (const char* p = it->name; *p; ++p)
				lowerItem.push_back(static_cast<char>(std::tolower(static_cast<unsigned char>(*p == '_' ? ' ' : *p))));
			std::string lowerKey(engineKeyName);
			for (auto& c : lowerKey) c = static_cast<char>(std::tolower(static_cast<unsigned char>(c)));
			if (lowerItem.find(lowerKey) != std::string::npos && KeyNameContainsKeycard(keynum, it->name)) {
				std::strncpy(matched_name, it->name, sizeof(matched_name) - 1);
				matched_name[sizeof(matched_name) - 1] = '\0';
				found = true;
				break;
			}
		}
	}
	ogengine_free_item_list(list);
	if (found && outName) *outName = matched_name;
	return found;
}

static const char* GetKeycardDescription(int keynum) {
	switch (keynum) {
		case 1: return "Red Keycard - Opens red doors";
		case 2: return "Blue Keycard - Opens blue doors";
		case 3: return "Yellow Keycard - Opens yellow doors";
		case 4: return "Skull Key - Opens skull-marked doors";
		default: return "Key";
	}
}

void UZDoom_STAR_Init(void) {
	ogengine_sync_init();
	/* Load STAR options from oasisstar.json; always ensure file exists on disk (same policy as OQuake). */
	{
		std::string path;
		if (ODOOM_FindConfigFile("oasisstar.json", path) && ODOOM_LoadJsonConfig(path.c_str())) {
			g_odoom_json_config_path = path;
			StarLogInfo("Loaded STAR config from: %s", path.c_str());
		}
		g_odoom_reapply_json_frames = 70;
		ODOOM_EnsureOasisstarJsonOnDisk();
	}
	/* Always start with default Doom face until explicit beam-in. */
	g_star_show_anorak_face = false;
	oasis_star_anorak_face = false;
	// Safe default bind for ODOOM inventory popup toggle/tab controls.
	// defaultbind does not override user-customized bindings.
	C_DoCommand("defaultbind i +user1");
	C_DoCommand("defaultbind o +user2");
	C_DoCommand("defaultbind p +user3");
	C_DoCommand("defaultbind c odoom_use_health");
	C_DoCommand("defaultbind f odoom_use_armor");
	/* HUD B/X/Z toggled from C++ raw-key edge; leave unbound so +zoom etc. never steal Z. Console: odoom_hud_toggle_* */
	C_DoCommand("defaultbind B \"\"");
	C_DoCommand("defaultbind X \"\"");
	C_DoCommand("defaultbind Z \"\"");

	StarLogInfo("\n********** GAME LOAD **********");
	StarLogInfo("STAR bootstrap: Beaming in...");
	if (StarTryInitializeAndAuthenticate(true)) { /* C# client handles inventory; overlay refreshes from get_inventory when opened. */ }
	Printf(PRINT_NONOTIFY, "STAR: debug=%s auth_source=%s initialized=%s\n",
		g_star_debug_logging ? "on" : "off",
		StarAuthSourceLabel(),
		g_star_initialized ? "yes" : "no");

	/* OASIS / ODOOM welcome splash in console (same style as OQuake) */
	Printf("\n");
	Printf("  ================================================\n");
	Printf("            O A S I S   O D O O M  " ODOOM_VERSION_STR "\n");
	Printf("               By NextGen World Ltd\n");
	Printf("  ================================================\n");
	Printf("\n");
	Printf("  " GAMENAME " " ODOOM_VERSION_STR "\n");
	Printf("  STAR API - Enabling full interoperable games across the OASIS Omniverse!\n");
	Printf("  Type 'star' in console for STAR commands.\n");
	Printf("  Locked doors: press E on the door to use a keycard (key only used when you press E).\n");
	Printf("\n");
	Printf("  Welcome to ODOOM!\n");
	Printf("\n");
}

void UZDoom_STAR_Cleanup(void) {
	ODOOM_SaveStarConfigToFiles();
	ODOOM_PushInventoryToCVars(nullptr);
	ogengine_sync_cleanup();
	g_star_async_auth_pending = false;
	if (g_star_client_ready) {
		ogengine_cleanup();
		g_star_client_ready = false;
		owKills = 0;
		g_star_initialized = false;
		sharedDoor = {};
		StarLogInfo("Cleaned up STAR API client.");
	}
}

int UZDoom_STAR_PreTouchSpecial(struct AActor* special) {
	if (!special) return 0;
	if (!StarTryInitializeAndAuthenticate(false)) {
		StarLogRuntimeAuthFailureOnce(ogengine_get_last_error());
		return 0;
	}

	// OQUAKE runtime key actors in ODOOM: report exact shared-key ids.
	static PClassActor* oqGoldKeyClass = nullptr;
	static PClassActor* oqSilverKeyClass = nullptr;
	if (!oqGoldKeyClass) oqGoldKeyClass = PClass::FindActor("OQGoldKey");
	if (!oqSilverKeyClass) oqSilverKeyClass = PClass::FindActor("OQSilverKey");
	if (oqGoldKeyClass && special->IsKindOf(oqGoldKeyClass)) {
		StarLogInfo("Pickup detected: OQGoldKey (id=%d).", OGENGINE_PICKUP_OQUAKE_GOLD_KEY);
		return OGENGINE_PICKUP_OQUAKE_GOLD_KEY;
	}
	if (oqSilverKeyClass && special->IsKindOf(oqSilverKeyClass)) {
		StarLogInfo("Pickup detected: OQSilverKey (id=%d).", OGENGINE_PICKUP_OQUAKE_SILVER_KEY);
		return OGENGINE_PICKUP_OQUAKE_SILVER_KEY;
	}

	auto kt = PClass::FindActor(NAME_Key);
	if (kt && special->IsKindOf(kt)) {
		AActor* def = GetDefaultByType(special->GetClass());
		if (!def) return 0;

		int keynum = def->special1;
		if (!(gameinfo.gametype & GAME_DoomChex)) {
			/* Heretic/Hexen/Strife keys are not the four Doom keycards: sync them as named KeyItems. */
			const char* kcls = special->GetClass()->TypeName.GetChars();
			g_star_pending_item_name = ToStarItemName(kcls);
			g_star_pending_item_desc = std::string("Key (") + ODOOM_GameSource() + ")";
			g_star_pending_item_amount = 1;
			g_star_pending_item_type = "KeyItem";
			g_star_has_pending_item = true;
			g_star_pre_touch_health = -1;
			g_star_pre_touch_armor = -1;
			StarLogInfo("Pickup detected: %s key %s.", ODOOM_GameSource(), kcls ? kcls : "?");
			return OGENGINE_PICKUP_GENERIC_ITEM;
		}
		if (keynum <= 0 || keynum > 4) return 0;
		StarLogInfo("Pickup detected: Doom key special1=%d.", keynum);
		return keynum;
	}

	// Generic inventory sync path: health, armor, ammo, weapons. Engine CallTouch runs first (gives item to player);
	// when engine didn't consume we destroy and add to STAR. PostTouchSpecial adds to STAR/mint for all (including weapons).
	auto invType = PClass::FindActor(NAME_Inventory);
	if (invType && special->IsKindOf(invType)) {
		const char* cls = special->GetClass()->TypeName.GetChars();
		const char* type = "Item";
		auto weaponType = PClass::FindActor(NAME_Weapon);
		auto ammoType = PClass::FindActor(NAME_Ammo);
		if (weaponType && special->IsKindOf(weaponType)) type = "Weapon";
		else if (ammoType && special->IsKindOf(ammoType)) type = "Ammo";
		else if (cls && (strstr(cls, "Armor") || strstr(cls, "armor"))) type = "Armor";
		else if (cls && (strstr(cls, "Health") || strstr(cls, "health") || strstr(cls, "Medikit") || strstr(cls, "Stimpack"))) type = "Health";
		if (cls && (strstr(cls, "SoulSphere") || strstr(cls, "Megasphere") || strstr(cls, "InvulnSphere")
			|| strstr(cls, "RadSuit") || strstr(cls, "BlurSphere"))) {
			type = "Powerup";
		}

		/* Heretic/Hexen artifacts live in the player's inventory bar, not health/armor. */
		if (cls && strncmp(cls, "Arti", 4) == 0) type = "Artifact";

		g_star_pending_item_name = ToStarItemName(cls);
		{
			int hamt = GetHealthOrArmorAmount(cls);
			if (cls && strstr(cls, "Megasphere")) {
				g_star_pending_item_desc = "Megasphere pickup (+200 health, +200 armor)";
				g_star_pending_item_amount = 1;
			} else if (hamt > 0) {
				g_star_pending_item_desc = g_star_pending_item_name + " (+" + std::to_string(hamt) + ")";
				g_star_pending_item_amount = 1;  /* 1 qty like OQUAKE; (+X) in description */
			} else {
				g_star_pending_item_desc = std::string("Picked up ") + (cls ? cls : "Item");
				int amt = GetHardcodedAmmoAmount(cls);
				g_star_pending_item_amount = (amt > 0) ? amt : 1;
			}
		}
		g_star_pending_item_type = type;
		g_star_has_pending_item = true;
		/* Store player stats before touch: we only add to STAR when engine would leave item on floor (did not apply). */
		{
			FLevelLocals* level = primaryLevel;
			player_t* pl = level ? level->GetConsolePlayer() : nullptr;
			if (pl && pl->mo) {
				g_star_pre_touch_health = pl->mo->health;
				AActor* arm = pl->mo->FindInventory(FName("BasicArmor"), true);
				g_star_pre_touch_armor = arm ? arm->IntVar(FName("Amount")) : 0;
			} else {
				g_star_pre_touch_health = -1;
				g_star_pre_touch_armor = -1;
			}
		}
		StarLogInfo("Pickup detected: %s (type=%s, amount=%d).", cls ? cls : "Inventory", type, g_star_pending_item_amount);
		/* Weapons: return OGENGINE_PICKUP_WEAPON so the engine never destroys the actor (CallTouch gives weapon to player); we still run PostTouchSpecial to add/mint in STAR. */
		if (weaponType && special->IsKindOf(weaponType))
			return OGENGINE_PICKUP_WEAPON;
		/* Always return GENERIC_ITEM so engine runs CallTouch; we only add to STAR in PostTouchSpecial when engine didn't consume (e.g. at max). Avoids standing-on-pickup spam and ensures item is destroyed by game logic. use_armor_on_pickup/use_health_on_pickup are respected when at max (add to STAR if allow_pickup_if_max). */
		return OGENGINE_PICKUP_GENERIC_ITEM;
	}

	return 0;
}

void UZDoom_STAR_PostTouchSpecial(int keynum) {
	if (keynum <= 0) return;
	if (!StarTryInitializeAndAuthenticate(false)) {
		StarLogRuntimeAuthFailureOnce(ogengine_get_last_error());
		return;
	}

	const char* name = nullptr;
	const char* desc = nullptr;
	const char* itemType = "KeyItem";
	if (keynum == OGENGINE_PICKUP_OQUAKE_GOLD_KEY) {
		name = "Gold Key";
		desc = "Gold key - Opens gold doors in OQuake";
	} else if (keynum == OGENGINE_PICKUP_OQUAKE_SILVER_KEY) {
		name = "Silver Key";
		desc = "Silver key - Opens silver doors in OQuake";
	} else if (keynum >= 1 && keynum <= 4) {
		name = GetKeycardName(keynum);
		desc = GetKeycardDescription(keynum);
	} else if ((keynum == OGENGINE_PICKUP_GENERIC_ITEM || keynum == OGENGINE_PICKUP_WEAPON) && g_star_has_pending_item) {
		name = g_star_pending_item_name.c_str();
		desc = g_star_pending_item_desc.c_str();
		itemType = g_star_pending_item_type.empty() ? "Item" : g_star_pending_item_type.c_str();
	}
	if (!name || !desc) return;

	/*
	 * Quest progress for pickups: routed through ogengine_queue_add_item / queue_pickup_with_mint / queue_quest_progress_from_pickup,
	 * which all enqueue EnqueueQuestProgressFromGame in OGEngineClient (active quest on server). oasisstar.json / odoom_star_* CVars affect
	 * inventory/mint and whether PostTouch returns early (e.g. at max health with allow_if_max=0); they do not load objectives locally.
	 * When the engine never applies a pickup, we do not send health/armor collected deltas (would mis-state progress).
	 */
	/* Health/armor: compare PreTouch snapshot to PostTouch stats. If engine consumed the pickup and always_add_items=0, report quest progress and return (no duplicate STAR row). If always_add=1, add_item below sends progress once — do not return early when consumed. At max with always_add=0, optionally skip add_item. */
	if (keynum == OGENGINE_PICKUP_GENERIC_ITEM && itemType && g_star_pre_touch_health >= 0) {
		FLevelLocals* level = primaryLevel;
		player_t* pl = level ? level->GetConsolePlayer() : nullptr;
		if (pl && pl->mo) {
			int config_max_health = 200, config_max_armor = 200;
			int allow_if_max = 1;
			{
				FBaseCVar* v = FindCVar("odoom_star_max_health", nullptr);
				if (v && v->GetRealType() == CVAR_Int) config_max_health = v->GetGenericRep(CVAR_Int).Int;
				if (config_max_health <= 0) config_max_health = 200;
				v = FindCVar("odoom_star_max_armor", nullptr);
				if (v && v->GetRealType() == CVAR_Int) config_max_armor = v->GetGenericRep(CVAR_Int).Int;
				if (config_max_armor <= 0) config_max_armor = 200;
				v = FindCVar("odoom_star_always_allow_pickup_if_max", nullptr);
				if (v && v->GetRealType() == CVAR_Int) allow_if_max = v->GetGenericRep(CVAR_Int).Int ? 1 : 0;
			}
			int cur_health = pl->mo->health;
			AActor* arm = pl->mo->FindInventory(FName("BasicArmor"), true);
			int cur_armor = arm ? arm->IntVar(FName("Amount")) : 0;
			const bool isPowerupType = (strstr(itemType, "owerup") != nullptr);
			const bool nameIsMegaCombo = name && (ODOOM_NameEqualsCanon(name, kOasisMegaHealthArmor) || strstr(name, "Mega Sphere") != nullptr);
			const bool nameIsMegaHealthStyle = name && (ODOOM_NameEqualsCanon(name, kOasisMegaHealth) || strstr(name, "Soul Sphere") != nullptr);
			const bool isHealthItem = (strstr(itemType, "Health") != nullptr || strstr(itemType, "health") != nullptr)
				|| (isPowerupType && (nameIsMegaHealthStyle || nameIsMegaCombo));
			const bool isArmorItem = (strstr(itemType, "Armor") != nullptr || strstr(itemType, "armor") != nullptr)
				|| (isPowerupType && nameIsMegaCombo);
			const bool consumedHealth = isHealthItem && cur_health > g_star_pre_touch_health;
			const bool consumedArmor = isArmorItem && cur_armor > g_star_pre_touch_armor;
			Printf(PRINT_NONOTIFY,
				"[STAR] PostTouch health/armor: name=%s type=%s preH=%d curH=%d preA=%d curA=%d always_add=%d consumedH=%d consumedA=%d\n",
				name, itemType, g_star_pre_touch_health, cur_health, g_star_pre_touch_armor, cur_armor,
				odoom_star_always_add_items_to_inventory ? 1 : 0, consumedHealth ? 1 : 0, consumedArmor ? 1 : 0);
			if ((consumedHealth || consumedArmor) && !odoom_star_always_add_items_to_inventory) {
				ODOOM_QueueQuestProgressForConsumedPickup(name, itemType);
				g_star_has_pending_item = false;
				g_star_pending_item_name.clear();
				g_star_pending_item_desc.clear();
				g_star_pending_item_type.clear();
				g_star_pending_item_amount = 1;
				return;
			}
			if (!odoom_star_always_add_items_to_inventory) {
				/* At max with allow_if_max=0 we skip STAR inventory, but the engine still consumed the world pickup — report quest progress. */
				if (isHealthItem && g_star_pre_touch_health >= config_max_health && !allow_if_max) {
					ODOOM_QueueQuestProgressForConsumedPickup(name, itemType);
					g_star_has_pending_item = false;
					g_star_pending_item_name.clear();
					g_star_pending_item_desc.clear();
					g_star_pending_item_type.clear();
					g_star_pending_item_amount = 1;
					return;
				}
				if (isArmorItem && g_star_pre_touch_armor >= config_max_armor && !allow_if_max) {
					ODOOM_QueueQuestProgressForConsumedPickup(name, itemType);
					g_star_has_pending_item = false;
					g_star_pending_item_name.clear();
					g_star_pending_item_desc.clear();
					g_star_pending_item_type.clear();
					g_star_pending_item_amount = 1;
					return;
				}
				/*
				 * Armor pickups: PostTouch can run before BasicArmor.Amount updates in the same tic (health often bumps first).
				 * If we fall through, debounce or add_item may never run — no quest delta. Treat armor like consumed when
				 * always_add_items=0: report quest progress and skip STAR row (engine applied armor in-world).
				 */
				if (isArmorItem && !odoom_star_always_add_items_to_inventory && !consumedArmor) {
					ODOOM_QueueQuestProgressForConsumedPickup(name, itemType);
					g_star_has_pending_item = false;
					g_star_pending_item_name.clear();
					g_star_pending_item_desc.clear();
					g_star_pending_item_type.clear();
					g_star_pending_item_amount = 1;
					return;
				}
			}
		} else {
			Printf(PRINT_NONOTIFY, "[STAR] PostTouch health/armor: skip (no player mo) name=%s type=%s\n", name ? name : "", itemType ? itemType : "");
		}
	} else if (keynum == OGENGINE_PICKUP_GENERIC_ITEM && itemType && g_star_pre_touch_health < 0) {
		Printf(PRINT_NONOTIFY, "[STAR] PostTouch health/armor: no pre-touch snapshot (preH=%d) name=%s type=%s — using add_item path only\n",
			g_star_pre_touch_health, name ? name : "", itemType ? itemType : "");
	}

	/* Debounce generic/weapon pickups so standing on a stimpack (etc.) doesn't spam: only queue same item once per 0.5s.
	 * Health/armor are excluded — otherwise a clip then armor (or two armor types) within the window drops the second pickup entirely. */
	if (keynum == OGENGINE_PICKUP_GENERIC_ITEM || keynum == OGENGINE_PICKUP_WEAPON) {
		std::string key = std::string(name) + "|" + (itemType ? itemType : "Item");
		int now = I_GetTime();
		const bool debounceExempt = itemType && (strstr(itemType, "Health") || strstr(itemType, "health") ||
			strstr(itemType, "Armor") || strstr(itemType, "armor")
			|| (strstr(itemType, "owerup") != nullptr && name && ODOOM_ItemNameIsCanonicalPhase1Powerup(name)));
		if (!debounceExempt && key == g_star_last_generic_key && (now - g_star_last_generic_tic) < g_star_generic_debounce_ticks)
			return;
		if (!debounceExempt) {
			g_star_last_generic_key = key;
			g_star_last_generic_tic = now;
		}
	}

	/* C# client does all heavy lifting: queue pickup (mint if enabled, then add_item) or queue add_item only. */
	bool isKey = (keynum >= 1 && keynum <= 4) || keynum == OGENGINE_PICKUP_OQUAKE_GOLD_KEY || keynum == OGENGINE_PICKUP_OQUAKE_SILVER_KEY;
	bool isWeapon = itemType && (strstr(itemType, "Weapon") != nullptr || strstr(itemType, "weapon") != nullptr);
	bool isArmor = itemType && (strstr(itemType, "Armor") != nullptr || strstr(itemType, "armor") != nullptr);
	bool isPowerup = itemType && (strstr(itemType, "owerup") != nullptr || strstr(itemType, "Health") != nullptr);
	bool doMint = (isKey && odoom_star_mint_keys) || (isWeapon && odoom_star_mint_weapons) || (isArmor && odoom_star_mint_armor) || (isPowerup && odoom_star_mint_powerups);
	int qty = 1;
	if ((keynum == OGENGINE_PICKUP_GENERIC_ITEM || keynum == OGENGINE_PICKUP_WEAPON) && g_star_has_pending_item) {
		/* Health/armor: 1 qty with (+X) in desc (like OQUAKE); ammo/weapons use amount or 1 */
		if (isArmor || (itemType && (strstr(itemType, "Health") != nullptr || strstr(itemType, "health") != nullptr))
			|| (isPowerup && name && (ODOOM_NameEqualsCanon(name, kOasisMegaHealth) || ODOOM_NameEqualsCanon(name, kOasisMegaHealthArmor)
				|| strstr(name, "Soul Sphere") != nullptr || strstr(name, "Mega Sphere") != nullptr)))
			qty = 1;
		else
			qty = (g_star_pending_item_amount > 0) ? g_star_pending_item_amount : 1;
	}
	const char* provider = (const char*)odoom_star_nft_provider;
	if (!provider || !provider[0]) provider = "SolanaOASIS";
	const char* send_to_addr = (const char*)odoom_star_send_to_address_after_minting;
	if (send_to_addr && !send_to_addr[0]) send_to_addr = nullptr;

	g_star_last_pickup_name = name;
	g_star_last_pickup_type = itemType;
	g_star_last_pickup_desc = desc;
	g_star_has_last_pickup = true;
	if (doMint)
		ogengine_queue_pickup_with_mint(name, desc, ODOOM_GameSource(), itemType ? itemType : "KeyItem", 1, provider, send_to_addr, qty);
	else
		ogengine_queue_add_item(name, desc, ODOOM_GameSource(), itemType ? itemType : "KeyItem", nullptr, qty, 1);

	/* Use the same path the engine uses: PrintPickupMessage (status bar message + Printf) and S_Sound (pickup sound). */
	if ((keynum == OGENGINE_PICKUP_GENERIC_ITEM || keynum == OGENGINE_PICKUP_WEAPON) && desc && desc[0]) {
		FString msg(desc);
		PrintPickupMessage(true, msg);
		FLevelLocals* level = primaryLevel;
		if (level) {
			player_t* pl = level->GetConsolePlayer();
			if (pl && pl->mo)
				S_Sound(pl->mo, CHAN_ITEM, (EChanFlags)(CHANF_NOPAUSE | CHANF_MAYBE_LOCAL), "misc/i_pkup", 1.f, 1.f);
		}
	}

	/* Quest objective completion (fire-and-forget; no callback needed). */
	static const char ODOOM_DEFAULT_QUEST_ID[] = "cross_dimensional_keycard_hunt";
	if (keynum >= 1 && keynum <= 3) {
		const char* obj = (keynum == 1) ? "doom_red_keycard" : (keynum == 2) ? "doom_blue_keycard" : "doom_yellow_keycard";
		StarLogInfo("[Quests] ODOOM: completing objective quest=%s objective=%s (keycard pickup)", ODOOM_DEFAULT_QUEST_ID, obj);
		ogengine_result_t r = ogengine_complete_quest_objective(ODOOM_DEFAULT_QUEST_ID, obj, ODOOM_GameSource());
		if (r != OGENGINE_SUCCESS)
			StarLogInfo("[Quests] ODOOM: complete_quest_objective failed: %s", ogengine_get_last_error());
		else
			g_odoom_quest_tracker_needs_refresh = true;
	} else if (keynum == OGENGINE_PICKUP_OQUAKE_SILVER_KEY) {
		StarLogInfo("[Quests] ODOOM: completing objective quest=%s objective=quake_silver_key (OQuake silver key pickup)", ODOOM_DEFAULT_QUEST_ID);
		ogengine_result_t r = ogengine_complete_quest_objective(ODOOM_DEFAULT_QUEST_ID, "quake_silver_key", ODOOM_GameSource());
		if (r != OGENGINE_SUCCESS)
			StarLogInfo("[Quests] ODOOM: complete_quest_objective failed: %s", ogengine_get_last_error());
		else
			g_odoom_quest_tracker_needs_refresh = true;
	} else if (keynum == OGENGINE_PICKUP_OQUAKE_GOLD_KEY) {
		StarLogInfo("[Quests] ODOOM: completing objective quest=%s objective=quake_gold_key (OQuake gold key pickup)", ODOOM_DEFAULT_QUEST_ID);
		ogengine_result_t r = ogengine_complete_quest_objective(ODOOM_DEFAULT_QUEST_ID, "quake_gold_key", ODOOM_GameSource());
		if (r != OGENGINE_SUCCESS)
			StarLogInfo("[Quests] ODOOM: complete_quest_objective failed: %s", ogengine_get_last_error());
		else
			g_odoom_quest_tracker_needs_refresh = true;
	}

	if (keynum == OGENGINE_PICKUP_GENERIC_ITEM || keynum == OGENGINE_PICKUP_WEAPON) {
		g_star_has_pending_item = false;
		g_star_pending_item_name.clear();
		g_star_pending_item_desc.clear();
		g_star_pending_item_type.clear();
		g_star_pending_item_amount = 1;
	}
}

/* Use button (E) in ticcmd_t.buttons. Matches engine BT_USE = 2. */
#define ODOOM_BT_USE 2

int UZDoom_STAR_CheckDoorAccess(struct AActor* owner, int keynum, int remote) {
    FLevelLocals* level = primaryLevel;
    if (!level || !owner || keynum <= 0) return 0;
    player_t* pl = level->GetConsolePlayer();
    if (!pl || pl->mo != owner || !(pl->cmd.buttons & ODOOM_BT_USE)) return 0;
    if (!StarTryInitializeAndAuthenticate(false)) {
        StarLogRuntimeAuthFailureOnce(ogengine_get_last_error());
        return 0;
    }
    if (g_star_effective_avatar_id.empty() && g_star_effective_username.empty()) return 0;
    if (sharedDoor.lock && !sharedDoor.Current()) sharedDoor = {};
    if (sharedDoor.lock) {
        if (!sharedDoor.approved || sharedDoor.lock != keynum || sharedDoor.remote != remote) return 0;
        sharedDoor = {};
        return 1;
    }
    if (ogengine_sync_use_item_in_progress()) return 0;
    const char* keyname = nullptr;
    if (!ODOOM_STAR_HasKeycard(keynum, &keyname) || !KeyNameContainsKeycard(keynum, keyname)) return 0;
    sharedDoor.lock = keynum;
    sharedDoor.remote = remote;
    sharedDoor.level = level;
    sharedDoor.map = level->MapName.GetChars();
    sharedDoor.avatar = g_star_effective_avatar_id;
    sharedDoor.username = g_star_effective_username;
    ODOOM_SetToastMessage("Checking key...");
    ogengine_sync_use_item_start(keyname, "odoom_door", ODOOM_OnUseItemDone, nullptr);
    return 0;
}

/** Read-only check for HUD/status bar: returns true if STAR has this key (so key icon can be drawn). Call when quiet==true in P_CheckKeys. */
int UZDoom_STAR_PlayerHasKey(int keynum) {
	if (keynum <= 0) return 0;
	if (!StarTryInitializeAndAuthenticate(false)) return 0;
	return ODOOM_STAR_HasKeycard(keynum, nullptr) ? 1 : 0;
}

int UZDoom_STAR_AlwaysAllowPickup(void) {
	FBaseCVar* v = FindCVar("odoom_star_always_allow_pickup_if_max", nullptr);
	if (v && v->GetRealType() == CVAR_Int) return (v->GetGenericRep(CVAR_Int).Int != 0) ? 1 : 0;
	return 1;
}

/** Called from a_doors.cpp EV_DoDoor before P_CheckKeys. No-op to avoid log spam (engine calls every tic). */
void ODOOM_STAR_LogEvDoDoorLock(int lock) {
	(void)lock;
}

void ODOOM_STAR_LogLineDoorKeyCheck(int keynum) {
	(void)keynum;
}

void ODOOM_STAR_LogActivateLineUse(int activationType, int special, int locknumber) {
	(void)activationType;
	(void)special;
	(void)locknumber;
}

void ODOOM_STAR_LogDoorLockedRaiseLock(int lock) {
	(void)lock;
}

void UZDoom_STAR_OnBossKilled(const char* boss_name) {
	if (!boss_name || !boss_name[0] || !g_star_initialized) return;
	if (!StarTryInitializeAndAuthenticate(false)) return;
	char nft_id[128] = {};
	char desc[256];
	std::snprintf(desc, sizeof(desc), "Boss defeated in ODOOM: %s", boss_name);
	const char* prov = (const char*)odoom_star_nft_provider;
	ogengine_result_t r = ogengine_create_monster_nft(boss_name, desc, ODOOM_GameSource(), "{}", prov && prov[0] ? prov : nullptr, nft_id);
	if (r == OGENGINE_SUCCESS && nft_id[0])
		Printf(PRINT_HIGH, "WEB4 OASIS API: Boss NFT created for \"%s\". ID: %s\n", boss_name, nft_id);
	else if (r != OGENGINE_SUCCESS) {
		const char* err = ogengine_get_last_error();
		Printf(PRINT_HIGH, "WEB4 OASIS API: Boss NFT failed for \"%s\": %s\n", boss_name, err && err[0] ? err : "unknown");
	}
}

static bool ODOOM_StrEqNoCase(const char* a, const char* b) {
	if (!a || !b) return (a == b);
	while (*a && *b) {
		if (std::tolower(static_cast<unsigned char>(*a)) != std::tolower(static_cast<unsigned char>(*b))) return false;
		++a; ++b;
	}
	return (*a == *b);
}

static const ODOOM_MonsterEntry* ODOOM_FindMonsterByEngineName(const char* engine_name) {
	if (!engine_name || !engine_name[0]) return nullptr;
	/* Map common engine names to table entries (UZDoom/GZDoom may use different class names). */
	if (ODOOM_StrEqNoCase(engine_name, "FormerHuman") || ODOOM_StrEqNoCase(engine_name, "FormerHumanTrooper")) engine_name = "ZombieMan";
	if (ODOOM_StrEqNoCase(engine_name, "FormerHumanSergeant")) engine_name = "ShotgunGuy";
	for (int i = 0; ODOOM_MONSTERS[i].engineName; i++)
		if (ODOOM_StrEqNoCase(ODOOM_MONSTERS[i].engineName, engine_name)) return &ODOOM_MONSTERS[i];
	return nullptr;
}
static bool ODOOM_ShouldMintMonster(const char* monster_name) {
	if (!monster_name || !monster_name[0]) return false;
	const ODOOM_MonsterEntry* e = ODOOM_FindMonsterByEngineName(monster_name);
	if (!e) return false;
	auto it = g_odoom_mint_monster_flags.find(e->configKey);
	if (it != g_odoom_mint_monster_flags.end()) return it->second != 0;
	return true;  /* default 1 for known monsters */
}

void UZDoom_STAR_OnMonsterKilled(const char* monster_name) {
	if (!monster_name || !monster_name[0] || !g_star_initialized) return;
	const ODOOM_MonsterEntry* e = ODOOM_FindMonsterByEngineName(monster_name);
	if (!e) {
		Printf(PRINT_HIGH, "ODOOM STAR: unknown monster \"%s\" (no XP/mint)\n", monster_name);
		return;
	}
	if (!StarTryInitializeAndAuthenticate(false)) return;
	int do_mint = ODOOM_ShouldMintMonster(monster_name) ? 1 : 0;
	const char* prov = (const char*)odoom_star_nft_provider;
	if (!prov || !prov[0]) prov = "SolanaOASIS";
	/* All work (XP, mint, add item) runs on C# background thread; never blocks the game. */
	if (g_star_initialized && odoom_hud_practice) {
        auto now = std::chrono::steady_clock::now();
        if (!owKills || now >= owRunEnd) {
            owRunEnd = now + std::chrono::seconds(60);
            owKills = 0;
        }
        ++owKills;
    }
    ogengine_queue_monster_kill(e->engineName, e->displayName, e->xp, e->isBoss ? 1 : 0, do_mint, prov, ODOOM_GameSource());
	/* Next frame: repush tracker CVars after C# merges kill into quest cache (or after optimistic merge). */
	g_odoom_quest_tracker_needs_refresh = true;
}

//-----------------------------------------------------------------------------
// STAR console command (star <subcmd> [args...]) for testing the STAR API
//-----------------------------------------------------------------------------
static bool StarInitialized(void) {
	return g_star_initialized;
}

static void oasis_open_url(const char *url)
{
	if (!url || !url[0]) return;
#ifdef _WIN32
	{ char _cmd[512]; snprintf(_cmd, sizeof(_cmd), "start \"\" \"%s\"", url); (void)system(_cmd); }
#elif defined(__APPLE__)
	{ char _cmd[512]; snprintf(_cmd, sizeof(_cmd), "open \"%s\"", url); (void)system(_cmd); }
#else
	{ char _cmd[512]; snprintf(_cmd, sizeof(_cmd), "xdg-open \"%s\" &", url); (void)system(_cmd); }
#endif
}

/** Set toast message for ZScript (same as inventory popup "at max" feedback). */
static void ODOOM_SetToastMessage(const char* msg) {
	if (!msg || !msg[0]) return;
	FBaseCVar* toastMsgCv = FindCVar("odoom_star_toast_message", nullptr);
	FBaseCVar* toastFramesCv = FindCVar("odoom_star_toast_frames", nullptr);
	if (toastMsgCv && toastMsgCv->GetRealType() == CVAR_String) {
		UCVarValue val; val.String = (char*)msg;
		toastMsgCv->SetGenericRep(val, CVAR_String);
	}
	if (toastFramesCv && toastFramesCv->GetRealType() == CVAR_Int) {
		UCVarValue v; v.Int = 105; /* ~3 sec at 35 fps, same as popup */
		toastFramesCv->SetGenericRep(v, CVAR_Int);
	}
}

static bool ODOOM_AnyStarPopupOpenForHudToggle(void)
{
	FBaseCVar* inv = FindCVar("odoom_inventory_open", nullptr);
	if (inv && inv->GetRealType() == CVAR_Int && inv->GetGenericRep(CVAR_Int).Int != 0)
		return true;
	FBaseCVar* q = FindCVar("odoom_quest_popup_open", nullptr);
	if (q && q->GetRealType() == CVAR_Int && q->GetGenericRep(CVAR_Int).Int != 0)
		return true;
	FBaseCVar* s = FindCVar("odoom_send_popup_open", nullptr);
	if (s && s->GetRealType() == CVAR_Int && s->GetGenericRep(CVAR_Int).Int != 0)
		return true;
	return false;
}

static void ODOOM_FlipHudIntCVar(const char* cvarName)
{
	if (ODOOM_AnyStarPopupOpenForHudToggle())
		return;
	ODOOM_FlipHudIntCVarImpl(cvarName);
}

CCMD(odoom_hud_toggle_beamed) { ODOOM_FlipHudIntCVar("odoom_hud_show_beamed"); }
CCMD(odoom_hud_toggle_xp) { ODOOM_FlipHudIntCVar("odoom_hud_show_xp"); }
CCMD(odoom_hud_toggle_timer) { ODOOM_FlipHudIntCVar("odoom_hud_show_timer"); }

CCMD(odoom_use_health)
{
	if (!g_star_initialized || ogengine_sync_use_item_in_progress()) return;
	std::string name, type;
	if (!ODOOM_FindFirstHealthOrArmorInInventory(true, &name, &type)) {
		Printf("No health item in STAR inventory.\n");
		return;
	}
	const char* blockMsg = nullptr;
	if (ODOOM_WouldUseExceedMax(name, type, &blockMsg)) {
		if (blockMsg) {
			ODOOM_SetToastMessage(blockMsg);
			Printf(PRINT_HIGH, "%s\n", blockMsg);
		}
		return;
	}
	g_star_use_pending_name = name;
	g_star_use_pending_type = type;
	ogengine_sync_use_item_start(name.c_str(), "odoom_use_health", ODOOM_OnUseItemFromInventoryDone, nullptr);
}

CCMD(odoom_use_armor)
{
	if (!g_star_initialized || ogengine_sync_use_item_in_progress()) return;
	std::string name, type;
	if (!ODOOM_FindFirstHealthOrArmorInInventory(false, &name, &type)) {
		Printf("No armor item in STAR inventory.\n");
		return;
	}
	const char* blockMsg = nullptr;
	if (ODOOM_WouldUseExceedMax(name, type, &blockMsg)) {
		if (blockMsg) {
			ODOOM_SetToastMessage(blockMsg);
			Printf(PRINT_HIGH, "%s\n", blockMsg);
		}
		return;
	}
	g_star_use_pending_name = name;
	g_star_use_pending_type = type;
	ogengine_sync_use_item_start(name.c_str(), "odoom_use_armor", ODOOM_OnUseItemFromInventoryDone, nullptr);
}

CCMD(odoom_quest_toggle)
{
	if (!g_star_initialized) return;
	FBaseCVar* popupVar = FindCVar("odoom_quest_popup_open", nullptr);
	if (popupVar && popupVar->GetRealType() == CVAR_Int) {
		int cur = popupVar->GetGenericRep(CVAR_Int).Int;
		UCVarValue val; val.Int = cur ? 0 : 1;
		popupVar->SetGenericRep(val, CVAR_Int);
	}
}

CCMD(star)
{
	if (argv.argc() < 2) {
		Printf("\n");
		Printf("  Welcome to ODOOM!\n");
		Printf("\n");
		Printf(TEXTCOLOR_GREEN "STAR API console commands (ODOOM):\n");
		Printf("\n");
		Printf("  star version        - Show integration and API status\n");
		Printf("  star status         - Show init state and last error\n");
		Printf("  HUD: B / X / Z      - Toggle beamed-in line, XP, timer (native keys; off while inventory/quest/send open). O = tracker. Console: odoom_hud_toggle_* \n");
		Printf("  star cup [join|clan <name>|league|sprint|monsters|pvp|phone|weekly|monthly|quarterly|annual|ongoing|leaders|previous|off] (append clan to a score view) - read first. Solo or clan entry lasts all week.\n");
        Printf("  star inventory      - List items in STAR inventory\n");
		Printf("  star lastpickup     - Show most recent synced pickup\n");
		Printf("  star has <item>     - Check if you have an item (e.g. Red Keycard)\n");
		Printf("  star add <item> [desc] [type] - Add item (e.g. star add Red Keycard)\n");
		Printf("  star use <item> [context]     - Use item (e.g. star use Red Keycard door)\n");
		Printf("  star quest start <id>        - Start a quest\n");
		Printf("  star quest objective <quest> <obj> - Complete quest objective\n");
		Printf("  star quest complete <id>    - Complete a quest\n");
		Printf("  star bossnft <name> [desc]   - Create boss NFT\n");
		Printf("  star deploynft <nft_id> <game> [loc] - Deploy boss NFT\n");
		Printf("  star pickup ifmax <0|1> - At max: 1=pick up into STAR, 0=original Doom (leave on floor)\n");
		Printf("  star pickup all <0|1> - 1=always add to STAR even when engine uses it, 0=only when at max\n");
		Printf("  star pickup keycard <red|blue|yellow|skull> - Add keycard to STAR inventory (admin only)\n");
		Printf("  star debug on|off|status - Toggle STAR debug logging in console\n");
		Printf("  star face on|off|status - Toggle beamed-in face switch (default on)\n");
		Printf("  star config        - Show current STAR config (URLs, beam face, stack, mint NFT, provider, max_health, max_armor)\n");
		Printf("  star config save   - Write config to oasisstar.json now (also saved on exit)\n");
		Printf("  star stack <armor|weapons|powerups|keys> <0|1> - Stack (1) or unlock (0) per category\n");
		Printf("  star mint <armor|weapons|powerups|keys> <0|1> - Mint NFT when collecting (1=on, 0=off)\n");
		Printf("  star mint monster <name> <0|1> - Mint NFT when killing (e.g. star mint monster odoom_cacodemon 0)\n");
		Printf("  star nftprovider <name> - Default NFT mint provider (e.g. SolanaOASIS)\n");
		Printf("  star seturl <url>       - Set STAR API URL (saved to config)\n");
		Printf("  star setoasisurl <url>  - Set OASIS API URL (saved to config)\n");
		Printf("  star reloadconfig  - Reload from oasisstar.json\n");
		Printf("  star beamin [user pass]|[jwt <token> [avatar]] [-noface] - Beam in/authenticate\n");
		Printf("  star beamout  - Log out / disconnect from STAR\n");
		Printf("\n");
		return;
	}
	const char* sub = argv[1];
	if (strcmp(sub, "offline") == 0) {
		char message[512];
		oglib_edge_command(argv.argc() > 2 ? argv[2] : "status", message, sizeof(message));
		Printf("%s\n", message);
		return;
	}
	if (strcmp(sub, "pickup") == 0) {
		Printf("\n");
		if (argv.argc() >= 4 && strcmp(argv[2], "ifmax") == 0) {
			int on = (argv[3][0] == '1' && argv[3][1] == '\0') ? 1 : 0;
			odoom_star_always_allow_pickup_if_max = on;
			ODOOM_SaveStarConfigToFiles();
			Printf("Pick up when at max (always_allow_pickup_if_max) set to %s. Config saved.\n", on ? "1" : "0");
			Printf("\n");
			return;
		}
		if (argv.argc() >= 4 && strcmp(argv[2], "all") == 0) {
			int on = (argv[3][0] == '1' && argv[3][1] == '\0') ? 1 : 0;
			odoom_star_always_add_items_to_inventory = on;
			ODOOM_SaveStarConfigToFiles();
			Printf("Always add to STAR (always_add_items_to_inventory) set to %s. Config saved.\n", on ? "1" : "0");
			Printf("\n");
			return;
		}
		if (argv.argc() < 4 || strcmp(argv[2], "keycard") != 0) {
			Printf("Usage: star pickup ifmax <0|1> - At max: 1=still pick up into STAR, 0=original Doom (leave on floor)\n");
			Printf("       star pickup all <0|1> - 1=always add to STAR even when engine uses it, 0=only when at max\n");
			Printf("       star pickup keycard <red|blue|yellow|skull> - Add keycard to STAR inventory (admin only)\n");
			Printf("\n");
			return;
		}
		if (!StarAllowPrivilegedCommands()) { Printf("Only dellams or anorak can use star pickup keycard.\n"); Printf("\n"); return; }
		const char* color = argv[3];
		const char* name = nullptr;
		const char* desc = nullptr;
		if (strcmp(color, "red") == 0)    { name = "Red Keycard";  desc = "Red Keycard - Opens red doors"; }
		else if (strcmp(color, "blue") == 0)   { name = "Blue Keycard";  desc = "Blue Keycard - Opens blue doors"; }
		else if (strcmp(color, "yellow") == 0) { name = "Yellow Keycard"; desc = "Yellow Keycard - Opens yellow doors"; }
		else if (strcmp(color, "skull") == 0)  { name = "Skull Key";      desc = "Skull Key - Opens skull-marked doors"; }
		else { Printf("Unknown keycard: %s. Use red|blue|yellow|skull.\n", color); Printf("\n"); return; }
		ogengine_queue_add_item(name, desc, ODOOM_GameSource(), "KeyItem", nullptr, 1, 1);
		ogengine_result_t r = ogengine_flush_add_item_jobs();
		if (r == OGENGINE_SUCCESS) Printf("Added %s to STAR inventory.\n", name);
		else Printf("Failed: %s\n", ogengine_get_last_error());
		Printf("\n");
		return;
	}
	if (strcmp(sub, "version") == 0) {
		Printf("\n");
		Printf(TEXTCOLOR_GREEN "STAR API integration 1.0 (ODOOM)\n");
		Printf("  Initialized: %s\n", StarInitialized() ? "yes" : "no");
		Printf("  Auth source: %s\n", StarAuthSourceLabel());
		if (!StarInitialized()) Printf("  Last error: %s\n", ogengine_get_last_error());
		Printf("\n");
		return;
	}
	if (strcmp(sub, "status") == 0) {
		Printf("\n");
		Printf("STAR API initialized: %s\n", StarInitialized() ? "yes" : "no");
		Printf("STAR API client ready: %s\n", g_star_client_ready ? "yes" : "no");
		Printf("STAR debug logging: %s\n", g_star_debug_logging ? "on" : "off");
		Printf("STAR auth source: %s\n", StarAuthSourceLabel());
		Printf("Last error: %s\n", ogengine_get_last_error());
		Printf("\n");
		return;
	}
	if (strcmp(sub, "debug") == 0) {
		Printf("\n");
		if (argv.argc() < 3 || strcmp(argv[2], "status") == 0) {
			Printf("STAR debug logging is %s\n", g_star_debug_logging ? "on" : "off");
			Printf("Usage: star debug on|off|status\n");
			Printf("\n");
			return;
		}
		if (strcmp(argv[2], "on") == 0) {
			g_star_debug_logging = true;
			ogengine_set_debug(1);
			ODOOM_SaveStarConfigToFiles();
			StarLogInfo("Debug logging enabled.");
			Printf("\n");
			return;
		}
		if (strcmp(argv[2], "off") == 0) {
			g_star_debug_logging = false;
			ogengine_set_debug(0);
			ODOOM_SaveStarConfigToFiles();
			Printf("STAR API: Debug logging disabled.\n");
			Printf("\n");
			return;
		}
		Printf("Unknown debug option: %s. Use on|off|status.\n", argv[2]);
		Printf("\n");
		return;
	}
	if (strcmp(sub, "face") == 0) {
		Printf("\n");
		if (argv.argc() < 3 || strcmp(argv[2], "status") == 0) {
			Printf("Beam-in face switch is %s\n", oasis_star_beam_face ? "on" : "off");
			Printf("Usage: star face on|off|status\n");
			Printf("\n");
			return;
		}
		if (strcmp(argv[2], "on") == 0) {
			oasis_star_beam_face = true;
			g_star_face_suppressed_for_session = false;
			g_star_show_anorak_face = (g_star_initialized && StarShouldUseAnorakFace());
			oasis_star_anorak_face = g_star_show_anorak_face;
			ODOOM_SaveStarConfigToFiles();
			Printf("Beam-in face switch enabled.\n");
			Printf("\n");
			return;
		}
		if (strcmp(argv[2], "off") == 0) {
			oasis_star_beam_face = false;
			g_star_show_anorak_face = false;
			oasis_star_anorak_face = false;
			ODOOM_SaveStarConfigToFiles();
			Printf("Beam-in face switch disabled.\n");
			Printf("\n");
			return;
		}
		Printf("Unknown face option: %s. Use on|off|status.\n", argv[2]);
		Printf("\n");
		return;
	}
	if (strcmp(sub, "cup") == 0 || strcmp(sub, "phone") == 0) {
        const char* option = !strcmp(sub, "phone") && argv.argc() == 2 ? "phone" : argv.argc() > 2 ? argv[2] : "";
        if (!strcmp(sub, "phone") && strcmp(option, "phone") && strcmp(option, "off")) return;
        int action = !*option ? 1 : !strcmp(option, "join") ? 2 : !strcmp(option, "off") ? 3 : !strcmp(option, "league") ? 4 :
            !strcmp(option, "weekly") ? 17 :
            !strcmp(option, "monthly") ? 18 :
            !strcmp(option, "quarterly") ? 19 :
            !strcmp(option, "annual") ? 20 :
            !strcmp(option, "ongoing") ? 21 :
            !strcmp(option, "leaders") ? 22 :
            !strcmp(option, "previous") ? 23 :
            (!strcmp(option, "phone") || !strcmp(option, "radio")) ? 16 : !strcmp(option, "sprint") ? 5 : !strcmp(option, "monsters") ? 6 : !strcmp(option, "pvp") ? 7 : 0;
        const char* clan = !strcmp(option, "clan") && argv.argc() == 4 ? argv[3] : NULL;
        if (clan && *clan) action = 10;
        if (action >= 5 && action <= 9 && argv.argc() == 4 && !strcmp(argv[3], "clan"))
            action += 6;  /* Read the clan board without changing enrolment. */
        if (!action || ((action < 10 || action >= 22) && argv.argc() > 3)) {
            Printf("Use star cup [join|clan <name>|league|sprint|monsters|pvp|phone|weekly|monthly|quarterly|annual|ongoing|leaders|previous|off] (append clan to a score view). Quote names with spaces.\n");
            return;
        }
        if (action != 3 && !StarInitialized()) {
            Printf("Beam in before checking the Rescue Cup.\n");
            return;
        }
#ifdef ODOOM_LEGACY_CUP_CLIENT
        Printf("Update OGEngineClient to open competitions and story signals.\n");
#else
        char cup[96] = {0};
        int n = action == 10 ? ogengine_rescue_cup_clan(clan, strlen(clan), cup, sizeof(cup))
                            : ogengine_rescue_cup_hud(action, cup, sizeof(cup));
        Printf("%s\n", action == 3 ? "Cup hidden" : n > 0 ? cup : "Cup unavailable");
        if (action == 1)
            Printf("Weekly Rescue Cup: join before saving the Shadow Titan in Our World.\n"
                "Celebrate for one point per UTC day. Resets Sunday. See HUD for rank.\n");
#endif
        return;
    }
    if (strcmp(sub, "inventory") == 0) {
		Printf("\n");
		if (!StarInitialized()) { Printf("STAR API not initialized. %s\n", ogengine_get_last_error()); Printf("\n"); return; }
		ogengine_sync_pump();
		if (ogengine_sync_inventory_in_progress()) {
			Printf("Syncing... (run 'star inventory' again in a moment)\n");
			Printf("\n");
			return;
		}
		ogengine_item_list_t* list = nullptr;
		if (ogengine_get_inventory(&list) == OGENGINE_SUCCESS && list) {
			size_t count = list->count;
			if (count == 0) { Printf("Inventory is empty.\n"); ogengine_free_item_list(list); Printf("\n"); return; }
			Printf("STAR inventory (%zu items):\n", count);
			for (size_t i = 0; i < count; i++) {
				int qty = (list->items[i].quantity > 0) ? list->items[i].quantity : 1;
				Printf("  %s - %s (type=%s, game=%s, qty=%d)\n", list->items[i].name, list->items[i].description, list->items[i].item_type, list->items[i].game_source, qty);
			}
			ogengine_free_item_list(list);
			Printf("\n");
			return;
		}
		Printf("No inventory loaded. Beam in first.\n");
		Printf("\n");
		return;
	}
	if (strcmp(sub, "lastpickup") == 0) {
		Printf("\n");
		if (!g_star_has_last_pickup) {
			Printf("No pickup has been synced to STAR yet in this session.\n");
			Printf("\n");
			return;
		}
		Printf("Last STAR-synced pickup:\n");
		Printf("  name: %s\n", g_star_last_pickup_name.c_str());
		Printf("  type: %s\n", g_star_last_pickup_type.c_str());
		Printf("  desc: %s\n", g_star_last_pickup_desc.c_str());
		Printf("\n");
		return;
	}
	if (strcmp(sub, "has") == 0) {
		if (argv.argc() < 3) { Printf("Usage: star has <item_name>\n"); return; }
		bool has = ogengine_has_item(argv[2]);
		Printf("Has '%s': %s\n", argv[2], has ? "yes" : "no");
		return;
	}
	if (strcmp(sub, "add") == 0) {
		if (!StarAllowPrivilegedCommands()) { Printf("Only dellams or anorak can use star add.\n"); return; }
		if (argv.argc() < 3) { Printf("Usage: star add <item_name> [description] [item_type]\n"); return; }
		const char* name = argv[2];
		const char* desc = argv.argc() > 3 ? argv[3] : "Added from console";
		const char* type = argv.argc() > 4 ? argv[4] : "Miscellaneous";
		ogengine_queue_add_item(name, desc, ODOOM_GameSource(), type, nullptr, 1, 1);
		Printf("Queued '%s' for sync.\n", name);
		return;
	}
	if (strcmp(sub, "use") == 0) {
		if (argv.argc() < 3) { Printf("Usage: star use <item_name> [context]\n"); return; }
		const char* ctx = argv.argc() > 3 ? argv[3] : "console";
		// ogengine_queue_use_item(argv[2], ctx);
		// int r = ogengine_flush_use_item_jobs();
		bool ok = ogengine_use_item(argv[2], ctx);
		Printf("Use '%s' (context %s): %s\n", argv[2], ctx, ok ? "ok" : "failed");
		if (!ok) Printf("  %s\n", ogengine_get_last_error());
		return;
	}
	if (strcmp(sub, "quest") == 0) {
		if (argv.argc() == 2) {
			/* "star quest" with no subcommand: open the quest popup */
			FBaseCVar* popupVar = FindCVar("odoom_quest_popup_open", nullptr);
			if (popupVar && popupVar->GetRealType() == CVAR_Int) {
				UCVarValue val; val.Int = 1;
				popupVar->SetGenericRep(val, CVAR_Int);
				Printf("Quest popup opened.\n");
			}
			return;
		}
		if (argv.argc() < 3) { Printf("Usage: star quest [start|objective|complete ...]  (no args = open popup)\n"); return; }
		const char* qsub = argv[2];
		if (strcmp(qsub, "start") == 0) {
			if (argv.argc() < 4) { Printf("Usage: star quest start <quest_id>\n"); return; }
			ogengine_result_t r = ogengine_start_quest(argv[3]);
			Printf(r == OGENGINE_SUCCESS ? "Quest started.\n" : "Failed: %s\n", ogengine_get_last_error());
			return;
		}
		if (strcmp(qsub, "objective") == 0) {
			if (argv.argc() < 5) { Printf("Usage: star quest objective <quest_id> <objective_id>\n"); return; }
			StarLogInfo("[Quests] ODOOM: completing objective quest=%s objective=%s (console)", argv[3], argv[4]);
			ogengine_result_t r = ogengine_complete_quest_objective(argv[3], argv[4], ODOOM_GameSource());
			if (r != OGENGINE_SUCCESS)
				StarLogInfo("[Quests] ODOOM: complete_quest_objective failed: %s", ogengine_get_last_error());
			else
				g_odoom_quest_tracker_needs_refresh = true;
			Printf(r == OGENGINE_SUCCESS ? "Objective completed.\n" : "Failed: %s\n", ogengine_get_last_error());
			return;
		}
		if (strcmp(qsub, "complete") == 0) {
			if (argv.argc() < 4) { Printf("Usage: star quest complete <quest_id>\n"); return; }
			ogengine_result_t r = ogengine_complete_quest(argv[3]);
			Printf(r == OGENGINE_SUCCESS ? "Quest completed.\n" : "Failed: %s\n", ogengine_get_last_error());
			return;
		}
		Printf("Unknown: star quest %s. Use start|objective|complete.\n", qsub);
		return;
	}
	if (strcmp(sub, "bossnft") == 0) {
		if (!StarAllowPrivilegedCommands()) { Printf("Only dellams or anorak can use star bossnft.\n"); return; }
		if (argv.argc() < 3) { Printf("Usage: star bossnft <boss_name> [description]\n"); return; }
		const char* name = argv[2];
		const char* desc = argv.argc() > 3 ? argv[3] : "Boss from UZDoom";
		char nft_id[64] = {};
		const char* prov = (const char*)odoom_star_nft_provider;
		ogengine_result_t r = ogengine_create_monster_nft(name, desc, ODOOM_GameSource(), "{}", prov && prov[0] ? prov : nullptr, nft_id);
		if (r == OGENGINE_SUCCESS) Printf("Boss NFT created. ID: %s\n", nft_id[0] ? nft_id : "(none)");
		else Printf("Failed: %s\n", ogengine_get_last_error());
		return;
	}
	if (strcmp(sub, "deploynft") == 0) {
		if (argv.argc() < 4) { Printf("Usage: star deploynft <nft_id> <target_game> [location]\n"); return; }
		const char* loc = argv.argc() > 4 ? argv[4] : "";
		ogengine_result_t r = ogengine_deploy_boss_nft(argv[2], argv[3], loc);
		Printf(r == OGENGINE_SUCCESS ? "NFT deploy requested.\n" : "Failed: %s\n", ogengine_get_last_error());
		return;
	}
	if (strcmp(sub, "beamin") == 0) {
		Printf("\n");
		g_star_user_beamed_out = false;  /* User explicitly beaming in; allow auth. */
		bool hasRuntimeCredentials = false;
		bool usingJwt = false;
		bool noFaceThisLogin = false;
		if (argv.argc() == 2) {
#ifdef _WIN32
			std::string promptUser;
			std::string promptPass;
			if (PromptForStarCredentials(promptUser, promptPass)) {
				// Explicitly prefer secure popup credentials for this beam-in attempt.
				g_star_override_jwt.clear();
				g_star_override_api_key.clear();
				g_star_override_username = promptUser;
				g_star_override_password = promptPass;
				hasRuntimeCredentials = true;
				StarLogInfo("Using credentials from secure beam-in dialog.");
			} else {
				Printf("Beam-in cancelled.\n");
				Printf("\n");
				return;
			}
#else
			Printf("Provide credentials to beam in:\n");
			Printf("  star beamin <username> <password> [-noface]\n");
			Printf("  star beamin jwt <token> [avatar_id] [-noface]\n");
			Printf("\n");
			return;
#endif
		}
		// Optional runtime overrides:
		// - star beamin <username> <password>
		// - star beamin jwt <token> [avatar_id]
		if (argv.argc() >= 4 && strcmp(argv[2], "jwt") != 0) {
			g_star_override_username = argv[2];
			g_star_override_password = argv[3];
			hasRuntimeCredentials = true;
			StarLogInfo("Using runtime credentials from console command.");
		} else if (argv.argc() >= 4 && strcmp(argv[2], "jwt") == 0) {
			g_star_override_jwt = argv[3];
			if (argv.argc() >= 5 && argv[4][0] != '-') g_star_override_avatar_id = argv[4];
			usingJwt = true;
			StarLogInfo("Using runtime JWT token from console command.");
		}
		for (int i = 2; i < argv.argc(); i++) {
			if (ArgEquals(argv[i], "-noface") || ArgEquals(argv[i], "noface")) {
				noFaceThisLogin = true;
				break;
			}
		}
		const bool applyFaceThisLogin = oasis_star_beam_face && !noFaceThisLogin;
		g_star_face_suppressed_for_session = noFaceThisLogin;

		// Temporary local mock path (no STAR API call):
		// username=anorak password=test! enables custom HUD face.
		if (IsMockAnorakCredentials(g_star_override_username, g_star_override_password)) {
			g_star_initialized = true;
			ODOOM_ResetCrossGameBeamTransferState();
			g_star_frames_since_beamin = 0;
			g_star_logged_runtime_auth_failure = false;
			g_star_logged_missing_auth_config = false;
			g_star_effective_username = "anorak";
			odoom_star_username = "anorak";
			StarApplyBeamFacePreference();
			if (!applyFaceThisLogin) {
				g_star_show_anorak_face = false;
				oasis_star_anorak_face = false;
			}
			Printf("Beam-in successful (mock). Welcome, anorak.\n");
			Printf("\n");
			return;
		}

		if (StarInitialized() && !hasRuntimeCredentials && !usingJwt) {
			Printf("You are already beamed in. Use 'star beamout' first if you want to switch account.\n");
			Printf("\n");
			return;
		}

		g_star_show_anorak_face = false;
		oasis_star_anorak_face = false;
		if (hasRuntimeCredentials || usingJwt) {
			// Force a fresh authentication attempt for account switching.
			owKills = 0;
			g_star_initialized = false;
			sharedDoor = {};
		}
		StarLogInfo("Beaming in...");
		if (StarTryInitializeAndAuthenticate(true)) {
			if (!applyFaceThisLogin) {
				g_star_show_anorak_face = false;
				oasis_star_anorak_face = false;
			}
			Printf("Beam-in successful. Cross-game features enabled.\n");
			Printf("\n");
			return;
		}
		if (g_star_async_auth_pending) {
			Printf("Authenticating... Please wait.\n");
			Printf("\n");
			return;
		}
		g_star_face_suppressed_for_session = false;
		{
			const char* err = ogengine_get_last_error();
			static std::string s_last_beamin_cmd_error;
			std::string current(err ? err : "");
			if (current != s_last_beamin_cmd_error) {
				s_last_beamin_cmd_error = current;
				Printf("Beam-in failed: %s\n", err ? err : "(unknown)");
			}
		}
		Printf("\n");
		return;
	}
	if (strcmp(sub, "beamout") == 0) {
		Printf("\n");
		if (!StarInitialized() && !g_star_client_ready) {
			Printf("You are not beamed in.\n");
			Printf("\n");
			return;
		}
		if (g_star_client_ready) {
			ogengine_cleanup();
		}
		g_star_client_ready = false;
		owKills = 0;
		g_star_initialized = false;
		sharedDoor = {};
		g_star_user_beamed_out = true;  /* Stay logged out until user runs "star beamin" again. */
		g_star_refresh_xp_called_this_session = false;  /* Next beam-in will call refresh once. */
		g_star_init_failed_this_session = false;
		g_star_async_auth_pending = false;
		g_star_face_suppressed_for_session = false;
		g_star_effective_username.clear();
		g_star_effective_password.clear();
		g_star_show_anorak_face = false;
		oasis_star_anorak_face = false;
		odoom_star_username = "";
		ODOOM_ResetCrossGameBeamTransferState();
		Printf("Beam-out successful. Use 'star beamin' to beam in again.\n");
		Printf("\n");
		return;
	}
	if (strcmp(sub, "config") == 0) {
		const char* save_arg = (argv.argc() >= 3) ? argv[2] : nullptr;
		if (save_arg && strcmp(save_arg, "save") == 0) {
			ODOOM_SaveStarConfigToFiles();
			Printf("Config saved to oasisstar.json (if path found). Also saved on exit.\n");
			return;
		}
		const char* star_url = (const char*)odoom_ogengine_url;
		const char* oasis_url = (const char*)odoom_oasis_api_url;
		Printf("\n");
		Printf("ODOOM STAR Configuration:\n");
		Printf("  STAR API URL: %s\n", star_url && star_url[0] ? star_url : "(default: https://star-api.oasisplatform.world/api)");
		Printf("  OASIS API URL: %s\n", oasis_url && oasis_url[0] ? oasis_url : "(default: https://api.oasisplatform.world)");
		Printf("  Beam face: %s\n", oasis_star_beam_face ? "on" : "off");
		Printf("  Stack (1) / Unlock (0) - ammo always stacks:\n");
		Printf("    stack_armor:    %s\n", odoom_star_stack_armor ? "1 (stack)" : "0 (unlock)");
		Printf("    stack_weapons:  %s\n", odoom_star_stack_weapons ? "1 (stack)" : "0 (unlock)");
		Printf("    stack_powerups: %s\n", odoom_star_stack_powerups ? "1 (stack)" : "0 (unlock)");
		Printf("    stack_keys:     %s\n", odoom_star_stack_keys ? "1 (stack)" : "0 (unlock)");
		Printf("  Mint NFT when collecting (1=on, 0=off):\n");
		Printf("    mint_weapons:   %s\n", odoom_star_mint_weapons ? "1" : "0");
		Printf("    mint_armor:    %s\n", odoom_star_mint_armor ? "1" : "0");
		Printf("    mint_powerups: %s\n", odoom_star_mint_powerups ? "1" : "0");
		Printf("    mint_keys:     %s\n", odoom_star_mint_keys ? "1" : "0");
		Printf("  Mint NFT when killing monster (1=on, 0=off). Set: star mint monster <name> <0|1>\n");
		for (int i = 0; ODOOM_MONSTERS[i].engineName; i++) {
			const char* ckey = ODOOM_MONSTERS[i].configKey;
			const char* disp = ODOOM_MONSTERS[i].displayName;
			auto it = g_odoom_mint_monster_flags.find(ckey);
			int v = (it != g_odoom_mint_monster_flags.end()) ? it->second : 1;
			Printf("    %s  mint_monster_%s: %s\n", disp, ckey, v ? "1" : "0");
		}
		Printf("  NFT mint provider: %s\n", (const char*)odoom_star_nft_provider && ((const char*)odoom_star_nft_provider)[0] ? (const char*)odoom_star_nft_provider : "SolanaOASIS");
		Printf("  Send to address after minting: %s\n", (const char*)odoom_star_send_to_address_after_minting && ((const char*)odoom_star_send_to_address_after_minting)[0] ? (const char*)odoom_star_send_to_address_after_minting : "(none)");
		Printf("  max_health: %d  (health pickups only go to STAR inventory when below this; at max they are not stashed)\n", (int)odoom_star_max_health);
		Printf("  max_armor:  %d  (armor pickups only go to STAR inventory when below this; at max they are not stashed)\n", (int)odoom_star_max_armor);
		Printf("  always_allow_pickup_if_max: %s  (1=at max still pick up into STAR; 0=original Doom, leave on floor)\n", odoom_star_always_allow_pickup_if_max ? "1" : "0");
		Printf("  always_add_items_to_inventory: %s  (1=always add to STAR even when engine uses it; 0=only when at max)\n", odoom_star_always_add_items_to_inventory ? "1" : "0");
		Printf("  use_health_on_pickup: %s  (0=below max -> inventory only; 1=standard)\n", odoom_star_use_health_on_pickup ? "1" : "0");
		Printf("  use_armor_on_pickup: %s  (0=below max -> inventory only; 1=standard)\n", odoom_star_use_armor_on_pickup ? "1" : "0");
		Printf("  use_powerup_on_pickup: %s  (0=below max -> inventory only; 1=standard)\n", odoom_star_use_powerup_on_pickup ? "1" : "0");
		Printf("  quest_progress_refresh: %s  (client=merge into local cache after /progress OK; server=full quest GET each time)\n",
			g_odoom_quest_progress_cache_refresh ? "server" : "client");
		Printf("\n");
		Printf("To set: star seturl <url>   star setoasisurl <url>\n");
		Printf("        star pickup ifmax <0|1>   star pickup all <0|1>\n");
		Printf("        star stack <armor|weapons|powerups|keys> <0|1>\n");
		Printf("        star mint <armor|weapons|powerups|keys> <0|1>\n");
		Printf("        star mint monster <name> <0|1>  (e.g. star mint monster odoom_cacodemon 0 or (ODOOM) Cacodemon)\n");
		Printf("        star nftprovider <name>  (e.g. SolanaOASIS)\n");
		Printf("        star max_health <number>   star max_armor <number>  (e.g. star max_health 100)\n");
		Printf("To save now: star config save (also saved on exit)\n");
		Printf("\n");
		return;
	}
	if (strcmp(sub, "mint") == 0) {
		/* star mint monster <name> <0|1> - name = config key (odoom_cacodemon), display ((ODOOM) Cacodemon), or engine name; case-insensitive */
		if (argv.argc() >= 5 && strcmp(argv[2], "monster") == 0) {
			const char* name_arg = argv[3];
			const char* val = argv[4];
			int on = (val[0] == '1' && val[1] == '\0') ? 1 : 0;
			const ODOOM_MonsterEntry* chosen = nullptr;
			size_t na = strlen(name_arg);
			for (int i = 0; ODOOM_MONSTERS[i].engineName; i++) {
				const ODOOM_MonsterEntry* ent = &ODOOM_MONSTERS[i];
				/* match config key (e.g. odoom_cacodemon) */
				if (strlen(ent->configKey) == na) {
					int match = 1;
					for (size_t j = 0; j < na; j++)
						if (tolower((unsigned char)name_arg[j]) != (unsigned char)ent->configKey[j]) { match = 0; break; }
					if (match) { chosen = ent; break; }
				}
				/* match display name (ODOOM) Cacodemon - compare case-insensitive */
				if (strlen(ent->displayName) == na) {
					int match = 1;
					for (size_t j = 0; j < na; j++)
						if (tolower((unsigned char)name_arg[j]) != tolower((unsigned char)ent->displayName[j])) { match = 0; break; }
					if (match) { chosen = ent; break; }
				}
				/* match engine name */
				if (strlen(ent->engineName) == na) {
					int match = 1;
					for (size_t j = 0; j < na; j++)
						if (tolower((unsigned char)name_arg[j]) != tolower((unsigned char)ent->engineName[j])) { match = 0; break; }
					if (match) { chosen = ent; break; }
				}
			}
			if (!chosen) {
				Printf("Unknown monster: %s. Use star config to see list (e.g. odoom_cacodemon, (ODOOM) Cacodemon, oquake_ogre).\n", name_arg);
				return;
			}
			g_odoom_mint_monster_flags[chosen->configKey] = on;
			ODOOM_SaveStarConfigToFiles();
			Printf("Mint NFT for %s (mint_monster_%s) set to %s. Config saved.\n", chosen->displayName, chosen->configKey, on ? "on" : "off");
			return;
		}
		if (argv.argc() < 4) {
			Printf("Usage: star mint <armor|weapons|powerups|keys> <0|1>\n");
			Printf("       star mint monster <MonsterName> <0|1>\n");
			Printf("  1 = mint NFT when collecting/killing that category, 0 = off.\n");
			return;
		}
		const char* cat = argv[2];
		const char* val = argv[3];
		int on = (val[0] == '1' && val[1] == '\0') ? 1 : 0;
		if (strcmp(cat, "armor") == 0) { odoom_star_mint_armor = on; }
		else if (strcmp(cat, "weapons") == 0) { odoom_star_mint_weapons = on; }
		else if (strcmp(cat, "powerups") == 0) { odoom_star_mint_powerups = on; }
		else if (strcmp(cat, "keys") == 0) { odoom_star_mint_keys = on; }
		else {
			Printf("Unknown category: %s. Use armor|weapons|powerups|keys or star mint monster <name> <0|1>.\n", cat);
			return;
		}
		ODOOM_SaveStarConfigToFiles();
		Printf("Mint NFT for %s set to %s. Config saved.\n", cat, on ? "on" : "off");
		return;
	}
	if (strcmp(sub, "nftprovider") == 0) {
		if (argv.argc() < 3) {
			Printf("Usage: star nftprovider <provider_name>\n");
			Printf("  Default: SolanaOASIS. Used when minting NFTs for collected items.\n");
			return;
		}
		odoom_star_nft_provider = argv[2];
		ODOOM_SaveStarConfigToFiles();
		Printf("NFT mint provider set to: %s. Config saved.\n", argv[2]);
		return;
	}
	if (strcmp(sub, "max_health") == 0) {
		if (argv.argc() < 3) {
			Printf("Usage: star max_health <number>\n");
			Printf("  Current: %d. Health pickups only go to STAR inventory when your health is below this; at max they are not stashed. Also in oasisstar.json.\n", (int)odoom_star_max_health);
			return;
		}
		int v = atoi(argv[2]);
		if (v <= 0) { Printf("max_health must be positive (e.g. 100, 200).\n"); return; }
		odoom_star_max_health = v;
		ODOOM_SaveStarConfigToFiles();
		Printf("max_health set to %d. Config saved.\n", v);
		return;
	}
	if (strcmp(sub, "max_armor") == 0) {
		if (argv.argc() < 3) {
			Printf("Usage: star max_armor <number>\n");
			Printf("  Current: %d. Armor pickups only go to STAR inventory when your armor is below this; at max they are not stashed. Also in oasisstar.json.\n", (int)odoom_star_max_armor);
			return;
		}
		int v = atoi(argv[2]);
		if (v <= 0) { Printf("max_armor must be positive (e.g. 100, 200).\n"); return; }
		odoom_star_max_armor = v;
		ODOOM_SaveStarConfigToFiles();
		Printf("max_armor set to %d. Config saved.\n", v);
		return;
	}
	if (strcmp(sub, "stack") == 0) {
		if (argv.argc() < 4) {
			Printf("Usage: star stack <armor|weapons|powerups|keys> <0|1>\n");
			Printf("  1 = stack (each pickup adds quantity), 0 = unlock (one per type). Ammo always stacks.\n");
			return;
		}
		const char* cat = argv[2];
		const char* val = argv[3];
		int on = (val[0] == '1' && val[1] == '\0') ? 1 : 0;
		if (strcmp(cat, "armor") == 0) { odoom_star_stack_armor = on; }
		else if (strcmp(cat, "weapons") == 0) { odoom_star_stack_weapons = on; }
		else if (strcmp(cat, "powerups") == 0) { odoom_star_stack_powerups = on; }
		else if (strcmp(cat, "keys") == 0) { odoom_star_stack_keys = on; }
		else {
			Printf("Unknown category: %s. Use armor|weapons|powerups|keys (sigils are OQuake-only).\n", cat);
			return;
		}
		ODOOM_SaveStarConfigToFiles();
		Printf("%s set to %s (%s). Config saved.\n", cat, on ? "1" : "0", on ? "stack" : "unlock");
		return;
	}
	if (strcmp(sub, "seturl") == 0) {
		if (argv.argc() < 3) { Printf("Usage: star seturl <ogengine_url>\n"); return; }
		odoom_ogengine_url = argv[2];
		ODOOM_SaveStarConfigToFiles();
		Printf("STAR API URL set to: %s. Config saved.\n", argv[2]);
		return;
	}
	if (strcmp(sub, "setoasisurl") == 0) {
		if (argv.argc() < 3) { Printf("Usage: star setoasisurl <oasis_api_url>\n"); return; }
			odoom_oasis_api_url = argv[2];
			if (g_star_client_ready)
				ogengine_set_oasis_base_url(argv[2]);
			ODOOM_SaveStarConfigToFiles();
			Printf("OASIS API URL set to: %s. Config saved.\n", argv[2]);
		return;
	}
	if (strcmp(sub, "reloadconfig") == 0) {
		if (!g_odoom_json_config_path.empty() && ODOOM_LoadJsonConfig(g_odoom_json_config_path.c_str())) {
			Printf("Reloaded config from: %s\n", g_odoom_json_config_path.c_str());
			return;
		}
		std::string path;
		if (ODOOM_FindConfigFile("oasisstar.json", path) && ODOOM_LoadJsonConfig(path.c_str())) {
			g_odoom_json_config_path = path;
			Printf("Reloaded config from: %s\n", path.c_str());
			return;
		}
		Printf("Could not find or load oasisstar.json.\n");
		return;
	}
	if (strcmp(sub, "send_avatar") == 0) {
		if (argv.argc() < 4) { Printf("Usage: star send_avatar <username> <item_class>\n"); return; }
		const char* username = argv[2];
		const char* itemClass = argv[3];
		Printf("Send to avatar: \"%s\" item \"%s\" (STAR send API not yet implemented).\n", username, itemClass);
		return;
	}
	if (strcmp(sub, "send_clan") == 0) {
		if (argv.argc() < 4) { Printf("Usage: star send_clan <clan_name> <item_class>\n"); return; }
		const char* clanName = argv[2];
		const char* itemClass = argv[3];
		Printf("Send to clan: \"%s\" item \"%s\" (STAR send API not yet implemented).\n", clanName, itemClass);
		return;
	}
	Printf("Unknown STAR subcommand: %s. Type 'star' for list.\n", sub);
}

CCMD(stam)
{
	// Convenience alias for common typo.
	if (argv.argc() < 2) {
		Printf("Usage: stam beamin|beamout\n");
		return;
	}
	if (strcmp(argv[1], "beamin") == 0) {
		C_DoCommand("star beamin");
		return;
	}
	if (strcmp(argv[1], "beamout") == 0) {
		C_DoCommand("star beamout");
		return;
	}
	Printf("Unknown STAM subcommand: %s. Use beamin|beamout.\n", argv[1]);
}

/*=============================================================================
 * OASIS Portal / Teleport — incoming warp from another OGame
 *===========================================================================*/

void UZDoom_STAR_CheckIncomingTeleport(void)
{
	char map[256];
	float x = 0, y = 0, z = 64;
	if (!ogengine_poll_teleport_request(map, sizeof(map), &x, &y, &z))
		return;
	oglib_log(OGLIB_LOG_INFO, "OASIS Teleport arrive: map=%s pos=%.0f/%.0f/%.0f", map, x, y, z);
	{
		AActor *mo = players[consoleplayer].mo;
		if (mo)
			P_TeleportMove(mo, DVector3(x, y, z), false);
	}
	ogengine_confirm_teleport_arrival();
}
