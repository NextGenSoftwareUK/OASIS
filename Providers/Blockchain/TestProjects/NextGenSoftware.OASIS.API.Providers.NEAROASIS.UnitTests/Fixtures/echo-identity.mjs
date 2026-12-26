import {readFileSync} from 'node:fs';
// Echoes the network identity the service sent, so a test can see what the bridge would have used. No network.
const input=JSON.parse(readFileSync(0,'utf8'));
process.stdout.write(JSON.stringify({ok:true,result:{rpcEndpoint:input.rpcEndpoint,networkId:input.networkId,contractId:input.contractId,operation:input.operation}}));
