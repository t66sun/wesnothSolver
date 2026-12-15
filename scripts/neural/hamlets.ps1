#Requires -Version 7.2
[CmdletBinding()]
param([switch]$WithDesktop,[switch]$NetworkOnly)
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/../..").Path
$dir=Join-Path $root 'scratch/neural-hamlets'
$pkg=Join-Path $dir 'engines/neural-hamlets'
& "$PSScriptRoot/build.ps1" -Tactics -Plans:(!$NetworkOnly) -Package $pkg
& "$root/scripts/tests/test-neural-tactics.ps1" -Package $pkg -Plans:(!$NetworkOnly)
Copy-Item -LiteralPath "$root/neural/models/hamlets.wsnn" -Destination "$pkg/models/hamlets.wsnn"
& "$root/scripts/tests/test-neural-host.ps1" -Package $pkg -Tactics -WithDesktop:$WithDesktop
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $compiler /nologo /target:winexe /define:HAMLETS /platform:x64 /optimize+ /codepage:65001 /r:System.Windows.Forms.dll "/out:$dir\NeuralPractice.exe" "/win32icon:$root\gui\solver.ico" "$root\neural\Practice.cs"
if($LASTEXITCODE){throw 'Practice launcher build failed'}
"Practice window $dir\NeuralPractice.exe"
"External engine $pkg"
