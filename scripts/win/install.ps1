# AgArmor - Installer (Windows)
param(
  [switch]$ProxyOnlyFallback,
  [switch]$NonInteractive
)

$ErrorActionPreference = 'Stop'
try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false) } catch {}
chcp 65001 > $null 2>&1

$ScriptDir = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
$Kit = (Resolve-Path (Join-Path $ScriptDir '..\..')).Path
$Cli = Join-Path $Kit 'bin\agarmor.mjs'

function Pause-IfInteractive($msg = 'Press Enter to exit') {
  try {
    if ($NonInteractive -or [Console]::IsInputRedirected) { return }
    Read-Host $msg | Out-Null
  } catch {}
}

function Fail($msg, $hint) {
  Write-Host ''
  Write-Host ('[X] ' + $msg) -ForegroundColor Red
  if ($hint) { Write-Host ('    ' + $hint) -ForegroundColor Yellow }
  Write-Host ''
  Pause-IfInteractive
  [Environment]::Exit(1)
}

Write-Host '==============================================' -ForegroundColor Green
Write-Host '  AgArmor - Installer' -ForegroundColor Green
Write-Host '  Layered Compatibility & Routing Engine' -ForegroundColor DarkGreen
Write-Host '==============================================' -ForegroundColor Green
Write-Host ''

# 1) Preflight: Node.js >= 20
$node = Get-Command node -ErrorAction SilentlyContinue
if (-not $node) {
  Write-Host '[!] Node.js (v20+) was not found on PATH.' -ForegroundColor Yellow
  $winget = Get-Command winget -ErrorAction SilentlyContinue
  if ($winget -and -not $NonInteractive -and -not [Console]::IsInputRedirected) {
    $ans = Read-Host '    Install Node.js LTS automatically via winget? [Y/n]'
    if ($ans -eq '' -or $ans -match '^[Yy]') {
      & winget install -e --id OpenJS.NodeJS.LTS --accept-source-agreements --accept-package-agreements
      $env:Path = [Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' + [Environment]::GetEnvironmentVariable('Path', 'User')
      $node = Get-Command node -ErrorAction SilentlyContinue
    }
  }
  if (-not $node) {
    Fail 'Node.js v20+ is required.' 'Install Node.js LTS from https://nodejs.org/ and re-run Install.cmd.'
  }
}

$ver = & node -v
if ([int](($ver -replace '^v','') -split '\.')[0] -lt 20) {
  Fail ('Node.js version is too old: ' + $ver) 'Upgrade to Node.js 20+ and re-run Install.cmd.'
}
if (-not (Test-Path $Cli)) {
  Fail ('Incomplete package, missing ' + $Cli) 'Re-extract the release archive completely.'
}

# 2) Preflight: Host probe & auto-profile synthesis
$probe = & node $Cli host probe --json 2>$null | Out-String
if (-not $probe) { Fail 'Host probe failed.' 'Ensure Antigravity IDE is installed and has been launched at least once.' }
$info = $probe | ConvertFrom-Json
if (-not $info.version) { Fail 'Antigravity installation directory not found.' 'Install Antigravity IDE, launch it once, then re-run Install.cmd.' }

Write-Host ('[*] Detected Antigravity IDE ' + $info.version) -ForegroundColor Cyan
if ($info.synthesized) {
  Write-Host '[*] Unknown host version detected -> synthesizing & persisting adaptive profile...' -ForegroundColor Cyan
  & node $Cli autoprofile --apply | Out-Host
}

$shape = if ($info.binary -and $info.binary.shape) { $info.binary.shape } else { 'unknown' }
$cov = if ($info.binary -and $null -ne $info.binary.coverage) { [math]::Round(($info.binary.coverage * 100), 1) } else { 0 }
Write-Host ('[*] Binary anchor coverage: ' + $cov + '% (shape: ' + $shape + ')') -ForegroundColor Cyan

$installArgs = @('install', '--apply', '--force')
$proxyOnly = $false

if ($shape -eq 'foreign' -or $cov -lt 85) {
  Write-Host ''
  Write-Host ('[!] Anchor coverage is below 85% (' + $cov + '%).') -ForegroundColor Yellow
  Write-Host '    You can safely continue in Proxy-Only mode (rules, hooks, ASAR routing, updater freeze)' -ForegroundColor Yellow
  Write-Host '    without modifying language_server.exe.' -ForegroundColor Yellow
  if ($ProxyOnlyFallback) {
    $proxyOnly = $true
  } elseif (-not $NonInteractive -and -not [Console]::IsInputRedirected) {
    $choice = Read-Host '    Choose mode: [P] Proxy-Only safe fallback (recommended) / [F] Force binary patch / [A] Abort'
    if ($choice -match '^[Aa]') { Fail 'Aborted by user.' 'Run Safe-Upgrade.cmd to generate a diagnostic report.' }
    if ($choice -notmatch '^[Ff]') { $proxyOnly = $true }
  } else {
    $proxyOnly = $true
  }
}

if ($proxyOnly) {
  Write-Host '[*] Using Proxy-Only mode (--proxy-only): skipping binary layer.' -ForegroundColor Yellow
  $installArgs += '--proxy-only'
}

# 3) Stop running Antigravity processes
$running = @(Get-Process -Name 'Antigravity', 'language_server' -ErrorAction SilentlyContinue)
if ($running.Count -gt 0) {
  Write-Host ''
  Write-Host ('[*] Stopping ' + $running.Count + ' running Antigravity process(es) to patch exe/asar...') -ForegroundColor Cyan
  $running | Stop-Process -Force -ErrorAction SilentlyContinue
  Start-Sleep -Seconds 3
}

# 4) Install layers
Write-Host ''
Write-Host '[*] Installing layers (baseline / rules / hooks / ide / binary / updater freeze)...' -ForegroundColor Cyan
& node $Cli @installArgs
if ($LASTEXITCODE -ne 0) {
  Fail 'One or more layers failed to install (see output above).' 'Re-run Install.cmd after closing Antigravity.'
}

# 5) Start or restart local routing proxy (mandatory so updated frames/rules reload in memory)
& node $Cli divert restart
if ($LASTEXITCODE -ne 0) {
  Write-Host ''
  Write-Host '[!] Local proxy failed to start -> rolling back app.asar to keep sign-in working.' -ForegroundColor Yellow
  & node $Cli rollback --layer=ide --apply | Out-Null
  Fail 'Local proxy failed to start; ASAR routing reverted.' 'Check logs\divert.log and re-run Install.cmd.'
}

# 5.5) Register silent startup shortcut (zero console window)
try {
  $startup = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\Startup'
  if (Test-Path $startup) {
    $legacyName = (-join ([int[]]@(0x65E0,0x9650,0x004E,0x4EE3,0x002D,0x53CD,0x91CD,0x529B,0x002D,0x4EE3,0x7406) | ForEach-Object { [char]$_ })) + '.lnk'
    $legacy = Join-Path $startup $legacyName
    if (Test-Path $legacy) { Remove-Item $legacy -Force -ErrorAction SilentlyContinue }
    $lnk = Join-Path $startup 'AgArmor-Proxy.lnk'
    $sh = New-Object -ComObject WScript.Shell
    $s = $sh.CreateShortcut($lnk)
    $s.TargetPath = 'wscript.exe'
    $s.Arguments = '//B //NoLogo "' + (Join-Path $ScriptDir 'start-proxy-hidden.vbs') + '"'
    $s.WorkingDirectory = $Kit
    $s.WindowStyle = 7
    $s.Save()
    Write-Host '[*] Registered silent proxy autostart in Startup folder (AgArmor-Proxy.lnk)' -ForegroundColor Cyan
  }
} catch {
  Write-Host '[!] Could not register Startup shortcut (run Restart-Proxy.cmd manually after reboot).' -ForegroundColor Yellow
}

# 6) Launch & Verify
Write-Host ''
Write-Host '[*] Launching Antigravity and verifying...' -ForegroundColor Cyan
& node $Cli app start --cdp=9222 | Out-Null
Start-Sleep -Seconds 20

if ($proxyOnly) {
  & node $Cli verify --layer=ide
} else {
  & node $Cli verify
}
$vcode = $LASTEXITCODE

$bcode = 1
if ($vcode -eq 0) {
  Write-Host '[*] Checking UI badge (waiting for renderer)...' -ForegroundColor DarkGray
  for ($i = 1; $i -le 2; $i++) {
    & node $Cli badge check
    $bcode = $LASTEXITCODE
    if ($bcode -eq 0) { break }
    if ($i -lt 2) { Start-Sleep -Seconds 10 }
  }
}

Write-Host ''
if ($vcode -eq 0) {
  Write-Host '[OK] Installation complete and verified.' -ForegroundColor Green
  if ($proxyOnly) {
    Write-Host '     Mode: Proxy-Only (ASAR routing + hooks + rules + updater freeze).' -ForegroundColor Yellow
  } else {
    Write-Host '     Mode: Full 6-layer armor active.' -ForegroundColor Green
  }
  if ($bcode -ne 0) {
    Write-Host '     Note: UI badge did not respond yet during startup; run Verify.cmd later to confirm.' -ForegroundColor DarkGray
  }
  [Environment]::Exit(0)
}

Write-Host '[!] Installation finished with verification warnings (see output above).' -ForegroundColor Yellow
Write-Host '    Try closing Antigravity completely and re-running Install.cmd, or run Uninstall.cmd.' -ForegroundColor Yellow
Write-Host ''
Pause-IfInteractive
exit 1
