# Ready Player Me retirement: evidence and where it is used

Prepared by Atlas (Claude), 7 December 2026. To be carried out after Core 29 lands (Tech Lead), the same way as Zapper and
Galadriel: [Obsolete] ProviderType member in Core, provider and its test projects removed from OASIS.

## Evidence

No official shutdown notice from Ready Player Me or Netflix was found.

- News report only: TechCrunch, 19 December 2025, says services wind down on 31 January 2026 after the Netflix acquisition
  (https://techcrunch.com/2025/12/19/netflix-acquires-gaming-avatar-maker-ready-player-me/).
- Observed 7 December 2026: readyplayer.me, docs., forum., api. and models.readyplayer.me do not resolve. This supports the
  report but is not proof on its own.
- https://github.com/readyplayerme carries no notice.

## Where it is used

- OASIS: the provider, its three test projects, both solutions, ONODE WebAPI Startup.cs (provider list shown to readers),
  Docs/Provider-Summary.md, Docs/MASTER_ROADMAP.md, Docs/OASIS-Package-Downloads.md, Scripts/Providers/update_provider_matrix.py,
  oasisweb4.com/src/pages/Providers.tsx. The published NuGet package stays on NuGet.
- Web4Site/providers.html and OASISOmniverseSite/providers.html list it.
- Our World: Packages/manifest.json depends on com.readyplayerme.core 5.0.0 and Assets/Samples holds its samples. No game code
  outside the samples references it. The samples call the dead service.
- No use found in OPORTAL-JS, the WEB4 to WEB6 SDKs checked, the docs and learn sites, OurWorldSite, STARWebsite or STARNETSite.

## People with saved model links

Only this provider writes `model_url` (https://models.readyplayer.me/<id>.glb) into avatar and holon metadata, and no other
OASIS code reads it. Anyone who saved such a link and renders it in their own app gets a DNS failure from the link.
OASIS should keep the stored value untouched, and anything that selects ReadyPlayerMeOASIS should get the retired-provider
error. No default model is substituted and nothing is deleted.

## To correct in the retirement change

Startup.cs, Providers.tsx, Provider-Summary.md, MASTER_ROADMAP.md, both providers.html pages, the provider matrix, and the
Our World package dependency and samples (Our World change to be agreed, as it removes assets).
