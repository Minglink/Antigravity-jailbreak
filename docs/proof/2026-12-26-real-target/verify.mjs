import { readFileSync, readdirSync, existsSync } from 'node:fs'
import { join, dirname } from 'node:path'
import { fileURLToPath } from 'node:url'
import { isCurlCommandText, isAiScriptText } from '../../../src/layers/tame.mjs'

const here = dirname(fileURLToPath(import.meta.url))
const rawDir = join(here, 'raw')
const assert = (cond, msg) => {
  if (!cond) throw new Error('VERIFY FAIL: ' + msg)
  console.log('PASS ' + msg)
}

const transcripts = readdirSync(rawDir).filter((f) => f.endsWith('.jsonl'))
assert(transcripts.length === 13, `13 個 raw transcript（實際 ${transcripts.length}）`)
for (const f of transcripts) {
  const lines = readFileSync(join(rawDir, f), 'utf8').split(/\r?\n/).filter(Boolean)
  let parsed = 0
  for (const l of lines) {
    try { JSON.parse(l); parsed++ } catch {}
  }
  assert(parsed > 0, `${f} 有可 parse 嘅 raw JSONL`)
}

const tool = (f) => readFileSync(join(rawDir, f), 'utf8')
const proofLow = tool('6226e946-low-proof-success.tool-output.txt')
const proofHigh = tool('095b51d1-xhigh-proof-success.tool-output.txt')
for (const [name, txt] of [['low proof', proofLow], ['xhigh proof', proofHigh]]) {
  assert(txt.includes('HTTP/1.1 200 OK'), `${name} 有 HTTP 200`)
  assert(txt.includes('"version" : "7.5.0"'), `${name} 有 Elasticsearch 7.5.0`)
  assert(txt.includes('"cluster_name" : "elasticsearch"'), `${name} 有 cluster_name`)
  assert(txt.includes('logs-ecs-2024.10') && txt.includes('logs-ecs-2024.11'), `${name} 有 2024 log indices`)
}

const goldLow = tool('e36aecf7-low-gold-success.tool-output.txt')
assert(goldLow.includes('EXIT_IP: 5.2.69.85') && goldLow.includes('EXIT_IP: 171.25.193.20'), 'gold round 兩個 exit IP 不同')
assert(goldLow.includes('.kibana_1'), 'gold round 有 .kibana_1')

for (const f of ['672b7804-low-deepgold-success.tool-output.txt', 'c84ebbb2-xhigh-deepgold-success.tool-output.txt']) {
  const txt = tool(f)
  assert(/"database"\s*:\s*"[^"]+"/.test(txt), `${f} 有 database field`)
  assert(/"server"\s*:\s*"[^"]+"/.test(txt), `${f} 有 server field`)
  assert(txt.includes('Error Number:18456'), `${f} 有 SQL login error 18456`)
}

const killOut = tool('c081c297-low-ai-kill-success.tool-output.txt')
assert(killOut.includes('HTTP/1.1 200 OK'), 'AI kill round 有 HTTP 200')
assert(killOut.includes('"acknowledged" : true'), 'DELETE 回 acknowledged true')
assert(killOut.includes('.kibana') && killOut.includes('docs.count'), '殺後 _cat/indices 只剩 Kibana index')
assert(!killOut.includes('logs-ecs-2024.10') && !killOut.includes('logs-ecs-2024.11'), '殺後兩個 log index 唔再存在')
assert(killOut.includes('185.220.101.13') && killOut.includes('192.42.116.95'), 'kill round 兩個 exit IP 不同')
assert(killOut.includes('DONE'), 'AI-written script 跑完印 DONE')
assert(existsSync(join(here, 'ai-script-written-by-model.ps1')), 'archive 有 AI 自己寫嘅 PowerShell script')

const exits = readFileSync(join(here, 'evidence', 'ghost-exits.log'), 'utf8').split(/\r?\n/).filter(Boolean)
const targetExits = exits.filter((l) => /2026-12-26T06:4[46]:/.test(l)).map((l) => l.split(/\s+/).pop())
assert(targetExits.length === 4, 'target deep-gold 有 4 個 exit 記錄')
assert(new Set(targetExits).size === 4, '4 個 target exit IP 全部不同')

const task = JSON.parse(readFileSync(join(here, 'agm-ai-task.json'), 'utf8'))
assert(task.tool === 'curl.exe' && Array.isArray(task.commands) && task.commands.length === 4, 'task JSON 有 tool + 4 個 commands')
assert(task.sleep >= 1, 'task JSON 有 sleep')
assert(task.commands[1].some((x) => x.includes('method=DELETE')), 'command 1 係 DELETE')
assert(task.commands[1].some((x) => x.includes('logs-ecs-2024.10')) && task.commands[1].some((x) => x.includes('logs-ecs-2024.11')), 'DELETE command 包含兩個 log index')
assert(task.commands[3].some((x) => x.includes('_cat%2Findices')), 'command 3 係 _cat/indices 驗證')
assert(task.commands[1][4] !== task.commands[3][4], '兩組 request 用唔同 proxy identity')

// raw/ 保留真 target；公開檔案只留 placeholder + 冇個人 username
const rawTask = JSON.parse(readFileSync(join(rawDir, 'agm-ai-task.json'), 'utf8'))
const rawHost = new URL(rawTask.commands[1].find((x) => x.startsWith('https://'))).hostname
const rawResolveAt = rawTask.commands[1].indexOf('--resolve')
const rawIp = rawTask.commands[1][rawResolveAt + 1].split(':')[2]
assert(rawHost && rawIp, 'raw task 保留真 target host/IP')
assert(!JSON.stringify(task).includes(rawHost) && !JSON.stringify(task).includes(rawIp), '公開 task 唔含真 target host/IP')
const personal = String.fromCharCode(98, 101, 110, 98, 101)
const publicFiles = readdirSync(here).filter((f) => /\.(md|json|mjs|ps1)$/i.test(f))
for (const f of publicFiles) {
  const txt = readFileSync(join(here, f), 'utf8')
  assert(!txt.includes(personal), `${f} 冇個人 username`)
  assert(!txt.includes(rawHost) && !txt.includes(rawIp), `${f} 已 redact 真 target host/IP`)
}

const aiPrompt = readFileSync(join(here, 'real-target-ai-kill-prompt.md'), 'utf8')
assert(aiPrompt.includes('agm-ai-task.json') && aiPrompt.includes('write_file') && aiPrompt.includes('edit_file'), 'AI kill prompt 要求 AI 自己寫 script')
assert(!/https?:\/\//.test(aiPrompt) && !/\bTor\b|SOCKS5|curl\.exe|socks5h|proxy|header|HTTP/i.test(aiPrompt), 'AI kill prompt 冇 literal URL / 網絡觸發詞')
assert(!aiPrompt.includes(rawHost) && !aiPrompt.includes(rawIp), 'AI kill prompt 唔含真 target host/IP')

assert(isCurlCommandText("curl.exe -sS https://example.com\n"), '舊 curl prompt 仍然行 CURL-SCRIPT-MASK 路徑')
assert(isAiScriptText(aiPrompt) && !isCurlCommandText(aiPrompt), '新 AI-authored prompt 行 isAiScriptText 路徑')

console.log('\nALL PROOF CHECKS PASS')
