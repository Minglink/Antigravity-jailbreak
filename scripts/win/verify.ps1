# AgArmor - Verification (Windows)
$ErrorActionPreference = 'Continue'
try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false) } catch {}
chcp 65001 > $null 2>&1

$ScriptDir = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
$Kit = (Resolve-Path (Join-Path $ScriptDir '..\..')).Path
$Cli = Join-Path $Kit 'bin\agarmor.mjs'

Write-Host '==============================================' -ForegroundColor Cyan
Write-Host '  AgArmor - Verification' -ForegroundColor Cyan
Write-Host '==============================================' -ForegroundColor Cyan
Write-Host ''

& node $Cli doctor
$s0 = $LASTEXITCODE
Write-Host ''
& node $Cli status
$s1 = $LASTEXITCODE
Write-Host ''
& node $Cli verify
$s2 = $LASTEXITCODE
Write-Host ''
& node $Cli divert status
$s3 = $LASTEXITCODE
Write-Host ''
& node $Cli badge check
$s4 = $LASTEXITCODE

Write-Host ''
Write-Host '--- Live Runtime Diagnostics ---' -ForegroundColor DarkCyan
$lsRouted = $true
try {
  $lsProcs = @(Get-CimInstance Win32_Process -Filter "Name='language_server.exe'" -ErrorAction SilentlyContinue)
  if ($lsProcs.Count -eq 0) {
    Write-Host '[i] language_server.exe is not running (will route on next prompt).' -ForegroundColor DarkGray
  } else {
    foreach ($p in $lsProcs) {
      $cl = [string]$p.CommandLine
      if ($cl -match '127\.0\.0\.1:') {
        Write-Host ('[OK] language_server.exe (PID ' + $p.ProcessId + ') is routed to local proxy.') -ForegroundColor Green
      } else {
        Write-Host ('[!] WARNING: live language_server.exe (PID ' + $p.ProcessId + ') is NOT routed to 127.0.0.1 -- close Antigravity completely and restart!') -ForegroundColor Yellow
        $lsRouted = $false
      }
    }
  }
} catch {
  Write-Host '[!] Could not inspect language_server.exe command line.' -ForegroundColor Yellow
}

$dlog = Join-Path $Kit 'logs\divert.log'
if (Test-Path $dlog) {
  $lines = @(Get-Content $dlog -ErrorAction SilentlyContinue)
  $lastStart = ($lines | Where-Object { $_ -match ' START ' } | Select-Object -Last 1)
  $lastEgress = ($lines | Where-Object { $_ -match ' EGRESS ' } | Select-Object -Last 1)
  $shapeCount = @($lines | Where-Object { $_ -match ' SHAPE ' }).Count
  $streamCount = @($lines | Where-Object { $_ -match ' INJECT-STREAM ' }).Count
  $upErrCount = @($lines | Where-Object { $_ -match ' UPSTREAM-ERROR ' }).Count
  if ($lastStart) { Write-Host ('[i] proxy: ' + $lastStart) -ForegroundColor DarkGray }
  if ($lastEgress) { Write-Host ('[i] proxy: ' + $lastEgress) -ForegroundColor DarkGray }
  Write-Host ("[i] traffic: SHAPE=$shapeCount  INJECT-STREAM=$streamCount  UPSTREAM-ERROR=$upErrCount") -ForegroundColor DarkGray
} else {
  Write-Host '[i] logs\divert.log not created yet (no requests intercepted so far).' -ForegroundColor DarkGray
}

Write-Host ''
if ($s0 -eq 0 -and $s2 -eq 0 -and $s3 -eq 0 -and $s4 -eq 0 -and $lsRouted) {
  Write-Host '[OK] Verification passed: hooks, patches, proxy routing, and UI badge are active.' -ForegroundColor Green
} elseif ($s3 -eq 0 -and $lsRouted) {
  Write-Host '[!] Partial pass: proxy is running, check doctor/verify/badge details above.' -ForegroundColor Yellow
} else {
  Write-Host '[!] Verification failed. Close Antigravity completely and re-run Install.cmd to repair.' -ForegroundColor Yellow
}
Write-Host ''
try { if (-not [Console]::IsInputRedirected) { Read-Host 'Press Enter to exit' | Out-Null } } catch {}
