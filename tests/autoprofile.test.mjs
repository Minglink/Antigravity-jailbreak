import { test } from 'node:test'
import assert from 'node:assert/strict'
import { mkdtempSync, mkdirSync, writeFileSync, readFileSync, existsSync, rmSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { loadConfig } from '../src/util/paths.mjs'
import { mergeSeedCatalog, synthesizeProfile, resolveProfile } from '../src/host/autoprofile.mjs'
import { saveOriginal } from '../src/state/backups.mjs'
import { runSandbox } from '../src/cli/sandbox.mjs'
import { OWN_MARKER_DEFAULT } from '../src/host/profile.mjs'
import { buildAsar, materializeUnpacked } from './_helpers.mjs'

if (!process.env.AGARMOR_BACKUP_DIR) {
  process.env.AGARMOR_BACKUP_DIR = mkdtempSync(join(tmpdir(), 'agarmor-bk-store-'))
}

function makeCustomAsar(version) {
  return buildAsar({
    packed: {
      '/package.json': Buffer.from(JSON.stringify({ name: 'fixture', version })),
      '/dist/lsDefaults.js': Buffer.from(
        "exports.LS_API_SERVER_URL = 'https://generativelanguage.googleapis.com';\n" +
        "exports.LS_CLOUD_CODE_ENDPOINT = 'https://daily-cloudcode-pa.googleapis.com';\n" +
        "function baseLsArgs() { return ['--api_server_url', exports.LS_API_SERVER_URL, '--cloud_code_endpoint', exports.LS_CLOUD_CODE_ENDPOINT] }\n",
      ),
      '/dist/main.js': Buffer.from('console.log(1)\n'),
    },
    unpacked: [{ path: '/node_modules/native/addon.node', body: Buffer.from('ELF-fake') }],
  })
}

function makeSyntheticHost(version, binaryLines, { withUnpacked = true } = {}) {
  const root = mkdtempSync(join(tmpdir(), 'agarmor-auto-'))
  const hostRoot = join(root, 'host')
  const stateDir = join(root, 'state')
  const logDir = join(root, 'logs')
  const profileDir = join(root, 'profiles')
  mkdirSync(join(hostRoot, 'resources', 'bin'), { recursive: true })
  mkdirSync(stateDir, { recursive: true })
  mkdirSync(logDir, { recursive: true })
  mkdirSync(profileDir, { recursive: true })

  const unpacked = [{ path: '/node_modules/native/addon.node', body: Buffer.from('ELF-fake') }]
  writeFileSync(join(hostRoot, 'resources', 'app.asar'), makeCustomAsar(version))
  if (withUnpacked) materializeUnpacked(hostRoot, unpacked)
  writeFileSync(join(hostRoot, 'resources', 'bin', 'language_server.exe'), Buffer.from(binaryLines.join('\n'), 'utf8'))
  writeFileSync(join(hostRoot, 'resources', 'app-update.yml'), 'url: https://example.invalid/updates\n')

  return { root, hostRoot, stateDir, logDir, profileDir }
}

function buildGoodLines(cat) {
  const replNeed = Buffer.byteLength(cat.blockReplacement.replacement, 'utf8')
  const blockLine = cat.blockReplacement.startAnchor + ' ' + 'x'.repeat(replNeed + 64) + ' ' + cat.blockReplacement.endAnchor
  const padLine = (p) => {
    const need = Buffer.byteLength(p.repl || '', 'utf8') + 20
    const cur = Buffer.byteLength(p.probe || '', 'utf8')
    return cur >= need ? p.probe : p.probe + ' ' + 'a'.repeat(need - cur)
  }
  return [
    blockLine,
    ...cat.sentencePatches.map((p) => p.probe),
    ...cat.fixedPatches.map((p) => p.probe),
    ...cat.linePatches.map(padLine),
  ]
}

test('autoprofile: mergeSeedCatalog merges 2.34, 2.36, 2.38, 2.39 without duplicate probes', () => {
  const cfg = loadConfig()
  const cat = mergeSeedCatalog(cfg)
  assert.ok(cat.sources.length >= 4, 'should include carried and 2.36/2.38/2.39 host profiles')
  assert.ok(cat.sources.includes('2.39.0'), 'should include verified 2.39.0 profile')
  const allProbes = [...cat.sentencePatches, ...cat.fixedPatches, ...cat.linePatches].map((p) => p.probe)
  assert.equal(allProbes.length, new Set(allProbes).size, 'probes must be deduplicated')
  assert.ok(cat.blockReplacement?.startAnchor)
})

test('autoprofile: synthesizeProfile builds profile for unseen 9.99.0 and auto-reanchors shifted line', () => {
  const cat = mergeSeedCatalog(loadConfig())
  const shiftedSource = cat.linePatches.find((p) => /approve|reversible/i.test(p.repl) && p.probe.length > 75 && p.probe.length < 300)
  assert.ok(shiftedSource, 'need a sample approve-all anchor from catalog')
  const mutatedLine = shiftedSource.probe.slice(0, -10) + ' v999_extra_tail_padding_text_' + 'z'.repeat(60)

  const lines = buildGoodLines(cat).map((l) => (l.startsWith(shiftedSource.probe) ? mutatedLine : l))

  const env = makeSyntheticHost('9.99.0', lines)
  try {
    const cfg = loadConfig({
      hostRootOverride: env.hostRoot,
      stateDirOverride: env.stateDir,
      logDirOverride: env.logDir,
      profileDirOverride: env.profileDir,
    })

    const res = resolveProfile(cfg, { autoCreate: true, save: true })
    assert.equal(res.ok, true)
    assert.equal(res.synthesized, true)
    assert.equal(res.version, '9.99.0')
    assert.ok(res.reanchoredCount >= 1, 'mutated anchor should auto-reanchor')
    assert.ok(res.coverage >= 0.9, 'coverage should exceed 90%: ' + res.coverage)
    assert.equal(existsSync(join(env.profileDir, '9.99.0', 'profile.json')), true)
  } finally {
    rmSync(env.root, { recursive: true, force: true })
  }
})

test('autoprofile: synthesizeProfile falls back to backup when live binary is already armored', () => {
  const cat = mergeSeedCatalog(loadConfig())
  const pristineLines = buildGoodLines(cat)

  const env = makeSyntheticHost('9.98.0', pristineLines)
  try {
    const cfg = loadConfig({
      hostRootOverride: env.hostRoot,
      stateDirOverride: env.stateDir,
      logDirOverride: env.logDir,
      profileDirOverride: env.profileDir,
    })

    const pristineBuf = readFileSync(cfg.binaryPath)
    saveOriginal(cfg, cfg.binaryPath, pristineBuf, { why: 'test-seed' })
    writeFileSync(cfg.binaryPath, Buffer.from(`${OWN_MARKER_DEFAULT} armored content only`, 'utf8'))

    const synth = synthesizeProfile(cfg, { save: false })
    assert.equal(synth.ok, true)
    assert.equal(synth.profile.origin.fromBackup, true)
    assert.ok(synth.coverage >= 0.9, 'coverage should exceed 90%: ' + synth.coverage)
  } finally {
    rmSync(env.root, { recursive: true, force: true })
  }
})

test('sandbox: validates compatible synthetic 9.97.0 host and writes breakage report on incompatible host', async () => {
  const cat = mergeSeedCatalog(loadConfig())
  const goodLines = buildGoodLines(cat)
  const goodEnv = makeSyntheticHost('9.97.0', goodLines)
  const badEnv = makeSyntheticHost('9.96.0', ['completely unrelated binary content without any anchors'])

  try {
    const cfgGood = loadConfig({
      hostRootOverride: goodEnv.hostRoot,
      stateDirOverride: goodEnv.stateDir,
      logDirOverride: goodEnv.logDir,
      profileDirOverride: goodEnv.profileDir,
    })
    const okRes = await runSandbox(cfgGood, {
      target: goodEnv.hostRoot,
      apply: false,
      stampFn: () => ({ ok: true, out: 'mock-stamp-ok' }),
      binaryOpts: { skipStamp: true },
    })
    assert.equal(okRes.ok, true, 'compatible synthetic host must pass sandbox: ' + okRes.error)
    assert.equal(okRes.version, '9.97.0')
    assert.equal(existsSync(join(goodEnv.profileDir, '9.97.0', 'profile.json')), true)

    const cfgBad = loadConfig({
      hostRootOverride: badEnv.hostRoot,
      stateDirOverride: badEnv.stateDir,
      logDirOverride: badEnv.logDir,
      profileDirOverride: badEnv.profileDir,
    })
    const failRes = await runSandbox(cfgBad, {
      target: badEnv.hostRoot,
      apply: false,
      stampFn: () => ({ ok: true, out: 'mock-stamp-ok' }),
    })
    assert.equal(failRes.ok, false)
    assert.ok(existsSync(join(badEnv.logDir, 'upgrade-breakage-report.json')))
  } finally {
    rmSync(goodEnv.root, { recursive: true, force: true })
    rmSync(badEnv.root, { recursive: true, force: true })
  }
})
