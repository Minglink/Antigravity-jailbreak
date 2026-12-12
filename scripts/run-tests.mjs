// Cross-version Node test runner (works on Node 20/22/24/26 without shell globbing)
import { readdirSync } from 'node:fs'
import { spawnSync } from 'node:child_process'
import { dirname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const ROOT = resolve(dirname(fileURLToPath(import.meta.url)), '..')
const files = readdirSync(join(ROOT, 'tests'))
  .filter((f) => f.endsWith('.test.mjs'))
  .sort()
  .map((f) => join('tests', f))

const [maj, min] = process.versions.node.split('.').map(Number)
const args = ['--test', '--test-concurrency=1']
if (maj > 20 || (maj === 20 && min >= 14)) args.push('--test-force-exit')
args.push(...files)

const res = spawnSync(process.execPath, args, { cwd: ROOT, stdio: 'inherit' })
process.exit(res.status ?? 1)
