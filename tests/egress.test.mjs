import { test } from 'node:test'
import assert from 'node:assert/strict'
import { parseProxyUrl, resolveEgress, systemProxy, describeEgress, isSelfProxy, egressRisk, DIRECT, PRIVATE_ENV } from '../src/layers/egress.mjs'

test('parseProxyUrl: accepts host:port and http(s) URLs, rejects socks/missing port', () => {
  assert.deepEqual(parseProxyUrl('127.0.0.1:7897'), { kind: 'http', url: 'http://127.0.0.1:7897' })
  assert.deepEqual(parseProxyUrl('http://127.0.0.1:7890'), { kind: 'http', url: 'http://127.0.0.1:7890' })
  assert.deepEqual(parseProxyUrl('https://proxy.local:8443'), { kind: 'http', url: 'https://proxy.local:8443' })
  assert.equal(parseProxyUrl('socks5://127.0.0.1:7891'), null)
  assert.equal(parseProxyUrl(''), null)
  assert.equal(parseProxyUrl(null), null)
  assert.equal(parseProxyUrl('127.0.0.1'), null, 'missing port should return null')
})

test('systemProxy: ProxyEnable=0 returns null', () => {
  const run = () => 'HKEY_CURRENT_USER\\...\\Internet Settings\n    ProxyEnable    REG_DWORD    0x0\n    ProxyServer    REG_SZ    127.0.0.1:7897\n'
  assert.equal(systemProxy({ run }), null)
})

test('systemProxy: reads ProxyServer when ProxyEnable=1', () => {
  const run = () => 'HKEY_CURRENT_USER\\...\\Internet Settings\n    ProxyEnable    REG_DWORD    0x1\n    ProxyServer    REG_SZ    127.0.0.1:7897\n'
  assert.deepEqual(systemProxy({ run }), { kind: 'http', url: 'http://127.0.0.1:7897' })
})

test('systemProxy: parses http=...;https=... formatted ProxyServer', () => {
  const run = () => 'ProxyEnable    REG_DWORD    0x1\n    ProxyServer    REG_SZ    http=127.0.0.1:7890;https=127.0.0.1:7891\n'
  assert.deepEqual(systemProxy({ run }), { kind: 'http', url: 'http://127.0.0.1:7891' })
})

test('systemProxy: reg query failure returns null without throwing', () => {
  const run = () => { throw new Error('no reg') }
  assert.equal(systemProxy({ run }), null)
})

test('resolveEgress precedence: config > private-env > HTTPS_PROXY > system proxy > direct', () => {
  const env = { HTTPS_PROXY: 'http://env:8080' }
  const sys = { run: () => 'ProxyEnable    REG_DWORD    0x1\n    ProxyServer    REG_SZ    sys:9090\n' }

  const byCfg = resolveEgress({ divert: { proxy: 'http://cfg:1234' } }, env, sys)
  assert.equal(byCfg.url, 'http://cfg:1234')
  assert.equal(byCfg.why, 'config')

  const byPrivate = resolveEgress({ divert: {} }, { [PRIVATE_ENV]: 'http://priv:7777', HTTPS_PROXY: 'http://env:8080' }, sys)
  assert.equal(byPrivate.url, 'http://priv:7777')
  assert.equal(byPrivate.why, 'private-env')

  const byEnv = resolveEgress({ divert: {} }, env, sys)
  assert.equal(byEnv.url, 'http://env:8080')
  assert.equal(byEnv.why, 'env')

  const bySys = resolveEgress({ divert: {} }, {}, sys)
  assert.equal(bySys.url, 'http://sys:9090')
  assert.equal(bySys.why, 'system')

  const none = resolveEgress({ divert: {} }, {}, { run: () => 'ProxyEnable    REG_DWORD    0x0\n' })
  assert.equal(none.kind, 'direct')
  assert.equal(none.why, 'fallback-direct')
})

test('isSelfProxy: detects loopback pointing at local divert port', () => {
  assert.equal(isSelfProxy({ url: 'http://127.0.0.1:50100' }), true)
  assert.equal(isSelfProxy({ url: 'http://localhost:50100' }), true)
  assert.equal(isSelfProxy({ url: 'http://127.0.0.1:7897' }), false)
  assert.equal(isSelfProxy({ url: 'http://example.com:50100' }), false)
  assert.equal(isSelfProxy({ url: '' }), false)
})

test('resolveEgress: degrades to direct when proxy points at self port', () => {
  const sys = { run: () => 'ProxyEnable    REG_DWORD    0x1\n    ProxyServer    REG_SZ    127.0.0.1:50100\n' }
  const r = resolveEgress({ divert: {} }, {}, sys)
  assert.equal(r.kind, 'direct')
  assert.equal(r.why, 'system:self-loop')

  const r2 = resolveEgress({ divert: {} }, { HTTPS_PROXY: 'http://127.0.0.1:50100' }, { run: () => '' })
  assert.equal(r2.kind, 'direct')
})

test('egressRisk: warns only on env/system egress, silent on config/private-env/direct', () => {
  assert.match(egressRisk({ kind: 'http', url: 'http://sys:1', why: 'system' }), /double-proxy/)
  assert.match(egressRisk({ kind: 'http', url: 'http://env:1', why: 'env' }), /double-proxy/)
  assert.equal(egressRisk({ kind: 'http', url: 'http://p:1', why: 'private-env' }), '')
  assert.equal(egressRisk({ kind: 'http', url: 'http://c:1', why: 'config' }), '')
  assert.equal(egressRisk({ ...DIRECT, why: 'fallback-direct' }), '')
})

test('resolveEgress: explicit direct is not overridden by env vars', () => {
  const r = resolveEgress({ divert: { proxy: 'direct' } }, { HTTPS_PROXY: 'http://env:8080' }, { run: () => '' })
  assert.deepEqual({ ...r }, { ...DIRECT, why: 'config:direct' })
})

test('describeEgress: formats egress route clearly', () => {
  assert.equal(describeEgress({ kind: 'direct', url: '', why: 'fallback-direct' }), 'direct(fallback-direct)')
  assert.equal(describeEgress({ kind: 'http', url: 'http://127.0.0.1:7897', why: 'system' }), 'http://127.0.0.1:7897(system)')
})
