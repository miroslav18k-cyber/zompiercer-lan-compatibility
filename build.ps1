param([string]$Game = (Join-Path ${env:ProgramFiles(x86)} 'Steam\steamapps\common\Zompiercer'))
$ErrorActionPreference = 'Stop'
$managed = Join-Path $Game 'Zompiercer_Data\Managed'
$core = Join-Path $Game 'BepInEx\core'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$dist = Join-Path $PSScriptRoot 'dist'
[void][IO.Directory]::CreateDirectory($dist)
$refs = @('mscorlib','System','System.Core','netstandard','Assembly-CSharp','UnityEngine','UnityEngine.CoreModule') |
    ForEach-Object { "/reference:$managed\$_.dll" }
$refs += 'BepInEx','0Harmony' | ForEach-Object { "/reference:$core\$_.dll" }
& $csc /noconfig /nostdlib+ /nologo /target:library /optimize+ "/out:$dist\LanCompatibility.dll" $refs (Join-Path $PSScriptRoot 'LanCompatibility.cs')
if ($LASTEXITCODE) { throw 'Compatibility compilation failed' }
Write-Host "$dist\LanCompatibility.dll"
