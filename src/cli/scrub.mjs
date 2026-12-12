// scrub: remove legacy rule blocks, conflicting plugin dirs, and zombie keys; set GEMINI.md pointer.
import { EXIT } from '../util/args.mjs'
import { log } from '../util/log.mjs'
import { scan, install, takeoverGeminiMd } from '../layers/scrub.mjs'

export function run(cfg, { flags, rest }) {
  const sub = rest[0] || 'scan'

  if (sub === 'scan') {
    const st = scan(cfg)
    if (flags.json) { console.log(JSON.stringify(st, null, 2)); return st.pending ? EXIT.ACTION : EXIT.OK }
    for (const b of st.ruleBlocks) log.raw(`rule-block    ${b.tag}  ${b.file}`)
    for (const d of st.conflictDirs) log.raw(`conflict-dir  ${d}`)
    for (const k of st.zombieKeys) log.raw(`zombie-key    ${k}`)
    log.raw(st.pending ? `${st.pending} pending item(s)` : 'clean')
    return st.pending ? EXIT.ACTION : EXIT.OK
  }

  if (sub === 'apply') {
    const r = install(cfg, { apply: true })
    const t = takeoverGeminiMd(cfg, { apply: true })
    if (!r.ok || !t.ok) return EXIT.ACTION
    log.ok(r.changed ? 'Scrub complete' : 'Nothing to scrub')
    return EXIT.OK
  }

  log.error('scrub <scan|apply>')
  return EXIT.FATAL
}
