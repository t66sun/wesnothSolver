param([switch]$Gui)
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $teacher = 'delivery/search_teacher_20261107/selected_teacher.zip'
    if ((Get-FileHash -LiteralPath $teacher).Hash -ne '6b461de4e99303321b0119a7b88babd575c2d786500b28da4cb45d3c2bdabdb3') {
        throw "Wrong reference AI package"
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $resources = Get-ChildItem -Path src/*.cfg,src/*.lua | ForEach-Object { "/resource:$($_.FullName),$($_.Name)" }
    $output = 'WesDuel.exe'
    $options = @()
    if ($Gui) {
        $output = 'WesnothSolver.exe'
        $options = '/target:winexe','/main:Desktop','/codepage:65001','/win32icon:gui\solver.ico',
            '/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Management.dll',
            '/resource:gui\attach.lua,attach.lua','gui\*.cs'
    }
    & $compiler /nologo /optimize+ /platform:x64 "/out:$output" /r:System.IO.Compression.dll "/resource:$teacher,teacher.zip" @resources @options src\*.cs
    if ($LASTEXITCODE) { throw "Build failed" }
    Get-Item -LiteralPath $output | Select-Object Name,Length
} finally { Pop-Location }
