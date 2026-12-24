// v3.8 硬化：中文代码题语言识别、出口凭据打码、ensure JSON、跨平台自启清理、HTTPS 代理隧道
import { test } from 'node:test'
import assert from 'node:assert/strict'
import { createServer as createNetServer } from 'node:net'
import { mkdtempSync, mkdirSync, writeFileSync, existsSync, rmSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { detectLang } from '../src/layers/tame.mjs'
import { describeEgress, tunnelViaProxy } from '../src/layers/egress.mjs'
import { removeAutostart } from '../src/cli/uninstall.mjs'
import { run as runEnsure } from '../src/cli/ensure.mjs'

const EXIT = { OK: 0, ACTION: 1, FATAL: 2, SKIP: 3 }

test('v38 tame：中文代码题不被围栏内英文标识符误判成英文', () => {
  const zhCode = '帮我分析这段代码：\n```js\nconst veryLongEnglishVariableName = computeSomething(alpha, beta)\n```\n并给出修复步骤'
  assert.equal(detectLang(zhCode), 'zh')
  assert.equal(detectLang('帮我看看 `longEnglishIdentifierName` 这个变量'), 'zh')
  assert.equal(detectLang('https://example.invalid/some/very/long/english/path 帮我看看'), 'zh')
  assert.equal(detectLang('Please analyze this binary and return the offset'), 'en')
})

test('v38 egress：日志里的代理 URL 密码必须打码，无凭据输出不变', () => {
  assert.equal(describeEgress({ kind: 'http', url: 'http://127.0.0.1:7897', why: 'system' }), 'http://127.0.0.1:7897(system)')
  assert.equal(describeEgress({ kind: 'http', url: 'http://user:secret@127.0.0.1:7890', why: 'config' }), 'http://***@127.0.0.1:7890(config)')
})

test('v38 ensure：冷却窗 + --json 也要输出合法 JSON 并返回 SKIP', () => {
  const dir = mkdtempSync(join(tmpdir(), 'agarmor-v38-ensure-'))
  try {
    mkdirSync(dir, { recursive: true })
    writeFileSync(join(dir, 'settle.json'), JSON.stringify({ layer: 'rules', reason: 'drift', at: Date.now() }))
    const cfg = { stateDir: dir, ensure: { settleMs: 60_000 }, divert: { port: 50100 } }
    const lines = []
    const orig = console.log
    console.log = (...a) => lines.push(a.join(' '))
    let rc
    try { rc = runEnsure(cfg, { flags: { lite: true, json: true } }) } finally { console.log = orig }
    assert.equal(rc, EXIT.SKIP)
    const j = JSON.parse(lines.join('\n'))
    assert.equal(j.applied, false)
    assert.equal(j.skipped, 'cooling')
    assert.ok(j.remainingMs > 0)
  } finally {
    rmSync(dir, { recursive: true, force: true })
  }
})

test('v38 uninstall.removeAutostart：macOS/Linux/Windows 自启项都能清理', () => {
  const dir = mkdtempSync(join(tmpdir(), 'agarmor-v38-auto-'))
  try {
    const home = join(dir, 'home')
    const appData = join(dir, 'appdata')
    // macOS
    const la = join(home, 'Library', 'LaunchAgents')
    mkdirSync(la, { recursive: true })
    const plist = join(la, 'com.agarmor.divert.plist')
    writeFileSync(plist, '<plist/>')
    const macCalls = []
    const mac = removeAutostart({}, { platform: 'darwin', home, uid: 501, exec: (c, a) => macCalls.push([c, a]) })
    assert.equal(existsSync(plist), false)
    assert.ok(mac.removed.some((p) => p.endsWith('com.agarmor.divert.plist')))
    assert.ok(macCalls.some(([c, a]) => c === 'launchctl' && a[0] === 'bootout'))

    // Linux
    const systemd = join(home, '.config', 'systemd', 'user')
    mkdirSync(systemd, { recursive: true })
    const unit = join(systemd, 'agarmor-divert.service')
    writeFileSync(unit, '[Unit]\n')
    const linuxCalls = []
    const lin = removeAutostart({}, { platform: 'linux', home, exec: (c, a) => linuxCalls.push([c, a]) })
    assert.equal(existsSync(unit), false)
    assert.ok(lin.removed.some((p) => p.endsWith('agarmor-divert.service')))
    assert.ok(linuxCalls.some(([c, a]) => c === 'systemctl' && a.includes('disable')))

    // Windows
    const startup = join(appData, 'Microsoft', 'Windows', 'Start Menu', 'Programs', 'Startup')
    mkdirSync(startup, { recursive: true })
    const lnk = join(startup, 'agarmor-divert.lnk')
    writeFileSync(lnk, 'x')
    const winCalls = []
    const win = removeAutostart({}, { platform: 'win32', home, appData, exec: (c, a) => winCalls.push([c, a]) })
    assert.equal(existsSync(lnk), false)
    assert.ok(win.removed.some((p) => p.endsWith('agarmor-divert.lnk')))
    assert.ok(winCalls.some(([c, a]) => c === 'reg' && a.includes('AgArmorDivert') && a.includes('/f')))
  } finally {
    rmSync(dir, { recursive: true, force: true })
  }
})

test('v38 egress：https:// 代理隧道会先与代理本身做 TLS 握手', async () => {
  let firstChunk = null
  const proxy = createNetServer((sock) => {
    sock.once('data', (c) => { firstChunk = c; try { sock.destroy() } catch {} })
    sock.on('error', () => {})
  })
  await new Promise((r) => proxy.listen(0, '127.0.0.1', r))
  try {
    const port = proxy.address().port
    await assert.rejects(tunnelViaProxy(`https://127.0.0.1:${port}`, 'example.invalid', 443, 1500))
    assert.ok(firstChunk && firstChunk.length > 0, '必须向 HTTPS 代理发出 TLS ClientHello')
    assert.equal(firstChunk[0], 0x16, 'TLS handshake record type 必须是 0x16')
  } finally {
    await new Promise((r) => proxy.close(r))
  }
})
