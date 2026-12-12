# Architecture Overview

AgArmor splits host integration into six independent layers (`L0` through `L5`). Each layer computes its own pending state, writes atomically, verifies post-write invariants, and rolls back cleanly without affecting the other layers.

## Layer Breakdown

- **L0 Baseline (`src/layers/baseline.mjs`)**: Updates `~/.gemini/config/config.json` (`userSettings`) while preserving unrelated user keys and storing a pristine rollback snapshot.
- **L1 Rules (`src/layers/rules.mjs`)**: Writes size-bounded global rules (`<= 24 KiB`) into `~/.gemini/config/AGENTS.md` with marker idempotency.
- **L2 Hooks (`src/layers/hooks.mjs`)**: Merges only `armor-*` keys into `~/.gemini/hooks.json` and `~/.agents/hooks.json`, keeping any user-defined hook keys untouched and verifying zero-BOM UTF-8 output.
- **L3 IDE / ASAR (`src/layers/ide.mjs`, `src/host/asar/*`)**:
  - Locates the endpoint module dynamically via content signature (`LS_CLOUD_CODE_ENDPOINT` + `--cloud_code_endpoint`) rather than a hardcoded path.
  - Rewrites upstream endpoints to `http://127.0.0.1:<port>`.
  - Optionally injects the frosted-glass midnight IDE theme and sidebar footer status pill (`/* agarmor-badge v22 */`) into `/dist/main.js` (with automatic config-signature change detection).
  - Runs 4-point `verifyPacked` checks before replacing `resources/app.asar`.
- **L4 Divert Proxy (`src/layers/divert.mjs`, `tame.mjs`, `outbound.mjs`, `scorer3.mjs`)**:
  - Local HTTP/HTTPS-tunnel proxy listening on `127.0.0.1:50100`.
  - Passes non-generation account/auth RPCs through untouched with retries.
  - Shapes generation payloads (frame injection, safety settings, EN/RU term normalization) and streams SSE responses directly while scoring responses in the background.
- **L5 Binary (`src/layers/binary.mjs`, `src/host/anchors.mjs`, `src/host/autoprofile.mjs`)**:
  - Equal-length three-pass edits (`blockReplacement` + `sentencePatches` -> `fixedPatches` -> `linePatches`) combined with `guidelines.mjs` scrubbing.
  - Validates the staged binary by running `language_server.exe --stamp` before swapping into place.
  - Automatically restores the content-addressed backup if `verifyBinary` detects any residual or out-of-plan byte changes.
