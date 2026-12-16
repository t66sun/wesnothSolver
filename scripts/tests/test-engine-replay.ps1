#Requires -Version 7.2
# Capture the previous CLI's side-visible observations, then replay those exact
# requests through both current hosts. This never runs the old Lua policy.
param([string]$Reference='5e197a3c8b2a0b1fc6d3fb86c38fcb1c972de787',
    [string]$Game=$env:WESNOTH_EXE,[int]$Turns=8,[int]$Seed=32,[ValidateRange(1,20)][int]$Rounds=2,
    [string]$Replay,[switch]$TimeSession,[switch]$FreshTakeovers)
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/../..").Path
if(!$Game){$Game='D:\SteamLibrary\steamapps\common\wesnoth\wesnoth.exe'}
function Read-Reference([string]$name) {
    $p=[Diagnostics.ProcessStartInfo]::new('git')
    $p.UseShellExecute=$false
    $p.RedirectStandardOutput=$true
    $p.WorkingDirectory=$root
    foreach($arg in 'cat-file','blob',($Reference+':release/'+$name)){$p.ArgumentList.Add($arg)}
    $proc=[Diagnostics.Process]::Start($p)
    $stream=[IO.MemoryStream]::new()
    try {
        $proc.StandardOutput.BaseStream.CopyTo($stream)
        $proc.WaitForExit()
        if($proc.ExitCode){throw "Reference $Reference must exist locally"}
        [Reflection.Assembly]::Load($stream.ToArray())
    }finally{$proc.Dispose();$stream.Dispose()}
}
# The real search uses wall time to bound UCT and horizon depth. For exact
# order parity compile test-only copies with a tick per 4 deadline reads.
function Read-Controlled([bool]$prior) {
    $temp=Join-Path $root ('scratch/engine-replay/'+[guid]::NewGuid().ToString('N'))
    $null=New-Item -ItemType Directory -Path $temp
    $compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $paths=if($prior){git -C $root ls-tree -r --name-only $Reference src |Where-Object {$_ -like '*.cs'}}
        else{Get-ChildItem "$root/src" -Filter *.cs|ForEach-Object {"src/"+$_.Name}}
    foreach($path in $paths){
        $text=if($prior){(git -C $root show ($Reference+':'+$path)) -join [char]10}else{[IO.File]::ReadAllText("$root/$path")}
        if($path -in 'src/Planner.cs','src/TurnSearch.cs','src/Position.cs'){
            $text=$text -replace '(System\.Diagnostics\.)?Stopwatch','ReplayClock'
        }
        [IO.File]::WriteAllText((Join-Path $temp (Split-Path -Leaf $path)),$text)
    }
    'class ReplayClock { long n; public static ReplayClock StartNew(){return new ReplayClock();} public long ElapsedMilliseconds {get{return n++/4;}} }' |
        Set-Content "$temp/ReplayClock.cs"
    Push-Location $temp
    try{
        & $compiler /nologo /t:library /optimize+ /codepage:65001 /r:System.IO.Compression.dll /out:Controlled.dll *.cs |Out-Host
        if($LASTEXITCODE){throw 'Controlled-clock build failed'}
        [Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$temp/Controlled.dll"))
    }finally{
        Pop-Location
        Get-ChildItem -LiteralPath $temp -File |Remove-Item
        [IO.Directory]::Delete($temp)
    }
}
$fixed=Read-Controlled $true
$referenceCli=Read-Reference 'WesDuel.exe'
if(!$Replay){
    $dir=Join-Path $root ('scratch/engine-replay/'+[guid]::NewGuid().ToString('N'))
    $addon="$dir/data/add-ons/WesDuel"
    $null=New-Item -ItemType Directory -Path $addon -Force
    foreach($file in $referenceCli.GetManifestResourceNames()|Where-Object {$_ -match '\.(lua|cfg)$'}){
        $s=$referenceCli.GetManifestResourceStream($file)
        $f=[IO.File]::Create("$addon/$file")
        try{$s.CopyTo($f)}finally{$s.Dispose();$f.Dispose()}
    }
    $Replay=if($FreshTakeovers){"$dir/takeovers.txt"}else{"$dir/requests.txt"}
    $session=[Activator]::CreateInstance($fixed.GetType('SolverSession',$true))
    $opt=@('--wnoconsole','--no-log-to-file','--nogui','--nodelay','--nosound','--exit-at-end',
        '--multiplayer','--era','era_default','--scenario','multiplayer_Hamlets',
        '--userdata-dir',$dir,'--userconfig-dir',$dir,'--usercache-dir',"$dir/cache",
        '--turns',$Turns,'--controller','1:ai','--controller','2:ai','--side','1:Undead','--side','2:Loyalists',
        '--parm','1:fog:yes','--parm','2:fog:yes','--rng-seed',$Seed,'--ai-config','1:~add-ons/WesDuel/ai.cfg')
    $log=& $Game @opt 2>&1 | ForEach-Object {
        $line="$_"
        if($line -match '^WD\? (\d+(?:\.\d+)?) (.*)$'){
            $id=$matches[1];$request=$matches[2]
            if($FreshTakeovers -and $request.StartsWith("B,")) {
                $session=[Activator]::CreateInstance($fixed.GetType('SolverSession',$true))
            }
            $answer=$session.Reply($request)
            [IO.File]::WriteAllText("$addon/answer.txt","$id $answer"+[char]10)
            [IO.File]::AppendAllText($Replay,$request+[char]10)
        }else{$line}
    }
    if($LASTEXITCODE -or ($log -match 'error (scripting|lua|ai)|^WD! .* skipped')){throw "Capture failed $dir"}
}
if($FreshTakeovers -ne ((Split-Path -Leaf $Replay) -eq 'takeovers.txt')){throw 'Match -FreshTakeovers to the recording'}
"Replay $Replay"
$requests=[IO.File]::ReadAllLines((Resolve-Path $Replay))
function Measure-Run($assembly,$expected=$null){
    $n=0
    $session=[Activator]::CreateInstance($assembly.GetType('SolverSession',$true))
    $outputs=[Collections.Generic.List[string]]::new()
    $inputs=[Collections.Generic.List[string]]::new()
    $frames=[Collections.Generic.List[string]]::new()
    $times=[Collections.Generic.List[double]]::new()
    $clock=[Diagnostics.Stopwatch]::new()
    foreach($inputLine in $requests){
        $clock.Start()
        if($FreshTakeovers -and $inputLine.StartsWith("B,")){
            $session=[Activator]::CreateInstance($assembly.GetType('SolverSession',$true))
        }
        $result=$session.Reply($inputLine)
        $clock.Stop()
        if($expected -and ($result.StartsWith('Q ') -or $expected.Outputs[$n].StartsWith('Q ')) -and
            $expected.Outputs[$n] -cne $result){throw "Query diverged at $($n+1), refusing to apply an unrelated response"}
        $n++
        $outputs.Add($result)
        $inputs.Add(($session.Payload -replace '@\d+,','@,'))
        if(!$result.StartsWith('Q ')){
            if($null -ne $session.Payload){$frames.Add($session.Payload)}
            $times.Add($clock.Elapsed.TotalMilliseconds)
            $clock.Reset()
        }
    }
    if(!$times.Count -or $outputs[-1].StartsWith('Q ')){throw 'Incomplete capture'}
    @{Outputs=$outputs;Times=$times;Inputs=$inputs;Frames=$frames}
}
function Compare-Run($a,$b){
    $different=0
    for($j=0;$j -lt $a.Outputs.Count;$j++){
        if($a.Inputs[$j] -cne $b.Inputs[$j]){throw "Planner input differs at request $($j+1)"}
        if($a.Outputs[$j] -cne $b.Outputs[$j]){
            if($a.Outputs[$j].StartsWith('Q ') -or $b.Outputs[$j].StartsWith('Q ')){throw "Rule query differs at $($j+1)"}
            $different++
        }
    }
    $different
}
$a=Measure-Run $fixed
$b=Measure-Run (Read-Controlled $false) $a
if((Compare-Run $a $b) -ne 0){throw "Controlled-clock orders changed"}
"PASS controlled search $($a.Times.Count) orders and $($requests.Length) requests"
# A clock-dependent move can change later village reservations. Give both
# binaries identical immutable search frames. -TimeSession additionally
# exercises the full pipeline and aborts if a recorded rule answer is stale.
function Measure-Binary($assembly){
    if($TimeSession -or $FreshTakeovers){return Measure-Run $assembly $a}
    $choose=$assembly.GetType('Planner',$true).GetMethod('Choose').CreateDelegate([Func[string,int]])
    $clock=[Diagnostics.Stopwatch]::new()
    $times=[Collections.Generic.List[double]]::new()
    $outputs=[Collections.Generic.List[string]]::new()
    foreach($frame in $a.Frames){
        $clock.Restart()
        $pick=$choose.Invoke($frame)
        $clock.Stop()
        $times.Add($clock.Elapsed.TotalMilliseconds)
        $outputs.Add([string]$pick)
    }
    @{Outputs=$outputs;Times=$times;Inputs=$a.Frames}
}
$benchmark=if($FreshTakeovers){'fresh takeover per board'}elseif($TimeSession){'full session'}else{'fixed search inputs'}
foreach($name in 'WesDuel.exe','WesnothSolver.exe'){
    $before=if($name -eq 'WesDuel.exe'){$referenceCli}else{Read-Reference $name}
    $after=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$root/release/$name"))
    $expected=Measure-Binary $before
    $old=[Collections.Generic.List[double]]::new()
    $new=[Collections.Generic.List[double]]::new()
    $null=Measure-Binary $after
    $self=$changed=0
    for($i=0;$i -lt $Rounds;$i++){
        $prior=Measure-Binary $before
        $run=Measure-Binary $after
        $self+=Compare-Run $expected $prior
        $changed+=Compare-Run $expected $run
        $old.AddRange($prior.Times)
        $new.AddRange($run.Times)
    }
    "$name real clock $($new.Count) picks ($benchmark). Different orders reference=$self current=$changed"
    foreach($row in @(@('reference',$old),@('current',$new))){
        $ms=@($row[1]|Sort-Object)
        '{0} mean={1:F3}ms p95={2:F3}ms max={3:F3}ms' -f $row[0],($ms|Measure-Object -Average).Average,$ms[[Math]::Ceiling(.95*$ms.Count)-1],$ms[-1]
    }
}
