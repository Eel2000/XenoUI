[CmdletBinding()]
param(
    # Defaults to XenoPackageVersion in Directory.Build.props.
    [string]$Version,
    [string]$OutputDirectory,
    [string]$PackageCache = (Join-Path ([Environment]::GetFolderPath('UserProfile')) '.nuget/packages'),
    # Packs from a dirty working tree; Source Link would then point at a commit that lacks the changes.
    [switch]$AllowDirty
)
# Produces every package published to nuget.org in packages/<version>/, verifies them,
# and prints the push commands. Nothing is pushed: publishing stays a manual decision.
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))

if (!$Version) {
    $props = Get-Content -LiteralPath (Join-Path $repo 'Directory.Build.props') -Raw
    if ($props -notmatch '<XenoPackageVersion[^>]*>([^<]+)</XenoPackageVersion>') { throw 'XenoPackageVersion not found in Directory.Build.props.' }
    $Version = $Matches[1]
}
if ($Version -notmatch '^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$') { throw "Invalid package version '$Version'." }
if (!$OutputDirectory) { $OutputDirectory = Join-Path $repo "packages/$Version" }
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)

$dirty = [bool](& git -C $repo status --porcelain)
if ($dirty -and !$AllowDirty) {
    throw 'The working tree has uncommitted changes. Commit them first (Source Link records the commit), or pass -AllowDirty for a dry run.'
}
$commit = (& git -C $repo rev-parse HEAD).Trim()

# Everything that ships, in dependency order. XenoUI.Platforms needs the Android and iOS workloads (macOS not required to pack).
$projects = @(
    'XenoUI.Core', 'XenoUI.StandardLibrary', 'XenoUI.Media',
    'XenoUI.Platforms', 'XenoUI.Media.Android',
    'Xeno.SDK', 'XenoUI.Tooling', 'templates/XenoUI.Templates'
)

if (Test-Path $OutputDirectory) { Remove-Item $OutputDirectory -Recurse -Force }
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
$taskTemp = Join-Path $repo 'artifacts/sdk-temp'
New-Item -ItemType Directory -Path $taskTemp -Force | Out-Null
$previousTemp = $env:TEMP; $previousTmp = $env:TMP
try {
    $env:TEMP = $taskTemp; $env:TMP = $taskTemp
    foreach ($path in $projects) {
        $name = Split-Path $path -Leaf
        Write-Host "Packing $name $Version"
        & dotnet pack (Join-Path $repo "$path/$name.csproj") -c Release -o $OutputDirectory `
            "-p:XenoPackageVersion=$Version" "-p:RestorePackagesPath=$PackageCache" `
            -p:ContinuousIntegrationBuild=true -p:NuGetAudit=false -p:EnableCodeSigning=false -v:minimal
        if ($LASTEXITCODE -ne 0) { throw "Packaging $name failed (exit $LASTEXITCODE). Check the required workloads." }
    }
} finally {
    $env:TEMP = $previousTemp; $env:TMP = $previousTmp
}

# ─── Verification: what nuget.org would reject or users would trip on ───
Add-Type -AssemblyName System.IO.Compression.FileSystem
$expected = $projects | ForEach-Object { if ($_ -like '*/*') { Split-Path $_ -Leaf } else { $_ } }
$problems = [Collections.Generic.List[string]]::new()
$packages = Get-ChildItem $OutputDirectory -Filter '*.nupkg'
foreach ($id in $expected) {
    if (!($packages | Where-Object Name -eq "$id.$Version.nupkg")) { $problems.Add("$id.$Version.nupkg is missing") }
}
foreach ($package in $packages) {
    $zip = [IO.Compression.ZipFile]::OpenRead($package.FullName)
    try {
        $entry = $zip.Entries | Where-Object { $_.FullName -like '*.nuspec' } | Select-Object -First 1
        $reader = [IO.StreamReader]::new($entry.Open()); [xml]$nuspec = $reader.ReadToEnd(); $reader.Dispose()
        $m = $nuspec.package.metadata
        $files = $zip.Entries.FullName
        if ($m.version -ne $Version) { $problems.Add("$($package.Name): version $($m.version)") }
        if (!$m.license -or $m.license.'#text' -ne 'BSL-1.0') { $problems.Add("$($package.Name): license expression missing") }
        if (!$m.icon -or $files -notcontains $m.icon) { $problems.Add("$($package.Name): icon missing") }
        if (!$m.readme -or $files -notcontains $m.readme) { $problems.Add("$($package.Name): readme missing") }
        if ($m.description -eq 'XenoUI declarative mobile framework.' -and $m.id -ne 'XenoUI.Templates') { $problems.Add("$($package.Name): generic description") }
        if ($m.repository.commit -and $m.repository.commit -ne $commit) { $problems.Add("$($package.Name): repository commit $($m.repository.commit) is not HEAD") }
        # Every XenoUI dependency must be a package of this same release.
        foreach ($dependency in @($m.dependencies.group.dependency) + @($m.dependencies.dependency)) {
            if (!$dependency -or $dependency.id -notlike 'Xeno*') { continue }
            if ($expected -notcontains $dependency.id) { $problems.Add("$($package.Name): depends on unpublished $($dependency.id)") }
            elseif ($dependency.version -notmatch [regex]::Escape($Version)) { $problems.Add("$($package.Name): depends on $($dependency.id) $($dependency.version)") }
        }
    } finally { $zip.Dispose() }
}
if ($problems.Count -gt 0) {
    $problems | ForEach-Object { Write-Host "FAIL $_" -ForegroundColor Red }
    throw "$($problems.Count) package problem(s); nothing should be pushed."
}

$hashes = Get-ChildItem $OutputDirectory -File | Where-Object Extension -in '.nupkg', '.snupkg' | Sort-Object Name |
    ForEach-Object { "{0}  {1}" -f (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), $_.Name }
Set-Content -LiteralPath (Join-Path $OutputDirectory 'SHA256SUMS') -Value $hashes -Encoding ascii

Write-Host ""
Write-Host "PASS $($packages.Count) packages verified for $Version (commit $($commit.Substring(0, 7)))." -ForegroundColor Green
Write-Host "Output: $OutputDirectory"
Write-Host ""
Write-Host "Publish (symbols are pushed alongside each .nupkg automatically):"
Write-Host "  dotnet nuget push `"$OutputDirectory\*.nupkg`" --api-key <NUGET_API_KEY> --source https://api.nuget.org/v3/index.json --skip-duplicate"
