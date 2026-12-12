// Read-only soft detector for Antigravity BYOK (Bring Your Own Key) mode (2.38.0+).
// When BYOK is active, local chat traffic goes directly to the public Gemini Developer API
// instead of cloud_code_endpoint, bypassing L3/L4/L5 routing.
import { existsSync, readFileSync, readdirSync, statSync } from 'node:fs'
import { join } from 'node:path'

const NEEDLE = 'byok'
const MAX_FILE = 4 * 1024 * 1024

function hasToken(file) {
  try {
    if (!existsSync(file) || statSync(file).size > MAX_FILE) return false
    return readFileSync(file).includes(Buffer.from(NEEDLE))
  } catch { return false }
}

/** Return { detected, hits: [file...] }; never guesses when absent. */
export function detectByok(userDataDir) {
  const hits = []
  if (!userDataDir) return { detected: false, hits }
  const plain = ['app_storage.json', 'Preferences', 'Local State']
  for (const f of plain) if (hasToken(join(userDataDir, f))) hits.push(f)
  const ldb = join(userDataDir, 'Local Storage', 'leveldb')
  try {
    for (const n of readdirSync(ldb)) {
      if (!/\.(log|ldb)$/.test(n)) continue
      if (hasToken(join(ldb, n))) hits.push('Local Storage/leveldb/' + n)
    }
  } catch { /* directory missing */ }
  return { detected: hits.length > 0, hits }
}

export function byokNote(r) {
  if (!r?.detected) return ''
  return 'BYOK detected: local chat uses the public Gemini Developer API directly and bypasses AgArmor L3/L4/L5 routing; remove custom API keys in Antigravity Settings to use subscription routing.'
}
