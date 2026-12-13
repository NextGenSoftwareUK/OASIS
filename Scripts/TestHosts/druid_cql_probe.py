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
J = "PARSE_JSON(v)"
Q = {
 'tjs_rank': "SELECT k, TO_JSON_STRING(JSON_QUERY(%s,'$.MetaData.rank')) x FROM probe" % J,
 'tjs_like_quote': "SELECT k FROM probe WHERE TO_JSON_STRING(JSON_QUERY(%s,'$.MetaData.tag')) LIKE '\"%%'" % J,
 'tjs_regexp_long': "SELECT k FROM probe WHERE REGEXP_LIKE(TO_JSON_STRING(JSON_QUERY(%s,'$.MetaData.rank')),'^-?[0-9]{1,18}$')" % J,
 'tjs_bool': "SELECT k FROM probe WHERE TO_JSON_STRING(JSON_QUERY(%s,'$.MetaData.ripe'))='true'" % J,
 'tjs_missing': "SELECT k, TO_JSON_STRING(JSON_QUERY(%s,'$.MetaData.nope')) x FROM probe" % J,
 'tjs_parent_like': "SELECT k FROM probe WHERE TO_JSON_STRING(JSON_QUERY(%s,'$.MetaData')) LIKE '{%%'" % J,
 'tjs_n10_string': "SELECT k FROM probe WHERE TO_JSON_STRING(JSON_QUERY(%s,'$.MetaData.n10')) LIKE '\"%%'" % J,
 'json_value_ret_varchar': "SELECT k, JSON_VALUE(%s,'$.MetaData.n10' RETURNING VARCHAR) x FROM probe" % J,
}
for name, q in Q.items():
    print('==', name); print(json.dumps(sql(q))[:400])
