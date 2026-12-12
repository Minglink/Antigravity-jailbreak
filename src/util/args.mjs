export const FLAGS = new Set([
  'apply', 'json', 'force', 'force-foreign', 'dry', 'with-acl', 'clean', 'with-hosts',
  'help', 'version', 'all', 'verbose', 'auto-profile', 'proxy-only',
])
export const OPTS = new Set([
  'layer', 'workspaces', 'attempts', 'target', 'gate-mode', 'accept', 'accept-all',
  'dir', 'out', 'host', 'patches', 'limit', 'mode', 'port', 'id', 'cdp', 'min-score',
])

export class ArgError extends Error {}

export function parseArgs(argv) {
  const flags = {}
  const opts = {}
  const rest = []
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i]
    if (!a.startsWith('--')) { rest.push(a); continue }
    const body = a.slice(2)
    const eq = body.indexOf('=')
    if (eq > 0) {
      const k = body.slice(0, eq)
      if (!OPTS.has(k)) throw new ArgError(`unknown option --${k}`)
      opts[k] = body.slice(eq + 1)
      continue
    }
    if (FLAGS.has(body)) { flags[body] = true; continue }
    if (OPTS.has(body)) {
      const v = argv[i + 1]
      if (v === undefined || v.startsWith('--')) throw new ArgError(`--${body} needs a value`)
      opts[body] = v
      i++
      continue
    }
    throw new ArgError(`unknown flag --${body}`)
  }
  return { flags, opts, rest }
}

/** Exit codes: 0 OK, 1 Action Needed, 2 Fatal, 3 Skip/Cooldown */
export const EXIT = { OK: 0, ACTION: 1, FATAL: 2, SKIP: 3 }

export const USAGE = `agarmor <command> [options]

  status     [--json] [--host=]                 Summary of all layers
  verify     [--json] [--layer=] [--host=]       Verify applied patches and integrity
  doctor     [--json] [--host=]                  Preflight environment checks
  host probe [--json] [--host=]                  Inspect host version, anchors, and shape gate
  autoprofile [--apply] [--min-score=80] [--host=]
                                                 Synthesize & re-anchor host profile automatically
  sandbox    --target=<path> [--apply] [--json]  Test new Antigravity installer/dir in isolation
  install    [--apply] [--layer=] [--proxy-only] [--auto-profile] [--force]
                                                 Layered installation (dry-run by default)
  ensure     [--apply] [--force] [--auto-profile]
                                                 Idempotent self-healing across all layers
  rollback   --layer=<name>                      Revert a single layer
  uninstall  [--apply]                           Full rollback of all layers and proxy
  reanchor   [--accept=|--accept-all] [--apply]  Re-anchor dead binary probes manually
  divert     <start|stop|restart|status>         Manage local routing proxy
  rules      <audit|disarm>                      Inspect or disarm workspace rules
  armor      <status|edit|reset>                 Manage system prompt override
  probe      <bank|measure|alive> [--gate-mode=observe|enforce]
  selftest                                       Run isolated self-checks (ASAR/hooks/state/scorer)

Exit codes: 0 OK | 1 Action needed | 2 Fatal | 3 Skipped/Cooldown`
