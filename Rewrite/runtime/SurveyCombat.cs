using HarmonyLib;
using HBRGOSakiMod.Senses;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.DevConsole;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using System.Text.Json;
using System.Text.Json.Nodes;
using static HBRGOSakiMod.Reporting.RunBook;

namespace HBRGOSakiMod.Runtime;

[HarmonyPatch]
internal sealed partial class RunSurvey
{
    private ICombatState? battle;
    private bool victory;
    private JsonObject? lastFight;
    private readonly Dictionary<Creature, string> creatures = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<CardModel, int> cards = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Creature, decimal> shields = new(ReferenceEqualityComparer.Instance);
    private int enemies, pets;
    private readonly decimal[] dealt = new decimal[5], taken = new decimal[5];
    private void Begin(ICombatState? state)
    {
        if (state == null) return;
        if (book.Room == null && run.CurrentRoom is { } room) Visit(room);
        if (book.Room == null || battle == state) return;
        battle = state;
        victory = false;
        lastFight = null;
        cards.Clear();
        creatures.Clear();
        shields.Clear();
        enemies = pets = 0;
        Array.Clear(dealt);
        Array.Clear(taken);
        book.BeginFight();
        book.Fight!["hbr"] = Extras();
        foreach (var player in state.Players) Key(player.Creature);
        foreach (var creature in state.Allies.Concat(state.Enemies)) Key(creature);
        book.Room["monsters"] = JsonSerializer.SerializeToNode(state.Enemies.Select(c => c.Monster?.Id.ToString()));
    }

    private static JsonObject Total(decimal[] values) => Json(new
        { total = values[0], blocked = values[1], hp = values[2], dp = values[3], kills = values[4] });

    // Hosts may announce victory on either side of the end-of-combat hook.
    private void Victory()
    {
        victory = true;
        if (battle == null && lastFight != null)
        {
            lastFight["outcome"] = "win";
            Save();
        }
    }

    private void CloseFight(ICombatState? state)
    {
        if (battle == null) return;
        bool won = victory || (state ?? battle).Enemies.All(e => !e.IsAlive);
        EndFight(won ? "win" : me.Creature.IsAlive ? "escape" : "loss");
    }

    private void EndFight(string outcome)
    {
        if (battle == null) return;
        var result = new JsonObject { ["player"] = Stats(), ["dealt"] = Total(dealt), ["taken"] = Total(taken) };
        book.EndFight(victory ? "win" : outcome, Snapshot(), result);
        lastFight = result;
        battle = null;
        Save();
    }

    private string? Key(Creature? creature)
    {
        if (creature == null || battle == null || book.Fight == null) return null;
        if (creatures.TryGetValue(creature, out var code)) return code;
        var actor = creature.Player;
        int seat = actor == null ? -1 : run.Players.ToList().IndexOf(actor);
        bool summon = creature.PetOwner != null;
        code = actor != null ? actor == me ? "p" : "a" + seat : summon ? "s" + pets++ : "e" + enemies++;
        creatures.Add(creature, code);
        var entry = Json(new { kind = actor == me ? "player" : actor != null ? "ally" : summon ? "summon" : "enemy",
            id = (actor?.Character.Id ?? creature.Monster?.Id)?.ToString() });
        if (summon) entry["owner"] = Key(creature.PetOwner!.Creature);
        if (battle.RoundNumber > 1) entry["joinedRound"] = battle.RoundNumber;
        book.Fight["creatures"]![code] = entry;
        return code;
    }

    private int Uid(CardModel card) => cards.TryGetValue(card, out int found) ? found : cards[card] = cards.Count + 1;
    private JsonObject Card(CardModel card)
    {
        string id = card.Id.ToString();
        book.Data["names"]![id] ??= card.Title;
        return Json(new { uid = Uid(card), id, upgrade = card.CurrentUpgradeLevel });
    }
    private static decimal Dp(Creature creature) => creature.Player?.GetRelic<DeflectorProtection>()?.Dp ?? 0;

    private JsonObject Snapshot()
    {
        var result = new JsonObject();
        foreach (var (unit, code) in creatures)
        {
            var owner = unit.Player;
            var model = Json(new { hp = unit.CurrentHp, maxHp = unit.MaxHp, block = unit.Block,
                dp = Dp(unit), maxDp = owner?.GetRelic<DeflectorProtection>()?.MaxDp ?? 0,
                powers = unit.Powers.Select(p => new { id = p.Id.ToString(), amount = p.Amount }) });
            if (owner == me && me.PlayerCombatState is { } combat)
            {
                model["energy"] = combat.Energy;
                var piles = new JsonObject();
                foreach (var pile in combat.AllPiles)
                    piles[Snake(pile.Type)] = new JsonArray(pile.Cards.Select(Card).Cast<JsonNode?>().ToArray());
                model["piles"] = piles;
            }
            result[code] = model;
        }
        return result;
    }

    private void Append<T>(T item) => book.Event(battle?.RoundNumber ?? 1, Json(item), Snapshot);
    private static void Record(Action<RunSurvey> change)
    {
        if (active is { battle: not null } writer) Guard(() => change(writer));
    }

    [HarmonyPatch(typeof(DevConsole), "ProcessCommand", [typeof(Player), typeof(string), typeof(string[])]), HarmonyPostfix]
    private static void Command(string cmdName, CmdResult __result)
    {
        if (active == null || !__result.success || cmdName?.ToLowerInvariant() is "achievement" or "art" or
            "bestiary" or "dump" or "getlogs" or "help" or "instant" or "leaderboard" or "log" or "open" or "sentry" or "trailer") return;
        Stop();
        Guard(() => Sharing.Store.Checkpoint("", null));
    }

    [HarmonyPatch(typeof(Hook), nameof(Hook.AfterSideTurnStart)), HarmonyPrefix]
    private static void StartTurn(CombatSide side) => Record(w => w.Append(new { type = "turn_start", side = Snake(side) }));
    [HarmonyPatch(typeof(Hook), nameof(Hook.AfterCardDrawn)), HarmonyPrefix]
    private static void Draw(CardModel card) => Record(w =>
        w.Append(new { type = "draw", by = w.Key(card.Owner.Creature), card = w.Card(card) }));
    [HarmonyPatch(typeof(Hook), nameof(Hook.BeforeCardPlayed)), HarmonyPrefix]
    private static void Played(CardPlay cardPlay) => Record(w =>
        w.Append(new { type = "play", by = w.Key(cardPlay.Card.Owner.Creature), card = w.Card(cardPlay.Card),
            target = w.Key(cardPlay.Target), energy = cardPlay.Resources.EnergySpent, stars = cardPlay.Resources.StarsSpent,
            auto = cardPlay.IsAutoPlay, repeat = !cardPlay.IsFirstInSeries }));
    [HarmonyPatch(typeof(Hook), nameof(Hook.AfterShuffle)), HarmonyPrefix]
    private static void Shuffle(Player shuffler) => Record(w =>
        w.Append(new { type = "shuffle", by = w.Key(shuffler.Creature), count = shuffler.PlayerCombatState?.DrawPile.Cards.Count ?? 0 }));
    [HarmonyPatch(typeof(Hook), nameof(Hook.AfterCardGeneratedForCombat)), HarmonyPrefix]
    private static void Create(CardModel card, Player? creator) => Record(w =>
        w.Append(new { type = "generate", by = w.Key(creator?.Creature), card = w.Card(card), pile = Snake(card.Pile?.Type) }));
    [HarmonyPatch(typeof(Hook), nameof(Hook.AfterCardExhausted)), HarmonyPrefix]
    private static void Exhaust(CardModel card) => Record(w =>
        w.Append(new { type = "exhaust", by = w.Key(card.Owner.Creature), card = w.Card(card) }));
    [HarmonyPatch(typeof(Hook), nameof(Hook.AfterBlockGained)), HarmonyPrefix]
    private static void Block(Creature creature, decimal amount, CardModel? cardSource) => Record(w =>
        w.Append(new { type = "block", to = w.Key(creature), amount,
            src = cardSource == null ? null : new { cardUid = w.Uid(cardSource) } }));
    [HarmonyPatch(typeof(Hook), nameof(Hook.AfterCreatureAddedToCombat)), HarmonyPrefix]
    private static void Spawn(Creature creature) => Record(w =>
        w.Append(new { type = "spawn", who = w.Key(creature), id = creature.Monster?.Id.ToString() }));
    [HarmonyPatch(typeof(MonsterModel), nameof(MonsterModel.PerformMove)), HarmonyPrefix]
    private static void Move(MonsterModel __instance) => Record(w =>
        w.Append(new { type = "move", by = w.Key(__instance.Creature), move = __instance.NextMove?.Id }));
    [HarmonyPatch(typeof(Hook), nameof(Hook.AfterDeath)), HarmonyPrefix]
    private static void Died(Creature creature) => Record(w => w.Append(new { type = "death", who = w.Key(creature) }));
    [HarmonyPatch(typeof(Hook), nameof(Hook.BeforePotionUsed)), HarmonyPrefix]
    private static void Potion(PotionModel potion, Creature? target) => Record(w =>
        w.Append(new { type = "potion", by = w.Key(potion.Owner.Creature), potion = potion.Id.ToString(), target = w.Key(target) }));
    [HarmonyPatch(typeof(Hook), nameof(Hook.AfterPowerAmountChanged)), HarmonyPrefix]
    private static void Power(PowerModel power, decimal amount, Creature? applier, CardModel? cardSource) => Record(w =>
        w.Append(new { type = "power", to = w.Key(power.Owner), from = w.Key(applier), power = power.Id.ToString(),
            delta = amount, amount = power.Amount, src = cardSource == null ? null : new { cardUid = w.Uid(cardSource) } }));

    [HarmonyPatch(typeof(SoulOfAnchor), nameof(SoulOfAnchor.Record)), HarmonyPostfix]
    private static void Dice(SoulOfAnchor __instance, string key, RollResult result) => Record(w =>
        w.Append(new { type = "roll", by = w.Key(__instance.Owner.Creature), label = key, @base = result.Best.Raw,
            final = result.Best.Score, tier = Snake(result.Best.Grade), critMin = result.Threshold,
            discarded = result.Discarded.Select(d => new { @base = d.Raw, final = d.Score, tier = Snake(d.Grade) }),
            bonuses = result.Modifiers.Select(m => new { source = m.Source, amount = m.Amount, percent = m.Type == ModifierType.Percent }) }));

    [HarmonyPatch(typeof(Hook), nameof(Hook.BeforeDamageReceived)), HarmonyPrefix]
    private static void Before(Creature target) => Record(w => w.shields[target] = Dp(target));
    [HarmonyPatch(typeof(Hook), nameof(Hook.AfterDamageReceived)), HarmonyPrefix]
    private static void Received(Creature target, DamageResult result, Creature? dealer, CardModel? cardSource) =>
        Record(w => w.Impact(target, dealer, cardSource, result.BlockedDamage, result.UnblockedDamage,
            Math.Max(0, w.shields.GetValueOrDefault(target) - Dp(target)), result.OverkillDamage, result.WasTargetKilled));

    internal static void Shield(Creature target, Creature dealer, CardModel? card, decimal block, decimal dp)
    {
        if (block + dp > 0) Record(w => w.Impact(target, dealer, card, block, 0, dp, 0, false));
    }

    private void Impact(Creature target, Creature? dealer, CardModel? source, decimal blocked, decimal hpLoss,
        decimal dpLoss, decimal overkill, bool killed)
    {
        decimal amount = blocked + hpLoss + dpLoss + overkill;
        Append(new { type = "damage", from = Key(dealer), to = Key(target),
            src = source == null ? null : new { cardUid = Uid(source) }, amount, blocked, hpLoss, dpLoss, overkill, killed });
        var values = target == me.Creature ? taken : dealer == me.Creature || dealer?.PetOwner == me ? dealt : null;
        if (values == null) return;
        values[0] += amount;
        values[1] += blocked;
        values[2] += hpLoss;
        values[3] += dpLoss;
        if (killed) values[4]++;
    }
}
