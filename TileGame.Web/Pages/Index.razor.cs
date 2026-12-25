using Microsoft.JSInterop;
using Microsoft.Xna.Framework;

namespace TileGame.Web.Pages;

public partial class Index
{
    private Game _game;

    protected override void OnAfterRender(bool firstRender)
    {
        base.OnAfterRender(firstRender);
        if (firstRender)
            JsRuntime.InvokeAsync<object>("initRenderJS", DotNetObjectReference.Create(this));
    }

    // Called by the page once per animation frame (wwwroot/index.html).
    [JSInvokable]
    public void TickDotNet()
    {
        if (_game == null)
        {
            _game = new Game1();
            _game.Run();
        }
        _game.Tick();
    }
}
