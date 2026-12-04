#!/bin/bash
B=$(dirname "$(readlink -f "$0")")
AC="node $B/fastify/node_modules/autocannon/autocannon.js"
bench(){ name=$1; port=$2; shift 2
  for round in 1 2 3; do
  s=$(date +%s%N); "$@" >/dev/null 2>&1 & pid=$!
  until curl -sf http://127.0.0.1:$port/json >/dev/null; do sleep 0.005; done
  e=$(date +%s%N); start_ms=$(( (e-s)/1000000 ))
  sleep 1; idle=$(ps -o rss= -p $pid)
  if [ $round = 1 ]; then
    $AC -c 100 -d 5 http://127.0.0.1:$port/json >/dev/null 2>&1  # warmup
    out=$($AC -j -c 100 -d 10 http://127.0.0.1:$port/json 2>/dev/null)
    rps=$(echo "$out" | node -e "let d='';process.stdin.on('data',c=>d+=c).on('end',()=>{const j=JSON.parse(d);console.log(Math.round(j.requests.average), j.latency.p50, j.latency.p99, j.errors)})")
    load=$(ps -o rss= -p $pid)
  else rps="-"; load="-"; fi
  echo "$name round=$round startup_ms=$start_ms idle_rss_kb=$idle rps_p50_p99_err=[$rps] rss_after_load_kb=$load"
  kill $pid; wait $pid 2>/dev/null
  done
}
bench aspnetcore 5101 dotnet $B/dotnet/out/Hello.dll
bench fastify 5102 node $B/fastify/server.mjs
bench go-nethttp 5103 $B/go/hello
