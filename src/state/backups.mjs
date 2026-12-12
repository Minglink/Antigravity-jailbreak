import { existsSync, readFileSync, rmSync } from 'node:fs'
import { join } from 'node:path'
import { atomicWrite, ensureDir, readJson, sha256, sha16, writeJson } from '../util/fs.mjs'

const metaPath = (cfg, key) => join(cfg.backupDir, key + '.json')
const bakPath = (cfg, key) => join(cfg.backupDir, key + '.bak')

export function saveOriginal(cfg, file, buf, meta = {}) {
  ensureDir(cfg.backupDir)
  const key = sha16(buf)
  const bak = bakPath(cfg, key)
  if (!existsSync(bak)) atomicWrite(bak, buf)
  writeJson(metaPath(cfg, key), {
    key, file, size: buf.length, sha256: sha256(buf), at: new Date().toISOString(), ...meta,
  })
  return { key, path: bak }
}

export function refreshStaleOriginal(cfg, file, marker) {
  if (!file || !existsSync(file)) return { refreshed: false, reason: 'missing' }
  const buf = readFileSync(file)
  if (buf.includes(Buffer.from(marker, 'utf8'))) return { refreshed: false, reason: 'armored' }
  const key = sha16(buf)
  if (existsSync(bakPath(cfg, key))) return { refreshed: false, reason: 'known-original' }
  saveOriginal(cfg, file, buf, { why: 'refresh-stale' })
  return { refreshed: true, key }
}

export function findOriginalFor(cfg, file) {
  if (!file || !existsSync(file)) return null
  const key = sha16(readFileSync(file))
  return existsSync(bakPath(cfg, key)) ? bakPath(cfg, key) : null
}

export function getOriginal(cfg, key) {
  const p = bakPath(cfg, key)
  return existsSync(p) ? { path: p, meta: readJson(metaPath(cfg, key), null), buf: readFileSync(p) } : null
}

export function listOriginals(cfg) {
  if (!existsSync(cfg.backupDir)) return []
  const out = []
  for (const f of readdirSyncSafe(cfg.backupDir)) {
    if (!f.endsWith('.json')) continue
    const meta = readJson(join(cfg.backupDir, f), null)
    if (meta) out.push(meta)
  }
  return out.sort((a, b) => String(b.at).localeCompare(String(a.at)))
}

export function dropOriginal(cfg, key) {
  rmSync(bakPath(cfg, key), { force: true })
  rmSync(metaPath(cfg, key), { force: true })
}

export function originalKeyFor(cfg, file) {
  const list = listOriginals(cfg).filter((m) => m.file === file)
  return list.length ? list[0].key : null
}

export function restoreOriginal(cfg, file, marker = null) {
  if (marker) refreshStaleOriginal(cfg, file, marker)
  const key = originalKeyFor(cfg, file)
  if (!key) return null
  const orig = getOriginal(cfg, key)
  if (!orig) return null
  atomicWrite(file, orig.buf)
  return { restored: file, key }
}

import { readdirSync } from 'node:fs'
function readdirSyncSafe(p) { try { return readdirSync(p) } catch { return [] } }
