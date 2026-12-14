#Requires -Version 7.2
[CmdletBinding(DefaultParameterSetName='Check')]
param(
    [Parameter(ParameterSetName='Publish')][switch]$Publish,
    [Parameter(ParameterSetName='Package')][string]$ArtifactDirectory
)
$ErrorActionPreference = 'Stop'
$repo = 't66sun/wesnothSolver'
$asset = 'WesnothSolver-win-x64.zip'
$root = (Resolve-Path "$PSScriptRoot/..").Path
Push-Location -LiteralPath $root
try {
    if ($Publish) {
        $sha = git rev-parse --verify HEAD
        if ($LASTEXITCODE -or $sha -notmatch '^[0-9a-f]{40}$') { throw 'No release commit' }
        $changes = git status --porcelain --untracked-files=normal -- src gui delivery scripts tests release docs/QUICKSTART.txt
        if ($LASTEXITCODE -or $changes) { throw 'Commit release inputs before publishing.' }
        $date = [DateTimeOffset]::FromUnixTimeSeconds([long](git show -s --format=%ct HEAD)).ToOffset([TimeSpan]::FromHours(8))
        $tag = 'v' + $date.ToString('yyyy.MM.dd') + '-' + $sha.Substring(0,10)
    }

    & "$PSScriptRoot/build.ps1" -IfNeeded
    & "$PSScriptRoot/tests/test.ps1"
    & "$PSScriptRoot/tests/test-engine.ps1"
    & "$PSScriptRoot/tests/test-search.ps1"
    & "$PSScriptRoot/tests/test-search.ps1" -Binary ./release/WesnothSolver.exe
    & "$PSScriptRoot/tests/test-horizon.ps1"
    & ./release/WesDuel.exe --help | Out-Null
    if ($LASTEXITCODE) { throw 'CLI smoke test failed' }

    # Use a private transient folder. Only these three paths may enter the public download.
    $files = Get-Item release/WesnothSolver.exe,release/WesDuel.exe,docs/QUICKSTART.txt
    $stage = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ('wesnoth-release-' + [guid]::NewGuid().ToString('N')))
    $package = Join-Path $stage.FullName $asset
    try {
        Compress-Archive -LiteralPath $files.FullName -DestinationPath $package
        $zip = [IO.Compression.ZipFile]::OpenRead($package)
        try {
            if ($zip.Entries.Count -ne $files.Count) { throw 'Unexpected ZIP contents' }
            foreach ($file in $files) {
                $stream = $zip.GetEntry($file.Name).Open()
                try {
                    if ((Get-FileHash -InputStream $stream).Hash -ne (Get-FileHash $file.FullName).Hash) {
                        throw "ZIP entry mismatch for $($file.Name)"
                    }
                } finally { $stream.Dispose() }
            }
        } finally { $zip.Dispose() }
        $hash = (Get-FileHash -LiteralPath $package).Hash
        Write-Host "Verified $asset  SHA-256 $hash"
        if ($ArtifactDirectory) {
            $null = New-Item -Path $ArtifactDirectory -ItemType Directory -Force
            Copy-Item -LiteralPath $package -Destination (Join-Path $ArtifactDirectory $asset)
        }
        if (!$Publish) { return }

        $existing = gh api "repos/$repo/releases/tags/$tag" --jq '.html_url' 2>$null
        if ($LASTEXITCODE -eq 0) {
            $target = gh api "repos/$repo/git/ref/tags/$tag" --jq '.object.sha'
            if ($LASTEXITCODE -or $target -ne $sha) { throw 'Existing release targets another commit' }
            $digest = gh api "repos/$repo/releases/tags/$tag" --jq '.assets[] | select(.name == "WesnothSolver-win-x64.zip") | .digest'
            if ($LASTEXITCODE -or $digest -notmatch '^sha256:[0-9a-f]{64}$') { throw 'Incomplete release' }
            Write-Host "Release already exists $existing"
            return
        }
        $notes = @"
**Windows x64** · Wesnoth 1.18.8 · .NET Framework 4.8

[下载 ZIP / Download ZIP](https://github.com/$repo/releases/download/$tag/$asset)

原版窗口会在遇敌中断后重新核对所选单位，检查招募格和兵种，并在识别出标准升级框后自动选择第一项。请使用默认主题和字体。内置参考对手现名 JonAi，旧参数 teacher 仍可用。

Stock game rechecks the selected unit after interrupted moves, verifies recruit location and type, and accepts the first option in recognized advancement dialogs. Use the default theme and fonts. The bundled opponent is now called JonAi. The teacher alias still works.

双击 **WesnothSolver.exe**，选择 **免调试多人模式 → 原版窗口**。在已打开的游戏里轮到自己时关闭弹窗，再点 **接管当前方**。无需开启调试或启动第二个游戏。使用临时存档和屏幕识别，仅做过离线验证。请在允许 AI 的房间使用。单人战役仍可关闭多人模式，先存档，再点 **初始化**。

Run **WesnothSolver.exe** and select **Multiplayer → Stock game** to use an open game with temporary saves and screen checks. Click **Take control** on your turn. Stock mode was tested offline only. Use AI-friendly rooms. For local campaigns turn Multiplayer off, save first and choose **Initialize**. See QUICKSTART.txt or run **WesDuel.exe --help**.

[源码 / Source](https://github.com/$repo/tree/$sha)

SHA-256 $hash
"@
        gh release create $tag $package --repo $repo --target $sha --latest --title "Wesnoth Solver $tag" --notes $notes
        if ($LASTEXITCODE) { throw 'GitHub publication failed' }
        $digest = gh api "repos/$repo/releases/tags/$tag" --jq '.assets[] | select(.name == "WesnothSolver-win-x64.zip") | .digest'
        if ($LASTEXITCODE -or $digest -ne "sha256:$hash") { throw 'GitHub asset checksum mismatch' }
        Write-Host "Verified GitHub release $tag"
    } finally {
        if (Test-Path -LiteralPath $package) { Remove-Item -LiteralPath $package }
        [IO.Directory]::Delete($stage.FullName)
    }
} finally { Pop-Location }
