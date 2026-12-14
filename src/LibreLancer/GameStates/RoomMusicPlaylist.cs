using System;
using System.Collections.Generic;

namespace LibreLancer;

internal sealed class RoomMusicPlaylist(IReadOnlyList<string> tracks, Random random)
{
    private int previousIndex = -1;

    public int NextIndex()
    {
        if (tracks.Count == 0)
            return -1;
        if (tracks.Count == 1)
            return previousIndex = 0;

        if (previousIndex < 0)
            return previousIndex = random.Next(tracks.Count);

        var next = random.Next(tracks.Count - 1);
        if (next >= previousIndex)
            next++;
        return previousIndex = next;
    }
}
