const assert = require('node:assert/strict');
const fs = require('node:fs/promises');
const path = require('node:path');

const ownRuntime = path.join(process.env.RUNNER_TEMP, 'oportal-hosted-components');
const { chromium } = require(path.join(ownRuntime, 'runtime', 'node_modules', 'playwright-core'));
const portal = 'https://dev.oportal.oasisomniverse.one';
const componentBatches = [
  [
    ["Avatar Connect","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/avatar-connect.js"],
    ["Forgot Password","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/forgot-password.js"],
    ["Login","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/login.js"],
    ["Reset Password","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/reset-password.js"],
    ["Search Avatar","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/search-avatar.js"],
    ["Search Avatars","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/search-avatars.js"],
    ["Signup","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/signup.js"],
    ["Verify Email","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/verify-email.js"],
    ["Avatar Wallet","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/avatar-wallet.js"],
    ["Edit Avatar","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/edit-avatar.js"],
    ["Search Profiles","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/search-profiles.js"],
    ["View Achievements","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/view-achievements.js"],
    ["View Avatar","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/view-avatar.js"],
    ["View Avatar Karma","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/view-avatar-karma.js"],
    ["View Leagues","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/view-leagues.js"],
    ["View Organizations","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/view-organizations.js"],
    ["View Tournaments","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/view-tournaments.js"]
  ],
  [
    ["Activity Pub","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/activity-pub.js"],
    ["Add Data","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/add-data.js"],
    ["EOSIO","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/eosio.js"],
    ["Ethereum","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/ethereum.js"],
    ["Holochain","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/holochain.js"],
    ["IPFS","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/ipfs.js"],
    ["Load Data","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/load-data.js"],
    ["Manage Data","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/manage-data.js"],
    ["MongoDB","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/mongo-db.js"],
    ["Neo4j","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/neo4j.js"],
    ["Off Chain Management","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/off-chain-management.js"],
    ["Search Data","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/search-data.js"],
    ["Solana","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/solana.js"],
    ["Solid","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/solid.js"],
    ["SQLite","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/sql-lite.js"],
    ["ThreeFold","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/three-fold.js"],
    ["Eggs","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/eggs.js"],
    ["Manage Eggs","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/manage-eggs.js"],
    ["Search Eggs","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/search-eggs.js"],
    ["View Eggs","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/view-eggs.js"]
  ],
  [
    ["Game","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/game.js"],
    ["Karma Panel","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/karma-panel.js"],
    ["Karma Toast","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/karma-toast.js"],
    ["Search Karma","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/search-karma.js"],
    ["View Karma","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/view-karma.js"],
    ["Vote Karma","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/vote-karma.js"],
    ["Add 2D Object to Map","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/add-2d-object-map.js"],
    ["Add 3D Object to Map","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/add-3d-object-map.js"],
    ["Add Quest to Map","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/add-quest-to-map.js"],
    ["Download Map","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/download-our-world-map.js"],
    ["Manage Map","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/manage-map.js"],
    ["Map","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/map.js"],
    ["Plot Route on Map","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/plot-route-on-map.js"],
    ["Search Map","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/search-map.js"],
    ["View Global 3D Map","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/view-global-3d-map.js"],
    ["View Holons On Map","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/view-halons-on-map.js"],
    ["View OApp on Map","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/view-oapp-on-map.js"],
    ["View Quest on Map","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/view-quest-on-map.js"],
    ["Menu Message","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/menu-message.js"],
    ["Message","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/message.js"]
  ],
  [
    ["Messaging","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/messaging.js"],
    ["Manage Mission","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/manage-mission.js"],
    ["Mission","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/mission.js"],
    ["Search Mission","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/search-mission.js"],
    ["View Mission","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/view-mission.js"],
    ["Contact Popup NFT","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/contact-popup-nft.js"],
    ["Manage NFT","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/manage-oasis-nft.js"],
    ["NFT","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/nft.js"],
    ["Purchase NFT","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/purchase-oasis-nft.js"],
    ["Purchase Virtual Land NFT","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/purchase-oasis-virtual-land-nft.js"],
    ["Search NFT","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/search-oasis-nft.js"],
    ["View NFT","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/view-oasis-nft.js"],
    ["Create OApp","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/create-oapp.js"],
    ["Deploy OApp","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/deploy-oapp.js"],
    ["Download OApp","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/download-our-world-oapp.js"],
    ["Edit OApp","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/edit-oapp.js"],
    ["Install OApp","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/install-oapp.js"],
    ["Launch OApp","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/launch-oapp.js"],
    ["Manage OApp","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/manage-oapp.js"],
    ["OApp","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/oapp.js"]
  ],
  [
    ["Search OApp","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/search-oapp.js"],
    ["Compare Provider Speeds","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/compare-provider-speeds.js"],
    ["Cross Chain Management","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/cross-chain-management.js"],
    ["Manage Auto Failover","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/manage-auto-fail-over.js"],
    ["Manage Auto Replication","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/manage-auto-replicaton.js"],
    ["Manage Load Balancing","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/manage-load-balancing.js"],
    ["Manage Providers","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/manage-providers.js"],
    ["Provider Dropdown","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/provider-dropdown.js"],
    ["Providers","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/providers.js"],
    ["Search Providers","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/search-providers.js"],
    ["Seeds Provider","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/seeds-provider.js"],
    ["View Provider Stats","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/view-provider-stats.js"],
    ["View Providers","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/view-providers.js"],
    ["Manage Quest","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/manage-quest.js"],
    ["Quest","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/quest.js"],
    ["Search Quest","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/search-quest.js"],
    ["View Quest","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/view-quest.js"],
    ["Accept Invite","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/accept-invite.js"],
    ["Donate Seeds","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/donate-seeds.js"],
    ["Manage Seeds","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/manage-seeds.js"]
  ],
  [
    ["Pay With Seeds","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/pay-with-seeds.js"],
    ["Reward Seeds","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/reward-seeds.js"],
    ["Search Seeds","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/search-seeds.js"],
    ["Seeds","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/seeds.js"],
    ["Send Invite","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/send-invite.js"],
    ["View Seeds","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/view-seeds.js"],
    ["Coming Soon","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/coming-soon.js"],
    ["Confirmation","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/confirmation.js"],
    ["Contact","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/contact.js"],
    ["HyperDrive","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/hyperdrive.js"],
    ["NavBar","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/navbar.js"],
    ["ONET","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/onet.js"],
    ["ONODE","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/onode.js"],
    ["Oasis Modal","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/oasis-modal.js"],
    ["Settings","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/settings.js"],
    ["Star Field","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/star-field.js"],
    ["Wallet","https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/wallet.js"]
  ],
  [
    ["Search Avatar","https://github.com/NextGenSoftwareUK/OASIS-Angular-UI-Component-Library/blob/main/src/components/avatar/search-avatar.component.ts",3,"Angular"],
    ["Search Profiles","https://github.com/NextGenSoftwareUK/OASIS-Angular-UI-Component-Library/blob/main/src/components/avatar/search-avatar.component.ts",3,"Angular"],
    ["Search Avatar","https://github.com/NextGenSoftwareUK/OASIS-Vue-UI-Component-Library/blob/main/src/components/Avatar/SearchAvatar.vue",4,"Vue"],
    ["Search Profiles","https://github.com/NextGenSoftwareUK/OASIS-Vue-UI-Component-Library/blob/main/src/components/Avatar/SearchAvatar.vue",4,"Vue"],
    ["Search Avatar","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/SearchAvatars.svelte",5,"Svelte"],
    ["Search Avatars","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/SearchAvatars.svelte",5,"Svelte"],
    ["Avatar Profile","https://github.com/NextGenSoftwareUK/OASIS-Angular-UI-Component-Library/blob/main/src/components/avatar-profile/avatar-profile.component.ts",3,"Angular"],
    ["View Achievements","https://github.com/NextGenSoftwareUK/OASIS-Angular-UI-Component-Library/blob/main/src/components/avatar-profile/avatar-profile.component.ts",3,"Angular"],
    ["View Leagues","https://github.com/NextGenSoftwareUK/OASIS-Angular-UI-Component-Library/blob/main/src/components/avatar-profile/avatar-profile.component.ts",3,"Angular"],
    ["View Tournaments","https://github.com/NextGenSoftwareUK/OASIS-Angular-UI-Component-Library/blob/main/src/components/avatar-profile/avatar-profile.component.ts",3,"Angular"],
    ["Avatar Profile","https://github.com/NextGenSoftwareUK/OASIS-Vue-UI-Component-Library/blob/main/src/components/AvatarProfile/AvatarProfile.vue",4,"Vue"],
    ["View Achievements","https://github.com/NextGenSoftwareUK/OASIS-Vue-UI-Component-Library/blob/main/src/components/AvatarProfile/AvatarProfile.vue",4,"Vue"],
    ["View Leagues","https://github.com/NextGenSoftwareUK/OASIS-Vue-UI-Component-Library/blob/main/src/components/AvatarProfile/AvatarProfile.vue",4,"Vue"],
    ["View Tournaments","https://github.com/NextGenSoftwareUK/OASIS-Vue-UI-Component-Library/blob/main/src/components/AvatarProfile/AvatarProfile.vue",4,"Vue"],
    ["Avatar Profile","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/AvatarProfile.svelte",5,"Svelte"],
    ["Avatar Wallet","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/AvatarProfile.svelte",5,"Svelte"],
    ["Edit Avatar","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/AvatarProfile.svelte",5,"Svelte"],
    ["Search Profiles","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/AvatarProfile.svelte",5,"Svelte"],
    ["View Achievements","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/AvatarProfile.svelte",5,"Svelte"],
    ["View Avatar","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/AvatarProfile.svelte",5,"Svelte"],
    ["View Leagues","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/AvatarProfile.svelte",5,"Svelte"]
  ],
  [
    ["View Tournaments","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/AvatarProfile.svelte",5,"Svelte"],
    ["View Avatar Karma","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/KarmaPanel.svelte",5,"Svelte"],
    ["Karma Panel","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/KarmaPanel.svelte",5,"Svelte"],
    ["Search Karma","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/KarmaPanel.svelte",5,"Svelte"],
    ["View Karma","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/KarmaPanel.svelte",5,"Svelte"],
    ["Vote Karma","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/KarmaPanel.svelte",5,"Svelte"],
    ["View Organizations","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Seeds.svelte",5,"Svelte"],
    ["Accept Invite","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Seeds.svelte",5,"Svelte"],
    ["Donate Seeds","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Seeds.svelte",5,"Svelte"],
    ["Manage Seeds","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Seeds.svelte",5,"Svelte"],
    ["Pay With Seeds","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Seeds.svelte",5,"Svelte"],
    ["Reward Seeds","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Seeds.svelte",5,"Svelte"],
    ["Search Seeds","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Seeds.svelte",5,"Svelte"],
    ["Seeds","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Seeds.svelte",5,"Svelte"],
    ["Send Invite","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Seeds.svelte",5,"Svelte"],
    ["View Seeds","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Seeds.svelte",5,"Svelte"],
    ["Activity Pub","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Providers.svelte",5,"Svelte"],
    ["Add Data","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Providers.svelte",5,"Svelte"],
    ["EOSIO","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Providers.svelte",5,"Svelte"],
    ["Ethereum","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Providers.svelte",5,"Svelte"],
    ["Holochain","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Providers.svelte",5,"Svelte"]
  ],
  [
    ["IPFS","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Providers.svelte",5,"Svelte"],
    ["Load Data","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Providers.svelte",5,"Svelte"],
    ["Manage Data","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Providers.svelte",5,"Svelte"],
    ["MongoDB","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Providers.svelte",5,"Svelte"],
    ["Neo4j","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Providers.svelte",5,"Svelte"],
    ["Off Chain Management","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Providers.svelte",5,"Svelte"],
    ["Search Data","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Providers.svelte",5,"Svelte"],
    ["Solana","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Providers.svelte",5,"Svelte"],
    ["Solid","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Providers.svelte",5,"Svelte"],
    ["SQLite","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Providers.svelte",5,"Svelte"],
    ["ThreeFold","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Providers.svelte",5,"Svelte"],
    ["Compare Provider Speeds","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Providers.svelte",5,"Svelte"],
    ["Cross Chain Management","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Providers.svelte",5,"Svelte"],
    ["Manage Auto Failover","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Providers.svelte",5,"Svelte"],
    ["Manage Auto Replication","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Providers.svelte",5,"Svelte"],
    ["Manage Load Balancing","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Providers.svelte",5,"Svelte"],
    ["Manage Providers","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Providers.svelte",5,"Svelte"],
    ["Providers","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Providers.svelte",5,"Svelte"],
    ["Search Providers","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Providers.svelte",5,"Svelte"],
    ["Seeds Provider","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Providers.svelte",5,"Svelte"],
    ["View Provider Stats","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Providers.svelte",5,"Svelte"]
  ],
  [
    ["View Providers","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Providers.svelte",5,"Svelte"],
    ["Eggs","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Eggs.svelte",5,"Svelte"],
    ["Manage Eggs","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Eggs.svelte",5,"Svelte"],
    ["Search Eggs","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Eggs.svelte",5,"Svelte"],
    ["View Eggs","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Eggs.svelte",5,"Svelte"],
    ["Add 2D Object to Map","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Map.svelte",5,"Svelte"],
    ["Add 3D Object to Map","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Map.svelte",5,"Svelte"],
    ["Add Quest to Map","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Map.svelte",5,"Svelte"],
    ["Download Map","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Map.svelte",5,"Svelte"],
    ["Manage Map","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Map.svelte",5,"Svelte"],
    ["Map","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Map.svelte",5,"Svelte"],
    ["Plot Route on Map","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Map.svelte",5,"Svelte"],
    ["Search Map","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Map.svelte",5,"Svelte"],
    ["View Global 3D Map","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Map.svelte",5,"Svelte"],
    ["View Holons On Map","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Map.svelte",5,"Svelte"],
    ["View OApp on Map","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Map.svelte",5,"Svelte"],
    ["View Quest on Map","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Map.svelte",5,"Svelte"],
    ["Message","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Messaging.svelte",5,"Svelte"],
    ["Message Contacts","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Messaging.svelte",5,"Svelte"],
    ["Messaging","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Messaging.svelte",5,"Svelte"],
    ["Message Contacts","https://github.com/NextGenSoftwareUK/OASIS-React-UI-Component-Library/blob/main/src/components/common/Messaging.jsx",2,"React"]
  ],
  [
    ["Messaging","https://github.com/NextGenSoftwareUK/OASIS-React-UI-Component-Library/blob/main/src/components/common/Messaging.jsx",2,"React"],
    ["Message Contacts","https://github.com/NextGenSoftwareUK/OASIS-Angular-UI-Component-Library/blob/main/src/components/messaging/messaging.component.ts",3,"Angular"],
    ["Messaging","https://github.com/NextGenSoftwareUK/OASIS-Angular-UI-Component-Library/blob/main/src/components/messaging/messaging.component.ts",3,"Angular"],
    ["Message Contacts","https://github.com/NextGenSoftwareUK/OASIS-Vue-UI-Component-Library/blob/main/src/components/Messaging/Messaging.vue",4,"Vue"],
    ["Messaging","https://github.com/NextGenSoftwareUK/OASIS-Vue-UI-Component-Library/blob/main/src/components/Messaging/Messaging.vue",4,"Vue"],
    ["Message Contacts","https://github.com/NextGenSoftwareUK/OASIS-NextJS-UI-Component-Library/blob/main/src/components/common/Messaging.tsx",6,"Next.js"],
    ["Messaging","https://github.com/NextGenSoftwareUK/OASIS-NextJS-UI-Component-Library/blob/main/src/components/common/Messaging.tsx",6,"Next.js"],
    ["Manage Mission","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Mission.svelte",5,"Svelte"],
    ["Mission","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Mission.svelte",5,"Svelte"],
    ["Search Mission","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Mission.svelte",5,"Svelte"],
    ["View Mission","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Mission.svelte",5,"Svelte"],
    ["Contact Popup NFT","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/NFT.svelte",5,"Svelte"],
    ["Manage NFT","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/NFT.svelte",5,"Svelte"],
    ["NFT","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/NFT.svelte",5,"Svelte"],
    ["Purchase NFT","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/NFT.svelte",5,"Svelte"],
    ["Purchase Virtual Land NFT","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/NFT.svelte",5,"Svelte"],
    ["Search NFT","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/NFT.svelte",5,"Svelte"],
    ["View NFT","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/NFT.svelte",5,"Svelte"],
    ["Create OApp","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/OApp.svelte",5,"Svelte"],
    ["Deploy OApp","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/OApp.svelte",5,"Svelte"],
    ["Download OApp","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/OApp.svelte",5,"Svelte"]
  ],
  [
    ["Edit OApp","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/OApp.svelte",5,"Svelte"],
    ["Install OApp","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/OApp.svelte",5,"Svelte"],
    ["Launch OApp","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/OApp.svelte",5,"Svelte"],
    ["Manage OApp","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/OApp.svelte",5,"Svelte"],
    ["OApp","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/OApp.svelte",5,"Svelte"],
    ["Search OApp","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/OApp.svelte",5,"Svelte"],
    ["Compare Provider Speeds","https://github.com/NextGenSoftwareUK/OASIS-React-UI-Component-Library/blob/main/src/components/popups/provider/components/CompareProviderSpeeds.jsx",2,"React"],
    ["View Provider Stats","https://github.com/NextGenSoftwareUK/OASIS-React-UI-Component-Library/blob/main/src/components/popups/provider/components/CompareProviderSpeeds.jsx",2,"React"],
    ["Compare Provider Speeds","https://github.com/NextGenSoftwareUK/OASIS-NextJS-UI-Component-Library/blob/main/src/components/popups/provider/components/CompareProviderSpeeds.tsx",6,"Next.js"],
    ["View Provider Stats","https://github.com/NextGenSoftwareUK/OASIS-NextJS-UI-Component-Library/blob/main/src/components/popups/provider/components/CompareProviderSpeeds.tsx",6,"Next.js"],
    ["Providers","https://github.com/NextGenSoftwareUK/OASIS-React-UI-Component-Library/blob/main/src/components/common/Providers.jsx",2,"React"],
    ["View Providers","https://github.com/NextGenSoftwareUK/OASIS-React-UI-Component-Library/blob/main/src/components/common/Providers.jsx",2,"React"],
    ["Providers","https://github.com/NextGenSoftwareUK/OASIS-Angular-UI-Component-Library/blob/main/src/components/providers/providers.component.ts",3,"Angular"],
    ["View Providers","https://github.com/NextGenSoftwareUK/OASIS-Angular-UI-Component-Library/blob/main/src/components/providers/providers.component.ts",3,"Angular"],
    ["Providers","https://github.com/NextGenSoftwareUK/OASIS-Vue-UI-Component-Library/blob/main/src/components/Providers/Providers.vue",4,"Vue"],
    ["View Providers","https://github.com/NextGenSoftwareUK/OASIS-Vue-UI-Component-Library/blob/main/src/components/Providers/Providers.vue",4,"Vue"],
    ["Providers","https://github.com/NextGenSoftwareUK/OASIS-NextJS-UI-Component-Library/blob/main/src/components/common/Providers.tsx",6,"Next.js"],
    ["View Providers","https://github.com/NextGenSoftwareUK/OASIS-NextJS-UI-Component-Library/blob/main/src/components/common/Providers.tsx",6,"Next.js"],
    ["Search Providers","https://github.com/NextGenSoftwareUK/OASIS-React-UI-Component-Library/blob/main/src/components/popups/provider/components/SearchProviders.jsx",2,"React"],
    ["Seeds Provider","https://github.com/NextGenSoftwareUK/OASIS-React-UI-Component-Library/blob/main/src/components/popups/provider/components/SearchProviders.jsx",2,"React"],
    ["Search Providers","https://github.com/NextGenSoftwareUK/OASIS-NextJS-UI-Component-Library/blob/main/src/components/popups/provider/components/SearchProviders.tsx",6,"Next.js"]
  ],
  [
    ["Seeds Provider","https://github.com/NextGenSoftwareUK/OASIS-NextJS-UI-Component-Library/blob/main/src/components/popups/provider/components/SearchProviders.tsx",6,"Next.js"],
    ["Manage Quest","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Quest.svelte",5,"Svelte"],
    ["Quest","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Quest.svelte",5,"Svelte"],
    ["Search Quest","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Quest.svelte",5,"Svelte"],
    ["View Quest","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/Quest.svelte",5,"Svelte"],
    ["NavBar","https://github.com/NextGenSoftwareUK/OASIS-React-UI-Component-Library/blob/main/src/components/common/NavBar.jsx",2,"React"],
    ["Side Nav","https://github.com/NextGenSoftwareUK/OASIS-React-UI-Component-Library/blob/main/src/components/common/NavBar.jsx",2,"React"],
    ["NavBar","https://github.com/NextGenSoftwareUK/OASIS-Angular-UI-Component-Library/blob/main/src/components/navbar/navbar.component.ts",3,"Angular"],
    ["Side Nav","https://github.com/NextGenSoftwareUK/OASIS-Angular-UI-Component-Library/blob/main/src/components/navbar/navbar.component.ts",3,"Angular"],
    ["NavBar","https://github.com/NextGenSoftwareUK/OASIS-Vue-UI-Component-Library/blob/main/src/components/NavBar/NavBar.vue",4,"Vue"],
    ["Side Nav","https://github.com/NextGenSoftwareUK/OASIS-Vue-UI-Component-Library/blob/main/src/components/NavBar/NavBar.vue",4,"Vue"],
    ["NavBar","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/NavBar.svelte",5,"Svelte"],
    ["Side Nav","https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library/blob/main/src/components/NavBar.svelte",5,"Svelte"],
    ["NavBar","https://github.com/NextGenSoftwareUK/OASIS-NextJS-UI-Component-Library/blob/main/src/components/common/NavBar.tsx",6,"Next.js"],
    ["Side Nav","https://github.com/NextGenSoftwareUK/OASIS-NextJS-UI-Component-Library/blob/main/src/components/common/NavBar.tsx",6,"Next.js"]
  ],
  [
    ["📄 OASIS API Docs","https://docs.oasisomniverse.one",null,"Quick Links",0],
    ["📄 OASIS API Docs","https://docs.oasisomniverse.one",null,"Training & Dev Guides",1],
    ["Environment Setup","https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/Devs/DEVELOPMENT_ENVIRONMENT_SETUP.md",null,"Quick Start",0],
    ["Environment Setup","https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/Devs/DEVELOPMENT_ENVIRONMENT_SETUP.md",null,"Dev Guides",1],
    ["Architecture Overview","https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/Devs/OASIS_ARCHITECTURE_OVERVIEW.md",null,"Quick Start",0],
    ["Architecture Overview","https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/Devs/OASIS_ARCHITECTURE_OVERVIEW.md",null,"Dev Guides",1],
    ["Provider Dev Guide","https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/Devs/OASIS_Provider_Development_Guide.md",null,"Dev Guides",0],
    ["Provider Dev Guide","https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/Devs/OASIS_Provider_Development_Guide.md",null,"OASIS Managers",1],
    ["DNA System Guide","https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/Devs/DNA_SYSTEM_GUIDE.md",null,"Dev Guides",0],
    ["DNA System Guide","https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/Devs/DNA_SYSTEM_GUIDE.md",null,"OASIS Managers",1]
  ],
  [
    ["Proto files → GitHub","https://github.com/NextGenSoftwareUK/OASIS/tree/master/ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/Protos",null,"Public GitHub resource"],
    ["Original GitHub Wiki","https://github.com/NextGenSoftwareUK/OASIS/wiki",null,"Public GitHub resource"],
    ["WEB4 API Endpoints Reference","https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/Devs/API%20Documentation/WEB4_OASIS_API_Complete_Endpoints_Reference.md",null,"Public GitHub resource"],
    ["IP & Repository Structure Report 🔐","https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/OASIS-IP-Repository-Report.md",null,"Public GitHub resource"],
    ["IP & Repository Structure Report (HTML)","https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/OASIS-IP-Repository-Report.html",null,"Public GitHub resource"],
    ["OGEngine Overview","https://github.com/NextGenSoftwareUK/OASIS/blob/master/OASIS%20Omniverse/Docs/OGEngine_Overview.md",null,"Public GitHub resource"],
    ["WEB4 API README","https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/Devs/API%20Documentation/WEB4%20OASIS%20API/README.md",null,"Public GitHub resource"]
  ],
  [
    ["X OASIS WEB 4","https://x.com/OASISWEB4"],
    ["X Our World","https://x.com/OurWorldTheGame"],
    ["X HoloNET","https://x.com/HoloNET_OASIS"]
  ],
  [
    ["Our World GeoNFT AR Demo","https://www.youtube-nocookie.com/embed/s4aCSoD84pw"],
    ["OGEngine Demo 1 - SSO Inventory","https://www.youtube-nocookie.com/embed/3O4ykhDzsiE"],
    ["OGEngine Demo 2 - Cross-Game Quests","https://www.youtube-nocookie.com/embed/ZH5u6OVPVYg?start=1"],
    ["STAR CLI Demo 1 - Intro & OAPPs","https://www.youtube-nocookie.com/embed/DlWXW2U9SfQ"],
    ["STAR CLI Demo 2 - OAPPs & NFTs","https://www.youtube-nocookie.com/embed/abqXaiVz2zs?start=1"]
  ],
  [
    ["STAR CLI Demo 3 - GeoNFTs","https://www.youtube-nocookie.com/embed/hf5cT4s04BA?start=1"],
    ["OPORTAL Preview","https://www.youtube-nocookie.com/embed/UOggBNRH9Dk?start=1"],
    ["AI NFT Generation On OASIS","https://www.youtube-nocookie.com/embed/Xr0HCKiSfAU?start=1"],
    ["AI Holonic Architecture - WEB 6","https://www.youtube-nocookie.com/embed/2d8deWOI7u8?start=1"],
    ["OASIS API Demo Session 1 - Full","https://www.youtube-nocookie.com/embed/PAZwFPGrvkc"]
  ],
  [
    ["Holochain Interview Part 1","https://www.youtube-nocookie.com/embed/UICajpltv1Y"],
    ["Holochain Interview Part 2","https://www.youtube-nocookie.com/embed/SsNsEDPglos"],
    ["AR World Explainer Preview","https://www.youtube-nocookie.com/embed/a7CePybCoA8"],
    ["Our World AR Geolocation Prototype 1/2","https://www.youtube-nocookie.com/embed/1n2Zf5XG9v0"],
    ["Founders Introduction to Our World","https://www.youtube-nocookie.com/embed/SB97mvzJiRg"]
  ],
  [["Flight Map","https://oasisomniverse.one#flightmap"]],
  [["ODAO","https://odao.oasisomniverse.one"]],
  [["Justice League Academy","https://www.thejusticeleagueaccademy.icu/"]],
  [["Guardians Of Infinite Reality NFT","https://www.panxpan.com/projects/guardians-of-infinite-reality"]],
  [["Metabricks NFT","https://metabricks.xyz/"]],
  [["OpenSea NFT Store","https://opensea.io/collection/theoasisandourworld"]],
  [["ODOOM v1.0.0 Alpha (GitHub)","https://github.com/NextGenSoftwareUK/ODOOM/releases/tag/ODOOM_v.1.0.0_ALPHA"]],
  [["OQuake v1.0.0 Alpha (GitHub)","https://github.com/NextGenSoftwareUK/OQUAKE/releases/tag/OQUAKE_v1.0.0_ALPHA"]],
  [["NextGenSoftwareUK","https://github.com/NextGenSoftwareUK"]],
  [["ODOOM Editor v1.0.0 Alpha (GitHub)","https://github.com/NextGenSoftwareUK/ODOOM-Editor/releases/tag/ODOOM_Editor_v1.0.0_ALPHA"]],
  [["OASIS MCP Server v3.1.2","https://github.com/NextGenSoftwareUK/OASIS/releases/tag/mcp-v3.1.2"]],
  [["OASIS GitHub","https://github.com/NextGenSoftwareUK/OASIS"]],
  [["ODOOM Editor","https://github.com/NextGenSoftwareUK/ODOOM-Editor/releases/tag/ODOOM_Editor_v1.0.0_ALPHA"]],
  [["REPORT AN ISSUE","https://github.com/NextGenSoftwareUK/OASIS/issues"]],
  [["DISCUSSIONS","https://github.com/NextGenSoftwareUK/OASIS/discussions"]],
  [],
  [['NEXTGEN WORLD','https://www.nextgenworld.co.uk']],
  [['OASIS WEB 4 SITE','https://www.oasisweb4.com/']],
  [['Telegram','https://t.me/oasisweb4chat']],
  [['Discord','https://discord.gg/q9gMKU6']],
  [['YOUTUBE (LEGACY)','https://www.youtube.com/channel/UC0_O4RwdY3lq1m3-K-njUxA']],
  [['YOUTUBE OASIS','https://www.youtube.com/@WEB4OASIS']],
  [['YOUTUBE OUR WORLD','https://www.youtube.com/@ourworld-the-game']],
  [['FACEBOOK','https://www.facebook.com/ourworldthegame']],
  [
    [
      "OPORTAL-React GitHub",
      "https://github.com/NextGenSoftwareUK/OPORTAL-React"
    ],
    [
      "OASIS JS UI Component Library GitHub",
      "https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library"
    ],
    [
      "OASIS React UI Component Library GitHub",
      "https://github.com/NextGenSoftwareUK/OASIS-React-UI-Component-Library"
    ],
    [
      "OASIS Angular UI Component Library GitHub",
      "https://github.com/NextGenSoftwareUK/OASIS-Angular-UI-Component-Library"
    ],
    [
      "OASIS Vue UI Component Library GitHub",
      "https://github.com/NextGenSoftwareUK/OASIS-Vue-UI-Component-Library"
    ]
  ],
  [
    [
      "OASIS Svelte UI Component Library GitHub",
      "https://github.com/NextGenSoftwareUK/OASIS-Svelte-UI-Component-Library"
    ],
    [
      "OASIS Next.js UI Component Library GitHub",
      "https://github.com/NextGenSoftwareUK/OASIS-NextJS-UI-Component-Library"
    ],
    [
      "Global Healing Network (Angular) GitHub",
      "https://github.com/NextGenSoftwareUK/Global-Healing-Network-Angular"
    ],
    [
      "Noah's Ark Animal Rescue Network (Vue) GitHub",
      "https://github.com/NextGenSoftwareUK/NoahsArkAnimalRescueNetwork-Vue"
    ],
    [
      "Justice League Academy (Svelte) GitHub",
      "https://github.com/NextGenSoftwareUK/Justice-League-Academy-Svelte"
    ]
  ],
  [
    [
      "Technology Summary & Use Cases",
      "https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/OASIS_TECHNOLOGY_SUMMARY_AND_USE_CASES.md"
    ],
    [
      "OASIS Whitepaper",
      "https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/THE_OASIS_COMPREHENSIVE_WHITEPAPER.md"
    ],
    [
      "OASIS MCP Server (WEB6) documentation",
      "https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/Devs/API%20Documentation/WEB6/WEB6_MCP_Tool_Reference.md"
    ],
    [
      "STAR CLI / ODK Runtime v4.2.0",
      "https://github.com/NextGenSoftwareUK/OASIS/releases/tag/STAR-ODK-Runtime-v4.2.0"
    ]
  ],
  [["NuGet (50 pkgs)","https://www.nuget.org/profiles/OASISOmniverse"]],
  [["All Packages (50+)","https://www.nuget.org/profiles/OASISOmniverse"]],
  [["OASIS WEB 4 (Legacy Site)","https://www.oasisweb4.com"]],
  [["Next.js","https://github.com/NextGenSoftwareUK/OASIS-NextJS-UI-Component-Library"]],
  [
    ["Investor Evaluation Guide","https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/INVESTOR_EVALUATION_GUIDE.md"],
    ["HyperDrive Whitepaper","https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/OASIS_HYPERDRIVE_WHITEPAPER.md"],
    ["Cosmic ORM Whitepaper","https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/OASIS_COSMIC_ORM_WHITEPAPER.md"],
    ["Docker Deployment","https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/Devs/DOCKER_DEPLOYMENT_GUIDE.md"]
  ],
  [
    ["🚀 Getting Started","https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/Devs/GETTING_STARTED_INDEX.md"],
    ["⚡ Quick Start","https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/Devs/OASIS_Quick_Start_Guide.md"],
    ["📖 API Reference","https://github.com/NextGenSoftwareUK/OASIS/tree/master/Docs/Devs/API%20Documentation"],
    ["📚 Developer Index","https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/Devs/DEVELOPER_DOCUMENTATION_INDEX.md"],
    ["🌐 Wiki","https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/Devs/WIKI_DOCUMENTATION_INDEX.md"],
    ["⭐ STAR CLI Guide","https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/Devs/STAR_CLI_Comprehensive_Guide.md"],
    ["WEB4: One World of Data","https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/WEB4_One_World_Of_Data.md"],
    ["OASIS Lite Paper","https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/OASIS_Lite_Paper.md"],
    ["Our World Whitepaper","https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/OUR_WORLD_WHITEPAPER.md"],
    ["Best Practices","https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/Devs/OASIS-BEST-PRACTICES.md"],
    ["Contributing","https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/Devs/CONTRIBUTING.md"],
    ["Code of Conduct","https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/Devs/CODE_OF_CONDUCT.md"]
  ],
  [
    ["🏗️ Architecture","https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/Devs/OASIS_ARCHITECTURE_OVERVIEW.md"],
    ["🔬 Use Cases","https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/OASIS_TECHNOLOGY_SUMMARY_AND_USE_CASES.md"]
  ]
];
const batch = Number(process.env.OPORTAL_COMPONENT_BATCH||0);
assert.ok(Number.isInteger(batch)&&componentBatches[batch]);
const componentLinks = componentBatches[batch];

async function run() {
  const browser = await chromium.launch({channel:process.platform==='win32'?'msedge':'chrome',headless:true});
  const results = [];
  const destinations = new Set(componentLinks.map(([,url])=>url));
  let stage='open hosted route';
  try {
    const context = await browser.newContext({serviceWorkers:'block'});
    await context.route('**/*', async route => {
      const request = route.request();
      const url = new URL(request.url());
      const portalAsset = url.origin===portal && !url.pathname.startsWith('/api/');
      const githubPublic = url.origin==='https://github.com' && destinations.has(url.origin+url.pathname);
      const githubStatic = url.origin==='https://github.githubassets.com';
      const publicDocs = destinations.has('https://docs.oasisomniverse.one') && url.origin==='https://docs.oasisomniverse.one';
      const publicCard=[19,20,21,22,23,24].includes(batch) && ['oasisomniverse.one','www.oasisomniverse.one','odao.oasisomniverse.one','www.odao.oasisomniverse.one','thejusticeleagueaccademy.icu','www.thejusticeleagueaccademy.icu','www.panxpan.com','panxpan.com','metabricks.xyz','www.metabricks.xyz','opensea.io','www.opensea.io'].includes(url.hostname) &&
        !url.pathname.startsWith('/api/');
      const companyPage=[35,36,37,48].includes(batch)&&['www.nextgenworld.co.uk','nextgenworld.co.uk','www.oasisweb4.com','oasisweb4.com','t.me','telegram.me','telegram.org','static.wixstatic.com'].includes(url.hostname)&&!url.pathname.startsWith('/api/');
      const invitation=batch===38&&(url.hostname==='discord.gg'&&url.pathname==='/q9gMKU6'||url.hostname==='discord.com'&&(/^(\/invite\/q9gMKU6|\/assets\/)/.test(url.pathname)||/^\/api(?:\/v[0-9]+)?\/invites\/q9gMKU6$/.test(url.pathname))||url.hostname==='cdn.discordapp.com');
      const channels=[39,40,41].includes(batch)&&(['www.youtube.com','youtube.com','i.ytimg.com','s.ytimg.com','www.gstatic.com'].includes(url.hostname))||batch===42&&(url.hostname==='www.facebook.com'||url.hostname.endsWith('.fbcdn.net'));
      const nugetProfile=[46,47].includes(batch)&&url.hostname==='www.nuget.org'&&(url.pathname==='/profiles/OASISOmniverse'||url.pathname.startsWith('/Content/'));
      const openSeaAsset=batch===24&&(url.hostname==='api.opensea.io'||url.hostname.endsWith('.seadn.io')||url.hostname==='seadn.io');
      const publicX=batch===15 && (url.origin==='https://x.com'||url.origin==='https://api.x.com'||url.hostname.endsWith('.twimg.com'));
      if([16,17,18].includes(batch)){
        const player=['www.youtube-nocookie.com','www.youtube.com'].includes(url.hostname);
        const embed=player&&url.pathname.startsWith('/embed/');
        const trustedAsset=/(?:^|\.)(?:googlevideo\.com|ytimg\.com|gstatic\.com|ggpht\.com|googleapis\.com|google\.com)$/.test(url.hostname);
        const chosenEmbed=embed&&destinations.has(url.href);
        const playerDetails=player&&url.pathname.startsWith('/youtubei/v1/');
        if(request.method()==='GET'&&(chosenEmbed||player&&!embed||trustedAsset)||
          ['OPTIONS','POST'].includes(request.method())&&playerDetails)return route.continue();
      }
      return request.method()==='GET' && (portalAsset||githubPublic||githubStatic||publicDocs||publicX||publicCard||companyPage||invitation||channels||nugetProfile||openSeaAsset) ? route.continue() : route.abort();
    });
    const page = await context.newPage();
    if([43,44,45,50,51,52].includes(batch)){
      stage='open the hosted Developer resource lists';
      const response=await page.goto(portal+'/developer',{waitUntil:'domcontentloaded',timeout:25000});
      assert.equal(response.status(),200);
      const modal=page.locator('#dev-portal-modal-block');
      await modal.waitFor({state:'visible'});
      for(const [name,expected] of componentLinks){
        stage='open the exact Developer resource list link';
        const escapedName=Array.from(name,c=>'+*?.()[]{}|^$\\'.includes(c)?'\\'+c:c).join('');
        const link=modal.getByRole('link',{name:new RegExp('^'+escapedName+'$','i')}).and(modal.locator('a[href='+JSON.stringify(expected)+']'));
        let destination;
        try{
          [destination]=await Promise.all([page.waitForEvent('popup',{timeout:15000}),link.click({timeout:15000})]);
          await destination.waitForURL(expected,{waitUntil:'domcontentloaded',timeout:15000});
          const target=new URL(expected);
          assert.equal(await destination.evaluate(()=>window.opener===null),true);
          const path=decodeURIComponent(target.pathname);
          if(path.includes('/releases/tag/')){
            await destination.getByRole('heading',{name:'STAR ODK Runtime v4.2.0',exact:true}).first().waitFor({state:'visible'});
          }else{
            const titlePart=(path.includes('/blob/')||path.includes('/tree/'))?path.split('/').at(-1):path.slice(1);
            await destination.waitForFunction(part=>document.title.toLowerCase().includes(part.toLowerCase())&&
              !document.title.includes('Page not found'),titlePart,{timeout:15000});
          }
          results.push({name,url:expected,passed:true});
        }catch(error){
          results.push({name,url:expected,passed:false,errorType:error.name});
          if(batch!==51)throw error;
        }finally{if(destination)await destination.close();}
      }
      assert.ok(results.every(result=>result.passed));
      return;
    }
    if(batch===34){
      stage='Dismiss the loaded Developer Portal with Escape';
      const response=await page.goto(portal+'/developer',{waitUntil:'domcontentloaded',timeout:25000});
      assert.equal(response.status(),200);
      const modal=page.locator('#dev-portal-modal-block');
      await modal.waitFor({state:'visible'});
      const link=modal.locator('a[href="https://docs.oasisomniverse.one"]:visible').first();
      await link.focus();
      await page.keyboard.press('Escape');
      await modal.waitFor({state:'hidden'});
      results.push({name:'Developer Portal Escape',url:portal+'/developer',passed:true});
      return;
    }
    if([19,20,21,22,23,24,25,26,27,28,29,30,31,32,33,35,36,37,38,39,40,41,42,46,47,48,49].includes(batch)){
      const [name,expected]=componentLinks[0];
      stage='open the hosted Developer Portal public resource';
      const modal=page.locator('#dev-portal-modal-block');
      await page.goto(portal+'/developer',{waitUntil:'domcontentloaded',timeout:25000});
      await modal.waitFor({state:'visible'});
      const exact=modal.locator('a[href='+JSON.stringify(expected)+']:visible').filter({hasText:batch===27?'GitHub':batch===31?/^\s*ODOOM Editor\s*$/i:batch===49?/^\s*(?:▲\s*)?Next\.js\s*$/i:name});
      stage='click the exact hosted Developer Portal link';
      const [destination]=await Promise.all([page.waitForEvent('popup'),exact.click()]);
      try{
        stage='wait for the public destination document';
        await destination.waitForLoadState('domcontentloaded');
        stage='match the final public destination URL';
        const target=new URL(expected);
        await destination.waitForURL(next=>batch===38&&next.hostname==='discord.com'&&next.pathname==='/invite/q9gMKU6'||
          batch===37&&['t.me','telegram.me'].includes(next.hostname)&&/^\/(?:s\/)?oasisweb4chat\/?$/i.test(next.pathname)||
          batch===42&&next.hostname==='www.facebook.com'&&next.pathname.replace(/\/$/,'').toLowerCase()==='/ourworldthegame'||
          next.hostname.replace(/^www\./,'')===target.hostname.replace(/^www\./,'')&&next.pathname===target.pathname&&next.hash===target.hash,{waitUntil:'domcontentloaded'});
        assert.equal(await destination.evaluate(()=>window.opener===null),true);
        if(batch===19)await destination.locator('#flightmap').waitFor({state:'attached'});
        if(batch===20)assert.match(await destination.title(),/ODAO|OASIS/i);
        if(batch===21)assert.match(await destination.title(),/Justice League Academy/i);
        if(batch===22)await destination.getByRole('heading',{name:'Guardians of Infinite Reality',exact:true}).waitFor({state:'visible'});
        if(batch===23)assert.match(await destination.title(),/MetaBricks/i);
        if(batch===24){
          stage='match the public OpenSea collection identity';
          await destination.waitForFunction(()=>document.title.includes('The OASIS & Our World'));
          stage='read the visible OpenSea collection name';
          await destination.getByText('The OASIS & Our World',{exact:true}).first().waitFor({state:'visible'});
        }
        if(batch===25)await destination.getByRole('heading',{name:'ODOOM v.1.0.0 ALPHA',exact:true}).waitFor({state:'visible'});
        if(batch===26)await destination.getByRole('heading',{name:'OQUAKE v1.0.0 ALPHA',exact:true}).waitFor({state:'visible'});
        if(batch===27)await destination.getByRole('heading',{name:'Nextgen Software Ltd',exact:true}).first().waitFor({state:'visible'});
        if(batch===28)await destination.getByRole('heading',{name:'ODOOM Editor v1.0.0 ALPHA',exact:true}).first().waitFor({state:'visible'});
        if(batch===29)await destination.getByRole('heading',{name:'OASIS MCP Server v3.1.2',exact:true}).first().waitFor({state:'visible'});
        if(batch===30)assert.match(await destination.title(),/GitHub - NextGenSoftwareUK\/OASIS/i);
        if(batch===31)await destination.getByRole('heading',{name:'ODOOM Editor v1.0.0 ALPHA',exact:true}).first().waitFor({state:'visible'});
        if(batch===32)assert.match(await destination.title(),/Issues.*NextGenSoftwareUK\/OASIS/i);
        if(batch===33){
          stage='read the visible OASIS Discussions categories';
          await destination.getByRole('heading',{name:/OASIS Discussions|^Discussions$/i}).first().waitFor({state:'attached'});
          await destination.getByRole('heading',{name:'Categories',exact:true}).first().waitFor({state:'visible'});
        }
        if(batch===35)assert.match(await destination.title(),/nextgensoftware/i);
        if(batch===36)assert.match(await destination.title(),/OASIS/i);
        if(batch===37){
          stage='read the public Telegram community identity';
          await destination.waitForFunction(()=>/oasisweb4chat/i.test(document.title)||
            /The OASIS.*Our World Tribe/i.test(document.querySelector('meta[property="og:title"]')?.content||''));
        }
        if(batch===38)await destination.getByText('The Our World Tribe',{exact:true}).first().waitFor({state:'visible'});
        if([39,40,41,42].includes(batch)){
          stage='confirm the exact public social channel identity';
          const label=batch===40?'OASIS':'Our World';
          await destination.waitForFunction(label=>document.title.toLowerCase().includes(label.toLowerCase()),label);
        }
        if([46,47].includes(batch))assert.match(await destination.title(),/OASISOmniverse/i);
        if(batch===48)assert.match(await destination.title(),/OASIS/i);
        if(batch===49)assert.match(await destination.title(),/NextGenSoftwareUK\/OASIS-NextJS-UI-Component-Library/i);
        results.push({name,url:expected,passed:true});
      }catch(error){
        const final=new URL(destination.url());
        const publicFinal=batch===37&&['t.me','telegram.me','telegram.org'].includes(final.hostname);
        results.push({name,url:expected,passed:false,errorType:error.name,...(batch===37?{observedDestination:publicFinal?final.origin+final.pathname:final.protocol}:{})});
        throw error;
      }finally{await destination.close();}
      return;
    }

    if([16,17,18].includes(batch)){
      const response=await page.goto(portal+'/developer',{waitUntil:'domcontentloaded',timeout:25000});
      assert.equal(response.status(),200);
      const modal=page.locator('#dev-portal-modal-block');
      await modal.waitFor({state:'visible',timeout:20000});
      stage='play the exact signed-out embedded Developer Portal demos';
      const runtimeStatus=new Set();
      page.on('response',async response=>{
        const url=new URL(response.url());
        if(!['www.youtube-nocookie.com','www.youtube.com'].includes(url.hostname))return;
        if(url.pathname.startsWith('/s/'))runtimeStatus.add('runtime '+response.status());
        if(url.pathname.startsWith('/youtubei/v1/'))runtimeStatus.add('data '+response.status());
        if(url.pathname==='/youtubei/v1/player'&&response.ok()){
          try{
            const details=(await response.json()).playabilityStatus;
            if(/^[A-Z_]{2,40}$/.test(details?.status||''))runtimeStatus.add('playability '+details.status);
            const reason=details?.reason||'';
            if(/sign in|unusual traffic|not a bot/i.test(reason))runtimeStatus.add('provider requires sign in');
            else if(/embed|playback on other websites/i.test(reason))runtimeStatus.add('provider restricted the embed');
          }catch(_){}
        }
      });
      for(const [name,expected] of componentLinks){
        let phase='frame title',frame;
        try{
          const css='iframe[title='+JSON.stringify(name)+']';
          const tag=modal.locator(css);
          await tag.waitFor({state:'attached',timeout:12000});
          assert.equal(await tag.count(),1);
          phase='frame source';
          assert.equal(await tag.getAttribute('src'),expected);
          phase='frame attachment';
          await tag.scrollIntoViewIfNeeded({timeout:12000});
          await modal.frameLocator(css).locator('body').waitFor({state:'attached',timeout:12000});
          frame=await (await tag.elementHandle()).contentFrame();
          assert.ok(frame);
          phase='play';
          const play=frame.locator('.ytp-large-play-button:visible,.ytp-play-button:visible').first();
          await play.click({timeout:15000});
          phase='playback';
          await frame.waitForFunction(()=>{const player=document.querySelector('video'); return player&&!player.paused&&player.currentTime>2&&player.readyState>=2;},null,{timeout:17000});
          phase='pause';
          await frame.locator('.ytp-play-button').click({timeout:8500});
          await frame.waitForFunction(()=>document.querySelector('video')?.paused===true,null,{timeout:7500});
          results.push({name,url:expected,passed:true});
        }catch(error){
          let reason='unclassified';
          if(frame)try{
            reason=await frame.evaluate(()=>{
              const text=document.body?.textContent||'';
              if(/sign in to confirm|unusual traffic|not a bot/i.test(text))return 'provider verification required';
              if(/error 15[03]|configuration error/i.test(text))return 'embedded player configuration error';
              if(/video unavailable|watch on youtube/i.test(text))return 'provider reported unavailable';
              if(document.querySelector('.ytp-large-play-button'))return 'standard play button rendered';
              if(document.querySelector('.ytp-error'))return 'embedded player displayed an error';
              if(document.querySelector('.ytp-play-button'))return 'small play button was present';
              return document.querySelector('#movie_player')?'player rendered without play button':'player did not render';
            });
          }catch(_){}
          results.push({name,url:expected,phase,reason,passed:false,errorType:error.name,runtimeStatus:[...runtimeStatus]});
        }
      }
      assert.ok(results.every(result=>result.passed),'Every selected real demo must play and pause');
      return;
    }
    if(batch===15){
      const response=await page.goto(portal+'/',{waitUntil:'domcontentloaded',timeout:25000});
      assert.equal(response.status(),200);
      stage='open the exact public X landing profiles';
      for(const [name,expected] of componentLinks){
        let popup;
        try{
          const link=page.getByRole('link',{name,exact:true});
          assert.equal(await link.getAttribute('href'),expected);
          assert.equal(await link.getAttribute('target'),'_blank');
          assert.match(await link.getAttribute('rel'),/\bnoopener\b/);
          [popup]=await Promise.all([page.waitForEvent('popup',{timeout:12000}),link.click({timeout:12000})]);
          await popup.waitForLoadState('domcontentloaded',{timeout:20000});
          const url=new URL(popup.url());
          assert.equal(url.origin,'https://x.com');
          assert.equal(url.pathname.toLowerCase(),new URL(expected).pathname.toLowerCase());
          const handle='@'+url.pathname.slice(1);
          await popup.locator('[data-testid="UserName"]').getByText(handle,{exact:true}).waitFor({state:'visible',timeout:16000});
          assert.equal(await popup.evaluate(()=>window.opener===null),true);
          results.push({name,url:expected,passed:true});
        }catch(error){
          results.push({name,url:expected,passed:false,errorType:error.name});
        }finally{
          if(popup)await popup.close();
        }
      }
      assert.ok(results.every(result=>result.passed),'Every exact signed-out public X profile must render');
      return;
    }
    const response = await page.goto(portal+'/developer',{waitUntil:'domcontentloaded',timeout:25000});
    assert.equal(response.status(),200);
    const opened = page.locator('#dev-portal-modal-block');
    stage='open Developer Portal modal';
    await opened.waitFor({state:'visible',timeout:20000});
    const matrix = opened.locator('table').filter({has:page.getByRole('columnheader',{name:'Next.js',exact:true})});
    stage='load visible component matrix';
    await matrix.waitFor({state:'visible',timeout:20000});
    assert.equal(await matrix.count(),1);
    stage='open the exact visible component-name links';
    for (const [name, expected, column, framework, occurrence] of componentLinks) {
      let destination;
      try {
        const row = matrix.locator('tbody tr:has(> td:nth-child(7))').filter({has:page.getByText(name,{exact:true})});
        if(column!=null)assert.equal(await row.count(),1);
        const repeated = opened.getByRole('link',{name,exact:true});
        if(occurrence!=null)assert.equal(await repeated.count(),2);
        const link = framework==='Public GitHub resource' ? opened.locator('a[href='+JSON.stringify(expected)+']:visible').and(repeated) : occurrence!=null ? repeated.nth(occurrence) : column==null ? matrix.getByRole('link',{name,exact:true}) : row.locator('td').nth(column).getByRole('link');
        assert.equal(await link.count(),1);
        assert.equal(await link.getAttribute('href'),expected);
        assert.equal(await link.getAttribute('target'),'_blank');
        assert.match(await link.getAttribute('rel'),/\bnoopener\b/);
        const [popup] = await Promise.all([page.waitForEvent('popup',{timeout:12000}),link.click({timeout:12000})]);
        destination = popup;
        await popup.waitForLoadState('domcontentloaded',{timeout:20000});
        if(expected==='https://docs.oasisomniverse.one'){
          assert.equal(new URL(popup.url()).origin,expected);
          await popup.waitForFunction(()=>/OASIS/i.test(document.title)&&!/page not found/i.test(document.title),null,{timeout:14000});
        }else{
          assert.equal(popup.url(),expected);
          const filename=decodeURIComponent(expected.split('/').at(-1));
          await popup.waitForFunction(file=>document.title.toLowerCase().includes(file.toLowerCase())&&!document.title.includes('Page not found'),filename,{timeout:14000});
        }
        assert.equal(await popup.evaluate(()=>window.opener===null),true);
        results.push({name,url:expected,framework,pageTitle:await popup.title(),passed:true});
      } catch(error) {
        results.push({name,url:expected,framework,passed:false,errorType:error.name});
        throw error;
      } finally {
        if (destination) await destination.close();
      }
    }
  } finally {
    await browser.close();
    await fs.writeFile(path.join(ownRuntime,'browser-receipt.json'),JSON.stringify({portal,batch,stage,results},null,2)+'\n');
  }
}

run().catch(error=>{console.error('Hosted component verification stopped: '+error.name);process.exitCode=1;});
