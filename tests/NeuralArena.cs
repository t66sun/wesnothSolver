using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

// A test-only host for two independent, strict v1 sessions on the same board.
// Both use the shipped assembly. Only the private answer channel is multiplexed.
internal sealed class NeuralArena
{
    readonly SolverSession[] seats = new SolverSession[3];
    readonly int[] steps = new int[3], pending = new int[3], requests = new int[3], maxMs = new int[3];
    readonly bool[] opened = new bool[3];
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly long[] start = new long[3], peak = new long[3];
    readonly int[] answers = new int[3];
    string reply;
    string[] leaders, rosters;
    int winner, endTurn;
    bool draw, invalid, mirrorVerified;

    static void Check(bool ok, string why) {
        if (!ok) throw new InvalidDataException(why);
    }
    static string[] Pair(string value) {
        string[] values=value.Split('|');
        Check(values.Length<=2 && values.All(v=>v.Length>0 && !v.Contains("\"")), "Invalid faction pair");
        return values.Length==1 ? new[]{value,value} : values;
    }
    static string Decode(string hex) {
        var bytes = new byte[hex.Length/2];
        for (int i = 0; i < bytes.Length; ++i) bytes[i] = Convert.ToByte(hex.Substring(i*2,2),16);
        return Encoding.UTF8.GetString(bytes);
    }

    void Opening(int side, string message) {
        var rows = message.Split(';').Select(row => row.Split(',')).ToArray();
        var header = rows[0];
        Check(header[0] == "B" && int.Parse(header[3]) == side && header[4] == "1" &&
              int.Parse(header[9]) == 4, "Expected a first-turn fog-only board");
        var unit = rows.Single(r => r[0] == "U" && r[2] == "1" && (int.Parse(r[3]) & 1) != 0);
        var actual = Decode(unit[14]);
        var types = string.Join(",",rows.Where(r => r[0] == "H").Select(r => Decode(r[1])).OrderBy(x => x,StringComparer.Ordinal));
        Console.WriteLine("OPEN side={0} leader={1} gold={2} roster={3} fog=true",side,actual,header[5],types);
        Check(actual == leaders[side-1] && types == rosters[side-1], "Unexpected leader or roster");
        Check(!rows.Any(r => r[0] == "U" && r[2] == "-1"), "Opponent unexpectedly visible at spawn");
        opened[side] = true;
    }

    void Log(string line) {
        if (line == null) return;
        if (line.Contains("ai/testing: WINNER: ")) winner = int.Parse(line.Substring(line.LastIndexOf(' ')+1));
        if (line.Contains("ai/testing: GAME_END_TURN: ")) endTurn = int.Parse(line.Substring(line.LastIndexOf(' ')+1));
        if (line.Contains("ai/testing: DRAW:")) draw = true;
        if (line.Contains(" error ") || line.Contains("stack traceback") || line.Contains("unknown option")) {
            invalid = true;
            Console.Error.WriteLine(line);
        }
    }

    void Receive(string line) {
        if (line.StartsWith("MIRROR ")) {
            Console.WriteLine(line);
            Check(line == "MIRROR " + leaders[0] + " / " + leaders[1] + " fog=true,true shroud=false,false",
                  "Unexpected stock arena opening");
            mirrorVerified = true;
            return;
        }
        if (!line.StartsWith("WD1 ") && !line.StartsWith("WD2 ")) {
            if (line.StartsWith("WD# ")) Console.WriteLine(line);
            else Log(line);
            return;
        }
        int side = line[2] - '0';
        if (!line.StartsWith("WD" + side + " WD? ")) Console.WriteLine(line);
        line = line.Substring(4);
        if (line.StartsWith("WD> ")) {
            Check(pending[side] == 0, "Missing step");
            pending[side] = int.Parse(line.Substring(4));
            start[side] = clock.ElapsedMilliseconds;
        } else if (line.StartsWith("WD? ")) {
            int split = line.IndexOf(' ',4);
            string id = line.Substring(4,split-4), message = line.Substring(split+1);
            if (!opened[side]) Opening(side,message);
            if (!id.Contains(".")) ++requests[side];
            string order = seats[side].Reply(message);
            Check(seats[side].Failure == null && !order.StartsWith("S,"), seats[side].Failure ?? order);
            for (int retry = 0; ; ++retry) {
                try { File.WriteAllText(reply,side + "/" + id + " " + order + "\n"); break; }
                catch (IOException) { if (retry == 15) throw; Thread.Sleep(1); }
            }
            if (!order.StartsWith("Q ")) {
                long ms = clock.ElapsedMilliseconds - start[side];
                peak[side] = Math.Max(peak[side],ms);
                ++answers[side];
                Check(ms <= pending[side], "Late final answer");
            }
        } else if (line.StartsWith("WD! ")) {
            var f = line.Split(' ');
            int ms = int.Parse(f[2]), budget = int.Parse(f[3]);
            maxMs[side] = Math.Max(maxMs[side],ms);
            Check(int.Parse(f[1]) == ++steps[side] && pending[side] == budget && ms <= budget &&
                  f[4] == "cli" && !line.EndsWith(" skipped"), "Invalid action " + line);
            pending[side] = 0;
        }
    }

    void Run(string[] args) {
        string game = args[0], root = args[1];
        var factions = Pair(args[2]);
        leaders = Pair(args[3]);
        rosters = Pair(args[4]).Select(s=>string.Join(",",s.Split(',').OrderBy(x=>x,StringComparer.Ordinal))).ToArray();
        int side = int.Parse(args[6]);
        seats[side] = new SolverSession(args[7],args[8],false);
        bool stock = args.Length == 11 && args[10] == "@default";
        if (!stock) seats[3-side] = args.Length == 11
            ? new SolverSession(args[7],args[10],false)
            : new SolverSession("classic","",false);
#if COLLECT
        RecordClassic.Install(seats[1],examples);
        RecordClassic.Install(seats[2],examples);
#endif
        reply = Path.Combine(root,@"data\add-ons\WesDuel\answer.txt");
        File.WriteAllText(reply,"0 0\n");
        string command = "--wnoconsole --no-log-to-file --nogui --nodelay --nosound --exit-at-end --multiplayer"
            + " --era neural_mirror --log-info=ai/testing,ai/config --userdata-dir \"" + root
            + "\" --userconfig-dir \"" + root + "\" --usercache-dir \"" + root + "\\cache\""
            + " --scenario multiplayer_Hamlets --rng-seed " + args[5] + " --turns " + args[9]
            + " --controller 1:ai --controller 2:ai --side \"1:" + factions[0] + "\" --side \"2:" + factions[1] + "\""
            + " --parm 1:fog:yes --parm 2:fog:yes";
        for (int i=1; i<=2; ++i)
            if (seats[i] != null) command += " --ai-config " + i + ":~add-ons/WesDuel/ai.cfg";
        var info = new ProcessStartInfo(game,command) {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(game),
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        info.EnvironmentVariables["SDL_VIDEODRIVER"] = info.EnvironmentVariables["SDL_AUDIODRIVER"] = "dummy";
        using (var process = new Process { StartInfo = info }) {
            process.ErrorDataReceived += (s,e) => Log(e.Data);
            process.Start();
            using (var guard = new Timer(_ => {
                try { process.Kill(); } catch (InvalidOperationException) {}
            },null,300000,Timeout.Infinite)) {
                try {
                    process.BeginErrorReadLine();
                    string line;
                    while ((line = process.StandardOutput.ReadLine()) != null) Receive(line);
                    process.WaitForExit();
                    Check(process.ExitCode == 0 && !invalid && endTurn > 0 &&
                          (draw ? winner == 0 : winner == 1 || winner == 2), "Incomplete game");
                } finally { if (!process.HasExited) process.Kill(); }
            }
        }
        for (int i=1; i<=2; ++i) {
            if (stock && i != side) {
                Check(mirrorVerified && requests[i] == 0, "Expected a verified default AI seat");
                Console.WriteLine("CHECK side={0} engine=default",i);
                continue;
            }
            // Killing the last leader can end the game before the Lua callback returns.
            int missing = pending[i] == 0 ? 0 : 1;
            Check(opened[i] && answers[i] == requests[i] && steps[i] + missing == requests[i] &&
                  (missing == 0 || !draw), "Unmatched decisions");
            Console.WriteLine("CHECK side={0} engine={1} replies={2} maxReplyMs={3} terminal={4}",
                i,seats[i].EngineId,answers[i],peak[i],missing);
        }
        Console.WriteLine("RESULT {0} seed={1} side={2} turns={3} orders={4}:{5} maxMs={6}:{7}",
            draw ? "draw" : winner == side ? "win" : "loss",args[5],side,endTurn,
            requests[side],requests[3-side],maxMs[side],maxMs[3-side]);
    }

#if COLLECT
    TextWriter examples;
#endif
    static int Main(string[] args) {
        var match = new NeuralArena();
        try {
#if COLLECT
            string path = Path.Combine(args[1],"choices");
            using (match.examples = new StreamWriter(path + ".partial",false,new UTF8Encoding(false)))
                match.Run(args);
            File.Move(path + ".partial", path + ".jsonl");
#else
            match.Run(args);
#endif
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally { foreach (var s in match.seats) if (s != null) s.Dispose(); }
    }
}
