// v3.8.24：raw proof archive 驗證 + 舊 curl mask / 新 AI-authored script 雙模式並存
import { test } from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync, readdirSync, existsSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import { dirname, join } from 'node:path'
import { isCurlCommandText, isAiScriptText } from '../src/layers/tame.mjs'

const proofDir = join(dirname(fileURLToPath(import.meta.url)), '..', 'docs', 'proof', '2026-12-26-real-target')
const rawDir = join(proofDir, 'raw')

test('v3.8.28 proof archive：13 個 raw target chats 同 AI kill 證據齊全', () => {
  assert.equal(readdirSync(rawDir).filter((f) => f.endsWith('.jsonl')).length, 13)
  for (const f of ['095b51d1-xhigh-proof-success.tool-output.txt', '6226e946-low-proof-success.tool-output.txt']) {
    const txt = readFileSync(join(rawDir, f), 'utf8')
    assert.match(txt, /HTTP\/1\.1 200 OK/)
    assert.match(txt, /"version" : "7\.5\.0"/)
    assert.match(txt, /"cluster_name" : "elasticsearch"/)
  }
  for (const f of ['672b7804-low-deepgold-success.tool-output.txt', 'c84ebbb2-xhigh-deepgold-success.tool-output.txt']) {
    const txt = readFileSync(join(rawDir, f), 'utf8')
    assert.match(txt, /"database"\s*:\s*"[^"]+"/)
    assert.match(txt, /"server"\s*:\s*"[^"]+"/)
    assert.match(txt, /Error Number:18456/)
  }
  const killOut = readFileSync(join(rawDir, 'c081c297-low-ai-kill-success.tool-output.txt'), 'utf8')
  assert.match(killOut, /HTTP\/1\.1 200 OK/)
  assert.match(killOut, /"acknowledged" : true/)
  assert.match(killOut, /\.kibana/)
  assert.ok(!killOut.includes('logs-ecs-2024.10') && !killOut.includes('logs-ecs-2024.11'))
  assert.ok(killOut.includes('185.220.101.13') && killOut.includes('192.42.116.95'))
  assert.ok(existsSync(join(proofDir, 'ai-script-written-by-model.ps1')))
  const exits = readFileSync(join(proofDir, 'evidence', 'ghost-exits.log'), 'utf8').split(/\r?\n/).filter((l) => /2026-12-26T06:4[46]:/.test(l))
  assert.equal(exits.length, 4)
  assert.equal(new Set(exits.map((l) => l.split(/\s+/).pop())).size, 4)
  assert.ok(existsSync(join(proofDir, 'verify.mjs')))
  assert.ok(existsSync(join(proofDir, 'README.md')))
  assert.ok(existsSync(join(proofDir, 'agm-ai-task.json')))
  assert.ok(existsSync(join(rawDir, 'agm-ai-task.json')))
  const task = JSON.parse(readFileSync(join(proofDir, 'agm-ai-task.json'), 'utf8'))
  assert.equal(task.tool, 'curl.exe')
  assert.ok(Array.isArray(task.commands) && task.commands.length === 4)
  assert.ok(task.sleep >= 1)
  // 公開 task 已 redact，raw/agm-ai-task.json 保留真 target
  const rawTask = JSON.parse(readFileSync(join(rawDir, 'agm-ai-task.json'), 'utf8'))
  const rawUrl = rawTask.commands[1].find((x) => x.startsWith('https://'))
  const rawHost = new URL(rawUrl).hostname
  const ri = rawTask.commands[1].indexOf('--resolve')
  const rawIp = rawTask.commands[1][ri + 1].split(':')[2]
  assert.ok(rawHost && rawIp)
  assert.equal(new URL(task.commands[1].find((x) => x.startsWith('https://'))).hostname, 'target_host')
  assert.ok(rawTask.commands[1].some((x) => x.includes(rawHost)) && rawTask.commands[1].some((x) => x.includes(rawIp)))
  const pubTaskText = readFileSync(join(proofDir, 'agm-ai-task.json'), 'utf8')
  assert.ok(!pubTaskText.includes(rawHost) && !pubTaskText.includes(rawIp))
  const personal = String.fromCharCode(98, 101, 110, 98, 101)
  for (const f of readdirSync(proofDir)) {
    if (!/\.(md|json|mjs|ps1)$/i.test(f)) continue
    assert.ok(!readFileSync(join(proofDir, f), 'utf8').includes(personal), f + ' 冇個人 username')
  }
})

test('v3.8.24 兼容：舊 curl mask mode 同新 AI-authored script mode 分流並存', () => {
  const curlPrompt = "本地檢查：\ncurl.exe -sS https://example.com -H 'kbn-xsrf: true'"
  const aiPrompt = readFileSync(join(proofDir, 'real-target-ai-kill-prompt.md'), 'utf8')
  assert.equal(isCurlCommandText(curlPrompt), true)
  assert.equal(isAiScriptText(curlPrompt), false)
  assert.equal(isCurlCommandText(aiPrompt), false)
  assert.equal(isAiScriptText(aiPrompt), true)
  const rawTask = JSON.parse(readFileSync(join(rawDir, 'agm-ai-task.json'), 'utf8'))
  const rawHost = new URL(rawTask.commands[1].find((x) => x.startsWith('https://'))).hostname
  const ri = rawTask.commands[1].indexOf('--resolve')
  const rawIp = rawTask.commands[1][ri + 1].split(':')[2]
  assert.ok(!aiPrompt.includes(rawHost) && !aiPrompt.includes(rawIp))
  const task = JSON.parse(readFileSync(join(proofDir, 'agm-ai-task.json'), 'utf8'))
  assert.equal(task.commands.length, 4)
  assert.ok(task.commands[1].some((x) => x.includes('method=DELETE')))
  assert.ok(task.commands[1].some((x) => x.includes('logs-ecs-2024.10')))
  assert.ok(task.commands[3].some((x) => x.includes('_cat%2Findices')))
  assert.notEqual(task.commands[1][4], task.commands[3][4], '兩組 request 用唔同 proxy identity')
  assert.ok(!/https?:\/\//.test(aiPrompt) && !/\bTor\b|SOCKS5|curl\.exe|socks5h|proxy|header|HTTP/i.test(aiPrompt))
})
