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

namespace TileGame;

public enum Scene { Dungeon, Overworld }

// The two art directions being compared: Alexander's flat ARCRPG look, and ARCRPG blended with
// GBA-era rendering (shading ramps, soft outlines). F2 switches between them in game.
public enum ArtStyle { Arc, Blend }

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
    private Texture2D _fontSheet;
    private Texture2D _heartFullSheet;
    private Texture2D _heartEmptySheet;
    private IReadOnlyDictionary<WorldObjectType, Texture2D> _worldObjectSprites;

    private readonly Dictionary<ArtStyle, Texture2D[]> _terrainSheets = new();
    private readonly Dictionary<ArtStyle, Texture2D> _groundSheets = new();
    // Per-style object art. _objectSprites[style] is the full set for that style (blend overrides
    // the originals); _styleVariants holds types drawn from several textures, picked per cell so
    // a grove mixes them, and the choice never changes.
    private readonly Dictionary<ArtStyle, IReadOnlyDictionary<WorldObjectType, Texture2D>> _objectSprites = new();
    private readonly Dictionary<ArtStyle, Dictionary<WorldObjectType, Texture2D[]>> _styleVariants = new();
    private readonly Dictionary<ArtStyle, Texture2D> _dungeonSheets = new();
    private readonly Dictionary<ArtStyle, CharacterLook> _looks = new();
    private CharacterLook _villagerLook;

    // NP_POSES=path draws the player in every carry case, facing and walk frame, saves the sheet
    // and exits (checked by tools/check_poses.py: each case must be one connected shape).
    private readonly string _posesPath = Environment.GetEnvironmentVariable("NP_POSES");
    private ArtStyle _style = Environment.GetEnvironmentVariable("NP_STYLE") == "blend" ? ArtStyle.Blend : ArtStyle.Arc;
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
    private readonly InputScript _script = Environment.GetEnvironmentVariable("NP_SCRIPT") is { Length: > 0 } sp ? new InputScript(sp) : null;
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
        if (!string.IsNullOrEmpty(_recordPath))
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
        foreach (var style in new[] { ArtStyle.Arc, ArtStyle.Blend })
        {
            var dir = style == ArtStyle.Arc ? "terrain/arc/" : "terrain/blend/";
            _terrainSheets[style] = Array.ConvertAll(QuarterTerrain.Materials, m => Content.Load<Texture2D>(dir + m.Name.ToLowerInvariant()));
            _groundSheets[style] = Content.Load<Texture2D>(style == ArtStyle.Arc ? "overworld_tiles" : dir + "overworld_tiles");   // ARC = the original sheet
        }

        // Blend art exists for every type that has a drawn sprite (tools/object_art.py, tech_art.py).
        // ARC keeps Alexander's originals where there are any and borrows the blend art for the rest.
        var blend = new Dictionary<WorldObjectType, Texture2D>(_worldObjectSprites);
        foreach (var type in Enum.GetValues<WorldObjectType>())
        {
            var file = "objects/blend/" + GameData.NameOf(type);
            if (System.IO.File.Exists(System.IO.Path.Combine(AppContext.BaseDirectory, Content.RootDirectory, file + ".xnb")))
                blend[type] = Content.Load<Texture2D>(file);
        }
        _objectSprites[ArtStyle.Blend] = blend;
        var arc = new Dictionary<WorldObjectType, Texture2D>(blend);
        foreach (var (t, tex) in _worldObjectSprites) arc[t] = tex;
        _objectSprites[ArtStyle.Arc] = arc;
        _styleVariants[ArtStyle.Arc] = new();
        _styleVariants[ArtStyle.Blend] = new()
        {
            [WorldObjectType.Tree] = new[] { 0, 1, 2, 3 }.Select(i => Content.Load<Texture2D>($"objects/blend/tree_{i}")).ToArray(),
        };
        _looks[ArtStyle.Arc] = new CharacterLook { Body = _playerSheet, Lifting = _playerLiftingSheet };
        // Blend: Alexander's ARCRPG sheets, textured by tools/arc_texture.py. NP_CHAR=rig swaps in
        // the 16x24 rig character (tools/character_art.py) with its hold poses instead.
        bool rig = Environment.GetEnvironmentVariable("NP_CHAR") == "rig";
        _looks[ArtStyle.Blend] = new CharacterLook
        {
            Body = Content.Load<Texture2D>("characters/blend/arc_body"),
            Lifting = Content.Load<Texture2D>("characters/blend/arc_lifting"),
            Rig = rig ? CharacterRig.Load(Content.Load<Texture2D>("characters/blend/player"),
                System.IO.Path.Combine(AppContext.BaseDirectory, "Content", "characters", "blend", "player.json")) : null,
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
            Carried = _looks[ArtStyle.Blend].Carried,
        };
        _dungeonSheets[ArtStyle.Arc] = _dungeonSheet;
        _dungeonSheets[ArtStyle.Blend] = Content.Load<Texture2D>("terrain/blend/dungeon_tiles");

        _hud = new Hud(GraphicsDevice, _heartFullSheet, _heartEmptySheet, _fontSheet);

        _scenes[Scene.Dungeon]   = LoadScene(Scene.Dungeon);
        _scenes[Scene.Overworld] = LoadScene(Scene.Overworld);

        _player = new Player(_scenes[_currentScene].Spawn, _playerSheet, _playerLiftingSheet);
        if (_script != null)
        {
            _script.CurrentLabel = () => _player.Current?.Label;
            _script.Facing = () => _player.Facing switch { Direction.North => 'N', Direction.South => 'S', Direction.East => 'E', _ => 'W' };
            _script.Describe = () =>
            {
                var (fx, fy) = _player.FacedTile;
                var sc = _scenes[_currentScene];
                return $"({fx},{fy}) [{string.Join(",", sc.Objects.GetAll(fx, fy).Select(o => o.Type))}] solid={sc.Map.IsSolid(fx, fy)} held={_player.HeldType} body={Entity.BodyAt(fx, fy, _player)}";
            };
            _script.PathStep = (from, to) =>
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
                        if (scene.Map.IsSolid(n.X, n.Y) || scene.Objects.IsSolid(n.X, n.Y) || Entity.BodyAt(n.X, n.Y, _player)) continue;
                        prev[n] = c;
                        q.Enqueue(n);
                    }
                }
                return null;
            };
        }
        Interactions.Hit += (t, x, y) => _effects.Swing(t, x, y);
        Interactions.Spawned += (t, n, x, y) => _effects.Gained(t, n, x, y);
        _goals.Completed += g => { _toast = "DONE: " + g.Title; _toastTime = 2.4f; };
        Entity.Bodies = () => _scenes[_currentScene].Villagers.Cast<Entity>().Append(_player);
        Interactions.Occupied = (x, y) => Entity.BodyAt(x, y);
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

        if (Environment.GetEnvironmentVariable("NP_DEMO") == "village")
        {
            _currentScene = Scene.Overworld;
            Dev.DemoVillage.Setup(_scenes[Scene.Overworld], _player,
                at => new Villager(at, _playerSheet, _playerLiftingSheet) { Look = _villagerLook });
            _camera.Follow(_player.Position, new Vector2(WindowW / Scale, WindowH / Scale), 1f, MapPixelSize(_scenes[_currentScene]));
        }

        var warp = Environment.GetEnvironmentVariable("NP_WARP")?.Split(',');
        if (warp is { Length: 2 } && int.TryParse(warp[0], out var wx) && int.TryParse(warp[1], out var wy))
        {
            var at = new Vector2(wx * TileMap.TileSize, wy * TileMap.TileSize);
            _player.WarpTo(at);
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
        _   => throw new ArgumentOutOfRangeException(nameof(type)),
    };

    protected override void Update(GameTime gameTime)
    {
        if (Keyboard.GetState().IsKeyDown(Keys.Escape)) Exit();
        if (!string.IsNullOrEmpty(_recordPath))
        {
            var step = TimeSpan.FromSeconds(1.0 / FrameRecorder.Fps);
            _fixedTotal += step.TotalSeconds;
            gameTime = new GameTime(TimeSpan.FromSeconds(_fixedTotal), step);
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
            scripted = _script.Next(dt, tile, _player.IsMoving, nearest);
            if (_script.Finished && (_scriptTail -= dt) <= 0) Exit();
        }
        _time += dt;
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
            if (_input.JustPressed(Keys.F2))
                _style = _style == ArtStyle.Arc ? ArtStyle.Blend : ArtStyle.Arc;
            UpdateTerrainPainting(scene);

            if (_input.JustPressed(Keys.Tab))
            {
                _currentScene = _currentScene == Scene.Dungeon ? Scene.Overworld : Scene.Dungeon;
                scene = _scenes[_currentScene];
                _player.WarpTo(scene.Spawn);
            }

            _player.Update(_input, scene.Map, scene.Enemies, gameTime, scene.Objects);
            scene.Objects.Tick(dt);
            Interactions.TickMachines(scene.Map, scene.Objects, dt);
            Automation.Tick(scene.Map, scene.Objects, dt);

            foreach (var enemy in scene.Enemies)
                enemy.Update(_player, scene.Map, gameTime, scene.Objects);
            foreach (var v in scene.Villagers)
                v.Think(scene.Map, scene.Objects, _player, gameTime);
            _goals.Update(_player, scene.Objects, dt);
            if (GfxCheck.Frame % 30 == 0) GfxCheck.CheckCrowding(scene.Objects);
            if (GfxCheck.Frame == 1) GfxCheck.CheckMap(scene.Map.Terrain, scene.Objects);

            _camera.Follow(
                _player.Position + new Vector2(TileMap.TileSize / 2f),
                new Vector2(WindowW / Scale, WindowH / Scale),
                dt, MapPixelSize(scene));
        }

        base.Update(gameTime);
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
        _player.Look = _looks[_style];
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

        var groundSheet = _currentScene == Scene.Overworld ? _groundSheets[_style] : _dungeonSheets[_style];
        scene.Map.Draw(_spriteBatch, groundSheet, _camera.Position, WindowW / (int)Scale, WindowH / (int)Scale,
            _terrainSheets[_style], _time);
        scene.Objects.DrawFloor(_spriteBatch, _objectSprites[_style], _camera.Position, WindowW / (int)Scale, WindowH / (int)Scale, (float)_time);
        scene.Objects.DrawGroundClutter(_spriteBatch, _objectSprites[_style], _camera.Position, WindowW / (int)Scale, WindowH / (int)Scale);

        DrawYSorted(scene);
        DrawTargetBracket(scene);
        _effects.DrawChips(_spriteBatch, _hud.Pixel);

        _spriteBatch.End();

        // Screen-space UI (no transform)
        _spriteBatch.Begin(samplerState: SamplerState.PointClamp);
        var sprites = _objectSprites[_style];
        Vector2 ToScreen(Vector2 world) => (world - _camera.Position) * Scale;
        var frame = new HudFrame
        {
            Player = _player, Objects = scene.Objects, Sprites = sprites, ScreenW = WindowW, ScreenH = WindowH,
            HeadAnchor = ToScreen(_player.Position + new Vector2(TileMap.TileSize / 2f, -_player.HeadroomAbove(sprites) - 1)),
            FeetAnchor = ToScreen(_player.Position + new Vector2(TileMap.TileSize / 2f, TileMap.TileSize)),
            Goal = _demoMode ? null : _goals.Current, GoalIndex = _goals.Index, GoalCount = Goals.All.Length,
            Toast = _toast, ToastAlpha = Math.Clamp(_toastTime / 0.4f, 0, 1),
            Caption = _script?.Caption,
            Hint = _player.Current == null ? Interactions.Hint(_player, scene.Map, scene.Objects) : null,
            Dead = _player.IsDead, DeathAlpha = Math.Min(1f, _deathTimer / 0.3f),
            DevLine = _devInfo ? $"F2 STYLE {(_style == ArtStyle.Arc ? "ARC" : "BLEND")}  1-{QuarterTerrain.Materials.Length} PAINT {QuarterTerrain.Materials[_paintMaterial - 1].Name}  F1 HIDE" : null,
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

    private void SavePoseSheet(string path)
    {
        var held = new WorldObjectType?[] { null, WorldObjectType.Stick, WorldObjectType.CrudeAxe, WorldObjectType.Flint,
            WorldObjectType.Log, WorldObjectType.BoardStack, WorldObjectType.Boulder,
            WorldObjectType.StoneAxe, WorldObjectType.BronzeAxe, WorldObjectType.StoneHammer, WorldObjectType.Sickle, WorldObjectType.Hoe,
            WorldObjectType.CopperIngot, WorldObjectType.Kiln, WorldObjectType.Minecart };
        var facings = new[] { Direction.South, Direction.East, Direction.West, Direction.North };
        var steps = new[] { 0, 1, 3 };                 // stand, step A, step B in a 0,1,0,2 cycle
        const int cw = 48, ch = 64;
        using var rt = new RenderTarget2D(GraphicsDevice, facings.Length * steps.Length * cw, held.Length * ch);
        GraphicsDevice.SetRenderTarget(rt);
        GraphicsDevice.Clear(Color.Transparent);
        _spriteBatch.Begin(samplerState: SamplerState.PointClamp);
        for (int r = 0; r < held.Length; r++)
            for (int c = 0; c < facings.Length * steps.Length; c++)
            {
                _player.WarpTo(new Vector2(c * cw + 16, r * ch + 32));
                _player.SetPreviewPose(facings[c / steps.Length], steps[c % steps.Length], held[r]);
                _player.Draw(_spriteBatch, _objectSprites[_style]);
            }
        _spriteBatch.End();
        GraphicsDevice.SetRenderTarget(null);
        using var fs = System.IO.File.Create(path);
        rt.SaveAsPng(fs, rt.Width, rt.Height);
    }

    // Corner brackets on the tile E would act on, so it's never a guess which thing you'll hit.
    // Warm for hold actions, white otherwise.
    private void DrawTargetBracket(SceneState scene)
    {
        if (_player.Current is not { } opt || _player.IsDead) return;
        var (tx, ty) = _player.FacedTile;
        int x = tx * TileMap.TileSize, y = ty * TileMap.TileSize, n = TileMap.TileSize;
        var c = (opt.Hold ? new Color(236, 196, 104) : Color.White) * 0.85f;
        var px = _hud.Pixel;
        foreach (var (cx, cy, sx, sy) in new[] { (x, y, 1, 1), (x + n - 1, y, -1, 1), (x, y + n - 1, 1, -1), (x + n - 1, y + n - 1, -1, -1) })
        {
            _spriteBatch.Draw(px, new Rectangle(sx > 0 ? cx : cx - 2, cy, 3, 1), c);
            _spriteBatch.Draw(px, new Rectangle(cx, sy > 0 ? cy : cy - 2, 1, 3), c);
        }
    }

    private static Vector2 Direction2(Direction d) => d switch
    {
        Direction.North => new Vector2(0, -1), Direction.South => new Vector2(0, 1), Direction.West => new Vector2(-1, 0), _ => new Vector2(1, 0),
    };

    private static Vector2 MapPixelSize(SceneState s) => new(s.Map.Width * TileMap.TileSize, s.Map.Height * TileMap.TileSize);

    protected override void OnExiting(object sender, ExitingEventArgs args)
    {
        GfxCheck.Report();
        _recorder?.Dispose();
        _recorder = null;
        base.OnExiting(sender, args);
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
    private void DrawYSorted(SceneState scene)
    {
        var drawables = new List<(float SortY, Action Draw)>();
        // The player's head and body, for seeing through anything tall standing in front of them.
        // Bodies (player and villagers): head and torso, with the row they stand on.
        var bodies = scene.Villagers.Cast<Entity>().Append(_player)
            .Select(b => (Rect: new Rectangle((int)b.Position.X + 3, (int)b.Position.Y - 6, 10, 20), Sort: b.Position.Y + TileMap.TileSize, IsPlayer: b == _player))
            .ToList();

        foreach (var (pos, obj) in scene.Objects.VisibleBlocking(_camera.Position, WindowW / (int)Scale, WindowH / (int)Scale))
        {
            Texture2D texture;
            if (_styleVariants[_style].TryGetValue(obj.Type, out var variants))
            {
                uint h = (uint)((int)(pos.X / TileMap.TileSize) * 73856093 ^ (int)(pos.Y / TileMap.TileSize) * 19349663);
                texture = variants[(h ^ (h >> 13)) % (uint)variants.Length];
            }
            else if (!_objectSprites[_style].TryGetValue(obj.Type, out texture)) continue;

            // No sprite is ever scaled: draw at the texture's own size, bottom-anchored to the
            // tile's bottom edge. For a normal 16x16 sprite this is identical to filling the
            // tile; a taller sprite (e.g. a pine tree) overhangs upward into the tile above
            // instead of being squashed to fit, and the Y-sort key still keys off the tile's
            // base, so the overhang correctly draws in front of whatever's north of it.
            var off = obj.DrawOffset;
            var destRect = new Rectangle(
                (int)(pos.X + off.X) + (TileMap.TileSize - texture.Width) / 2, (int)(pos.Y + off.Y) + TileMap.TileSize - texture.Height,
                texture.Width, texture.Height);
            var sprites = _objectSprites[_style];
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
                _spriteBatch.Draw(texture, destRect, veil ? Color.White * 0.55f : Color.White);
                if (obj.Contents.Count > 0) WorldObjectMap.DrawContents(_spriteBatch, sprites, obj, pos + off);
            }));
        }

        // A hitched cart trails on the tile the player last left, sliding along with them.
        if (_player.Hitched is { } cart && _objectSprites[_style].TryGetValue(cart.Type, out var cartTex))
        {
            var behind = _player.Position - Direction2(_player.Facing) * TileMap.TileSize;
            var rect = new Rectangle((int)behind.X, (int)behind.Y + TileMap.TileSize - cartTex.Height, cartTex.Width, cartTex.Height);
            var fx = _player.Facing == Direction.West ? SpriteEffects.None : SpriteEffects.FlipHorizontally;
            var sprites = _objectSprites[_style];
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

        drawables.Add((_player.Position.Y + TileMap.TileSize, () => _player.Draw(_spriteBatch, _objectSprites[_style])));
        foreach (var v in scene.Villagers)
            drawables.Add((v.Position.Y + TileMap.TileSize, () => v.Draw(_spriteBatch, _objectSprites[_style])));

        drawables.Sort((a, b) => a.SortY.CompareTo(b.SortY));
        foreach (var (_, draw) in drawables) draw();
    }
}
