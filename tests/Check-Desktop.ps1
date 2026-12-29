param(
    [string]$Repo = (Join-Path $PSScriptRoot '..'),
    [switch]$CompileOnly,
    [ValidateRange(10,180)][int]$TimeoutSeconds = 30
)
$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path -LiteralPath $Repo).Path
$src = Join-Path $repoRoot 'src'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$bin = New-Item -ItemType Directory -Force -Path (Join-Path $repoRoot 'bin')
$exe = Join-Path $bin.FullName 'InteractionProbe.exe'
$options = @('/nologo', '/target:exe', '/unsafe', '/optimize+', '/codepage:65001', '/platform:x64',
    '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll', '/r:System.Numerics.dll', '/r:System.Numerics.Vectors.dll',
    '/main:Bwaa.InteractionProbe', "/out:$exe", "/resource:$src\bwaa.vert,bwaa.vert", "/resource:$src\bwaa.frag,bwaa.frag")
$options += & (Join-Path $repoRoot 'scripts\Resolve-UpdateSdk.ps1') -Bin $bin.FullName
$sources = (Get-ChildItem -LiteralPath $src -Filter '*.cs' -File).FullName
& $compiler @options @sources (Join-Path $PSScriptRoot 'InteractionProbe.cs')
if ($LASTEXITCODE) { throw 'Probe compilation failed.' }
if ($CompileOnly) { Write-Output "Compiled $exe"; return }
$frames = Join-Path $bin.FullName ('frames-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
Write-Output "Source $repoRoot"
Write-Output "Frames $frames"
& $exe $frames $TimeoutSeconds
if ($LASTEXITCODE) { throw "Probe exited with $LASTEXITCODE" }
