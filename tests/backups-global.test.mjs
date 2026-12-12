import { test } from 'node:test'
import assert from 'node:assert/strict'
import { mkdtempSync, writeFileSync, mkdirSync, readFileSync, rmSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import {
  saveOriginal, originalKeyFor, hasOriginalFor, getOriginal, listOriginals, globalBackupDir, restoreOriginal,
} from '../src/state/backups.mjs'

const TEST_STORE = mkdtempSync(join(tmpdir(), 'agarmor-global-store-'))
process.env.AGARMOR_BACKUP_DIR = TEST_STORE

const mkCfg = () => {
  const root = mkdtempSync(join(tmpdir(), 'agarmor-bk-kit-'))
  const backupDir = join(root, 'state', 'host-backups')
  mkdirSync(backupDir, { recursive: true })
  return { root, backupDir }
}

test('global backups: AGARMOR_BACKUP_DIR isolates global store path', () => {
  assert.equal(globalBackupDir(), TEST_STORE)
})

test('global backups: original saved under kit A is discovered and restored from kit B', () => {
  const cfgA = mkCfg()
  const cfgB = mkCfg()
  const hostDir = mkdtempSync(join(tmpdir(), 'agarmor-host-bin-'))
  const exe = join(hostDir, 'language_server.exe')
  const orig = Buffer.from('ORIGINAL-BINARY-CONTENT-' + Date.now())
  writeFileSync(exe, orig)

  try {
    saveOriginal(cfgA, exe, orig, { why: 'test-v22' })
    const key = originalKeyFor(cfgB, exe)
    assert.ok(key, 'kit B must locate backup saved by kit A for the same host path')
    assert.equal(hasOriginalFor(cfgB, exe), true)
    assert.equal(getOriginal(cfgB, key).buf.toString(), orig.toString())

    writeFileSync(exe, 'ARMORED-BINARY-CONTENT')
    const r = restoreOriginal(cfgB, exe)
    assert.ok(r, 'kit B must restore original binary')
    assert.equal(readFileSync(exe).toString(), orig.toString())
  } finally {
    rmSync(cfgA.root, { recursive: true, force: true })
    rmSync(cfgB.root, { recursive: true, force: true })
    rmSync(hostDir, { recursive: true, force: true })
  }
})

test('global backups: listOriginals deduplicates entries across global and kit stores', () => {
  const cfg = mkCfg()
  const f = join(cfg.root, 'x.exe')
  const buf = Buffer.from('DEDUPE-' + Date.now())
  try {
    writeFileSync(f, buf)
    saveOriginal(cfg, f, buf)
    const list = listOriginals(cfg)
    const keys = list.map((m) => m.key)
    assert.equal(new Set(keys).size, keys.length)
    assert.ok(keys.length >= 1)
  } finally {
    rmSync(cfg.root, { recursive: true, force: true })
  }
})
