// app: launch/stop/restart host Antigravity.exe cleanly with proxy consistency guard.
import { EXIT } from '../util/args.mjs'
import { log } from '../util/log.mjs'
import { isRunning, killApp, launchApp } from '../util/launch.mjs'
import { join, dirname } from 'node:path'
import { spawn } from 'node:child_process'
import { fileURLToPath } from 'node:url'
import { status as ideStatus, rollback as ideRollback } from '../layers/ide.mjs'
import { listening } from '../probe/alive.mjs'
import { IS_MAC, appBundleOf } from '../util/platform.mjs'

const HERE = dirname(fileURLToPath(import.meta.url))
const BIN = join(HERE, '..', '..', 'bin', 'agarmor.mjs')

async function ensureDivertAlive(cfg) {
  const st = ideStatus(cfg)
  if (!st.local) return { ok: true, note: 'app.asar points upstream; proxy not required' }
  const port = cfg.divert?.port ?? 50100
  const alive = () => Boolean(listening(port).listening)
  if (alive()) return { ok: true, note: 'proxy is running' }

  log.warn(`app.asar points to 127.0.0.1:${port}, but proxy is down -- starting proxy before launching IDE...`)
  try {
    const child = spawn(process.execPath, [BIN, 'divert', 'start'], {
      cwd: join(HERE, '..', '..'), detached: true, stdio: 'ignore', windowsHide: true,
    })
    child.unref()
  } catch (e) {
    log.error('Failed to spawn proxy: ' + e.message)
  }
  for (let i = 0; i < 24; i++) {
    await new Promise((r) => setTimeout(r, 250))
    if (alive()) return { ok: true, note: 'proxy started automatically' }
  }
  return { ok: false, note: 'failed to start proxy' }
}

export async function run(cfg, { opts, rest }) {
  const sub = rest[0] || 'status'
  const exe = IS_MAC ? appBundleOf(cfg.hostRoot || '') : join(cfg.hostRoot || '', 'Antigravity.exe')

  if (sub === 'status') {
    log.raw('app ' + (isRunning() ? 'running' : 'stopped'))
    return EXIT.OK
  }
  if (sub === 'stop') {
    killApp()
    log.ok('stopped')
    return EXIT.OK
  }
  if (sub === 'start' || sub === 'restart') {
    const wantsCdp = Boolean(opts.cdp)
    const cdpAlive = wantsCdp && Boolean(listening(Number(opts.cdp)).listening)
    if (isRunning() && (sub === 'restart' || (wantsCdp && !cdpAlive))) {
      killApp()
      await new Promise((r) => setTimeout(r, 2500))
    }

    const g = await ensureDivertAlive(cfg)
    if (!g.ok) {
      log.warn('Proxy could not recover -> reverting app.asar to original to keep sign-in working')
      try {
        const r = ideRollback(cfg)
        log.warn('asar rollback: ' + (r.restored ? 'ok' : (r.reason || 'failed')))
      } catch (e) { log.error('asar rollback failed: ' + e.message) }
    } else {
      log.info(g.note)
    }

    const args = opts.cdp ? ['--remote-debugging-port=' + opts.cdp] : []
    const r = launchApp(exe, args)
    log.ok('started pid=' + r.pid + (opts.cdp ? ' (CDP ' + opts.cdp + ')' : ''))
    return EXIT.OK
  }
  log.error('app <status|start|stop|restart>')
  return EXIT.FATAL
}
