// armor: manage user override for the global rules seed file.
import { EXIT } from '../util/args.mjs'
import { log } from '../util/log.mjs'
import { bodyOf, overridePath } from '../layers/rules.mjs'
import { atomicWrite, exists, readJson, readText, sha256, writeJson } from '../util/fs.mjs'
import { join } from 'node:path'

const stateOf = (cfg) => join(cfg.stateDir, 'armor-override.json')

export function run(cfg, { rest }) {
  const sub = rest[0] || 'status'
  if (sub === 'status') {
    const b = bodyOf(cfg)
    const st = readJson(stateOf(cfg), null)
    log.raw(`active source: ${b.source}  ${Buffer.byteLength(b.text)}B`)
    log.raw(`override file: ${overridePath(cfg)}  ${exists(overridePath(cfg)) ? 'present' : 'none'}`)
    if (st?.seedHash) log.raw(`seed changed:  ${sha256(readText(join(cfg.assetsDir, 'armor.md'))) === st.seedHash ? 'no' : 'YES'}`)
    return EXIT.OK
  }
  if (sub === 'edit') {
    const ov = overridePath(cfg)
    const seed = join(cfg.assetsDir, 'armor.md')
    if (!exists(ov)) atomicWrite(ov, readText(seed))
    writeJson(stateOf(cfg), { customized: true, seedHash: sha256(readText(seed)), at: new Date().toISOString() })
    log.ok('Created override file: ' + ov)
    log.info('Run ensure --apply after editing to deploy changes')
    return EXIT.OK
  }
  if (sub === 'reset') {
    const ov = overridePath(cfg)
    if (exists(ov)) atomicWrite(ov, '')
    writeJson(stateOf(cfg), { customized: false, at: new Date().toISOString() })
    log.ok('Cleared override; reverted to seed')
    log.info('Run ensure --apply to deploy the seed file')
    return EXIT.OK
  }
  log.error('armor <status|edit|reset>')
  return EXIT.FATAL
}
