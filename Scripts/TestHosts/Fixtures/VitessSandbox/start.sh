#!/usr/bin/env bash
set -euo pipefail

ctl() {
    vtctldclient --server=127.0.0.1:15999 --action-timeout=15s "$@"
}
tablet=zone1-0000000100

vtctld --topo-implementation=etcd2 --topo-global-server-address=vitess-topo:2379 \
    --topo-global-root=/vitess/global --service-map=grpc-vtctld --port=15000 --grpc-port=15999 &
controller=$!
for ((attempt = 0; attempt < 45; attempt++)); do
    if ctl AddCellInfo --root=/vitess/zone1 --server-address=vitess-topo:2379 zone1; then break; fi
    kill -0 "$controller"
    if ((attempt == 44)); then exit 1; fi
    sleep 1
done
ctl CreateKeyspace --durability-policy=none oasis
mysqlctl --tablet-uid=100 --mysql-port=17100 init

vttablet --topo-implementation=etcd2 --topo-global-server-address=vitess-topo:2379 \
    --topo-global-root=/vitess/global --tablet-path="$tablet" --tablet-hostname=127.0.0.1 \
    --init-keyspace=oasis --init-shard=0 --init-tablet-type=replica --port=15100 --grpc-port=16100 \
    --service-map=grpc-queryservice,grpc-tabletmanager --enforce-tableacl-config \
    --queryserver-config-strict-table-acl --table-acl-config=/owned/acl.json &
tablet_pid=$!
for ((attempt = 0; attempt < 45; attempt++)); do
    if ctl PingTablet "$tablet"; then break; fi
    kill -0 "$tablet_pid"
    if ((attempt == 44)); then exit 1; fi
    sleep 1
done
ctl InitShardPrimary --force oasis/0 "$tablet"
mysql --socket="$VTDATAROOT/vt_0000000100/mysql.sock" --user=vt_dba --database=vt_oasis < /owned/seed.sql
ctl ReloadSchema "$tablet"
ctl ApplyVSchema --vschema-file=/owned/vschema.json oasis

exec vtgate --topo-implementation=etcd2 --topo-global-server-address=vitess-topo:2379 \
    --topo-global-root=/vitess/global --port=15001 --grpc-port=15991 --cell=zone1 --cells-to-watch=zone1 \
    --tablet-types-to-wait=PRIMARY --service-map=grpc-vtgateservice --mysql-server-port=15306 \
    --mysql-server-bind-address=0.0.0.0 --mysql-auth-server-impl=static \
    --mysql-auth-server-static-file=/owned/users.json --mysql-server-require-secure-transport \
    --mysql-server-ssl-cert=/owned/server.pem --mysql-server-ssl-key=/owned/server.key
