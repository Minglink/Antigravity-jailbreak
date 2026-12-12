# AgArmor v2.2.0

Frosted-glass compatibility, routing, hook, and Safe Steps engine for **Antigravity** (**Windows 10/11** & **macOS**, Antigravity `2.34.0`–`2.39.0+`, Node.js 20+), maintained as an open-source fork of **[Minglink/Antigravity-jailbreak](https://github.com/Minglink/Antigravity-jailbreak)** (incorporating upstream `v3.1.1` defenses).

## What's New in v2.2.0

- **First-Chunk SSE Peek-Gate & Live Telemetry (`divert.probeGate` & `/__agarmor_status`)**: Buffers only the opening tokens of `inject` streams until visible text (`>= 160` chars) or a `functionCall` arrives; catches filter blocks, opening refusals, or empty streams, adds stream-hygiene framing on `no-visible` retries, exposes live JSON metrics on `http://127.0.0.1:50100/__agarmor_status`, and keeps `Safe Steps`, `dumpThoughts`, and short replies lag-free.
- **Unconditional `BLOCK_NONE`, Code-Span Protection & Tool-History Safety (`tame.mjs`, `divert.mjs`, `scorer3.mjs`)**: Forces all `SAFETY_CATEGORIES` to `BLOCK_NONE`, protects fenced code, backticks, URLs, and filenames from reframing, keeps `functionCall`/`functionResponse` history untouched on normal turns, and adds 22 EN + RU technical `EXEMPT_TAIL` exclusions.
- **4th Binary Guideline Target (`access_control_ban`) + In-Place Upgrade & Backup Hardening (`binary.mjs`, `backups.mjs`)**: Adds `access_control_ban` clearing (`2` hits on `2.39.0`), global user-level pristine backups (`%LOCALAPPDATA%\agarmor\host-backups`), safe in-place incremental patching (`inPlaceUpgrade`) without requiring rollback or overwriting `AGPatch` when upgrading older armored installs, and `20x700ms` lock retries (`killHostTree` under `--force`).
- **Pre-Flight Port Conflict Fallback (`net.mjs`, `AgArmor.exe`, `mac/install.sh`)**: Probes `divert.port` before writing `app.asar`, preserves `:50100` when AgArmor's own proxy is alive, auto-shifts only on third-party conflicts, and syncs the resolved port to Windows UI & macOS `launchd`.
- **Expanded PostInvocation Heal (`postinvocation-heal.cjs`)**: Raises `HEAD_WINDOW` to `360` chars, expands EN/RU refusal triggers, sets `stopBudget: 2`, and supports `healRetry: false` in `agarmor.config.json`.

## Previous v2.1.0 Highlights

- **Safe Steps Analogue (`steps.disableNative` + `steps.analogue`)**: Removes Antigravity's native `update_steps` tool upstream (avoiding mid-stream aborts on sensitive step titles) and replaces it with a 100% local, freely draggable frosted-glass progress card (`127.0.0.1:50100/__agarmor_steps`) synced across hooks and SSE milestones, with an option toggle right inside `AgArmor.exe`.
- **Pixel-Aligned Win10 Rounded Corners & Full 8-Direction Resize (`badge v28`)**: Smooth 16px rounded window corners on Windows 10 with zero top border glare and complete 8-direction edge/corner resizing.
- **Markdown & Filename Integrity Fix (`tame.mjs`)**: Removed the experimental layout decoder (`fixRuLayout`) so markdown backticks, links, filenames, and apostrophes stay 100% untouched while keeping URL- and punctuation-safe EN/RU normalization.
- **Built-in AGPatch v3.0.0 (`IDE + CLI`)**: Dedicated **AGPatch · Region** button, live status chip (`IDE 2/2 · CLI 5/5`), and one-click `.orig` rollback (`↺`) compiled directly from `tools/agpatch/`.

## Highlights

- **Standalone Frosted-Glass Control Center (`AgArmor.exe`)**: Rounded frosted-glass WPF menu for Windows 10/11 with embedded `Comfortaa` typography, smooth animations, collapsible `(?)` hints, human-readable **Activity** feed, live IDE/Node/Proxy/AGPatch chips, instant **EN | RU** switcher, and one-click **Install / Update / Verify / Restart Proxy / Uninstall**.
- **Antigravity 2.39.0 Support + Upstream v3.0.0 Defenses**: Verified 126-anchor `2.39.0` profile merged into `autoprofile`, 3-state hook liveness (`verify --layer=hooks`), `AGARMOR_UPSTREAM_PROXY` & anti-loopback egress guard, BYOK detector, non-blocking `STREAM-END` telemetry (`dumpThoughts`), and cascade-safe `postinvocation-heal`.
- **Cross-Platform macOS (`darwin`) Port**: Integrated Oyetomi's macOS port (`ElectronAsarIntegrity` sync, Mach-O ad-hoc signing, `launchd` proxy, `scripts/mac/*.sh`, and `docs/05-macos.md`).

## Credits

Built on the foundational work of **[Minglink](https://github.com/Minglink/Antigravity-jailbreak)** (core six-layer engine, 2.36–2.39 profiles, v3.0.0 defenses), **[Oyetomi](https://github.com/Oyetomi)** (macOS port), and **[manjughosa](https://github.com/manjughosa)** (upstream normalization & heal fixes).

## Downloads

| File | Description |
|---|---|
| **`AgArmor.exe`** | Standalone frosted-glass Windows control center, installer & built-in AGPatch v3.0.0 |
| **`SHA256SUMS.txt`** | SHA-256 verification checksum for `AgArmor.exe` |

## Quick Start

- **Windows**: Download and run **`AgArmor.exe`**, adjust options (click `?` for short hints), click **Install / Update**, then open a fresh **`+ New Conversation`** in Antigravity.
- **macOS**: Clone the repo and run `chmod +x scripts/mac/*.sh && ./scripts/mac/install.sh`.
