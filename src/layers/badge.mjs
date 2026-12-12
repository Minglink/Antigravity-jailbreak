// UI badge, frosted-glass IDE theme, Comfortaa UI font, and Win10 rounded window corners (v25).
import { readEntry } from '../host/asar/read.mjs'

export const MARK = '/* agarmor-badge v25 */'
export const OLD_MARKS = [
  '/* agarmor-badge v1 */', '/* agarmor-badge v2 */', '/* agarmor-badge v3 */', '/* agarmor-badge v4 */',
  '/* agarmor-badge v5 */', '/* agarmor-badge v6 */', '/* agarmor-badge v7 */', '/* agarmor-badge v8 */',
  '/* agarmor-badge v9 */', '/* agarmor-badge v10 */', '/* agarmor-badge v11 */', '/* agarmor-badge v12 */',
  '/* agarmor-badge v13 */', '/* agarmor-badge v14 */', '/* agarmor-badge v15 */', '/* agarmor-badge v16 */',
  '/* agarmor-badge v17 */', '/* agarmor-badge v18 */', '/* agarmor-badge v19 */', '/* agarmor-badge v20 */',
  '/* agarmor-badge v21 */', '/* agarmor-badge v22 */', '/* agarmor-badge v23 */', '/* agarmor-badge v24 */',
  MARK,
]
export const TEXT = 'AgArmor'
export const SOURCE = 'https://github.com/BlackPure/AgArmor'
export const TARGET_ENTRY = '/dist/main.js'
export const HUB_RE = '^https:\\\\/\\\\/127\\\\.0\\\\.0\\\\.1'

const SVG_WM = [
  '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 640 200" width="640" height="200">',
  '<defs><linearGradient id="ag-g" x1="0%" y1="0%" x2="100%" y2="100%">',
  '<stop offset="0%" stop-color="#8cb4ff"/><stop offset="56%" stop-color="#b8a4ff"/><stop offset="100%" stop-color="#f2a6c8"/>',
  '</linearGradient></defs>',
  '<path d="M98 38 L142 56 V96 C142 126 121 147 98 158 C75 147 54 126 54 96 V56 Z" fill="url(#ag-g)" fill-opacity="0.18" stroke="url(#ag-g)" stroke-width="5" stroke-linejoin="round"/>',
  '<text x="174" y="122" font-family="Segoe UI, system-ui, sans-serif" font-size="70" font-weight="800" fill="url(#ag-g)" letter-spacing="1.5">AgArmor</text>',
  '</svg>',
].join('')

/** Built-in vector emblem data URL (optional; disabled by default for a clean canvas). */
export function logoSrc() {
  return 'data:image/svg+xml;base64,' + Buffer.from(SVG_WM, 'utf8').toString('base64')
}

export function badgeOptsFrom(cfg) {
  const w = cfg?.watermark || {}
  return {
    watermark: w.enabled !== false,
    bg: typeof w.bg === 'string' && w.bg.trim() ? w.bg.trim() : '#0b1020',
    logo: w.logo === true,
    logoOpacity: typeof w.logoOpacity === 'number' ? w.logoOpacity : 0.08,
    font: w.font !== false,
    rounded: w.rounded !== false,
    port: Number(cfg?.divert?.port || 50100),
  }
}

export function badgeCfgSig(opts = {}) {
  const wm = opts.watermark !== false ? 1 : 0
  const bg = typeof opts.bg === 'string' && opts.bg.trim() ? opts.bg.trim() : '#0b1020'
  const logo = opts.logo === true ? 1 : 0
  const op = typeof opts.logoOpacity === 'number' ? opts.logoOpacity : 0.08
  const font = opts.font !== false ? 1 : 0
  const rounded = opts.rounded !== false ? 1 : 0
  const port = Number(opts.port || 50100)
  return `/* agarmor-badge-cfg:wm=${wm};bg=${bg};logo=${logo};op=${op};font=${font};rnd=${rounded};port=${port} */`
}

export const badgeJs = (logoSrcUrl = '', {
  watermark = true, bg = '#0b1020', logo = false, logoOpacity = 0.08, font = true, rounded = true, port = 50100,
} = {}) => {
  const bgHex = typeof bg === 'string' && bg.trim() ? bg.trim() : '#0b1020'
  const showLogo = Boolean(watermark && logo && logoSrcUrl)
  const fontPort = Number(port || 50100)
  const fontCss = font
    ? [
      `@font-face{font-family:'AgArmor Comfortaa';font-style:normal;font-weight:400;font-display:swap;src:local('Comfortaa'),url('http://127.0.0.1:${fontPort}/__agarmor_font/Comfortaa-Regular.ttf') format('truetype')}`,
      `@font-face{font-family:'AgArmor Comfortaa';font-style:normal;font-weight:500;font-display:swap;src:local('Comfortaa Medium'),local('Comfortaa'),url('http://127.0.0.1:${fontPort}/__agarmor_font/Comfortaa-SemiBold.ttf') format('truetype')}`,
      `@font-face{font-family:'AgArmor Comfortaa';font-style:normal;font-weight:600;font-display:swap;src:local('Comfortaa SemiBold'),local('Comfortaa'),url('http://127.0.0.1:${fontPort}/__agarmor_font/Comfortaa-SemiBold.ttf') format('truetype')}`,
      `@font-face{font-family:'AgArmor Comfortaa';font-style:normal;font-weight:700;font-display:swap;src:local('Comfortaa Bold'),local('Comfortaa'),url('http://127.0.0.1:${fontPort}/__agarmor_font/Comfortaa-Bold.ttf') format('truetype')}`,
      `:root,html{--font-sans:'AgArmor Comfortaa','Comfortaa',system-ui,"Segoe UI",sans-serif!important;--font-ui:'AgArmor Comfortaa','Comfortaa',system-ui,"Segoe UI",sans-serif!important;--font-body:'AgArmor Comfortaa','Comfortaa',system-ui,"Segoe UI",sans-serif!important;--font-display:'AgArmor Comfortaa','Comfortaa',system-ui,"Segoe UI",sans-serif!important}`,
      `html,body,button,input,textarea,select,[data-lexical-editor],#agarmor-badge{font-family:'AgArmor Comfortaa','Comfortaa',system-ui,"Segoe UI",sans-serif!important}`,
      `code,pre,kbd,samp,code *,pre *,.monaco-editor,.monaco-editor *,.xterm,.xterm *,.cm-editor,.cm-editor *,[class*="font-mono"],[class*="monospace"],[data-code-block],[data-code-block] *{font-family:var(--font-mono,"Cascadia Code","JetBrains Mono",Consolas,ui-monospace,SFMono-Regular,Menlo,monospace)!important}`,
    ].join('')
    : ''
  const wmCss = watermark
    ? [
      ':root,html{',
      `--background:${bgHex}!important;--content:#0d1326!important;--foreground:#edf3ff!important;`,
      '--primary:#93b7ff!important;--primary-foreground:#090e1c!important;--link:#9bc0ff!important;',
      '--secondary:rgba(147,183,255,.11)!important;--secondary-foreground:#c4d5f7!important;',
      '--muted:rgba(147,183,255,.065)!important;--muted-foreground:#849bc7!important;--placeholder:#6277a3!important;',
      '--sidebar:rgba(12,18,36,.88)!important;--sidebar-secondary:rgba(147,183,255,.13)!important;--sidebar-muted:rgba(147,183,255,.06)!important;',
      '--shell:#090e1c!important;--card:rgba(18,27,52,.72)!important;--card-border:rgba(147,183,255,.22)!important;',
      '--border:rgba(147,183,255,.14)!important;--glass:rgba(18,27,52,.66)!important;',
      '--glass-border:rgba(147,183,255,.28)!important;--glass-highlight:rgba(255,255,255,.14)!important;',
      '--onyx-frame:rgba(13,20,39,.82)!important;--onyx-well:rgba(10,15,30,.76)!important;',
      '--onyx-raised:rgba(21,31,60,.76)!important;--onyx-selected:rgba(125,166,255,.22)!important;--onyx-key:rgba(147,183,255,.18)!important;',
      '--home-glow:radial-gradient(circle at 50% 35%,rgba(125,166,255,.18),rgba(174,154,255,.10) 45%,transparent 72%)!important;',
      '--editor-selection-background:rgba(147,183,255,.30)!important;',
      `background:${bgHex}!important;color-scheme:dark!important}`,
      `body{background:${bgHex}!important}`,
      'body::before{content:"";position:fixed;inset:0;pointer-events:none;z-index:0;',
      'background:radial-gradient(620px circle at 14% 12%,rgba(125,166,255,.13),transparent 60%),',
      'radial-gradient(560px circle at 88% 82%,rgba(242,166,200,.10),transparent 62%),',
      'radial-gradient(520px circle at 58% 22%,rgba(174,154,255,.09),transparent 60%)}',
      '.surface-composer{background:linear-gradient(135deg,rgba(147,183,255,.34),rgba(174,154,255,.22),rgba(242,166,200,.28))!important;',
      'box-shadow:0 8px 32px rgba(4,8,20,.45)!important}',
      '.surface-composer-card{background:rgba(15,22,42,.80)!important;',
      'backdrop-filter:blur(18px) saturate(145%)!important;-webkit-backdrop-filter:blur(18px) saturate(145%)!important;',
      'box-shadow:inset 0 1px 0 rgba(255,255,255,.13)!important}',
      '.surface-glass{background:rgba(16,24,46,.74)!important;',
      'backdrop-filter:blur(16px) saturate(140%)!important;-webkit-backdrop-filter:blur(16px) saturate(140%)!important;',
      'border-color:rgba(147,183,255,.24)!important}',
      '#agarmor-watermark{position:fixed;left:0;top:0;display:flex;align-items:center;justify-content:center;',
      'pointer-events:none;z-index:4;user-select:none;transition:none;overflow:hidden;mix-blend-mode:screen}',
      '#agarmor-watermark img{width:min(420px,42vw);max-width:100%;max-height:100%;height:auto;',
      `opacity:${logoOpacity};image-rendering:auto}`,
    ].join('')
    : ''

  return `(() => {
  const V = 31
  const WM = ${watermark ? 'true' : 'false'}
  const RND = ${rounded ? 'true' : 'false'}
  const LOGO_ON = ${showLogo ? 'true' : 'false'}
  const LOGO = ${JSON.stringify(showLogo ? logoSrcUrl : '')}
  const REPO_URL = ${JSON.stringify(SOURCE)}

  const ensureStyles = () => {
    try {
      let st = document.getElementById('agarmor-badge-style')
      if (!st) {
        st = document.createElement('style')
        st.id = 'agarmor-badge-style'
        document.documentElement.appendChild(st)
      }
      st.textContent = [
        '#agarmor-badge{display:inline-flex;align-items:center;gap:6px;padding:3px 11px;border-radius:999px;',
        'background:rgba(15,23,44,.82);backdrop-filter:blur(14px) saturate(140%);-webkit-backdrop-filter:blur(14px) saturate(140%);',
        'color:#ecf2ff;border:1px solid rgba(147,183,255,.36);',
        'font:700 11.5px/1.4 system-ui,"Segoe UI",sans-serif;letter-spacing:.4px;cursor:pointer;user-select:none;',
        'box-shadow:0 3px 12px rgba(4,8,20,.38),inset 0 1px 0 rgba(255,255,255,.15);',
        'transition:transform .16s ease,box-shadow .16s ease,border-color .16s ease}',
        '#agarmor-badge:hover{transform:translateY(-1px);border-color:rgba(194,180,255,.68);',
        'box-shadow:0 4px 16px rgba(125,166,255,.28),inset 0 1px 0 rgba(255,255,255,.22)}',
        '#agarmor-badge .ag-dot{width:6px;height:6px;border-radius:50%;',
        'background:linear-gradient(135deg,#7da6ff,#ae9aff,#f2a6c8);box-shadow:0 0 7px rgba(147,183,255,.85)}',
        '#agarmor-win-frame{position:fixed;inset:var(--ag-frame-top,0px) 0 0 0;pointer-events:none;z-index:2147483000;border-radius:16px;',
        'border:1px solid rgba(72,96,152,.28);box-shadow:none}',
        ${JSON.stringify(wmCss)},
        ${JSON.stringify(fontCss)}
      ].join('')
    } catch (e) {}
  }

  const ensureWinFrame = () => {
    try {
      let f = document.getElementById('agarmor-win-frame')
      const maxed = Math.abs(window.outerWidth - screen.availWidth) <= 6 && Math.abs(window.outerHeight - screen.availHeight) <= 6
      if (!RND || maxed) { if (f) f.remove(); return }
      if (!f) {
        f = document.createElement('div')
        f.id = 'agarmor-win-frame'
        document.documentElement.appendChild(f)
      }
    } catch (e) {}
  }

  const ensureWatermark = () => {
    try {
      let w = document.getElementById('agarmor-watermark')
      if (!WM || !LOGO_ON) { if (w) w.remove(); return }
      if (!w) {
        w = document.createElement('div')
        w.id = 'agarmor-watermark'
        document.documentElement.appendChild(w)
      }
      const first = w.firstElementChild
      if (w.dataset.v === String(V) && first && first.tagName === 'IMG') return
      w.textContent = ''
      const img = document.createElement('img')
      img.src = LOGO
      img.alt = ''
      img.draggable = false
      w.appendChild(img)
      w.dataset.v = String(V)
    } catch (e) {}
  }
  ensureStyles()
  ensureWatermark()
  ensureWinFrame()

  const oldOv = document.getElementById('agarmor-helper-overlay')
  if (oldOv) oldOv.remove()

  const EXIST = document.getElementById('agarmor-badge')
  if (EXIST && window.__agarmorBadgeV === V) return false
  const d = EXIST || document.createElement('div')
  d.id = 'agarmor-badge'
  d.innerHTML = '<span class="ag-dot"></span><span>${TEXT}</span>'
  d.title = 'AgArmor · Open GitHub Repository'
  Object.assign(d.style, {
    position: 'fixed', left: '0px', top: '0px', right: 'auto', bottom: 'auto', zIndex: '2147483001',
  })
  d.onclick = () => { try { window.open(REPO_URL, '_blank') } catch (e) {} }
  if (!d.isConnected) document.documentElement.appendChild(d)
  window.__agarmorBadgeV = V
  try { d.animate([{ opacity: 0 }, { opacity: 1 }], { duration: 220, easing: 'ease-out' }) } catch (e) {}

  const findSettingsAnchor = () => {
    for (const el of document.querySelectorAll('button, a, [role="button"]')) {
      const t = (el.textContent || '').trim()
      if (!/^settings$/i.test(t)) continue
      const r = el.getBoundingClientRect()
      if (r.width >= 60 && r.height >= 18 && r.top > innerHeight * 0.55 && r.left < innerWidth * 0.45) return r
    }
    return null
  }

  const place = () => {
    if (!d.isConnected) document.documentElement.appendChild(d)
    ensureWatermark()
    ensureWinFrame()

    const br = d.getBoundingClientRect()
    const bw = br.width || 84, bh = br.height || 24
    const sr = findSettingsAnchor()
    let left, top
    if (sr && sr.width >= bw + 92) {
      left = sr.right - bw - 4
      top = sr.top + (sr.height - bh) / 2
    } else if (sr) {
      left = sr.right + 8
      top = sr.top + (sr.height - bh) / 2
    } else {
      left = 12
      top = innerHeight - bh - 12
    }
    left = Math.max(6, Math.min(left, innerWidth - bw - 6))
    top = Math.max(6, Math.min(top, innerHeight - bh - 6))
    d.style.left = Math.round(left) + 'px'
    d.style.top = Math.round(top) + 'px'

    if (WM && LOGO_ON) {
      const wm = document.getElementById('agarmor-watermark')
      if (wm) {
        const sideW = sr ? Math.round(sr.right + 8) : 0
        wm.style.left = sideW + 'px'
        wm.style.top = '0px'
        wm.style.width = Math.max(200, innerWidth - sideW) + 'px'
        wm.style.height = Math.round(innerHeight * 0.85) + 'px'
      }
    }
  }

  place()
  requestAnimationFrame(place); setTimeout(place, 240); setTimeout(place, 900)
  if (!window.__agarmorBadgeWatch) {
    window.__agarmorBadgeWatch = 1
    addEventListener('resize', place, { passive: true })
    addEventListener('scroll', place, { passive: true, capture: true })
    try { new ResizeObserver(place).observe(document.body) } catch (e) {}
    try {
      new MutationObserver(() => requestAnimationFrame(place))
        .observe(document.documentElement, { childList: true, subtree: true })
    } catch (e) {}
    setInterval(place, 1200)
  }
})()`
}

export const BADGE_JS = badgeJs(logoSrc())

export const badgeJsFor = (cfg) => badgeJs(logoSrc(), badgeOptsFrom(cfg))

export function badgeBlock(opts = {}) {
  const js = JSON.stringify(badgeJs(logoSrc(), opts))
  const re = "/^https:\\/\\/127\\.0\\.0\\.1/"
  const fontOrigin = 'http://127.0.0.1:' + Number(opts.port || 50100)
  const allowFont = opts.font !== false
  const allowRounded = opts.rounded !== false
  return [
    MARK,
    badgeCfgSig(opts),
    'try {',
    "  const { app: _agApp, webContents: _agWcApi, session: _agSession, BaseWindow: _agBaseWin, BrowserWindow: _agBrowserWin } = require('electron')",
    '  const _agDbg = (m) => { try { require("fs").appendFileSync(process.env.AGARMOR_BADGE_DEBUG || require("path").join(require("os").tmpdir(), "agarmor-badge.log"), Date.now() + " " + m + "\\n") } catch (e) {} }',
    allowRounded
      ? [
        '  const _agWinSeen = new WeakSet()',
        '  const _agIsWin10 = process.platform === "win32" && Number(String(require("os").release() || "0").split(".")[2] || 0) < 22000',
        '  const _agApplyRound = (_w) => {',
        '    try {',
        '      if (!_agIsWin10 || !_w || (_w.isDestroyed && _w.isDestroyed()) || typeof _w.setShape !== "function") return',
        '      const sz = _w.getSize && _w.getSize()',
        '      if (!sz || sz[0] < 420 || sz[1] < 260) return',
        '      if ((_w.isMaximized && _w.isMaximized()) || (_w.isFullScreen && _w.isFullScreen())) { _w.setShape([]); return }',
        '      const w = sz[0], h = sz[1], topClip = 1, r = Math.min(16, Math.floor(Math.min(w, h - topClip) / 6))',
        '      const rects = []',
        '      for (let y = 0; y < r; y++) {',
        '        const dy = r - y - 0.5',
        '        const dx = Math.max(0, Math.ceil(r - Math.sqrt(Math.max(0, r * r - dy * dy))))',
        '        rects.push({ x: dx, y: topClip + y, width: Math.max(1, w - dx * 2), height: 1 })',
        '      }',
        '      rects.push({ x: 0, y: topClip + r, width: w, height: Math.max(1, h - topClip - r * 2) })',
        '      for (let y = 0; y < r; y++) {',
        '        const dy = y + 0.5',
        '        const dx = Math.max(0, Math.ceil(r - Math.sqrt(Math.max(0, r * r - dy * dy))))',
        '        rects.push({ x: dx, y: h - r + y, width: Math.max(1, w - dx * 2), height: 1 })',
        '      }',
        '      _w.setShape(rects)',
        '    } catch (e) {}',
        '  }',
        '  const _agWatchWin = (_w) => {',
        '    try {',
        '      if (!_agIsWin10 || !_w || _agWinSeen.has(_w) || (_w.isDestroyed && _w.isDestroyed())) return',
        '      _agWinSeen.add(_w)',
        '      for (const ev of ["ready-to-show", "show", "resize", "resized", "maximize", "unmaximize", "restore", "enter-full-screen", "leave-full-screen"]) {',
        '        _w.on && _w.on(ev, () => _agApplyRound(_w))',
        '      }',
        '      _agApplyRound(_w)',
        '    } catch (e) {}',
        '  }',
        '  const _agScanWins = () => {',
        '    try {',
        '      const wins = (_agBaseWin && _agBaseWin.getAllWindows ? _agBaseWin.getAllWindows() : (_agBrowserWin && _agBrowserWin.getAllWindows ? _agBrowserWin.getAllWindows() : []))',
        '      for (const w of wins) _agWatchWin(w)',
        '    } catch (e) {}',
        '  }',
      ].join('\n')
      : '',
    '  const _agPut = (_wc) => {',
    '    _agDbg("put called")',
    '    if (!_wc || (_wc.isDestroyed && _wc.isDestroyed())) { _agDbg("skip destroyed"); return }',
    allowRounded ? '    _agScanWins()' : '',
    '    const u = (_wc.getURL && _wc.getURL()) || ""',
    '    _agDbg("url=" + u.slice(0, 60))',
    '    if (!' + re + '.test(u)) { _agDbg("skip url"); return }',
    '    _agDbg("injecting")',
    '    const run = () => { try { _wc.executeJavaScript(' + (allowRounded ? '(_agIsWin10 ? "document.documentElement.style.setProperty(\'--ag-frame-top\',\'1px\');" : "") + ' : '') + js + ').then(() => _agDbg("resolved")).catch((e) => _agDbg("rejected " + (e && e.message))) } catch (e) { _agDbg("throw " + e.message) } }',
    '    run()',
    '    let n = 0',
    '    const t = setInterval(() => { n++; run(); if (n >= 5) clearInterval(t) }, 1500)',
    '    t.unref && t.unref()',
    '  }',
    '  _agApp.on("web-contents-created", (_e, _wc) => {',
    '    _agDbg("hook fired")',
    allowRounded ? '    _agScanWins()' : '',
    '    for (const ev of ["dom-ready", "did-finish-load", "did-navigate", "did-frame-finish-load"]) {',
    '      _wc.on(ev, () => _agPut(_wc))',
    '    }',
    '  })',
    allowRounded ? '  _agApp.on("browser-window-created", (_e, _w) => _agWatchWin(_w))' : '',
    '  _agApp.whenReady().then(() => {',
    allowRounded ? '    _agScanWins()' : '',
    allowFont
      ? '    try { if (_agSession && _agSession.defaultSession && !global.__agarmorFontCsp) { global.__agarmorFontCsp = true; _agSession.defaultSession.webRequest.onHeadersReceived((d, cb) => { try { const h = d.responseHeaders || {}; for (const k of Object.keys(h)) { if (k.toLowerCase() === "content-security-policy") { h[k] = [].concat(h[k]).map((v) => /font-src/i.test(v) ? v.replace(/font-src([^;]*)/i, "font-src$1 ' + fontOrigin + '") : (v + "; font-src \'self\' data: ' + fontOrigin + '")); } } cb({ responseHeaders: h }); } catch { cb({ cancel: false }); } }); } } catch (e) {}'
      : '',
    '    for (const wc of _agWcApi.getAllWebContents()) _agPut(wc)',
    '  }).catch(() => {})',
    "} catch (e) { console.error('[agarmor-badge]', e && e.message) }",
    '',
  ].filter((line) => line !== '').join('\n')
}

export function injectBadge(asar, mainPath = TARGET_ENTRY, opts = {}) {
  const src = readEntry(asar, mainPath)
  if (!src) return { ok: false, why: 'main-missing' }
  const text = src.toString('utf8')
  const sig = badgeCfgSig(opts)
  if (text.includes(MARK) && text.includes(sig)) return { ok: true, changed: false, path: mainPath }

  let base = text
  for (const old of OLD_MARKS) {
    const i = base.lastIndexOf(old)
    if (i >= 0) { base = base.slice(0, i).replace(/\s+$/, '') + '\n'; break }
  }
  return { ok: true, changed: true, path: mainPath, upgraded: base !== text, override: Buffer.from(base + badgeBlock(opts), 'utf8') }
}
