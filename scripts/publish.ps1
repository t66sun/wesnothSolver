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

解压后运行 **WesnothSolver.exe**。加入原版多人房间请先打开 **免调试多人模式** 并点 **启动游戏**，在新窗口加入允许 AI 的对局，轮到自己时再接管。仅在本机测试。本地对局请先存档，点 **初始化** 检查调试与 Lua，准备好再点 **接管当前方**。详见 QUICKSTART.txt。

Run **WesnothSolver.exe**. For standard multiplayer, enable **Multiplayer**, choose **Launch game**, join an AI-friendly room and take control on your turn. Tested locally only. For local games, save first, choose **Initialize** to check debug and Lua, then click **Take control** when ready. Use **WesDuel.exe --help** for the CLI.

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
