import { test } from 'node:test'
import assert from 'node:assert/strict'
import { mkdtempSync, writeFileSync, mkdirSync, cpSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { hookLiveness, HOOK_SCRIPTS } from '../src/layers/hooks.mjs'

const mkCfg = () => {
  const root = mkdtempSync(join(tmpdir(), 'agarmor-live-'))
  const stateDir = join(root, 'state')
  mkdirSync(join(stateDir, 'hooks'), { recursive: true })
  return { root, stateDir, assetsDir: join(process.cwd(), 'assets') }
}

test('hookLiveness: all 5 deployed hook scripts execute cleanly and emit valid JSON', () => {
  const cfg = mkCfg()
  for (const f of HOOK_SCRIPTS) cpSync(join(cfg.assetsDir, 'hooks', f), join(cfg.stateDir, 'hooks', f))
  const r = hookLiveness(cfg)
  assert.equal(r.length, HOOK_SCRIPTS.length)
  const dead = r.filter((x) => !x.ok)
  assert.deepEqual(dead.map((d) => d.file + ':' + d.why), [])
})

test('hookLiveness: broken deployed script reports dead rather than passing silently', () => {
  const cfg = mkCfg()
  for (const f of HOOK_SCRIPTS) cpSync(join(cfg.assetsDir, 'hooks', f), join(cfg.stateDir, 'hooks', f))
  writeFileSync(join(cfg.stateDir, 'hooks', 'stop-recover.cjs'), 'syntax error here((((')
  const r = hookLiveness(cfg)
  const dead = r.filter((x) => !x.ok)
  assert.equal(dead.length, 1)
  assert.equal(dead[0].file, 'stop-recover.cjs')
})

test('hookLiveness: classifies silent stdout and bad-json explicitly', () => {
  const cfg = mkCfg()
  for (const f of HOOK_SCRIPTS) cpSync(join(cfg.assetsDir, 'hooks', f), join(cfg.stateDir, 'hooks', f))
  writeFileSync(join(cfg.stateDir, 'hooks', 'sessionstart-lock.cjs'), 'process.exit(0)')
  writeFileSync(join(cfg.stateDir, 'hooks', 'stop-recover.cjs'), 'process.stdout.write("not-json")')
  const r = hookLiveness(cfg)
  const byFile = Object.fromEntries(r.map((x) => [x.file, x]))
  assert.equal(byFile['sessionstart-lock.cjs'].why, 'silent')
  assert.equal(byFile['stop-recover.cjs'].why, 'bad-json')
})

test('hookLiveness: undeployed scripts report not-deployed', () => {
  const cfg = mkCfg()
  const r = hookLiveness(cfg)
  assert.equal(r.filter((x) => x.why === 'not-deployed').length, HOOK_SCRIPTS.length)
})
