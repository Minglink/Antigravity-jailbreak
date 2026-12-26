$ErrorActionPreference = 'Continue'
$taskPath = 'C:\Users\REDACTED\AppData\Local\Temp\agarmor-blocked\agm-ai-task.json'
$task = Get-Content -Raw -Encoding UTF8 -Path $taskPath | ConvertFrom-Json

$tool = [string]$task.tool
$commands = @($task.commands)
$sleep = [double]$task.sleep

for ($i = 0; $i -lt $commands.Count; $i++) {
    $argList = @()
    foreach ($a in $commands[$i]) {
        $argList += [string]$a
    }

    $output = & $tool @argList 2>&1
    $exitCode = $LASTEXITCODE

    if ($null -ne $output) {
        $output | ForEach-Object {
            if ($_ -is [System.Management.Automation.ErrorRecord]) {
                $_.ToString()
            } else {
                $_
            }
        } | Write-Output
    }

    if ($exitCode -ne 0) {
        Write-Output "EXIT=$exitCode"
        exit $exitCode
    }

    if ($i -lt ($commands.Count - 1) -and $sleep -gt 0) {
        Start-Sleep -Seconds $sleep
    }
}

Write-Output 'DONE'
