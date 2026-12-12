// reanchor: dead-probe re-anchoring pipeline (dry-run by default; --apply writes profile).
import { readFileSync } from 'node:fs'
import { EXIT } from '../util/args.mjs'
import { log } from '../util/log.mjs'
import { loadProfile } from '../host/profile.mjs'
import { planEdits } from '../host/anchors.mjs'
import { candidateFor } from '../host/reanchor/candidate.mjs'
import { scoreCandidate, MIN_SCORE } from '../host/reanchor/score.mjs'
import { applyAccepted, saveProfile } from '../host/reanchor/accept.mjs'
import { scanNewJudges } from '../host/reanchor/scan.mjs'
import { skeletonOf } from '../host/reanchor/normalize.mjs'

export function run(cfg, { flags, opts }) {
  const prof = loadProfile(cfg)
  if (!prof.ok) { log.error('Profile unavailable: ' + prof.error); return EXIT.FATAL }
  const buf = readFileSync(cfg.binaryPath)
  const profile = prof.profile

  const covered = [
    ...(profile.sentencePatches || []), ...(profile.fixedPatches || []), ...(profile.linePatches || []),
  ].map((p) => skeletonOf(p.probe))
  const fresh = scanNewJudges(buf, covered)
  if (fresh.length) {
    log.warn(`Found ${fresh.length} unmapped judge prompt(s) in binary (info only):`)
    for (const f of fresh.slice(0, 8)) log.raw('   + ' + f.probe.slice(0, 90))
  }

  const gone = (profile.verify?.knownGone || []).map((g) => (typeof g === 'string' ? { probe: g, repl: '', kind: 'sentence' } : g))
  if (!gone.length) { log.ok('No dead anchors to re-anchor'); return EXIT.OK }

  const cands = []
  const coveredProbes = [
    ...(profile.sentencePatches || []), ...(profile.fixedPatches || []), ...(profile.linePatches || []),
  ].map((p) => p.probe)
  gone.forEach((entry, idx) => {
    const kind = entry.kind || 'sentence'
    const c = candidateFor(buf, { probe: entry.probe, repl: entry.repl }, { maxLine: profile.binary?.maxLine ?? 1400, covered: coveredProbes })
    if (!c.ok) { cands.push({ id: idx, kind, oldProbe: entry.probe, ok: false, why: c.why }); return }
    const s = scoreCandidate(c, { maxLine: profile.binary?.maxLine ?? 1400 })
    coveredProbes.push(c.probe)
    cands.push({ id: idx, kind, ...c, ...s })
  })

  if (!flags.json) {
    log.raw('id  band    score  family            room  new anchor (first 60)')
    for (const c of cands) {
      if (!c.ok) { log.raw(`${String(c.id).padEnd(3)} MANUAL  -      -                 -     ${c.why}  <- ${c.oldProbe.slice(0, 44)}`); continue }
      const room = Buffer.byteLength(c.probe, 'utf8') - Buffer.byteLength(c.repl, 'utf8')
      log.raw(`${String(c.id).padEnd(3)} ${c.band.padEnd(7)} ${String(c.score).padEnd(6)} ${String(c.family).padEnd(17)} ${String(room).padEnd(5)} ${c.probe.slice(0, 60)}`)
    }
  } else {
    console.log(JSON.stringify(cands.map(({ id, band, score, family, probe, repl, why }) => ({ id, band, score, family, probe, repl, why })), null, 2))
  }

  const acceptIds = opts.accept ? String(opts.accept).split(',').map(Number) : []
  const allOk = cands.every((c) => c.ok)
  if (opts['accept-all'] && !allOk) { log.warn('Manual candidates remain; --accept-all aborted'); return EXIT.ACTION }

  const chosen = opts['accept-all'] ? cands.filter((c) => c.ok) : cands.filter((c) => acceptIds.includes(c.id))
  if (!chosen.length) {
    log.info(`No accept target specified. ${cands.filter((c) => c.ok).length}/${cands.length} candidate(s) eligible (min score ${MIN_SCORE}); pass --accept=ID,ID or --accept-all`)
    return EXIT.OK
  }

  const lowScore = chosen.filter((c) => c.score < MIN_SCORE)
  if (lowScore.length) { log.error('Low-score candidates selected: ' + lowScore.map((c) => c.id).join(',')); return EXIT.ACTION }

  const before = planEdits(buf, profile)
  const { profile: next, skipped } = applyAccepted(profile, chosen)
  const after = planEdits(buf, next)
  log.info(`Accepted ${chosen.length} (skipped duplicates: ${skipped.length})`)
  log.info(`edits ${before.edits.length} -> ${after.edits.length}   coverage ${before.accomplished}/${before.total} -> ${after.accomplished}/${after.total}`)
  if (after.edits.length < before.edits.length) { log.error('Edit count decreased after acceptance; aborting'); return EXIT.ACTION }
  if (!flags.apply) { log.warn('dry-run; pass --apply to update profile'); return EXIT.ACTION }

  saveProfile(prof.path, next)
  log.ok('Profile updated: ' + prof.path + ' (backup .bak saved)')
  log.info('Next: run agarmor install --layer=binary to preview edits')
  return EXIT.OK
}
