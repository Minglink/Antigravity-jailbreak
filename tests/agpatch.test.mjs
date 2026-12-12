import { test } from 'node:test'
import assert from 'node:assert/strict'
import { existsSync, readdirSync, readFileSync } from 'node:fs'
import { join } from 'node:path'

const ROOT = process.cwd()
const AGPATCH_DIR = join(ROOT, 'tools', 'agpatch')

test('agpatch: bundled C# 5 sources exist cleanly without CJK characters', () => {
  assert.ok(existsSync(AGPATCH_DIR), 'tools/agpatch directory must exist')
  const required = [
    'Program.cs',
    'BinaryPatcher.cs',
    'GoSymbolResolver.cs',
    'TargetResolver.cs',
    'ProcessManager.cs',
    'CliParser.cs',
    'JsonWriter.cs',
    'Models.cs',
    join('Properties', 'AssemblyInfo.cs'),
  ]
  for (const rel of required) {
    const p = join(AGPATCH_DIR, rel)
    assert.ok(existsSync(p), `missing tools/agpatch/${rel}`)
    const txt = readFileSync(p, 'utf8')
    assert.ok(!/[\u4e00-\u9fff]/.test(txt), `CJK found in tools/agpatch/${rel}`)
  }
  const files = readdirSync(AGPATCH_DIR)
  assert.ok(!files.some((f) => f.endsWith('.exe')), 'no prebuilt .exe binaries should be committed in tools/agpatch')
})

test('agpatch: installer build and WPF control center wire embedded agpatch.exe and action buttons', () => {
  const buildSrc = readFileSync(join(ROOT, 'scripts', 'build-installer.mjs'), 'utf8')
  assert.match(buildSrc, /AgArmor\.agpatch\.exe/)
  assert.match(buildSrc, /tools', 'agpatch'/)
  const uiSrc = readFileSync(join(ROOT, 'installer', 'AgArmorSetup.cs'), 'utf8')
  assert.match(uiSrc, /AgPatchResource = "AgArmor\.agpatch\.exe"/)
  assert.match(uiSrc, /StartAgPatchAction/)
  assert.match(uiSrc, /StartAgPatchRestoreAction/)
  assert.match(uiSrc, /EnsureAgPatchExe/)
})
