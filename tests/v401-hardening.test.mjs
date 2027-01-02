import { test } from 'node:test'
import assert from 'node:assert/strict'
import { mkdtempSync, readFileSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { ROOT } from '../src/util/paths.mjs'
import { parseLayers } from '../src/cli/install.mjs'
import * as envroute from '../src/layers/envroute.mjs'

test('v4.0.1：--zero-patch 包含 envroute 层（闭环 CLOUD_CODE_URL 路由）且不碰 ide/binary/update', () => {
  const layers = parseLayers({}, { 'zero-patch': true })
  assert.deepEqual(layers, ['baseline', 'rules', 'hooks', 'plugin', 'envroute'])
  assert.ok(!layers.includes('ide'))
  assert.ok(!layers.includes('binary'))
  assert.ok(!layers.includes('update'))
})

test('v4.0.1：envroute 写入 routing.mode=env 时保留用户自定义字段，回滚干净还原', () => {
  const dir = mkdtempSync(join(tmpdir(), 'agarmor-envroute-'))
  const cfgPath = join(dir, 'agarmor.config.json')
  writeFileSync(cfgPath, JSON.stringify({ divert: { port: 50123 }, customKey: 'keep-me' }, null, 2))
  const cfg = { configPath: cfgPath, divert: { port: 50123 } }

  const st0 = envroute.status(cfg, { skipSystemEnv: true })
  assert.equal(st0.pending, 1)
  assert.equal(st0.wantUrl, 'http://127.0.0.1:50123')

  const dry = envroute.install(cfg, { apply: false, skipSystemEnv: true })
  assert.equal(dry.planned, true)
  assert.equal(envroute.status(cfg, { skipSystemEnv: true }).pending, 1)

  const res = envroute.install(cfg, { apply: true, skipSystemEnv: true })
  assert.equal(res.changed, true)
  assert.equal(envroute.status(cfg, { skipSystemEnv: true }).pending, 0)
  const saved = JSON.parse(readFileSync(cfgPath, 'utf8'))
  assert.equal(saved.customKey, 'keep-me')
  assert.equal(saved.routing.mode, 'env')
  assert.equal(saved.routing.url, 'http://127.0.0.1:50123')

  const rb = envroute.rollback(cfg, { skipSystemEnv: true })
  assert.equal(rb.removed, true)
  const after = JSON.parse(readFileSync(cfgPath, 'utf8'))
  assert.equal(after.customKey, 'keep-me')
  assert.equal(after.routing, undefined)
})

test('v4.0.1：仓库默认 agarmor.config.json 不再硬编码 Tor ghostSocks 地址', () => {
  const cfg = JSON.parse(readFileSync(join(ROOT, 'agarmor.config.json'), 'utf8').replace(/^\uFEFF/, ''))
  assert.equal(cfg.divert?.ghostSocks ?? '', '')
})

test('v4.0.1：divert watchdog 复用 mtime 缓存的 isAsarLocal()，不每 15s 重读整份 app.asar', () => {
  const src = readFileSync(join(ROOT, 'src', 'cli', 'divert.mjs'), 'utf8')
  const tickIdx = src.indexOf('const tick = async () =>')
  assert.ok(tickIdx > 0)
  const tickBody = src.slice(tickIdx, tickIdx + 600)
  assert.match(tickBody, /isAsarLocal\(\)/)
  assert.ok(!tickBody.includes('ideStatus(cfg)'), 'watchdog tick 不应绕过缓存直接调用 ideStatus(cfg)')
})

test('v4.0.1：memembed 热更新不立即 VirtualFreeEx(oldAlloc)，防止 Go 并发读取竞态', () => {
  const src = readFileSync(join(ROOT, 'src', 'layers', 'memembed.mjs'), 'utf8')
  assert.ok(!src.includes('VirtualFreeEx(h, new IntPtr(unchecked((long)oldAlloc))'), '热更新不应立即释放 oldAlloc')
  assert.match(src, /Thread\.Sleep\(50\)/, 'restore 释放前应有安全缓冲窗口')
})

test('envroute：Windows 删除 CLOUD_CODE_URL 后补发 WM_SETTINGCHANGE 广播，键不存在时不误发广播', () => {
  const calls = []
  const mockExec = (cmd, args) => { calls.push({ cmd, args }) }

  const deleted = envroute.deleteWinUserEnv('CLOUD_CODE_URL', { isWin: true, exec: mockExec })
  assert.equal(deleted, true)
  assert.equal(calls.length, 2)
  assert.equal(calls[0].cmd, 'reg')
  assert.deepEqual(calls[0].args, ['delete', 'HKCU\\Environment', '/v', 'CLOUD_CODE_URL', '/f'])
  assert.equal(calls[1].cmd, 'powershell.exe')
  assert.match(calls[1].args.join(' '), /SendMessageTimeout/)
  assert.match(calls[1].args.join(' '), /"Environment"/)

  // rollback(skipSystemEnv: false) 同样触发 reg delete + 广播
  const dir = mkdtempSync(join(tmpdir(), 'agarmor-envroute-bc-'))
  const cfgPath = join(dir, 'agarmor.config.json')
  writeFileSync(cfgPath, JSON.stringify({ divert: { port: 50123 }, routing: { mode: 'env', url: 'http://127.0.0.1:50123' } }, null, 2))
  const rbCalls = []
  const rbExec = (cmd, args) => { rbCalls.push({ cmd, args }) }
  const rb = envroute.rollback({ configPath: cfgPath, divert: { port: 50123 }, routing: { mode: 'env', url: 'http://127.0.0.1:50123' } }, { skipSystemEnv: false, isWin: true, exec: rbExec })
  assert.equal(rb.removed, true)
  assert.equal(rbCalls.length, 2)
  assert.equal(rbCalls[0].cmd, 'reg')
  assert.equal(rbCalls[1].cmd, 'powershell.exe')
  assert.match(rbCalls[1].args.join(' '), /SendMessageTimeout/)

  // reg delete 抛错（键不存在）时返回 false 且不误发广播
  const missCalls = []
  const missExec = (cmd, args) => {
    missCalls.push({ cmd, args })
    if (cmd === 'reg') throw new Error('unable to find registry key')
  }
  const missed = envroute.deleteWinUserEnv('CLOUD_CODE_URL', { isWin: true, exec: missExec })
  assert.equal(missed, false)
  assert.equal(missCalls.length, 1)
})

test('uninstall.ps1：在 app start 重启宿主前清理当前进程内的 CLOUD_CODE_URL', () => {
  const txt = readFileSync(join(ROOT, 'uninstall.ps1'), 'utf8')
  const rmIdx = txt.indexOf('Remove-Item Env:CLOUD_CODE_URL')
  const startIdx = txt.indexOf('app start')
  assert.ok(rmIdx > 0, 'uninstall.ps1 必须移除当前进程 Env:CLOUD_CODE_URL')
  assert.ok(startIdx > rmIdx, 'Remove-Item Env:CLOUD_CODE_URL 必须在 app start 之前执行')
})
