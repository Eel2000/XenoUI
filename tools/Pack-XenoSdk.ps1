[CmdletBinding()]
param(
    [string]$Version = '0.1.0-preview.2',
    [string]$OutputDirectory,
    [string]$PackageCache = (Join-Path ([Environment]::GetFolderPath('UserProfile')) '.nuget/packages'),
    [switch]$SkipIos,
    [switch]$IncludeMedia
)
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (!$OutputDirectory) { $OutputDirectory = Join-Path $repo 'artifacts/packages' }
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
$taskTemp = Join-Path $repo 'artifacts/sdk-temp'
New-Item -ItemType Directory -Path $taskTemp -Force | Out-Null
$previousTemp = $env:TEMP; $previousTmp = $env:TMP
try {
    $env:TEMP = $taskTemp; $env:TMP = $taskTemp
    $projects = @('XenoUI.Core', 'XenoUI.StandardLibrary', 'XenoUI.Android')
    if ($IncludeMedia) { $projects += @('XenoUI.Media', 'XenoUI.Media.Android') }
    if (!$SkipIos) { $projects += 'XenoUI.Ios' }
    $projects += 'Xeno.SDK'
    foreach ($name in $projects) {
        & dotnet pack (Join-Path $repo "$name/$name.csproj") -c Release -o $OutputDirectory `
            "-p:XenoPackageVersion=$Version" "-p:RestorePackagesPath=$PackageCache" `
            -p:NuGetAudit=false -p:EnableCodeSigning=false -v:minimal
        if ($LASTEXITCODE -ne 0) { throw "Packaging $name failed (exit $LASTEXITCODE). Check the required workloads." }
    }
    Write-Host "Local SDK feed: $OutputDirectory ($Version). No package was published."
} finally {
    $env:TEMP = $previousTemp; $env:TMP = $previousTmp
}
