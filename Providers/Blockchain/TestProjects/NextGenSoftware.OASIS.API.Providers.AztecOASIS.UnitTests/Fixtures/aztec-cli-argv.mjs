import {writeFileSync} from 'node:fs';
// Stands in for aztec-wallet: records the arguments it received, one array entry per argument, and prints a hash.
writeFileSync(process.env.OASIS_AZTEC_ARGV_FILE, JSON.stringify(process.argv.slice(2)));
process.stdout.write('Transaction sent: 0x' + 'ab'.repeat(32) + '\n');
