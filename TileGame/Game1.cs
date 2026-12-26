using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using TileGame.Core;
using TileGame.Entities;
using TileGame.UI;
using TileGame.World;
using TileGame.Dev;

namespace TileGame;

public enum Scene { Dungeon, Overworld }

// One art style: Alexander's ARCRPG look, weathered and shaded (the "blend" art drawn by tools/*_art.py).

public class SceneState
{
    public TileMap Map;
    public Texture2D TileSheet;
    public WorldObjectMap Objects;
    public List<Seeker> Enemies;
    public List<Villager> Villagers = new();
    public Vector2 Spawn;
}

public class Game1 : Game
{
    private const float Scale    = 3f;
    private const int ViewTilesW = 20;
    private const int ViewTilesH = 12;
    private const int WindowW    = (int)(ViewTilesW * TileMap.TileSize * Scale); // 960
    private const int WindowH    = (int)(ViewTilesH * TileMap.TileSize * Scale); // 576

    private const float DeathPause = 1.5f; // seconds of red screen before respawn

    private readonly GraphicsDeviceManager _graphics;
    private SpriteBatch _spriteBatch;

    private readonly InputState _input  = new();
    private readonly Camera     _camera = new();
    private Hud _hud;

    private readonly Dictionary<Scene, SceneState> _scenes = new();
    private Scene _currentScene = Environment.GetEnvironmentVariable("NP_SCENE") == "dungeon" ? Scene.Dungeon : Scene.Overworld;

    private Player _player;

    private Texture2D _dungeonSheet;
    private Texture2D _overworldTilesSheet;
    private Texture2D _oozeSheet;
    private Texture2D _ratSheet;
    private Texture2D _playerSheet;
    private Texture2D _playerLiftingSheet;
    private Texture2D _rockSheet;                    // natural rock as columns of storeys (tools/quarter_art.py rock_columns)
    private Texture2D _doorFit, _windowFit;          // fitted onto a house wall (Houses.Door, WinL/WinR)
    private Texture2D _stairsFlight;                 // laid stairs, a storey a flight (World/Heights.cs)
    private readonly Dictionary<WorldObjectType, Texture2D> _capSheets = new();   // a bare wall's top (<wall>_top)
    private Texture2D _fontSheet;
    private Texture2D _heartFullSheet;
    private Texture2D _heartEmptySheet;
    private IReadOnlyDictionary<WorldObjectType, Texture2D> _worldObjectSprites;

    // The game's one art style (the gritty "blend" set). _objectSprites is the full object set (the
    // drawn art, with the original sprites only where there's none); _styleVariants holds types drawn
    // from several textures, picked per cell so a grove mixes them, and the choice never changes.
    private Texture2D[] _terrainSheets;
    private Texture2D _groundSheet;
    private IReadOnlyDictionary<WorldObjectType, Texture2D> _objectSprites;
    private Dictionary<WorldObjectType, Texture2D[]> _styleVariants;
    private Texture2D _blendDungeonSheet;
    private CharacterLook _look;
    private CharacterLook _villagerLook;

    // NP_POSES=path draws the player in every carry case, facing and walk frame, saves the sheet
    // and exits (checked by tools/check_poses.py: each case must be one connected shape).
    private readonly string _posesPath = Environment.GetEnvironmentVariable("NP_POSES");

    // The overworld: a generated world (World/WorldGen.cs) unless NP_WORLD=map, or a demo, script
    // or the sim needs the hand-made test map (NP_WORLD=gen still generates one for a script). NP_SEED=n fixes the seed; F5 makes a new world.
    // NP_WORLDMAP=out.png renders the whole overworld to one image and exits.
    private int? _worldSeed;
    private GeneratedWorld _world;
    private readonly string _worldMapPath = Environment.GetEnvironmentVariable("NP_WORLDMAP");
    private int ViewW => _worldMapPath != null ? 4096 : WindowW / (int)Scale;
    private int ViewH => _worldMapPath != null ? 4096 : WindowH / (int)Scale;
    private int _paintMaterial = 1;   // index into QuarterTerrain.Materials + 1; keys 1-4 pick it
    private double _time;

    // Screenshot mode for automated checks: NP_SHOT=out.png renders NP_SHOT_FRAMES frames
    // (default 20), saves the window to the PNG and exits. NP_WARP="x,y" starts the player at a cell; NP_SCENE=dungeon starts in the dungeon.
    private readonly string _shotPath = Environment.GetEnvironmentVariable("NP_SHOT");
    private int _shotFrames = int.TryParse(Environment.GetEnvironmentVariable("NP_SHOT_FRAMES"), out var f) ? f : 20;
    private readonly int[] _shotAt = Environment.GetEnvironmentVariable("NP_SHOT_AT")?.Split(',').Select(int.Parse).ToArray();
    private int _frameNo;

    // NP_SCRIPT=path plays inputs from a file (see Core/InputScript.cs); NP_RECORD=out.mp4 records
    // every frame at a fixed 1/60 s step. Both are dev tools for checking visuals.
    // NP_SCRIPT=scratch plays Dev/FromScratch.cs instead: a village built from a bare world.
    private InputScript _script = Environment.GetEnvironmentVariable("NP_SCRIPT") is { Length: > 0 } sp && sp != "scratch" && sp != "play" ? new InputScript(sp) : null;
    // NP_RECORD_EVERY=n keeps one frame in n (a time-lapse at n times speed); NP_FAST=1 runs the
    // same fixed steps with no recording and few draws, to check a long script quickly.
    private readonly int _recordEvery = int.TryParse(Environment.GetEnvironmentVariable("NP_RECORD_EVERY"), out var re) && re > 1 ? re : 1;
    private readonly bool _fast = Environment.GetEnvironmentVariable("NP_FAST") == "1";
    private bool FixedSteps => !string.IsNullOrEmpty(_recordPath) || _fast;
    private long _updateNo;
    private readonly string _recordPath = Environment.GetEnvironmentVariable("NP_RECORD");
    private FrameRecorder _recorder;
    private double _fixedTotal;
    private float _scriptTail = 1.0f;     // seconds kept after the script ends

    private readonly Random _rng = new();

    private float _deathTimer;
    private readonly Goals _goals = new();
    private readonly bool _demoMode = Environment.GetEnvironmentVariable("NP_DEMO") is { Length: > 0 };
    private readonly Effects _effects = new();
    private string _toast;
    private float _toastTime;
    private bool _devInfo = Environment.GetEnvironmentVariable("NP_DEV") == "1";

    public Game1()
    {
        _graphics = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth  = WindowW,
            PreferredBackBufferHeight = WindowH,
        };
        Content.RootDirectory = "Content";
        Window.Title = "No Pockets";
        IsMouseVisible = true;
        Exiting += (_, _) => OnGameExiting();
        if (FixedSteps)
        {
            IsFixedTimeStep = false;          // one update per drawn frame; Update fakes a 1/60 s step
            _graphics.SynchronizeWithVerticalRetrace = false;
        }
    }

    protected override void LoadContent()
    {
        _spriteBatch  = new SpriteBatch(GraphicsDevice);
        GameData.Load();
        _dungeonSheet = Content.Load<Texture2D>("dungeon_tiles");
        _overworldTilesSheet = Content.Load<Texture2D>("overworld_tiles");
        _oozeSheet    = Content.Load<Texture2D>("ooze_sprites");
        _ratSheet     = Content.Load<Texture2D>("grey_rat_sprites");
        _playerSheet  = Content.Load<Texture2D>("human_sprites");
        _playerLiftingSheet = Content.Load<Texture2D>("human_sprites_lifting");
        _fontSheet         = Content.Load<Texture2D>("font_3x5");
        _heartFullSheet    = Content.Load<Texture2D>("hud/heart_full");
        _heartEmptySheet   = Content.Load<Texture2D>("hud/heart_empty");

        _worldObjectSprites = new Dictionary<WorldObjectType, Texture2D>
        {
            [WorldObjectType.Stick]      = Content.Load<Texture2D>("objects/stick"),
            [WorldObjectType.Flint]      = Content.Load<Texture2D>("objects/flint"),
            [WorldObjectType.CrudeAxe]   = Content.Load<Texture2D>("objects/crude_axe"),
            [WorldObjectType.Tree]       = Content.Load<Texture2D>("objects/tree"),
            [WorldObjectType.Stump]      = Content.Load<Texture2D>("objects/stump"),
            [WorldObjectType.Log]        = Content.Load<Texture2D>("objects/log"),
            [WorldObjectType.BoardStack] = Content.Load<Texture2D>("objects/board_stack"),
            [WorldObjectType.Table]      = Content.Load<Texture2D>("objects/table"),
            [WorldObjectType.Boulder]    = Content.Load<Texture2D>("objects/boulder"),
        };
        _rockSheet = Content.Load<Texture2D>("terrain/blend/rock_columns");
        _terrainSheets = Array.ConvertAll(QuarterTerrain.Materials, m => Content.Load<Texture2D>("terrain/blend/" + m.Name.ToLowerInvariant()));
        _groundSheet = Content.Load<Texture2D>("terrain/blend/overworld_tiles");

        // Blend art exists for every type that has a drawn sprite (tools/object_art.py, tech_art.py).
        var blend = new Dictionary<WorldObjectType, Texture2D>(_worldObjectSprites);
        foreach (var type in Enum.GetValues<WorldObjectType>())
        {
            var file = "objects/blend/" + GameData.NameOf(type);
            if (GameFiles.Exists(Content.RootDirectory + "/" + file + ".xnb"))
                blend[type] = Content.Load<Texture2D>(file);
        }
        _objectSprites = blend;
        foreach (var type in Enum.GetValues<WorldObjectType>())
            if (GameData.Info(type).Part == "wall")
                _capSheets[type] = Content.Load<Texture2D>("objects/blend/" + GameData.NameOf(type) + "_top");
        _doorFit = Content.Load<Texture2D>("objects/blend/door_fit");
        _windowFit = Content.Load<Texture2D>("objects/blend/window_fit");
        _stairsFlight = Content.Load<Texture2D>("objects/blend/stairs_flight");
        _styleVariants = new()
        {
            [WorldObjectType.Tree] = new[] { 0, 1, 2, 3 }.Select(i => Content.Load<Texture2D>($"objects/blend/tree_{i}")).ToArray(),
        };
        // Alexander's ARCRPG sheets, textured by tools/arc_texture.py. NP_CHAR=rig swaps in
        // the 16x24 rig character (tools/character_art.py) with its hold poses instead.
        bool rig = Environment.GetEnvironmentVariable("NP_CHAR") == "rig";
        _look = new CharacterLook
        {
            Body = Content.Load<Texture2D>("characters/blend/arc_body"),
            Lifting = Content.Load<Texture2D>("characters/blend/arc_lifting"),
            Rig = rig ? CharacterRig.Load(Content.Load<Texture2D>("characters/blend/player"),
                "Content/characters/blend/player.json") : null,
            HeldTools = new Dictionary<WorldObjectType, Texture2D>
            {
                [WorldObjectType.Stick]    = Content.Load<Texture2D>("objects/blend/held_stick"),
                [WorldObjectType.CrudeAxe] = Content.Load<Texture2D>("objects/blend/held_crude_axe"),
            },
            Carried = new Dictionary<WorldObjectType, Texture2D>
            {
                [WorldObjectType.Log]        = Content.Load<Texture2D>("objects/blend/log_carry"),
                [WorldObjectType.BoardStack] = Content.Load<Texture2D>("objects/blend/board_stack_carry"),
                [WorldObjectType.Boulder]    = Content.Load<Texture2D>("objects/blend/boulder_carry"),
            },
        };
        _villagerLook = new CharacterLook
        {
            Body = Content.Load<Texture2D>("characters/blend/villager_body"),
            Lifting = Content.Load<Texture2D>("characters/blend/villager_lifting"),
            Carried = _look.Carried,
        };
        _blendDungeonSheet = Content.Load<Texture2D>("terrain/blend/dungeon_tiles");

        _hud = new Hud(GraphicsDevice, _heartFullSheet, _heartEmptySheet, _fontSheet);

        var worldEnv = Environment.GetEnvironmentVariable("NP_WORLD");
        bool play = Environment.GetEnvironmentVariable("NP_SCRIPT") == "play";
        bool testMap = worldEnv == "map" || (worldEnv != "gen" && !play
            && new[] { "NP_DEMO", "NP_SCRIPT", "NP_SIM" }.Any(v => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(v))));
        if (!testMap)
            _worldSeed = int.TryParse(Environment.GetEnvironmentVariable("NP_SEED"), out var seed) ? seed : Environment.TickCount & 0xFFFF;

        _scenes[Scene.Dungeon]   = LoadScene(Scene.Dungeon);
        _scenes[Scene.Overworld] = LoadScene(Scene.Overworld);

        _player = new Player(_scenes[_currentScene].Spawn, _playerSheet, _playerLiftingSheet);
        if (Environment.GetEnvironmentVariable("NP_SCRIPT") == "scratch")
        {
            _currentScene = Scene.Overworld;
            _script = new InputScript(new Dev.FromScratch(() => _scenes[Scene.Overworld], _player, () => _time).Run());
        }
        // NP_SCRIPT=play: Dev/Playthrough.cs plays every goal on a generated world.
        if (play)
        {
            _currentScene = Scene.Overworld;
            var bot = new Dev.Playthrough(() => _scenes[Scene.Overworld], _player, () => _time, _goals);
            _script = new InputScript(bot.Run());
            double since = 0;
            _goals.Completed += g =>
            {
                Console.Error.WriteLine($"play: goal {_goals.Index}/{Goals.All.Length} {g.Title} at {_time:0}s (+{_time - since:0}s)");
                since = _time;
            };
        }
        if (_script != null)
        {
            _script.CurrentLabel = () => _player.Current?.Label;
            _script.CurrentHold = () => _player.Current?.Hold == true;
            _script.QLabel = () => _player.QOption?.Label;
            _script.Facing = () => _player.Facing switch { Direction.North => 'N', Direction.South => 'S', Direction.East => 'E', _ => 'W' };
            _script.Describe = () =>
            {
                var (fx, fy) = _player.FacedTile;
                var sc = _scenes[_currentScene];
                return $"({fx},{fy}) [{string.Join(",", sc.Objects.GetAll(fx, fy).Select(o => o.Type))}] solid={sc.Map.IsSolid(fx, fy)} held={_player.HeldType} body={Entity.BodyAt(fx, fy, _player)}";
            };
            // Round anyone in the way if there's a way round; if the only way is through a villager,
            // walk into them (pushing makes them step aside or squeeze past).
            Point? Step(Point from, Point to, bool bodies)
            {
                var scene = _scenes[_currentScene];
                var prev = new Dictionary<Point, Point> { [to] = to };
                var q = new Queue<Point>(new[] { to });
                while (q.Count > 0)
                {
                    var c = q.Dequeue();
                    foreach (var d in new[] { new Point(0, 1), new Point(1, 0), new Point(0, -1), new Point(-1, 0) })
                    {
                        var n = c + d;
                        if (prev.ContainsKey(n)) continue;
                        if (n == from) return c;
                        if (scene.Map.IsSolid(n.X, n.Y) || scene.Objects.IsSolid(n.X, n.Y) || bodies && Entity.BodyAt(n.X, n.Y, _player)) continue;
                        prev[n] = c;
                        q.Enqueue(n);
                    }
                }
                return null;
            }
            _script.PathStep = (from, to) => Step(from, to, true) ?? Step(from, to, false);
        }
        Interactions.Hit += (t, x, y) => _effects.Swing(t, x, y);
        Sfx.Load("Content/sounds");
        if (_recordPath != null) Sfx.RecordClock = () => (_recorder?.Frames ?? 0) / (double)FrameRecorder.Fps;
        Interactions.Performed += PlaySoundFor;
        Interactions.Spawned += (t, n, x, y) => _effects.Gained(t, n, x, y);
        _goals.Completed += g => { _toast = "DONE: " + g.Title; _toastTime = 2.4f; Sfx.Play("goal"); };
        Entity.Bodies = () => _scenes[_currentScene].Villagers.Cast<Entity>().Append(_player);
        Interactions.Occupied = (x, y) => Entity.BodyAt(x, y);
        // Nobody's home packed up from under them.
        Interactions.Busy = (o, at) => o.Type == WorldObjectType.Hut
            && _scenes[_currentScene].Villagers.Any(v => v.Hut == new Point(at.X, at.Y)) ? "SOMEONE LIVES HERE" : null;
        Houses.InUse = () => _scenes[_currentScene].Villagers.Where(v => v.Hut != null).Select(v => v.Hut.Value);
        WorldObjectMap.WaterAt = (x, y) => Interactions.IsWater(_scenes[_currentScene].Map, x, y);
        // Facing a villager, the player can recruit or assign it; those options come first.
        _player.CreatureOptions = p =>
        {
            var (fx, fy) = p.FacedTile;
            var v = _scenes[_currentScene].Villagers.FirstOrDefault(v => v.Tile == new Point(fx, fy));
            return v == null ? Enumerable.Empty<Option>() : v.OptionsFor(p);
        };
        if (Environment.GetEnvironmentVariable("NP_SIM") == "1")
        {
            var sim = LoadScene(Scene.Overworld);
            Environment.Exit(Dev.TechTreeSim.Run(sim.Map, sim.Objects) == 0 ? 0 : 1);
        }

        if (Environment.GetEnvironmentVariable("NP_DEMO") is "village" or "houses" or "build" or "heights")
        {
            _currentScene = Scene.Overworld;
            Dev.DemoVillage.Setup(_scenes[Scene.Overworld], _player,
                at => new Villager(at, _playerSheet, _playerLiftingSheet) { Look = _villagerLook });
            if (Environment.GetEnvironmentVariable("NP_DEMO") is "houses" or "heights") Dev.DemoVillage.Street(_scenes[Scene.Overworld], _player);
            if (Environment.GetEnvironmentVariable("NP_DEMO") == "heights") Dev.DemoVillage.Heights(_scenes[Scene.Overworld], _player);
            if (Environment.GetEnvironmentVariable("NP_DEMO") == "build") Dev.DemoVillage.BuildSite(_scenes[Scene.Overworld], _player);
            _camera.Follow(_player.Position, new Vector2(WindowW / Scale, WindowH / Scale), 1f, MapPixelSize(_scenes[_currentScene]));
        }
        if (Environment.GetEnvironmentVariable("NP_DEMO") == "walls")
        {
            _currentScene = Scene.Overworld;
            Dev.DemoVillage.WallTest(_scenes[Scene.Overworld], _player);
            _camera.Follow(_player.Position, new Vector2(WindowW / Scale, WindowH / Scale), 1f, MapPixelSize(_scenes[_currentScene]));
        }

        Automation.RegisterSpawners(_scenes[Scene.Overworld].Objects);
        Automation.PlayerHeld = () => _player.HeldType;
        Automation.PlayerTile = () => new Point((int)MathF.Round(_player.Position.X / TileMap.TileSize), (int)MathF.Round(_player.Position.Y / TileMap.TileSize));

        var warp = Environment.GetEnvironmentVariable("NP_WARP")?.Split(',');
        if (warp is { Length: 2 } && int.TryParse(warp[0], out var wx) && int.TryParse(warp[1], out var wy))
        {
            var at = new Vector2(wx * TileMap.TileSize, wy * TileMap.TileSize);
            _player.WarpTo(at);
            _player.Settle(_scenes[_currentScene].Map, _scenes[_currentScene].Objects);
            _camera.Follow(at, new Vector2(WindowW / Scale, WindowH / Scale), 1f, MapPixelSize(_scenes[_currentScene]));
        }
    }

    private SceneState LoadScene(Scene scene)
    {
        var directory    = scene == Scene.Dungeon ? "Content/Maps/dungeon_0" : "Content/Maps/overworld_0";
        var defs         = scene == Scene.Dungeon ? MapLoader.DungeonDefs : MapLoader.OverworldDefs;
        var tileSheet    = scene == Scene.Dungeon ? _dungeonSheet : _overworldTilesSheet;
        var spawnEnemies = scene == Scene.Dungeon;

        var (map, spawn, enemySpawns, objectSpawns) = MapLoader.Load(directory, defs);
        if (scene == Scene.Overworld && _worldSeed is { } ws)
        {
            if (_world?.Seed != ws)
            {
                _world = WorldGen.Generate(ws);
                Console.WriteLine($"world {ws} (try {_world.Attempt + 1}): " + string.Join("; ", _world.Notes));
                // NP_WORLDTXT=dir saves it as map text (layer0.txt, layer1.txt), to keep or hand-edit.
                if (Environment.GetEnvironmentVariable("NP_WORLDTXT") is { Length: > 0 } wdir)
                {
                    System.IO.Directory.CreateDirectory(wdir);
                    System.IO.File.WriteAllLines(System.IO.Path.Combine(wdir, "layer0.txt"), _world.Layer0);
                    System.IO.File.WriteAllLines(System.IO.Path.Combine(wdir, "layer1.txt"), _world.Layer1);
                }
            }
            (map, spawn, enemySpawns, objectSpawns) = MapLoader.Load(_world.Layer0, _world.Layer1, defs);
        }

        var objects = new WorldObjectMap();
        foreach (var spawnObj in objectSpawns)
        {
            int tx = (int)(spawnObj.Position.X / TileMap.TileSize);
            int ty = (int)(spawnObj.Position.Y / TileMap.TileSize);
            objects.Place(tx, ty, MakeWorldObject(spawnObj.Type));
        }

        var enemies = new List<Seeker>();
        var villagers = new List<Villager>();
        foreach (var e in enemySpawns.Where(e => e.Type == 'V'))
            villagers.Add(new Villager(e.Position, _playerSheet, _playerLiftingSheet) { Look = _villagerLook });
        if (spawnEnemies)
        {
            foreach (var e in enemySpawns.Where(e => e.Type != 'V'))
            {
                var (sheet, health, speed) = e.Type switch
                {
                    'r' or 'R' => (_ratSheet,  2, 65f),
                    _          => (_oozeSheet, 3, 50f),
                };
                enemies.Add(new Seeker(e.Position, sheet, health, damage: 1, speed, _rng));
            }
        }

        return new SceneState { Map = map, TileSheet = tileSheet, Objects = objects, Enemies = enemies, Villagers = villagers, Spawn = spawn };
    }

    // A new generated overworld: the player starts over at its clearing (villagers stay behind).
    private void NewWorld(int seed)
    {
        _worldSeed = seed;
        _scenes[Scene.Overworld] = LoadScene(Scene.Overworld);
        Automation.RegisterSpawners(_scenes[Scene.Overworld].Objects);
        _currentScene = Scene.Overworld;
        _player.Held = null;
        _player.WarpTo(_scenes[Scene.Overworld].Spawn);
        _player.SetSpawn(_scenes[Scene.Overworld].Spawn);
        _toast = $"WORLD {seed}"; _toastTime = 2f;
    }

    // ------------------------------------------------------------------ sound

    private int _lastHealth = int.MaxValue;

    // What a finished action sounds like, by its verb (and for tool work, what it struck). The
    // player is heard at full volume; villagers fade out over ten tiles, panned to their side.
    private void PlaySoundFor(IActor a, string tag, (int X, int Y) at)
    {
        float dx = at.X * TileMap.TileSize - _player.Position.X, dy = at.Y * TileMap.TileSize - _player.Position.Y;
        float vol = a == _player ? 1f : Math.Clamp(1f - MathF.Sqrt(dx * dx + dy * dy) / (10f * TileMap.TileSize), 0f, 0.7f);
        if (vol <= 0f) return;
        float pan = Math.Clamp(dx / (8f * TileMap.TileSize), -1f, 1f);
        if (tag.StartsWith("SWING:")) tag = tag[6..];
        int c = tag.IndexOf(':');
        string verb = (c < 0 ? tag : tag[..c]).Split(' ')[0], target = c < 0 ? "" : tag[(c + 1)..];
        bool tool = a.Held is { } h && GameData.Info(h.Type).Art == "tool";
        void P(string e) => Sfx.Play(e, vol, pan);
        switch (verb)
        {
            case "CHOP" or "CLEAR" or "GRUB": if (tool) P("swing"); P("hit_wood"); break;
            case "BREAK" or "MINE": if (tool) P("swing"); P("hit_stone"); break;
            case "HUNT": P("swing"); P("hit_soft"); P("beast"); break;
            case "CUT" or "REAP" or "TILL": P("swing"); P("hit_soft"); break;
            case "HARVEST": if (tool) P("swing"); P(tool ? "hit_soft" : "pickup"); break;
            case "STRIKE": P("swing"); P("strike"); break;
            case "PLANT": P("hit_soft"); break;
            case "PICK" or "LIFT" or "TAKE" or "UNLOAD" or "STACK": P("pickup"); break;
            case "DROP" or "PUT" or "DEPOSIT" or "LOAD" or "SET": P("drop"); break;
            case "COMBINE" or "TWIST" or "SWITCH": P("combine"); break;
            case "BUILD" or "PITCH" or "LAY" or "PACK": P("build"); break;
            case "FILL" or "POUR" or "WATER": P("water"); break;
            case "EAT": P("eat"); break;
            case "GIVE" or "ASSIGN" or "OFFER" or "HALTER" or "LEAD" or "UNHITCH" or "HITCH": P("talk"); break;
        }
    }

    private static WorldObject MakeWorldObject(char type) => type switch
    {
        'T' => new WorldObject(WorldObjectType.Tree,  isNatural: true),
        'S' => new WorldObject(WorldObjectType.Stick,  isNatural: true),
        'F' => new WorldObject(WorldObjectType.Flint,  isNatural: true),
        'B' => new WorldObject(WorldObjectType.Boulder, isNatural: true),
        'G' => new WorldObject(WorldObjectType.TallGrass, isNatural: true),
        'E' => new WorldObject(WorldObjectType.Reeds, isNatural: true),
        'Y' => new WorldObject(WorldObjectType.Clay, isNatural: true),
        'O' => new WorldObject(WorldObjectType.Stone, isNatural: true),
        'C' => new WorldObject(WorldObjectType.CopperVein, isNatural: true),
        'N' => new WorldObject(WorldObjectType.TinVein, isNatural: true),
        'K' => new WorldObject(WorldObjectType.WildGrain, isNatural: true),    // wild grain in the meadow
        'A' => new WorldObject(WorldObjectType.CoalSeam, isNatural: true),
        'I' => new WorldObject(WorldObjectType.IronVein, isNatural: true),
        'H' => new WorldObject(WorldObjectType.Beast, isNatural: true),        // the one animal: haltered for packs, hunted for hide and meat
        'Q' => new WorldObject(WorldObjectType.Rockfall, isNatural: true),     // a pass choked with rock: a hammer breaks it
        'Z' => new WorldObject(WorldObjectType.Thicket, isNatural: true),      // a pass choked with brush: an axe clears it
        _   => throw new ArgumentOutOfRangeException(nameof(type)),
    };

    protected override void Update(GameTime gameTime)
    {
        // Esc quits the desktop game; a browser tab has nothing to quit to, and closing it is the way out.
        if (Keyboard.GetState().IsKeyDown(Keys.Escape) && !OperatingSystem.IsBrowser()) Exit();
        if (FixedSteps)
        {
            var step = TimeSpan.FromSeconds(1.0 / FrameRecorder.Fps);
            _fixedTotal += step.TotalSeconds;
            gameTime = new GameTime(TimeSpan.FromSeconds(_fixedTotal), step);
            _updateNo++;
            if (_fast ? _updateNo % 60 != 0 : _updateNo % _recordEvery != 0) SuppressDraw();
        }

        float dt = (float)gameTime.ElapsedGameTime.TotalSeconds;
        KeyboardState? scripted = null;
        if (_script != null)
        {
            var tile = new Point((int)Math.Round(_player.Position.X / TileMap.TileSize), (int)Math.Round(_player.Position.Y / TileMap.TileSize));
            Vector2? nearest = null;
            foreach (var e in _scenes[_currentScene].Enemies)
                if (!e.IsDead && (nearest == null || (e.Position - _player.Position).LengthSquared() < nearest.Value.LengthSquared()))
                    nearest = e.Position - _player.Position;
            Prof.Start("script");
            scripted = _script.Next(dt, tile, _player.IsMoving, nearest);
            Prof.Stop("script");
            if (_script.Finished && (_scriptTail -= dt) <= 0) { Prof.Report(); Exit(); }
        }
        _time += dt;
        Sfx.Tick(_time);
        if (_player.Health < _lastHealth && !_player.IsDead) Sfx.Play("hurt");
        _lastHealth = _player.Health;
        _effects.Update(dt);
        if (_toastTime > 0 && (_toastTime -= dt) <= 0) _toast = null;
        var scene = _scenes[_currentScene];

        if (_player.IsDead)
        {
            _deathTimer += dt;
            if (_deathTimer >= DeathPause)
            {
                _deathTimer = 0f;
                _player.Respawn();
                _scenes[_currentScene] = LoadScene(_currentScene);
            }
        }
        else
        {
            _input.Update(IsActive, scripted);

            if (_input.JustPressed(Keys.F1)) _devInfo = !_devInfo;
            if (_input.JustPressed(Keys.F5) && _worldSeed != null) NewWorld(_worldSeed.Value + 1);
            UpdateTerrainPainting(scene);

            if (_input.JustPressed(Keys.Tab))
            {
                _currentScene = _currentScene == Scene.Dungeon ? Scene.Overworld : Scene.Dungeon;
                scene = _scenes[_currentScene];
                _player.WarpTo(scene.Spawn);
            }

            _player.Update(_input, scene.Map, scene.Enemies, gameTime, scene.Objects);
            Prof.Start("objects"); scene.Objects.Tick(dt); Prof.Stop("objects");
            Prof.Start("machines"); Interactions.TickMachines(scene.Map, scene.Objects, dt); Prof.Stop("machines");
            Prof.Start("automation"); Automation.Tick(scene.Map, scene.Objects, dt); Prof.Stop("automation");

            foreach (var enemy in scene.Enemies)
                enemy.Update(_player, scene.Map, gameTime, scene.Objects);
            Prof.Start("villagers");
            foreach (var v in scene.Villagers)
                v.Think(scene.Map, scene.Objects, _player, gameTime);
            Prof.Stop("villagers");
            Prof.Start("arrivals+goals");
            UpdateArrivals(scene, dt);
            _goals.Update(_player, scene.Objects, dt);
            NoteNewHouses(scene.Objects);
            Prof.Stop("arrivals+goals");
            if (GfxCheck.Frame % 30 == 0) GfxCheck.CheckCrowding(scene.Objects);
            if (GfxCheck.Frame == 1) GfxCheck.CheckMap(scene.Map.Terrain, scene.Objects);

            _camera.Follow(
                _player.Position + new Vector2(TileMap.TileSize / 2f),
                new Vector2(WindowW / Scale, WindowH / Scale),
                dt, MapPixelSize(scene));
        }

        base.Update(gameTime);
    }

    // A free hut draws a wanderer: a few seconds after one stands empty (and no wanderer is about),
    // somebody walks in from the edge of the map and makes for it.
    private float _arrivalClock;
    private const float ArrivalDelay = 6f;

    private void UpdateArrivals(SceneState scene, float dt)
    {
        if (_currentScene != Scene.Overworld || (_arrivalClock += dt) < ArrivalDelay) return;
        var me = new Point((int)MathF.Round(_player.Position.X / TileMap.TileSize), (int)MathF.Round(_player.Position.Y / TileMap.TileSize));
        if (Villager.Arrival(scene.Map, scene.Objects, scene.Villagers, me) is not { } at) { _arrivalClock = 0; return; }
        _arrivalClock = 0;
        scene.Villagers.Add(new Villager(new Vector2(at.X * TileMap.TileSize, at.Y * TileMap.TileSize), _playerSheet, _playerLiftingSheet) { Look = _villagerLook });
        _toast = "A WANDERER IS COMING"; _toastTime = 2.4f; Sfx.Play("talk");
    }

    // Dev tool while the terrain art is being judged: 1-4 pick a material, left mouse paints it,
    // right mouse erases. Walls can't be painted, and solid materials (water) never go under an
    // object, the player or an enemy.
    private void UpdateTerrainPainting(SceneState scene)
    {
        for (int k = 0; k < QuarterTerrain.Materials.Length; k++)
            if (_input.JustPressed(Keys.D1 + k)) _paintMaterial = k + 1;

        if (!_input.LeftMouseDown && !_input.RightMouseDown) return;
        var world = _input.MousePosition.ToVector2() / Scale + _camera.Position;
        int tx = (int)Math.Floor(world.X / TileMap.TileSize), ty = (int)Math.Floor(world.Y / TileMap.TileSize);
        if (scene.Map.IsWall(tx, ty)) return;

        if (_input.RightMouseDown) { scene.Map.Terrain.Set(tx, ty, 0); return; }

        if (QuarterTerrain.Materials[_paintMaterial - 1].IsSolid)
        {
            if (scene.Objects.GetAll(tx, ty).Count > 0) return;
            if (OccupiesCell(_player.Position, tx, ty)) return;
            foreach (var e in _scenes[_currentScene].Enemies) if (!e.IsDead && OccupiesCell(e.Position, tx, ty)) return;
        }
        scene.Map.Terrain.Set(tx, ty, _paintMaterial);
    }

    // An entity mid-step overlaps two cells; either one counts as occupied.
    private static bool OccupiesCell(Vector2 pos, int tx, int ty)
    {
        int x0 = (int)Math.Floor(pos.X / TileMap.TileSize), y0 = (int)Math.Floor(pos.Y / TileMap.TileSize);
        int x1 = (int)Math.Ceiling(pos.X / TileMap.TileSize), y1 = (int)Math.Ceiling(pos.Y / TileMap.TileSize);
        return tx >= x0 && tx <= x1 && ty >= y0 && ty <= y1;
    }

    protected override void Draw(GameTime gameTime)
    {
        _player.Look = _look;
        if (_worldMapPath != null)
        {
            SaveWorldMap(_worldMapPath);
            Exit();
            return;
        }
        if (_posesPath != null)
        {
            SavePoseSheet(_posesPath);
            Exit();
            return;
        }

        GraphicsDevice.Clear(Color.Black);
        var scene = _scenes[_currentScene];

        // World draw (camera-transformed)
        _spriteBatch.Begin(
            samplerState: SamplerState.PointClamp,
            transformMatrix: _camera.GetTransform(Scale));

        var groundSheet = _currentScene == Scene.Overworld ? _groundSheet : _blendDungeonSheet;
        scene.Map.Draw(_spriteBatch, groundSheet, _camera.Position, ViewW, ViewH,
            _terrainSheets, _time, _hud.Pixel);
        scene.Objects.DrawFloor(_spriteBatch, _objectSprites, _camera.Position, ViewW, ViewH, (float)_time);
        scene.Objects.DrawGroundClutter(_spriteBatch, _objectSprites, _camera.Position, ViewW, ViewH);
        DrawHeightShadows(scene);

        DrawBuildGhost(scene);
        DrawYSorted(scene);
        DrawTargetBracket(scene);
        _effects.DrawChips(_spriteBatch, _hud.Pixel);

        _spriteBatch.End();

        // Screen-space UI (no transform)
        _spriteBatch.Begin(samplerState: SamplerState.PointClamp);
        var sprites = _objectSprites;
        Vector2 ToScreen(Vector2 world) => (world - _camera.Position) * Scale;
        var frame = new HudFrame
        {
            Player = _player, Objects = scene.Objects, Map = scene.Map, Sprites = sprites, ScreenW = WindowW, ScreenH = WindowH,
            HeadAnchor = ToScreen(_player.Position + new Vector2(TileMap.TileSize / 2f, -_player.HeadroomAbove(sprites) - 1)),
            FeetAnchor = ToScreen(_player.Position + new Vector2(TileMap.TileSize / 2f, TileMap.TileSize)),
            Goal = _demoMode ? null : _goals.Current, GoalIndex = _goals.Index, GoalCount = Goals.All.Length,
            Toast = _toast, ToastAlpha = Math.Clamp(_toastTime / 0.4f, 0, 1),
            Caption = _script?.Caption,
            Hint = _player.Current == null && !_player.IsMoving && !_player.Raised && !_player.Indoors(scene.Objects) ? Interactions.Hint(_player, scene.Map, scene.Objects) : null,
            Dead = _player.IsDead, DeathAlpha = Math.Min(1f, _deathTimer / 0.3f),
            DevLine = _devInfo ? (_worldSeed is { } sd ? $"WORLD {sd}  F5 NEW  " : "") + $"1-{QuarterTerrain.Materials.Length} PAINT {QuarterTerrain.Materials[_paintMaterial - 1].Name}  F1 HIDE" : null,
        };
        // Tags only for villagers near you, so a busy village doesn't bury the screen in labels.
        foreach (var v in scene.Villagers)
            if (Vector2.Distance(v.Position, _player.Position) < 6 * TileMap.TileSize)
                frame.Tags.Add((ToScreen(v.Position + new Vector2(TileMap.TileSize / 2f, -v.HeadroomAbove(sprites) - 1)), v.Status));
        foreach (var (w, text, alpha) in _effects.Pops())
            frame.Floats.Add((ToScreen(w), text, alpha));
        _hud.Draw(_spriteBatch, frame);
        GfxCheck.CheckUi(_hud.Rects, WindowW, WindowH);
        GfxCheck.Frame++;

        _spriteBatch.End();

        base.Draw(gameTime);

        if (!string.IsNullOrEmpty(_recordPath))
        {
            _recorder ??= new FrameRecorder(_recordPath, GraphicsDevice.PresentationParameters.BackBufferWidth, GraphicsDevice.PresentationParameters.BackBufferHeight);
            _recorder.Capture(GraphicsDevice);
        }

        if (_shotPath != null && _shotAt != null)
        {
            // NP_SHOT_AT=60,120,...: one screenshot at each frame (NP_SHOT-<frame>.png), exit after the last.
            _frameNo++;
            if (_shotAt.Contains(_frameNo)) SaveScreenshot(_shotPath.Replace(".png", $"-{_frameNo}.png"));
            if (_frameNo >= _shotAt.Max()) Exit();
        }
        else if (_shotPath != null && --_shotFrames <= 0) { SaveScreenshot(_shotPath); Exit(); }
    }

    // The whole overworld at 1x, as it's drawn in play (ground, floor cover, objects), no UI.
    private void SaveWorldMap(string path)
    {
        var scene = _scenes[Scene.Overworld];
        var size = MapPixelSize(scene);
        var keep = _camera.Position;
        _camera.Position = Vector2.Zero;
        using var rt = new RenderTarget2D(GraphicsDevice, (int)size.X, (int)size.Y);
        GraphicsDevice.SetRenderTarget(rt);
        GraphicsDevice.Clear(Color.Black);
        _spriteBatch.Begin(samplerState: SamplerState.PointClamp);
        scene.Map.Draw(_spriteBatch, _groundSheet, Vector2.Zero, ViewW, ViewH, _terrainSheets, 0, _hud.Pixel);
        scene.Objects.DrawFloor(_spriteBatch, _objectSprites, Vector2.Zero, ViewW, ViewH, 0f);
        scene.Objects.DrawGroundClutter(_spriteBatch, _objectSprites, Vector2.Zero, ViewW, ViewH);
        DrawHeightShadows(scene);
        var cur = _currentScene; _currentScene = Scene.Overworld;
        DrawYSorted(scene);
        _currentScene = cur;
        _spriteBatch.End();
        GraphicsDevice.SetRenderTarget(null);
        _camera.Position = keep;
        using var fs = System.IO.File.Create(path);
        rt.SaveAsPng(fs, rt.Width, rt.Height);
    }

    private void SavePoseSheet(string path)
    {
        var held = new WorldObjectType?[] { null, WorldObjectType.Stick, WorldObjectType.CrudeAxe, WorldObjectType.Flint,
            WorldObjectType.Log, WorldObjectType.BoardStack, WorldObjectType.Boulder,
            WorldObjectType.StoneAxe, WorldObjectType.BronzeAxe, WorldObjectType.StoneHammer, WorldObjectType.Sickle, WorldObjectType.Hoe,
            WorldObjectType.CopperIngot, WorldObjectType.Kiln, WorldObjectType.Minecart };
        var facings = new[] { Direction.South, Direction.East, Direction.West, Direction.North };
        var steps = new[] { 0, 1, 3 };                 // stand, step A, step B in a 0,1,0,2 cycle
        const int swings = 3;                          // then the three frames of a tool swing
        int per = steps.Length + swings;
        const int cw = 48, ch = 64;
        using var rt = new RenderTarget2D(GraphicsDevice, facings.Length * per * cw, held.Length * ch);
        GraphicsDevice.SetRenderTarget(rt);
        GraphicsDevice.Clear(Color.Transparent);
        _spriteBatch.Begin(samplerState: SamplerState.PointClamp);
        for (int r = 0; r < held.Length; r++)
            for (int c = 0; c < facings.Length * per; c++)
            {
                int k = c % per;
                _player.WarpTo(new Vector2(c * cw + 16, r * ch + 32));
                _player.SetPreviewPose(facings[c / per], k < steps.Length ? steps[k] : 0, held[r], k < steps.Length ? -1 : k - steps.Length);
                _player.Draw(_spriteBatch, _objectSprites);
            }
        _spriteBatch.End();
        GraphicsDevice.SetRenderTarget(null);
        using var fs = System.IO.File.Create(path);
        rt.SaveAsPng(fs, rt.Width, rt.Height);
    }

    // Corner brackets on the tile E would act on, so it's never a guess which thing you'll hit.
    // Warm for hold actions, white otherwise.
    // A big thing's brackets go round all of it.
    private void DrawTargetBracket(SceneState scene)
    {
        if (_player.IsDead) return;
        int n = TileMap.TileSize;
        if (Interactions.BuildSpot(_player, scene.Map, scene.Objects) is { } plan)
        {
            Brackets(Footprint(plan.X, plan.Y, plan.Type), (plan.Why == null ? new Color(236, 196, 104) : new Color(220, 110, 90)) * 0.9f);
            if (plan.Why == null) return;
        }
        if (_player.Current is not { } opt) return;
        var (tx, ty) = _player.FacedTile;
        var rect = new Rectangle(tx * n, ty * n, n, n);
        if (scene.Objects.GetAll(tx, ty).FirstOrDefault(o => o.Info.IsBig) is { } big && scene.Objects.AnchorOf(big) is { } a)
            rect = Footprint(a.X, a.Y, big.Type);
        Brackets(rect, (opt.Hold ? new Color(236, 196, 104) : Color.White) * 0.85f);
    }

    private static Rectangle Footprint(int ax, int ay, WorldObjectType t)
    {
        var i = GameData.Info(t);
        int n = TileMap.TileSize;
        return new Rectangle(ax * n, (ay - i.H + 1) * n, i.W * n, i.H * n);
    }

    private void Brackets(Rectangle r, Color c)
    {
        var px = _hud.Pixel;
        foreach (var (cx, cy, sx, sy) in new[] { (r.X, r.Y, 1, 1), (r.Right - 1, r.Y, -1, 1), (r.X, r.Bottom - 1, 1, -1), (r.Right - 1, r.Bottom - 1, -1, -1) })
        {
            _spriteBatch.Draw(px, new Rectangle(sx > 0 ? cx : cx - 2, cy, 3, 1), c);
            _spriteBatch.Draw(px, new Rectangle(cx, sy > 0 ? cy : cy - 2, 1, 3), c);
        }
    }

    // Holding a kit: where it would go up, shown on the ground before you commit -- the structure
    // itself, see-through, on a tint that's warm when it fits and red when it doesn't.
    private void DrawBuildGhost(SceneState scene)
    {
        if (_player.IsDead || Interactions.BuildSpot(_player, scene.Map, scene.Objects) is not { } plan) return;
        var r = Footprint(plan.X, plan.Y, plan.Type);
        bool ok = plan.Why == null;
        _spriteBatch.Draw(_hud.Pixel, r, (ok ? new Color(236, 196, 104) : new Color(200, 70, 50)) * 0.22f);
        if (!ok || !_objectSprites.TryGetValue(plan.Type, out var tex)) return;
        _spriteBatch.Draw(tex, new Rectangle(r.X + (r.Width - tex.Width) / 2, r.Bottom - tex.Height, tex.Width, tex.Height), Color.White * 0.45f);
    }

    private static Vector2 Direction2(Direction d) => d switch
    {
        Direction.North => new Vector2(0, -1), Direction.South => new Vector2(0, 1), Direction.West => new Vector2(-1, 0), _ => new Vector2(1, 0),
    };

    private static Vector2 MapPixelSize(SceneState s) => new(s.Map.Width * TileMap.TileSize, s.Map.Height * TileMap.TileSize);

    // On the Exiting event rather than an OnExiting override: MonoGame and KNI (the browser build)
    // give that override different signatures, and a lambda fits both events.
    private void OnGameExiting()
    {
        GfxCheck.Report();
        _recorder?.Dispose();
        _recorder = null;
    }

    private void SaveScreenshot(string path)
    {
        int w = GraphicsDevice.PresentationParameters.BackBufferWidth, h = GraphicsDevice.PresentationParameters.BackBufferHeight;
        var data = new Color[w * h];
        GraphicsDevice.GetBackBufferData(data);
        using var tex = new Texture2D(GraphicsDevice, w, h);
        tex.SetData(data);
        using (var fs = System.IO.File.Create(path)) tex.SaveAsPng(fs, w, h);
    }

    // Tall world objects (trees, logs, stacks, tables), enemies, and the player all occlude
    // each other by how far south (down-screen) they are, so they're collected into one sorted
    // pass rather than the player always drawing on top of trees regardless of position.
    // A built column (World/Houses.cs): each storey's face that shows, a door or window half fitted
    // over it, then its roof or bare cap on the row above, all drawn up from the column's own tile.
    // They sort at the column's tile, so they draw over anyone behind it: you walk behind a wall.
    private const int ShellRim = 4;   // a shell's rim, as drawn in <wall>_top.png (tools/house_art.py RIM)
    private void AddColumn(List<(float SortY, Action Draw)> drawables, WorldObjectMap objects, Vector2 pos,
        List<(Rectangle Rect, float Sort, bool IsPlayer)> bodies)
    {
        const int T = TileMap.TileSize;
        int x = (int)(pos.X / T), y = (int)(pos.Y / T);
        float sort = pos.Y + T;
        var steps = new List<Action>();   // one drawable, in order: a shell's floor under its rim
        foreach (var piece in Houses.Pieces(objects, x, y))
        {
            bool top = piece.Look is not (Houses.Look.Face or Houses.Look.Roof);
            if (piece.Look == Houses.Look.Step)
            {
                AddStep(steps, piece, new Point((int)pos.X, (int)pos.Y - piece.Up * T), bodies, sort);
                continue;
            }
            var sheet = top ? _capSheets.GetValueOrDefault(piece.Type) : _objectSprites.GetValueOrDefault(piece.Type);
            if (sheet == null) continue;
            var dest = new Rectangle((int)pos.X, (int)pos.Y - piece.Up * T, T, T);
            var src = new Rectangle(piece.Col * T, piece.Row * T, T, T);
            Rectangle? seam = null;
            switch (piece.Look)
            {
                case Houses.Look.Rim: src.X += 4 * T; break;
                case Houses.Look.Floor: src = new Rectangle(piece.Row == 1 ? 6 * T : 0, 4 * T, T, T); break;
                case Houses.Look.Notch: src = new Rectangle((2 + piece.Col) * T, 4 * T, T, T); break;
                case Houses.Look.Inner:
                {
                    // the top storey of the back wall's inside, hanging from its rim: Col tiles back
                    int faceTop = ShellRim - T * piece.Col;
                    int y0 = Math.Max(0, faceTop), y1 = Math.Min(T, faceTop + T);
                    src = new Rectangle(T, 4 * T + y0 - faceTop, T, y1 - y0);
                    dest = new Rectangle(dest.X, dest.Y + y0, T, y1 - y0);
                    if (faceTop + T <= T) seam = new Rectangle(dest.X, dest.Bottom - 1, T, 1);
                    break;
                }
            }
            Texture2D fit = null; Rectangle fitSrc = default;
            if (piece.Fit == Houses.Door) { fit = _doorFit; fitSrc = new Rectangle(0, 0, T, T); }
            else if (piece.Fit is Houses.WinL or Houses.WinR or Houses.WinS)
            {
                fit = _windowFit;
                fitSrc = new Rectangle(piece.Fit == Houses.WinL ? 0 : piece.Fit == Houses.WinR ? T : 2 * T, 0, T, T);
            }
            bool veil = bodies.Any(b => sort > b.Sort && Rectangle.Intersect(dest, b.Rect) is var o && o.Width * o.Height > 40);
            var tint = veil ? Color.White * 0.55f : Color.White;
            bool shade = piece.Shade;
            steps.Add(() =>
            {
                _spriteBatch.Draw(sheet, dest, src, tint);
                if (seam is { } line)                        // where the inner face meets the floor
                    _spriteBatch.Draw(_hud.Pixel, line, Color.Black * (veil ? 0.25f : 0.5f));
                if (fit != null) _spriteBatch.Draw(fit, dest, fitSrc, tint);
                if (shade) _spriteBatch.Draw(_hud.Pixel, new Rectangle(dest.X, dest.Y, T, 2), Color.Black * (veil ? 0.15f : 0.3f));
            });
        }
        if (steps.Count > 0) drawables.Add((sort, () => { foreach (var step in steps) step(); }));
    }

    // Inside an open room, a part raised above the part in front of it: storey Row's floor seen from
    // above in place of its face (boards, a beam along the front edge), under the bottom of the back
    // wall's inside, and the ends of the side walls where the room ends left or right.
    private void AddStep(List<Action> steps, Houses.Piece piece, Point at, List<(Rectangle Rect, float Sort, bool IsPlayer)> bodies, float sort)
    {
        const int T = TileMap.TileSize;
        var cap = _capSheets.GetValueOrDefault(piece.Type);
        var wall = _objectSprites.GetValueOrDefault(piece.Type);
        if (cap == null || wall == null) return;
        var dest = new Rectangle(at.X, at.Y, T, T);
        bool veil = bodies.Any(b => sort > b.Sort && Rectangle.Intersect(dest, b.Rect) is var o && o.Width * o.Height > 40);
        var tint = veil ? Color.White * 0.55f : Color.White;
        int row = piece.Row == 0 ? T : 0;
        steps.Add(() =>
        {
            _spriteBatch.Draw(cap, dest, new Rectangle(6 * T, 4 * T, T, T), tint);
            if ((piece.Col & 1) != 0)
            {
                _spriteBatch.Draw(cap, new Rectangle(at.X, at.Y, T, ShellRim), new Rectangle(T, 5 * T - ShellRim, T, ShellRim), tint);
                _spriteBatch.Draw(_hud.Pixel, new Rectangle(at.X, at.Y + ShellRim - 1, T, 1), Color.Black * (veil ? 0.25f : 0.5f));
            }
            _spriteBatch.Draw(cap, new Rectangle(at.X, at.Y + T - 3, T, 2), new Rectangle(6 * T, 4 * T, T, 2), tint * 1.2f);
            _spriteBatch.Draw(_hud.Pixel, new Rectangle(at.X, at.Y + T - 1, T, 1), Color.Black * (veil ? 0.3f : 0.6f));
            if ((piece.Col & 2) != 0)
                _spriteBatch.Draw(wall, new Rectangle(at.X, at.Y, ShellRim, T), new Rectangle(0, row, ShellRim, T), tint);
            if ((piece.Col & 4) != 0)
                _spriteBatch.Draw(wall, new Rectangle(at.X + T - ShellRim, at.Y, ShellRim, T), new Rectangle(3 * T - ShellRim, row, ShellRim, T), tint);
        });
    }

    // A flight of stairs, from the foot of its own tile up the face north of it to the top, `top`
    // storeys up: the sheet's two tiles climb one storey, and each more storey repeats its top tile.
    private void AddStairs(List<(float SortY, Action Draw)> drawables, Vector2 pos, int top,
        List<(Rectangle Rect, float Sort, bool IsPlayer)> bodies)
    {
        const int T = TileMap.TileSize;
        float sort = pos.Y + T;
        var whole = new Rectangle((int)pos.X, (int)pos.Y - top * T, T, (top + 1) * T);
        bool veil = bodies.Any(b => sort > b.Sort && Rectangle.Intersect(whole, b.Rect) is var o && o.Width * o.Height > 40);
        var tint = veil ? Color.White * 0.55f : Color.White;
        drawables.Add((sort, () =>
        {
            _spriteBatch.Draw(_stairsFlight, new Rectangle((int)pos.X, (int)pos.Y - T, T, 2 * T), new Rectangle(0, 0, T, 2 * T), tint);
            for (int j = 1; j < top; j++)
                _spriteBatch.Draw(_stairsFlight, new Rectangle((int)pos.X, (int)pos.Y - (j + 1) * T, T, T), new Rectangle(0, 0, T, T), tint);
        }));
    }

    // Inside a house (World/Heights.cs): its roof and the walls nearest you come away. The floor is
    // boards; each wall is cut down to its top at floor level (the rim pieces of <wall>_top.png), open
    // where the door is; the back wall stands its full height, its inside in shade, over a little
    // shadow on the floor.
    private void AddInterior(List<(float SortY, Action Draw)> drawables, WorldObjectMap objects, Houses.House house)
    {
        const int T = TileMap.TileSize;
        bool In(int x, int y) => house.Tiles.Contains((x, y));
        var floor = new List<Action>();
        foreach (var (x, y) in house.Tiles)
        {
            var col = Houses.PieceAt(objects, x, y);
            if (col == null || _capSheets.GetValueOrDefault(col.Storeys[0].Wall) is not { } cap) continue;
            bool door = Houses.IsDoor(objects, x, y);
            bool Open(int dx, int dy) => In(x + dx, y + dy) || (door && dx == 0 && dy == 1);
            int mask = (Open(0, -1) ? Houses.N : 0) | (Open(1, 0) ? Houses.E : 0) | (Open(0, 1) ? Houses.S : 0) | (Open(-1, 0) ? Houses.W : 0);
            var cell = new Rectangle(x * T, y * T, T, T);
            var notches = new List<int>();
            int c = 0;
            foreach (var (dx, dy) in new[] { (1, -1), (1, 1), (-1, 1), (-1, -1) })
            {
                if (Open(dx, 0) && Open(0, dy) && !In(x + dx, y + dy) && !(door && dy == 1)) notches.Add(c);
                c++;
            }
            floor.Add(() =>
            {
                _spriteBatch.Draw(cap, cell, new Rectangle(6 * T, 4 * T, T, T), Color.White);
                if (!Open(0, -1)) _spriteBatch.Draw(_hud.Pixel, new Rectangle(cell.X, cell.Y + ShellRim, T, 3), Color.Black * 0.22f);
                if (!Open(-1, 0)) _spriteBatch.Draw(_hud.Pixel, new Rectangle(cell.X + ShellRim, cell.Y, 2, T), Color.Black * 0.16f);
                foreach (var n in notches) _spriteBatch.Draw(cap, cell, new Rectangle((2 + n) * T, 4 * T, T, T), Color.White);
                _spriteBatch.Draw(cap, cell, new Rectangle(4 * T + mask % 4 * T, mask / 4 * T, T, T), Color.White);
            });
            if (In(x, y - 1)) continue;
            // the back wall: each storey's inside hanging from the rim at its top, down to the floor
            int h = col.Storeys.Count;
            var topCap = _capSheets.GetValueOrDefault(col.Storeys[h - 1].Wall) ?? cap;
            var faces = col.Storeys.Select(st => _capSheets.GetValueOrDefault(st.Wall) ?? cap).ToList();
            bool wallL = In(x - 1, y) && !In(x - 1, y - 1), wallR = In(x + 1, y) && !In(x + 1, y - 1);
            int rim = Houses.S | (wallL ? Houses.W : 0) | (wallR ? Houses.E : 0);
            drawables.Add((y * T + 1, () =>
            {
                for (int k = 0; k < h; k++)
                    _spriteBatch.Draw(faces[k], new Rectangle(x * T, (y - k - 1) * T + ShellRim, T, T), new Rectangle(T, 4 * T, T, T), Color.White);
                _spriteBatch.Draw(_hud.Pixel, new Rectangle(x * T, y * T + ShellRim - 1, T, 1), Color.Black * 0.5f);
                _spriteBatch.Draw(topCap, new Rectangle(x * T, (y - h) * T, T, ShellRim), new Rectangle(4 * T + rim % 4 * T, rim / 4 * T, T, ShellRim), Color.White);
            }));
        }
        drawables.Add((float.MinValue, () => { foreach (var f in floor) f(); }));
    }

    // Natural rock, drawn as columns of storeys the way walls are (World/Heights.cs): each storey of
    // face that shows (the bottom one with its foot), edged where the face beside it doesn't run on,
    // then the top, h rows up, rimmed where it stands above its neighbours. Tiles below the view
    // reach up into it, so the rows looked at run a few past its bottom.
    private void AddRock(List<(float SortY, Action Draw)> drawables, TileMap map, List<(Rectangle Rect, float Sort, bool IsPlayer)> bodies)
    {
        const int T = TileMap.TileSize;
        int x0 = Math.Max(0, (int)(_camera.Position.X / T) - 1), y0 = Math.Max(0, (int)(_camera.Position.Y / T) - 1);
        // Rock just past the map's bottom edge draws its top too, so the mountain runs on off the map.
        int x1 = Math.Min(map.Width, x0 + ViewW / T + 3), y1 = Math.Min(map.Height + Heights.MaxStoreys, y0 + ViewH / T + 3 + Heights.MaxStoreys);
        int Ht(int x, int y) => map.IsRock(x, y) ? map.RockHeight(x, y) : 0;
        bool FaceAt(int x, int y, int k) => k < Ht(x, y) && Ht(x, y + 1) <= k;
        var edge = Color.Black * 0.45f;
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
            {
                int h = Ht(x, y);
                if (h == 0) continue;
                int front = Ht(x, y + 1);
                uint hash = (uint)(x * 73856093 ^ y * 19349663);
                hash ^= hash >> 13;
                float sort = (y + 1) * T;
                var steps = new List<Action>();
                Color Tint(Rectangle dest) =>
                    bodies.Any(b => sort > b.Sort && Rectangle.Intersect(dest, b.Rect) is var o && o.Width * o.Height > 40) ? Color.White * 0.55f : Color.White;
                for (int k = front; k < h; k++)
                {
                    var dest = new Rectangle(x * T, (y - k) * T, T, T);
                    var src = new Rectangle((int)(hash % 2) * 2 * T + (k == 0 ? T : 0), T, T, T);
                    var tint = Tint(dest);
                    bool openL = !FaceAt(x - 1, y, k), openR = !FaceAt(x + 1, y, k), arris = k == h - 1;
                    steps.Add(() =>
                    {
                        _spriteBatch.Draw(_rockSheet, dest, src, tint);
                        if (arris) _spriteBatch.Draw(_hud.Pixel, new Rectangle(dest.X, dest.Y, T, 1), Color.White * (0.18f * tint.A / 255f));
                        if (openL) _spriteBatch.Draw(_hud.Pixel, new Rectangle(dest.X, dest.Y, 1, T), edge);
                        if (openR) _spriteBatch.Draw(_hud.Pixel, new Rectangle(dest.Right - 1, dest.Y, 1, T), edge);
                    });
                }
                if (front <= h)
                {
                    var dest = new Rectangle(x * T, (y - h) * T, T, T);
                    var src = new Rectangle((int)(hash % 3) * T, 0, T, T);
                    float lit = 0.84f + 0.08f * (h - 1);              // higher ground catches more light
                    var tint = Tint(dest);
                    tint = new Color((byte)(tint.R * lit), (byte)(tint.G * lit), (byte)(tint.B * lit), tint.A);
                    bool n = Ht(x, y - 1) < h, w = Ht(x - 1, y) < h, e = Ht(x + 1, y) < h;
                    steps.Add(() =>
                    {
                        _spriteBatch.Draw(_rockSheet, dest, src, tint);
                        if (n) _spriteBatch.Draw(_hud.Pixel, new Rectangle(dest.X, dest.Y, T, 1), edge);
                        if (w) _spriteBatch.Draw(_hud.Pixel, new Rectangle(dest.X, dest.Y, 1, T), edge);
                        if (e) _spriteBatch.Draw(_hud.Pixel, new Rectangle(dest.Right - 1, dest.Y, 1, T), edge);
                    });
                }
                drawables.Add((sort, () => { foreach (var step in steps) step(); }));
            }
    }

    // Everything that stands up casts its shadow on the open ground at its foot (World/Heights.cs).
    private void DrawHeightShadows(SceneState scene)
    {
        const int T = TileMap.TileSize;
        int x0 = Math.Max(0, (int)(_camera.Position.X / T) - 1), y0 = Math.Max(0, (int)(_camera.Position.Y / T) - 1);
        int x1 = Math.Min(scene.Map.Width, x0 + ViewW / T + 3), y1 = Math.Min(scene.Map.Height, y0 + ViewH / T + 3);
        var objects = scene.Objects;
        var map = scene.Map;
        Heights.DrawShadows(_spriteBatch, _hud.Pixel, (x, y) => Math.Max(Houses.CastHeight(objects, x, y), map.IsRock(x, y) ? map.RockHeight(x, y) : 0),
            (x, y) => !scene.Map.IsWall(x, y), x0, y0, x1, y1);
    }

    // A toast the moment a house stands complete: "HOUSE 4x3: ROOM FOR 2".
    private readonly HashSet<Point> _houses = new();
    private WorldObjectMap _housesOf;
    private void NoteNewHouses(WorldObjectMap objects)
    {
        bool first = _housesOf != objects;
        _housesOf = objects;
        var now = Houses.All(objects);
        foreach (var h in now)
            if (_houses.Add(h.Door) && !first)
            {
                _toast = $"{h.Name}: ROOM FOR {h.Room}"; _toastTime = 2.4f;
                Sfx.Play("goal");
            }
        _houses.RemoveWhere(d => !now.Any(h => h.Door == d));
    }

    private void DrawYSorted(SceneState scene)
    {
        var drawables = new List<(float SortY, Action Draw)>();
        // The player's head and body, for seeing through anything tall standing in front of them.
        // Bodies (player and villagers): head and torso, with the row they stand on.
        // Someone up on top of a thing, or inside a house, draws over the tile they stand on.
        var inside = Heights.Inside(scene.Objects, _player.Tile, _player.Lift);
        float playerSort = _player.Position.Y + TileMap.TileSize + (_player.Raised || inside != null ? 0.5f : 0f);
        var bodies = scene.Villagers.Cast<Entity>().Append(_player)
            .Select(b => (Rect: new Rectangle((int)b.DrawAt.X + 3, (int)b.DrawAt.Y - 6, 10, 20),
                Sort: b == _player ? playerSort : b.Position.Y + TileMap.TileSize, IsPlayer: b == _player))
            .ToList();
        if (inside != null) AddInterior(drawables, scene.Objects, inside);

        AddRock(drawables, scene.Map, bodies);
        foreach (var (pos, obj) in scene.Objects.VisibleBlocking(_camera.Position, ViewW, ViewH))
        {
            Texture2D texture;
            if (_styleVariants.TryGetValue(obj.Type, out var variants))
            {
                uint h = (uint)((int)(pos.X / TileMap.TileSize) * 73856093 ^ (int)(pos.Y / TileMap.TileSize) * 19349663);
                texture = variants[(h ^ (h >> 13)) % (uint)variants.Length];
            }
            else if (!_objectSprites.TryGetValue(obj.Type, out texture)) continue;

            // No sprite is ever scaled: draw at the texture's own size, bottom-anchored to the
            // tile's bottom edge. For a normal 16x16 sprite this is identical to filling the
            // tile; a taller sprite (e.g. a pine tree) overhangs upward into the tile above
            // instead of being squashed to fit, and the Y-sort key still keys off the tile's
            // base, so the overhang correctly draws in front of whatever's north of it.
            if (obj.Storeys != null)
            {
                // inside a house, its own walls and roof are cut away (AddInterior)
                if (inside == null || !inside.Tiles.Contains(((int)(pos.X / TileMap.TileSize), (int)(pos.Y / TileMap.TileSize))))
                    AddColumn(drawables, scene.Objects, pos, bodies);
                continue;
            }
            if (obj.Type == WorldObjectType.Stairs
                && Heights.StairsTop(scene.Map, scene.Objects, (int)(pos.X / TileMap.TileSize), (int)(pos.Y / TileMap.TileSize)) is var top and > 0)
            {
                AddStairs(drawables, pos, top, bodies);
                continue;
            }
            var off = obj.DrawOffset;
            int footW = obj.Info.W * TileMap.TileSize;      // a big structure is centred on its whole footprint
            var destRect = new Rectangle(
                (int)(pos.X + off.X) + (footW - texture.Width) / 2, (int)(pos.Y + off.Y) + TileMap.TileSize - texture.Height,
                texture.Width, texture.Height);
            var sprites = _objectSprites;
            // A canopy or stack drawn over the player turns see-through, so you're never lost behind it.
            bool veil = false;
            foreach (var b in bodies)
            {
                var overlap = Rectangle.Intersect(destRect, b.Rect);
                if (pos.Y + TileMap.TileSize <= b.Sort || overlap.Width * overlap.Height <= 40) continue;
                veil = true;
                if (b.IsPlayer) GfxCheck.Note("veiled", obj.Type.ToString(), destRect);
            }
            drawables.Add((pos.Y + TileMap.TileSize, () =>
            {
                // Animals face the way they last walked (sprites are drawn facing west).
                var fx = obj.Info.Faces && obj.Dir == Direction.East ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
                _spriteBatch.Draw(texture, destRect, null, veil ? Color.White * 0.55f : Color.White, 0f, Vector2.Zero, fx, 0f);
                if (obj.Contents.Count > 0) WorldObjectMap.DrawContents(_spriteBatch, sprites, obj, pos + off);
            }));
        }

        // A hitched cart trails on the tile the player last left, sliding along with them.
        if (_player.Hitched is { } cart && _objectSprites.TryGetValue(cart.Type, out var cartTex))
        {
            var behind = _player.Position - Direction2(_player.Facing) * TileMap.TileSize;
            var rect = new Rectangle((int)behind.X, (int)behind.Y + TileMap.TileSize - cartTex.Height, cartTex.Width, cartTex.Height);
            var fx = _player.Facing == Direction.West ? SpriteEffects.None : SpriteEffects.FlipHorizontally;
            var sprites = _objectSprites;
            drawables.Add((behind.Y + TileMap.TileSize, () =>
            {
                _spriteBatch.Draw(cartTex, rect, null, Color.White, 0f, Vector2.Zero, fx, 0f);
                WorldObjectMap.DrawContents(_spriteBatch, sprites, cart, behind);
            }));
        }

        foreach (var enemy in scene.Enemies)
        {
            if (enemy.IsDead) continue;
            drawables.Add((enemy.Position.Y + TileMap.TileSize, () => enemy.Draw(_spriteBatch)));
        }

        drawables.Add((playerSort, () => _player.Draw(_spriteBatch, _objectSprites)));
        foreach (var v in scene.Villagers)
            drawables.Add((v.Position.Y + TileMap.TileSize, () => v.Draw(_spriteBatch, _objectSprites)));

        drawables.Sort((a, b) => a.SortY.CompareTo(b.SortY));
        foreach (var (_, draw) in drawables) draw();
    }
}
