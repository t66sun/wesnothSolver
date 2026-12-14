#Requires -Version 7.2
param([switch]$Gui, [switch]$IfNeeded)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/..").Path
Push-Location -LiteralPath $root
try {
    $teacher = 'delivery/search_teacher_20261107/selected_teacher.zip'
    if ((Get-FileHash -LiteralPath $teacher).Hash -ne '6b461de4e99303321b0119a7b88babd575c2d786500b28da4cb45d3c2bdabdb3') {
        throw 'Wrong reference AI package'
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $resources = Get-ChildItem -Path src/*.cfg,src/*.lua
    $options = $resources | ForEach-Object { "/resource:$($_.FullName),$($_.Name)" }
    $desktop = '/target:winexe','/main:Desktop','/win32icon:gui\solver.ico',
        '/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Management.dll',
        '/resource:gui\attach.lua,attach.lua','/resource:gui\fortune.lua,fortune.lua',
        '/resource:gui\player.lua,player.lua','/resource:gui\initialize.lua,initialize.lua','gui\*.cs'

    # Include paths as well as contents so renaming an embedded Lua module invalidates the pair.
    $inputs = Get-Item -Path src/*.cs,src/*.cfg,src/*.lua,gui/*.cs,gui/*.lua,gui/solver.ico,$teacher,$PSCommandPath
    $lines = foreach ($item in $inputs | Sort-Object FullName) {
        $relative = [IO.Path]::GetRelativePath($root,$item.FullName).Replace('\','/')
        $hash = if ($item.Extension -in '.zip','.ico') {
            (Get-FileHash -LiteralPath $item.FullName).Hash
        } else {
            $text = [IO.File]::ReadAllText($item.FullName).Replace([string][char]13,'')
            [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($text)))
        }
        "$hash  $relative"
    }
    function Get-SourceHash([string[]]$records) {
        [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes(($records -join [char]10))))
    }
    $source = Get-SourceHash $lines
    $cliSource = Get-SourceHash ($lines -notmatch '  gui/')
    $null = New-Item -ItemType Directory -Path release -Force
    $manifest = 'release/build.json'
    $last = if (Test-Path $manifest) { Get-Content $manifest -Raw | ConvertFrom-Json }
    $next = [ordered]@{source=$source; cliSource=$cliSource}
    foreach ($name in 'WesDuel.exe','WesnothSolver.exe') {
        $file = "release/$name"
        $key = if ($name -eq 'WesDuel.exe') { 'cliSource' } else { 'source' }
        $current = $last.$key -eq $next[$key] -and (Test-Path $file) -and (Get-FileHash $file).Hash -eq $last.$name
        if (!$current -or (!$IfNeeded -and (!$Gui -or $name -eq 'WesnothSolver.exe'))) {
            $extra = if ($name -eq 'WesnothSolver.exe') { $desktop }
            & $compiler /nologo /optimize+ /platform:x64 /codepage:65001 "/out:$file" /r:System.IO.Compression.dll "/resource:$teacher,teacher.zip" @options @extra src\*.cs
            if ($LASTEXITCODE) { throw "Build failed for $name" }
        }
        $next[$name] = (Get-FileHash $file).Hash
        Get-Item $file | Select-Object Name, Length
    }
    $next | ConvertTo-Json | Set-Content $manifest -Encoding utf8NoBOM
} finally { Pop-Location }
