using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;

// Offline instrumentation compiled into its own test host. Keep the production
// session, its deadlines and the v1 observation serializer unchanged.
internal sealed class RecordClassic : IDecisionEngine
{
    const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    readonly ClassicEngine classic = new ClassicEngine("classic");
    readonly ExternalEngine wire = new ExternalEngine(new EngineInfo(), "");
    readonly MethodInfo observe = typeof(ExternalEngine).GetMethod("Observe", PrivateInstance);
    readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 4194304 };
    readonly TextWriter output;
    int count;

    RecordClassic(TextWriter output) { this.output = output; }
    public string Id { get { return classic.Id; } }
    public void Dispose() { classic.Dispose(); wire.Dispose(); }

    static object Label(Order action) {
        if (action == null) return new { type = "end" };
        if (action.Hire != null)
            return new { type = action.Hire.Recall < 0 ? "recruit" : "recall",
                         hire = action.Hire.Index, to = action.To.Key };
        if (action.Target == null)
            return new { type = "move", from = action.Actor.At.Key, to = action.To.Key };
        return new { type = "attack", from = action.Actor.At.Key, to = action.To.Key,
                     target = action.Target.At.Key, weapon = action.Weapon };
    }

    public Order Choose(Decision step) {
        var order = classic.Choose(step);
        if (step.Rules.Pending || step.Stop != null) return order;
        var board = (Dictionary<string,object>)observe.Invoke(wire, new object[] { step.Board });
        board["protocol"] = 1;
        board["choice"] = Label(order);
        output.WriteLine(json.Serialize(board));
        count++;
        return order;
    }

    internal static RecordClassic Install(SolverSession session, TextWriter output) {
        if (session.EngineId != "classic") throw new InvalidOperationException("Expected Classic");
        var recorder = new RecordClassic(output);
        typeof(SolverSession).GetField("engine", PrivateInstance).SetValue(session, recorder);
        return recorder;
    }

    static int Main(string[] args) {
        try {
            var app = new Program();
            app.Parse(args.Skip(1).ToArray());
            // Only the recorder knows about private host fields. Fail the run
            // if the CLI no longer installs the expected Classic session.
            var session = (SolverSession)typeof(Program).GetField("engine", PrivateInstance).GetValue(app);
            using (var file = new StreamWriter(new FileStream(args[0], FileMode.CreateNew), new UTF8Encoding(false))) {
                var recorder = Install(session,file);
                Console.CancelKeyPress += (s,e) => { e.Cancel = true; app.Cancel(); };
                int result = app.Run();
                if (result != 0 || recorder.count == 0) return 2;
                Console.WriteLine("Recorded {0} decisions", recorder.count);
            }
            return 0;
        } catch (Exception e) { Console.Error.WriteLine(e); return 2; }
    }
}
