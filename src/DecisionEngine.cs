using System;

// One engine per session. The same step is resumed after each native rule
// batch. A null order ends the turn only when no rules or handoff are pending.
internal interface IDecisionEngine : IDisposable
{
    string Id { get; }
    Order Choose(Decision step);
}

internal sealed class ClassicEngine : IDecisionEngine
{
    public string Id { get; private set; }
    internal ClassicEngine(string id) {
        if(id!="classic" && id!="rollout" && id!="baseline")
            throw new ArgumentException("Unknown engine: "+id);
        Id=id;
    }
    public Order Choose(Decision step) {
        // Keep the legacy wire flags for archived inputs and CLI --policy.
        if(Id!="classic") {
            step.Board.Rollout=Id=="rollout";
            step.Board.Baseline=Id=="baseline";
        }
        return step.ChooseClassic();
    }
    public void Dispose() { }
}
