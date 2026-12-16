using HBRGOSakiMod.Presentation;

namespace HBRGOSakiMod.Tests;

internal static class StatusChecks
{
    internal static void Run()
    {
        var amount = new StatusMark("DESTRUCTION_RATE", 138.75m);
        if (amount.Number != "138.75" || amount.Badge != "138" ||
            new StatusMark("DP", 15000).Badge != "15k" || new StatusMark("DP", decimal.MaxValue).Badge != "1M+")
            throw new InvalidOperationException("Status values");
        if (StatusMark.Columns(60) != 4 || StatusMark.Columns(400) != 10 ||
            StatusMark.Cell(-1, 0, 5, 7) != -1 || StatusMark.Cell(32, 32, 5, 7) != 6 ||
            StatusMark.Cell(63, 63, 5, 7) != 6 || StatusMark.Cell(64, 32, 5, 7) != -1 ||
            StatusMark.Cell(160, 0, 5, 7) != -1)
            throw new InvalidOperationException("Status hit testing");
    }
}
