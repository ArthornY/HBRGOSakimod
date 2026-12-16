using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Garden;
using HBRGOSakiMod.Runs;
using HBRGOSakiMod.Presentation;

namespace HBRGOSakiMod.Tests;

internal static class CombatVisualChecks
{
    public static void Assets(Action<string> check)
    {
        foreach (var look in Enum.GetValues<CombatLook>())
        {
            check(HandPortrait.Choose(look).Path);
            check(CombatArt.Strike(look, false));
        }
        check(CombatArt.Strike(CombatLook.Normal, true));
        check(CombatArt.Defend);
        check(CombatArt.Formation);
        check(CombatArt.Rainbow);
        check(HandPortrait.Extension);
        check(DriveFrame.Art);
        check(CardFrame.Halo);
        check(CostBadge.Icon);
        foreach (Member actor in Enum.GetValues<Member>()) check(ProposalFace.For(actor).Path);
        for (int i=0; i<=40; i++) check(ProposalFace.Explosion(i));
        foreach (string part in new[] { "dash", "ding", "ding_en", "rumble", "rumble_en", "puff_0", "puff_1", "puff_2" })
            check(ProposalSeal.Picture(part));
        foreach (string part in new[] { "glow", "mask", "scorch", "stamp", "soul", "soul_pink", "heart", "rim" })
            check(ProposalSeal.Picture(part));
        foreach (var frame in Enum.GetValues<FrameStyle>())
        foreach (string tier in new[] { "Common", "Uncommon", "Rare" }) check(CardFrame.Path(frame, tier));
        foreach (string boss in new[] { "FlatHand", "DeathSlug", "SkullFeather", "Rocket", "Crusher" })
            check(PhotoBounds.FixedArt(boss)!);
    }

    public static void Run()
    {
        static void Same(float expected, float actual)
        {
            if (!float.IsFinite(actual) || Math.Abs(expected - actual) > .0001f)
                throw new InvalidDataException($"Visual expected {expected}, got {actual}");
        }
        foreach (bool quick in new[]{false,true})
        {
            var show = new ProposalClock(quick);
            show.Advance(show.Boom);
            Same(1, show.Fire);
            if (show.Letters(4,5)!=9 || show.Index!=0) throw new InvalidDataException("Proposal cut-in timing");
            show.Skip();
            if (!show.Returned || !show.Burned || show.Done || show.Fire>0) throw new InvalidDataException("Proposal skip");
            show.Advance(.1);
            float progress = show.Return;
            show.Skip();
            Same(progress,show.Return);
            show.Advance(1);
            if (!show.Done) throw new InvalidDataException("Proposal completion");
            Same(1, show.Return);
            Same(0, show.Fade);
        }
        var fighter = new Fighter(4);
        if (CostBadge.Read(fighter, 1, 3, true, false).Hearts != 0 || !fighter.OpenSword())
            throw new InvalidDataException("Unexpected magic sword display");
        fighter.Apply(new Status(Card.SwordheartClarity, 1));
        var quote = CostBadge.Read(fighter, 1, 3, true, false);
        if (quote != new CostBadge(1, 4, true, false) || fighter.Hearts != 4 ||
            CostBadge.Read(fighter, 0, 3, false, false).Enough || CostBadge.Read(fighter, 1, -1, true, false).Hearts != 0)
            throw new InvalidDataException("Swordheart preview, clarity, insufficient or X");
        fighter.Stance = new Stance(Form.Dual, Switches: 1);
        if (!CostBadge.Read(fighter, 1, 1, true, true).Chase || CostBadge.Read(fighter, 1, 1, true, false).Chase)
            throw new InvalidDataException("Independent chase");
        fighter.Stance = new Stance(Form.Dual, true);
        if (!CostBadge.Read(fighter, 0, -1, true, false).Chase || CostBadge.Read(fighter, 0, 1, false, false).Chase)
            throw new InvalidDataException("Chase badge must include X attacks but exclude skills");
        if (ProposalRules.Eligible(Member.Yuina, 0, 0) || ProposalRules.Eligible(Member.Mari, 0, 0) ||
            ProposalRules.Eligible(Member.Miya, 0, 1) || ProposalRules.Eligible(Member.Chie, 1, 0) ||
            !ProposalRules.Eligible(Member.Chie, 0, 0))
            throw new InvalidDataException("Proposal candidates");
        if (ProposalRules.Advance(4, 25, 40, 9, 0) != (0, 1, 1, true) ||
            ProposalRules.Advance(6, 80, 10, 9, 9) != (70, 9, 9, true) ||
            ProposalRules.Advance(2, 70, 20, 9, 4) != (50, 10, 4, false))
            throw new InvalidDataException("30G popularity, SAN and marriage votes");
        int ordinary = ProposalRules.Start(Member.Chie), miya = ProposalRules.Start(Member.Miya);
        var normal = ProposalSeal.Read(ordinary, 0, false);
        var permanent = ProposalSeal.Read(miya, 0, true);
        var heart = ProposalSeal.Read(ProposalRules.Next(ordinary), 0, false);
        if (!normal.Revives(heart) || permanent.Revives(heart) || !permanent.WholeBattle ||
            ProposalRules.Next(miya) != miya || ProposalRules.Next(ProposalRules.Next(ordinary)) != 0 ||
            ProposalRules.Extra(miya, 0) != 0 || ProposalRules.Extra(0, 1) != 1 ||
            ProposalRules.Extra(1, 0) != 1 || heart.Hearts != 1)
            throw new InvalidDataException("Miya and temporary proposal transitions");
        Same(1, Revival.At(0).Grey);
        Same(.5f, Revival.At(.65f).Rise);
        Same(.59f, Revival.At(.95f).Flash);
        Same(1, Revival.At(1.6f).Tag);
        if (Revival.At(Revival.End) != default) throw new InvalidDataException("Revival did not settle");
        var pixels = new byte[6 * 4 * 4];
        pixels[3] = 16;
        if (PhotoBounds.Subject(pixels, 6, 4) != default) throw new InvalidDataException("Alpha noise");
        pixels[4 * 7 + 3] = 17;
        pixels[4 * 16 + 3] = 255;
        var subject = PhotoBounds.Subject(pixels, 6, 4);
        if (subject != new PhotoBounds(1, 1, 4, 2) || subject.Fit() != new PhotoBounds(30, 79, 451, 225))
            throw new InvalidDataException("Phantom card crop");
        if (CardFrame.Path(FrameStyle.Phantom, "Basic") != CardFrame.Path(FrameStyle.Saki30A, "Common"))
            throw new InvalidDataException("Phantom card skin");
        const string name = "让我，成为人类！";
        var hidden = CardFrame.Reveal("CARD", name, 0, 7);
        if (hidden == name || hidden[2] != '，' || hidden[^1] != '！' ||
            CardFrame.Reveal("CARD", name, 7, 7, 0, 0) != hidden ||
            CardFrame.Reveal("CARD", name, 7, 7, 0, 5) != name ||
            CardFrame.Reveal("CARD", name, 0, 7) != hidden)
            throw new InvalidDataException("Title decode timing");
        var motion = new HandMotion();
        motion.Start();
        motion.Advance(.25);
        Same(.5f, motion.Opacity);
        motion.Release(false);
        motion.Advance(.125);
        Same(.25f, motion.Opacity);
        motion.Start();
        motion.Advance(.125);
        motion.Release(true);
        motion.Advance(1.25);
        Same(.5f, motion.Opacity);
        motion.Advance(.25);
        if (!motion.Idle) throw new InvalidDataException("A released portrait is still active");
        Same(-5, HandPortrait.Slide(1080, .5f));
        Same(0, HandPortrait.Slide(1080, 1));
        var scythe = HandPortrait.Choose(CombatLook.ThirtyA);
        Same(300, scythe.Scale(1000,1080) * scythe.Width);
        Same(700, scythe.Scale(3200,1080) * scythe.Body);
        if (HandPortrait.Choose(CombatLook.Magic) != HandPortrait.Choose(CombatLook.Twin) ||
            CombatArt.Strike(CombatLook.Scythe, false) != CombatArt.Strike(CombatLook.Normal, false))
            throw new InvalidDataException("Incorrect alternate forms");
        Same(1.8f, DriveFrame.Duration(null));
        Same(1.8f, DriveFrame.Duration(float.NaN));
        Same(3.6f, DriveFrame.Duration(3.6f));
        var rush = DriveFrame.At(.81f, 1.8f);
        Same(1, rush.Rush);
        Same(.51f, rush.X);
        Same(.5f, rush.Y);
        Same(1, rush.Alpha);
        var hold = DriveFrame.At(10, 1.8f);
        Same(.2f, hold.Tint);
        Same(0, hold.Alpha);
        Same(0, hold.Rush);
        Same(1, hold.Lights);
        var figures = new HitFigures<object>();
        object a = new(), b = new();
        for (int i = 0; i < 10; i++)
        {
            figures.Report(a, .25m, false);
            figures.Report(a, 1.75m);
            figures.Report(b, 1);
        }
        figures.Expect(10);
        if (figures.Combined) throw new InvalidDataException("A ten-hit area attack is still shown individually");
        figures.Report(a, 2);
        if (!figures.Combined || figures.Totals[a] != 22 || figures.Totals[b] != 10)
            throw new InvalidDataException("High-hit totals must remain per target");
        figures.Report(a, decimal.MaxValue);
        if (figures.Totals[a] != decimal.MaxValue) throw new InvalidDataException("High value overflow");
        var burst = new HitFigures<object>();
        burst.Expect(11);
        if (!burst.Combined) throw new InvalidDataException("Known eleven-hit volley was not merged");
    }
}
