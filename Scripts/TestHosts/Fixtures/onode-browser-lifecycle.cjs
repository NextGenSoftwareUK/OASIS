'use strict';
const assert = require('node:assert/strict');
const path = require('node:path');
const { setTimeout: delay } = require('node:timers/promises');

async function verify({ baseUrl, token, avatarId, nodeId, childPort }) {
  const base = new URL(baseUrl);
  assert.equal(base.hostname, '127.0.0.1');
  assert.equal(base.protocol, 'http:');
  assert.ok(Number.isInteger(childPort) && childPort > 1024 && childPort < 65536);
  const childUrl = 'http://127.0.0.1:' + childPort + '/identity';
  const { chromium } = require(path.join(process.env.OASIS_PROFILE_BROWSER_RUNTIME, 'node_modules/playwright-core'));
  const browser = await chromium.launch({ channel: 'chrome', headless: true });
  let stage = 'portal startup';
  try {
    const context = await browser.newContext({ serviceWorkers: 'block', viewport: { width: 1280, height: 900 } });
    const commandPosts = [];
    await context.route('**/*', async route => {
      const request = route.request();
      const url = new URL(request.url());
      if (url.origin === base.origin || ['data:', 'blob:'].includes(url.protocol)) {
        if (request.method() === 'POST' && url.pathname === '/api/v1/onode/commands') {
          const { targetNodeId, command, service } = request.postDataJSON();
          if (targetNodeId !== nodeId || service !== 'web7' || !['Start', 'Restart', 'Stop'].includes(command)) {
            return route.abort();
          }
          commandPosts.push(command);
        }
        return route.continue();
      }
      return route.abort();
    });
    await context.addInitScript(({ token, avatarId }) => {
      localStorage.setItem('loggedIn', 'true');
      localStorage.setItem('avatar', JSON.stringify({ id: avatarId, jwtToken: token }));
    }, { token, avatarId });
    const page = await context.newPage();
    page.setDefaultTimeout(20000);
    const pageErrors = [];
    page.on('pageerror', error => pageErrors.push(error.name));
    await page.goto(base.origin + '/__onode_browser');
    await page.waitForFunction(() => window.__onodeFixtureReady === true);
    await page.locator('#fixture-open-onode').click();
    await page.locator('#onode-target option').filter({ hasText: nodeId }).waitFor({ state: 'attached' });
    await page.locator('#onode-target').selectOption(nodeId);
    await page.waitForFunction(id => document.getElementById('onode-info-grid').textContent.includes(id), nodeId);
    await page.locator('.onode-tab[data-tab="services"]').click();

    async function identity() {
      let response;
      try {
        response = await fetch(childUrl, { signal: AbortSignal.timeout(800) });
      } catch (error) {
        if (error.cause?.code === 'ECONNREFUSED') return null;
        throw error;
      }
      assert.equal(response.status, 200);
      const value = await response.json();
      assert.equal(value.nodeId, nodeId);
      assert.ok(Number.isInteger(value.pid) && value.pid > 0);
      return value.pid;
    }

    async function command(verb) {
      stage = verb + ' acknowledgement';
      if (verb !== 'Start') {
        page.once('dialog', dialog => dialog.message() === verb + ' web7?' ? dialog.accept() : dialog.dismiss());
      }
      await page.locator('button[data-service="web7"][data-command="' + verb + '"]').click();
      await page.waitForFunction(verb => {
        const status = document.getElementById('onode-modal-status');
        return status.classList.contains('onode-status--success') &&
          status.textContent.includes('web7 ' + verb + ' acknowledged by the node.');
      }, verb);
    }

    async function liveProcess(previousPid) {
      for (let attempt = 0; attempt < 40; attempt++) {
        const pid = await identity();
        if (pid !== null && pid !== previousPid) return pid;
        await delay(250);
      }
      throw new Error('Owned service did not report a new process.');
    }

    assert.equal(await identity(), null);
    await command('Start');
    const firstPid = await liveProcess(null);
    await command('Restart');
    const replacementPid = await liveProcess(firstPid);
    assert.throws(() => process.kill(firstPid, 0), { code: 'ESRCH' });
    await command('Stop');
    assert.throws(() => process.kill(replacementPid, 0), { code: 'ESRCH' });
    assert.equal(await identity(), null);
    assert.deepEqual(commandPosts, ['Start', 'Restart', 'Stop']);
    assert.deepEqual(pageErrors, []);
    return { actualOnodePopup: true, start: true, restartWithNewPid: true, stop: true, commandPosts: commandPosts.length };
  } catch (error) {
    throw new Error('Owned ONODE browser failed at ' + stage + '; type=' + error.name + '; credential-bearing detail withheld.');
  } finally {
    await browser.close();
  }
}
module.exports = { verify };
