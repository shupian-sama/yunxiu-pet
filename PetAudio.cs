using System;
using System.Collections.Generic;
using System.IO;
using System.Media;
using System.Windows;

namespace YunxiuPet;

internal enum SoundCue { Pickup, Fall, Land, Hum }

internal sealed class PetAudio : IDisposable
{
    private readonly Dictionary<SoundCue, SoundPlayer> players = new();
    private readonly List<Stream> streams = new();
    private SoundCue? currentCue;
    public bool Muted { get; private set; }

    public PetAudio()
    {
        Load(SoundCue.Pickup, "pickup.wav");
        Load(SoundCue.Fall, "fall.wav");
        Load(SoundCue.Land, "land.wav");
        Load(SoundCue.Hum, "hum.wav");
    }

    private void Load(SoundCue cue, string name)
    {
        var uri = new Uri("pack://application:,,,/Assets/Sounds/" + name);
        var stream = Application.GetResourceStream(uri).Stream;
        streams.Add(stream);
        var player = new SoundPlayer(stream);
        player.Load();
        players.Add(cue, player);
    }

    public void Play(SoundCue cue)
    {
        if (Muted) return;
        Stop();
        players[cue].Play();
        currentCue = cue;
    }

    public void StopHum()
    {
        if (currentCue == SoundCue.Hum) Stop();
    }

    public void ToggleMute()
    {
        Muted = !Muted;
        if (Muted) Stop();
    }

    private void Stop()
    {
        if (currentCue is SoundCue cue)
            players[cue].Stop();
        currentCue = null;
    }

    public void Dispose()
    {
        Stop();
        foreach (var player in players.Values) player.Dispose();
        foreach (var stream in streams) stream.Dispose();
    }
}
