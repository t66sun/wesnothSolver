using System;

// Keep the .NET Framework plugin host and its assembly directory isolated
// from PowerShell. The benchmark feeds it the same frames as WesDuel.
internal static class CampaignPeer
{
    static int Main(string[] args) {
        try {
            using (var session = new SolverSession(args[0],args[1],false)) {
                Console.WriteLine("READY " + session.EngineId);
                string frame;
                while ((frame = Console.ReadLine()) != null) {
                    string reply = session.Reply(frame);
                    if (session.Failure != null || session.EngineId != args[0])
                        throw new InvalidOperationException(session.Failure ?? "Unexpected fallback");
                    Console.WriteLine(reply);
                }
            }
            return 0;
        } catch (Exception ex) {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }
}
