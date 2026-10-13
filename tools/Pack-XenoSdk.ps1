[CmdletBinding()]
param(
    [string]$Version = '0.1.0-preview.5',
    [string]$OutputDirectory,
    [string]$PackageCache = (Join-Path ([Environment]::GetFolderPath('UserProfile')) '.nuget/packages'),
    [switch]$SkipIos,
    [switch]$IncludeMedia,
    # Also builds the Visual Studio extension (XenoUI Preview) into artifacts/visualstudio.
    [switch]$IncludeVisualStudio,
    # Also builds the VS Code extension (XenoUI Preview, templates) into artifacts/vscode, one .vsix per platform.
    [switch]$IncludeVsCode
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
    $projects = @('XenoUI.Core', 'XenoUI.StandardLibrary', 'XenoUI.Platforms')
    if ($IncludeMedia) { $projects += @('XenoUI.Media', 'XenoUI.Media.Android') }
    $projects += @('Xeno.SDK', 'XenoUI.Tooling', 'templates/XenoUI.Templates')
    foreach ($path in $projects) {
        $name = Split-Path $path -Leaf
        & dotnet pack (Join-Path $repo "$path/$name.csproj") -c Release -o $OutputDirectory `
            "-p:XenoPackageVersion=$Version" "-p:RestorePackagesPath=$PackageCache" "-p:XenoSkipIos=$($SkipIos.IsPresent)" `
            -p:NuGetAudit=false -p:EnableCodeSigning=false -v:minimal
        if ($LASTEXITCODE -ne 0) { throw "Packaging $name failed (exit $LASTEXITCODE). Check the required workloads." }
    }
    if ($IncludeVisualStudio) {
        $extension = Join-Path $repo 'tools/visualstudio/XenoUI.VisualStudio/XenoUI.VisualStudio.csproj'
        & dotnet build $extension -c Release "-p:XenoPackageVersion=$Version" -p:NuGetAudit=false -v:minimal
        if ($LASTEXITCODE -ne 0) { throw "Building the Visual Studio extension failed (exit $LASTEXITCODE)." }
        $vsixDirectory = Join-Path $repo 'artifacts/visualstudio'
        New-Item -ItemType Directory -Path $vsixDirectory -Force | Out-Null
        Copy-Item (Join-Path $repo 'tools/visualstudio/XenoUI.VisualStudio/bin/Release/net8.0-windows8.0/XenoUI.VisualStudio.vsix') `
            (Join-Path $vsixDirectory "XenoUI.VisualStudio.$Version.vsix") -Force
        Write-Host "Visual Studio extension: $vsixDirectory"
    }
    if ($IncludeVsCode) {
        & node (Join-Path $repo 'tools/vscode-xenoui/scripts/package.js') --version $Version
        if ($LASTEXITCODE -ne 0) { throw "Packaging the VS Code extension failed (exit $LASTEXITCODE). Node.js 18+ is required." }
    }
    Write-Host "Local SDK feed: $OutputDirectory ($Version). No package was published."
} finally {
    $env:TEMP = $previousTemp; $env:TMP = $previousTmp
}
