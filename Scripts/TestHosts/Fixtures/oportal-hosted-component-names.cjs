const assert = require('node:assert/strict');
const fs = require('node:fs/promises');
const path = require('node:path');

const ownRuntime = path.join(process.env.RUNNER_TEMP, 'oportal-hosted-components');
const { chromium } = require(path.join(ownRuntime, 'runtime', 'node_modules', 'playwright-core'));
const portal = 'https://dev.oportal.oasisomniverse.one';
const componentLinks = [
  [
    "Avatar Connect",
    "https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/avatar-connect.js"
  ],
  [
    "Forgot Password",
    "https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/forgot-password.js"
  ],
  [
    "Login",
    "https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/login.js"
  ],
  [
    "Reset Password",
    "https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/reset-password.js"
  ],
  [
    "Search Avatar",
    "https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/search-avatar.js"
  ],
  [
    "Search Avatars",
    "https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/search-avatars.js"
  ],
  [
    "Signup",
    "https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/signup.js"
  ],
  [
    "Verify Email",
    "https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/verify-email.js"
  ],
  [
    "Avatar Wallet",
    "https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/avatar-wallet.js"
  ],
  [
    "Edit Avatar",
    "https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/edit-avatar.js"
  ],
  [
    "Search Profiles",
    "https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/search-profiles.js"
  ],
  [
    "View Achievements",
    "https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/view-achievements.js"
  ],
  [
    "View Avatar",
    "https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/view-avatar.js"
  ],
  [
    "View Avatar Karma",
    "https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/view-avatar-karma.js"
  ],
  [
    "View Leagues",
    "https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/view-leagues.js"
  ],
  [
    "View Organizations",
    "https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/view-organizations.js"
  ],
  [
    "View Tournaments",
    "https://github.com/NextGenSoftwareUK/OASIS-JS-UI-Component-Library/blob/main/src/view-tournaments.js"
  ]
];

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
    await fs.writeFile(path.join(ownRuntime,'browser-receipt.json'),JSON.stringify({portal,stage,results},null,2)+'\n');
  }
}

run().catch(error=>{console.error('Hosted component verification stopped: '+error.name);process.exitCode=1;});
