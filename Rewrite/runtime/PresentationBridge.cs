using System.Runtime.CompilerServices;
using BaseLib.Abstracts;
using HBRGOSakiMod.Runtime;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;

// These names and signatures form the external contract used by the optional
// SoundPack assembly. The playable models remain registered once, in Runtime.
namespace HBRGOSakiMod.Core.Integration
{
    public interface IHbrgoSakiPresentationProvider
    {
        void OnRollResolved(Player player, int roll);
        float? PlayOverclockVoice(string voiceId);
        void StopOverclockVoice();
    }

    public static class HbrgoSakiPresentationBridge
    {
        private static IHbrgoSakiPresentationProvider? sink;
        public static void Register(IHbrgoSakiPresentationProvider provider) =>
            sink = provider ?? throw new ArgumentNullException(nameof(provider));

        // Missing media or a failed provider may never cancel a gameplay action.
        internal static void Send(Action<IHbrgoSakiPresentationProvider> cue)
        {
            if (sink is not { } provider) return;
            try { cue(provider); }
            catch (Exception error)
            {
                sink = null;
                Godot.GD.PushWarning($"[HBRGOSakiMod] SoundPack disabled for this session. {error.Message}");
            }
        }
    }
}

namespace HBRGOSakiMod.Core.Models.Characters
{
    public abstract class HbrgoSaki31O : CustomCharacterModel;
}

namespace HBRGOSakiMod.Core.Models.Relics
{
    public abstract class Ketsu : ElectronicSoldierManual31O;
}

namespace HBRGOSakiMod.Core.Models.Monsters
{
    public abstract class DeathSlug() : WorldMonster("DEATH_SLUG");
    public abstract class RedCrimsonBossMonster() : WorldMonster("RED_CRIMSON_BOSS_MONSTER");
    public abstract class SkullFeather() : WorldMonster("SKULL_FEATHER");
    public abstract class FlatHand() : WorldMonster("FLAT_HAND")
    {
        public int Respawns => CompletedLives;
        public override async Task AfterAddedToRoom()
        {
            await base.AfterAddedToRoom();
            Creature.Died -= OnDied;
            Creature.Died += OnDied;
        }
        public override void BeforeRemovedFromRoom()
        {
            Creature.Died -= OnDied;
            base.BeforeRemovedFromRoom();
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void OnDied(Creature creature)
        {
            if (creature == Creature && Respawns >= 2 && creature.PetOwner == null)
                PresentationCue.DriveEnd();
        }
    }
}
