// Platform abstraction (Windows & macOS darwin support, originally contributed by Oyetomi).
// Windows behavior remains unchanged; darwin branches activate only when process.platform === 'darwin'.
import { execFileSync } from 'node:child_process'
import { existsSync } from 'node:fs'
import { homedir } from 'node:os'
import { basename, dirname, join } from 'node:path'

export const IS_MAC = process.platform === 'darwin'
export const IS_WIN = process.platform === 'win32'
export const HOME = homedir()

/** Strip .exe suffix on macOS process names (e.g., 'Antigravity.exe' -> 'Antigravity'). */
export const shortName = (name) => String(name || '').replace(/\.exe$/i, '')

/** Resolve outer .app bundle path from Contents directory (passthrough on non-bundle paths). */
export function appBundleOf(hostRoot) {
  if (!hostRoot) return hostRoot
  return basename(hostRoot) === 'Contents' ? dirname(hostRoot) : hostRoot
}

/** Ad-hoc codesign a single Mach-O binary on macOS (required on arm64 to avoid AMFI SIGKILL). */
export function adhocSignFile(file) {
  if (!IS_MAC || !file) return { ok: false, skipped: true }
  try {
    execFileSync('codesign', ['--force', '--sign', '-', file], { stdio: 'ignore', timeout: 120000 })
    return { ok: true }
  } catch (e) {
    return { ok: false, err: e.message }
  }
}

/**
 * Re-sign the macOS .app bundle after modifying app.asar, language_server, or app-update.yml.
 * Signs standalone Resources/bin/language_server Mach-O first (codesign --deep treats it only
 * as a resource, leaving an invalidated signature that triggers AMFI SIGKILL), then deep-signs bundle.
 */
export function signAppBundle(cfg) {
  if (!IS_MAC || !cfg?.hostRoot) return { ok: false, skipped: true }
  const bundle = appBundleOf(cfg.hostRoot)
  if (!bundle.endsWith('.app')) return { ok: false, skipped: true }
  if (!existsSync(join(bundle, 'Contents', 'MacOS'))) return { ok: false, skipped: true }
  if (cfg.binaryPath && existsSync(cfg.binaryPath)) {
    const ls = adhocSignFile(cfg.binaryPath)
    if (!ls.ok) return { ok: false, bundle, err: 'language_server ad-hoc sign failed: ' + ls.err }
  }
  try {
    execFileSync('codesign', ['--force', '--deep', '--sign', '-', bundle], { stdio: 'ignore', timeout: 300000 })
    return { ok: true, bundle }
  } catch (e) {
    return { ok: false, bundle, err: e.message }
  }
}
