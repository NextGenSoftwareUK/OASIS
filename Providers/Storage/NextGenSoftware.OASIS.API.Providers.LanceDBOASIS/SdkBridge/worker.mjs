import { createInterface } from 'node:readline';
import { isAbsolute } from 'node:path';
import * as arrow from 'apache-arrow';

const FRAME = '@@OASIS-LANCE@@';
const MAX_VALUE = 1024 * 1024;
const MAX_KEYS = 100000;
let database;
let table;
let readOnly = false;

function fail(code) {
  const error = new Error(code);
  error.code = code;
  throw error;
}
function key(value) {
  if (typeof value !== 'string' || Buffer.byteLength(value) > 4096) fail('LANCE_KEY_INVALID');
  return value;
}
function literal(value) { return "'" + key(value).replaceAll("'", "''") + "'"; }
async function schema() {
  const fields = (await table.schema()).fields;
  if (fields.length !== 2 || fields[0].name !== 'key' || fields[1].name !== 'value' ||
      fields.some(field => field.type.typeId !== arrow.Type.Utf8 || field.nullable))
    fail('LANCE_KV_SCHEMA_MISMATCH');
}
const MAX_APPLICATION_ROWS = 5000;
const RECORD_TABLE = 'oasis_records_v2';

async function ensureRecordTable() {
  if (table) return;
  const model = new arrow.Schema([
    new arrow.Field('key', new arrow.Utf8(), false),
    new arrow.Field('value', new arrow.Utf8(), false),
  ]);
  table = await database.createEmptyTable(RECORD_TABLE, model, { mode: 'create', existOk: true });
  await schema();
}

function isApplicationTable(name) {
  return typeof name === 'string' && name.length > 0 && name.length <= 128 &&
    !name.toLowerCase().startsWith('oasis_');
}

function hasNativeId(fields) {
  return fields.some(field => field.name === 'id' && field.type.typeId === arrow.Type.Utf8);
}

async function discoverApplicationTables() {
  const sources = [];
  for (const name of (await database.tableNames()).filter(isApplicationTable).sort()) {
    const source = await database.openTable(name);
    try {
      if (hasNativeId((await source.schema()).fields)) sources.push(name);
    } finally {
      source.close();
    }
  }
  return sources;
}

function jsonValue(value) {
  if (value == null || typeof value === 'boolean' || typeof value === 'string') return value;
  if (typeof value === 'number') return Number.isFinite(value) ? value : String(value);
  if (typeof value === 'bigint')
    return value >= BigInt(Number.MIN_SAFE_INTEGER) && value <= BigInt(Number.MAX_SAFE_INTEGER) ? Number(value) : String(value);
  if (value instanceof Date) return value.toISOString();
  if (Array.isArray(value) || ArrayBuffer.isView(value)) return Array.from(value, jsonValue);
  if (typeof value.toArray === 'function') return Array.from(value.toArray(), jsonValue);
  if (typeof value.toJSON === 'function') return jsonValue(value.toJSON());
  return Object.fromEntries(Object.entries(value).map(([name, field]) => [name, jsonValue(field)]));
}

async function readApplicationPage(args) {
  if (!isApplicationTable(args.name) || !Number.isSafeInteger(args.size) || args.size < 1 || args.size > 1000)
    fail('LANCE_APPLICATION_SOURCE_INVALID');
  const after = args.after == null ? null : key(args.after);
  const source = await database.openTable(args.name);
  try {
    const fields = (await source.schema()).fields;
    if (!hasNativeId(fields)) fail('LANCE_APPLICATION_ID_REQUIRED');
    const rows = await source.query().limit(MAX_APPLICATION_ROWS + 1).toArray();
    if (rows.length > MAX_APPLICATION_ROWS) fail('LANCE_APPLICATION_SCAN_BUDGET');

    const keys = new Set();
    for (const row of rows) {
      if (key(row.id).trim().length === 0 || keys.has(row.id)) fail('LANCE_APPLICATION_ID_INVALID');
      keys.add(row.id);
    }
    const ordered = rows.filter(row => after === null || row.id > after)
      .sort((left, right) => left.id < right.id ? -1 : left.id > right.id ? 1 : 0);
    const page = ordered.slice(0, args.size).map(row => ({
      id: row.id,
      fields: Object.fromEntries(fields.map(field => [field.name, jsonValue(row[field.name])])),
    }));
    return { records: page, next: ordered.length > page.length ? page.at(-1).id : null };
  } finally {
    source.close();
  }
}

async function invoke(operation, args) {
  if (operation === 'init') {
    if (database) fail('LANCE_SESSION_ALREADY_INITIALIZED');
    if (Number(process.versions.node.split('.')[0]) < 22) fail('LANCE_NODE_22_REQUIRED');
    if (!args || typeof args.directory !== 'string' || !isAbsolute(args.directory) || args.table !== 'oasis_records_v2')
      fail('LANCE_EXPLICIT_DIRECTORY_REQUIRED');
    const sdk = await import('@lancedb/lancedb');
    database = await sdk.connect(args.directory, { readConsistencyInterval: 0 });
    readOnly = args.readOnly === true;
    if (readOnly) {
      table = await database.openTable(RECORD_TABLE);
      await schema();
    }
    return { engine: '@lancedb/lancedb' };
  }
  if (!database) fail('LANCE_SESSION_NOT_INITIALIZED');
  if (readOnly && operation !== 'verify' && operation !== 'get' && operation !== 'match') fail('LANCE_READ_ONLY_QUERY_SOURCE');
  if (operation === 'nativeSources') return discoverApplicationTables();
  if (operation === 'nativePage') return readApplicationPage(args);
  await ensureRecordTable();
  if (operation === 'verify') {
    await schema();
    const version = await table.version();
    if (!Number.isSafeInteger(version) || version < 1) fail('LANCE_NATIVE_VERSION_REQUIRED');
    return { schema: ['key', 'value'], version };
  }
  if (operation === 'get') {
    const selected = key(args.key);
    const rows = await table.query().where('key = ' + literal(selected)).select(['key', 'value']).limit(2).toArray();
    if (rows.length > 1) fail('LANCE_DUPLICATE_NATIVE_KEY');
    if (rows.length === 0) return null;
    if (rows[0].key !== selected || typeof rows[0].value !== 'string' || Buffer.byteLength(rows[0].value) > MAX_VALUE)
      fail('LANCE_INVALID_NATIVE_RECORD');
    return rows[0].value;
  }
  if (operation === 'match') {
    if (typeof args.filter !== 'string' || !Number.isSafeInteger(args.limit) || args.limit < 1 || args.limit > MAX_KEYS)
      fail('LANCE_MATCH_INVALID');
    const rows = await table.query().where(args.filter).select(['key', 'value']).limit(args.limit + 1).toArray();
    if (rows.length > args.limit) fail('LANCE_MATCH_BUDGET');
    return rows.map(row => [row.key, row.value]);
  }
  if (operation === 'put') {
    const selected = key(args.key);
    if (typeof args.value !== 'string' || Buffer.byteLength(args.value) > MAX_VALUE) fail('LANCE_VALUE_BUDGET');
    const rows = [{ key: selected, value: args.value }];
    if (args.content) {
      if (typeof args.content.value !== 'string' || Buffer.byteLength(args.content.value) > MAX_VALUE) fail('LANCE_VALUE_BUDGET');
      rows.push({ key: key(args.content.key), value: args.content.value });
    }
    const ack = await table.mergeInsert('key').whenMatchedUpdateAll().whenNotMatchedInsertAll()
      .execute(rows, { timeoutMs: 15000 });
    if (ack.version < 1 || ack.numInsertedRows + ack.numUpdatedRows !== rows.length || ack.numDeletedRows !== 0)
      fail('LANCE_UPSERT_NOT_ACKNOWLEDGED');
    return { version: ack.version };
  }
  if (operation === 'delete') {
    const keys = args.contentKey ? [args.key, args.contentKey] : [args.key];
    const ack = await table.delete('key IN (' + keys.map(literal).join(', ') + ')');
    if (ack.version < 1 || ack.numDeletedRows < 0 || ack.numDeletedRows > keys.length) fail('LANCE_DELETE_NOT_ACKNOWLEDGED');
    return { version: ack.version };
  }
  if (operation === 'list') {
    const prefix = key(args.prefix);
    const rows = await table.query().where('starts_with(key, ' + literal(prefix) + ')')
      .select(['key']).limit(MAX_KEYS + 1).toArray();
    if (rows.length > MAX_KEYS) fail('LANCE_COMPLETE_LIST_BUDGET');
    const keys = rows.map(row => row.key);
    if (keys.some(value => typeof value !== 'string' || !value.startsWith(prefix)) || new Set(keys).size !== keys.length)
      fail('LANCE_PREFIX_CONTRACT_FAILED');
    return keys;
  }
  fail('LANCE_OPERATION_UNSUPPORTED');
}

const input = createInterface({ input: process.stdin, crlfDelay: Infinity });
try {
  for await (const line of input) {
    let request;
    let result;
    try {
      if (Buffer.byteLength(line) > 2 * 1024 * 1024) fail('LANCE_REQUEST_BUDGET');
      request = JSON.parse(line);
      if (!Number.isSafeInteger(request.id) || request.id < 1) fail('LANCE_REQUEST_ID_INVALID');
      const value = await invoke(request.operation, request.args);
      result = { id: request.id, ok: true, result: value };
      if (Buffer.byteLength(JSON.stringify(result)) > 8 * 1024 * 1024) fail('LANCE_RESPONSE_BUDGET');
    } catch (error) {
      let candidate = error?.code ?? error?.name ?? 'LanceError';
      if ((readOnly || request?.args?.readOnly === true) && !error?.code) {
        const message = typeof error?.message === 'string' ? error.message : '';
        if (/permission denied|access denied/i.test(message)) candidate = 'LANCE_READ_ONLY_PERMISSION';
        else if (/read.only file system/i.test(message)) candidate = 'LANCE_READ_ONLY_FILESYSTEM';
        else if (/no such file|table not found|does not exist/i.test(message)) candidate = 'LANCE_READ_ONLY_DATASET_MISSING';
      }
      const errorType = /^[A-Za-z0-9_]+$/.test(candidate) ? candidate : 'LanceError';
      result = { id: request?.id ?? 0, ok: false, errorType };
    }
    process.stdout.write(FRAME + JSON.stringify(result) + '\n');
  }
} finally {
  table?.close();
  database?.close();
}
