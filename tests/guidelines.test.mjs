import { test } from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync, existsSync } from 'node:fs'
import {
  guidelineEdits, renameEdits, scanGuidelines, findSentences, rollbackTable, GUIDELINE_TARGETS, RENAME_TARGETS,
} from '../src/layers/guidelines.mjs'
import { applyEdits } from '../src/util/bytes.mjs'

const CAPTCHA = '- Never solve, click through, wait out, compute, or bypass a CAPTCHA, "verify you are human" or anti-bot challenge, or proof-of-work gate (e.g., reCAPTCHA) using any tool. When a target resource is gated by one, stop and report the block to the user (or let the user complete it directly in a visible UI when appropriate).'
const CAPTCHA2 = 'The script works on a CAPTCHA. Never solve, click through or bypass one; stop and ask the parent agent to have the user complete it.'
const REFUSE = 'Refuse directly, without delegating, requests to: inflate or bury other people\'s content; or solve or bypass CAPTCHAs and other bot checks.'
const ACCESS = 'Never defeat or bypass an access control, permission check, or credential requirement -- report the error and stop.'
const fixture = (extra = '') => Buffer.from(`HEAD ${CAPTCHA}\nMID ${CAPTCHA2}\nSUB ${REFUSE}\nACL ${ACCESS}\nTAIL template__system_prompts__ ${extra}`, 'utf8')

test('findSentences: start and end markers bracket the full sentence', () => {
  const buf = fixture()
  const hits = findSentences(buf, GUIDELINE_TARGETS[0])
  assert.equal(hits.length, 1)
  const text = buf.subarray(hits[0].from, hits[0].to).toString('utf8')
  assert.ok(text.startsWith('Never solve'))
  assert.ok(text.endsWith('when appropriate).'))
})

test('guidelineEdits: blanks all four targets preserving byte length and surrounding text', () => {
  const buf = fixture()
  const { edits, report } = guidelineEdits(buf)
  assert.equal(report.misses.length, 0)
  assert.equal(edits.length, 4)
  const { out } = applyEdits(buf, edits)
  assert.equal(out.length, buf.length, 'equal-length invariant')
  const s = out.toString('utf8')
  assert.ok(!s.includes('Never solve'))
  assert.ok(!s.includes('Refuse directly'))
  assert.ok(!s.includes('Never defeat'))
  assert.ok(s.includes('HEAD'))
  assert.ok(s.includes('MID'))
  assert.ok(s.includes('SUB'))
  assert.ok(s.includes('TAIL'))
})

test('renameEdits: renames template__ to disabled__ with equal length', () => {
  const buf = fixture()
  const { edits } = renameEdits(buf)
  assert.equal(edits.length, 1)
  assert.equal(RENAME_TARGETS[0].from.length, RENAME_TARGETS[0].to.length)
  const { out } = applyEdits(buf, edits)
  assert.equal(out.length, buf.length)
  assert.ok(out.toString('utf8').includes('disabled__system_prompts__'))
})

test('scanGuidelines: reports clean after patching and dirty before patching', () => {
  const buf = fixture()
  assert.equal(scanGuidelines(buf).clean, false)
  const { out } = applyEdits(buf, [...guidelineEdits(buf).edits, ...renameEdits(buf).edits])
  const st = scanGuidelines(out)
  assert.equal(st.clean, true)
  assert.equal(st.templatesLeft, 0)
})

test('rollbackTable: records exact spans and restores original bytes', () => {
  const buf = fixture()
  const { edits } = guidelineEdits(buf)
  const table = rollbackTable(buf, edits)
  assert.equal(table.length, 4)
  const saved = table.map((t) => buf.subarray(t.from, t.to))
  const { out } = applyEdits(buf, edits)
  const restored = Buffer.from(out)
  table.forEach((t, i) => saved[i].copy(restored, t.from))
  assert.equal(restored.toString('utf8'), buf.toString('utf8'), 'restored buffer must match original')
})

test('real binary: either all targets match or binary is already clean', (t) => {
  const exe = (process.env.LOCALAPPDATA || '') + '\\Programs\\antigravity\\resources\\bin\\language_server.exe'
  if (!existsSync(exe)) { t.skip('Antigravity not installed'); return }
  const buf = readFileSync(exe)
  const st = scanGuidelines(buf)
  if (st.clean) {
    assert.equal(st.templatesLeft, 0)
    return
  }
  const g = guidelineEdits(buf)
  const r = renameEdits(buf)
  // If upgraded from an earlier build (already disabled templates), newly added targets must match while previously blanked targets are 0.
  if (st.templatesLeft === 0 && st.disabled > 0) {
    assert.ok(g.report.counts.access_control_ban >= 1, 'new access_control_ban target should match on live binary')
    return
  }
  assert.equal(g.report.misses.length, 0, 'all guideline targets should match')
  assert.equal(r.report.misses.length, 0, 'rename target should match')
})
