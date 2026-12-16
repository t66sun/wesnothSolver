#Requires -Version 7.2
[CmdletBinding()]
param([string]$Model,[switch]$WithDesktop,[switch]$Value)
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/../..").Path
$variant=if($Value){'value'}else{'arena'}
$define=$variant.ToUpperInvariant()
if(!$Model){$Model=Join-Path $root "neural/models/$variant.wsnn"}
$Model=(Get-Item -LiteralPath $Model).FullName
$dir=Join-Path $root "scratch/neural-$variant"
$pkg=Join-Path $dir "engines/neural-$variant"
& "$PSScriptRoot/build.ps1" -Deep -Value:$Value -Package $pkg
$target=Join-Path $pkg "models/$variant.wsnn"
if([IO.Path]::GetFullPath($target) -ne $Model){Copy-Item -LiteralPath $Model -Destination $target}
& "$root/scripts/tests/test-neural-host.ps1" -Package $pkg -Deep -Value:$Value -WithDesktop:$WithDesktop
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $compiler /nologo /target:winexe "/define:$define" /platform:x64 /optimize+ /codepage:65001 /r:System.Windows.Forms.dll "/out:$dir\NeuralPractice.exe" "/win32icon:$root\gui\solver.ico" "$root\neural\Practice.cs"
if($LASTEXITCODE){throw 'Practice launcher build failed'}
"Practice window $dir\NeuralPractice.exe"
"External engine $pkg"
