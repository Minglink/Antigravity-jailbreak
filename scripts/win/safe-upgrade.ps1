# AgArmor - Safe Sandbox Upgrader (Windows)
param(
  [string]$Target = '',
  [switch]$ApplyNow
)

$ErrorActionPreference = 'Stop'
try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false) } catch {}
chcp 65001 > $null 2>&1

$ScriptDir = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
$Kit = (Resolve-Path (Join-Path $ScriptDir '..\..')).Path
$Cli = Join-Path $Kit 'bin\agarmor.mjs'

function Pause-IfInteractive($msg = 'Press Enter to exit') {
  try {
    if ([Console]::IsInputRedirected) { return }
    Read-Host $msg | Out-Null
  } catch {}
}

Write-Host '==============================================' -ForegroundColor Cyan
Write-Host '  AgArmor - Safe Upgrade Sandbox' -ForegroundColor Cyan
Write-Host '==============================================' -ForegroundColor Cyan
Write-Host ''

if (-not (Get-Command node -ErrorAction SilentlyContinue)) {
  Write-Host '[X] Node.js v20+ not found.' -ForegroundColor Red
  Pause-IfInteractive
  exit 1
}

if (-not $Target) {
  if ([Console]::IsInputRedirected) {
    Write-Host '[X] Missing -Target argument.' -ForegroundColor Red
    exit 1
  }
  Write-Host 'Enter or drag-and-drop path to the new AntigravitySetup.exe, .zip, or unpacked folder:' -ForegroundColor Yellow
  $Target = (Read-Host 'Target path').Trim().Trim('"')
}

if (-not $Target -or -not (Test-Path $Target)) {
  Write-Host ('[X] Target not found: ' + $Target) -ForegroundColor Red
  Pause-IfInteractive
  exit 1
}

Write-Host ('[*] Testing in isolated sandbox (live Antigravity will NOT be touched): ' + $Target) -ForegroundColor Cyan
& node $Cli sandbox --target="$Target"
$code = $LASTEXITCODE

if ($code -ne 0) {
  Write-Host ''
  Write-Host '[!] Sandbox check failed. Your live Antigravity installation was NOT modified.' -ForegroundColor Yellow
  Write-Host '    Diagnostic report saved to: logs\upgrade-breakage-report.json' -ForegroundColor Yellow
  Pause-IfInteractive
  exit 1
}

Write-Host ''
$doApply = $ApplyNow
if (-not $doApply -and -not [Console]::IsInputRedirected) {
  $ans = Read-Host 'Sandbox verification PASSED. Upgrade live Antigravity installation now? [y/N]'
  $doApply = ($ans -match '^[Yy]')
}

if ($doApply) {
  Write-Host '[*] Applying verified upgrade to live installation...' -ForegroundColor Cyan
  & node $Cli sandbox --target="$Target" --apply
  if ($LASTEXITCODE -eq 0) {
    Write-Host '[OK] Live installation upgraded and re-armored.' -ForegroundColor Green
  } else {
    Write-Host '[X] Upgrade apply encountered an error. Check logs.' -ForegroundColor Red
    Pause-IfInteractive
    exit 1
  }
} else {
  Write-Host '[*] Skipped applying to live installation. Verified profile was saved to profiles\hosts\.' -ForegroundColor DarkGray
}

Pause-IfInteractive
