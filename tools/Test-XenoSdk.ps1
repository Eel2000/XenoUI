[CmdletBinding()]
param(
    [string]$Version = '0.1.0-preview.3',
    [string]$Feed,
    [string]$FallbackCache = (Join-Path ([Environment]::GetFolderPath('UserProfile')) '.nuget/packages'),
    [switch]$SkipAndroidBuild,
    [switch]$SkipIos
)
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (!$Feed) { $Feed = Join-Path $repo 'artifacts/packages' }
$Feed = [IO.Path]::GetFullPath($Feed)
# Deliberately outside checkout: no inherited repository props or resolver settings.
$probe = Join-Path ([IO.Path]::GetTempPath()) ('xeno-sdk-consumer-' + [Guid]::NewGuid().ToString('N'))
if ([IO.Path]::GetFullPath($probe).StartsWith($repo + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Run this verifier with TEMP pointing outside the repository.'
}
New-Item -ItemType Directory -Path $probe | Out-Null
Copy-Item (Join-Path $repo 'tests/Xeno.SDK.RegressionTests/Fixtures/Consumer/*') $probe -Recurse
[IO.File]::WriteAllText((Join-Path $probe 'global.json'), (@{ 'msbuild-sdks' = @{ 'Xeno.SDK' = $Version } } | ConvertTo-Json))
$config = [xml]'<configuration><packageSources><clear/><add key="xeno" value=""/><add key="nuget.org" value="https://api.nuget.org/v3/index.json"/></packageSources><fallbackPackageFolders><clear/><add key="machine-cache" value=""/></fallbackPackageFolders></configuration>'
$config.configuration.packageSources.add[0].SetAttribute('value', $Feed)
$config.configuration.fallbackPackageFolders.add.SetAttribute('value', $FallbackCache)
$config.Save((Join-Path $probe 'NuGet.Config'))
$previousCache = $env:NUGET_PACKAGES
$env:NUGET_PACKAGES = $probe + '-packages'
function Invoke-Probe([string[]]$Arguments) {
    $result = & dotnet @Arguments 2>&1
    if ($LASTEXITCODE -ne 0) { throw ($result -join "`n") }
    return ($result -join "`n")
}
function Assert-Probe([bool]$Condition, [string]$Message) {
    if (!$Condition) { throw $Message }
    Write-Host "PASS $Message"
}
Push-Location $probe
try {
    $project = Join-Path $probe 'Consumer.csproj'
    $customProject = Join-Path $probe 'CustomConsumer.csproj'
    Write-Host (Invoke-Probe @('restore', $project, '-p:NuGetAudit=false', '-v:minimal'))
    $evaluation = Invoke-Probe @('msbuild', $project, '-p:DesignTimeBuild=true', '-getProperty:XenoUIProject,XenoRuntimeVersion,ApplicationId,ApplicationTitle,SupportedOSPlatformVersion', '-getItem:PackageReference,ProjectReference,Compile') | ConvertFrom-Json
    Assert-Probe ($evaluation.Items.ProjectReference.Count -eq 0) 'External consumer has no ProjectReference'
    Assert-Probe ($evaluation.Properties.XenoRuntimeVersion -eq $Version) 'SDK and runtime versions agree'
    Assert-Probe ($evaluation.Properties.ApplicationTitle -eq 'Xeno & SDK Probe') 'Consumer identity is respected'
    foreach ($name in @('XenoUI.Core', 'XenoUI.StandardLibrary', 'XenoUI.Platforms')) {
        Assert-Probe (@($evaluation.Items.PackageReference | Where-Object Identity -eq $name).Count -eq 1) "Automatic package $name"
    }
    Assert-Probe (@($evaluation.Items.Compile | Where-Object Identity -like '*MainActivity.cs').Count -eq 1) 'One Android entry point visible in design-time'
    $disabled = Invoke-Probe @('msbuild', $project, '-p:XenoGenerateEntryPoint=false', '-getItem:Compile') | ConvertFrom-Json
    Assert-Probe (@($disabled.Items.Compile | Where-Object Identity -like '*MainActivity.cs').Count -eq 0) 'Native entry point can be replaced'
    $overrides = Invoke-Probe @('msbuild', $project, '-p:ApplicationId=com.example.override', '-p:ApplicationTitle=Custom', '-p:SupportedOSPlatformVersion=26', '-p:XenoEnableImplicitUsings=false', '-getProperty:ApplicationId,ApplicationTitle,SupportedOSPlatformVersion', '-getItem:Using') | ConvertFrom-Json
    Assert-Probe ($overrides.Properties.ApplicationId -eq 'com.example.override' -and $overrides.Properties.ApplicationTitle -eq 'Custom' -and $overrides.Properties.SupportedOSPlatformVersion -eq '26') 'Native property overrides take priority'
    Assert-Probe (@($overrides.Items.Using | Where-Object Identity -like 'XenoUI.*').Count -eq 0) 'Implicit Xeno usings are optional'
    $noAssets = Invoke-Probe @('msbuild', $project, '-p:XenoEnableDefaultAssets=false', '-t:_XenoEmbedAssets', '-getItem:EmbeddedResource') | ConvertFrom-Json
    Assert-Probe (@($noAssets.Items.EmbeddedResource | Where-Object LogicalName -like 'XenoAsset/*').Count -eq 0) 'Default assets are optional'
    $generated = Invoke-Probe @('msbuild', $project, '-t:_XenoGeneratePlatformManifest,_XenoEmbedAssets', '-p:Configuration=Release', '-getProperty:AndroidManifest', '-getItem:EmbeddedResource') | ConvertFrom-Json
    Assert-Probe (@($generated.Items.EmbeddedResource | Where-Object LogicalName -eq 'XenoAsset/probe.txt').Count -eq 1) 'Asset logical name is stable'
    [xml]$android = Get-Content -LiteralPath (Join-Path $probe $generated.Properties.AndroidManifest) -Raw
    Assert-Probe (@($android.manifest.'uses-permission' | Where-Object { $_.GetAttribute('name', 'http://schemas.android.com/apk/res/android') -eq 'android.permission.CAMERA' }).Count -eq 1) 'Android permission is a manifest child'
    $androidSource = Join-Path $probe 'CustomAndroidManifest.xml'
    $sourceHash = (Get-FileHash $androidSource).Hash
    $custom = Invoke-Probe @('msbuild', $customProject, '-t:_XenoGeneratePlatformManifest', '-getProperty:AndroidManifest,ApplicationId') | ConvertFrom-Json
    Assert-Probe ($custom.Properties.AndroidManifest -like 'obj*xeno*AndroidManifest.xml') 'Custom Android manifest is merged under obj'
    [xml]$customAndroid = Get-Content -LiteralPath (Join-Path $probe $custom.Properties.AndroidManifest) -Raw
    Assert-Probe ($customAndroid.manifest.application.'meta-data'.GetAttribute('value', 'http://schemas.android.com/apk/res/android') -eq 'preserved') 'Custom Android manifest metadata is retained'
    Assert-Probe (@($customAndroid.manifest.'uses-permission' | Where-Object { $_.GetAttribute('name', 'http://schemas.android.com/apk/res/android') -eq 'android.permission.CAMERA' }).Count -eq 1) 'Existing Android permission is not duplicated'
    Assert-Probe ((Get-FileHash $androidSource).Hash -eq $sourceHash) 'Android source manifest remains unchanged'
    if (!$SkipAndroidBuild) {
        Write-Host (Invoke-Probe @('build', $project, '-c', 'Release', '--no-restore', '-p:RunAOTCompilation=false', '-p:AndroidEnableProfiledAot=false', '-p:PublishTrimmed=false', '-p:AndroidPackageFormats=apk', '-p:AndroidLinkTool=d8', '-p:AndroidEnableProguard=false', '-p:JavaMaximumHeapSize=1G', '-v:minimal'))
        Assert-Probe (Test-Path (Join-Path $probe 'bin/Release/net10.0-android/com.xenoui.sdkprobe-Signed.apk')) 'Android APK built outside checkout'
    }
    if (!$SkipIos) {
        $ios = Invoke-Probe @('msbuild', $project, '-p:TargetFramework=net10.0-ios', '-p:DesignTimeBuild=true', '-getProperty:SupportedOSPlatformVersion,AppBundleManifest', '-getItem:PackageReference,Compile') | ConvertFrom-Json
        Assert-Probe (@($ios.Items.PackageReference | Where-Object Identity -eq 'XenoUI.Platforms').Count -eq 1) 'iOS uses the shared host package'
        Assert-Probe (@($ios.Items.Compile | Where-Object Identity -like '*MainActivity.cs').Count -eq 0) 'Android entry point excluded from iOS'
        Assert-Probe ($ios.Properties.SupportedOSPlatformVersion -eq '13.0') 'iOS minimum version is preserved'
        Write-Host (Invoke-Probe @('msbuild', $project, '-p:TargetFramework=net10.0-ios', '-t:_XenoGeneratePlatformManifest'))
        [xml]$plist = Get-Content -LiteralPath $ios.Properties.AppBundleManifest -Raw
        Assert-Probe ($plist.plist.dict.key -contains 'NSCameraUsageDescription') 'iOS permission description generated'
        Assert-Probe (!(Test-Path (Join-Path $probe 'Info.plist'))) 'No Info.plist written into consumer sources'
        $iosSource = Join-Path $probe 'CustomInfo.plist'
        $sourceHash = (Get-FileHash $iosSource).Hash
        $custom = Invoke-Probe @('msbuild', $customProject, '-p:TargetFramework=net10.0-ios', '-t:_XenoGeneratePlatformManifest', '-getProperty:AppBundleManifest,ApplicationId') | ConvertFrom-Json
        Assert-Probe ($custom.Properties.AppBundleManifest -like '*obj*xeno*Info.plist') 'Custom iOS plist is merged under obj'
        [xml]$customIos = Get-Content -LiteralPath $custom.Properties.AppBundleManifest -Raw
        $keys = @($customIos.plist.dict.ChildNodes | Where-Object Name -eq 'key')
        Assert-Probe (($keys | Where-Object InnerText -eq 'CFBundleIdentifier').NextSibling.InnerText -eq 'com.example.custom') 'Custom iOS bundle identity is retained'
        Assert-Probe (($keys | Where-Object InnerText -eq 'NSCameraUsageDescription').NextSibling.InnerText -eq 'SDK & permission probe') 'iOS permission reason is updated with XML escaping'
        Assert-Probe ((Get-FileHash $iosSource).Hash -eq $sourceHash) 'iOS source plist remains unchanged'
    }
    $report = Join-Path $repo 'artifacts/xeno-sdk-verification.json'
    [IO.File]::WriteAllText($report, (@{ version = $Version; consumer = $probe; packageCache = $env:NUGET_PACKAGES; androidBuild = !$SkipAndroidBuild; iosEvaluation = !$SkipIos; success = $true } | ConvertTo-Json))
    Write-Host "Verification passed. Retained consumer: $probe"
} finally {
    Pop-Location
    $env:NUGET_PACKAGES = $previousCache
}
