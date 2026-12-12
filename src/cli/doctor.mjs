// doctor: preflight environment checks before touching exe/asar.
import { existsSync, writeFileSync, rmSync } from 'node:fs'
import { join, dirname, basename } from 'node:path'
import { EXIT } from '../util/args.mjs'
import { processRunning, listening } from '../probe/alive.mjs'
import { hookTargets, readHooks } from '../layers/hooks.mjs'

function danglingHooks(cfg) {
  const bad = []
  for (const dir of hookTargets(cfg, [])) {
    const p = join(dir, 'hooks.json')
    if (!existsSync(p)) continue
    const r = readHooks(p)
    if (!r.ok) { bad.push(p + ' parse failed'); continue }
    for (const evs of Object.values(r.data || {})) {
      for (const arr of Object.values(evs || {})) {
        for (const item of [].concat(arr)) {
          for (const h of [].concat(item.hooks || item)) {
            if (!h || !h.command) continue
            const m = String(h.command).match(/^(?:\S*\/)?node\s+(.+)$/i)
            if (!m) continue
            const rawArg = m[1].trim()
            const quoted = rawArg.startsWith('"') && rawArg.endsWith('"')
            if (!quoted && /\s/.test(rawArg)) { bad.push('unquoted-space: ' + rawArg); continue }
            const fp = quoted ? rawArg.slice(1, -1) : rawArg
            if (!existsSync(fp)) bad.push(fp)
          }
        }
      }
    }
  }
  return bad
}

export async function run(cfg, { flags }) {
  const items = []
  const push = (name, ok, detail = '') => items.push({ name, ok, detail })

  push('node>=20', Number(process.versions.node.split('.')[0]) >= 20, process.versions.node)
  push('hostRoot', Boolean(cfg.hostRoot), cfg.hostRoot || 'not found')
  push(basename(cfg.binaryPath || '') || 'language_server', existsSync(cfg.binaryPath || ''), cfg.binaryPath || '')
  push('app.asar', existsSync(cfg.asarPath || ''), cfg.asarPath || '')

  let writable = false
  try {
    const probe = join(cfg.asarPath ? dirname(cfg.asarPath) : join(cfg.hostRoot || '', 'resources'), '.agarmor-write-test')
    writeFileSync(probe, 'x')
    rmSync(probe, { force: true })
    writable = true
  } catch { writable = false }
  push('resources writable', writable, writable ? '' : 'locked or insufficient permissions')

  const app = processRunning('Antigravity.exe')
  push('Antigravity status', true, app.running ? 'running -> binary/ide edits will defer unless --force' : 'stopped -> ready for patching')
  for (const port of [cfg.divert?.port ?? 50100, cfg.hud?.port ?? 50101]) {
    let busy = listening(port).listening
    if (!busy) { await new Promise((r) => setTimeout(r, 200)); busy = listening(port).listening }
    push(`port ${port}`, true, busy ? 'in use' : 'free')
  }

  try {
    const dangling = danglingHooks(cfg)
    push('hooks resolvable', dangling.length === 0, dangling.length ? dangling.slice(0, 3).join(' ; ') : '')
  } catch { push('hooks resolvable', true, 'check skipped') }

  const ok = items.every((i) => i.ok)
  if (flags.json) { console.log(JSON.stringify({ ok, items }, null, 2)); return ok ? EXIT.OK : EXIT.ACTION }
  for (const i of items) console.log(`${i.ok ? 'OK  ' : 'WARN'} ${i.name}${i.detail ? '  ' + i.detail : ''}`)
  return ok ? EXIT.OK : EXIT.ACTION
}
