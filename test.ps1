param([string]$Game = (Join-Path ${env:ProgramFiles(x86)} 'Steam\steamapps\common\Zompiercer'))
$ErrorActionPreference = 'Stop'
if (Get-Process Zompiercer -ErrorAction Ignore) { throw 'Game is open' }
$managed = Join-Path $Game 'Zompiercer_Data\Managed'
$core = Join-Path $Game 'BepInEx\core'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$dist = Join-Path $PSScriptRoot 'dist'
$refs = @('mscorlib','System','System.Core','netstandard','Assembly-CSharp','UnityEngine','UnityEngine.CoreModule') |
    ForEach-Object { "/reference:$managed\$_.dll" }
$refs += 'BepInEx','0Harmony' | ForEach-Object { "/reference:$core\$_.dll" }
& $csc /noconfig /nostdlib+ /nologo /target:library /optimize+ "/out:$dist\LanSmoke.dll" $refs (Join-Path $PSScriptRoot 'LanSmoke.cs')
if ($LASTEXITCODE) { throw 'Smoke compilation failed' }
$test = Join-Path $Game 'BepInEx\plugins\LanSmoke.dll'
if (Test-Path -LiteralPath $test) { throw 'Test already installed' }
$log = Join-Path $Game 'BepInEx\LogOutput.log'
$previous = (Get-Item -LiteralPath $log).LastWriteTimeUtc
$steam = (Get-Process steam -ErrorAction Stop | Select-Object -First 1).Path
try {
    Copy-Item -LiteralPath "$dist\LanSmoke.dll" -Destination $test
    Start-Process -FilePath $steam -ArgumentList '-applaunch 1262460 -screen-fullscreen 0 -screen-width 960 -screen-height 540'
    $until = [DateTime]::UtcNow.AddSeconds(45)
    do {
        Start-Sleep -Milliseconds 500
        $process = Get-Process Zompiercer -ErrorAction Ignore
    } until ($process -or [DateTime]::UtcNow -gt $until)
    if (!$process) { throw 'Steam did not launch the game' }
    if (!$process.WaitForExit(200000)) { throw 'Game still running' }
    Get-Content $log -Encoding UTF8 | Select-String 'LAN |LAN\]|Error |HarmonyX|Exception|compatibility' | Select-Object -First 30
    if ((Get-Item -LiteralPath $log).LastWriteTimeUtc -le $previous -or
        !(Select-String -Path $log -Pattern 'LAN isolation checks passed' -Quiet)) { throw 'LAN test incomplete' }
} finally {
    if (!(Get-Process Zompiercer -ErrorAction Ignore)) { Remove-Item -LiteralPath $test -ErrorAction Ignore }
}
