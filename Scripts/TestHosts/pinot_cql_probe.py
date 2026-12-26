"""One-shot probe: how Pinot SQL types JSON paths over the append-only key-value table. CI only."""
import json, time, urllib.request, urllib.parse, uuid
C = 'http://127.0.0.1:19000/'; Q = 'http://127.0.0.1:18099/'
def req(url, body=None, headers=None, raw=None):
    data = raw if raw is not None else (json.dumps(body).encode() if body is not None else None)
    r = urllib.request.Request(url, data, headers or {'Content-Type': 'application/json'})
    try: return urllib.request.urlopen(r, timeout=120).read().decode()
    except urllib.error.HTTPError as e: return 'ERROR ' + e.read().decode()[:300]
def dim(n, m): return {'name': n, 'dataType': 'STRING', 'maxLength': m}
print(req(C + 'schemas', {'schemaName': 'probe', 'dimensionFieldSpecs': [dim('k', 4096), dim('v', 65000), dim('d', 1), dim('s', 32)],
  'dateTimeFieldSpecs': [{'name': 'ts', 'dataType': 'LONG', 'format': '1:MILLISECONDS:EPOCH', 'granularity': '1:MILLISECONDS'}]})[:120])
for _ in range(60):
    out = req(C + 'tables', {'tableName': 'probe', 'tableType': 'OFFLINE', 'segmentsConfig': {'schemaName': 'probe', 'timeColumnName': 'ts', 'replication': '1'},
      'tableIndexConfig': {'noDictionaryColumns': ['v']}, 'tenants': {}, 'metadata': {}})
    print(out[:120])
    if not out.startswith('ERROR'): break
    time.sleep(3)
for _ in range(60):
    if 'TableDoesNotExist' not in req(Q + 'query/sql', {'sql': 'SELECT COUNT(*) FROM probe'}): break
    time.sleep(2)
docs = [('k1', {'Name': 'Apple', 'MetaData': {'rank': 0, 'ripe': True, 'tag': 't0', 'n10': '10'}}),
        ('k2', {'Name': 'Banana', 'MetaData': {'rank': 10, 'ripe': False, 'tag': 't1', 'n10': 10}}),
        ('k3', {'Name': 'apple', 'MetaData': {'rank': 10.5, 'ripe': 'true', 'tag': 't3'}}),
        ('k4', {'Name': 'Dam_son%', 'MetaData': {}}), ('k1', {'Name': 'Apple2', 'MetaData': {'rank': 0}})]
base = int(time.time() * 1000)
for i, (k, d) in enumerate(docs):
    row = json.dumps({'k': k, 'v': json.dumps(d), 'd': '0', 's': uuid.uuid4().hex, 'ts': base + i})
    body = ('--B\r\nContent-Disposition: form-data; name="file"; filename="row.json"\r\n\r\n' + row + '\r\n--B--\r\n').encode()
    print(req(C + 'ingestFromFile?tableNameWithType=probe_OFFLINE&batchConfigMapStr=' + urllib.parse.quote('{"inputFormat":"json"}'),
              raw=body, headers={'Content-Type': 'multipart/form-data; boundary=B'})[:100])
def sql(q, multi=False): return req(Q + 'query/sql', {'sql': q, 'queryOptions': 'useMultistageEngine=true'} if multi else {'sql': q})
for _ in range(60):
    if '"5"' in sql('SELECT COUNT(*) FROM probe') or '[5]' in sql('SELECT COUNT(*) FROM probe'): break
    time.sleep(2)
E = "JSON_EXTRACT_SCALAR(v,'%s','STRING','__missing__')"
T = {
 'raw_name_eq': "SELECT k, s FROM probe WHERE " + E % '$.Name' + "='Apple2'",
 'raw_name_case': "SELECT k, s FROM probe WHERE " + E % '$.Name' + "='apple'",
 'raw_prefix_like': "SELECT k FROM probe WHERE " + E % '$.Name' + " LIKE 'App%'",
 'raw_prefix_substr': "SELECT k FROM probe WHERE SUBSTR(" + E % '$.Name' + ",0,3)='App'",
 'raw_strpos': "SELECT k FROM probe WHERE STRPOS(" + E % '$.Name' + ",'ple')>0",
 'raw_regexp_underscore': "SELECT k FROM probe WHERE REGEXP_LIKE(" + E % '$.Name' + ",'^Dam_son%$')",
 'raw_rank_string': "SELECT k, " + E % '$.MetaData.rank' + " x FROM probe",
 'raw_n10_string': "SELECT k, " + E % '$.MetaData.n10' + " x FROM probe",
 'raw_ripe_string': "SELECT k, " + E % '$.MetaData.ripe' + " x FROM probe",
 'raw_n10_as_json': "SELECT k, JSON_EXTRACT_SCALAR(v,'$.MetaData.n10','JSON','__missing__') x FROM probe",
 'raw_parent_object': "SELECT k, JSON_EXTRACT_SCALAR(v,'$.MetaData','STRING','__missing__') x FROM probe",
 'json_format_path': "SELECT k, JSON_FORMAT(JSON_PATH(v,'$.MetaData.n10')) x FROM probe",
 'json_path_string': "SELECT k, JSON_PATH_STRING(v,'$.MetaData.n10','__m__') x FROM probe",
 'latest_seq': "SELECT k, LASTWITHTIME(s, ts, 'STRING') s FROM probe WHERE k IN ('k1','k2','k3','k4') GROUP BY k",
}
for n, q in T.items():
    print('== ' + n); print(sql(q)[:420])
