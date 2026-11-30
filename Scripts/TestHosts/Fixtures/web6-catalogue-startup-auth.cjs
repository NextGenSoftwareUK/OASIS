'use strict';
const assert = require('node:assert/strict');
const {execFileSync} = require('node:child_process');
const {createOwnedAvatar} = require('./startup-authentication.cjs');

async function main() {
    assert.equal(process.env.GITHUB_ACTIONS, 'true');
    const marker = 'oasis_startup_' + process.env.GITHUB_RUN_ID + '_' + process.env.GITHUB_RUN_ATTEMPT;
    assert.match(marker, /^oasis_startup_[0-9]+_[0-9]+$/);
    const mongo = marker + '_mongo';
    function dockerJson(args) {
        const options = {encoding: 'utf8', timeout: 15000, stdio: ['ignore', 'pipe', 'pipe']};
        return JSON.parse(execFileSync('docker', args, options));
    }
    const [mongoState] = dockerJson(['inspect', mongo]);
    assert.equal(mongoState.Config.Labels['oasis.startup.owner'], marker);
    const tokenFromOwnedDatabase = username => {
        assert.match(username, /^startup_[a-f0-9]{20}$/);
        const query = 'const row = db.getSiblingDB(' + JSON.stringify(marker + '_avatars')
            + ').getCollection("Avatar").findOne({Username:' + JSON.stringify(username)
            + '},{VerificationToken:1,_id:0});'
            + 'if (!row) quit(2); print(JSON.stringify({token:row.VerificationToken}));';
        return dockerJson(['exec', mongo, 'mongosh', '--quiet', '--eval', query]).token;
    };
    const {username, password, avatar, call} = await createOwnedAvatar(process.argv[2], tokenFromOwnedDatabase);
    const signed = await call('authentication', 'POST', '/api/avatar/authenticate', {username, password}, undefined, true);
    assert.equal(signed.id, avatar.id);
    assert.equal(typeof signed.jwtToken, 'string');
    assert.ok(signed.jwtToken.length > 0);
    // Parent captures this private pipe without logging or persisting its contents.
    process.stdout.write(JSON.stringify({avatarId: avatar.id, token: signed.jwtToken}));
}
main().catch(() => { process.exitCode = 1; });
