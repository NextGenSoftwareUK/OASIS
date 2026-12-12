import { readFileSync, writeFileSync } from 'node:fs';
import { getAccounts, getDatabase } from '@tableland/local';

const rows = JSON.parse(readFileSync('/fixture/records.json', 'utf8'));
const [owner] = getAccounts('http://127.0.0.1:8545');
const database = getDatabase(owner);
const created = await database.prepare(
  'CREATE TABLE oasis_cql (id text primary key, is_public integer not null, is_deleted integer not null, data_json text not null)'
).run();
const { name } = await created.meta.txn.wait();
if (!/^oasis_cql_31337_[1-9][0-9]{0,18}$/.test(name)) {
  throw new Error('The native registry returned a different Tableland identity.');
}
for (const row of rows) {
  const write = await database.prepare(
    'INSERT INTO ' + name + ' (id, is_public, is_deleted, data_json) VALUES (?, ?, ?, ?)'
  ).bind(row.holon.id, Number(row.holon.isPublic), Number(row.deleted), JSON.stringify(row.holon)).run();
  await write.meta.txn.wait();
}
writeFileSync('/fixture/catalogue.json', JSON.stringify({ table: name }));
