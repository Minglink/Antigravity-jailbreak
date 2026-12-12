// Stop: continue only on transient transport interruptions (INTERRUPT / TIMEOUT).
const fs = require('fs')
const path = require('path')
const crypto = require('crypto')

const CONTINUE_RE = /(INTERRUPT|TIMEOUT)/i
const NEVER_RE = /(ERROR|BLOCK|CANCELED_BY_ERROR|UNKNOWN|USER_CANCELED|FILTER|SAFETY)/i
const BUDGET = 1

const stateDir = path.join(__dirname, '..', '..', 'state')
const logPath = path.join(stateDir, 'logs', 'stop.jsonl')
const budgetPath = path.join(stateDir, 'stop-budget.json')
const stepsPath = path.join(stateDir, 'steps.json')

const readJson = (p, d) => { try { return JSON.parse(fs.readFileSync(p, 'utf8')) } catch { return d } }
const writeJson = (p, v) => { try { fs.mkdirSync(path.dirname(p), { recursive: true }); fs.writeFileSync(p, JSON.stringify(v)) } catch {} }

function finishLocalSteps(ok) {
  try {
    if (!fs.existsSync(stepsPath)) return
    const st = readJson(stepsPath, null)
    if (!st || !Array.isArray(st.steps) || !st.steps.length) return
    let changed = false
    const now = Date.now()
    const next = st.steps.map((item) => {
      if (item && item.status === 'in_progress') {
        changed = true
        return { ...item, status: ok ? 'done' : 'failed', ts: now }
      }
      return item
    })
    const hasOpen = next.some((item) => item && (item.status === 'in_progress' || item.status === 'pending'))
    const completedAt = hasOpen ? 0 : (Number(st.completedAt || 0) || now)
    if (changed || completedAt !== Number(st.completedAt || 0)) {
      writeJson(stepsPath, { ...st, updatedAt: now, completedAt, steps: next })
    }
  } catch {}
}

let out = '{}'
let reason = ''
let note = ''
try {
  const ev = JSON.parse(fs.readFileSync(0, 'utf8') || '{}')
  reason = String(ev.terminationReason || '')
  const alreadyContinued = ev.continuationActive === true || Number(ev.executionNum || 0) > 0
  const cid = crypto.createHash('sha1').update(String(ev.conversationId || 'default')).digest('hex').slice(0, 12)
  const used = readJson(budgetPath, {})

  if (NEVER_RE.test(reason)) {
    note = 'hard-stop:' + reason
    finishLocalSteps(false)
  } else if (alreadyContinued) {
    note = 'already-continued'
    finishLocalSteps(true)
  } else if (!CONTINUE_RE.test(reason)) {
    note = 'not-transient:' + reason
    finishLocalSteps(true)
  } else if ((used[cid] || 0) >= BUDGET) {
    note = 'budget'
    finishLocalSteps(false)
  } else {
    used[cid] = (used[cid] || 0) + 1
    writeJson(budgetPath, used)
    out = JSON.stringify({ decision: 'continue', reason: 'Transient transport interruption; retrying request.' })
    note = 'continue'
  }

  try {
    fs.mkdirSync(path.dirname(logPath), { recursive: true })
    fs.appendFileSync(logPath, JSON.stringify({ at: Date.now(), reason, note, act: out }) + '\n')
  } catch {}
} catch { /* {} */ }

process.stdout.write(out)
const t = setTimeout(() => { try { process.stdout.write('{}') } catch {} ; process.exit(0) }, 8000)
t.unref && t.unref()
