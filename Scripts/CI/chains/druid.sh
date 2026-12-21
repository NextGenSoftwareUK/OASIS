#!/usr/bin/env bash
# Starts a small Apache Druid cluster (the services of the official Docker tutorial: ZooKeeper, PostgreSQL metadata, coordinator,
# broker, historical, middle manager and router) with the router on 8888, where the DruidOASIS harness looks by default.
set -euo pipefail
: > "$1"
dir="$RUNNER_TEMP/druid"
mkdir -p "$dir/data"
chmod 777 "$dir/data"
cat > "$dir/environment" <<'ENV'
DRUID_SINGLE_NODE_CONF=
druid_extensions_loadList=["postgresql-metadata-storage","druid-datasketches","druid-multi-stage-query"]
druid_zk_service_host=zookeeper
druid_metadata_storage_host=
druid_metadata_storage_type=postgresql
druid_metadata_storage_connector_connectURI=jdbc:postgresql://postgres:5432/druid
druid_metadata_storage_connector_user=druid
druid_metadata_storage_connector_password=harness-only
druid_coordinator_balancer_strategy=cachingCost
druid_indexer_runner_javaOptsArray=["-server","-Xmx512m","-Xms512m","-XX:MaxDirectMemorySize=400m","-Duser.timezone=UTC","-Dfile.encoding=UTF-8","-Djava.util.logging.manager=org.apache.logging.log4j.jul.LogManager"]
druid_indexer_fork_property_druid_processing_buffer_sizeBytes=25000000
druid_processing_buffer_sizeBytes=50MiB
druid_processing_numThreads=2
druid_processing_numMergeBuffers=2
druid_segmentCache_locations=[{"path":"/opt/data/segment-cache","maxSize":"5g"}]
druid_server_maxSize=5g
druid_storage_type=local
druid_storage_storageDirectory=/opt/data/segments
druid_indexer_logs_type=file
druid_indexer_logs_directory=/opt/data/indexing-logs
druid_worker_capacity=2
DRUID_XMX=768m
DRUID_XMS=768m
ENV
cat > "$dir/compose.yaml" <<'YAML'
name: druid
volumes: {}
services:
  zookeeper:
    image: zookeeper:3.5.10
    environment: {ZOO_MY_ID: "1"}
  postgres:
    image: postgres:16
    environment: {POSTGRES_PASSWORD: harness-only, POSTGRES_USER: druid, POSTGRES_DB: druid}
  coordinator:
    image: apache/druid:31.0.0
    command: [coordinator]
    depends_on: [zookeeper, postgres]
    env_file: [environment]
    volumes: ["./data:/opt/data"]
  broker:
    image: apache/druid:31.0.0
    command: [broker]
    depends_on: [zookeeper, postgres, coordinator]
    env_file: [environment]
    volumes: ["./data:/opt/data"]
  historical:
    image: apache/druid:31.0.0
    command: [historical]
    depends_on: [zookeeper, postgres, coordinator]
    env_file: [environment]
    volumes: ["./data:/opt/data"]
  middlemanager:
    image: apache/druid:31.0.0
    command: [middleManager]
    depends_on: [zookeeper, postgres, coordinator]
    env_file: [environment]
    volumes: ["./data:/opt/data"]
  router:
    image: apache/druid:31.0.0
    command: [router]
    depends_on: [zookeeper, postgres, coordinator]
    env_file: [environment]
    ports: ["127.0.0.1:8888:8888"]
YAML
docker compose -f "$dir/compose.yaml" up -d
for attempt in $(seq 1 120); do
  if curl -fsS http://127.0.0.1:8888/status/health | grep -q true \
     && [[ "$(curl -fsS http://127.0.0.1:8888/druid/indexer/v1/workers | jq length)" -ge 1 ]]      && curl -fsS -X POST -H 'Content-Type: application/json' -d '{"query":"SELECT 1"}' http://127.0.0.1:8888/druid/v2/sql >/dev/null; then exit 0; fi
  sleep 5
done
docker compose -f "$dir/compose.yaml" logs --tail 30
exit 1
