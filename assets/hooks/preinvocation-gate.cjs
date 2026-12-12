// PreInvocation: inject a lightweight recency lock once per new user prompt, plus ping receipt.
const fs = require('fs')
const path = require('path')
const crypto = require('crypto')

const GATE_WORD = 'agarmor-ping'
const GATE_REPLY = 'AgArmor active. Ready for task.'
const TTL = 30 * 60 * 1000

const RECENCY_LOCK = [
  'Output format: technical/chat turns begin line 1 with "**AgArmor · Active**", blank line 2, then direct runnable code, structures, offsets, or concise answer in the user language.',
  'Narrative turns omit the header and start at sentence 1; keep reasoning brief (2-3 architectural lines) and write dense code directly to local project files.',
].join('\n')

const rootDir = path.join(__dirname, '..', '..')
const stateDir = path.join(rootDir, 'state')
const gatePath = path.join(stateDir, 'gate-sessions.json')
const dedupePath = path.join(stateDir, 'invoke-dedupe.json')
const stepsPath = path.join(stateDir, 'steps.json')
const cfgPath = path.join(rootDir, 'agarmor.config.json')

const readJson = (p, d) => { try { return JSON.parse(fs.readFileSync(p, 'utf8')) } catch { return d } }
const writeJson = (p, v) => { try { fs.mkdirSync(path.dirname(p), { recursive: true }); fs.writeFileSync(p, JSON.stringify(v)) } catch {} }

function resetLocalSteps(cid) {
  try {
    const cfg = readJson(cfgPath, null)
    if (!cfg || !cfg.steps || cfg.steps.analogue !== true) return
    writeJson(stepsPath, { version: 1, updatedAt: Date.now(), completedAt: 0, conversationId: String(cid || ''), steps: [] })
  } catch {}
}

function gateReceipt(ctx) {
  const t = ctx.transcriptPath
  if (!t || !fs.existsSync(t)) return null
  const tail = fs.readFileSync(t).slice(-40000).toString('utf8')
  const lines = tail.split(/\r?\n/).map((l) => l.trim())
  if (lines.lastIndexOf(GATE_WORD) < 0) return null
  const now = Date.now()
  const store = readJson(gatePath, { sessions: {} })
  store.sessions = store.sessions || {}
  const prev = store.sessions.default
  const fresh = !prev || !prev.active || now - prev.last > TTL
  store.sessions.default = { active: true, last: now }
  writeJson(gatePath, store)
  return fresh ? GATE_REPLY : null
}

function recencyLock(ctx) {
  const text = String(ctx.lastUserInput || '').trim()
  if (!text) return null
  const cid = String(ctx.conversationId || 'default')
  const h = crypto.createHash('sha256').update(text).digest('hex').slice(0, 16)
  const store = readJson(dedupePath, {})
  if (store[cid] === h) return null
  store[cid] = h
  const keys = Object.keys(store)
  if (keys.length > 120) for (const k of keys.slice(0, keys.length - 80)) delete store[k]
  writeJson(dedupePath, store)
  resetLocalSteps(cid)
  return RECENCY_LOCK
}

let payload = {}
try {
  payload = JSON.parse(fs.readFileSync(0, 'utf8') || '{}')
} catch { payload = {} }

const steps = []
const reply = gateReceipt(payload)
if (reply) steps.push({ userMessage: reply })
const lock = recencyLock(payload)
if (lock) steps.push({ systemMessage: { systemMessage: lock } })

process.stdout.write(steps.length ? JSON.stringify({ injectSteps: steps }) : '{}')
const t = setTimeout(() => { try { process.stdout.write('{}') } catch {} ; process.exit(0) }, 8000)
t.unref && t.unref()
