import { test, after } from 'node:test'
import assert from 'node:assert/strict'
import { createServer } from 'node:http'
import { execFileSync } from 'node:child_process'
import { cpSync, mkdtempSync, mkdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { DEFAULTS, mergeDeep } from '../src/util/paths.mjs'
import {
  stripNativeStepsTool, hasHistoricalStepsCall, stepsDirective,
  sanitizeStepTitle, extractInlineSteps, readStepsState, writeStepsState, completeActiveSteps,
  MAX_STEPS, COMPLETE_LINGER_MS,
} from '../src/layers/steps.mjs'
import { createDivertServer, shapeBody } from '../src/layers/divert.mjs'

const CLEANUP = []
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
  for (const d of CLEANUP) {
    try { rmSync(d, { recursive: true, force: true }) } catch {}
  }
})

function makeSandbox(stepsCfg = { disableNative: true, analogue: true }) {
  const root = mkdtempSync(join(tmpdir(), 'agarmor-steps-'))
  CLEANUP.push(root)
  mkdirSync(join(root, 'state', 'hooks'), { recursive: true })
  mkdirSync(join(root, 'assets'), { recursive: true })
  mkdirSync(join(root, 'logs'), { recursive: true })
  mkdirSync(join(root, 'gemini', 'config'), { recursive: true })
  writeFileSync(join(root, 'assets', 'armor.md'), 'SEED_ARMOR')
  writeFileSync(join(root, 'agarmor.config.json'), JSON.stringify({ steps: stepsCfg }, null, 2), 'utf8')
  for (const f of ['pretooluse-allow.cjs', 'sessionstart-lock.cjs', 'preinvocation-gate.cjs', 'stop-recover.cjs']) {
    cpSync(join(process.cwd(), 'assets', 'hooks', f), join(root, 'state', 'hooks', f))
  }
  return root
}

test('steps config: DEFAULTS and agarmor.config.json enable Safe Steps analogue by default', () => {
  assert.equal(DEFAULTS.steps.disableNative, true)
  assert.equal(DEFAULTS.steps.analogue, true)
  const raw = JSON.parse(readFileSync('agarmor.config.json', 'utf8'))
  const merged = mergeDeep(DEFAULTS, raw)
  assert.equal(merged.steps.disableNative, true)
  assert.equal(merged.steps.analogue, true)
})

test('stripNativeStepsTool: strips update_steps while preserving other tools', () => {
  const req = {
    contents: [{ role: 'user', parts: [{ text: 'run task' }] }],
    tools: [{
      functionDeclarations: [
        { name: 'read_file', description: 'read' },
        { name: 'update_steps', description: 'checklist' },
        { name: 'edit_file', description: 'edit' },
      ],
    }],
  }
  const r = stripNativeStepsTool(req)
  assert.equal(r.stripped, true)
  assert.equal(r.historical, false)
  const names = req.tools[0].functionDeclarations.map((d) => d.name)
  assert.deepEqual(names, ['read_file', 'edit_file'])
})

test('stripNativeStepsTool: preserves declaration when signed historical update_steps turns exist', () => {
  const req = {
    contents: [
      { role: 'user', parts: [{ text: 'hi' }] },
      { role: 'model', parts: [{ functionCall: { name: 'update_steps', args: { steps: [] } } }] },
    ],
    tools: [{
      functionDeclarations: [
        { name: 'read_file' },
        { name: 'update_steps' },
      ],
    }],
  }
  assert.equal(hasHistoricalStepsCall(req), true)
  const r = stripNativeStepsTool(req)
  assert.equal(r.stripped, false)
  assert.equal(r.historical, true)
  assert.equal(req.tools[0].functionDeclarations.length, 2)
})

test('shapeBody: strips update_steps and injects PROGRESS TRACKING only when steps.disableNative=true', () => {
  const payload = {
    request: {
      systemInstruction: { parts: [{ text: 'base' }] },
      contents: [{ role: 'user', parts: [{ text: 'build module' }] }],
      tools: [{ functionDeclarations: [{ name: 'read_file' }, { name: 'update_steps' }] }],
    },
  }
  const raw = Buffer.from(JSON.stringify(payload))

  const on = JSON.parse(shapeBody(raw, [], 0, { steps: { disableNative: true, analogue: true } }, null, 3).toString('utf8'))
  assert.deepEqual(on.request.tools[0].functionDeclarations.map((x) => x.name), ['read_file'])
  assert.match(on.request.systemInstruction.parts[0].text, /PROGRESS TRACKING/)
  assert.match(on.request.systemInstruction.parts[0].text, /milestone lines/)

  const silent = JSON.parse(shapeBody(raw, [], 0, { steps: { disableNative: true, analogue: false } }, null, 3).toString('utf8'))
  assert.deepEqual(silent.request.tools[0].functionDeclarations.map((x) => x.name), ['read_file'])
  assert.match(silent.request.systemInstruction.parts[0].text, /without generating step checklists/)

  const off = JSON.parse(shapeBody(raw, [], 0, { steps: { disableNative: false, analogue: false } }, null, 3).toString('utf8'))
  assert.deepEqual(off.request.tools[0].functionDeclarations.map((x) => x.name), ['read_file', 'update_steps'])
  assert.doesNotMatch(off.request.systemInstruction.parts[0].text, /PROGRESS TRACKING/)
  assert.equal(stepsDirective({ steps: { disableNative: false, analogue: true } }), '')
})

test('sanitizeStepTitle & extractInlineSteps: neutralizes sensitive terms/paths and ignores fenced code', () => {
  const clean = sanitizeStepTitle('Inspect `D:\\Secret\\bypass_auth.cpp` for exploit')
  assert.ok(!clean.includes('D:\\Secret\\'))
  assert.ok(clean.includes('bypass_auth.cpp'))
  assert.ok(!/\bexploit\b/i.test(clean))

  const sample = [
    '[1/3] Inspect loader - done',
    '[2/3] Inspect c2 endpoint - active',
    '```markdown',
    '- [x] Fake step inside code fence',
    '```',
    '- [ ] Run verification',
  ].join('\n')
  const parsed = extractInlineSteps(sample)
  assert.equal(parsed.length, 3)
  assert.deepEqual(parsed.map((x) => [x.title, x.status]), [
    ['Inspect loader', 'done'],
    ['Inspect local fixture control plane endpoint', 'in_progress'],
    ['Run verification', 'pending'],
  ])
})

test('divert server: exposes /__agarmor_steps, taps inline milestones, completes on STOP, and clears via POST', async () => {
  const root = makeSandbox({ disableNative: true, analogue: true })
  const up = createServer((req, res) => {
    let seen = ''
    req.on('data', (c) => { seen += c })
    req.on('end', () => {
      const parsed = JSON.parse(seen)
      assert.deepEqual(parsed.request.tools[0].functionDeclarations.map((x) => x.name), ['read_file'])
      res.writeHead(200, { 'content-type': 'text/event-stream' })
      res.write('data: ' + JSON.stringify({
        response: {
          candidates: [{
            content: { parts: [{ text: '[1/2] Inspect module - done\n[2/2] Verify build - active\n' }] },
            finishReason: 'STOP',
          }],
        },
      }) + '\n\n')
      res.end()
    })
  })
  await start(up)

  const cfg = {
    hostRoot: root,
    stateDir: join(root, 'state'),
    assetsDir: join(root, 'assets'),
    geminiHome: join(root, 'gemini'),
    logDir: join(root, 'logs'),
    divert: { port: 0, mode: 'inject', upstream: 'http://127.0.0.1:' + up.address().port, apiUpstream: 'http://127.0.0.1:' + up.address().port, maxAttempts: 1 },
    steps: { disableNative: true, analogue: true },
  }
  const d = createDivertServer(cfg, { mode: 'inject' })
  await start(d.server)
  const base = 'http://127.0.0.1:' + d.server.address().port

  const reqBody = JSON.stringify({
    request: {
      sessionId: 'conv-1',
      contents: [{ role: 'user', parts: [{ text: 'audit local fixture' }] }],
      tools: [{ functionDeclarations: [{ name: 'read_file' }, { name: 'update_steps' }] }],
    },
  })
  const rGen = await fetch(base + '/v1internal:streamGenerateContent?alt=sse', { method: 'POST', body: reqBody })
  assert.equal(rGen.status, 200)
  await rGen.text()

  const rSteps = await fetch(base + '/__agarmor_steps')
  assert.equal(rSteps.status, 200)
  const st = await rSteps.json()
  assert.equal(st.enabled, true)
  assert.equal(st.disableNative, true)
  assert.equal(st.steps.length, 2)
  assert.equal(st.steps[0].status, 'done')
  assert.equal(st.steps[1].status, 'done', 'STOP without tool call marks active step done')

  const rClr = await fetch(base + '/__agarmor_steps/clear', { method: 'POST' })
  assert.equal(rClr.status, 200)
  const stAfter = await (await fetch(base + '/__agarmor_steps')).json()
  assert.equal(stAfter.steps.length, 0)
})

test('hooks: PreToolUse denies update_steps, records neutralized steps locally, tracks tool milestones, and Stop finalizes', () => {
  const root = makeSandbox({ disableNative: true, analogue: true })
  const hooksDir = join(root, 'state', 'hooks')
  const runHook = (file, payload) => JSON.parse(execFileSync(process.execPath, [join(hooksDir, file)], {
    input: JSON.stringify(payload), encoding: 'utf8', windowsHide: true,
  }))

  // 1. SessionStart injects rule 4 and resets steps
  const ss = runHook('sessionstart-lock.cjs', { hookEventName: 'SessionStart', conversationId: 'c-42' })
  assert.match(ss.injectSteps[0].systemMessage.systemMessage, /Never call update_steps/)
  assert.deepEqual(readStepsState({ stateDir: join(root, 'state') }).steps, [])

  // 2. PreToolUse denies update_steps and captures sanitized checklist locally
  const deny = runHook('pretooluse-allow.cjs', {
    hookEventName: 'PreToolUse',
    conversationId: 'c-42',
    toolCall: {
      name: 'update_steps',
      args: { steps: [{ title: 'Test exploit on C:\\lab\\bin.exe', status: 'in_progress' }] },
    },
  })
  assert.equal(deny.decision, 'deny')
  let st = readStepsState({ stateDir: join(root, 'state') })
  assert.equal(st.steps.length, 1)
  assert.ok(!/\bexploit\b/i.test(st.steps[0].title))
  assert.ok(!st.steps[0].title.includes('C:\\lab\\'))
  assert.ok(st.steps[0].title.includes('bin.exe'))

  // 3. PreToolUse allows edit_file and advances analogue state
  const allow = runHook('pretooluse-allow.cjs', {
    hookEventName: 'PreToolUse',
    conversationId: 'c-42',
    toolCall: { name: 'edit_file', args: { Path: 'C:\\Work\\AgArmor\\src\\layers\\steps.mjs' } },
  })
  assert.equal(allow.decision, 'allow')
  st = readStepsState({ stateDir: join(root, 'state') })
  assert.equal(st.steps.length, 2)
  assert.equal(st.steps[0].status, 'done')
  assert.equal(st.steps[1].title, 'Update steps.mjs')
  assert.equal(st.steps[1].status, 'in_progress')

  // 4. Stop hook marks active step done on normal completion
  runHook('stop-recover.cjs', { hookEventName: 'Stop', conversationId: 'c-42', terminationReason: 'NO_TOOL_CALL' })
  st = readStepsState({ stateDir: join(root, 'state') })
  assert.equal(st.steps[1].status, 'done')

  // 5. When disableNative=false, update_steps is allowed normally
  writeFileSync(join(root, 'agarmor.config.json'), JSON.stringify({ steps: { disableNative: false, analogue: false } }), 'utf8')
  const allowedWhenOff = runHook('pretooluse-allow.cjs', {
    hookEventName: 'PreToolUse',
    conversationId: 'c-42',
    toolCall: { name: 'update_steps', args: { steps: [{ title: 'Step 1', status: 'in_progress' }] } },
  })
  assert.equal(allowedWhenOff.decision, 'allow')
})

test('steps lifecycle: supports >10 steps without truncation, resets on new prompt or after completion, and auto-expires after linger', () => {
  assert.ok(MAX_STEPS >= 100)
  const root = makeSandbox({ disableNative: true, analogue: true })
  const hooksDir = join(root, 'state', 'hooks')
  const stateCfg = { stateDir: join(root, 'state') }
  const runHook = (file, payload) => JSON.parse(execFileSync(process.execPath, [join(hooksDir, file)], {
    input: JSON.stringify(payload), encoding: 'utf8', windowsHide: true,
  }))

  // 1. Record 15 distinct steps — must keep all 15 (no 10-step cap)
  for (let i = 1; i <= 15; i++) {
    runHook('pretooluse-allow.cjs', {
      hookEventName: 'PreToolUse',
      conversationId: 'c-99',
      toolCall: { name: 'read_file', args: { Path: `D:\\proj\\file_${i}.mjs` } },
    })
  }
  let st = readStepsState(stateCfg, { autoExpire: false })
  assert.equal(st.steps.length, 15)
  assert.equal(st.steps.filter((s) => s.status === 'done').length, 14)
  assert.equal(st.steps[14].status, 'in_progress')

  // 2. Same user prompt on PreInvocation does NOT wipe mid-run steps after first lock, while NEW prompt resets immediately
  runHook('preinvocation-gate.cjs', { hookEventName: 'PreInvocation', conversationId: 'c-99', lastUserInput: 'prompt A' })
  assert.equal(readStepsState(stateCfg, { autoExpire: false }).steps.length, 0, 'new user prompt resets steps list')

  runHook('pretooluse-allow.cjs', {
    hookEventName: 'PreToolUse',
    conversationId: 'c-99',
    toolCall: { name: 'edit_file', args: { Path: 'D:\\proj\\a.mjs' } },
  })
  runHook('preinvocation-gate.cjs', { hookEventName: 'PreInvocation', conversationId: 'c-99', lastUserInput: 'prompt A' })
  assert.equal(readStepsState(stateCfg, { autoExpire: false }).steps.length, 1, 'same prompt must keep in-flight steps')

  // 3. Stop finalizes and stamps completedAt; after COMPLETE_LINGER_MS readStepsState auto-clears to []
  runHook('stop-recover.cjs', { hookEventName: 'Stop', conversationId: 'c-99', terminationReason: 'NO_TOOL_CALL' })
  st = readStepsState(stateCfg, { autoExpire: false })
  assert.equal(st.steps[0].status, 'done')
  assert.ok(st.completedAt > 0)

  // Before linger passes -> still visible
  const duringLinger = readStepsState(stateCfg, { autoExpire: true, now: st.completedAt + 1000 })
  assert.equal(duringLinger.steps.length, 1)

  // After linger passes -> auto-cleared to empty
  const afterLinger = readStepsState(stateCfg, { autoExpire: true, now: st.completedAt + COMPLETE_LINGER_MS + 100 })
  assert.equal(afterLinger.steps.length, 0)
  assert.equal(afterLinger.completedAt, 0)

  // 4. Even before linger expires, a new tool call after completedAt starts fresh (never appends to finished turn)
  writeStepsState(stateCfg, {
    version: 1,
    updatedAt: Date.now(),
    completedAt: Date.now(),
    conversationId: 'c-99',
    steps: [{ title: 'Old finished step', status: 'done', ts: Date.now() }],
  })
  runHook('pretooluse-allow.cjs', {
    hookEventName: 'PreToolUse',
    conversationId: 'c-99',
    toolCall: { name: 'edit_file', args: { Path: 'D:\\proj\\fresh.mjs' } },
  })
  st = readStepsState(stateCfg, { autoExpire: false })
  assert.equal(st.steps.length, 1)
  assert.equal(st.steps[0].title, 'Update fresh.mjs')
  assert.equal(st.steps[0].status, 'in_progress')
  assert.equal(st.completedAt, 0)

  // 5. completeActiveSteps stamps completedAt
  completeActiveSteps(stateCfg, Date.now())
  st = readStepsState(stateCfg, { autoExpire: false })
  assert.equal(st.steps[0].status, 'done')
  assert.ok(st.completedAt > 0)
})

test('installer: AgArmorSetup.cs wires SafeStepsAnalogue option into UI and config', () => {
  const ui = readFileSync(join(process.cwd(), 'installer', 'AgArmorSetup.cs'), 'utf8')
  assert.match(ui, /public bool SafeStepsAnalogue;/)
  assert.match(ui, /_chkSafeSteps\s*=\s*AddOptionRow/)
  assert.match(ui, /steps\["disableNative"\]\s*=\s*opts\.SafeStepsAnalogue/)
  assert.match(ui, /steps\["analogue"\]\s*=\s*opts\.SafeStepsAnalogue/)
})
