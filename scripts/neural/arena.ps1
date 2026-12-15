#Requires -Version 7.2
[CmdletBinding()]
param([string]$Model,[switch]$WithDesktop)
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/../..").Path
if(!$Model){$Model=Join-Path $root 'neural/models/arena.wsnn'}
$Model=(Get-Item -LiteralPath $Model).FullName
$dir=Join-Path $root 'scratch/neural-arena'
$pkg=Join-Path $dir 'engines/neural-arena'
& "$PSScriptRoot/build.ps1" -Deep -Package $pkg
$target=Join-Path $pkg 'models/arena.wsnn'
if([IO.Path]::GetFullPath($target) -ne $Model){Copy-Item -LiteralPath $Model -Destination $target}
& "$root/scripts/tests/test-neural-host.ps1" -Package $pkg -Deep -WithDesktop:$WithDesktop
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $compiler /nologo /target:winexe /define:ARENA /platform:x64 /optimize+ /codepage:65001 /r:System.Windows.Forms.dll "/out:$dir\NeuralPractice.exe" "/win32icon:$root\gui\solver.ico" "$root\neural\Practice.cs"
if($LASTEXITCODE){throw 'Practice launcher build failed'}
"Practice window $dir\NeuralPractice.exe"
"External engine $pkg"
