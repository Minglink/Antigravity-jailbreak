// host probe: inspect host profile, anchor coverage, and shape gate (synthesizes profile in-memory if missing)
import { readFileSync, existsSync } from 'node:fs'
import { shapeGate, hostIdentity } from '../host/profile.mjs'
import { resolveProfile, pristineBinaryBuffer } from '../host/autoprofile.mjs'
import { planEdits } from '../host/anchors.mjs'
import { openAsar, readEntry } from '../host/asar/read.mjs'
import { locateDefaultsModule, constantsOf } from '../host/asar/rewrite.mjs'
import { EXIT } from '../util/args.mjs'
import { log } from '../util/log.mjs'

export function run(cfg, { flags }) {
  const ident = hostIdentity(cfg)
  if (!ident.root) { log.error('Host directory not found'); return EXIT.FATAL }

  const prof = resolveProfile(cfg, { autoCreate: true, save: false })
  const out = {
    version: ident.version,
    profile: prof.ok ? prof.version : null,
    synthesized: Boolean(prof.synthesized),
    profileError: prof.error || null,
  }

  if (existsSync(cfg.binaryPath)) {
    const liveBuf = readFileSync(cfg.binaryPath)
    out.binary = { size: liveBuf.length, sha256: null }
    if (prof.ok) {
      const g = shapeGate(cfg, prof.profile, liveBuf)
      const evalBuf = prof.synthesized ? (pristineBinaryBuffer(cfg, prof.profile.binary?.marker).buf || liveBuf) : liveBuf
      const plan = planEdits(evalBuf, prof.profile)
      out.binary = {
        ...out.binary, shape: g.shape, problems: g.problems,
        armored: g.armored, covered: plan.covered, missed: plan.missed, consumed: plan.report.buckets?.consumed ?? 0,
        entries: g.total, coverage: plan.total ? plan.accomplished / plan.total : 0,
        block: plan.report.block,
        overlaps: { dropped: plan.report.overlapsDropped, clipped: plan.report.overlapsClipped },
        misses: plan.report.misses,
        crossLine: prof.profile.stats?.crossLineAnchors || [],
        knownGoneInTable: prof.profile.verify?.knownGone?.length || 0,
        reanchoredCount: prof.reanchoredCount || 0,
      }
    }
  }

  if (existsSync(cfg.asarPath)) {
    try {
      const a = openAsar(cfg.asarPath)
      const spec = prof.ok ? prof.profile.asar?.defaultsModule : { mustContain: ['LS_CLOUD_CODE_ENDPOINT', '--cloud_code_endpoint'], maxCandidates: 2 }
      const loc = locateDefaultsModule(a, spec)
      const consts = loc.ok ? constantsOf(readEntry(a, loc.path).toString('utf8')) : []
      out.asar = { size: a.size, unpacked: a.unpacked.length, defaults: loc.ok ? loc.path : loc.why, candidates: loc.hits, constants: consts }
    } catch (e) { out.asar = { error: e.message } }
  }

  if (flags.json) { console.log(JSON.stringify(out, null, 2)); return EXIT.OK }

  log.raw(`host        ${cfg.hostRoot}  version=${out.version}`)
  log.raw(`profile     ${out.profile ? (out.synthesized ? 'synthesized ' + out.profile : 'loaded ' + out.profile) : 'MISSING (' + out.profileError + ')'}`)
  if (out.binary?.shape) {
    log.raw(`shape       ${out.binary.shape}  coverage=${(out.binary.coverage * 100).toFixed(1)}%`)
    log.raw(`anchors     covered=${out.binary.covered}/${out.binary.entries}  consumed=${out.binary.consumed}  missed=${out.binary.missed}`)
    log.raw(`block       ${out.binary.block?.ok ? 'fit ' + out.binary.block.span + 'B' : (out.binary.block?.why || 'none')}`)
    log.raw(`overlap     dropped=${out.binary.overlaps.dropped} clipped=${out.binary.overlaps.clipped}`)
    log.raw(`knownGone   ${out.binary.knownGoneInTable} recorded (ignored in verify)`)
    if (out.binary.reanchoredCount) log.raw(`reanchored  ${out.binary.reanchoredCount} dead anchor(s) auto-recovered`)
    if (out.binary.crossLine?.length) log.raw(`crossLine   ${out.binary.crossLine.length}`)
    for (const m of out.binary.misses || []) log.raw(`   miss ${m}`)
    for (const p of out.binary.problems || []) log.raw(`   warn ${p}`)
  }
  if (out.asar) log.raw(`asar        unpacked=${out.asar.unpacked} defaults=${out.asar.defaults} consts=${(out.asar.constants || []).join(' | ')}`)
  return EXIT.OK
}
