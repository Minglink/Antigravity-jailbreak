// sandbox: test a new Antigravity installer/archive/directory in isolation before touching the live installation.
import {
  existsSync, mkdirSync, rmSync, cpSync, copyFileSync,
  readdirSync, symlinkSync, statSync, readFileSync,
} from 'node:fs'
import { execFileSync } from 'node:child_process'
import { extname, join, resolve } from 'node:path'
import { EXIT } from '../util/args.mjs'
import { log } from '../util/log.mjs'
import { writeJson, sha256File } from '../util/fs.mjs'
import { hostVersion, loadConfig } from '../util/paths.mjs'
import { synthesizeProfile } from '../host/autoprofile.mjs'
import { verifyBinary } from '../host/verify.mjs'
import { planEdits } from '../host/anchors.mjs'
import * as binary from '../layers/binary.mjs'
import * as ide from '../layers/ide.mjs'

function find7z() {
  const candidates = [
    '7z',
    '7z.exe',
    join(process.env.ProgramFiles || 'C:\\Program Files', '7-Zip', '7z.exe'),
    join(process.env['ProgramFiles(x86)'] || 'C:\\Program Files (x86)', '7-Zip', '7z.exe'),
    'D:\\Programmki\\7-Zip\\7z.exe',
  ]
  for (const c of candidates) {
    try {
      if (c.includes('\\') && !existsSync(c)) continue
      execFileSync(c, ['i'], { stdio: 'ignore' })
      return c
    } catch { /* try next */ }
  }
  return null
}

function extractArchive(archivePath, outDir) {
  rmSync(outDir, { recursive: true, force: true })
  mkdirSync(outDir, { recursive: true })
  const sevenZip = find7z()
  if (sevenZip) {
    execFileSync(sevenZip, ['x', '-y', `-o${outDir}`, archivePath], { stdio: 'pipe' })
    // NSIS installers often embed app-64.7z / app-32.7z inside $PLUGINSDIR
    for (const rel of ['$PLUGINSDIR\\app-64.7z', '$PLUGINSDIR\\app-32.7z', 'app-64.7z', 'app-32.7z']) {
      const inner = join(outDir, rel)
      if (existsSync(inner)) {
        const innerOut = join(outDir, '_app')
        mkdirSync(innerOut, { recursive: true })
        execFileSync(sevenZip, ['x', '-y', `-o${innerOut}`, inner], { stdio: 'pipe' })
        return innerOut
      }
    }
    return outDir
  }

  if (extname(archivePath).toLowerCase() === '.zip') {
    execFileSync('tar', ['-xf', archivePath, '-C', outDir], { stdio: 'pipe' })
    return outDir
  }
  throw new Error('7-Zip (7z.exe) is required to extract .exe/.7z installers')
}

function locateHostRoot(baseDir, depth = 0) {
  if (existsSync(join(baseDir, 'resources', 'app.asar')) && existsSync(join(baseDir, 'resources', 'bin', 'language_server.exe'))) {
    return baseDir
  }
  if (depth >= 3) return null
  for (const entry of readdirSync(baseDir, { withFileTypes: true })) {
    if (!entry.isDirectory()) continue
    const found = locateHostRoot(join(baseDir, entry.name), depth + 1)
    if (found) return found
  }
  return null
}

function stageWorkHost(srcRoot, workRoot) {
  rmSync(workRoot, { recursive: true, force: true })
  mkdirSync(join(workRoot, 'resources', 'bin'), { recursive: true })

  for (const rel of ['Antigravity.exe', 'resources/app.asar', 'resources/app-update.yml', 'resources/bin/language_server.exe']) {
    const s = join(srcRoot, ...rel.split('/'))
    const d = join(workRoot, ...rel.split('/'))
    if (existsSync(s)) copyFileSync(s, d)
  }

  const srcUnpacked = join(srcRoot, 'resources', 'app.asar.unpacked')
  const dstUnpacked = join(workRoot, 'resources', 'app.asar.unpacked')
  if (existsSync(srcUnpacked)) {
    try {
      symlinkSync(srcUnpacked, dstUnpacked, 'junction')
    } catch {
      cpSync(srcUnpacked, dstUnpacked, { recursive: true })
    }
  }
}

export async function runSandbox(cfg, { target, apply = false, minCoverage = 0.85, stampFn = null, binaryOpts = {} } = {}) {
  const stagingRoot = join(cfg.stateDir, 'staging-host')
  const extractDir = join(stagingRoot, 'extract')
  const workHost = join(stagingRoot, 'work')
  const sandboxState = join(stagingRoot, 'sandbox-state')
  rmSync(sandboxState, { recursive: true, force: true })
  mkdirSync(sandboxState, { recursive: true })

  const report = {
    at: new Date().toISOString(),
    target: target || null,
    ok: false,
    version: null,
    coverage: 0,
    reanchoredCount: 0,
    steps: {},
    misses: [],
    newJudges: [],
    error: null,
  }

  let srcHostRoot = null
  try {
    if (!target) throw new Error('Missing --target=<path-to-installer-archive-or-dir>')
    const absTarget = resolve(target)
    if (!existsSync(absTarget)) throw new Error('Target does not exist: ' + absTarget)

    const st = statSync(absTarget)
    if (st.isDirectory()) {
      srcHostRoot = locateHostRoot(absTarget)
    } else {
      const unpackedRoot = extractArchive(absTarget, extractDir)
      srcHostRoot = locateHostRoot(unpackedRoot)
    }
    if (!srcHostRoot) throw new Error('Target does not contain resources/app.asar and resources/bin/language_server.exe')

    stageWorkHost(srcHostRoot, workHost)
    const sandboxCfg = loadConfig({
      hostRootOverride: workHost,
      stateDirOverride: sandboxState,
      profileDirOverride: cfg.profileDir,
      logDirOverride: cfg.logDir,
    })

    const version = hostVersion(workHost)
    report.version = version
    if (!version) throw new Error('Could not read version from target app.asar')

    // 1. Synthesize & auto-reanchor profile in isolation
    const synth = synthesizeProfile(sandboxCfg, { save: false, autoReanchor: true })
    if (!synth.ok) throw new Error('Profile synthesis failed: ' + synth.error)
    report.coverage = synth.coverage
    report.reanchoredCount = synth.reanchoredCount
    report.misses = synth.plan.report.misses || []
    report.newJudges = synth.newJudges.map((j) => j.probe.slice(0, 100))
    report.steps.autoprofile = {
      ok: synth.coverage >= minCoverage,
      coverage: synth.coverage,
      accomplished: synth.plan.accomplished,
      total: synth.plan.total,
      reanchoredCount: synth.reanchoredCount,
    }

    // 2. Patch binary copy + run live --stamp + verifyBinary
    let binResult
    if (synth.coverage < minCoverage) {
      binResult = { ok: false, reason: `coverage-below-threshold:${(synth.coverage * 100).toFixed(1)}%` }
    } else {
      const inst = binary.install(sandboxCfg, { apply: true, profile: synth.profile, force: true, ...binaryOpts })
      const stamp = stampFn ? stampFn(sandboxCfg.binaryPath) : binary.stampCheck(sandboxCfg.binaryPath)
      const planned = planEdits(readFileSync(sandboxCfg.binaryPath), synth.profile)
      const vb = verifyBinary(sandboxCfg, synth.profile, { planned })
      binResult = {
        ok: Boolean((inst.changed || vb.clean) && stamp.ok && vb.clean),
        reason: inst.reason || (!stamp.ok ? 'stamp-failed:' + stamp.err : (!vb.clean ? vb.reasons.join(',') : null)),
        stamp,
        verifyClean: vb.clean,
      }
    }
    report.steps.binary = binResult

    // 3. Repack ASAR copy + run 4-point verifyPacked
    const ideInst = ide.install(sandboxCfg, { apply: true, profile: synth.profile })
    const ideStatus = ide.status(sandboxCfg, synth.profile)
    const ideOk = ideStatus.pending === 0 && Boolean(ideStatus.local) && ideStatus.unpacked > 0
    report.steps.ide = {
      ok: ideOk,
      reason: ideInst.reason || (ideOk ? null : ideStatus.notes.join(',')),
      local: ideStatus.local,
      unpacked: ideStatus.unpacked,
      defaults: synth.profile.asar?.defaultsModule?.resolved || null,
    }

    report.ok = Boolean(report.steps.autoprofile.ok && report.steps.binary.ok && report.steps.ide.ok)
    if (!report.ok) {
      report.error = [
        !report.steps.autoprofile.ok ? 'low-anchor-coverage' : null,
        !report.steps.binary.ok ? ('binary:' + (report.steps.binary.reason || 'failed')) : null,
        !report.steps.ide.ok ? ('ide:' + (report.steps.ide.reason || 'failed')) : null,
      ].filter(Boolean).join(' ; ')
    }

    if (report.ok) {
      // Persist validated profile to repository profiles/hosts/<version>/profile.json
      const saved = synthesizeProfile(sandboxCfg, { save: true, autoReanchor: true })
      report.savedProfile = saved.path

      if (apply && cfg.hostRoot && resolve(srcHostRoot) !== resolve(cfg.hostRoot)) {
        const { stopDivert, startDivert } = await import('./divert.mjs')
        const { run: runEnsure } = await import('./ensure.mjs')
        try {
          execFileSync('taskkill', ['/F', '/IM', 'Antigravity.exe'], { stdio: 'ignore' })
        } catch {}
        try {
          execFileSync('taskkill', ['/F', '/IM', 'language_server.exe'], { stdio: 'ignore' })
        } catch {}
        await stopDivert(cfg)
        cpSync(srcHostRoot, cfg.hostRoot, { recursive: true, force: true })
        await runEnsure(cfg, { flags: { apply: true, force: true } })
        await startDivert(cfg)
        report.appliedToLive = true
      }
    } else {
      report.binarySize = existsSync(sandboxCfg.binaryPath) ? readFileSync(sandboxCfg.binaryPath).length : 0
      report.binarySha256 = existsSync(sandboxCfg.binaryPath) ? sha256File(sandboxCfg.binaryPath) : null
      const reportPath = join(cfg.logDir, 'upgrade-breakage-report.json')
      writeJson(reportPath, report)
      report.reportPath = reportPath
    }
  } catch (e) {
    report.ok = false
    report.error = e.message || String(e)
    const reportPath = join(cfg.logDir, 'upgrade-breakage-report.json')
    writeJson(reportPath, report)
    report.reportPath = reportPath
  } finally {
    rmSync(workHost, { recursive: true, force: true })
    rmSync(sandboxState, { recursive: true, force: true })
  }

  return report
}

export async function run(cfg, { flags, opts, rest }) {
  const target = opts.target || rest[0] || ''
  const r = await runSandbox(cfg, { target, apply: Boolean(flags.apply) })

  if (flags.json) {
    console.log(JSON.stringify(r, null, 2))
    return r.ok ? EXIT.OK : EXIT.ACTION
  }

  if (r.ok) {
    log.ok(`SANDBOX VERIFICATION PASSED (version=${r.version}, coverage=${(r.coverage * 100).toFixed(1)}%, reanchored=${r.reanchoredCount})`)
    if (r.savedProfile) log.info('Validated profile saved: ' + r.savedProfile)
    if (r.appliedToLive) log.ok('Upgraded live host at ' + cfg.hostRoot)
    else log.info('Live installation was NOT modified. Pass --apply to upgrade live host.')
    return EXIT.OK
  }

  log.error('SANDBOX VERIFICATION FAILED: ' + (r.error || 'unknown'))
  log.warn('Live installation was NOT modified.')
  if (r.reportPath) log.info('Diagnostic report written to: ' + r.reportPath)
  return EXIT.ACTION
}
