using Totals = HBRGOSakiMod.Combat.PlayDamage<string>;

namespace HBRGOSakiMod.Tests;

internal static class PlayDamageChecks
{
    public static void Run() => Exercise().GetAwaiter().GetResult();

    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException("Card damage: " + message);
    }

    private static async Task Exercise()
    {
        var wait = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var play = Totals.Begin("A")!;
        async Task Nested()
        {
            play.Add(15.4m);
            await wait.Task;
            Check(Totals.Current == play && Totals.Begin("B") == null, "automatic play keeps the original source");
            Totals.Current!.Add(990);
        }
        var result = play.Leave(Nested());
        Check(Totals.Current == null, "no leaked context");
        var other = Totals.Begin("B")!;
        other.Add(7);
        other.Add(-10);
        wait.SetResult();
        await result;
        Check(Totals.Current == other && other.Total == 7, "concurrent play");
        Check(play.Add(10) == 1005.4m && Totals.Display(play.Total) == "1,005.4", "ignore hits after completion");
        Check(Totals.Parse(Totals.Save(play.Total)) == play.Total && Totals.Parse("") == 0, "saved decimal");
        other.Add(decimal.MaxValue);
        Check(other.Total == decimal.MaxValue, "upper limit");
        await other.Leave(Task.CompletedTask);
        var cancelled = Totals.Begin("C")!;
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var task = cancelled.Leave(gate.Task);
        gate.SetCanceled();
        try { await task; }
        catch (TaskCanceledException) { }
        Check(task.IsCanceled && Totals.Current == null && cancelled.Add(1) == 0, "cancelled play");
    }
}
