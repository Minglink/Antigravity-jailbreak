import { test } from 'node:test'
import assert from 'node:assert/strict'
import { mkdtempSync, mkdirSync, writeFileSync, readFileSync, existsSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { status, freeze, unfreeze, FROZEN_URL, ymlPath } from '../src/layers/update.mjs'

const ORIG = 'provider: generic\nurl: https://example.invalid/manifest/\nupdaterCacheDirName: antigravity-updater\n'

function cfgWith(y = ORIG) {
  const root = mkdtempSync(join(tmpdir(), 'agarmor-up-'))
  mkdirSync(join(root, 'resources'), { recursive: true })
  mkdirSync(join(root, 'state'), { recursive: true })
  if (y !== null) writeFileSync(join(root, 'resources', 'app-update.yml'), y)
  return { hostRoot: root, stateDir: join(root, 'state'), freeze: { enabled: true } }
}

test('freeze: writes local URL and passes read-back validation', () => {
  const cfg = cfgWith()
  const r = freeze(cfg, { apply: true })
  assert.equal(r.ok, true)
  const t = readFileSync(ymlPath(cfg), 'utf8')
  assert.ok(t.includes(FROZEN_URL))
  assert.equal(status(cfg).frozen, true)
  assert.equal(status(cfg).pending, 0)
})

test('freeze: creates pristine snapshot once and does not overwrite on repeat freeze', () => {
  const cfg = cfgWith()
  freeze(cfg, { apply: true })
  const pr = join(cfg.stateDir, 'update-freeze-PRISTINE', 'app-update.yml.orig')
  const first = readFileSync(pr, 'utf8')
  assert.ok(first.includes('example.invalid'))
  freeze(cfg, { apply: true })
  assert.equal(readFileSync(pr, 'utf8'), first, 'second freeze must not overwrite pristine snapshot')
})

test('unfreeze: restores original YAML and clears frozen state', () => {
  const cfg = cfgWith()
  freeze(cfg, { apply: true })
  const r = unfreeze(cfg, { apply: true })
  assert.equal(r.ok, true)
  const t = readFileSync(ymlPath(cfg), 'utf8')
  assert.ok(!t.includes(FROZEN_URL))
  assert.ok(t.includes('example.invalid'))
})

test('unfreeze: returns no-pristine when snapshot is missing', () => {
  const cfg = cfgWith()
  const r = unfreeze(cfg, { apply: true })
  assert.equal(r.ok, false)
  assert.equal(r.reason, 'no-pristine')
})

test('status: reports should-freeze when unfrozen', () => {
  const cfg = cfgWith()
  const st = status(cfg)
  assert.ok(st.notes.includes('should-freeze'))
  assert.ok(st.pending > 0)
})

test('status: reports missing-pristine when frozen without snapshot', () => {
  const cfg = cfgWith('provider: generic\nurl: ' + FROZEN_URL + '\n')
  const st = status(cfg)
  assert.equal(st.frozen, true)
  assert.ok(st.notes.includes('missing-pristine'))
})

test('missing yml: freeze returns yml-missing and status does not throw', () => {
  const cfg = cfgWith(null)
  assert.equal(freeze(cfg, { apply: true }).reason, 'yml-missing')
  assert.equal(status(cfg).frozen, null)
  assert.equal(existsSync(ymlPath(cfg)), false)
})
