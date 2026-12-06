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
  ]
];
const batch = Number(process.env.OPORTAL_COMPONENT_BATCH||0);
assert.ok(Number.isInteger(batch)&&componentBatches[batch]);
const componentLinks = componentBatches[batch];

async function run() {
  const browser = await chromium.launch({channel:'chrome',headless:true});
  const results = [];
  let stage='open hosted route';
  try {
    const context = await browser.newContext({serviceWorkers:'block'});
    await context.route('**/*', async route => {
      const request = route.request();
      const url = new URL(request.url());
      const portalAsset = url.origin===portal && !url.pathname.startsWith('/api/');
      const githubPublic = url.origin==='https://github.com' && url.pathname.startsWith('/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/');
      const githubStatic = url.origin==='https://github.githubassets.com';
      return request.method()==='GET' && (portalAsset||githubPublic||githubStatic) ? route.continue() : route.abort();
    });
    const page = await context.newPage();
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
    for (const [name, expected] of componentLinks) {
      let destination;
      try {
        const link = matrix.getByRole('link',{name,exact:true});
        assert.equal(await link.count(),1);
        assert.equal(await link.getAttribute('href'),expected);
        assert.equal(await link.getAttribute('target'),'_blank');
        assert.match(await link.getAttribute('rel'),/\bnoopener\b/);
        const [popup] = await Promise.all([page.waitForEvent('popup',{timeout:12000}),link.click({timeout:12000})]);
        destination = popup;
        await popup.waitForLoadState('domcontentloaded',{timeout:20000});
        assert.equal(popup.url(),expected);
        const filename = expected.split('/').at(-1);
        await popup.waitForFunction(file=>document.title.includes(file)&&!document.title.includes('Page not found'),filename,{timeout:14000});
        assert.equal(await popup.evaluate(()=>window.opener===null),true);
        results.push({name,url:expected,pageTitle:await popup.title(),passed:true});
      } catch(error) {
        results.push({name,url:expected,passed:false,errorType:error.name});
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
