#requires -Version 7.0
# Private build-time runtime and packaging CLI. No global tool installation.
param()
$ErrorActionPreference = 'Stop'
$cache = (New-Item -ItemType Directory -Force -Path (Join-Path $PSScriptRoot '..\bin\tools')).FullName

function Install-PackTool([string]$Url, [string]$Algorithm, [string]$Digest, [string]$Folder, [string]$Filter) {
    $package = Join-Path $cache ([IO.Path]::GetFileName($Url))
    $root = (Join-Path $cache $Folder) + [IO.Path]::DirectorySeparatorChar
    $temp = Join-Path $cache ([IO.Path]::GetRandomFileName())
    try {
        if (![IO.File]::Exists($package) -or (Get-FileHash -LiteralPath $package -Algorithm $Algorithm).Hash -ne $Digest) {
            Invoke-WebRequest -Uri $Url -OutFile $temp -MaximumRetryCount 2 -RetryIntervalSec 2
            if ((Get-FileHash -LiteralPath $temp -Algorithm $Algorithm).Hash -ne $Digest) {
                throw "Unexpected $Algorithm for $Url"
            }
            [IO.File]::Move($temp, $package, $true)
        }
        $archive = [IO.Compression.ZipFile]::OpenRead($package)
        try {
            foreach ($item in $archive.Entries) {
                if (!$item.Name -or $item.FullName -notmatch $Filter -or $item.Name -match '\.md$') { continue }
                $file = [IO.Path]::GetFullPath([IO.Path]::Combine($root, $item.FullName))
                if (!$file.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) {
                    throw "Invalid archive path: $($item.FullName)"
                }
                # Verify cached files against the checked archive before reusing them.
                if ([IO.File]::Exists($file)) {
                    $stream = $item.Open()
                    try { $expected = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
                    finally { $stream.Dispose() }
                    if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -eq $expected) { continue }
                }
                [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($file))
                [IO.Compression.ZipFileExtensions]::ExtractToFile($item, $temp)
                [IO.File]::Move($temp, $file, $true)
            }
        } finally { $archive.Dispose() }
    } finally {
        if ([IO.File]::Exists($temp)) { Remove-Item -LiteralPath $temp }
    }
}

$runtime = @{
    Url = 'https://builds.dotnet.microsoft.com/dotnet/Runtime/10.0.16/dotnet-runtime-10.0.16-win-x64.zip'
    Algorithm = 'SHA512'
    Digest = '49d59abed15d08c1369a9b8b4441dc472ef95a915d38c0c1090d0b2d6b5fa9e430cf4e6a410629afeab54dac4b3b0d102ebcdc07ae3930f5954dcf8fe0c30858'
    Folder = 'dotnet-10.0.16'
    Filter = '^(dotnet\.exe|host/.+|shared/.+|LICENSE\.txt|ThirdPartyNotices\.txt)$'
}
$cli = @{
    Url = 'https://github.com/velopack/velopack/releases/download/1.2.161/vpk.1.2.161.nupkg'
    Algorithm = 'SHA256'
    Digest = '2b56ce117f803fc70c103cb423bd040e395e40370f6ff6e10818e9ff9c26a323'
    Folder = 'vpk-1.2.161'
    Filter = '^(tools/net10\.0/any/.+|vendor/(setup_x64|stub_x64|update_x64|zstd)\.exe)$'
}
Install-PackTool @runtime
Install-PackTool @cli
[pscustomobject]@{
    Dotnet = Join-Path $cache $runtime.Folder 'dotnet.exe'
    VpkDll = Join-Path $cache $cli.Folder 'tools\net10.0\any\vpk.dll'
}
