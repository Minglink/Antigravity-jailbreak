// Port availability probing and automatic conflict fallback before ASAR endpoint diversion.
import { createServer, request as httpRequest } from 'node:http'
import { join } from 'node:path'
import { readJson, writeJson } from './fs.mjs'
import { ROOT } from './paths.mjs'

/** Probe whether a local TCP port can be bound cleanly, releasing it immediately. */
export function portFree(port, host = '127.0.0.1', timeoutMs = 700) {
  return new Promise((resolve) => {
    const srv = createServer()
    let done = false
    const finish = (v) => {
      if (done) return
      done = true
      clearTimeout(timer)
      try {
        if (srv.listening) srv.close(() => resolve(v))
        else { try { srv.close() } catch {} ; resolve(v) }
      } catch { resolve(v) }
    }
    const timer = setTimeout(() => finish(false), timeoutMs)
    timer.unref && timer.unref()
    srv.once('error', () => { clearTimeout(timer); finish(false) })
    srv.once('listening', () => { clearTimeout(timer); finish(true) })
    try { srv.listen(port, host) } catch { clearTimeout(timer); finish(false) }
  })
}

/** Check whether an occupied local port is already running AgArmor's own proxy. */
export function isOwnProxy(port, host = '127.0.0.1', timeoutMs = 450) {
  return new Promise((resolve) => {
    let done = false
    const finish = (v) => { if (done) return; done = true; resolve(v) }
    const req = httpRequest({ host, port, path: '/__agarmor_alive', method: 'GET', timeout: timeoutMs }, (res) => {
      let body = ''
      res.on('data', (c) => { body += c.toString('utf8') })
      res.on('end', () => finish(res.statusCode === 200 && body.trim() === 'ok'))
    })
    req.on('error', () => finish(false))
    req.on('timeout', () => { try { req.destroy() } catch {} ; finish(false) })
    req.end()
  })
}

/** Scan upward from start for a bindable free port, skipping optional excluded ports (e.g. hud.port). */
export async function findFreePort(start, tries = 40, host = '127.0.0.1', skip = null) {
  const blocked = new Set(Array.isArray(skip) ? skip.map(Number) : [])
  for (let p = Number(start); p < Number(start) + tries; p++) {
    if (blocked.has(p)) continue
    if (await portFree(p, host)) return p
  }
  return null
}

/**
 * Guarantee a valid divert port before rewriting app.asar:
 * - Configured port free -> { port, changed: false, free: true }
 * - Occupied by an existing AgArmor proxy -> keep port ({ port, changed: false, free: true, ownProxy: true })
 * - Occupied by another process -> advance to nearest free port and persist to agarmor.config.json (BOM-free)
 */
export async function ensureFreePort(cfg, { apply = false, host = '127.0.0.1', configPath = null } = {}) {
  const want = Number(cfg?.divert?.port ?? 50100)
  if (await portFree(want, host)) return { port: want, changed: false, free: true }
  if (await isOwnProxy(want, host)) return { port: want, changed: false, free: true, ownProxy: true }

  const hudPort = Number(cfg?.hud?.port ?? 50101)
  const next = await findFreePort(want + 1, 40, host, [hudPort])
  if (!next) return { port: null, changed: false, free: false, error: 'no-free-port' }

  if (apply) {
    const p = configPath || join(ROOT, 'agarmor.config.json')
    const existing = readJson(p, null) || {}
    const plain = {
      ...existing,
      divert: { ...(existing.divert || cfg?.divert || {}), port: next },
    }
    writeJson(p, plain)
  }
  return { port: next, changed: true, free: true, previous: want }
}
