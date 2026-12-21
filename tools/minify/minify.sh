#!/usr/bin/env bash
# AB-30: regenerate every .min.css/.min.js from source. Run before
# packaging a deploy; never hand-edit a .min file.
# Usage: tools/minify/minify.sh [--check]
#   --check fails (exit 1) when any source is newer than its .min file.
set -euo pipefail
cd "$(dirname "$0")/../.."

CSS_PAIRS=("wwwroot/css/site.css")
JS_PAIRS=(
  "wwwroot/js/i18n.js"
  "wwwroot/js/nav.js"
  "wwwroot/js/site.js"
  "wwwroot/js/bill-checker.js"
  "wwwroot/js/bill-reminder.js"
  "wwwroot/js/assistant.js"
  "wwwroot/js/assistant-widget.js"
)

if [[ "${1:-}" == "--check" ]]; then
  stale=0
  for src in "${CSS_PAIRS[@]}" "${JS_PAIRS[@]}"; do
    min="${src%.*}.min.${src##*.}"
    if [[ ! -f "$min" || "$src" -nt "$min" ]]; then
      echo "STALE: $min (source $src is newer)"
      stale=1
    fi
  done
  exit $stale
fi

for src in "${CSS_PAIRS[@]}"; do
  min="${src%.*}.min.${src##*.}"
  npx --yes clean-css-cli@5.6.3 -o "$min" "$src"
  echo "minified $src -> $min"
done
for src in "${JS_PAIRS[@]}"; do
  min="${src%.*}.min.${src##*.}"
  npx --yes terser@5.51.4 "$src" -c -m -o "$min"
  echo "minified $src -> $min"
done
