namespace HBRGOSakiMod.Overdrive;

/// <summary>Serializes the two asynchronous boundaries of one inserted turn.
/// Native end-turn votes can complete during the opening draw, before control
/// returns to any player. Exactly one caller receives permission to flush.</summary>
public sealed class Transition
{
    private enum Stage { Opening, VotedDuringDraw, Active, Closing, Released }
    private Stage phase;
    public bool Playing => phase == Stage.Active;
    public bool Released => phase == Stage.Released;

    public bool DrawComplete()
    {
        if (phase == Stage.Opening) phase = Stage.Active;
        if (phase != Stage.VotedDuringDraw) return false;
        phase = Stage.Closing;
        return true;
    }

    public bool AllReady()
    {
        if (phase == Stage.Opening) phase = Stage.VotedDuringDraw;
        if (!Playing) return false;
        phase = Stage.Closing;
        return true;
    }

    public bool Release()
    {
        if (Released) return false;
        phase = Stage.Released;
        return true;
    }
}
