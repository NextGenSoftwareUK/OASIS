"""One-shot probe: how Druid SQL types JSON paths over an append-only key-value datasource. CI only."""
import json, time, urllib.request, sys
B = 'http://127.0.0.1:8888/'
def post(path, body):
    r = urllib.request.Request(B + path, json.dumps(body).encode(), {'Content-Type': 'application/json'})
    try:
        return json.loads(urllib.request.urlopen(r, timeout=120).read())
    except urllib.error.HTTPError as e:
        return {'ERROR': e.read().decode()[:300]}
def sql(q):
    return post('druid/v2/sql', {'query': q, 'resultFormat': 'object'})
docs = [
  ('k1', {'Name': 'Apple', 'MetaData': {'rank': 0, 'ripe': True, 'tag': 't0', 'n10': '10'}}),
  ('k2', {'Name': 'Banana', 'MetaData': {'rank': 10, 'ripe': False, 'tag': 't1', 'n10': 10}}),
  ('k3', {'Name': 'apple', 'MetaData': {'rank': 10.5, 'ripe': 'true', 'tag': 't3'}}),
  ('k4', {'Name': 'Dam_son%', 'MetaData': {}}),
]
rows = [{'ts': '2026-12-08T00:00:0%d.000Z' % i, 'k': k, 'v': json.dumps(d), 'd': '0', 's': 's%d' % i} for i, (k, d) in enumerate(docs)]
spec = {'type': 'index_parallel', 'spec': {'dataSchema': {'dataSource': 'probe', 'timestampSpec': {'column': 'ts', 'format': 'iso'},
  'dimensionsSpec': {'dimensions': ['k', 'v', 'd', 's']}, 'granularitySpec': {'segmentGranularity': 'day', 'queryGranularity': 'none', 'rollup': False}},
  'ioConfig': {'type': 'index_parallel', 'inputSource': {'type': 'inline', 'data': '\n'.join(json.dumps(r) for r in rows)}, 'inputFormat': {'type': 'json'}, 'appendToExisting': False},
  'tuningConfig': {'type': 'index_parallel', 'maxNumConcurrentSubTasks': 1}}}
task = post('druid/indexer/v1/task', spec)['task']
for _ in range(120):
    st = json.loads(urllib.request.urlopen(B + 'druid/indexer/v1/task/%s/status' % task).read())['status']['status']
    if st != 'RUNNING': break
    time.sleep(2)
print('ingest', st)
for _ in range(60):
    r = sql('SELECT COUNT(*) c FROM probe')
    if isinstance(r, list) and r and r[0]['c'] == 4: break
    time.sleep(2)
Q = {
 'name_eq': "SELECT k FROM probe WHERE JSON_VALUE(PARSE_JSON(v),'$.Name')='Apple'",
 'name_prefix': "SELECT k FROM probe WHERE JSON_VALUE(PARSE_JSON(v),'$.Name') LIKE 'App%'",
 'name_contains': "SELECT k FROM probe WHERE STRPOS(JSON_VALUE(PARSE_JSON(v),'$.Name'),'ple')>0",
 'name_underscore_literal': "SELECT k FROM probe WHERE JSON_VALUE(PARSE_JSON(v),'$.Name') LIKE 'Dam\_son\%%' ESCAPE '\'",
 'rank_bigint_eq10': "SELECT k FROM probe WHERE JSON_VALUE(PARSE_JSON(v),'$.MetaData.rank' RETURNING BIGINT)=10",
 'rank_raw_text_eq10': "SELECT k FROM probe WHERE JSON_VALUE(PARSE_JSON(v),'$.MetaData.rank')='10'",
 'n10_bigint': "SELECT k FROM probe WHERE JSON_VALUE(PARSE_JSON(v),'$.MetaData.n10' RETURNING BIGINT)=10",
 'ripe_true_text': "SELECT k FROM probe WHERE JSON_VALUE(PARSE_JSON(v),'$.MetaData.ripe')='true'",
 'json_query_scalar': "SELECT k, JSON_QUERY(PARSE_JSON(v),'$.MetaData.rank') q FROM probe",
 'q_string': "SELECT k, JSON_QUERY(PARSE_JSON(v),'$.MetaData.tag') q FROM probe",
 'q_bool': "SELECT k, JSON_QUERY(PARSE_JSON(v),'$.MetaData.ripe') q FROM probe",
 'q_n10': "SELECT k, JSON_QUERY(PARSE_JSON(v),'$.MetaData.n10') q FROM probe",
 'v_bool': "SELECT k, JSON_VALUE(PARSE_JSON(v),'$.MetaData.ripe') x FROM probe",
 'prefix_substring': "SELECT k FROM probe WHERE SUBSTRING(JSON_VALUE(PARSE_JSON(v),'$.Name'),1,3)='App'",
 'like_escape_simple': "SELECT k FROM probe WHERE JSON_VALUE(PARSE_JSON(v),'$.Name') LIKE 'Dam!_son!%' ESCAPE '!'",
 'typeof': "SELECT k, TYPEOF(JSON_VALUE(PARSE_JSON(v),'$.MetaData.rank' RETURNING BIGINT)) t FROM probe",
 'parse_json_type': "SELECT k, JSON_VALUE(PARSE_JSON(v),'$.MetaData.rank') x FROM probe",
 'latest_by_group': "SELECT k, v FROM (SELECT k, LATEST_BY(v,__time,8000) v FROM probe WHERE k IN ('k1','k2') GROUP BY k) WHERE JSON_VALUE(PARSE_JSON(v),'$.Name')='Apple'",
}
for name, q in Q.items():
    print('==', name); print(json.dumps(sql(q))[:400])
