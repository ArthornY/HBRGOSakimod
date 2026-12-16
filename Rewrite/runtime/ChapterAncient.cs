using BaseLib.Utils.Attributes;
using Godot;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Ancients;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Relics;
using STS2RitsuLib.Scaffolding.Content;

namespace HBRGOSakiMod.Runtime;

[CustomID("CHIHAYA_ANON_TOGAWA_SAKIKO")]
public sealed class ChihayaAnonTogawaSakiko : ModAncientEventTemplate
{
    private const string Portrait = "events/chihaya_anon_togawa_sakiko";
    private static string Icon => ImageHelper.GetImagePath(Portrait + "_icon.png");
    public override EventAssetProfile AssetProfile => new(null, ImageHelper.GetImagePath(Portrait + ".png"));
    public override AncientEventPresentationAssetProfile AncientPresentationAssetProfile => new(Icon, Icon, Icon, Icon);
    public override Color DialogueColor => new("FF8899");
    public override IEnumerable<CharacterModel> AnyCharacterDialogueBlacklist => [ModelDb.Character<Hero31O>()];
    public override bool IsValidForAct(ActModel act) => act is HbrgoActFour;

    protected override AncientDialogueSet DefineDialogues() => new()
    {
        FirstVisitEverDialogue = new AncientDialogue(""),
        CharacterDialogues = new Dictionary<string, IReadOnlyList<AncientDialogue>>
            { [CharKey<Hero31O>()] = [new AncientDialogue("") { IsRepeating = true }] },
        AgnosticDialogues = [new AncientDialogue("") { IsRepeating = true }]
    };

    private static RelicModel[] Gifts() =>
        [ModelDb.Relic<DustyTome>(), ModelDb.Relic<TouchOfOrobas>(), ModelDb.Relic<ArchaicTooth>(), ModelDb.Relic<GuideLittleHand>()];

    public override IEnumerable<EventOption> AllPossibleOptions =>
        Gifts().Select(canonical => Offer(canonical.ToMutable())).Append(Library());

    private IEnumerable<CardModel> Unlocked() => Owner!.Character.CardPool
        .GetUnlockedCards(Owner!.UnlockState, Owner!.RunState.CardMultiplayerConstraint)
        .DistinctBy(c => c.Id).OrderBy(c => c.Id.Entry, StringComparer.Ordinal);

    protected override IReadOnlyList<EventOption> GenerateInitialOptions()
    {
        if (Owner == null) return [];
        var choices = Gifts().Where(gift => Owner.Relics.All(r => r.Id != gift.Id))
            .Where(gift => gift is not GuideLittleHand || WorldBattle.IsHero(Owner))
            .Select(gift => (RelicModel?)gift).Append(null).ToList();
#if STS2_0115
        MegaCrit.Sts2.Core.Extensions.ListExtensions.UnstableShuffle(choices, Rng);
#else
        Rng.Shuffle(choices);
#endif
        var options = new List<EventOption>(3);
        foreach (var gift in choices)
        {
            var relic = gift?.ToMutable();
            if (relic is DustyTome tome)
            {
                var pages = Unlocked().Where(card => card.Rarity == CardRarity.Ancient && card.MaxUpgradeLevel > 0 &&
                    !ArchaicTooth.TranscendenceCards.Contains(card)).ToArray();
                if (pages.Length == 0) continue;
                tome.AncientCard = pages[Owner.PlayerRng.Rewards.NextInt(pages.Length)].Id;
            }
            if (relic is TouchOfOrobas touch && !touch.SetupForPlayer(Owner)) continue;
            if (relic is ArchaicTooth tooth && !tooth.SetupForPlayer(Owner)) continue;
            options.Add(relic == null ? Library() : Offer(relic));
            if (options.Count == 3) break;
        }
        return options;
    }

    private EventOption Offer(RelicModel relic)
    {
        string key = InitialOptionKey(relic.Id.Entry);
        if (Owner == null) return EventOption.FromRelic(relic, this, null, key);
        relic.Owner = Owner;
        return EventOption.FromRelic(relic, this, async () =>
        {
            await RelicCmd.Obtain(relic, Owner);
            Done();
        }, key);
    }

    private EventOption Library()
    {
        var key = InitialOptionKey("CHOOSE_CARD");
        return new EventOption(this, Choose, L10NLookup(key + ".title"), L10NLookup(key + ".description"), key, []);
    }

    private async Task Choose()
    {
        if (Owner == null) return;
        var cards = Unlocked().Where(c => c.Rarity is CardRarity.Common or CardRarity.Uncommon or CardRarity.Rare)
            .Select(c => new CardCreationResult(Owner.RunState.CreateCard(c, Owner))).ToList();
        if (cards.Count > 0)
        {
            var prefs = new CardSelectorPrefs(L10NLookup(Id.Entry + ".pages.CHOOSE_CARD.selectionScreenPrompt"), 1)
                { Cancelable = false };
            var selected = await CardSelectCmd.FromSimpleGridForRewards(new BlockingPlayerChoiceContext(), cards, Owner, prefs);
            if (selected.FirstOrDefault() is { } item) CardCmd.PreviewCardPileAdd(await CardPileCmd.Add(item, PileType.Deck));
        }
        Done();
    }
}
