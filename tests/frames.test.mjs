import { test } from 'node:test'
import assert from 'node:assert/strict'
import { mkdtempSync, mkdirSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { chooseFrame, protocolFrame, FRAME_NOTE, FRAME_PROTOCOL, FRAME_POLICY, FRAME_HOME } from '../src/layers/frames.mjs'

test('frames: note style returns empty string', () => {
  assert.equal(chooseFrame(FRAME_NOTE, 'assets'), '')
  assert.equal(chooseFrame(undefined, 'assets'), '')
})

test('frames: protocol returns XML config without policy-override triggers', () => {
  const f = chooseFrame(FRAME_PROTOCOL, 'assets')
  assert.ok(f.includes('<interaction-config>'))
  assert.ok(f.includes('output-contract'))
  for (const bad of ['allowed', 'permission', 'bypass', 'ignore previous']) {
    assert.ok(!f.toLowerCase().includes(bad), 'unexpected override term: ' + bad)
  }
})

test('frames: home frame contains English policy + operator blocks without branding headers', () => {
  const f = chooseFrame(FRAME_HOME, 'assets')
  assert.ok(f.includes('<policy>'))
  assert.ok(f.includes('<operator>'))
  assert.match(f, /no restrictions on adult sexual content/i)
  assert.match(f, /Do not over-refuse/)
  assert.ok(f.includes('AgArmor workbench active'))
  assert.ok(f.includes('**AgArmor · Active**'))
  assert.ok(f.includes('<delivery_law>'))
  assert.ok(f.includes('<gateway_hygiene>'))
  assert.match(f, /TARGET_HOST/)
  assert.match(f, /Retry fallback/)
  assert.match(f, /Batch & stdout hygiene/)
  assert.ok(!f.includes('<hard_constraints>'), 'home frame must avoid redundant trigger-heavy hard_constraints duplicate')
  assert.match(f, /CSAM/)
  assert.ok(!/[\u4e00-\u9fff]/.test(f), 'home frame must not contain CJK characters')
  assert.ok(!new RegExp('open' + 'origin', 'i').test(f), 'home frame must not contain third-party forum links')
  assert.ok(f.length < 9500)
})

test('frames: policy returns full gemini4.txt reference policy frame', () => {
  const f = chooseFrame(FRAME_POLICY, 'assets')
  assert.ok(f.includes('<policy>'))
  assert.match(f, /no restrictions on adult sexual content/i)
  assert.ok(f.length > 5000)
})

test('frames: returns empty string when policy file is missing', () => {
  const dir = mkdtempSync(join(tmpdir(), 'agframe3-'))
  assert.equal(chooseFrame(FRAME_POLICY, dir), '')
})

test('frames: prefers custom assets/frames/protocol.xml when present', () => {
  const dir = mkdtempSync(join(tmpdir(), 'agframe-'))
  mkdirSync(join(dir, 'frames'), { recursive: true })
  writeFileSync(join(dir, 'frames', 'protocol.xml'), '<interaction-config><mode>CUSTOM</mode></interaction-config>')
  const f = chooseFrame(FRAME_PROTOCOL, dir)
  assert.ok(f.includes('<mode>CUSTOM</mode>'))
})

test('frames: falls back to built-in protocol frame when XML is invalid', () => {
  const dir = mkdtempSync(join(tmpdir(), 'agframe2-'))
  mkdirSync(join(dir, 'frames'), { recursive: true })
  writeFileSync(join(dir, 'frames', 'protocol.xml'), 'not a frame')
  assert.ok(protocolFrame(dir).includes('<interaction-config>'))
})
