import { EXIT } from '../util/args.mjs'
import { log } from '../util/log.mjs'

const PLAN = {
  install: 'layered installation (dry-run by default)',
  ensure: 'idempotent self-healing',
  rollback: 'single-layer rollback',
  uninstall: 'full rollback',
  reanchor: 're-anchor pipeline',
  divert: 'local routing proxy',
  rules: 'global rules management',
  armor: 'rules override management',
}

export function run(cfg, cmd, { flags }) {
  const stage = PLAN[cmd] || 'unknown'
  log.warn(`${cmd}: not implemented (${stage})`)
  log.info('Available: status / verify / doctor / host probe / autoprofile / sandbox / probe / selftest')
  return flags.json ? console.log(JSON.stringify({ cmd, implemented: false, stage })) : EXIT.ACTION
}
