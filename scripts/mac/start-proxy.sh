#!/usr/bin/env bash
# AgArmor · macOS silent proxy watchdog (manual fallback outside launchd)
set -u

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
KIT="$(cd "$SCRIPT_DIR/../.." && pwd)"
CLI="$KIT/bin/agarmor.mjs"

NODE_BIN="$(command -v node || true)"
[ -n "$NODE_BIN" ] && [ -f "$CLI" ] || exit 0

ST="$("$NODE_BIN" "$CLI" divert status --json 2>/dev/null || true)"
case "$ST" in
  *'"listening": true'*|*'"listening":true'*) exit 0 ;;
esac

mkdir -p "$KIT/logs"
echo "$(date '+%Y-%m-%dT%H:%M:%S') proxy down, starting divert" >>"$KIT/logs/autostart.log"
"$NODE_BIN" "$CLI" divert start >>"$KIT/logs/autostart.log" 2>&1
