using HBRGOSakiMod.Story;

namespace HBRGOSakiMod.Tests;

internal static class StoryStageChecks
{
    private static void CheckAnswerLayout()
    {
        foreach (int width in new[] { 1000, 1063 })
        foreach (bool details in new[] { false, true })
        foreach (bool votes in new[] { false, true })
        {
            var layout = new AnswerLayout(width, details, votes);
            var boxes = new List<Bounds> { layout.Title };
            if (details) boxes.Add(layout.Details);
            if (votes) boxes.Add(layout.Votes);
            foreach (var box in boxes)
                if (box.Width <= 0 || box.Height <= 0 || box.X < 0 || box.Y < 0 ||
                    box.X + box.Width > width || box.Y + box.Height > AnswerLayout.Height)
                    throw new InvalidDataException("Story text must stay within the clickable answer.");
            if (details && layout.Title.Y + layout.Title.Height > layout.Details.Y ||
                votes && (layout.Title.X + layout.Title.Width > layout.Votes.X ||
                    details && layout.Details.X + layout.Details.Width > layout.Votes.X))
                throw new InvalidDataException("Story title, description and votes must not overlap.");
        }
    }

    internal static void Run(StoryBook book)
    {
        CheckAnswerLayout();
        var display = new Display("default", "choice", "thought", new(12, 15, 130, 1.1f, 5, 7));
        var actor = new Actor("test", "model", 450, 940, 500, true, .5f);
        var scene = book.Pages[0] with
        {
            Background = "page",
            Characters = [actor],
            Lines = [
                new("thought", "", "a\u0301👋", "", ""),
                new("dialogue", "B", "Hello", "face", "sun", new(Size: 200), []),
                new("narration", "", "Last", "", "")
            ]
        };
        var player = new Playback(display, scene, s => s.Length <= 3);
        if (player.Length != 6 || player.Position != 0 || player.Back() || player.Submit(player.Revision, 0) ||
            player.Current is not { Background: "page", Portrait: "thought", Thought: true, Layout.Size: 130, Cast.Count: 1 } ||
            player.Current.Cast[0].Place(200, 400) != new Bounds(325, 440, 250, 500) ||
            player.Current.Text != "a\u0301" || player.Revealed != "" || !player.Tick(.03, false) ||
            player.Revealed != "a\u0301" || !player.Next() || player.Current.Text != "👋" ||
            !player.Next() || !player.Next() ||
            player.Current is not { Speaker: "B", Portrait: "face", Background: "sun", Layout.Size: 200, Cast.Count: 0 })
            throw new InvalidDataException("Story graphemes, thought portrait or stage inheritance");
        for (int i = 0; i < 16; i++) player.Tick(.12, true);
        int revision = player.Revision;
        if (!player.AtOptions || player.Tick(1, true) || player.Current is not { Background: "sun", Portrait: "choice", Cast.Count: 0 } ||
            !player.Back() || player.Current.Line != 2 || !player.Complete || !player.Next() ||
            player.Submit(revision, 0) || !player.Submit(player.Revision, 0) || player.Submit(player.Revision, 0) || player.Back())
            throw new InvalidDataException("Backtracking or duplicate choices");
        player.Retry();
        if (!player.Submit(player.Revision, 0)) throw new InvalidDataException("Story option retry");
        var page = new Playback(display, scene with { Choices = [], Lines = [] });
        if (!page.AtOptions || page.Back() || page.Submit(page.Revision, 0) || !page.Submit(page.Revision, -1) ||
            page.Submit(page.Revision, -1)) throw new InvalidDataException("Empty ending");

        Branch next = new("next", "", "", "b", new());
        var a = scene with { Choices = [next], MetCharacters = ["x", "y"] };
        var b = a with { Id = "b", Choices = [next with { NextPage = a.Id }], MetCharacters = ["x", "z"] };
        if (!(book with { Pages = [a, b] }).EncounterPreview(a, next).SequenceEqual(["x", "y", "z"]))
            throw new InvalidDataException("Cyclic encounter preview");

        var ending = b with { Choices = [] };
        var journal = book with { Pages = [a, ending] };
        var local = new Reading(journal);
        if (local.OfferClaim() || !local.Select(0, "next", out var grant) || grant == null ||
            !local.RestorePage(0, a) || local.RestorePage(0, a) || local.Version != 2 ||
            !local.Select(2, "next", out grant) || grant != null || !local.Met.SequenceEqual(["x", "y", "z"]) ||
            !local.OfferClaim() || local.OfferClaim() || local.EndClaim(2, true) ||
            !local.EndClaim(3, false) || !local.ClaimDue || !local.EndClaim(4, true) || !local.Claimed ||
            local.OfferClaim() || local.EndClaim(4, true)) throw new InvalidDataException("Revisit receipts");
        var collect = new Playback(display, ending with { Lines = [] }, offerClaim: true);
        if (collect.Submit(collect.Revision, -1) || !collect.Submit(collect.Revision, 0) ||
            collect.Submit(collect.Revision, 0)) throw new InvalidDataException("Memory claiming");
        var leave = new Playback(display, ending, claimed: true);
        if (!leave.AtOptions || leave.Submit(leave.Revision, 0) || !leave.Submit(leave.Revision, -1))
            throw new InvalidDataException("Post-claim dialogue replay");

        var paged = new Playback(display, scene with { Choices = Enumerable.Repeat(next, 5).ToArray(), Lines = [] });
        int rev = paged.Revision;
        if (paged.Turn(-1) || !paged.OptionIndices.SequenceEqual([0, 1, 2]) || paged.Submit(rev, 3) ||
            !paged.Turn(1) || paged.Turn(1) || !paged.OptionIndices.SequenceEqual([3, 4]) ||
            paged.Submit(rev, 4) || !paged.Submit(paged.Revision, 4)) throw new InvalidDataException("Choice pagination");
    }

    internal static void Page(StoryBook book, Scene page, HashSet<string> art)
    {
        var playback = new Playback(book.Presentation, page);
        var defaultImage = string.IsNullOrEmpty(page.Background) ? book.Presentation.Background : page.Background;
        var actors = page.Characters ?? [];
        int next = 0;
        while (!playback.AtOptions)
        {
            var frame = playback.Current;
            var line = page.Lines[next++];
            if (!string.IsNullOrEmpty(line.Background)) defaultImage = line.Background;
            actors = line.Characters ?? actors;
            if (frame.Background != defaultImage || !frame.Cast.SequenceEqual(actors) ||
                frame.Text != line.Text.Replace("\r", "") || line.Speaker != frame.Speaker || frame.Line != next - 1)
                throw new InvalidDataException("Incorrect story stage " + page.Id);
            art.Add(frame.Background);
            if (!string.IsNullOrEmpty(frame.Portrait)) art.Add(frame.Portrait);
            foreach (var actor in frame.Cast)
            {
                art.Add(actor.Image);
                if (actor.Height <= 0 || actor.Opacity is < 0 or > 1) throw new InvalidDataException(actor.Id);
            }
            if (!playback.Next() || !playback.Next()) throw new InvalidDataException("Line advance");
        }
        if (next != page.Lines.Length || playback.Current.Background != defaultImage ||
            !playback.Current.Cast.SequenceEqual(actors) || playback.Current.Text != page.ChoicePrompt)
            throw new InvalidDataException("Scene lost on choice " + page.Id);
        art.Add(playback.Current.Background);
        if (!string.IsNullOrEmpty(playback.Current.Portrait)) art.Add(playback.Current.Portrait);
        for (int i = 0; i < page.Choices.Length; i++)
        {
            var branch = page.Choices[i];
            if (branch.Combat == "nararaShibaBoss" &&
                (book.Id != StoryBook.Door || !book.IsShared ||
                book.AfterBattle(branch.Combat) is not { Id: "AFTER_BATTLE", Choices.Length: 0, Lines.Length: 2 }))
                throw new InvalidDataException("Post-battle story destination");
            if (page.Combined)
            {
                if (!playback.ResetLink() || playback.Link(true, i % 3) || !playback.Link(false, i / 3) ||
                    !playback.Link(true, i % 3) || playback.Combination != i ||
                    branch.Text != page.ChoiceLeft![i / 3] + page.ChoiceRight![i % 3])
                    throw new InvalidDataException("Incorrect paired answer " + branch.Id);
            }
            else if (!playback.OptionIndices.Contains(i) && !playback.Turn(1))
                throw new InvalidDataException("Out of choices " + page.Id);
            if (!playback.Submit(playback.Revision, i) || playback.Submit(playback.Revision, i))
                throw new InvalidDataException("Invalid story submission");
            playback.Retry();
            var reader = new Reading(book with { StartPage = page.Id });
            if (!reader.Select(reader.Version, branch.Id, out var paid) || paid != branch.Rewards ||
                reader.Current.Id != branch.NextPage || reader.Select(0, branch.Id, out _))
                throw new InvalidDataException("Invalid choice mapping " + branch.Id);
        }
    }
}
