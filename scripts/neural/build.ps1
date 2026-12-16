#Requires -Version 7.2
[CmdletBinding()]
param([string]$Package,[switch]$Tactics,[switch]$Plans,[switch]$Deep,[switch]$Rollout,[switch]$Value)
if($Value){$Deep=$true}
if($Rollout -and (!$Deep -or !$Package)){throw '-Rollout requires -Deep and a separate -Package path'}
if($Deep){$Tactics=$Plans=$true}
$entry=if($Deep){'deep\main.cpp'}else{'main.cpp'}
$variant=if($Value){'neural-value'}elseif($Deep){'neural-arena'}elseif($Tactics){'neural-hamlets'}else{'neural-demo'}
if(!$Package){$Package="$PSScriptRoot/../../scratch/$variant/engines/$variant"}
if($Plans -and !$Tactics){throw '-Plans requires -Tactics'}
$defines=@(if($Tactics){'/DWSNN_TACTICS'}; if($Plans){'/DWSNN_PLANS'}; if($Deep){'/DWSNN_DEEP'}; if($Rollout){'/DWSNN_LEARNING'}; if($Value){'/DWSNN_VALUE'})
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/../..").Path
$vswhere=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
if(!(Test-Path -LiteralPath $vswhere)){throw 'Install Visual Studio Build Tools with Desktop development with C++'}
$vs=& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if(!$vs){throw 'MSVC x64 tools are missing'}
$version=(Get-Content -LiteralPath "$vs/VC/Auxiliary/Build/Microsoft.VCToolsVersion.default.txt" -Raw).Trim()
$vc=Join-Path $vs "VC/Tools/MSVC/$version"
$kits=(Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows Kits\Installed Roots').KitsRoot10
$sdk=Get-ChildItem -Directory -LiteralPath "$kits/Include" |
    Where-Object { (Test-Path "$($_.FullName)/cppwinrt/winrt/Windows.Data.Json.h") -and
                   (Test-Path "$kits/Lib/$($_.Name)/um/x64/windowsapp.lib") } |
    Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
if(!$sdk){throw 'Install a Windows 10 or 11 SDK with C++/WinRT'}
$inc=@("$vc/include") + @('ucrt','um','shared','winrt','cppwinrt' | ForEach-Object { "$($sdk.FullName)/$_" })
$includes=$inc | ForEach-Object { "/external:I$_" }
$lib="$kits/Lib/$($sdk.Name)"
$dir=(New-Item -ItemType Directory -Force -Path $Package).FullName
$obj=Join-Path $dir ([guid]::NewGuid().ToString('N')+'.obj')
try {
    & "$vc/bin/Hostx64/x64/cl.exe" /nologo /std:c++17 /permissive- /utf-8 /MT /O2 /EHsc /W4 /WX /external:W0 /DNOMINMAX @defines @includes "/Fo$obj" "/Fe$dir\NeuralDemo.exe" "$root\neural\$entry" /link "/LIBPATH:$vc/lib/x64" "/LIBPATH:$lib/ucrt/x64" "/LIBPATH:$lib/um/x64" windowsapp.lib
    if($LASTEXITCODE){throw 'C++ build failed'}
} finally {
    if(Test-Path -LiteralPath $obj){Remove-Item -LiteralPath $obj}
}
if($Tactics){
    $manifest=Get-Content -LiteralPath "$root/neural/engine.json" -Raw | ConvertFrom-Json
    $manifest.name=if($Value){'Neural Value (C++)'}elseif($Deep){'Neural Arena (C++)'}else{'Neural Hamlets (C++)'}
    $manifest.version=if($Value){'4.0'}elseif($Deep){'3.0'}else{'2.0'}
    $manifest | ConvertTo-Json | Set-Content -LiteralPath "$dir/engine.json" -Encoding utf8NoBOM
}else{
    Copy-Item -LiteralPath "$root/neural/engine.json" -Destination "$dir/engine.json"
}
$null=New-Item -ItemType Directory -Force -Path "$dir/models"
Get-Item -LiteralPath "$dir/NeuralDemo.exe" | Select-Object FullName,Length
