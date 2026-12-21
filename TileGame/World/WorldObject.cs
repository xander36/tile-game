namespace TileGame.World;

public class WorldObject
{
    public WorldObjectType Type;
    public int Count;
    public bool IsNatural;

    // Which 8x8 quadrant(s) of its movement-tile this instance occupies -- assigned by
    // WorldObjectMap.TryPlace, not by callers constructing a WorldObject directly.
    public SubCell Cells;

    public WorldObject(WorldObjectType type, int count = 0, bool isNatural = false)
    {
        Type = type;
        Count = count;
        IsNatural = isNatural;
    }
}
