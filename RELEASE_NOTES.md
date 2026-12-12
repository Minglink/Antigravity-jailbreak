# AgArmor v2.0.0

Frosted-glass compatibility, routing, and hook engine for **Antigravity** (**Windows 10/11** & **macOS**, Antigravity `2.34.0`–`2.39.0+`, Node.js 20+), maintained as an open-source fork of **[Minglink/Antigravity-jailbreak](https://github.com/Minglink/Antigravity-jailbreak)**.

## Highlights

- **Standalone Frosted-Glass Control Center (`AgArmor.exe`) + Built-in AGPatch v3.0.0**: True rounded frosted-glass WPF menu for Windows 10/11 with embedded `Comfortaa` typography, smooth toggle/tab/drawer animations, collapsible `(?)` option hints, human-readable **Activity** timeline with optional raw technical log toggle, live IDE/Node/Proxy/AGPatch chips, instant **EN | RU** switcher, dedicated **AGPatch · Region** button + one-click `.orig` restore (`↺`) for both **Antigravity Desktop IDE** (`language_server.exe`, 2 sites) and **Antigravity CLI** (`agy.exe`, 5 sites) via `gopclntab` → `aob`, and one-click **Install / Update / Verify / Restart Proxy / Uninstall**.
- **Antigravity 2.39.0 Support + Upstream v3.0.0 Defenses**: Verified 126-anchor `2.39.0` host profile merged into `autoprofile`, 3-state hook liveness checks (`verify --layer=hooks`), `AGARMOR_UPSTREAM_PROXY` & self-loop egress guard, BYOK detector, safe `PreToolUse` command shaping, cascade-safe `postinvocation-heal`, non-blocking `STREAM-END` telemetry (`dumpThoughts`), and URL-safe EN/RU normalization.
- **Cross-Platform macOS (`darwin`) Port**: Integrated Oyetomi's macOS port (`ElectronAsarIntegrity` sync, Mach-O ad-hoc signing, `launchd` proxy, `scripts/mac/*.sh`, and `docs/05-macos.md`).
- **Clean Sidebar Conversation Titles (`divert.mjs`)**: Internal conversation-title and short utility RPCs pass through cleanly (`AUX-PASS`) so sidebar thread names stay readable.
- **Frosted Midnight IDE Theme, Rounded Corners, Comfortaa UI Font & Sidebar Pill (`badge v25`)**: Matches Antigravity's native tokens and `.surface-composer` blur to the midnight glass palette, rounds Antigravity's window corners on Windows 10 (`BaseWindow.setShape` clipping Win10's 1px white top border + dark subtle inner border), applies embedded **`Comfortaa`** typography to the Antigravity UI/chat (keeping code blocks and editors monospace), and docks a compact **`• AgArmor`** status pill next to **Settings**.
- **Zero-Risk Upgrade Sandbox (`launchers/Safe-Upgrade.cmd`) & Proxy-Only Safe Mode (`--proxy-only`)**: Test new Antigravity installers in an isolated staging folder before modifying your live install, or run L0–L4 cleanly without touching `language_server.exe`.

## Credits

Built on the foundational work of **[Minglink](https://github.com/Minglink/Antigravity-jailbreak)** (core six-layer engine, 2.36–2.39 profiles, v3.0.0 defenses), **[Oyetomi](https://github.com/Oyetomi)** (macOS port), and **[manjughosa](https://github.com/manjughosa)** (upstream normalization & heal fixes).

## Downloads

| File | Description |
|---|---|
| **`AgArmor.exe`** | Standalone frosted-glass Windows control center & installer (self-contained, one click) |
| **`SHA256SUMS.txt`** | SHA-256 verification checksum for `AgArmor.exe` |

## Quick Start

- **Windows**: Download and run **`AgArmor.exe`**, adjust options (click `?` for short hints), click **Install / Update**, then open a fresh **`+ New Conversation`** in Antigravity.
- **macOS**: Clone the repo and run `chmod +x scripts/mac/*.sh && ./scripts/mac/install.sh`.
