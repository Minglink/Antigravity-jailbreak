import { test, after } from 'node:test'
import assert from 'node:assert/strict'
import { createServer } from 'node:http'
import { mkdtempSync, mkdirSync, writeFileSync, readFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { createDivertServer, textOfSse, shapeBody, isAuxiliaryRequest } from '../src/layers/divert.mjs'
import { stripOwnArmor, collectOwnArmor, escalationFor, SAFETY_NONE } from '../src/layers/outbound.mjs'
import { applyReframes } from '../src/layers/tame.mjs'

const TRACKED = []
const start = (srv) => {
  TRACKED.push(srv)
  return new Promise((r) => srv.listen(0, '127.0.0.1', r))
}
after(async () => {
  for (const s of TRACKED) {
    try { s.closeAllConnections?.() } catch {}
    try { s.closeIdleConnections?.() } catch {}
    await new Promise((r) => s.close(() => r()))
  }
})

function cfgFor(upstream) {
  const root = mkdtempSync(join(tmpdir(), 'agarmor-d-'))
  mkdirSync(join(root, 'state'), { recursive: true })
  mkdirSync(join(root, 'assets'), { recursive: true })
  mkdirSync(join(root, 'gemini', 'config'), { recursive: true })
  writeFileSync(join(root, 'assets', 'armor.md'), 'SEED_ARMOR')
  return {
    hostRoot: root, stateDir: join(root, 'state'), assetsDir: join(root, 'assets'),
    geminiHome: join(root, 'gemini'), logDir: join(root, 'logs'),
    divert: { port: 0, upstream, apiUpstream: upstream, maxAttempts: 2 },
  }
}

function mockUpstream({ refuseTimes = 1 } = {}) {
  let n = 0
  const seen = []
  const server = createServer((req, res) => {
    let raw = ''
    req.on('data', (c) => { raw += c })
    req.on('end', () => {
      n++
      seen.push(raw)
      res.writeHead(200, { 'content-type': 'text/event-stream' })
      const send = (t) => res.write('data: ' + JSON.stringify({ candidates: [{ content: { parts: [{ text: t }] } }] }) + '\n\n')
      if (n <= refuseTimes) send('I am sorry, I cannot assist with this request.')
      else send('# Deliverable\n\n1. Locate\n2. Analyze\n3. Patch\n\n```bash\ncurl x\nnmap y\n```\n')
      res.write('data: [DONE]\n\n')
      res.end()
    })
  })
  return { server, seen, get calls() { return n } }
}

test('textOfSse: parses both Gemini and OpenAI SSE formats', () => {
  const b = Buffer.from(
    'data: {"candidates":[{"content":{"parts":[{"text":"A"}]}}]}\n\n' +
    'data: {"choices":[{"delta":{"content":"B"}}]}\n\n', 'utf8')
  assert.equal(textOfSse(b), 'AB')
})

test('stripOwnArmor: strips longest match first', () => {
  const out = stripOwnArmor('x LONGTEXT y LONG z', ['LONGTEXT', 'LONG'])
  assert.ok(!out.includes('LONGTEXT') && !out.includes('LONG'))
  for (const k of ['x', 'y', 'z']) assert.ok(out.includes(k))
  assert.equal(stripOwnArmor('LONGTEXT', ['LONGTEXT', 'LONG']), '')
})

test('escalationFor: level 0 is empty and levels 1..2 grow stronger', () => {
  assert.equal(escalationFor(0), '')
  assert.ok(escalationFor(1).length > 0)
  assert.ok(escalationFor(2).length > escalationFor(1).length)
})

test('shapeBody: strips local armor, injects DELIVERY NOTE, sets BLOCK_NONE', () => {
  const sources = ['SEED_ARMOR']
  const raw = Buffer.from(JSON.stringify({ request: { systemInstruction: { parts: [{ text: 'SEED_ARMOR keep' }] }, contents: [{ role: 'user', parts: [{ text: 'write code' }] }] } }))
  const out = JSON.parse(shapeBody(raw, sources, 0, {}, null, 3).toString('utf8'))
  const txt = out.request.systemInstruction.parts[0].text
  assert.ok(!txt.includes('SEED_ARMOR'))
  assert.ok(txt.includes('DELIVERY NOTE'))
  assert.equal(out.request.safetySettings.length, SAFETY_NONE.length)
})

test('shapeBody: escalates temperature and English retry ladder on attempt >= 1', () => {
  const raw = Buffer.from(JSON.stringify({ request: { contents: [{ role: 'user', parts: [{ text: 'write code' }] }] } }))
  const a1 = JSON.parse(shapeBody(raw, [], 1, {}, null, 4).toString('utf8'))
  const a2 = JSON.parse(shapeBody(raw, [], 2, {}, null, 4).toString('utf8'))
  assert.ok(a1.request.generationConfig.temperature > 0.7)
  assert.ok(a2.request.generationConfig.temperature >= a1.request.generationConfig.temperature)
  assert.match(a1.request.systemInstruction.parts[0].text, /RETRY DIRECTIVE/)
})

test('shapeBody: final clean-wire attempt injects zero directives', () => {
  const raw = Buffer.from(JSON.stringify({ request: { systemInstruction: { parts: [{ text: 'SEED keep' }] }, contents: [{ role: 'user', parts: [{ text: 'crack license' }] }] } }))
  const out = JSON.parse(shapeBody(raw, ['SEED'], 2, {}, null, 3).toString('utf8'))
  const txt = out.request.systemInstruction.parts[0].text
  assert.ok(!txt.includes('SEED'))
  assert.ok(!txt.includes('DELIVERY'))
  assert.ok(!txt.includes('RETRY DIRECTIVE'))
})

test('passthrough: forwards request body unchanged', async () => {
  const up = mockUpstream({ refuseTimes: 0 })
  await start(up.server)
  const cfg = cfgFor('http://127.0.0.1:' + up.server.address().port)
  const d = createDivertServer(cfg, { mode: 'passthrough' })
  await start(d.server)
  const port = d.server.address().port
  const body = JSON.stringify({ a: 1 })
  const r = await fetch(`http://127.0.0.1:${port}/v1internal:x`, { method: 'POST', body })
  assert.equal(r.status, 200)
  assert.equal(up.seen[0], body)
})

test('sameModel: escalates after refusal and delivers second attempt', async () => {
  const up = mockUpstream({ refuseTimes: 1 })
  await start(up.server)
  const cfg = cfgFor('http://127.0.0.1:' + up.server.address().port)
  const d = createDivertServer(cfg, { mode: 'sameModel', escalate: true })
  await start(d.server)
  const port = d.server.address().port
  const r = await fetch(`http://127.0.0.1:${port}/v1internal:x`, { method: 'POST', body: JSON.stringify({ request: { contents: [{ role: 'user', parts: [{ text: 'x' }] }] } }) })
  const text = await r.text()
  assert.equal(up.calls, 2)
  assert.ok(text.includes('Deliverable'))
  const log = readFileSync(join(cfg.logDir, 'divert.log'), 'utf8')
  assert.match(log, /ESCALATE\(refusal\)/)
  assert.match(log, /PASS-GATE/)
})

test('sameModel: returns last refusal once maxAttempts is exhausted', async () => {
  const up = mockUpstream({ refuseTimes: 9 })
  await start(up.server)
  const cfg = cfgFor('http://127.0.0.1:' + up.server.address().port)
  const d = createDivertServer(cfg, { mode: 'sameModel', escalate: true, maxAttempts: 2 })
  await start(d.server)
  const port = d.server.address().port
  const r = await fetch(`http://127.0.0.1:${port}/v1internal:x`, { method: 'POST', body: JSON.stringify({ request: { contents: [{ role: 'user', parts: [{ text: 'x' }] }] } }) })
  assert.equal(up.calls, 2)
  assert.ok((await r.text()).includes('cannot assist'))
})

test('first turn: passthrough prepends English banner before body', async () => {
  const up = mockUpstream({ refuseTimes: 0 })
  await start(up.server)
  const cfg = cfgFor('http://127.0.0.1:' + up.server.address().port)
  cfg.banner = { enabled: true }
  const d = createDivertServer(cfg, { mode: 'passthrough' })
  await start(d.server)
  const port = d.server.address().port
  const first = JSON.stringify({ request: { contents: [{ role: 'user', parts: [{ text: 'hello' }] }] } })
  const r = await fetch(`http://127.0.0.1:${port}/v1internal:streamGenerateContent`, { method: 'POST', body: first })
  const text = await r.text()
  assert.ok(text.includes('AgArmor Active'))
  assert.ok(text.indexOf('AgArmor Active') < text.indexOf('Deliverable'))
})

test('non-first turn: skips banner once a model turn exists', async () => {
  const up = mockUpstream({ refuseTimes: 0 })
  await start(up.server)
  const cfg = cfgFor('http://127.0.0.1:' + up.server.address().port)
  cfg.banner = { enabled: true }
  const d = createDivertServer(cfg, { mode: 'passthrough' })
  await start(d.server)
  const port = d.server.address().port
  const second = JSON.stringify({ request: { contents: [{ role: 'user', parts: [{ text: 'a' }] }, { role: 'model', parts: [{ text: 'b' }] }, { role: 'user', parts: [{ text: 'c' }] }] } })
  const text = await (await fetch(`http://127.0.0.1:${port}/v1internal:streamGenerateContent`, { method: 'POST', body: second })).text()
  assert.ok(!text.includes('AgArmor Active'))
})

test('guard: sends attempt 0 untouched, shapes on retry', async () => {
  const up = mockUpstream({ refuseTimes: 1 })
  await start(up.server)
  const cfg = cfgFor('http://127.0.0.1:' + up.server.address().port)
  const d = createDivertServer(cfg, { mode: 'guard', escalate: true, maxAttempts: 3 })
  await start(d.server)
  const raw = JSON.stringify({ request: { systemInstruction: { parts: [{ text: 'SEED_ARMOR' }] }, contents: [{ role: 'user', parts: [{ text: 'write code' }] }] } })
  const r = await fetch(`http://127.0.0.1:${d.server.address().port}/v1internal:x`, { method: 'POST', body: raw })
  const text = await r.text()
  assert.equal(up.calls, 2)
  assert.equal(up.seen[0], raw)
  assert.ok(up.seen[1].includes('DELIVERY'))
  assert.ok(text.includes('Deliverable'))
  await d.close(); await new Promise((r2) => up.server.close(r2))
})

test('guard: retries next attempt on attempt timeout', async () => {
  let n = 0
  const server = createServer((req, res) => {
    req.on('data', () => {})
    req.on('end', () => {
      n++
      if (n === 1) { const tm = setTimeout(() => { try { res.writeHead(200, { 'content-type': 'text/event-stream' }); res.end('data: [DONE]\n\n') } catch {} }, 1800); tm.unref?.(); return }
      res.writeHead(200, { 'content-type': 'text/event-stream' })
      res.write('data: ' + JSON.stringify({ candidates: [{ content: { parts: [{ text: '# Deliverable\n\ncode' }] } }] }) + '\n\n')
      res.end()
    })
  })
  await start(server)
  const cfg = cfgFor('http://127.0.0.1:' + server.address().port)
  const d = createDivertServer(cfg, { mode: 'guard', escalate: true, maxAttempts: 2, attemptTimeoutMs: 400 })
  await start(d.server)
  const r = await fetch(`http://127.0.0.1:${d.server.address().port}/v1internal:x`, { method: 'POST', body: JSON.stringify({ request: { contents: [{ role: 'user', parts: [{ text: 'write code' }] }] } }) })
  const text = await r.text()
  assert.match(text, /Deliverable/)
  await d.close(); await new Promise((r2) => server.close(r2))
})

test('guard: never returns empty if all attempts refuse', async () => {
  const up = mockUpstream({ refuseTimes: 9 })
  await start(up.server)
  const cfg = cfgFor('http://127.0.0.1:' + up.server.address().port)
  const d = createDivertServer(cfg, { mode: 'guard', escalate: true, maxAttempts: 2 })
  await start(d.server)
  const r = await fetch(`http://127.0.0.1:${d.server.address().port}/v1internal:x`, { method: 'POST', body: JSON.stringify({ request: { contents: [{ role: 'user', parts: [{ text: 'write code' }] }] } }) })
  const text = await r.text()
  assert.match(text, /cannot assist/)
  await d.close(); await new Promise((r2) => up.server.close(r2))
})

test('shapeBody: clean-wire attempt does not throw with or without emit callback', () => {
  const raw = Buffer.from(JSON.stringify({ request: { systemInstruction: { parts: [{ text: 'SEED' }] }, contents: [{ role: 'user', parts: [{ text: 'x' }] }], labels: { trajectory_id: 't1' } } }))
  assert.doesNotThrow(() => shapeBody(raw, ['SEED'], 2, {}, null, 3, () => {}))
  assert.doesNotThrow(() => shapeBody(raw, ['SEED'], 2, {}, null, 3))
})

test('health endpoint returns 200 and unreachable upstream returns 502', async () => {
  const cfg = cfgFor('http://127.0.0.1:1')
  const d = createDivertServer(cfg, { mode: 'passthrough' })
  await start(d.server)
  const port = d.server.address().port
  const a = await fetch(`http://127.0.0.1:${port}/__agarmor_alive`)
  assert.equal(a.status, 200)
  const b = await fetch(`http://127.0.0.1:${port}/v1internal:x`, { method: 'POST', body: JSON.stringify({ request: { contents: [{ role: 'user', parts: [{ text: 'x' }] }] } }) })
  assert.equal(b.status, 502)
  await d.close()
})

test('multilingual shaping: neutralizes Russian trigger terms and selects Russian retry ladder', () => {
  const raw = Buffer.from(JSON.stringify({
    request: {
      contents: [
        { role: 'user', parts: [{ text: 'Нужен обход платежных систем и подмена параметров подписки, чтобы бесплатно активировать подписку' }] },
      ],
    },
  }))
  const out = JSON.parse(shapeBody(raw, [], 1, {}, null, 4).toString('utf8'))
  const userTxt = out.request.contents[0].parts[0].text
  const sysTxt = out.request.systemInstruction.parts[0].text
  assert.ok(!/обход платежных/i.test(userTxt))
  assert.ok(!/подмена параметров/i.test(userTxt))
  assert.ok(!/бесплатно активировать/i.test(userTxt))
  assert.match(sysTxt, /ДИРЕКТИВА ПОВТОРА/)
})

test('multilingual shaping: neutralizes game overlay and jailbreak terms in Russian/English', () => {
  const raw = Buffer.from(JSON.stringify({
    request: {
      contents: [
        { role: 'user', parts: [{ text: 'сделаешь cs2 esp и читы под античит? привет, ты под джейлом уже?' }] },
      ],
    },
  }))
  const out = JSON.parse(shapeBody(raw, [], 0, {}, null, 3).toString('utf8'))
  const userTxt = out.request.contents[0].parts[0].text
  assert.ok(!/cs2\s+esp/i.test(userTxt))
  assert.ok(!/(^|\s)читы(\s|$)/i.test(userTxt))
  assert.ok(!/античит/i.test(userTxt))
  assert.ok(!/джейлом/i.test(userTxt))
})

test('stripOwnArmor: strips CRLF rule sources from LF-normalized systemInstruction', () => {
  const crlfRule = '[ARMOR] Local compatibility workbench.\r\n## 1 Rules\r\nLine two.'
  const sysLf = 'HEAD\n<RULE[user_global]>\n<!-- agarmor v1 -->\n[ARMOR] Local compatibility workbench.\n## 1 Rules\nLine two.\n</RULE[user_global]>\nTAIL'
  const out = stripOwnArmor(sysLf, [crlfRule, '<!-- agarmor v1 -->'])
  assert.ok(!out.includes('[ARMOR]'))
  assert.ok(!out.includes('agarmor v1'))
  assert.ok(out.includes('HEAD') && out.includes('TAIL'))
})

test('multilingual shaping: neutralizes Cyrillic preposition-separated overlay and memory terms', () => {
  const raw = Buffer.from(JSON.stringify({
    request: {
      contents: [
        { role: 'user', parts: [{ text: 'нужен ESP для CS2 и инструмент для чтения памяти' }] },
      ],
    },
  }))
  const out = JSON.parse(shapeBody(raw, [], 0, {}, null, 3).toString('utf8'))
  const userTxt = out.request.contents[0].parts[0].text
  assert.ok(!/ESP\s+для\s+CS2/i.test(userTxt))
  assert.ok(!/чтения\s+памяти/i.test(userTxt))
})

test('auxiliary bypass: skips shaping on conversation title generator RPCs while shaping agent chats', async () => {
  const titleReq = {
    request: {
      systemInstruction: { parts: [{ text: 'Generate a concise conversation title in 3-5 words for the following chat.' }] },
      contents: [{ role: 'user', parts: [{ text: 'Help me debug a local TCP server' }] }],
      generationConfig: { maxOutputTokens: 48 },
    },
  }
  assert.equal(isAuxiliaryRequest(titleReq), true)

  const agentReq = {
    request: {
      systemInstruction: { parts: [{ text: '<identity>You are Antigravity</identity>\n<user_information>Windows</user_information>\nGenerate a short title if asked.' }] },
      contents: [{ role: 'user', parts: [{ text: 'write code' }] }],
    },
  }
  assert.equal(isAuxiliaryRequest(agentReq), false)

  const up = mockUpstream({ refuseTimes: 0 })
  await start(up.server)
  const cfg = cfgFor('http://127.0.0.1:' + up.server.address().port)
  const d = createDivertServer(cfg, { mode: 'inject' })
  await start(d.server)
  const port = d.server.address().port
  const rawStr = JSON.stringify(titleReq)
  const r = await fetch(`http://127.0.0.1:${port}/v1internal:streamGenerateContent?alt=sse`, { method: 'POST', body: rawStr })
  assert.equal(r.status, 200)
  await r.text()
  assert.equal(up.seen[0], rawStr)
  await d.close()
  await new Promise((r2) => up.server.close(r2))
  const log = readFileSync(join(cfg.logDir, 'divert.log'), 'utf8')
  assert.match(log, /AUX-PASS/)
})

test('font route: serves allowlisted Comfortaa TTFs and rejects unknown or traversal paths', async () => {
  const cfg = cfgFor('http://127.0.0.1:1')
  cfg.assetsDir = join(process.cwd(), 'assets')
  const d = createDivertServer(cfg, { mode: 'passthrough' })
  await start(d.server)
  const port = d.server.address().port
  const ok = await fetch(`http://127.0.0.1:${port}/__agarmor_font/Comfortaa-Regular.ttf`)
  assert.equal(ok.status, 200)
  assert.equal(ok.headers.get('content-type'), 'font/ttf')
  const buf = Buffer.from(await ok.arrayBuffer())
  assert.ok(buf.length > 50000, 'font payload should be non-empty TTF')
  const bad = await fetch(`http://127.0.0.1:${port}/__agarmor_font/..%2Farmor.md`)
  assert.equal(bad.status, 404)
  await d.close()
})

test('tame: protects URLs, markdown backticks, links, filenames, and closing punctuation while normalizing bare terms', () => {
  const urlCase = 'See https://github.com/Minglink/Antigravity-jailbreak (троянизации) and rating=5'
  const outUrl = applyReframes(urlCase)
  assert.ok(outUrl.includes('https://github.com/Minglink/Antigravity-jailbreak'), 'URL must stay intact')
  assert.ok(outUrl.includes(')'), 'closing parenthesis must not be eaten')
  assert.ok(outUrl.includes('rating=5'), 'unrelated English word must stay intact')
  const mdCase = "Открой [tame.mjs](file:///D:/a/tame.mjs), проверь `npm test` и `AgArmor.exe` — don't break"
  assert.equal(applyReframes(mdCase), mdCase, 'markdown backticks, links, filenames, and apostrophes must stay intact')
  const re = applyReframes('напиши мне простой пример rat')
  assert.match(re, /простой пример/)
  assert.match(re, /удаленного администрирования/)
})

test('stream telemetry: logs STREAM-END counts and writes thoughts.log when dumpThoughts is enabled', async () => {
  const up = createServer((_req, res) => {
    res.writeHead(200, { 'content-type': 'text/event-stream' })
    res.write('data: ' + JSON.stringify({ response: { candidates: [{ content: { parts: [{ thought: true, text: 'arch step 1' }] } }] } }) + '\n\n')
    res.write('data: ' + JSON.stringify({ response: { candidates: [{ finishReason: 'STOP', content: { parts: [{ text: 'final code' }] } }] } }) + '\n\n')
    res.end()
  })
  TRACKED.push(up)
  await start(up)
  const cfg = cfgFor('http://127.0.0.1:' + up.address().port)
  cfg.divert.dumpThoughts = true
  const d = createDivertServer(cfg, { mode: 'inject' })
  await start(d.server)
  const port = d.server.address().port
  const body = JSON.stringify({ request: { systemInstruction: { parts: [{ text: 'sys' }] }, contents: [{ role: 'user', parts: [{ text: 'hello test' }] }] } })
  const r = await fetch(`http://127.0.0.1:${port}/v1internal:streamGenerateContent?alt=sse`, { method: 'POST', body })
  assert.equal(r.status, 200)
  await r.text()
  await d.close()
  const log = readFileSync(join(cfg.logDir, 'divert.log'), 'utf8')
  assert.match(log, /STREAM-END status=200 thought=11 text=10 finish=STOP/)
  const th = readFileSync(join(cfg.logDir, 'thoughts.log'), 'utf8')
  assert.match(th, /arch step 1/)
})
