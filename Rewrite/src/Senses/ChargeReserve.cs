namespace HBRGOSakiMod.Senses;

// A player has one charge balance per combat. A roll in any card pool reads
// and spends the same amount. No balance is shared across players.
public sealed class ChargeReserve
{
    public int Amount { get; private set; }
    public void Set(int amount) => Amount = Math.Max(0, amount);
    public void Change(int delta) => Amount = (int)Math.Clamp((long)Amount + delta, 0, int.MaxValue);
}
