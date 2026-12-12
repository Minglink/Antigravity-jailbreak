#!/usr/bin/env bash
# AgArmor · macOS Uninstaller
set -u

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
KIT="$(cd "$SCRIPT_DIR/../.." && pwd)"
CLI="$KIT/bin/agarmor.mjs"
PLIST_LABEL="com.agarmor.divert"
PLIST_PATH="$HOME/Library/LaunchAgents/$PLIST_LABEL.plist"

NODE_BIN="$(command -v node || true)"
[ -n "$NODE_BIN" ] || { echo "[ERROR] node was not found; cannot uninstall."; exit 1; }

BUNDLE=""
for c in "/Applications/Antigravity.app" "$HOME/Applications/Antigravity.app"; do
  [ -d "$c/Contents/Resources" ] && BUNDLE="$c" && break
done

echo "[*] Quitting Antigravity"
osascript -e 'tell application "Antigravity" to quit' >/dev/null 2>&1 || true
sleep 2
pkill -x Antigravity >/dev/null 2>&1 || true
pkill -x language_server >/dev/null 2>&1 || true
sleep 1

echo "[*] Stopping proxy and removing launchd LaunchAgent"
UID_NOW="$(id -u)"
launchctl bootout "gui/$UID_NOW/$PLIST_LABEL" >/dev/null 2>&1 || true
rm -f "$PLIST_PATH"
"$NODE_BIN" "$CLI" divert stop >/dev/null 2>&1 || true

echo "[*] Unfreezing auto-updater"
"$NODE_BIN" "$CLI" update unfreeze --apply || echo "    [!] Updater unfreeze skipped"

echo "[*] Rolling back all AgArmor layers"
"$NODE_BIN" "$CLI" uninstall --apply

if [ -n "$BUNDLE" ]; then
  echo "[*] Ad-hoc re-signing ${BUNDLE} after rollback"
  codesign --force --sign - "$BUNDLE/Contents/Resources/bin/language_server" || echo "    [!] language_server codesign failed"
  codesign --force --deep --sign - "$BUNDLE" || echo "    [!] bundle codesign failed"
fi

echo ""
echo "[OK] AgArmor removed. Reopen Antigravity (ad-hoc signed)."
echo "     To restore Apple-notarized signatures, reinstall the official Antigravity DMG."
