#!/usr/bin/env bash
# AgArmor · macOS Installer (darwin port originally contributed by Oyetomi)
# Flow: preflight -> backup -> quit Antigravity -> layered install -> ad-hoc codesign -> launchd proxy -> start & verify
set -u

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
KIT="$(cd "$SCRIPT_DIR/../.." && pwd)"
CLI="$KIT/bin/agarmor.mjs"
PLIST_LABEL="com.agarmor.divert"
PLIST_PATH="$HOME/Library/LaunchAgents/$PLIST_LABEL.plist"
PORT=50100

fail() {
  echo ""
  echo "[ERROR] $1"
  [ -n "${2:-}" ] && echo "        $2"
  echo ""
  exit 1
}

sign_bundle() {
  codesign --force --sign - "$BUNDLE/Contents/Resources/bin/language_server" 2>/dev/null || return 1
  codesign --force --deep --sign - "$BUNDLE" 2>/dev/null || return 1
}

echo "=============================================="
echo "  AgArmor v2.2.0 · macOS Installer"
echo "  https://github.com/BlackPure/AgArmor"
echo "=============================================="
echo ""

NODE_BIN="$(command -v node || true)"
[ -n "$NODE_BIN" ] || fail "Node.js 20+ was not found." "Install Node.js 20+ from https://nodejs.org or via Homebrew and retry."
MAJOR="$("$NODE_BIN" -e "process.stdout.write(process.versions.node.split('.')[0])" 2>/dev/null)"
[ "${MAJOR:-0}" -ge 20 ] || fail "Node.js is too old: $("$NODE_BIN" -v)" "Node.js 20+ is required."
[ -f "$CLI" ] || fail "Incomplete installation: missing $CLI" "Re-clone the complete AgArmor repository."

BUNDLE=""
for c in "/Applications/Antigravity.app" "$HOME/Applications/Antigravity.app"; do
  [ -d "$c/Contents/Resources" ] && BUNDLE="$c" && break
done
[ -n "$BUNDLE" ] || fail "Antigravity.app was not found." "Install Antigravity and launch it once before running this script."
echo "[*] Found $BUNDLE"
"$NODE_BIN" "$CLI" host probe || fail "Host probe failed." "Make sure Antigravity has been launched at least once."

TS="$(date +%Y%m%d-%H%M%S)"
BK="$KIT/state/pre-install-$TS"
mkdir -p "$BK"
for f in "$HOME/.gemini/config/config.json" "$HOME/.gemini/config/AGENTS.md" \
         "$HOME/.gemini/config/hooks.json" "$HOME/.gemini/hooks.json" "$HOME/.agents/hooks.json"; do
  [ -e "$f" ] && cp -p "$f" "$BK/$(echo "${f#$HOME/}" | tr '/' '_')"
done
echo "[*] Pre-install backup saved to $BK"

quit_app() {
  osascript -e 'tell application "Antigravity" to quit' >/dev/null 2>&1 || true
  for _ in $(seq 1 12); do pgrep -x Antigravity >/dev/null 2>&1 || return 0; sleep 1; done
  pkill -x Antigravity >/dev/null 2>&1 || true
  pkill -x language_server >/dev/null 2>&1 || true
  for _ in $(seq 1 5); do pgrep -x Antigravity >/dev/null 2>&1 || return 0; sleep 1; done
  return 1
}
if pgrep -x Antigravity >/dev/null 2>&1; then
  echo ""
  echo "[*] Quitting running Antigravity instance before patching app.asar / language_server"
  quit_app || fail "Could not quit Antigravity automatically." "Quit Antigravity completely (Cmd+Q) and retry."
fi

echo ""
echo "[*] Applying AgArmor layers (baseline, rules, hooks, ASAR routing, badge, binary, update freeze)"
"$NODE_BIN" "$CLI" install --apply --force || fail "One or more layers failed to apply (see output above)." "Re-run this script; already aligned layers are skipped automatically."

echo "[*] Ad-hoc codesigning $BUNDLE"
sign_bundle || fail "Codesign failed; Antigravity will not launch unsigned." "Run manually: codesign --force --sign - \"$BUNDLE/Contents/Resources/bin/language_server\" && codesign --force --deep --sign - \"$BUNDLE\""

# Install may have shifted divert.port if 50100 was occupied; read the active port back from config.
PORT="$("$NODE_BIN" -e "const fs=require('fs');try{const c=JSON.parse(fs.readFileSync(process.argv[1],'utf8').replace(/^\uFEFF/,''));console.log(c?.divert?.port||50100)}catch{console.log(50100)}" "$KIT/agarmor.config.json" 2>/dev/null || echo 50100)"
echo "[*] Registering launchd LaunchAgent for local proxy on 127.0.0.1:$PORT"
"$NODE_BIN" "$CLI" divert stop >/dev/null 2>&1 || true
mkdir -p "$KIT/logs" "$HOME/Library/LaunchAgents"
cat > "$PLIST_PATH" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>Label</key><string>$PLIST_LABEL</string>
  <key>ProgramArguments</key>
  <array>
    <string>$NODE_BIN</string>
    <string>$KIT/bin/agarmor.mjs</string>
    <string>divert</string>
    <string>run</string>
    <string>--port=$PORT</string>
  </array>
  <key>WorkingDirectory</key><string>$KIT</string>
  <key>RunAtLoad</key><true/>
  <key>KeepAlive</key><true/>
  <key>ThrottleInterval</key><integer>5</integer>
  <key>StandardOutPath</key><string>$KIT/logs/launchd-out.log</string>
  <key>StandardErrorPath</key><string>$KIT/logs/launchd-err.log</string>
  <key>EnvironmentVariables</key>
  <dict><key>PATH</key><string>/opt/homebrew/bin:/usr/local/bin:/usr/bin:/bin:/usr/sbin:/sbin</string></dict>
</dict>
</plist>
PLIST

UID_NOW="$(id -u)"
launchctl bootout "gui/$UID_NOW/$PLIST_LABEL" >/dev/null 2>&1 || true
for _ in $(seq 1 10); do launchctl list 2>/dev/null | grep -q "$PLIST_LABEL" || break; sleep 0.5; done
BOOT_OK=""
for _ in 1 2 3; do
  launchctl bootstrap "gui/$UID_NOW" "$PLIST_PATH" >/dev/null 2>&1 && BOOT_OK=1 && break
  launchctl list 2>/dev/null | grep -q "$PLIST_LABEL" && BOOT_OK=1 && break
  sleep 1
done
[ -n "$BOOT_OK" ] || fail "launchctl bootstrap failed." "Check $KIT/logs/launchd-err.log or run ./scripts/mac/start-proxy.sh manually."
launchctl kickstart -k "gui/$UID_NOW/$PLIST_LABEL" >/dev/null 2>&1 || true

ALIVE=""
for _ in $(seq 1 20); do
  curl -fsS "http://127.0.0.1:$PORT/__agarmor_alive" >/dev/null 2>&1 && ALIVE=1 && break
  sleep 0.5
done
if [ -z "$ALIVE" ]; then
  echo ""
  echo "[!] Local proxy did not answer; rolling back app.asar to keep sign-in working"
  "$NODE_BIN" "$CLI" rollback --layer=ide >/dev/null 2>&1 || true
  sign_bundle >/dev/null 2>&1 || true
  fail "Local proxy failed to start; ASAR routing was reverted." "Inspect logs/divert.log and logs/launchd-err.log, or run ./scripts/mac/uninstall.sh."
fi
echo "[*] Local proxy running on 127.0.0.1:${PORT} (launchd)"

echo ""
echo "[*] Starting Antigravity and running verification"
"$NODE_BIN" "$CLI" app start --cdp=9222 >/dev/null 2>&1 || true
sleep 15

"$NODE_BIN" "$CLI" verify
VCODE=$?

BCODE=1
if [ "$VCODE" -eq 0 ]; then
  echo "[*] Checking sidebar badge"
  for _ in 1 2; do
    "$NODE_BIN" "$CLI" badge check && BCODE=0 && break
    sleep 8
  done
fi

echo ""
if [ "$VCODE" -eq 0 ]; then
  echo "[OK] AgArmor installed and verified on macOS."
  echo "     Open a fresh (+ New Conversation) chat in Antigravity."
  [ "$BCODE" -ne 0 ] && echo "     (Note: UI badge probe timed out while UI was initializing; re-run 'node bin/agarmor.mjs verify' later.)"
  exit 0
fi

echo "[!] Setup finished with verification warnings (see output above)."
echo "    Quit Antigravity completely (Cmd+Q) and re-run this script, or run ./scripts/mac/uninstall.sh to revert."
exit 1
