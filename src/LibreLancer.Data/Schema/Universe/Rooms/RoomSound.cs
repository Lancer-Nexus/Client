using System;
using System.Collections.Generic;
using LibreLancer.Data.Ini;

namespace LibreLancer.Data.Schema.Universe.Rooms;

[ParsedSection]
public partial class RoomSound
{
    public string? Music;
    public List<string> MusicTracks = [];
    public bool MusicOneShot;
    [Entry("ambient")]
    public string? Ambient;

    [EntryHandler("music", MinComponents = 1)]
    private void MusicEntry(Entry e)
    {
        foreach (var component in e)
        {
            var value = component.ToString();
            if (value.Equals("oneshot", StringComparison.OrdinalIgnoreCase))
            {
                MusicOneShot = true;
            }
            else if (!string.IsNullOrWhiteSpace(value))
            {
                MusicTracks.Add(value);
            }
        }

        if (Music == null && MusicTracks.Count > 0)
            Music = MusicTracks[0];
    }
}
