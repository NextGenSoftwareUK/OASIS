const http = require("node:http");
const Gun = require("gun");
const [portText, file] = process.argv.slice(2);
const port = Number(portText);
if (!Number.isInteger(port) || port < 1024 || port > 65535 || !file) {
    throw new Error("Expected a loopback port and a scratch database path.");
}
const server = http.createServer(Gun.serve(__dirname));
const gun = Gun({ web: server, file, localStorage: false, axe: false, multicast: false });
const put = (soul, node) => new Promise((resolve, reject) => {
    gun.get(soul).put(node, (ack) => ack.err ? reject(new Error(ack.err)) : resolve());
});
(async () => {
    await put("oasis-ci/alpha", { name: "alpha", amount: 3, active: false });
    await put("oasis-ci/beta", { name: "beta", amount: 17, active: true, parent: { "#": "oasis-ci/alpha" } });
    server.listen(port, "127.0.0.1");
})().catch((error) => { console.error(error); process.exit(1); });
