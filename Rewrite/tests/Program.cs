using HBRGOSakiMod.Tests;

if (args is ["--workshop", var directory]) WorkshopChecks.Run(directory);
else if (args is ["--host-api", var host]) RuntimeChecks.Run(host, apiOnly: true);
else if (args is ["--runtime", var references]) RuntimeChecks.Run(references);
else if (args is ["--assets", var path]) AssetChecks.Run(path);
else if (args.Length != 0) throw new ArgumentException("Usage: Checks [--workshop <directory> | --host-api <references> | --runtime <references> | --assets <staging>]");

var suites = new (string Name, Action Run)[]
{
    ("Equipment, enhancement and alchemy", EquipmentChecks.Run),
    ("Fourth act map and profile progression", ChapterChecks.Run),
    ("30A actions and phantom", ThirtyAChecks.Run),
    ("Story conditions and one-time rewards", StoryChecks.Run),
    ("Enemy phases, encounters and move tables", WorldChecks.Run),
    ("Shared cards, DP costs and summon tiers", WorldChecks.Shared),
    ("Hotaru combat and cannons", HotaruChecks.Run),
    ("Memory Garden cards, upgrades and bonds", GardenChecks.Run),
    ("Steam content and 31O card plans", CardChecks.Run),
    ("Optional statistics, privacy filters and report format", ReportingChecks.Run),
    ("Peak damage, nested and concurrent plays", PlayDamageChecks.Run),
    ("Combat status text and durations", StatusChecks.Run),
    ("Portrait selection and form changes", SceneChecks.Run),
    ("Workshop battle HUD and turn counters", WorkshopHudChecks.Run),
    ("Combat display, command validation and history", ReadoutChecks.Run),
    ("Card previews and live counters", PreviewChecks.Run),
    ("Discounts, X cost, replays and swordhearts", PaymentChecks.Run),
    ("31O combat scenarios", EncounterChecks.Run),
    ("31O persistent buffs, finishers and stacked hits", FighterChecks.Run),
    ("Incoming hits, counters and sword upkeep", IncomingChecks.Run),
    ("Overdrive and shared turn budget", DriveChecks.Run),
    ("OD suspended turns and multiplayer", TurnChecks.Run),
    ("Personal turns, song ranks and generated memories", PersonalChecks.Run),
    ("Deck, hand, discard and exhaust", DeckCycleChecks.Run),
    ("DP, HP, break and skill strength", CombatChecks.Run),
    ("Fate, inventory and shops", FateChecks.Run),
    ("Reward relics and bonus cards", RewardChecks.Run),
    ("Manual, equipment and rewards", ManualChecks.Run),
    ("Six senses and soul dice", SenseChecks.Run)
};
foreach (var suite in suites)
{
    suite.Run();
    Console.WriteLine($"PASS  {suite.Name}");
}
