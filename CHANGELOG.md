# Changelog

## v2.1.0 (2026-12-12)

- **Safe Steps Analogue (`src/layers/steps.mjs`, `divert.mjs`, `badge.mjs`, `assets/hooks/`)**: Strips Antigravity's native `update_steps` tool declaration upstream (preventing mid-stream aborts on flagged keywords) while preserving signed historical turns, and renders a 100% local, freely draggable frosted-glass progress card docked top-right (`127.0.0.1:50100/__agarmor_steps`, up to 200 steps, auto-scroll, completion linger & instant reset on new prompt). Exposed as a dedicated toggle in `AgArmor.exe` (`steps.disableNative` + `steps.analogue`).
- **Pixel-Aligned Win10 Rounded Corners & 8-Direction Resize (`src/layers/badge.mjs` `v28`)**: Upgrades Windows 10 `BaseWindow.setShape` clipping with full 8-direction edge/corner resizing handles (`n/s/w/e/nw/ne/sw/se`) and zero white border glare.
- **Reframing Integrity Fix (`src/layers/tame.mjs`)**: Removed `fixRuLayout` so markdown backticks, links, filenames, and apostrophes inside Russian conversations are never altered; URL and punctuation protection retained and covered by regression tests.
- **Expanded Verification Suite (`tests/steps.test.mjs`, `tests/badge.test.mjs`)**: Grew zero-dependency test suite from `175` to **`186 pass / 0 fail`**.

## v2.0.0 (2026-12-09)

- **Authentic Fork Lineage & Upstream v3.0.0 Integration**: Re-anchored directly on **[Minglink/Antigravity-jailbreak](https://github.com/Minglink/Antigravity-jailbreak)** (`ea513d7`) with full upstream attribution to **Minglink**, **Oyetomi**, and **manjughosa** in git history, `README.md`, and `LICENSE`.
- **Antigravity 2.39.0 Official Profile & Seed Catalog**: Added verified `profiles/hosts/2.39.0/profile.json` and carried tables (`2.36.0`, `2.39.0`) covering 126 anchors (5 rebound + 61 new Destruction Auditor, reversible guard, Proctor, and evaluator probes), automatically ingested by `autoprofile`.
- **macOS (`darwin`) Support (`Oyetomi` Port)**: Added `src/util/platform.mjs`, `Info.plist` `ElectronAsarIntegrity` hash sync, Mach-O ad-hoc `--stamp` check & bundle signing, `scutil --proxy` support, `scripts/mac/{install,uninstall,start-proxy}.sh`, and `docs/05-macos.md` while keeping Windows behavior 100% unchanged.
- **Antigravity 2.39+ Defenses**:
  - **3-State Hook Liveness Probe (`src/layers/hooks.mjs`, `verify --layer=hooks`, `status`)**: Detects `timeout`, `silent`, and `bad-json` hook failures so 2.39+ fail-open hooks never silently break.
  - **Anti-Loopback & Double-Proxy Egress Guard (`src/layers/egress.mjs`)**: Added `AGARMOR_UPSTREAM_PROXY` private override, `:50100` self-loop protection, and 2.39+ double-proxy warnings.
  - **BYOK Soft Detector (`src/probe/byok.mjs`)**: Reports when Antigravity custom API keys bypass `cloud_code_endpoint` routing.
  - **PreToolUse Argument Shaping & Dual-Branch Heal (`assets/hooks/`)**: Safe PowerShell `-Raw` / `Remove-Item` shaping via `overwrite` + `permissionOverrides`, plus separate technical vs fiction heal recovery prompts.
- **Upgraded EN/RU Framing, Stream Hygiene & Normalization (`assets/frames/home.txt`, `assets/armor.md`, `src/layers/tame.mjs`, `assets/hooks/`)**: Added explicit fixture-label convention, `<delivery_law>`, concise-thought & file-first retry discipline, URL- and punctuation-safe EN/RU normalization, non-coercive cascade-safe `postinvocation-heal`, and lightweight `preinvocation-gate`.
- **Non-Blocking SSE Telemetry & Optional Thought Dumper (`src/layers/divert.mjs`)**: Logs per-stream `STREAM-END` metrics (`status`, `thought`, `text`, `finish`) to `divert.log` with zero buffering latency, plus optional `divert.dumpThoughts` (`logs/thoughts.log`) for live debugging.
- **Frosted Midnight IDE Theme, Rounded Win10 Corners & Comfortaa UI Font (`src/layers/badge.mjs` `v25`, `src/layers/divert.mjs`)**: Serves embedded OFL `Comfortaa` fonts locally from `127.0.0.1:50100/__agarmor_font/*` with CSP `font-src` support (keeping code blocks monospace) and adds 16px rounded Antigravity window corners on Windows 10 via `BaseWindow.setShape` (clipping Win10's 1px white top border) + dark subtle inner outline.
- **Built-in AGPatch v3.0.0 (`tools/agpatch/`, `AgArmor.exe`)**: Embedded open-source Go-symbol (`gopclntab` → streaming `aob` fallback) region-eligibility patcher compiled automatically during `npm run release` with zero external dependencies. Exposed via a dedicated **AGPatch · Region** button, live sidebar status chip (`IDE 2/2 · CLI 5/5`), and one-click `.orig` rollback button (`↺`) inside `AgArmor.exe` — supporting both Antigravity Desktop IDE (`language_server.exe`) and Antigravity CLI (`agy.exe`).
- **Redesigned AgArmor Control Center (`AgArmor.exe`)**: Unified rounded frosted-glass Windows 10/11 WPF menu with embedded `Comfortaa` typography, smooth WPF toggle/tab/drawer animations, collapsible `(?)` option hints, human-readable **Activity / Journal** feed with optional raw log toggle, and clean conversation-title RPC bypass (`AUX-PASS`).

## v1.0.0 (2026-12-09)

- Initial standalone frosted-glass Windows installer, adaptive `autoprofile` (`2.34.0`–`2.38.0`), `Safe-Upgrade.cmd` sandbox upgrader, `--proxy-only` safe fallback, frosted midnight IDE theme (`badge v22`), and zero-dependency test suite.
