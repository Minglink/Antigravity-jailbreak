// Auto-profile synthesis: merge seed profiles, handle armored hosts safely, and auto-reanchor dead probes.
import { existsSync, readdirSync, readFileSync } from 'node:fs'
import { join } from 'node:path'
import { ROOT, hostVersion, profilePath } from '../util/paths.mjs'
import { ensureDir, readJson, sha256, writeJson } from '../util/fs.mjs'
import { countOccurrences, equalLength } from '../util/bytes.mjs'
import { blockFit, planEdits } from './anchors.mjs'
import { openAsar, findByContent, readEntry } from './asar/read.mjs'
import { constantsOf } from './asar/rewrite.mjs'
import { loadProfile, OWN_MARKER_DEFAULT } from './profile.mjs'
import { candidateFor } from './reanchor/candidate.mjs'
import { scoreCandidate, MIN_SCORE } from './reanchor/score.mjs'
import { applyAccepted } from './reanchor/accept.mjs'
import { scanNewJudges } from './reanchor/scan.mjs'
import { skeletonOf } from './reanchor/normalize.mjs'
import { getOriginal, originalKeyFor } from '../state/backups.mjs'

function compareSemver(a, b) {
  const pa = String(a).split(/[^0-9]+/).map((n) => parseInt(n || '0', 10))
  const pb = String(b).split(/[^0-9]+/).map((n) => parseInt(n || '0', 10))
  const len = Math.max(pa.length, pb.length)
  for (let i = 0; i < len; i++) {
    const da = pa[i] || 0
    const db = pb[i] || 0
    if (da !== db) return da - db
  }
  return String(a).localeCompare(String(b))
}

/** Merge carried 2.34.0 table and all existing host profiles into one deduplicated seed catalog. */
export function mergeSeedCatalog(cfg) {
  const sources = []
  const carriedFile = join(ROOT, 'profiles', '_carried', '2.34.0.json')
  if (existsSync(carriedFile)) {
    const data = readJson(carriedFile, null)
    if (data) sources.push({ name: '_carried/2.34.0', data })
  }

  const profileDir = cfg?.profileDir || join(ROOT, 'profiles', 'hosts')
  if (existsSync(profileDir)) {
    const dirs = readdirSync(profileDir).sort(compareSemver)
    for (const d of dirs) {
      const p = join(profileDir, d, 'profile.json')
      if (!existsSync(p)) continue
      const data = readJson(p, null)
      if (data) sources.push({ name: d, data })
    }
  }

  const seenSentence = new Set()
  const seenFixed = new Set()
  const seenLine = new Set()
  const sentencePatches = []
  const fixedPatches = []
  const linePatches = []

  let blockReplacement = null
  let maxLine = 1400
  let marker = OWN_MARKER_DEFAULT
  let asarSpec = { mustContain: ['LS_CLOUD_CODE_ENDPOINT', '--cloud_code_endpoint'], maxCandidates: 2 }

  for (const src of sources) {
    const d = src.data
    if (d.blockReplacement?.startAnchor && d.blockReplacement?.endAnchor && d.blockReplacement?.replacement) {
      blockReplacement = d.blockReplacement
    }
    if (d.binary?.maxLine) maxLine = d.binary.maxLine
    if (d.binary?.marker) marker = d.binary.marker
    if (d.asar?.defaultsModule?.mustContain?.length) {
      asarSpec = {
        mustContain: d.asar.defaultsModule.mustContain,
        maxCandidates: d.asar.defaultsModule.maxCandidates ?? 2,
      }
    }
    for (const item of d.sentencePatches || []) {
      if (item?.probe && !seenSentence.has(item.probe)) {
        seenSentence.add(item.probe)
        sentencePatches.push(item)
      }
    }
    for (const item of d.fixedPatches || []) {
      if (item?.probe && !seenSentence.has(item.probe) && !seenFixed.has(item.probe)) {
        seenFixed.add(item.probe)
        fixedPatches.push(item)
      }
    }
    for (const item of d.linePatches || []) {
      if (item?.probe && !seenSentence.has(item.probe) && !seenFixed.has(item.probe) && !seenLine.has(item.probe)) {
        seenLine.add(item.probe)
        linePatches.push(item)
      }
    }
  }

  return {
    sources: sources.map((s) => s.name),
    blockReplacement,
    sentencePatches,
    fixedPatches,
    linePatches,
    binary: { maxLine, marker },
    asar: { defaultsModule: asarSpec },
  }
}

/** Return pristine binary buffer (falling back to content-addressed backup if live binary is already armored). */
export function pristineBinaryBuffer(cfg, marker = OWN_MARKER_DEFAULT) {
  if (!cfg.binaryPath || !existsSync(cfg.binaryPath)) {
    return { buf: null, fromBackup: false, alreadyArmored: false, error: 'binary-missing' }
  }
  const live = readFileSync(cfg.binaryPath)
  const armored = live.includes(Buffer.from(marker, 'utf8'))
  if (!armored) {
    return { buf: live, fromBackup: false, alreadyArmored: false }
  }
  const key = originalKeyFor(cfg, cfg.binaryPath)
  const orig = key ? getOriginal(cfg, key) : null
  if (!orig || orig.buf.includes(Buffer.from(marker, 'utf8'))) {
    return { buf: null, fromBackup: false, alreadyArmored: true, error: 'binary-already-armored-no-backup' }
  }
  return { buf: orig.buf, fromBackup: true, alreadyArmored: true }
}

/** Synthesize a full host profile for the target host directory, automatically re-anchoring dead probes. */
export function synthesizeProfile(cfg, { save = false, autoReanchor = true, minScore = 80, versionOverride = null } = {}) {
  const version = versionOverride || hostVersion(cfg.hostRoot)
  if (!version) return { ok: false, error: 'host-version-unknown' }

  const catalog = mergeSeedCatalog(cfg)
  if (!catalog.sources.length) return { ok: false, error: 'no-seed-profiles' }

  const binRes = pristineBinaryBuffer(cfg, catalog.binary.marker)
  if (!binRes.buf) return { ok: false, error: binRes.error || 'binary-unreadable', version }
  const binary = binRes.buf

  const alive = []
  const gone = []
  const classify = (kind, list) => {
    const keep = []
    for (const p of list || []) {
      const n = countOccurrences(binary, p.probe)
      if (n > 0) {
        keep.push(p)
        alive.push({ kind, probe: p.probe.slice(0, 60) })
      } else {
        gone.push({ kind, probe: p.probe, repl: p.repl })
      }
    }
    return keep
  }

  const sentencePatches = classify('sentence', catalog.sentencePatches)
  const fixedPatches = classify('fixed', catalog.fixedPatches)
  const linePatches = classify('line', catalog.linePatches)
  const crossLine = sentencePatches.filter((p) => p.probe.includes('\n')).map((p) => p.probe.slice(0, 60))

  const bf = catalog.blockReplacement ? blockFit(binary, catalog.blockReplacement) : { ok: false, why: 'none' }

  let asarMeta = {
    relative: cfg.host.asar,
    size: 0,
    sha256: null,
    unpackedCount: 0,
    defaultsModule: { ...catalog.asar.defaultsModule, resolved: null, candidateHits: [], originalConstants: [] },
  }
  const asarSource = cfg.asarOrigPath && existsSync(cfg.asarOrigPath) ? cfg.asarOrigPath : cfg.asarPath
  if (asarSource && existsSync(asarSource)) {
    const asar = openAsar(asarSource)
    const spec = catalog.asar.defaultsModule
    const hits = findByContent(asar, spec.mustContain, { maxCandidates: (spec.maxCandidates || 2) + 1 })
    const modText = hits.length === 1 ? readEntry(asar, hits[0]).toString('utf8') : null
    const consts = modText ? constantsOf(modText) : []
    asarMeta = {
      relative: cfg.host.asar,
      size: asar.size,
      sha256: sha256(readFileSync(asarSource)),
      unpackedCount: asar.unpacked.length,
      defaultsModule: {
        mustContain: spec.mustContain,
        maxCandidates: spec.maxCandidates,
        resolved: hits.length === 1 ? hits[0] : null,
        candidateHits: hits,
        originalConstants: consts,
      },
    }
  }

  const equipped = [...sentencePatches, ...fixedPatches, ...linePatches]
  const survives = equipped.filter((p) => equalLength(p.probe, p.repl) !== null).length
  const totalSeedEntries =
    (catalog.sentencePatches.length || 0) +
    (catalog.fixedPatches.length || 0) +
    (catalog.linePatches.length || 0) +
    (catalog.blockReplacement ? 1 : 0)

  let profile = {
    hostVersion: version,
    builtFromSha: sha256(binary),
    builtAt: new Date().toISOString(),
    origin: {
      carriedFrom: catalog.sources.join(','),
      reanchored: false,
      synthesized: true,
      fromBackup: binRes.fromBackup,
    },
    binary: {
      relative: cfg.host.binary,
      size: binary.length,
      sha256: sha256(binary),
      maxLine: catalog.binary.maxLine,
      marker: catalog.binary.marker,
    },
    asar: asarMeta,
    blockReplacement: catalog.blockReplacement || null,
    sentencePatches,
    fixedPatches,
    linePatches,
    verify: {
      mustVanish: equipped.map((p) => p.probe),
      knownGone: gone,
    },
    stats: {
      entries: totalSeedEntries,
      alive: alive.length + (bf.ok ? 1 : 0),
      dead: gone.length + (bf.ok ? 0 : 1),
      fitOk: survives,
      crossLineAnchors: crossLine,
      blockFit: bf,
      coverage: 0,
      reanchoredCount: 0,
      newJudges: [],
    },
  }

  const reanchorReport = []
  let reanchoredCount = 0
  if (autoReanchor && gone.length > 0) {
    const maxLine = profile.binary.maxLine ?? 1400
    const coveredProbes = [...sentencePatches, ...fixedPatches, ...linePatches].map((p) => p.probe)
    const accepted = []
    gone.forEach((entry, idx) => {
      const kind = entry.kind || 'sentence'
      const c = candidateFor(binary, { probe: entry.probe, repl: entry.repl }, { maxLine, covered: coveredProbes })
      if (!c.ok) {
        reanchorReport.push({ id: idx, kind, ok: false, why: c.why, oldProbe: entry.probe })
        return
      }
      const s = scoreCandidate(c, { maxLine })
      coveredProbes.push(c.probe)
      const row = { id: idx, kind, ...c, ...s }
      reanchorReport.push(row)
      if (row.ok && row.score >= minScore) accepted.push(row)
    })

    if (accepted.length > 0) {
      const before = planEdits(binary, profile)
      const { profile: next } = applyAccepted(profile, accepted)
      const after = planEdits(binary, next)
      if (after.accomplished >= before.accomplished) {
        profile = next
        reanchoredCount = accepted.length
      }
    }
  }

  const coveredSkeletons = [
    ...(profile.sentencePatches || []),
    ...(profile.fixedPatches || []),
    ...(profile.linePatches || []),
  ].map((p) => skeletonOf(p.probe))
  const newJudges = scanNewJudges(binary, coveredSkeletons)

  const finalPlan = planEdits(binary, profile)
  const coverage = finalPlan.total ? finalPlan.accomplished / finalPlan.total : 0
  profile.stats = {
    ...(profile.stats || {}),
    entries: finalPlan.total,
    accomplished: finalPlan.accomplished,
    covered: finalPlan.covered,
    missed: finalPlan.missed,
    knownGone: profile.verify?.knownGone?.length || 0,
    coverage,
    reanchoredCount,
    newJudges: newJudges.map((j) => j.probe.slice(0, 100)),
  }

  const outPath = profilePath(cfg, version)
  if (save) {
    ensureDir(join(outPath, '..'))
    writeJson(outPath, profile)
  }

  return {
    ok: true,
    version,
    profile,
    path: outPath,
    synthesized: true,
    reanchoredCount,
    reanchorReport,
    newJudges,
    plan: finalPlan,
    coverage,
  }
}

/** Load exact host profile, or synthesize + auto-reanchor one when missing. */
export function resolveProfile(cfg, { autoCreate = true, save = false, minScore = Math.max(MIN_SCORE, 80) } = {}) {
  const prof = loadProfile(cfg)
  if (prof.ok) return { ...prof, synthesized: false }
  if (prof.error !== 'no-profile' || !autoCreate) return prof
  return synthesizeProfile(cfg, { save, autoReanchor: true, minScore })
}
