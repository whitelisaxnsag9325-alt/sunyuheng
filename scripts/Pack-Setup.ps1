#requires -Version 7.0
# Stable Windows installer only. Each build uses an isolated output directory.
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath (Join-Path $PSScriptRoot '..')
try {
    $keyName = 'BwaaDesktop.Sunyuheng.UpdateSigning.v1'
    if (![Security.Cryptography.CngKey]::Exists($keyName)) {
        throw 'Missing Windows publishing key. Sign from the original publishing account.'
    }
    $key = [Security.Cryptography.CngKey]::Open($keyName)
    $public = [Convert]::ToBase64String($key.Export([Security.Cryptography.CngKeyBlobFormat]::EccPublicBlob))
    if (!(Get-Content -LiteralPath src\SignedGithubFeed.cs -Raw).Contains('"'+$public+'"')) {
        throw 'The publishing key does not match the client.'
    }
    & .\build.ps1 -Test
    $version = [version](Get-Item -LiteralPath bin\Bwaa.exe).VersionInfo.FileVersion
    # Decimal carry in the four-part app version. The old 1.0.0.12 installer
    # was already 1.0.12, so 1.0.1.3 must upgrade it to 1.0.13.
    if ($version.Minor -gt 9 -or $version.Build -notin (0..9) -or $version.Revision -notin (0..9)) {
        throw 'Expected major.minor.build.revision with single decimal digits after the major.'
    }
    $semver = "$($version.Major).$($version.Minor).$(10 * $version.Build + $version.Revision)"
    if ([version]$semver -le [version]'1.0.12') { throw 'Package must supersede the legacy releases.' }
    $tools = & .\scripts\Resolve-Vpk.ps1
    $env:DOTNET_CLI_HOME = Join-Path $PWD 'bin\tools\home'
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $env:VPK_TELEMETRY_OPTOUT = '1'
    $build = Join-Path $PWD ('bin\setup\v'+$version+'-'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
    $stage = (New-Item -ItemType Directory -Path (Join-Path $build 'app')).FullName
    $out = (New-Item -ItemType Directory -Path (Join-Path $build 'release')).FullName
    Copy-Item -LiteralPath bin\Bwaa.exe,bin\Velopack.dll,bin\Newtonsoft.Json.dll,ThirdPartyNotices.txt -Destination $stage
    $options = @('pack','--packId','BwaaDesktop','--packTitle','疯狂的兔子',
        '--packAuthors','whitelisaxnsag9325-alt','--packVersion',$semver,'--packDir',$stage,
        '--mainExe','Bwaa.exe','--icon','bwaa.ico','--runtime','win-x64','--framework','net48',
        '--noPortable','--delta','None','--outputDir',$out)
    & $tools.Dotnet $tools.VpkDll @options
    if ($LASTEXITCODE) { throw 'Velopack packaging failed' }

    $manifest = Join-Path $out 'releases.win.json'
    $feed = Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json -AsHashtable
    $a = $feed.Assets[0]
    $name = "BwaaDesktop-$semver-full.nupkg"
    $package = Join-Path $out $name
    if ($feed.Assets.Count -ne 1 -or $a.Type -cne 'Full' -or $a.PackageId -cne 'BwaaDesktop' -or
        $a.FileName -cne $name -or $a.Version -cne $semver -or $a.Size -ne (Get-Item -LiteralPath $package).Length -or
        $a.SHA256 -cne (Get-FileHash -LiteralPath $package).Hash) { throw 'Unexpected release metadata.' }
    $data = @('Bwaa.Update.1',$a.PackageId,$semver,$name,$a.Size,$a.SHA256) -join [char]10
    $signer = [Security.Cryptography.ECDsaCng]::new($key)
    $signature = $signer.SignData([Text.Encoding]::UTF8.GetBytes($data),[Security.Cryptography.HashAlgorithmName]::SHA256)
    $feed.BwaaSignature = [Convert]::ToBase64String($signature)
    $feed | ConvertTo-Json -Depth 8 -Compress | Set-Content -LiteralPath $manifest -Encoding utf8NoBOM

    $compiler = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $refs = & .\scripts\Resolve-UpdateSdk.ps1
    & $compiler /nologo /codepage:65001 /platform:x64 /out:bin\UpdateProbe.exe @refs src\SignedGithubFeed.cs tests\UpdateProbe.cs
    if ($LASTEXITCODE) { throw 'Update probe build failed.' }
    & .\bin\UpdateProbe.exe $out
    if ($LASTEXITCODE) { throw 'Update signature or packaging tests failed.' }
    Write-Host "Release folder $out"
    Get-FileHash -LiteralPath (Join-Path $out 'BwaaDesktop-win-Setup.exe'),$manifest,$package | Format-List Path,Hash
} finally {
    if ($signer) { $signer.Dispose() }
    if ($key) { $key.Dispose() }
    Pop-Location
}
