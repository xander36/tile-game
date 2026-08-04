namespace TileGame.World;

public class WorldObject
{
    public WorldObjectType Type;
    public int Count;
    public bool IsNatural;

    public WorldObject(WorldObjectType type, int count = 0, bool isNatural = false)
    {
        Type = type;
        Count = count;
        IsNatural = isNatural;
    }
}
