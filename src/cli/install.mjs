// install: layered installation (dry-run by default; auto-resolves missing host profiles).
import { EXIT } from '../util/args.mjs'
import { log } from '../util/log.mjs'
import { resolveProfile } from '../host/autoprofile.mjs'
import { processRunning } from '../probe/alive.mjs'
import * as baseline from '../layers/baseline.mjs'
import * as rules from '../layers/rules.mjs'
import * as hooks from '../layers/hooks.mjs'
import * as ide from '../layers/ide.mjs'
import * as binary from '../layers/binary.mjs'
import * as update from '../layers/update.mjs'
import { signAppBundle } from '../util/platform.mjs'

export const LAYERS = { baseline, rules, hooks, ide, binary, update }

export function parseLayers(opts, flags = {}) {
  let list
  if (!opts.layer) {
    list = ['baseline', 'rules', 'hooks', 'ide', 'binary', 'update']
  } else {
    list = String(opts.layer).split(',').map((s) => s.trim()).filter(Boolean)
    for (const w of list) if (!LAYERS[w]) throw new Error('Unknown layer: ' + w + ' (available: ' + Object.keys(LAYERS).join('/') + ')')
  }
  if (flags['proxy-only']) list = list.filter((l) => l !== 'binary')
  return list
}

export function run(cfg, { flags, opts }) {
  const layers = parseLayers(opts, flags)
  const workspaces = opts.workspaces ? String(opts.workspaces).split(',').filter(Boolean) : []
  const needsBinary = layers.includes('binary')
  const prof = resolveProfile(cfg, {
    autoCreate: needsBinary || Boolean(flags['auto-profile']),
    save: Boolean(flags.apply && (needsBinary || flags['auto-profile'])),
  })
  if (prof.ok && prof.synthesized) {
    log.info(`install: synthesized profile for host ${prof.version} (coverage=${(prof.coverage * 100).toFixed(1)}%, reanchored=${prof.reanchoredCount})`)
  }
  let pending = 0
  let worst = EXIT.OK
  let bundleChanged = false
  const rows = []

  for (const name of layers) {
    const mod = LAYERS[name]
    const st = (name === 'ide' || name === 'binary')
      ? mod.status(cfg, prof.ok ? prof.profile : null)
      : mod.status(cfg, { workspaces })
    rows.push({ layer: name, pending: st.pending, notes: st.notes })
    pending += st.pending
    if (st.pending === 0) { log.info(`${name}: aligned (noop)`); continue }

    const needsClosed = name === 'ide' || name === 'binary'
    if (needsClosed && processRunning('Antigravity.exe').running && !flags.force) {
      log.warn(`${name}: Antigravity is running -> deferred (pass --force to override)`)
      rows[rows.length - 1].deferred = true
      worst = Math.max(worst, EXIT.ACTION)
      continue
    }

    const r = name === 'update'
      ? mod.freeze(cfg, { apply: flags.apply, withHosts: Boolean(flags['with-hosts']) })
      : mod.install(cfg, {
        apply: flags.apply, workspaces,
        profile: prof.ok ? prof.profile : null,
        force: Boolean(flags.force),
        forceForeign: Boolean(flags['force-foreign']),
      })
    if (r?.reason) {
      rows[rows.length - 1].blocked = r.reason
      if (!['planned'].includes(r.reason)) worst = Math.max(worst, EXIT.ACTION)
    }
    if (flags.apply && ['ide', 'binary', 'update'].includes(name) && (r?.changed || r?.ok)) bundleChanged = true
  }

  if (flags.apply && bundleChanged) {
    const s = signAppBundle(cfg)
    if (s.ok) log.ok('sign: ad-hoc re-signed ' + s.bundle)
    else if (!s.skipped) log.error('sign: re-sign failed (app may fail to launch on macOS): ' + s.err)
  }

  if (flags.json) { console.log(JSON.stringify({ applied: Boolean(flags.apply), pending, rows }, null, 2)); return pending && !flags.apply ? EXIT.ACTION : worst }
  if (!pending) { log.ok('All layers aligned'); return worst }
  if (!flags.apply) { log.warn(`${pending} pending item(s) -- pass --apply to write`); return EXIT.ACTION }
  log.ok('Applied; run verify to audit')
  return worst
}
