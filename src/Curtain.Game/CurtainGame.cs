using Curtain.Backend;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Curtain.Game;

// Draws a compiled pattern with MonoGame. Update steps the VM exactly one
// frame, Draw paints whatever bullets the world is holding.
public class CurtainGame : Microsoft.Xna.Framework.Game
{
    // The circle and triangle are drawn into textures at startup, so there is
    // no content pipeline to build.
    private const int DotSize = 32;
    private const int PlayerSize = 18;

    private readonly GraphicsDeviceManager _graphics;
    private readonly BytecodeProgram _bytecode;
    private readonly string _patternName;

    private SpriteBatch _sprites = null!;
    private Texture2D _dot = null!;
    private Texture2D _player = null!;

    private World _world = new World();
    private VirtualMachine _vm = null!;
    private RunResult _result = new RunResult();

    private bool _running;
    private double _restartWait;

    // Drives the side-to-side sweep until the arrow keys take over.
    private double _sweep;
    private bool _manual;

    private bool _restartHeld;
    private bool _reportedErrors;

    public CurtainGame(BytecodeProgram bytecode, string patternName)
    {
        _bytecode = bytecode;
        _patternName = patternName;

        _graphics = new GraphicsDeviceManager(this);
        IsMouseVisible = true;

        // The VM steps 1/60s per frame, which is what MonoGame's fixed
        // timestep gives us, so one step per Update runs at true speed.
        IsFixedTimeStep = true;
        TargetElapsedTime = TimeSpan.FromSeconds(VirtualMachine.FrameSeconds);
    }

    protected override void Initialize()
    {
        _graphics.PreferredBackBufferWidth = (int)_world.Width;
        _graphics.PreferredBackBufferHeight = (int)_world.Height;
        _graphics.ApplyChanges();

        Restart();

        base.Initialize();
    }

    protected override void LoadContent()
    {
        _sprites = new SpriteBatch(GraphicsDevice);
        _dot = MakeCircle(DotSize);
        _player = MakeTriangle(PlayerSize);

        base.LoadContent();
    }

    // Throws away the run and starts the pattern again from the top.
    private void Restart()
    {
        _world = new World();
        _vm = new VirtualMachine(_bytecode, _world);
        _result = _vm.Begin(_patternName, false);

        _running = _result.Errors.Count == 0;
        _restartWait = 0.0;
        _sweep = 0.0;
        _manual = false;
        _reportedErrors = false;
    }

    protected override void Update(GameTime gameTime)
    {
        KeyboardState keys = Keyboard.GetState();

        if (keys.IsKeyDown(Keys.Escape))
        {
            Exit();
        }

        bool restartDown = keys.IsKeyDown(Keys.R);
        if (restartDown && !_restartHeld)
        {
            Restart();
        }
        _restartHeld = restartDown;

        MovePlayer(keys, gameTime);

        if (_running)
        {
            _running = _vm.StepFrame();

            if (!_running)
            {
                _vm.Finish();
            }
        }
        else
        {
            // The pattern is over. Wait a beat and loop, so a demo left running
            // keeps showing the pattern.
            _restartWait = _restartWait + gameTime.ElapsedGameTime.TotalSeconds;

            if (_restartWait > 1.5)
            {
                Restart();
            }
        }

        ReportErrors();
        UpdateTitle();

        base.Update(gameTime);
    }

    // Keeps the player moving so angle_to(player) is visibly live. The arrow
    // keys take over for good as soon as one is pressed.
    private void MovePlayer(KeyboardState keys, GameTime gameTime)
    {
        double seconds = gameTime.ElapsedGameTime.TotalSeconds;
        double dx = 0.0;
        double dy = 0.0;

        if (keys.IsKeyDown(Keys.Left) || keys.IsKeyDown(Keys.A))
        {
            dx = dx - 1.0;
        }

        if (keys.IsKeyDown(Keys.Right) || keys.IsKeyDown(Keys.D))
        {
            dx = dx + 1.0;
        }

        if (keys.IsKeyDown(Keys.Up) || keys.IsKeyDown(Keys.W))
        {
            dy = dy - 1.0;
        }

        if (keys.IsKeyDown(Keys.Down) || keys.IsKeyDown(Keys.S))
        {
            dy = dy + 1.0;
        }

        if (dx != 0.0 || dy != 0.0)
        {
            _manual = true;

            _world.PlayerX = Clamp(_world.PlayerX + dx * 280.0 * seconds, 0.0, _world.Width);
            _world.PlayerY = Clamp(_world.PlayerY + dy * 280.0 * seconds, 0.0, _world.Height);
        }
        else if (!_manual)
        {
            _sweep = _sweep + seconds;

            double swing = Math.Sin(_sweep * 0.8) * (_world.Width * 0.32);
            _world.PlayerX = _world.Width / 2.0 + swing;
        }
    }

    private static double Clamp(double value, double low, double high)
    {
        if (value < low)
        {
            return low;
        }

        if (value > high)
        {
            return high;
        }

        return value;
    }

    // A pattern that blew a guard should say so rather than just stopping.
    private void ReportErrors()
    {
        if (_reportedErrors || _result.Errors.Count == 0)
        {
            return;
        }

        foreach (string message in _result.Errors)
        {
            Console.Error.WriteLine($"error: {message}");
        }

        _reportedErrors = true;
    }

    // There is no font without the content pipeline, so the numbers go in the
    // title bar.
    private void UpdateTitle()
    {
        int alive = _world.CountAlive();
        string state;

        if (_result.Errors.Count > 0)
        {
            state = "stopped: " + _result.Errors[0];
        }
        else if (_running)
        {
            state = "running";
        }
        else
        {
            state = "done";
        }

        Window.Title =
            $"Curtain - {_patternName} - {alive} bullets - {_world.Time:0.0}s - {state}"
            + "   [arrows move, R restart, Esc quit]";
    }

    protected override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(new Color(5, 6, 10));

        _sprites.Begin();

        DrawBoss();

        foreach (Bullet bullet in _world.Bullets)
        {
            if (bullet.IsAlive)
            {
                DrawBullet(bullet);
            }
        }

        DrawPlayer();

        _sprites.End();

        base.Draw(gameTime);
    }

    private void DrawBullet(Bullet bullet)
    {
        Color tint = new Color(bullet.Color.R, bullet.Color.G, bullet.Color.B);
        Vector2 at = new Vector2((float)bullet.X, (float)bullet.Y);
        Vector2 origin = new Vector2(DotSize / 2.0f, DotSize / 2.0f);

        float scale = (float)(bullet.Radius * 2.0 / DotSize);

        // A dim wide copy under the bullet gives it a glow.
        _sprites.Draw(_dot, at, null, tint * 0.3f, 0.0f, origin,
            scale * 2.4f, SpriteEffects.None, 0.0f);

        _sprites.Draw(_dot, at, null, tint, 0.0f, origin,
            scale, SpriteEffects.None, 0.0f);
    }

    // Where pattern-fired bullets come from.
    private void DrawBoss()
    {
        Vector2 at = new Vector2((float)_world.SourceX, (float)_world.SourceY);
        Vector2 origin = new Vector2(DotSize / 2.0f, DotSize / 2.0f);

        _sprites.Draw(_dot, at, null, new Color(43, 50, 69), 0.0f, origin,
            28.0f / DotSize, SpriteEffects.None, 0.0f);
    }

    private void DrawPlayer()
    {
        Vector2 at = new Vector2((float)_world.PlayerX, (float)_world.PlayerY);
        Vector2 origin = new Vector2(PlayerSize / 2.0f, PlayerSize / 2.0f);

        _sprites.Draw(_player, at, null, new Color(94, 234, 212), 0.0f, origin,
            1.0f, SpriteEffects.None, 0.0f);
    }

    // A filled white circle, tinted per bullet when it is drawn.
    private Texture2D MakeCircle(int diameter)
    {
        Texture2D texture = new Texture2D(GraphicsDevice, diameter, diameter);
        Color[] pixels = new Color[diameter * diameter];

        double radius = diameter / 2.0;

        for (int y = 0; y < diameter; y++)
        {
            for (int x = 0; x < diameter; x++)
            {
                double dx = x - radius + 0.5;
                double dy = y - radius + 0.5;
                double distance = Math.Sqrt(dx * dx + dy * dy);

                // Fading the last pixel of the edge keeps it from looking jagged.
                double alpha = Clamp(radius - distance, 0.0, 1.0);

                pixels[y * diameter + x] = Color.White * (float)alpha;
            }
        }

        texture.SetData(pixels);

        return texture;
    }

    // A white triangle pointing up, for the player sprite.
    private Texture2D MakeTriangle(int size)
    {
        Texture2D texture = new Texture2D(GraphicsDevice, size, size);
        Color[] pixels = new Color[size * size];

        double middle = size / 2.0;

        for (int y = 0; y < size; y++)
        {
            // The row is empty at the tip and full width at the base.
            double half = (y + 0.5) / size * middle;

            for (int x = 0; x < size; x++)
            {
                if (x + 0.5 >= middle - half && x + 0.5 <= middle + half)
                {
                    pixels[y * size + x] = Color.White;
                }
            }
        }

        texture.SetData(pixels);

        return texture;
    }
}
