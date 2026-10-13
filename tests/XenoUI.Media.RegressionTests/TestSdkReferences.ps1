$ErrorActionPreference = 'Stop'
foreach ($platform in @('android', 'ios')) {
foreach ($sourceMode in @('true', 'false')) {
    foreach ($enabled in @('true', 'false')) {
        $itemType = if ($sourceMode -eq 'true') { 'ProjectReference' } else { 'PackageReference' }
        $result = dotnet msbuild "$PSScriptRoot/SdkReferences.xml" "-p:TargetFramework=net10.0-$platform" "-p:XenoUseProjectReferences=$sourceMode" "-p:XenoEnableMedia=$enabled" "-getItem:$itemType" -getProperty:DefineConstants | ConvertFrom-Json
        if ($LASTEXITCODE -ne 0) { throw 'SDK evaluation failed' }
        $mediaCount = @($result.Items.$itemType | Where-Object {
            if ($sourceMode -eq 'true') { $_.Filename -eq 'XenoUI.Media' }
            else { $_.Identity -eq 'XenoUI.Media' }
        }).Count
        $expected = if ($enabled -eq 'true') { 1 } else { 0 }
        if ($mediaCount -ne $expected) { throw "SDK opt-in failed: source=$sourceMode media=$enabled" }
        $nativeCount = @($result.Items.$itemType | Where-Object {
            if ($sourceMode -eq 'true') { $_.Filename -eq 'XenoUI.Media.Android' }
            else { $_.Identity -eq 'XenoUI.Media.Android' }
        }).Count
        $nativeExpected = if ($enabled -eq 'true' -and $platform -eq 'android') { 1 } else { 0 }
        if ($nativeCount -ne $nativeExpected) { throw 'Android media adapter leaked or missing' }
        $definePresent = ($result.Properties.DefineConstants -split ';') -contains 'XENO_MEDIA_ANDROID'
        if ($definePresent -ne ($nativeExpected -eq 1)) { throw 'Media entry point define mismatch' }
        Write-Output "PASS SDK platform=$platform source=$sourceMode media=$enabled"
    }
}
}
