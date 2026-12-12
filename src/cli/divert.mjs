// divert: start, stop, restart, or check the local routing proxy.
import { spawn, execFileSync } from 'node:child_process'
import { rmSync } from 'node:fs'
import { join } from 'node:path'
import { EXIT } from '../util/args.mjs'
import { log } from '../util/log.mjs'
import { atomicWrite, readJson } from '../util/fs.mjs'
import { startDivert } from '../layers/divert.mjs'
import { listening, probeHttp } from '../probe/alive.mjs'
import { ROOT } from '../util/paths.mjs'
import { IS_MAC } from '../util/platform.mjs'

const pidFile = (cfg) => join(cfg.stateDir, 'divert.pid')
const readPid = (cfg) => Number(readJson(pidFile(cfg), {})?.pid || 0)

export async function stopDivert(cfg) {
  const pid = readPid(cfg)
  if (!alive(pid)) { rmSync(pidFile(cfg), { force: true }); return false }
  try { process.kill(pid) } catch {}
  for (let i = 0; i < 30 && alive(pid); i++) await new Promise((r) => setTimeout(r, 100))
  rmSync(pidFile(cfg), { force: true })
  return true
}

function alive(pid) {
  if (!pid) return false
  try { process.kill(pid, 0); return true } catch { return false }
}

export async function run(cfg, { flags, opts, rest }) {
  const sub = rest[0] || 'status'

  if (sub === 'run') {
    startDivert(cfg, { mode: opts.mode || cfg.divert.mode, port: Number(opts.port || cfg.divert.port) })
    return new Promise(() => {})
  }

  if (sub === 'start') {
    const port = Number(opts.port || cfg.divert.port)
    if (listening(port).listening) {
      const http = await probeHttp(`http://127.0.0.1:${port}/__agarmor_alive`)
      const pid = readPid(cfg)
      const portPid = (() => {
        if (!IS_MAC) return 0
        try {
          const out = execFileSync('lsof', ['-nP', `-iTCP:${port}`, '-sTCP:LISTEN', '-t'], { encoding: 'utf8', timeout: 10000 }).trim()
          return Number(out.split(/\s+/).filter(Boolean)[0]) || 0
        } catch { return 0 }
      })()
      const owner = (() => {
        const target = IS_MAC ? (portPid || pid) : pid
        if (!target) return ''
        try {
          return IS_MAC
            ? execFileSync('ps', ['-o', 'command=', '-p', String(target)], { encoding: 'utf8', timeout: 10000 })
            : execFileSync('powershell', [
                '-NoProfile', '-NonInteractive', '-Command',
                `Get-CimInstance Win32_Process -Filter 'ProcessId=${Number(pid)}' | Select-Object -ExpandProperty CommandLine`,
              ], { encoding: 'utf8', windowsHide: true })
        } catch { return '' }
      })()
      const targetPid = IS_MAC ? (portPid || pid) : pid
      const mine = Boolean(targetPid) && alive(targetPid) && owner.includes(ROOT)
      if (http.ok && mine) { log.ok('divert already running on :' + port); return EXIT.OK }
      if (http.ok && !mine) {
        log.warn('Port ' + port + ' is owned by another copy of divert -> replacing with this installation')
        try {
          if (IS_MAC) {
            const out = execFileSync('lsof', ['-nP', `-iTCP:${port}`, '-sTCP:LISTEN', '-t'], { encoding: 'utf8', timeout: 10000 })
            for (const line of out.split('\n')) {
              const p = Number(line.trim())
              if (p && p !== pid) { try { process.kill(p) } catch {} }
            }
          } else {
            const out = execFileSync('netstat', ['-ano'], { encoding: 'utf8', windowsHide: true })
            for (const line of out.split('\n')) {
              if (!line.includes(':' + port) || !/LISTENING/i.test(line)) continue
              const p = Number(line.trim().split(/\s+/).pop())
              if (p && p !== pid) { try { process.kill(p) } catch {} }
            }
          }
        } catch {}
        await stopDivert(cfg)
        await new Promise((r) => setTimeout(r, 900))
      }
      if (!http.ok) {
        log.warn('Port ' + port + ' is occupied by a non-agarmor process')
        return EXIT.SKIP
      }
    }
    const args = [join(ROOT, 'bin', 'agarmor.mjs'), 'divert', 'run', '--port=' + port]
    if (opts.mode) args.push('--mode=' + opts.mode)
    const child = spawn(process.execPath, args, { detached: true, stdio: 'ignore', cwd: ROOT, windowsHide: true })
    child.unref()
    atomicWrite(pidFile(cfg), JSON.stringify({ pid: child.pid, at: Date.now(), port }))
    await new Promise((r) => setTimeout(r, 700))
    const ok = (await probeHttp(`http://127.0.0.1:${port}/__agarmor_alive`)).ok
    log[ok ? 'ok' : 'error']('divert ' + (ok ? 'started on :' + port : 'failed liveness check after start'))
    return ok ? EXIT.OK : EXIT.ACTION
  }

  if (sub === 'stop') {
    await stopDivert(cfg)
    log.ok('divert stopped')
    return EXIT.OK
  }

  if (sub === 'restart') {
    await stopDivert(cfg)
    await new Promise((r) => setTimeout(r, 350))
    return run(cfg, { flags, opts, rest: ['start', ...rest.slice(1)] })
  }

  if (sub === 'status') {
    const port = cfg.divert.port
    const l = listening(port)
    const pid = readPid(cfg)
    const http = l.listening ? await probeHttp(`http://127.0.0.1:${port}/__agarmor_alive`) : { ok: false }
    if (flags.json) { console.log(JSON.stringify({ port, listening: l.listening, pid, http }, null, 2)); return l.listening ? EXIT.OK : EXIT.ACTION }
    log.raw(`divert ${l.listening ? 'LISTENING :' + port : 'down'}  pid=${pid || '-'}  alive=${http.ok}`)
    if (!l.listening) log.raw('Start with: agarmor divert start')
    return l.listening ? EXIT.OK : EXIT.ACTION
  }

  log.error('divert <start|stop|restart|status|run>')
  return EXIT.FATAL
}
