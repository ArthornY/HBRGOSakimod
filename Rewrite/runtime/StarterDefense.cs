using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Combat;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.ValueProps;

namespace HBRGOSakiMod.Runtime;

public sealed partial class StarterHost
{
    private AttackCommand? countering;
    private bool payForFeint;

    public static Creature Redirect(Player owner, Creature target, decimal amount) =>
        amount > 0 && Sessions.TryGetValue(owner, out var host) && host.Active && host.redirect &&
        target.Side == host.Self.Side ? host.Self : target;

    public static async Task BeforeAttack(Player owner, AttackCommand command)
    {
        if (!Sessions.TryGetValue(owner, out var host) || !host.Active || host.evasions < 1 ||
            host.countering != null || command.TargetSide != host.Self.Side ||
            command.Attacker is not { IsEnemy: true, IsAlive: true } foe || !command.DamageProps.IsPoweredAttack())
            return;
        host.evasions--;
        host.rewardedAttack = null;
        host.payForFeint = false;
        host.countering = command;
        var strike = host.board.Battle.CreateCard<StrikeHbrgoSaki>(owner);
        try
        {
            CardCmd.Upgrade(strike, CardPreviewStyle.None);
            await CardCmd.AutoPlay(new BlockingPlayerChoiceContext(), strike, foe,
                AutoPlayType.Default, skipXCapture: false, skipCardPileVisuals: true);
        }
        catch
        {
            host.countering = null;
            throw;
        }
        finally
        {
            if (strike.Pile is { IsCombatPile: true }) await CardPileCmd.RemoveFromCombat(strike, skipVisuals: true);
        }
    }

    public static async Task AfterAttack(Player owner, PlayerChoiceContext choices, AttackCommand command)
    {
        if (!Sessions.TryGetValue(owner, out var host) || host.countering != command) return;
        host.countering = null;
        if (!host.payForFeint || !host.Active || host.fighter.Hearts < host.fighter.HeartFactor) return;
        host.fighter.SpendHearts(host.fighter.HeartFactor);
        if (host.fighter.NeedsFinisher) await host.Finish(choices, ending: true);
    }
}

public partial class ElectronicSoldierManual31O
{
    public override decimal ModifyHandDraw(Player player, decimal count) =>
        player == Owner && StarterHost.ExtraDraw(player) ? count + 1 : count;

    public override bool ShouldClearBlock(Creature creature) =>
        creature != Owner.Creature || !StarterHost.KeepBlock(Owner);

    public override async Task AfterPreventingBlockClear(AbstractModel preventer,
        Creature creature)
    {
        if (preventer == this && creature == Owner.Creature && creature.Block > 0)
            await HostCommands.LoseBlock(new BlockingPlayerChoiceContext(), creature, creature.Block - creature.Block / 2);
    }

    public override async Task AfterDamageReceived(PlayerChoiceContext choiceContext, Creature target,
        DamageResult result, ValueProp props, Creature? dealer, CardModel? source)
    {
        if (target != Owner.Creature || !props.IsPoweredAttack()) return;
        await StarterHost.PayShield(Owner, choiceContext);
        if (result.WasFullyBlocked && dealer is { IsEnemy: true, IsAlive: true })
            await StarterHost.Counter(Owner, choiceContext, dealer);
    }
}

public sealed partial class StarterHost
{
    public static bool ExtraDraw(Player player) => Sessions.TryGetValue(player, out var host)
        && host.fighter.MagicMode && host.fighter.Power(Card.MagicSwordSharing) > 0;
    public static bool KeepBlock(Player player) => Sessions.TryGetValue(player, out var host)
        && host.fighter.Power(Card.Sostenuto) > 0;

    public static async Task Counter(Player player, PlayerChoiceContext choices, Creature attacker)
    {
        if (!Sessions.TryGetValue(player, out var host) || !host.Active || attacker.CombatState != host.board.Battle)
            return;
        int amount = host.fighter.Power(Card.Kiriotoshi);
        if (amount == 0) return;
        var result = host.board.Read(attacker).TakeHit(new Hit(amount) { Kind = HitKind.Fixed });
        host.board.Impact(attacker, result);
        RunDamage.Hit(attacker, result.BlockSpent + result.DpDamage);
        if (result.BlockSpent > 0) await HostCommands.LoseBlock(choices, attacker, result.BlockSpent, host.Self);
        if (result.HpDamage > 0 && attacker.IsAlive)
            await HostCommands.Damage(choices, attacker, result.HpDamage, ValueProp.Unblockable | ValueProp.Unpowered,
                host.Self, null);
        if (result.BrokeDp)
        {
            var state = host.fighter.Stance;
            host.fighter.Stance = state with { Breaks = state.Breaks + 1 };
            await PowerCmd.Apply<WeakPower>(choices, attacker, 1, host.Self, null);
        }
        // The game credits HP through Overclock.AfterDamageGiven.
        host.Credit(result.BlockSpent + result.DpDamage);
    }
}
