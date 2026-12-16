using HBRGOSakiMod.Overdrive;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;

namespace HBRGOSakiMod.Runtime;

internal sealed partial class DriveSeat
{
    private bool InTurn => Live && detached && !CombatManager.Instance.IsOverOrEnding &&
        CombatManager.Instance.DebugOnlyGetState() == battle && battle.CurrentSide == CombatSide.Player;

    private Creature[] Participants() => battle.Allies.Where(c => c.IsAlive &&
        (c == Player.Creature || c.PetOwner == Player)).ToArray();

    // Personal turns advance only debuffs on the acting side's owner and pets.
    // Snapshot before each stage as previous hooks may have removed a power.
    private async Task Debuffs(PlayerChoiceContext choices, bool start)
    {
        var units = Participants();
        async Task Run(Func<PowerModel, Task> work)
        {
            var powers = units.SelectMany(c => c.Powers).Where(p => p.TypeForCurrentAmount == PowerType.Debuff).ToArray();
            foreach (var power in powers)
            {
                if (!InTurn) return;
                if (power.Owner is { IsAlive: true } holder && units.Contains(holder) && holder.Powers.Contains(power))
                    await work(power);
            }
        }
        if (start)
        {
            await Run(p => p.BeforeSideTurnStart(choices, CombatSide.Player, units, battle));
            await Run(p => p.AfterSideTurnStart(CombatSide.Player, units, battle));
            await Run(p => p.AfterPlayerTurnStart(choices, Player));
        }
        else
        {
            await Run(p => p.BeforeSideTurnEnd(choices, CombatSide.Player, units));
            await Run(p => p.AfterSideTurnEnd(choices, CombatSide.Player, units));
            await Run(p => p.AfterSideTurnEndLate(choices, CombatSide.Player, units));
        }
    }

    public async Task Deal(PlayerChoiceContext choices, TurnBonus bonus)
    {
        if (PersonalTurns.Token(Player) == this) await Debuffs(choices, true);
        if (!InTurn) return;
        await PlayerCmd.SetEnergy(checked((int)bonus.EnergyFor(Deck.EnergyBonus)), Player);
        if (InTurn && Player.GetRelic<PhantomsOfBygoneDaysThirtyA>() is { } past) await past.Grant(choices);
        if (InTurn && ManualActions.Find(Player) is { } garden) await garden.BeforeHandDrawLate(Player, choices, battle);
        if (InTurn && Player.GetRelic<Millsage>()?.Live is { } guns) await guns.Start(choices);
        if (InTurn) await CardPileCmd.Draw(choices, bonus.Draw, Player, fromHandDraw: true);
        if (InTurn && ThirtyABridge.Relic(Player)?.Live is { } phantoms) await phantoms.Entry(choices);
        if (InTurn && ManualActions.Find(Player) is { } manual) await manual.AfterPlayerTurnStartLate(choices, Player);
    }
}
