#!/usr/bin/env bash
# The real WEB4 image with its Holochain conductor and the HoloNET sandbox beside it, on a disposable MongoDB. It shows that visitors can use
# everything, what the sandbox adds to WEB4's memory, and that WEB4 keeps answering when the conductor is killed, when the container runs out of
# memory, and when the sandbox is turned off. For a throwaway CI machine only.
#   qualify_holonet_web4.sh <WEB4 image> <folder with the HoloNET repository's sandbox/> [short|soak]
# short has every check, with fewer runs of 6 players and one sleep; soak has at least 96 runs and three sleeps.
set -euo pipefail
image=$1 harness=$2/sandbox/HoloNET.Sandbox.TestHarness
case ${3:-short} in short) least=16 most=48 steady=2 sleeps=1 ;; soak) least=96 most=160 steady=3 sleeps=3 ;; *) echo 'short or soak'; exit 2 ;; esac
root=$(cd "$(dirname "$0")/../.." && pwd)
base=http://127.0.0.1:8080
failed=0
fail() { echo "FAILED: $*"; failed=1; }
passed() { echo "PASSED: $*"; }

trap 'docker logs web4 > web4.log 2>&1 || true; docker rm -f web4 web4-mongo > /dev/null 2>&1 || true; docker volume rm web4-data > /dev/null 2>&1 || true; kill $(jobs -p) 2>/dev/null || true' EXIT
docker run -d --name web4-mongo --network host mongo:8.0.15 --replSet holonet --bind_ip 127.0.0.1 --port 27017 > /dev/null
until docker exec web4-mongo mongosh --quiet --eval 'rs.initiate({_id:"holonet",members:[{_id:0,host:"127.0.0.1:27017"}]})' 2> /dev/null; do sleep 1; [ $SECONDS -lt 120 ] || { echo 'MongoDB did not start'; exit 1; }; done
docker volume create web4-data > /dev/null
python3 "$root/Scripts/Sandbox/build_holonet_ci_dna.py" 'mongodb://127.0.0.1:27017/?replicaSet=holonet' > dna.json

start() { # whether the sandbox is on, the conductor's memory limit in MB (WEB4's default if not given)
  docker run -d --name web4 --network host --memory 3g --memory-swap 3g -v web4-data:/data -e PORT=8080 \
    -e OASIS_DNA_JSON="$(cat dna.json)" -e OASIS_SANDBOX_HOLONET="$1" ${2:+-e CQL_HOLOOASIS_LOCAL_DEMO__MemoryLimitMb=$2} \
    -e CQL_HOLOOASIS_LOCAL_DEMO__Enabled=true -e CQL_HOLOOASIS_LOCAL_DEMO__UseBootLoader=true \
    -e CQL_PUBLIC_READ_CATALOGUES_JSON='{"HoloOASIS":["6f1c7a52-0c1e-4a3b-9d55-0a1f5f1d0001","6f1c7a52-0c1e-4a3b-9d55-0a1f5f1d0002","6f1c7a52-0c1e-4a3b-9d55-0a1f5f1d0003"]}' \
    -e RAILWAY_ENVIRONMENT_ID=a31011a2-d047-4057-b5e8-57d52ebcfefe -e RAILWAY_SERVICE_ID=5123199a-43c4-4439-9921-e10e2aec7841 \
    "$image" > /dev/null
  for i in $(seq 1 180); do curl -sf -m 3 $base/api/health > /dev/null && { echo "WEB4 is healthy after about $i s"; return; }; sleep 1; done
  docker logs web4 2>&1 | tail -n 80; echo "WEB4 did not start"; exit 1
}
# Both read to the end: leaving a pipe early can fail the command before it, and that would end this script.
pid() { docker top web4 -eo pid,args | awk -v p="$1" 'index($0, p) && !/sh -c/ && !found {print $1; found = 1}'; }
memory() { echo "$(date +%T) $(docker top web4 -eo pid,rss,args | awk 'NR > 1 {n = /ONODE.WebAPI.dll/ && !/sh -c/ ? "WEB4" : /HoloNET.Sandbox.dll/ ? "sandbox" : /holochain/ ? "conductor" : "other"; m[n] += $2} END {for (n in m) printf "%s %d MiB  ", n, m[n] / 1024}')"; }
group() { sudo find /sys/fs/cgroup -type d -name "*$(docker inspect -f '{{.Id}}' web4)*" -print -quit; }
conductor_mb() { awk '/^RssAnon/ {print int($2 / 1024)}' /proc/$(pid holochain)/status; }
# WEB4's own answers, once a second, the whole time.
watch() { while true; do curl -s -o /dev/null -m 10 -w '%{http_code} %{time_total}\n' $base/api/health || true; sleep 1; done; }
health() { # what, file
  local n bad; n=$(wc -l < "$2"); bad=$(grep -vc '^200 ' "$2" || true)
  at() { awk '{print int($2 * 1000)}' "$2" | sort -n | sed -n "$(( n * $1 / 100 + 1 > n ? n : n * $1 / 100 + 1 ))p"; }
  echo "WEB4 health $1: $n checks, $bad not 200, median $(at 50 "$2") ms, p95 $(at 95 "$2") ms, worst $(at 100 "$2") ms"
  [ "$bad" = 0 ] || grep -v '^200 ' "$2" | sort | uniq -c | head -5
  [ "$n" -gt 0 ] && [ "$bad" = 0 ]
}

asleep() { [ -z "$(pid holochain)" ] && [ -z "$(pid HoloNET.Sandbox.dll)" ]; }
start true
web4=$(pid ONODE.WebAPI.dll)
for i in 1 2 3; do curl -s -m 10 $base/api/sandbox/holonet/status; echo; done
asleep && passed "nothing from Holochain runs before the first visitor, and asking for the status starts nothing" || fail "a Holochain process runs already"
(watch > idle.txt) & watcher=$!; sleep 60; kill $watcher; memory; health "before any visitor" idle.txt || fail "health before any visitor"

(watch > busy.txt) & watcher=$!
# The other sidecars need their own private data to start, so this holds what all 12 of them used together when it was measured (670 MB,
# Docs/WIP/Release and Status/WEB4_MEMORY_STATUS.md). It is a stand-in, and more than the few that normally run at once.
docker exec -d web4 node -e 'const held = Buffer.alloc(670 * 1024 * 1024, 1); setInterval(() => held[0]++, 1e6)'
sleep 5; memory; stat=$(group)/memory.stat
(while true; do awk '/^anon / {print int($2 / 1048576)}' "$stat"; sleep 1; done > total.txt) & totals=$!
dotnet run -c Release --project "$harness" -- $base 2 && passed "two visitors used everything" || { fail "two visitors at once, so nothing after this would show anything"; exit 1; }
memory
(while true; do memory; sleep 20; done) & sampler=$!
first=$(pid holochain); last=0; flat=0; runs=0
while { [ $flat -lt $steady ] || [ $runs -lt $least ]; } && [ $runs -lt $most ]; do      # until enough blocks in a row add less than 2% each
  dotnet run --no-build -c Release --project "$harness" -- $base 2 4 || fail "repeated runs"
  runs=$(( runs + 8 )); now=$(conductor_mb || true); now=${now:-0}; echo "conductor after $runs runs of 6 players: $now MiB"
  [ "$now" -gt 0 ] && [ $(( now * 100 )) -le $(( last * 102 )) ] && flat=$(( flat + 1 )) || flat=0
  last=$now
done
[ $flat -ge $steady ] && passed "the conductor's memory is flat after $runs runs, at $last MiB" || fail "the conductor's memory still grows after $runs runs"
[ "$(pid holochain)" = "$first" ] && passed "one conductor did all of it, under its limit" || fail "the conductor was replaced, so its limit is too low"
sleep 60; kill $sampler $watcher $totals; memory
peak=$(sort -n total.txt | tail -1)
echo "TOTAL PEAK: $peak MiB of 3072 for WEB4, 670 MB for the other sidecars, the conductor and the sandbox (highest with the file cache: $(( $(cat "$(group)/memory.peak") / 1048576 )) MiB)"
[ "$peak" -lt 2560 ] && passed "at least 512 MiB to spare" || fail "less than 512 MiB to spare"
grep -q '^oom_kill 0' "$(group)/memory.events" && passed "nothing was stopped for memory" || fail "Linux stopped something for memory"
health "with visitors" busy.txt && passed "WEB4 answered all the time" || fail "WEB4 health with visitors"

echo "--- it goes to sleep and wakes up (the shortest idle time, 2 minutes, instead of 10)"
for cycle in $(seq 1 $sleeps); do
  began=$(date +%s)
  until asleep || [ $(( $(date +%s) - began )) -gt 420 ]; do curl -s -o /dev/null -m 10 $base/api/sandbox/holonet/status || true; sleep 5; done
  asleep && passed "asleep after $(( $(date +%s) - began )) s, although the status was asked for the whole time" || fail "it did not go to sleep"
  sleep 10; memory
  began=$(date +%s)
  dotnet run --no-build -c Release --project "$harness" -- $base 2 1 && passed "two visitors arrived together and both were served, $(( $(date +%s) - began )) s with the start" || fail "waking up, cycle $cycle"
  [ "$(docker top web4 -eo pid,comm | grep -c ' holochain$')" = 1 ] && passed "one conductor" || { fail "not exactly one conductor"; docker top web4 -eo pid,comm; }
  memory
done

echo "--- the conductor is killed"
(watch > crash.txt) & watcher=$!
sudo kill -9 "$(pid holochain)"; sleep 5
began=$(date +%s); recovered=
for i in $(seq 1 12); do
  if dotnet run --no-build -c Release --project "$harness" -- $base 1 1; then recovered=$(( $(date +%s) - began )); break; fi; sleep 10
done
[ -n "$recovered" ] && passed "a visitor could use it again after $recovered s" || fail "the sandbox did not come back"
kill $watcher; health "after the conductor was killed" crash.txt && passed "WEB4 kept answering" || fail "WEB4 health after the kill"
[ "$(pid ONODE.WebAPI.dll)" = "$web4" ] && passed "WEB4 is the same process" || fail "WEB4 restarted"

echo "--- the container runs out of memory"
memory
conductor=$(pid holochain)
echo "memory scores: WEB4 $(cat /proc/$web4/oom_score_adj), conductor $(cat /proc/$conductor/oom_score_adj), sandbox $(cat /proc/$(pid HoloNET.Sandbox.dll)/oom_score_adj)"
group=$(group)
# Run out of memory the way a real container does: a process asks for more than the limit allows. Lowering the limit below what is
# already in use is not that: the kernel then kills in a loop in the process that wrote the limit, without waiting for its first
# victims to free their memory, and so stops everything (run 48209753674: the conductor and the sandbox, then WEB4 and the host).
current=$(cat "$group/memory.current")
limit=$(( current + 314572800 ))     # 300 MiB more than in use
(watch > oom.txt) & watcher=$!
echo "in use $(( current / 1048576 )) MiB, limit set to $(( limit / 1048576 )) MiB, then a process in the container asks for 1,200 MiB"
sudo dmesg -C; docker update --memory $limit --memory-swap $limit web4 > /dev/null
# tail keeps a line in memory until it ends, and /dev/zero has no line ends, so this holds 1,200 MiB of anonymous memory.
docker exec web4 sh -c 'head -c 1258291200 /dev/zero | tail -n 1 > /dev/null' || echo "the allocating process ended with an error"
sleep 10
docker inspect -f 'container {{.State.Status}}, OOMKilled {{.State.OOMKilled}}, exit code {{.State.ExitCode}}' web4 || true
sudo dmesg | grep -i -E 'killed process|invoked oom-killer' || true; memory || true
[ -f "$group/memory.events" ] || fail "the container itself was stopped, not only the conductor"
cat "$group/memory.events"
docker update --memory 3g --memory-swap 3g web4 > /dev/null
grep -q '^oom_kill [1-9]' "$group/memory.events" && passed "Linux stopped something for memory" || fail "nothing was stopped, so this showed nothing"
[ -d /proc/$conductor ] && fail "the conductor was not what Linux stopped" || passed "the conductor was stopped first"
[ "$(pid ONODE.WebAPI.dll)" = "$web4" ] && passed "WEB4 is the same process" || fail "WEB4 was stopped"
kill $watcher; health "out of memory" oom.txt && passed "WEB4 kept answering" || fail "WEB4 health out of memory"
recovered=
for i in $(seq 1 12); do if dotnet run --no-build -c Release --project "$harness" -- $base 1 1; then recovered=yes; break; fi; sleep 10; done
[ -n "$recovered" ] && passed "a visitor could use it again" || fail "the sandbox did not come back"

echo "--- it is turned off"
docker stop -t 60 web4 > /dev/null; docker logs web4 > web4-on.log 2>&1; docker inspect -f 'exit code {{.State.ExitCode}}' web4
grep -q 'SIDECAR stop name=HoloNETSandbox reason=shutdown' web4-on.log && passed "the sandbox was stopped with WEB4" || fail "no clean stop in the log"
grep "Sandbox clean-up" web4-on.log | tail -n 5 || true
docker rm web4 > /dev/null; start false
curl -s -m 10 -w ' HTTP %{http_code}\n' $base/api/sandbox/holonet/status | tee off.txt
grep -q 'not enabled.* HTTP 404' off.txt && passed "it says it is not enabled" || fail "the answer when it is off"
[ -z "$(pid HoloNET.Sandbox.dll)" ] && passed "no sandbox process" || fail "the sandbox is still running"
grep 'SIDECAR' web4-on.log | tail -n 40 || true

echo "--- the conductor goes over its own limit (set to 500 MB here)"
docker rm -f web4 > /dev/null; start true 500
web4=$(pid ONODE.WebAPI.dll)
(watch > cap.txt) & watcher=$!
dotnet run --no-build -c Release --project "$harness" -- $base 1 1 || echo "that visitor's run was cut short, as expected"
for i in $(seq 1 30); do docker logs web4 2>&1 | grep 'over its limit' && break; sleep 1; done
docker logs web4 2>&1 | grep 'over its limit of 500 MB' > /dev/null && passed "the conductor was stopped at its limit" || fail "the limit did nothing"
token=$(curl -sf -X POST $base/api/sandbox/session | jq -r .result.jwtToken); recovered=
for i in $(seq 1 12); do answer=$(curl -s -m 120 -w ' HTTP %{http_code}' -H "Authorization: Bearer $token" $base/api/sandbox/holonet/data) || true; echo "attempt $i: ${answer:0:400}"; [[ "$answer" == *"HTTP 200" ]] && { recovered=yes; break; }; sleep 5; done
[ -n "$recovered" ] && passed "the next visitor got a fresh one" || { fail "it did not come back"; docker logs web4 2>&1 | grep -E 'SIDECAR|HoloOASIS|HoloNET|conductor|relay|Unhandled|Exception' | tail -n 80 | cut -c1-300 || true; }
kill $watcher; health "at the conductor's limit" cap.txt && passed "WEB4 kept answering" || fail "WEB4 health at the limit"
[ "$(pid ONODE.WebAPI.dll)" = "$web4" ] && passed "WEB4 is the same process" || fail "WEB4 restarted"
exit $failed
