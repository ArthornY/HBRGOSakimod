using HBRGOSakiMod.Presentation;

namespace HBRGOSakiMod.Tests;

internal static class StatusChecks
{
    internal static void Run()
    {
        var amount = new StatusMark("HBR_ATTACK_UP", 138.75m);
        if (amount.Number != "138.75" || amount.Badge != "138" ||
            new StatusMark("CHARGE", 15000).Badge != "15k" || new StatusMark("CHARGE", decimal.MaxValue).Badge != "1M+")
            throw new InvalidOperationException("Status values");
        if (StatusMark.Enemy(0, 0).Any() ||
            StatusMark.Enemy(2, 0).Single() is not { Key: "BREAK", Value: 2, IsDebuff: true } ||
            !StatusMark.Enemy(2, 3).SequenceEqual([new StatusMark("BREAK", 2), new StatusMark("SPIRIT_TALISMAN", 3)]))
            throw new InvalidOperationException("Enemy powers must not include gauge values");
        if (StatusMark.NativeKey("HBRGO_SAKI_MOD_POWER_CHARGE_POWER") != "CHARGE_POWER" ||
            StatusMark.NativeKey("HBRGOSAKIMOD-CHARGE_POWER") != "CHARGE_POWER" ||
            StatusMark.NativeKey("WEAK_POWER") != "WEAK_POWER")
            throw new InvalidOperationException("Avoid duplicate native powers");
        var enemy = StatusLayout.UnderHealth(200, 48, 2);
        if (enemy.X(1) != 48 || enemy.Y(1) != 0 || enemy.Offset != 0)
            throw new InvalidOperationException("Break follows Weak in the same row");
        var crowded = StatusLayout.UnderHealth(96, 48, 7);
        if (crowded.Columns != 4 || crowded.Offset != -48 || crowded.X(4) != 0 || crowded.Y(4) != 48)
            throw new InvalidOperationException("Two centered rows below health");
        if (StatusLayout.TopBar(47) != null || StatusLayout.TopBar(155) is not { Columns: 3 } top ||
            top.X(2) + top.Width > 155 || top.X(3) != 0 || top.Y(3) < 40)
            throw new InvalidOperationException("Local powers wrap before the gold counter");
    }
}
