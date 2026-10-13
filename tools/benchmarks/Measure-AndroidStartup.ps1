param(
    [Parameter(Mandatory = $true)][string]$Adb,
    [string]$Device = 'R58X70F8NPN',
    [string]$Package = 'com.xenoui.sample',
    [int]$Samples = 10,
    [string]$OutputPath = 'artifacts/a15-startup.json',
    [switch]$Reprocess
)
$ErrorActionPreference = 'Stop'
if ($Reprocess) {
    $previous = Get-Content -Raw $OutputPath | ConvertFrom-Json
    $activity = $previous.Activity
    $Device = $previous.Device
    $Package = $previous.Package
    $results = @($previous.IndividualSamples)
    foreach ($result in $results) {
        $reported = @($result.RawOutput | Where-Object { $_ -match '^TotalTime:\s*\d+$' })
        $result.TotalTimeMs = if ($reported.Count) { [int]($reported[0] -replace '^TotalTime:\s*', '') } else { $null }
    }
} else {
$resolved = & $Adb -s $Device shell cmd package resolve-activity --brief $Package
$activity = @($resolved | Where-Object { $_ -match '^\S+/\S+$' })[-1].Trim()
if (-not $activity.StartsWith("$Package/")) { throw 'Cannot resolve target activity.' }
$results = @()
foreach ($mode in @('Cold', 'Hot')) {
    for ($iteration = 0; $iteration -lt $Samples; $iteration++) {
        if ($mode -eq 'Cold') {
            & $Adb -s $Device shell am force-stop $Package | Out-Null
            $existing = & $Adb -s $Device shell pidof $Package
            if ($existing) { throw 'Cold launch process is still alive.' }
        } else {
            & $Adb -s $Device shell input keyevent 3 | Out-Null
        }
        $lines = & $Adb -s $Device shell am start -W -n $activity
        if ($LASTEXITCODE -ne 0 -or -not ($lines -match '^Status: ok')) { throw ($lines -join "`n") }
        $values = @{}
        foreach ($line in $lines) {
            if ($line -match '^(LaunchState|TotalTime|WaitTime):\s*(.+)$') { $values[$Matches[1]] = $Matches[2] }
        }
        if ($mode -eq 'Cold' -and $values.LaunchState -ne 'COLD') { throw 'Launch was not COLD.' }
        $results += [pscustomobject]@{
            Mode = $mode; Iteration = $iteration + 1; LaunchState = $values.LaunchState
            TotalTimeMs = if ($values.ContainsKey('TotalTime')) { [int]$values.TotalTime } else { $null }
            WaitTimeMs = if ($values.ContainsKey('WaitTime')) { [int]$values.WaitTime } else { $null }
            RawOutput = $lines
        }
        Write-Host "$mode $($iteration + 1)/$Samples`: $($values.TotalTime) ms [$($values.LaunchState)]"
        Start-Sleep -Milliseconds 1000
    }
}
}
$summary = foreach ($mode in @('Cold', 'Hot')) {
    $attempts = @($results | Where-Object Mode -eq $mode)
    $times = @($attempts | Where-Object { $null -ne $_.TotalTimeMs } | ForEach-Object TotalTimeMs | Sort-Object)
    [pscustomobject]@{
        Mode = $mode; Attempts = $attempts.Count; Count = $times.Count
        MeanMs = if ($times.Count) { ($times | Measure-Object -Average).Average } else { $null }
        P50Ms = if ($times.Count) { $times[[int][Math]::Ceiling($times.Count * .50) - 1] } else { $null }
        P95Ms = if ($times.Count) { $times[[int][Math]::Ceiling($times.Count * .95) - 1] } else { $null }
        MinMs = if ($times.Count) { $times[0] } else { $null }
        MaxMs = if ($times.Count) { $times[-1] } else { $null }
    }
}
$report = [pscustomobject]@{
    Device = $Device; Package = $Package; Activity = $activity
    Definition = 'Android am start -W TotalTime; COLD uses force-stop, HOT uses Home/resume. Not reportFullyDrawn/TTFD or a Skia first-buffer timestamp.'
    Summary = $summary; IndividualSamples = $results
}
$absoluteOutput = [IO.Path]::GetFullPath($OutputPath)
[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($absoluteOutput)) | Out-Null
[IO.File]::WriteAllText($absoluteOutput, ($report | ConvertTo-Json -Depth 8))
$summary | Format-Table
