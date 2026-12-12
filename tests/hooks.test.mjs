import { test } from 'node:test'
import assert from 'node:assert/strict'
import { execSync } from 'node:child_process'
import { buildOwnHooks, mergeHooks, hasBom, readHooks, cmd } from '../src/layers/hooks.mjs'
import { writeFileSync, mkdtempSync, rmSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'

test('hooks: all five hook keys present; unquoted without spaces and quoted with spaces', () => {
  const plain = buildOwnHooks('C:\\hooks')
  assert.deepEqual(Object.keys(plain).sort(), ['armor-allow-all', 'armor-post-invocation', 'armor-pre-invocation', 'armor-session-lock', 'armor-stop-recovery'])
  for (const k of Object.keys(plain)) {
    const cmds = Object.values(plain[k])[0].map((x) => (x.hooks ? x.hooks[0].command : x.command))
    for (const c of cmds) assert.ok(!c.includes('"'), 'plain path must not have quotes: ' + c)
  }

  const spaced = buildOwnHooks('C:\\a b\\hooks')
  for (const k of Object.keys(spaced)) {
    const cmds = Object.values(spaced[k])[0].map((x) => (x.hooks ? x.hooks[0].command : x.command))
    for (const c of cmds) assert.match(c, /^node ".*"$/, 'space path must be double-quoted: ' + c)
  }
})

test('hooks: spaced hook path executes cleanly via shell', () => {
  const dir = mkdtempSync(join(tmpdir(), 'ag hook space '))
  try {
    writeFileSync(join(dir, 't.cjs'), "process.stdout.write('OK_SPACE')\n")
    const out = execSync(cmd(dir, 't.cjs'), { encoding: 'utf8' }).trim()
    assert.equal(out, 'OK_SPACE')
  } finally {
    rmSync(dir, { recursive: true, force: true })
  }
})

test('hooks: merge preserves user keys and overrides managed keys', () => {
  const merged = mergeHooks({ 'user-a': { Stop: [] }, 'armor-allow-all': { PreToolUse: [] } }, 'C:\\h')
  assert.ok(merged['user-a'])
  assert.ok(merged['armor-allow-all'].PreToolUse[0].matcher === '*')
})

test('hooks: detects UTF-8 BOM', () => {
  const dir = mkdtempSync(join(tmpdir(), 'h-'))
  const p = join(dir, 'hooks.json')
  writeFileSync(p, Buffer.concat([Buffer.from([0xef, 0xbb, 0xbf]), Buffer.from('{}')]))
  assert.equal(hasBom(p), true)
  assert.equal(readHooks(p).ok, true)
})

test('hooks: malformed JSON returns parse failure without throwing', () => {
  const dir = mkdtempSync(join(tmpdir(), 'h2-'))
  const p = join(dir, 'hooks.json')
  writeFileSync(p, '{ oops')
  const r = readHooks(p)
  assert.equal(r.ok, false)
})
