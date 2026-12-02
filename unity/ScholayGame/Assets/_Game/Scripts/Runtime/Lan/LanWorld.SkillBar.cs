namespace ScholayGame
{
    // The skill row itself is drawn by LevelHud for host and guests alike (LanWorld.LocalSeatHud);
    // a click on it arrives here and goes out with the next input frame like a number key.
    public sealed partial class LanWorld
    {
        float hudReceivedAt;
        int hudSlot=-1;
    }
}
