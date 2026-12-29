param(
    [string]$Repo = (Join-Path $PSScriptRoot '..'),
    [ValidateRange(1,10)][int]$Rounds = 1
)
$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path -LiteralPath $Repo).Path
$src = Join-Path $repoRoot 'src'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$bin = New-Item -ItemType Directory -Force -Path (Join-Path $repoRoot 'bin')
$exe = Join-Path $bin.FullName 'FrameProbe.exe'
$options = @('/nologo', '/target:exe', '/unsafe', '/optimize+', '/codepage:65001', '/platform:x64',
    '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll', '/r:System.Numerics.dll', '/r:System.Numerics.Vectors.dll',
    '/main:Bwaa.FrameProbe', "/out:$exe", "/resource:$src\bwaa.vert,bwaa.vert", "/resource:$src\bwaa.frag,bwaa.frag")
$sources = (Get-ChildItem -LiteralPath $src -Filter '*.cs' -File).FullName
& $compiler @options @sources (Join-Path $PSScriptRoot 'FrameProbe.cs')
if ($LASTEXITCODE) { throw 'Frame probe compilation failed.' }
Write-Output "Source $repoRoot"
& $exe $Rounds
if ($LASTEXITCODE) { throw "Probe exited with $LASTEXITCODE" }
