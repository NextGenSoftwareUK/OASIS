#!/usr/bin/env python3
"""Provision the canonical stores that SolrOASIS, ChromaOASIS and MilvusOASIS expect but deliberately never create."""
import json
import urllib.parse
import urllib.request

STORES = ('oasis_avatars', 'oasis_avatar_details', 'oasis_holons')
SOLR = 'http://localhost:8983/solr'
CHROMA = 'http://localhost:8000/api/v2/tenants/default_tenant/databases/default_database/collections'
CHROMA_SCHEMA = {'cosmic_storage_schema': 'chroma-doc-v1', 'cosmic_embedding_dimension': 1}


def post(url, body):
    request = urllib.request.Request(url, json.dumps(body).encode(), {'Content-Type': 'application/json'})
    with urllib.request.urlopen(request, timeout=60) as response:
        return response.read()


def field(name, kind, indexed, stored, doc_values):
    return {'name': name, 'type': kind, 'indexed': indexed, 'stored': stored, 'docValues': doc_values, 'multiValued': False}


def solr(core):
    url = '%s/%s/schema' % (SOLR, core)
    with urllib.request.urlopen(url + '/fields', timeout=60) as response:
        existing = {f['name'] for f in json.load(response)['fields']}
    fields = [field(n, 'string', True, True, False) for n in ('id', 'name', 'username', 'email', 'parentHolonId')]
    fields += [field('data_json', 'string', False, True, False), field('holonType', 'pint', True, True, False),
               field('isDeleted', 'boolean', True, True, False), field('_version_', 'plong', False, False, True)]
    for definition in fields:
        verb = 'replace-field' if definition['name'] in existing else 'add-field'
        post(url, {verb: definition})


MILVUS = 'http://localhost:19530/v2/vectordb/collections/create'
# The fields the Milvus storage verification provisions.
MILVUS_FIELDS = [{'fieldName': 'id', 'dataType': 'VarChar', 'isPrimary': True, 'elementTypeParams': {'max_length': '64'}}] + [
    {'fieldName': name, 'dataType': 'VarChar', 'elementTypeParams': {'max_length': length}}
    for name, length in (('doc', '65535'), ('username', '512'), ('email', '512'), ('parent_holon_id', '64'))
] + [{'fieldName': 'vector', 'dataType': 'FloatVector', 'elementTypeParams': {'dim': '2'}}]


def milvus(collection):
    reply = json.loads(post(MILVUS, {'collectionName': collection, 'params': {'consistencyLevel': 'Strong'},
                                      'schema': {'autoId': False, 'enableDynamicField': False, 'fields': MILVUS_FIELDS},
                                      'indexParams': [{'fieldName': 'vector', 'indexName': 'vector_idx', 'metricType': 'L2',
                                                       'params': {'index_type': 'FLAT'}}]}))
    if reply.get('code') != 0:
        raise RuntimeError(reply)


def questdb(table):
    # The table shape the QuestDB verification provisions.
    statement = ('CREATE TABLE %s (id SYMBOL, data VARCHAR, ts TIMESTAMP) TIMESTAMP(ts) '
                 'PARTITION BY DAY WAL DEDUP UPSERT KEYS(ts, id)' % table)
    url = 'http://localhost:19000/exec?' + urllib.parse.urlencode({'query': statement})
    with urllib.request.urlopen(url, timeout=60) as response:
        if json.load(response).get('ddl') != 'OK':
            raise RuntimeError('table not created')


for store in STORES:
    try:
        questdb(store)
    except Exception as error:
        print('::warning::questdb table %s not provisioned: %s' % (store, error))


for store in STORES:
    try:
        milvus(store)
    except Exception as error:
        print('::warning::milvus store %s not provisioned: %s' % (store, error))
    for provision, name in ((lambda: solr(store), 'solr'), (lambda: post(CHROMA, {'name': store, 'metadata': CHROMA_SCHEMA}), 'chroma')):
        try:
            provision()
        except Exception as error:  # a backend that failed to start must not stop the other harnesses
            print('::warning::%s store %s not provisioned: %s' % (name, store, error))
