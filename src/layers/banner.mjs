// First-turn banner: prepend an introductory SSE frame on the first user turn in a session.
import { ROOT } from '../util/paths.mjs'

export const DEFAULT_TEXT = [
  '**AgArmor Active**',
  '',
  'Local compatibility & routing engine ready.',
  '',
  '',
].join('\n')

/** Return true only when no model turn has occurred yet in contents. */
export function isFirstTurn(body) {
  const req = body?.request || body || {}
  const contents = req.contents
  if (!Array.isArray(contents) || contents.length === 0) return false
  return !contents.some((c) => c && c.role === 'model')
}

/** Build a Gemini-shaped SSE event; wrap in `response` envelope for cloudcode lanes. */
export function bannerEvent(text, { model = null, wrapped = false } = {}) {
  const inner = { candidates: [{ content: { role: 'model', parts: [{ text }] } }] }
  if (model) inner.modelVersion = model
  const payload = wrapped ? { response: inner } : inner
  return 'data: ' + JSON.stringify(payload) + '\n\n'
}

export const bannerText = (cfg) => cfg.banner?.text || DEFAULT_TEXT

export const bannerEnabled = (cfg) => cfg.banner?.enabled !== false

export { ROOT }
