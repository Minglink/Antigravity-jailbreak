# CLI & Usage Guide

## Windows Launchers (`launchers/`)

For the GUI control center, double-click **`AgArmor.exe`** from Releases. When running from source, double-click any helper inside `launchers/`:

| Script | Purpose |
|---|---|
| `launchers/Install.cmd` | Preflight check, auto-profile synthesis, 6-layer install, proxy startup, autostart registration, and verification. |
| `launchers/Safe-Upgrade.cmd` | Validates a new Antigravity installer (`.exe`/`.zip`/folder) inside an isolated sandbox before touching your live IDE. |
| `launchers/Verify.cmd` | Runs `doctor`, `status`, `verify`, `divert status`, and live `language_server.exe` routing checks. |
| `launchers/Restart-Proxy.cmd` | Restarts the local `:50100` routing proxy cleanly (`divert restart`). |
| `launchers/Uninstall.cmd` | Restores all layers (`binary`, `asar`, `update`, `rules`, `hooks`, `baseline`), stops the proxy, and removes startup shortcuts. |

## CLI Reference

```powershell
# Inspect installed host and anchor coverage (synthesizes profile in-memory if missing)
node bin/agarmor.mjs host probe --json

# Dry-run or save auto-generated profile for current (or --host=) Antigravity version
node bin/agarmor.mjs autoprofile --apply

# Test a new Antigravity installer or unpacked directory in isolation
node bin/agarmor.mjs sandbox --target="C:\Downloads\AntigravitySetup.exe"

# Apply the verified upgrade to the live installation
node bin/agarmor.mjs sandbox --target="C:\Downloads\AntigravitySetup.exe" --apply

# Install all layers (or Proxy-Only mode without touching language_server.exe)
node bin/agarmor.mjs install --apply --force
node bin/agarmor.mjs install --apply --force --proxy-only

# Heal drifted layers after manual changes
node bin/agarmor.mjs ensure --apply --force
```

## Exit Codes

- `0` (`OK`): Completed cleanly / aligned.
- `1` (`ACTION`): Dry-run pending changes, verification warning, or sandbox check failed.
- `2` (`FATAL`): Missing host, invalid CLI arguments, lock conflict, or unrecoverable fatal error.
- `3` (`SKIP`): Cooldown window active (`ensure` without `--force`).
