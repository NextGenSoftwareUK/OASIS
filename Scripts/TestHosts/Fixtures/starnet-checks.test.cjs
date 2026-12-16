'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const { verifyBrowserReport } = require('./starnet-checks.cjs');

const requiredScreens = new Set(['store']);
const project = 'chromium-desktop';

function report(attachments = []) {
  return {
    errors: [],
    stats: { expected: 1, unexpected: 0, flaky: 0, skipped: 0 },
    suites: [{
      specs: [{
        tests: [{
          projectName: project,
          expectedStatus: 'passed',
          status: 'expected',
          results: [{ status: 'passed', attachments }],
        }],
      }],
    }],
  };
}

test('desktop functional acceptance requires passing tests and can run before screenshots', () => {
  assert.equal(verifyBrowserReport(report(), requiredScreens, project, true), 1);
  assert.throws(() => verifyBrowserReport(report(), requiredScreens, 'webkit-desktop', true), /requires the Chromium desktop project/);

  for (const field of ['unexpected', 'flaky', 'skipped']) {
    const failed = report();
    failed.stats[field] = 1;
    assert.throws(() => verifyBrowserReport(failed, requiredScreens, project, true), /browser error, failure, retry recovery or skip/);
  }
});

test('visual qualification still requires all screenshots for the selected project', () => {
  assert.throws(() => verifyBrowserReport(report(), requiredScreens, project), /Missing STARNET screenshot evidence/);
  const evidence = [{ name: 'screen-store', contentType: 'image/png', path: 'store.png' }];
  assert.equal(verifyBrowserReport(report(evidence), requiredScreens, project), 1);
});
