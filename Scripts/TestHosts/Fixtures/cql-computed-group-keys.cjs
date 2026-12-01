const assert = require('node:assert/strict');
const path = require('node:path');

const compilerPath = path.resolve(process.argv[2]);
const { compile } = require(compilerPath);
const select = "SELECT CASE WHEN Name = 'switch' THEN 7 ELSE CAST(metadata.stock AS INT32) END AS Bucket, " +
  'COUNT(*) AS Rows FROM MongoDBOASIS GROUP BY ';

const grouped = compile(select + 'Bucket HAVING Bucket = 7 ORDER BY Bucket');
assert.equal(grouped.path, 'data/query-cql/grouped');
assert.equal(grouped.body.keys[0].expression.kind, 'Case');
assert.equal(grouped.body.keys[0].expression.whenTrue.value, 7);
assert.equal(grouped.body.resultFilters[0].alias, 'Bucket');
assert.equal(grouped.body.resultFilters[0].value, 7);
assert.equal(grouped.body.resultOrder[0].alias, 'Bucket');

assert.throws(() => compile(select + "CASE WHEN Name = 'other' THEN 7 ELSE CAST(metadata.stock AS INT32) END"),
  /match GROUP BY/);
assert.throws(() => compile("SELECT CASE WHEN Name = 'switch' THEN 7.5 ELSE 4.5 END AS Bucket, " +
  'COUNT(*) AS Rows FROM MongoDBOASIS GROUP BY Bucket'), /supported scalar key domain/);
console.log('Grouped CASE key and HAVING preserve the scalar domain; incompatible and unsupported keys were refused.');
