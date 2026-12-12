const mode = Deno.args[0];
if (mode !== 'seed' && mode !== 'readonly') throw new Error('Select seed or readonly.');
const records = JSON.parse(await Deno.readTextFile('/fixture/records.json'));
const kv = await Deno.openKv('http://127.0.0.1:4512');
const key = (record) => ['oasis-teaching/' + record.id];
const data = (record) => new TextEncoder().encode(JSON.stringify(record));
async function verify() {
  for (const record of records) {
    const { value, versionstamp } = await kv.get(key(record), { consistency: 'strong' });
    if (!(value instanceof Uint8Array) || versionstamp === null ||
        new TextDecoder().decode(value) !== JSON.stringify(record)) {
      throw new Error('Native strong snapshot returned a different teaching record.');
    }
  }
}
try {
  if (mode === 'seed') {
    let batch = kv.atomic();
    for (const record of records) batch = batch.set(key(record), data(record));
    if (!(await batch.commit()).ok) throw new Error('Native atomic seed did not commit.');
  } else {
    let rejected = false;
    try {
      await kv.delete(key(records[0]));
    } catch (error) {
      rejected = /read.only|write.{0,25}disabled/i.test(String(error));
    }
    if (!rejected) throw new Error('Native read-only engine did not reject deletion.');
    if ((await kv.get(['oasis-teaching/unknown'])).value !== null) {
      throw new Error('Native snapshot returned a value for an absent key.');
    }
  }
  await verify();
  console.log('Native Deno KV catalogue ' + mode + ' passed.');
} finally {
  kv.close();
}
