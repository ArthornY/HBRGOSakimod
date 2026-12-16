using System.Text.Json;

namespace HBRGOSakiMod.Fate;

/// <summary>Saved reward identity. The run, not the serialized ticket, selects eligible fragments.</summary>
public sealed record FragmentTicket(string Receipt, string Fragment)
{
    public string Save() => JsonSerializer.Serialize(this);

    public static FragmentTicket? Load(string? json)
    {
        if (string.IsNullOrEmpty(json)) return null;
        try
        {
            var ticket = JsonSerializer.Deserialize<FragmentTicket>(json);
            return ticket?.Receipt is { Length: > 5 } key && key.StartsWith("fate:", StringComparison.Ordinal)
                && Fragments.Parse(ticket.Fragment) != null ? ticket : null;
        }
        catch (JsonException) { return null; }
    }

    public FateRequest? Request() => Fragments.Parse(Fragment) is { } id
        ? new(FateOperation.Claim, id, Receipt) : null;
}
