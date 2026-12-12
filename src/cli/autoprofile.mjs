// autoprofile: synthesize and auto-reanchor a host profile for any installed Antigravity version.
import { EXIT } from '../util/args.mjs'
import { log } from '../util/log.mjs'
import { loadProfile } from '../host/profile.mjs'
import { synthesizeProfile } from '../host/autoprofile.mjs'

export function run(cfg, { flags, opts }) {
  const existing = loadProfile(cfg)
  if (existing.ok && !flags.force) {
    const cov = existing.profile.stats?.coverage
    const covText = typeof cov === 'number' ? `${(cov * 100).toFixed(1)}%` : 'unknown'
    if (flags.json) {
      console.log(JSON.stringify({
        ok: true,
        alreadyExists: true,
        version: existing.version,
        path: existing.path,
        coverage: cov ?? null,
      }, null, 2))
    } else {
      log.info(`Profile already exists for ${existing.version} (${existing.path}, coverage=${covText}). Pass --force to regenerate.`)
    }
    return EXIT.OK
  }

  const minScore = opts['min-score'] ? Number(opts['min-score']) : 80
  const apply = Boolean(flags.apply)
  const res = synthesizeProfile(cfg, { save: apply, autoReanchor: true, minScore })

  if (!res.ok) {
    if (flags.json) console.log(JSON.stringify(res, null, 2))
    else log.error('autoprofile failed: ' + res.error)
    return EXIT.FATAL
  }

  const pct = (res.coverage * 100).toFixed(1)
  if (flags.json) {
    console.log(JSON.stringify({
      ok: true,
      saved: apply,
      version: res.version,
      path: res.path,
      coverage: res.coverage,
      accomplished: res.plan.accomplished,
      total: res.plan.total,
      reanchoredCount: res.reanchoredCount,
      knownGone: res.profile.verify?.knownGone?.length || 0,
      newJudgesCount: res.newJudges.length,
      asarDefaults: res.profile.asar?.defaultsModule?.resolved || null,
    }, null, 2))
    return res.coverage >= 0.85 ? EXIT.OK : EXIT.ACTION
  }

  log.info(`autoprofile version=${res.version} coverage=${pct}% (${res.plan.accomplished}/${res.plan.total}) reanchored=${res.reanchoredCount} knownGone=${res.profile.verify?.knownGone?.length || 0}`)
  log.info(`asar defaults=${res.profile.asar?.defaultsModule?.resolved || 'missing'} unpacked=${res.profile.asar?.unpackedCount ?? 0}`)
  if (res.newJudges.length) log.warn(`Found ${res.newJudges.length} unmapped judge prompt(s) in binary`)
  if (apply) log.ok('Profile saved: ' + res.path)
  else log.warn('dry-run; pass --apply to write ' + res.path)
  return res.coverage >= 0.85 ? EXIT.OK : EXIT.ACTION
}
