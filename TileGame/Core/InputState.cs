using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace TileGame.Core;

public class InputState
{
    private KeyboardState _current;
    private KeyboardState _previous;
    private MouseState _mouse;

    // scripted: keys from an InputScript in place of the keyboard (and no mouse).
    public void Update(bool windowActive = true, KeyboardState? scripted = null)
    {
        _previous = _current;
        _current = scripted ?? Keyboard.GetState();
        _mouse = windowActive && scripted == null ? Mouse.GetState() : default;
    }

    public bool IsDown(Keys key) => _current.IsKeyDown(key);
    public bool JustPressed(Keys key) => _current.IsKeyDown(key) && !_previous.IsKeyDown(key);

    public Point MousePosition => _mouse.Position;
    public bool LeftMouseDown => _mouse.LeftButton == ButtonState.Pressed;
    public bool RightMouseDown => _mouse.RightButton == ButtonState.Pressed;
}
