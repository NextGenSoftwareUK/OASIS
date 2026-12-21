// Creates (or finds) a TFChain twin for //Alice on a dev node and prints its id, account and relay as env lines.
import { ApiPromise, WsProvider, Keyring } from '@polkadot/api';

const api = await ApiPromise.create({ provider: new WsProvider(process.env.TFCHAIN_WS ?? 'ws://127.0.0.1:9944') });
const signer = new Keyring({ type: 'sr25519' }).addFromUri('//Alice');
const relay = 'relay.dev.grid.tf';

function submit(tx) {
  return new Promise((resolve, reject) => {
    tx.signAndSend(signer, ({ status, dispatchError }) => {
      if (dispatchError) {
        const d = dispatchError.isModule ? api.registry.findMetaError(dispatchError.asModule) : null;
        reject(new Error(d ? `${d.section}.${d.name}` : dispatchError.toString()));
      } else if (status.isInBlock) resolve();
    }).catch(reject);
  });
}

let id = (await api.query.tfgridModule.twinIdByAccountID(signer.address)).toString();
if (!id || id === '0' || id === '') {
  await submit(api.tx.tfgridModule.userAcceptTc('https://library.threefold.me/info/legal/#/', 'oasis-ci'));
  await submit(api.tx.tfgridModule.createTwin(relay, null));
  id = (await api.query.tfgridModule.twinIdByAccountID(signer.address)).toString();
}
const twin = (await api.query.tfgridModule.twins(id)).unwrap();
const relayText = twin.relay.isSome ? Buffer.from(twin.relay.unwrap()).toString('utf8') : '';
console.log(`OASIS_TFCHAIN_TWIN_ID=${id}`);
console.log(`OASIS_TFCHAIN_TWIN_ACCOUNT=${twin.accountId.toHex()}`);
console.log(`OASIS_TFCHAIN_TWIN_RELAY=${relayText}`);
await api.disconnect();
