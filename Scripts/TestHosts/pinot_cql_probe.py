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
L = "(SELECT k, LASTWITHTIME(v, ts, 'STRING') AS v FROM probe GROUP BY k)"
T = {
 'latest_name_eq': f"SELECT k FROM {L} WHERE JSON_EXTRACT_SCALAR(v,'$.Name','STRING')='Apple2'",
 'latest_name_case': f"SELECT k FROM {L} WHERE JSON_EXTRACT_SCALAR(v,'$.Name','STRING')='apple'",
 'latest_prefix': f"SELECT k FROM {L} WHERE JSON_EXTRACT_SCALAR(v,'$.Name','STRING') LIKE 'App%'",
 'latest_regexp': f"SELECT k FROM {L} WHERE REGEXP_LIKE(JSON_EXTRACT_SCALAR(v,'$.Name','STRING'),'^Dam_son%$')",
 'latest_strpos': f"SELECT k FROM {L} WHERE STRPOS(JSON_EXTRACT_SCALAR(v,'$.Name','STRING'),'ple')>0",
 'rank_long_eq10': f"SELECT k FROM {L} WHERE JSON_EXTRACT_SCALAR(v,'$.MetaData.rank','LONG')=10",
 'rank_double': f"SELECT k, JSON_EXTRACT_SCALAR(v,'$.MetaData.rank','STRING') FROM {L}",
 'n10_string_as_long': f"SELECT k FROM {L} WHERE JSON_EXTRACT_SCALAR(v,'$.MetaData.n10','LONG',-1)=10",
 'ripe_string': f"SELECT k, JSON_EXTRACT_SCALAR(v,'$.MetaData.ripe','STRING','missing') FROM {L}",
 'missing_default': f"SELECT k FROM {L} WHERE JSON_EXTRACT_SCALAR(v,'$.Nope','STRING','__none__')='__none__'",
 'json_match_exists': "SELECT COUNT(*) FROM probe",
}
for n, q in T.items():
    print('== single', n); print(sql(q)[:300])
    print('== multi', n); print(sql(q, True)[:500])
print('== having'); print(sql("SELECT k FROM probe GROUP BY k HAVING JSON_EXTRACT_SCALAR(LASTWITHTIME(v, ts, 'STRING'),'$.Name','STRING')='Apple2'")[:400])
