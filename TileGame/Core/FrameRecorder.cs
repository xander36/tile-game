using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace TileGame.Core;

// Dev tool: pipes every drawn frame to ffmpeg (NP_RECORD=out.mp4). The game runs at a fixed
// 1/60 s per frame while recording, so the video plays at true speed however slow the machine is.
public sealed class FrameRecorder : IDisposable
{
    private readonly Process _ffmpeg;
    private readonly Stream _stdin;
    private readonly Color[] _pixels;
    private readonly int _w, _h;

    public const int Fps = 60;

    public FrameRecorder(string path, int width, int height)
    {
        _w = width;
        _h = height;
        _pixels = new Color[width * height];
        var psi = new ProcessStartInfo("ffmpeg",
            $"-y -loglevel error -f rawvideo -pix_fmt rgba -s {width}x{height} -r {Fps} -i - " +
            $"-c:v libx264 -preset medium -crf 18 -pix_fmt yuv420p -movflags +faststart \"{path}\"")
        {
            RedirectStandardInput = true,
            UseShellExecute = false,
        };
        _ffmpeg = Process.Start(psi) ?? throw new InvalidOperationException("could not start ffmpeg");
        _stdin = _ffmpeg.StandardInput.BaseStream;
    }

    public void Capture(GraphicsDevice device)
    {
        device.GetBackBufferData(_pixels);
        _stdin.Write(MemoryMarshal.AsBytes(_pixels.AsSpan()));
    }

    public void Dispose()
    {
        _stdin.Close();
        _ffmpeg.WaitForExit();
        _ffmpeg.Dispose();
    }
}
