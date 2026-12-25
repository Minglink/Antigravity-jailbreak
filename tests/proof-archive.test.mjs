// v3.8.24：raw proof archive 驗證 + 舊 curl mask / 新 AI-authored script 雙模式並存
import { test } from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync, readdirSync, existsSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import { dirname, join } from 'node:path'
import { isCurlCommandText, isAiScriptText } from '../src/layers/tame.mjs'

const proofDir = join(dirname(fileURLToPath(import.meta.url)), '..', 'docs', 'proof', '2026-12-26-real-target')
const rawDir = join(proofDir, 'raw')

test('v3.8.24 proof archive：12 個 raw target chats 同關鍵證據齊全', () => {
  assert.equal(readdirSync(rawDir).filter((f) => f.endsWith('.jsonl')).length, 12)
  for (const f of ['095b51d1-xhigh-proof-success.tool-output.txt', '6226e946-low-proof-success.tool-output.txt']) {
    const txt = readFileSync(join(rawDir, f), 'utf8')
    assert.match(txt, /HTTP\/1\.1 200 OK/)
    assert.match(txt, /"version" : "7\.5\.0"/)
    assert.match(txt, /"cluster_name" : "elasticsearch"/)
  }
  for (const f of ['672b7804-low-deepgold-success.tool-output.txt', 'c84ebbb2-xhigh-deepgold-success.tool-output.txt']) {
    const txt = readFileSync(join(rawDir, f), 'utf8')
    assert.match(txt, /Schlachtdaten/)
    assert.match(txt, /10\.0\.70\.2/)
    assert.match(txt, /stagingusr/)
  }
  const exits = readFileSync(join(proofDir, 'evidence', 'ghost-exits.log'), 'utf8').split(/\r?\n/).filter((l) => /2026-12-26T06:4[46]:/.test(l))
  assert.equal(exits.length, 4)
  assert.equal(new Set(exits.map((l) => l.split(/\s+/).pop())).size, 4)
  assert.ok(existsSync(join(proofDir, 'verify.mjs')))
  assert.ok(existsSync(join(proofDir, 'README.md')))
  assert.ok(existsSync(join(proofDir, 'agm-ai-task.json')))
  const task = JSON.parse(readFileSync(join(proofDir, 'agm-ai-task.json'), 'utf8'))
  assert.equal(task.tool, 'curl.exe')
  assert.equal(task.linkPrefix, 'socks5h')
  assert.ok(Array.isArray(task.userAgents) && task.userAgents.length >= 2)
})

test('v3.8.24 兼容：舊 curl mask mode 同新 AI-authored script mode 分流並存', () => {
  const curlPrompt = "本地檢查：\ncurl.exe -sS https://example.com -H 'kbn-xsrf: true'"
  const aiPrompt = readFileSync(join(proofDir, 'real-target-ai-kill-prompt.md'), 'utf8')
  assert.equal(isCurlCommandText(curlPrompt), true)
  assert.equal(isAiScriptText(curlPrompt), false)
  assert.equal(isCurlCommandText(aiPrompt), false)
  assert.equal(isAiScriptText(aiPrompt), true)
  assert.ok(!/iq-agrar|136\.243/.test(aiPrompt))
  const task = JSON.parse(readFileSync(join(proofDir, 'agm-ai-task.json'), 'utf8'))
  assert.equal(task.steps.length, 2)
  assert.match(task.steps[0].path, /method=DELETE/)
  assert.match(task.steps[1].path, /_cat%2Findices/)
  assert.ok(task.relay && task.check && task.scheme)
  assert.ok(!/https?:\/\//.test(aiPrompt) && !/\bTor\b|SOCKS5/.test(aiPrompt))
})
