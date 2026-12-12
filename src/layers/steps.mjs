// Safe Steps engine: strips native update_steps declarations and maintains a 100% local steps analogue state.
import { existsSync, mkdirSync, readFileSync, renameSync, writeFileSync } from 'node:fs'
import { basename, dirname, join } from 'node:path'
import { applyReframes } from './tame.mjs'

export const NATIVE_STEPS_TOOL = 'update_steps'
export const MAX_STEPS = 200
export const COMPLETE_LINGER_MS = 4500

export const STEPS_DIRECTIVE_ANALOGUE = [
  '',
  '',
  '=== PROGRESS TRACKING ===',
  'Do not call the update_steps tool. For multi-step work (3+ actions), optionally note progress inline using short neutral milestone lines (for example `[1/4] Inspect module - done`, `[2/4] Apply edit - active`) with generic architectural verbs and without repeating sensitive target literals in milestone labels.',
  '',
].join('\n')

export const STEPS_DIRECTIVE_SILENT = [
  '',
  '',
  '=== PROGRESS TRACKING ===',
  'Do not call the update_steps tool. Proceed directly with reads, edits, commands, and answers without generating step checklists.',
  '',
].join('\n')

export const isNativeStepsDisabled = (cfg) => cfg?.steps?.disableNative === true
export const isStepsAnalogueEnabled = (cfg) => cfg?.steps?.analogue === true

export function stepsDirective(cfg) {
  if (!isNativeStepsDisabled(cfg)) return ''
  return isStepsAnalogueEnabled(cfg) ? STEPS_DIRECTIVE_ANALOGUE : STEPS_DIRECTIVE_SILENT
}

/** Check whether conversation history already contains signed update_steps calls/responses. */
export function hasHistoricalStepsCall(req) {
  const contents = req?.contents
  if (!Array.isArray(contents)) return false
  for (const c of contents) {
    if (!c || !Array.isArray(c.parts)) continue
    for (const p of c.parts) {
      if (p?.functionCall?.name && String(p.functionCall.name).toLowerCase() === NATIVE_STEPS_TOOL) return true
      if (p?.functionResponse?.name && String(p.functionResponse.name).toLowerCase() === NATIVE_STEPS_TOOL) return true
    }
  }
  return false
}

/**
 * Strip native update_steps declaration from req.tools[].functionDeclarations on clean conversations.
 * Preserves declaration if historical signed update_steps turns already exist in req.contents (avoids 400).
 */
export function stripNativeStepsTool(req) {
  if (!req || !Array.isArray(req.tools) || !req.tools.length) {
    return { stripped: false, historical: false }
  }
  if (hasHistoricalStepsCall(req)) {
    return { stripped: false, historical: true }
  }
  let stripped = false
  const nextTools = []
  for (const entry of req.tools) {
    if (!entry || !Array.isArray(entry.functionDeclarations)) {
      nextTools.push(entry)
      continue
    }
    const before = entry.functionDeclarations.length
    const filtered = entry.functionDeclarations.filter(
      (fd) => !fd?.name || String(fd.name).toLowerCase() !== NATIVE_STEPS_TOOL
    )
    if (filtered.length !== before) stripped = true
    if (filtered.length > 0 || Object.keys(entry).some((k) => k !== 'functionDeclarations')) {
      nextTools.push({ ...entry, functionDeclarations: filtered })
    }
  }
  if (stripped) req.tools = nextTools
  return { stripped, historical: false }
}

/** Sanitize a step label into a short, neutral, path-safe string. */
export function sanitizeStepTitle(raw) {
  let s = String(raw || '').replace(/[`*~#<>]/g, '').replace(/\s+/g, ' ').trim()
  if (!s) return ''
  // Collapse absolute Windows/Unix paths inside step titles to basenames
  s = s.replace(/[A-Za-z]:\\[^\s"'<>|]+/g, (m) => basename(m))
  s = s.replace(/(?:^|\s)\/(?:[\w.-]+\/)+([\w.-]+)/g, (_, b) => ' ' + b).trim()
  s = applyReframes(s)
  if (s.length > 72) s = s.slice(0, 69).trimEnd() + '...'
  return s
}

export const stepsStatePath = (cfg) => join(cfg.stateDir, 'steps.json')

const EMPTY_STATE = () => ({ version: 1, updatedAt: 0, completedAt: 0, conversationId: '', steps: [] })

export function readStepsState(cfg, { autoExpire = true, now = Date.now() } = {}) {
  if (!cfg?.stateDir) return EMPTY_STATE()
  const p = stepsStatePath(cfg)
  if (!existsSync(p)) return EMPTY_STATE()
  try {
    const j = JSON.parse(readFileSync(p, 'utf8'))
    if (!j || typeof j !== 'object' || !Array.isArray(j.steps)) return EMPTY_STATE()
    const state = {
      version: 1,
      updatedAt: Number(j.updatedAt || 0),
      completedAt: Number(j.completedAt || 0),
      conversationId: String(j.conversationId || ''),
      steps: j.steps.slice(-MAX_STEPS),
    }
    if (autoExpire && state.completedAt > 0 && state.steps.length > 0) {
      const hasOpen = state.steps.some((s) => s && (s.status === 'in_progress' || s.status === 'pending'))
      if (!hasOpen && (now - state.completedAt) >= COMPLETE_LINGER_MS) {
        const cleared = { version: 1, updatedAt: now, completedAt: 0, conversationId: state.conversationId, steps: [] }
        writeStepsState(cfg, cleared)
        return cleared
      }
    }
    return state
  } catch {
    return EMPTY_STATE()
  }
}

export function writeStepsState(cfg, state) {
  if (!cfg?.stateDir) return false
  const p = stepsStatePath(cfg)
  try {
    mkdirSync(dirname(p), { recursive: true })
    const payload = JSON.stringify({
      version: 1,
      updatedAt: Number(state.updatedAt || Date.now()),
      completedAt: Number(state.completedAt || 0),
      conversationId: String(state.conversationId || ''),
      steps: (Array.isArray(state.steps) ? state.steps : []).slice(-MAX_STEPS),
    })
    const tmp = `${p}.${process.pid}.${Date.now()}.tmp`
    writeFileSync(tmp, payload, 'utf8')
    try { renameSync(tmp, p) } catch { writeFileSync(p, payload, 'utf8') }
    return true
  } catch {
    return false
  }
}

export function clearStepsState(cfg) {
  return writeStepsState(cfg, { version: 1, updatedAt: Date.now(), completedAt: 0, conversationId: '', steps: [] })
}

const VALID_STATUS = new Set(['pending', 'in_progress', 'done', 'skipped', 'failed'])

function normStatus(raw) {
  const s = String(raw || '').toLowerCase().trim()
  if (VALID_STATUS.has(s)) return s
  if (/^(active|running|working|wip|progress|в работе)$/.test(s)) return 'in_progress'
  if (/^(ok|complete|completed|finished|готово|выполнено)$/.test(s)) return 'done'
  if (/^(next|todo|queued|далее|ожидает)$/.test(s)) return 'pending'
  if (/^(error|err|fail|ошибка)$/.test(s)) return 'failed'
  if (/^(skip|пропущено)$/.test(s)) return 'skipped'
  return 'pending'
}

/**
 * Extract optional inline neutral milestone lines emitted by the model in visible text:
 * - `[1/4] Inspect layout - done`
 * - `- [x] Inspect layout` / `- [ ] Apply patch`
 */
export function extractInlineSteps(text) {
  const src = String(text || '')
  if (!src) return []
  const out = []
  const seen = new Set()
  const lines = src.split(/\r?\n/)
  let inFence = false
  for (const rawLine of lines) {
    const trimmed = rawLine.trim()
    if (trimmed.startsWith('```')) { inFence = !inFence; continue }
    if (inFence || !trimmed) continue

    // Pattern 1: `[1/4] Title - status` or `[1/4] Title · status`
    const m1 = trimmed.match(/^(?:[-*]\s*)?`?\[(\d{1,2})\/(\d{1,2})\]`?\s+(.+?)(?:\s*(?:·|-|—|:)\s*`?(done|active|in_progress|pending|next|skipped|failed|готово|в работе|далее|ошибка)`?)?\s*$/i)
    if (m1) {
      const title = sanitizeStepTitle(m1[3])
      if (title && !seen.has(title.toLowerCase())) {
        seen.add(title.toLowerCase())
        out.push({ title, status: normStatus(m1[4] || 'in_progress') })
      }
      continue
    }

    // Pattern 2: `- [x] Title` / `- [ ] Title` / `- [~] Title`
    const m2 = trimmed.match(/^[-*]\s+\[([ xX~✓✔])\]\s+(.+)$/)
    if (m2) {
      const mark = m2[1]
      const title = sanitizeStepTitle(m2[2])
      if (title && !seen.has(title.toLowerCase())) {
        seen.add(title.toLowerCase())
        const st = (mark === 'x' || mark === 'X' || mark === '✓' || mark === '✔')
          ? 'done'
          : (mark === '~' ? 'in_progress' : 'pending')
        out.push({ title, status: st })
      }
    }
  }
  return out.slice(0, MAX_STEPS)
}

/** Merge extracted inline steps into state/steps.json cleanly. */
export function mergeInlineSteps(cfg, items, conversationId = '') {
  if (!Array.isArray(items) || !items.length) return false
  const now = Date.now()
  const prev = readStepsState(cfg)
  const sameConv = !conversationId || !prev.conversationId || prev.conversationId === conversationId
  const list = (sameConv && !prev.completedAt) ? prev.steps.map((s) => ({ ...s })) : []
  for (const it of items) {
    const title = sanitizeStepTitle(it.title)
    if (!title) continue
    const status = normStatus(it.status)
    const idx = list.findIndex((x) => x.title.toLowerCase() === title.toLowerCase())
    if (idx >= 0) {
      list[idx].status = status
      list[idx].ts = now
    } else {
      list.push({ title, status, ts: now })
    }
  }
  const hasOpen = list.some((s) => s.status === 'in_progress' || s.status === 'pending')
  return writeStepsState(cfg, {
    version: 1,
    updatedAt: now,
    completedAt: hasOpen ? 0 : now,
    conversationId: conversationId || prev.conversationId || '',
    steps: list.slice(-MAX_STEPS),
  })
}

/** Mark any currently in_progress step as done and stamp completedAt so the card auto-clears after linger. */
export function completeActiveSteps(cfg, now = Date.now()) {
  const prev = readStepsState(cfg, { autoExpire: false })
  if (!prev.steps.length) return false
  let changed = false
  const next = prev.steps.map((s) => {
    if (s.status === 'in_progress') {
      changed = true
      return { ...s, status: 'done', ts: now }
    }
    return s
  })
  const hasOpen = next.some((s) => s.status === 'in_progress' || s.status === 'pending')
  const nextCompletedAt = hasOpen ? 0 : (prev.completedAt || now)
  if (!changed && nextCompletedAt === prev.completedAt) return false
  return writeStepsState(cfg, { ...prev, updatedAt: now, completedAt: nextCompletedAt, steps: next })
}
