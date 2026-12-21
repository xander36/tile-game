using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using TileGame.Core;
using TileGame.Entities;
using TileGame.UI;
using TileGame.World;

namespace TileGame;

public enum Scene { Dungeon, Overworld }

public class SceneState
{
    public TileMap Map;
    public Texture2D TileSheet;
    public WorldObjectMap Objects;
    public List<Seeker> Enemies;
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
    private Scene _currentScene = Scene.Overworld;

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

    private readonly Random _rng = new();

    private float _deathTimer;

    public Game1()
    {
        _graphics = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth  = WindowW,
            PreferredBackBufferHeight = WindowH,
        };
        Content.RootDirectory = "Content";
        Window.Title = "TileGame";
        IsMouseVisible = true;
    }

    protected override void LoadContent()
    {
        _spriteBatch  = new SpriteBatch(GraphicsDevice);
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
        _hud = new Hud(GraphicsDevice, _heartFullSheet, _heartEmptySheet, _fontSheet);

        _scenes[Scene.Dungeon]   = LoadScene(Scene.Dungeon);
        _scenes[Scene.Overworld] = LoadScene(Scene.Overworld);

        _player = new Player(_scenes[_currentScene].Spawn, _playerSheet, _playerLiftingSheet);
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
            objects.TryPlace(tx, ty, MakeWorldObject(spawnObj.Type));
        }

        var enemies = new List<Seeker>();
        if (spawnEnemies)
        {
            foreach (var e in enemySpawns)
            {
                var (sheet, health, speed) = e.Type switch
                {
                    'r' or 'R' => (_ratSheet,  2, 65f),
                    _          => (_oozeSheet, 3, 50f),
                };
                enemies.Add(new Seeker(e.Position, sheet, health, damage: 1, speed, _rng));
            }
        }

        return new SceneState { Map = map, TileSheet = tileSheet, Objects = objects, Enemies = enemies, Spawn = spawn };
    }

    private static WorldObject MakeWorldObject(char type) => type switch
    {
        'T' => new WorldObject(WorldObjectType.Tree,  isNatural: true),
        'S' => new WorldObject(WorldObjectType.Stick,  isNatural: true),
        'F' => new WorldObject(WorldObjectType.Flint,  isNatural: true),
        'B' => new WorldObject(WorldObjectType.Boulder, isNatural: true),
        _   => throw new ArgumentOutOfRangeException(nameof(type)),
    };

    protected override void Update(GameTime gameTime)
    {
        if (Keyboard.GetState().IsKeyDown(Keys.Escape)) Exit();

        float dt = (float)gameTime.ElapsedGameTime.TotalSeconds;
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
            _input.Update();

            if (_input.JustPressed(Keys.Tab))
            {
                _currentScene = _currentScene == Scene.Dungeon ? Scene.Overworld : Scene.Dungeon;
                scene = _scenes[_currentScene];
                _player.WarpTo(scene.Spawn);
            }

            _player.Update(_input, scene.Map, scene.Enemies, gameTime, scene.Objects);

            foreach (var enemy in scene.Enemies)
                enemy.Update(_player, scene.Map, gameTime, scene.Objects);

            _camera.Follow(
                _player.Position,
                new Vector2(WindowW / Scale, WindowH / Scale),
                dt);
        }

        base.Update(gameTime);
    }

    protected override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(Color.Black);
        var scene = _scenes[_currentScene];

        // World draw (camera-transformed)
        _spriteBatch.Begin(
            samplerState: SamplerState.PointClamp,
            transformMatrix: _camera.GetTransform(Scale));

        scene.Map.Draw(_spriteBatch, scene.TileSheet, _camera.Position, WindowW / (int)Scale, WindowH / (int)Scale);
        scene.Objects.DrawGroundClutter(_spriteBatch, _worldObjectSprites, _camera.Position, WindowW / (int)Scale, WindowH / (int)Scale);

        DrawYSorted(scene);

        _spriteBatch.End();

        // Screen-space UI (no transform)
        _spriteBatch.Begin(samplerState: SamplerState.PointClamp);

        _hud.Draw(_spriteBatch, _player, WindowW, WindowH, scene.Objects);

        if (_player.IsDead)
        {
            float alpha = Math.Min(1f, _deathTimer / 0.3f);
            _hud.DrawDeathOverlay(_spriteBatch, alpha, WindowW, WindowH);
        }

        _spriteBatch.End();

        base.Draw(gameTime);
    }

    // Tall world objects (trees, logs, stacks, tables), enemies, and the player all occlude
    // each other by how far south (down-screen) they are, so they're collected into one sorted
    // pass rather than the player always drawing on top of trees regardless of position.
    private void DrawYSorted(SceneState scene)
    {
        var drawables = new List<(float SortY, Action Draw)>();

        foreach (var (pos, obj) in scene.Objects.VisibleBlocking(_camera.Position, WindowW / (int)Scale, WindowH / (int)Scale))
        {
            if (!_worldObjectSprites.TryGetValue(obj.Type, out var texture)) continue;

            // No sprite is ever scaled: draw at the texture's own size, bottom-anchored to the
            // tile's bottom edge. For a normal 16x16 sprite this is identical to filling the
            // tile; a taller sprite (e.g. a pine tree) overhangs upward into the tile above
            // instead of being squashed to fit, and the Y-sort key still keys off the tile's
            // base, so the overhang correctly draws in front of whatever's north of it.
            var destRect = new Rectangle(
                (int)pos.X, (int)pos.Y + TileMap.TileSize - texture.Height,
                texture.Width, texture.Height);
            drawables.Add((pos.Y + TileMap.TileSize, () => _spriteBatch.Draw(texture, destRect, Color.White)));
        }

        foreach (var enemy in scene.Enemies)
        {
            if (enemy.IsDead) continue;
            drawables.Add((enemy.Position.Y + TileMap.TileSize, () => enemy.Draw(_spriteBatch)));
        }

        drawables.Add((_player.Position.Y + TileMap.TileSize, () => _player.Draw(_spriteBatch, _worldObjectSprites)));

        drawables.Sort((a, b) => a.SortY.CompareTo(b.SortY));
        foreach (var (_, draw) in drawables) draw();
    }
}
