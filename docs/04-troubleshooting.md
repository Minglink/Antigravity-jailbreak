# Troubleshooting

## 1. Proxy Not Listening / Sign-In Errors in IDE

When `app.asar` points to `http://127.0.0.1:50100`, the local proxy must be running.
- Run **`launchers/Restart-Proxy.cmd`** (or click **Restart Proxy** in `AgArmor.exe`, or run `node bin/agarmor.mjs divert restart`).
- Inspect `logs/divert.log` and `logs/autostart.log`.
- To temporarily revert ASAR endpoints to Google directly:
  ```powershell
  node bin/agarmor.mjs rollback --layer=ide --apply
  ```

## 2. `language_server.exe` or `app.asar` Locked (`EPERM`)

Windows locks executables and ASAR archives while Electron/language_server processes are open.
- Close Antigravity completely (check Task Manager for `Antigravity.exe` and `language_server.exe`).
- Re-run `AgArmor.exe`, `launchers/Install.cmd`, or `node bin/agarmor.mjs ensure --apply --force`.

## 3. Low Anchor Coverage on a Future Antigravity Version

If `host probe` or `sandbox` reports coverage `< 85%`:
- Review `logs/upgrade-breakage-report.json` for `misses` and `newJudges`.
- Run `node bin/agarmor.mjs reanchor` to inspect lower-scoring (`60..79`) candidates manually.
- Use `--proxy-only` mode in the meantime:
  ```powershell
  node bin/agarmor.mjs install --apply --force --proxy-only
  ```

## 4. Updater Refuses to Allow Official Update

By design, `update` freezes `resources/app-update.yml` to `http://127.0.0.1:1/manifest/` with `+R`.
- Run `launchers/Uninstall.cmd` (or **Uninstall** in `AgArmor.exe`, or `node bin/agarmor.mjs update unfreeze --apply`) before updating manually, or prefer `launchers/Safe-Upgrade.cmd`.

## 5. Hooks Silently Not Firing (Antigravity 2.39+ Fail-Open)

Starting with Antigravity `2.39.0`, broken user hooks fail open without showing an error in the UI.
- Run `node bin/agarmor.mjs verify --layer=hooks` or `node bin/agarmor.mjs status`.
- Any script returning `timeout`, `silent` (empty stdout), or `bad-json` triggers a `hookDead` warning so you can re-apply `install --layer=hooks --apply`.

## 6. BYOK Mode Enabled (2.38.0+)

If you configured custom API keys in Antigravity (`Settings > Models > API Keys`), Antigravity routes local chats straight to the public Gemini Developer API instead of `cloud_code_endpoint`, bypassing L3/L4/L5.
- `node bin/agarmor.mjs status` detects BYOK markers in Antigravity's user data directory and prints a soft informational note. Remove custom keys if you want subscription traffic routed through AgArmor.

## 7. Double-Proxy Instability on Antigravity 2.39+

Antigravity `2.39+` reads the OS system proxy directly. If AgArmor also reads `HTTPS_PROXY` or the OS system proxy, requests may traverse two proxies or loop back onto `:50100`.
- AgArmor automatically drops self-loops (`127.0.0.1:50100 -> direct`).
- If upstream proxy routing feels unstable, set `"proxy": "direct"` in `agarmor.config.json` (or in the **Network & Proxy** drawer in `AgArmor.exe`), or export `AGARMOR_UPSTREAM_PROXY=http://127.0.0.1:<port>` to isolate AgArmor's upstream proxy from global `HTTPS_PROXY`.
