#requires -Version 7.0
# Return csc arguments only. Keep the pinned packages for offline rebuilds.
param([string]$Bin = (Join-Path $PSScriptRoot '..\bin'))
$ErrorActionPreference = 'Stop'
$Bin = (New-Item -ItemType Directory -Force -Path $Bin).FullName
$cache = (New-Item -ItemType Directory -Force -Path (Join-Path $Bin 'packages')).FullName
function Install-UpdateAssembly([string]$Url, [string]$Sha256, [string]$Entry) {
    $package = Join-Path $cache ([IO.Path]::GetFileName($Url))
    $dll = Join-Path $Bin ([IO.Path]::GetFileName($Entry))
    $temp = Join-Path $cache ([IO.Path]::GetRandomFileName())
    try {
        if (!(Test-Path -LiteralPath $package -PathType Leaf) -or
            (Get-FileHash -LiteralPath $package -Algorithm SHA256).Hash -ne $Sha256) {
            Invoke-WebRequest -Uri $Url -OutFile $temp -MaximumRetryCount 2 -RetryIntervalSec 2
            if ((Get-FileHash -LiteralPath $temp -Algorithm SHA256).Hash -ne $Sha256) {
                throw "Unexpected SHA-256 for $Url"
            }
            [IO.File]::Move($temp, $package, $true)
        }
        $archive = [IO.Compression.ZipFile]::OpenRead($package)
        try {
            $item = $archive.GetEntry($Entry)
            if (!$item) { throw "Missing $Entry in $package" }
            [IO.Compression.ZipFileExtensions]::ExtractToFile($item, $temp)
        } finally { $archive.Dispose() }
        # Avoid replacing a matching assembly while another probe is using it.
        if (!(Test-Path -LiteralPath $dll -PathType Leaf) -or
            (Get-FileHash -LiteralPath $dll).Hash -ne (Get-FileHash -LiteralPath $temp).Hash) {
            [IO.File]::Move($temp, $dll, $true)
        }
        "/r:$dll"
    } finally {
        if (Test-Path -LiteralPath $temp -PathType Leaf) { Remove-Item -LiteralPath $temp }
    }
}
Install-UpdateAssembly -Url 'https://github.com/velopack/velopack/releases/download/1.2.161/Velopack.1.2.161.nupkg' -Sha256 '6eea6cb720651fca0e28eae7567a4e228ed977a1b42ab4fdda748b47756d7cbc' -Entry 'lib/net472/Velopack.dll'
Install-UpdateAssembly -Url 'https://api.nuget.org/v3-flatcontainer/newtonsoft.json/13.0.4/newtonsoft.json.13.0.4.nupkg' -Sha256 'F09081D457405BAF35A973FA0C50D6BF272ED683F2568C5A620A49DA952F6529' -Entry 'lib/net45/Newtonsoft.Json.dll'
'/r:System.Net.Http.dll', '/r:System.IO.Compression.dll', '/r:System.IO.Compression.FileSystem.dll'
