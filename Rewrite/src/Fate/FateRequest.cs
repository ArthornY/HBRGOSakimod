using System.Text.Json;

namespace HBRGOSakiMod.Fate;

// Numeric operation codes belong to the existing RitsuLib managed action protocol.
public enum FateOperation { Equip = 0, Unequip = 1, Claim = 2, Buy = 3 }

public readonly record struct FateChange(FateRun State, int GoldSpent = 0);

public sealed record FateRequest(FateOperation Operation, Fragment Id, string? Receipt = null, string? ShopKey = null)
{
    public const string ActionId = "hbr_fate_dice_command";

    private sealed record Payload(FateOperation? Op, string? Fragment, string? Receipt, string? ShopKey);

    public byte[] Encode() => JsonSerializer.SerializeToUtf8Bytes(
        new Payload(Operation, Id.Info().Key, Receipt, ShopKey));

    public static FateRequest? Decode(ReadOnlySpan<byte> data)
    {
        Payload? value;
        try { value = JsonSerializer.Deserialize<Payload>(data); }
        catch (JsonException) { return null; }
        if (value?.Op is not { } op || !Enum.IsDefined(op) || Fragments.Parse(value.Fragment) is not { } id)
            return null;
        if (op == FateOperation.Claim && string.IsNullOrEmpty(value.Receipt)) return null;
        if (op == FateOperation.Buy && string.IsNullOrEmpty(value.ShopKey)) return null;
        return new(op, id, value.Receipt, value.ShopKey);
    }

    // Only the local run supplies the stock, price, balance and available reward set.
    public FateChange Apply(FateRun state, bool inCombat,
        FragmentReward? reward = null, FateRoom? shop = null, int gold = 0)
    {
        if (inCombat || !Enum.IsDefined(Id)) return new(state);
        switch (Operation)
        {
            case FateOperation.Equip:
            case FateOperation.Unequip:
                return new(state.SetEquipped(Id, Operation == FateOperation.Equip, inCombat));
            case FateOperation.Claim when reward != null && reward.Receipt == Receipt && reward.Choices.Contains(Id):
                return new(state.Claim(reward.Receipt, Id));
            case FateOperation.Buy when shop != null && ShopKey != null:
                return shop.Buy(state, ShopKey, Id, gold);
            default:
                return new(state);
        }
    }
}
