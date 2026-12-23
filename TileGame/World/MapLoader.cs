using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;

namespace TileGame.World;

public record EnemySpawn(Vector2 Position, char Type);
public record ObjectSpawn(Vector2 Position, char Type);

public static class MapLoader
{
    public static readonly IReadOnlyDictionary<char, TileDefinition> DungeonDefs =
        new Dictionary<char, TileDefinition>
        {
            ['f'] = new(new Rectangle( 0,  0, 16, 16), IsSolid: false),
            ['d'] = new(new Rectangle( 0, 16, 16, 16), IsSolid: true),
            ['D'] = new(new Rectangle(16, 16, 16, 16), IsSolid: true),
        };

    // Same char meanings as DungeonDefs (f=walkable ground, d/D=solid border), pointing at
    // overworld_tiles.png's grass/brick cells instead — map .txt files don't need to change.
    // g/h/i are grass variants built by patching together 8x8 sub-tile pieces at different
    // 2x2 arrangements (see the extraction script that built overworld_tiles.png), so a grass
    // field reads as textured rather than one 16x16 tile obviously stamped over and over.
    public static readonly IReadOnlyDictionary<char, TileDefinition> OverworldDefs =
        new Dictionary<char, TileDefinition>
        {
            ['f'] = new(new Rectangle( 0,  0, 16, 16), IsSolid: false),
            ['g'] = new(new Rectangle(32,  0, 16, 16), IsSolid: false),
            ['h'] = new(new Rectangle(48,  0, 16, 16), IsSolid: false),
            ['i'] = new(new Rectangle(64,  0, 16, 16), IsSolid: false),
            // Same two 8x8 pieces (bright "top" + dark "front"), just recombined: d is all-top
            // (short/flat), D is half-top-half-front (medium, the original brick tile), e is
            // all-front (tall, no visible cap) -- stack these to make a wall read as any height.
            ['d'] = new(new Rectangle( 0, 16, 16, 16), IsSolid: true),
            ['D'] = new(new Rectangle(16, 16, 16, 16), IsSolid: true),
            ['e'] = new(new Rectangle(80, 16, 16, 16), IsSolid: true),
            // Walkable floor tile, NOT a wall: dark brick on top, grass below. Place on the
            // floor row directly in front of a wall so the wall's base/shadow reads as bleeding
            // onto the tile the player stands on, instead of the wall just stopping flat.
            ['j'] = new(new Rectangle(96,  0, 16, 16), IsSolid: false),
            // Natural rock (generated worlds, World/WorldGen.cs): m = the top, M = the face, used
            // where open ground lies directly below. Drawn by tools/quarter_art.py in both styles.
            ['m'] = new(new Rectangle(32, 16, 16, 16), IsSolid: true,
                        Variants: new[] { new Rectangle(32, 16, 16, 16), new Rectangle(64, 16, 16, 16), new Rectangle(80, 0, 16, 16) }),
            ['M'] = new(new Rectangle(48, 16, 16, 16), IsSolid: true),
        };

    private static readonly char[] GrassVariants = { 'f', 'g', 'h', 'i' };

    private static readonly HashSet<char> EnemyChars = new() { 'o', '0', 'r', 'R', 'V' };   // V = a wandering villager
    private static readonly HashSet<char> ObjectChars = new() { 'T', 'S', 'F', 'B', 'G', 'E', 'Y', 'O', 'C', 'N', 'K', 'A', 'I', 'H', 'Q', 'Z' };

    public static (TileMap Map, Vector2 PlayerSpawn, IReadOnlyList<EnemySpawn> Enemies, IReadOnlyList<ObjectSpawn> Objects) Load(
        string directory, IReadOnlyDictionary<char, TileDefinition> defs)
    {
        return Load(File.ReadAllLines(Path.Combine(directory, "layer0.txt")), File.ReadAllLines(Path.Combine(directory, "layer1.txt")), defs);
    }

    // The same from lines in memory (a generated world).
    public static (TileMap Map, Vector2 PlayerSpawn, IReadOnlyList<EnemySpawn> Enemies, IReadOnlyList<ObjectSpawn> Objects) Load(
        string[] l0Lines, string[] l1Lines, IReadOnlyDictionary<char, TileDefinition> defs)
    {

        int height = Math.Min(l0Lines.Length, l1Lines.Length);
        int width  = l0Lines.Concat(l1Lines).Max(l => l.Length);

        var layer0  = new char[height, width];
        var layer1  = new char[height, width];
        var terrain = new QuarterTerrain(width, height);
        var spawn   = Vector2.Zero;
        var enemies = new List<EnemySpawn>();
        var objects = new List<ObjectSpawn>();

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                layer0[y, x] = x < l0Lines[y].Length ? l0Lines[y][x] : '*';

                // Quarter-tile ground materials (p path, s sand, c stone, w water) go on the
                // terrain layer, with grass under them (a variant picked per cell, like the field).
                // Overworld only: the dungeon's own maps use some of the same letters.
                int material = ReferenceEquals(defs, OverworldDefs) ? QuarterTerrain.MaterialForCode(layer0[y, x]) : 0;
                if (material > 0)
                {
                    terrain.Set(x, y, material);
                    layer0[y, x] = GrassVariants[(int)((uint)(x * 73856093 ^ y * 19349663) % GrassVariants.Length)];
                }

                char c = x < l1Lines[y].Length ? l1Lines[y][x] : '*';
                var worldPos = new Vector2(x * TileMap.TileSize, y * TileMap.TileSize);

                if (c == '@')
                {
                    spawn = worldPos;
                    c = '*';
                }
                else if (EnemyChars.Contains(c))
                {
                    enemies.Add(new EnemySpawn(worldPos, c));
                    c = '*';
                }
                else if (ObjectChars.Contains(c))
                {
                    objects.Add(new ObjectSpawn(worldPos, c));
                    c = '*';
                }

                layer1[y, x] = c;
            }
        }

        return (new TileMap(layer0, layer1, defs, terrain), spawn, enemies, objects);
    }
}
