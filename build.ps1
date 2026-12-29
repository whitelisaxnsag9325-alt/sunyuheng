param([switch]$Preview, [switch]$Test, [switch]$Measure, [switch]$Turntable)
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $compiler = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $options = @('/nologo','/optimize+','/unsafe','/platform:x64','/codepage:65001',
                 '/r:System.Numerics.dll','/r:System.Numerics.Vectors.dll',
                 '/r:System.Drawing.dll','/r:System.Windows.Forms.dll',
                 '/resource:src\bwaa.vert,bwaa.vert','/resource:src\bwaa.frag,bwaa.frag')
    $audio = @{
        keys  = 'standard.wav', 'mahjong.wav', 'magnetic.wav', 'blue.wav', 'CREDITS.txt'
        mouse = 'regular.wav', 'silent.wav', 'gaming.wav', 'crisp.wav', 'CREDITS.txt'
    }
    foreach ($group in 'keys', 'mouse') {
        foreach ($file in $audio[$group]) {
            $options += "/resource:assets\$group\$file,$group.$file"
        }
    }
    $options += & (Join-Path $PSScriptRoot 'scripts\Resolve-UpdateSdk.ps1')
    if ($Test) {
        & $compiler @options /target:exe /main:Bwaa.InputTests /out:bin\InputTests.exe src\*.cs tests\InputTests.cs
        if ($LASTEXITCODE) { throw 'Test build failed.' }
        & .\bin\InputTests.exe
        if ($LASTEXITCODE) { throw 'Input tests failed.' }
        & $compiler @options /target:exe /main:Bwaa.AudioTests /out:bin\AudioTests.exe src\InputAudio.cs tests\AudioTests.cs
        if ($LASTEXITCODE) { throw 'Audio test build failed.' }
        & .\bin\AudioTests.exe
        if ($LASTEXITCODE) { throw 'Audio tests failed.' }
    }
    if ($Measure) {
        foreach ($probe in @('Trajectory','ReachProbe','ArmProbe','ActingProbe','Range')) {
            $file = "bin\$probe.exe"
            & $compiler @options /target:exe "/main:Bwaa.$probe" "/out:$file" src\*.cs "tests\$probe.cs"
            if ($LASTEXITCODE) { throw "Could not compile $probe" }
            & ".\$file"
            if ($LASTEXITCODE) { throw "$probe failed" }
        }
    }
    if ($Turntable) {
        & $compiler @options /target:exe /main:Bwaa.Turntable /out:bin\Turntable.exe src\*.cs tests\Turntable.cs
        if ($LASTEXITCODE) { throw 'Could not compile Turntable.' }
        & .\bin\Turntable.exe
        if ($LASTEXITCODE) { throw 'Turntable checks failed.' }
    }
    if ($Preview) {
        & $compiler @options /target:exe /main:Bwaa.Preview /out:bin\Preview.exe src\*.cs tests\Preview.cs
    } else {
        & $compiler @options /target:winexe /win32icon:bwaa.ico /out:bin\Bwaa.exe src\*.cs
    }
    if ($LASTEXITCODE) { throw 'Build failed.' }
} finally { Pop-Location }
