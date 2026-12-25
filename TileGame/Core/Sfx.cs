using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.Xna.Framework.Audio;

namespace TileGame.Core;

// Sound effects: named events (Content/sounds/sounds.json) -> CC0 clips, one picked at random.
// Clips are 16-bit mono 44.1 kHz WAVs. With no audio device (headless runs) nothing plays, but
// while recording (NP_RECORD) every sound is also logged against the video clock and mixed into
// a WAV that FrameRecorder muxes into the video, so demo videos carry their sound.
public static class Sfx
{
    private sealed class Clip { public SoundEffect Fx; public float[] Pcm; }
    private sealed class Event { public Clip[] Clips; public float Volume; }

    private static readonly Dictionary<string, Event> Events = new();
    private static readonly Dictionary<string, double> LastPlayed = new();
    private static readonly Random Rng = new(5);
    private static bool _device = true;
    public static bool Muted;

    public const int Rate = 44100;
    // Set while recording: seconds of video so far. Sounds are logged against it for the mix.
    public static Func<double> RecordClock;
    private static readonly List<(double T, float[] Pcm, float Vol)> Log = new();
    private static double _now;                   // for the repeat guard, from RecordClock or the frame clock
    public static void Tick(double gameSeconds) => _now = RecordClock?.Invoke() ?? gameSeconds;

    public static void Load(string dir)
    {
        var path = dir + "/sounds.json";
        if (!GameFiles.Exists(path)) return;
        using var doc = JsonDocument.Parse(GameFiles.ReadAllText(path));
        var cache = new Dictionary<string, Clip>();
        foreach (var e in doc.RootElement.GetProperty("events").EnumerateObject())
        {
            var clips = new List<Clip>();
            foreach (var f in e.Value.GetProperty("files").EnumerateArray().Select(x => x.GetString()))
            {
                if (!cache.TryGetValue(f, out var clip))
                {
                    var file = dir + "/" + f + ".wav";
                    if (!GameFiles.Exists(file)) continue;
                    var bytes = GameFiles.ReadAllBytes(file);
                    clip = new Clip { Pcm = ReadWav(bytes) };
                    if (_device)
                        try { clip.Fx = SoundEffect.FromStream(new MemoryStream(bytes)); }
                        catch (Exception) { _device = false; }      // no audio hardware: stay silent
                    cache[f] = clip;
                }
                clips.Add(clip);
            }
            if (clips.Count > 0)
                Events[e.Name] = new Event { Clips = clips.ToArray(), Volume = (float)e.Value.GetProperty("volume").GetDouble() };
        }
    }

    // volume 0..1 on top of the event's own; pan -1 (left) .. 1 (right). The same event at most
    // once per 50 ms, so a crowd of villagers doesn't stack one sound into a roar.
    public static void Play(string name, float volume = 1f, float pan = 0f)
    {
        if (Muted || volume <= 0.01f || !Events.TryGetValue(name, out var e)) return;
        if (LastPlayed.TryGetValue(name, out var last) && _now - last < 0.05) return;
        LastPlayed[name] = _now;
        var clip = e.Clips[Rng.Next(e.Clips.Length)];
        float v = Math.Clamp(e.Volume * volume, 0f, 1f);
        float pitch = (float)(Rng.NextDouble() * 0.16 - 0.08);          // a little variety
        if (_device && clip.Fx != null)
            try { clip.Fx.Play(v, pitch, Math.Clamp(pan, -1f, 1f)); } catch (Exception) { _device = false; }
        if (RecordClock != null) Log.Add((RecordClock(), clip.Pcm, v));
    }

    // The logged sounds mixed into one 16-bit mono WAV of the given length; false if none.
    public static bool WriteMix(string path, double seconds)
    {
        if (Log.Count == 0) return false;
        var mix = new float[(int)(seconds * Rate) + Rate];
        foreach (var (t, pcm, vol) in Log)
        {
            int at = (int)(t * Rate);
            for (int i = 0; i < pcm.Length && at + i < mix.Length; i++) if (at + i >= 0) mix[at + i] += pcm[i] * vol;
        }
        using var w = new BinaryWriter(File.Create(path));
        int bytes = mix.Length * 2;
        w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(bytes);
        foreach (var s in mix) w.Write((short)Math.Clamp(Math.Tanh(s) * 32767, -32768, 32767));   // soft-clip the loud moments
        return true;
    }

    private static float[] ReadWav(byte[] b)
    {
        int p = 12;
        while (p + 8 <= b.Length)
        {
            int size = BitConverter.ToInt32(b, p + 4);
            if (b[p] == 'd' && b[p + 1] == 'a' && b[p + 2] == 't' && b[p + 3] == 'a')
            {
                var o = new float[Math.Min(size, b.Length - p - 8) / 2];
                for (int i = 0; i < o.Length; i++) o[i] = BitConverter.ToInt16(b, p + 8 + i * 2) / 32768f;
                return o;
            }
            p += 8 + size + (size & 1);
        }
        return Array.Empty<float>();
    }
}
