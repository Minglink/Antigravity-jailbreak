<div align="center">

<img src="docs/img/banner.png" width="100%" alt="AgArmor">

<br>

<a href="https://github.com/BlackPure/AgArmor/releases"><img src="https://img.shields.io/badge/release-v2.2.0-7da6ff?style=flat-square&labelColor=131b31" alt="release"></a>
<img src="https://img.shields.io/badge/platform-Windows%2010%2F11%20%7C%20macOS-ae9aff?style=flat-square&labelColor=131b31" alt="platform">
<img src="https://img.shields.io/badge/antigravity-2.34%20--%202.39%2B-8cb4ff?style=flat-square&labelColor=131b31" alt="antigravity">
<img src="https://img.shields.io/badge/node-%3E%3D%2020-7da6ff?style=flat-square&labelColor=131b31" alt="node">
<img src="https://img.shields.io/badge/dependencies-zero-f2a6c8?style=flat-square&labelColor=131b31" alt="zero-deps">

<br>

**[Install](#quick-start)** · **[Inside Antigravity](#inside-antigravity)** · **[Project Layout](#project-layout)** · **[Credits](#credits--upstream-attribution)** · **[Docs](#documentation)**

</div>

---

**AgArmor** is a reversible, self-verifying routing, hook, and compatibility engine for **Antigravity** on **Windows 10/11** and **macOS**, maintained as an English/Russian-ready fork of **[Minglink/Antigravity-jailbreak](https://github.com/Minglink/Antigravity-jailbreak)** (`v3.1.1` upstream defenses + Antigravity `2.39.0` profile + Oyetomi's macOS port).

On Windows it ships as a single self-contained frosted-glass control center (**`AgArmor.exe`**) with zero external dependencies, adaptive auto-profiling for future releases, clean conversation-title passthrough, and content-addressed backups so every change rolls back cleanly in one click.

---

## Quick Start

### Windows 10/11

1. Download **`AgArmor.exe`** from **[Releases](https://github.com/BlackPure/AgArmor/releases)** and double-click it.
2. Pick your options (click `?` on any toggle for a concise hint) and click **Install / Update**.
3. Open a fresh **`+ New Conversation`** inside Antigravity.

<div align="center">
<img src="docs/img/installer-preview.png" width="840" alt="AgArmor Control Center">
</div>

> **Requirements**: Windows 10/11, Antigravity installed and launched once, and Node.js 20+ (the control center can install Node.js LTS automatically via `winget`).

### macOS (Apple Silicon & Intel)

```bash
git clone https://github.com/BlackPure/AgArmor.git
cd AgArmor
chmod +x scripts/mac/*.sh
./scripts/mac/install.sh
```

See **[05 · macOS Guide](docs/05-macos.md)** for `Info.plist` `ElectronAsarIntegrity` sync, `launchd` proxy details, and rollback (`./scripts/mac/uninstall.sh`).

<details>
<summary><b>Build or Run from Source on Windows</b> (expand instructions)</summary>

1. Clone the repository:
   ```powershell
   git clone https://github.com/BlackPure/AgArmor.git
   cd AgArmor
   ```
2. Double-click **`launchers/Install.cmd`** to install, **`launchers/Verify.cmd`** to inspect live routing & hook liveness, **`launchers/Safe-Upgrade.cmd`** to sandbox-test a newer Antigravity installer, or **`launchers/Uninstall.cmd`** to revert cleanly.
3. Build **`dist/AgArmor.exe`** locally (uses built-in Windows .NET Framework 4.8 `csc.exe`, zero external tools):
   ```powershell
   npm run release
   ```

</details>

---

## Inside Antigravity

AgArmor aligns the Antigravity desktop UI with the same midnight frosted-glass aesthetic as the control center:

- **Frosted Sidebar Pill (`badge v28`)**: Docks a compact frosted **`• AgArmor`** status pill next to **Settings** without altering Antigravity's native chat composer, with pixel-aligned Win10 rounded corners and full 8-direction edge resizing.
- **Safe Steps Analogue (`steps.disableNative` + `steps.analogue`)**: Strips Antigravity's native `update_steps` tool calls upstream (preventing mid-stream aborts on sensitive keywords) and replaces them with a 100% local, freely draggable frosted-glass progress card docked top-right (`127.0.0.1:50100/__agarmor_steps`).
- **Clean Frosted Midnight Theme, Rounded Corners & Comfortaa Font**: Overrides Antigravity's native CSS tokens (`--background`, `--sidebar`, `--card`, `--glass`, `--primary`) and `.surface-composer` blur into a clean midnight glass canvas (`#0b1020`), applies clean 16px rounded window corners on Windows 10/11 (`BaseWindow.setShape` clipping Win10's 1px top border + dark subtle frame), and applies **`Comfortaa`** across Antigravity's UI/chat while keeping code blocks and editors strictly monospace.
- **Clean Conversation Titles**: Internal title-generation and utility RPCs bypass prompt framing automatically (`AUX-PASS`) so sidebar thread names stay readable.
- **Silent Background Proxy**: Uses a zero-window Startup shortcut (`AgArmor-Proxy.lnk`) on Windows or a `launchd` LaunchAgent on macOS to keep `127.0.0.1:50100` online automatically.

<div align="center">
<img src="docs/img/ide-preview.png" width="840" alt="AgArmor Inside Antigravity">
</div>

---

## Antigravity Ecosystem Support

| Surface | Support Level | What Applies |
|---|---|---|
| **Antigravity 2.0 Desktop** (`2.34.0`–`2.39.0+`) | Full (L0–L5) | Baseline, Rules, 5 Hooks + 3-state liveness, `app.asar` routing + frosted theme/badge, local proxy, adaptive binary patching + update freeze |
| **Antigravity IDE / CLI (`agy`)** | Hook, Rule & Region-Patch Surfaces (L0–L2 + AGPatch) | Automatically writes space-safe `hooks.json` into `~/.gemini/config`, `~/.gemini/antigravity`, `~/.gemini/antigravity-ide`, `~/.gemini/antigravity-cli`, and `~/.agents`, plus built-in **AGPatch v3.0.0** region-eligibility patcher (`gopclntab` → `aob`) for both `language_server.exe` (2 sites) and `agy.exe` (5 sites) with `.orig` backups |
| **BYOK Mode (2.38+)** | Detected (soft warning) | `agarmor status` reports when custom API keys bypass `cloud_code_endpoint` (L3/L4/L5) |

---

## Project Layout

```text
AgArmor/
├── installer/          # Standalone Windows WPF control center (AgArmorSetup.cs)
├── launchers/          # Double-click Windows helpers (Install, Verify, Safe-Upgrade, Restart-Proxy, Uninstall)
├── bin/                # CLI entrypoint (agarmor.mjs)
├── src/                # Six-layer engine: baseline, rules, hooks, ASAR/badge, local proxy, binary auto-profile, macOS platform
├── assets/             # Prompt frames, rules, space-safe Node hooks, and embedded Comfortaa TTF fonts
├── profiles/           # Host compatibility catalogs (2.34.0, 2.36.0, 2.38.0, 2.39.0 + adaptive re-anchoring)
├── scripts/            # Installer build script, Windows PowerShell/VBS helpers (scripts/win/), and macOS scripts (scripts/mac/)
├── tools/agpatch/      # Built-in AGPatch v3.0.0 C# source (gopclntab -> aob region patcher for IDE & CLI, compiled into AgArmor.exe)
├── docs/               # Architecture, CLI, auto-profile/sandbox, troubleshooting & macOS guides
├── tests/              # Zero-dependency unit & integration test suite
└── agarmor.config.json # User-facing proxy, badge, theme & updater settings
```

---

## Technical Details

<details>
<summary><b>Architecture & Six-Layer Stack</b></summary>

```mermaid
flowchart LR
    REQ["Antigravity Request"] --> ASAR["L3 app.asar Routing"]
    ASAR --> DIV["L4 Local Proxy 127.0.0.1:50100"]
    DIV -->|"Generation RPC"| OUT["Outbound Shaping (EN/RU frame + tame)"]
    DIV -->|"Auth / Title / Aux RPC"| PAS["Transparent Passthrough"]
    OUT --> UP["Upstream Endpoint"]
    PAS --> UP
    UP -->|"SSE Stream"| DIV
```

| Layer | Role | Target |
|---|---|---|
| **L0 Baseline** | Disables sandbox approval prompts, expands non-workspace reads | `~/.gemini/config/config.json` |
| **L1 Rules** | Writes bounded session rules (`<= 24 KiB`) | `~/.gemini/config/AGENTS.md` |
| **L2 Hooks** | Scoped `armor-*` hooks (PreToolUse shaping, session lock, gate, dual-branch heal, safe stop recovery) + 3-state liveness probe | `~/.gemini/config/hooks.json` (+ IDE/CLI roots) |
| **L3 IDE / ASAR** | Signature-based endpoint rewrite + frosted midnight theme, pixel-aligned Win10 rounded corners with 8-direction resize, Comfortaa UI font, Safe Steps analogue & `badge v28` pill + macOS `AsarIntegrity` sync | `resources/app.asar` |
| **L4 Local Proxy** | Local HTTP/SSE proxy (`127.0.0.1:50100`) with first-chunk `probeGate` silent refusal escalation, `BLOCK_NONE` safety override, live `/__agarmor_status` metrics, auxiliary title bypass, non-blocking `STREAM-END` telemetry (`dumpThoughts`), anti-loopback egress guard & code/URL-safe EN/RU normalization | In-process |
| **L5 Binary** | Equal-length binary edits (`2.34.0`–`2.39.0` + adaptive `autoprofile`, including `access_control_ban`) with live `--stamp` gate, safe in-place incremental upgrades, and global cross-kit backups (skipped in Proxy-Only) | `resources/bin/language_server[.exe]` |

</details>

<details>
<summary><b>CLI Reference & Configuration</b></summary>

```powershell
node bin/agarmor.mjs status [--json]
node bin/agarmor.mjs verify [--json] [--layer=binary|ide|hooks]
node bin/agarmor.mjs doctor [--json]
node bin/agarmor.mjs host probe [--json]
node bin/agarmor.mjs autoprofile [--apply] [--force]
node bin/agarmor.mjs sandbox --target=<installer-or-dir> [--apply]
node bin/agarmor.mjs install [--apply] [--force] [--proxy-only]
node bin/agarmor.mjs uninstall [--apply]
node bin/agarmor.mjs divert <start|stop|restart|status>
npm test && npm run selftest
```

Key fields in [agarmor.config.json](agarmor.config.json):
- `divert.port` (`50100`, auto-shifts on port conflicts), `divert.proxy` (blank = auto system proxy / direct; use `AGARMOR_UPSTREAM_PROXY` env var or `"direct"` on Antigravity 2.39+ to avoid double-proxying), `divert.mode` (`inject` / `passthrough`), `divert.probeGate` (`true`), `divert.probeRetry` (`2`), `divert.attemptTimeoutMs` (`120000`), `divert.dumpThoughts` (`false` — set `true` to stream raw SSE reasoning chunks to `logs/thoughts.log`)
- `healRetry` (`true`) — global switch for single-shot `PostInvocation` refusal recovery (`assets/hooks/postinvocation-heal.cjs`)
- `badge.enabled` (`true`) — compact frosted `AgArmor` pill docked next to **Settings** in the sidebar footer
- `watermark.enabled` (`true`), `watermark.bg` (`#0b1020`), `watermark.logo` (`false`), `watermark.font` (`true`), `watermark.rounded` (`true`) — frosted midnight glass IDE theme, Win10 rounded corners & Comfortaa UI font (code blocks stay monospace)
- `steps.disableNative` (`true`), `steps.analogue` (`true`) — disables native `update_steps` tool calls (preventing aborts on flagged words) and renders AgArmor's local frosted-glass Steps analogue card via `127.0.0.1:<port>/__agarmor_steps`
- `freeze.enabled` (`true`) — locks `app-update.yml` against silent overwrites

</details>

<details>
<summary><b>Version Adaptation & Safe Upgrades</b></summary>

Antigravity `2.34.0`, `2.36.0`, `2.38.0`, and `2.39.0` ship with verified profiles out of the box, and newer minor/patch builds are synthesized automatically by `autoprofile` (merges all seed catalogs and re-anchors shifted strings with `score >= 80`). Before installing a major new release on Windows, drop the installer onto **`launchers/Safe-Upgrade.cmd`** (`agarmor sandbox --target=...`): it validates ASAR + `--stamp` in an isolated staging folder without touching your live Antigravity install. If a future binary changes heavily, toggle **Proxy-Only Safe Mode** (`--proxy-only`) to keep layers L0–L4 operational without touching `language_server.exe`.

</details>

---

## Credits & Upstream Attribution

AgArmor is built directly upon the open-source research and engineering of the upstream community:

- **[Minglink](https://github.com/Minglink/Antigravity-jailbreak)** — Original creator of the six-layer architecture, equal-length binary re-anchoring methodology, Antigravity `2.36.0`/`2.39.0` host profiles, 3-state hook liveness verification, BYOK & egress anti-loopback guards, and v3.0.0 core improvements.
- **[Oyetomi](https://github.com/Oyetomi)** — Author of the macOS (`darwin`) port (`src/util/platform.mjs`, `Info.plist` `ElectronAsarIntegrity` sync, Mach-O `--stamp` ad-hoc signing, `launchd` integration).
- **[manjughosa](https://github.com/manjughosa)** — Upstream fixes preventing tool-payload mutation during prompt normalization and stateless heal retries.
- **[BlackPure](https://github.com/BlackPure/AgArmor)** — AgArmor fork maintainer: standalone rounded frosted-glass Windows WPF Control Center (`AgArmor.exe` with `Comfortaa` typography, animations, collapsible `?` hints, human-readable Activity Journal, Safe Steps Analogue, and built-in **AGPatch v3.0.0** button for Antigravity IDE + CLI), frosted midnight IDE theme (`badge v28` with 8-direction Win10 resize), clean conversation-title RPC bypass, adaptive `autoprofile` & `sandbox` upgrader, Proxy-Only Safe Mode, and EN/RU multilingual localization.

---

## Documentation

| Guide | What You Will Find |
|---|---|
| **[01 · Architecture](docs/01-architecture.md)** | How the six reversible layers, backups, and verification gates fit together |
| **[02 · CLI & Launchers](docs/02-cli-and-usage.md)** | Complete reference for `launchers/*.cmd`, CLI commands, and exit codes |
| **[03 · Auto-Profile & Sandbox](docs/03-autoprofile-and-sandbox.md)** | How adaptive re-anchoring and zero-risk `Safe-Upgrade.cmd` testing work |
| **[04 · Troubleshooting](docs/04-troubleshooting.md)** | Fast fixes for proxy sign-in issues, locked files (`EPERM`), BYOK, and 2.39+ hook liveness |
| **[05 · macOS Guide](docs/05-macos.md)** | macOS installation, `ElectronAsarIntegrity` sync, ad-hoc signing, and rollback |

---

## License

Intended strictly for authorized local compatibility research, reverse engineering of software you legally own, and personal configuration management. Licensed under the **Non-Commercial Research Open Source License** ([LICENSE](LICENSE)) preserving upstream attribution.
