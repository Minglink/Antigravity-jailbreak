# macOS Guide (Darwin Support)

macOS support was originally ported by **[Oyetomi](https://github.com/Oyetomi)** for upstream [Minglink/Antigravity-jailbreak](https://github.com/Minglink/Antigravity-jailbreak) and integrated into AgArmor with all Windows behavior preserved unchanged.

## Quick Start

```bash
chmod +x scripts/mac/*.sh
./scripts/mac/install.sh     # preflight -> backup -> quit -> layered install -> ad-hoc codesign -> launchd proxy -> verify
./scripts/mac/uninstall.sh   # quit -> remove launchd -> unfreeze updater -> rollback all layers -> ad-hoc codesign
node bin/agarmor.mjs status
node bin/agarmor.mjs verify
```

## How macOS Differs from Windows

| Component | Behavior on `darwin` |
|---|---|
| Host discovery | Searches `/Applications/Antigravity.app/Contents` and `~/Applications/Antigravity.app/Contents`, plus `pgrep`/`ps` |
| `ElectronAsarIntegrity` | `src/layers/ide.mjs` recalculates `SHA-256` of the repacked `app.asar` header JSON and syncs `Contents/Info.plist` before writing, preventing silent Electron launch rejections |
| Binary `--stamp` & codesign | `src/layers/binary.mjs` sets `chmod 0755` and runs `--stamp` on a temporary ad-hoc-signed copy so the equal-length invariant stays untouched; `src/util/platform.mjs` signs `Resources/bin/language_server` individually before `codesign --force --deep --sign -` on the `.app` bundle |
| Background proxy | Managed by `launchd` via `~/Library/LaunchAgents/com.agarmor.divert.plist` (`KeepAlive=true`) |
| System proxy | Reads macOS system proxy via `scutil --proxy` (guarded against self-loop on `:50100`) |
| Hook runtime | Uses `/opt/homebrew/bin/node` (or `process.execPath`) so GUI-launched hooks find `node` even without Homebrew in `PATH` |

## Expected Notes on macOS

1. **Ad-hoc code signing**: Modifying `app.asar`, `language_server`, or `Info.plist` invalidates Apple notarization; AgArmor automatically ad-hoc re-signs the bundle on install, ensure, rollback, and uninstall. Reinstall the official Antigravity DMG if you want Apple-signed binaries restored later.
2. **`shape=near` in `status`**: Official host profile SHA-256 values come from Windows PE binaries; on macOS Mach-O binaries, `shape=near` with 100% anchor coverage is normal (`install --apply --force` applies cleanly).
3. **Antigravity 2.39+ fail-open hooks**: Run `node bin/agarmor.mjs verify --layer=hooks` or `status` to confirm all 5 hooks pass 3-state liveness (`timeout`/`silent`/`bad-json`).
