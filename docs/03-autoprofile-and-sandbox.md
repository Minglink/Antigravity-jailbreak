# Auto-Profile & Safe Sandbox Upgrades

## Why Static Version Profiles Break

Traditional binary patchers store hardcoded offsets or exact strings per host version (e.g., `2.36.0` only). When Antigravity releases `2.38.0` or `2.39.0`, a single changed sentence causes a version mismatch even though >95% of anchors and the entire ASAR structure are identical.

## How `autoprofile` Solves This

1. **Seed Catalog Merging (`mergeSeedCatalog`)**: Combines all shipped profiles (`_carried/2.34.0.json`, `2.36.0`, `2.38.0`, and any newer saved profiles) into one deduplicated anchor pool.
2. **Pristine Source Resolution (`pristineBinaryBuffer`)**: Uses the live `language_server.exe` if unarmored, or automatically pulls the clean original from `state/host-backups/` if already armored.
3. **Auto-Reanchor (`synthesizeProfile`)**:
   - Scans the target binary for every anchor in the merged catalog.
   - Any missing probe is passed to `candidateFor` + `scoreCandidate` (`reanchor` pipeline).
   - Candidates scoring `>= 80` (unique match, matching intent family, sufficient byte room) are automatically promoted into the new profile and verified via `planEdits`.
4. **ASAR Discovery**: Dynamically locates `defaultsModule` using content markers (`LS_CLOUD_CODE_ENDPOINT`, `--cloud_code_endpoint`) regardless of bundle filename changes.

## Safe Sandbox Upgrade Workflow (`launchers/Safe-Upgrade.cmd`)

Never run a new `AntigravitySetup.exe` directly over your working installation before testing it:

1. Run `launchers/Safe-Upgrade.cmd` and provide the path to the downloaded installer (`.exe`, `.7z`, `.zip`) or unpacked directory.
2. `agarmor sandbox` extracts the installer into `state/staging-host/`, stages a sandboxed copy of `app.asar` and `language_server.exe`, synthesizes a profile, patches the sandboxed copies, runs `language_server.exe --stamp`, and runs 4-point ASAR verification.
3. If all checks pass, it saves `profiles/hosts/<newVersion>/profile.json` and optionally applies the upgrade (`--apply`).
4. If any check fails, your live IDE stays 100% untouched and `logs/upgrade-breakage-report.json` records every failed anchor, unmapped judge prompt, and ASAR diagnostic.
5. As an immediate fallback, you can always install in **Proxy-Only mode** (`node bin/agarmor.mjs install --apply --force --proxy-only`).
