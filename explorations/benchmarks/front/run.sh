#!/bin/bash
set -e
cd "$(dirname "$0")"
for t in svelte-ts react-ts vue-ts vanilla-ts; do
  [ -d app-$t ] || npx -y create-vite@9.4.0 app-$t --template $t --no-interactive >/dev/null 2>&1 || npx -y create-vite@9.4.0 app-$t --template $t >/dev/null 2>&1 </dev/null
  (cd app-$t && npm install --silent >/dev/null 2>&1)
done
echo "template,run,build_s"
for t in svelte-ts react-ts vue-ts vanilla-ts; do
  cd app-$t
  npx vite build >/dev/null 2>&1  # warm
  for i in 1 2 3 4 5; do
    s=$(date +%s.%N); npx vite build >/dev/null 2>&1; e=$(date +%s.%N)
    echo "$t,$i,$(echo "$e - $s" | bc)"
  done
  cd ..
done
echo "SIZES"
for t in svelte-ts react-ts vue-ts vanilla-ts; do
  for f in app-$t/dist/assets/*.js; do
    raw=$(stat -c %s $f); gz=$(gzip -9 -c $f | wc -c); br=$(brotli -c $f 2>/dev/null | wc -c || echo NA)
    echo "$t,$(basename $f),$raw,$gz,$br"
  done
  echo "$t deps: $(cd app-$t && npm ls --all --parseable 2>/dev/null | wc -l) packages; node_modules $(du -sh app-$t/node_modules | cut -f1)"
  (cd app-$t && node -e "const p=require('./package.json');console.log(JSON.stringify({...p.dependencies,...p.devDependencies}))")
done
