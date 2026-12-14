using System;
using System.Text;

namespace LibreLancer.Server;

internal enum NpcTransferJournalDisposition
{
    Missing,
    Snapshot,
    Empty,
    Conflict
}

internal static class NpcTransferJournalContract
{
    private const string EmptyMarker = "LANCER-NEXUS-NPC-TRANSFER-V1:NO-NPCS";

    public static NpcTransferJournalDisposition Resolve(bool hasSnapshot, bool hasEmptyMarker) =>
        (hasSnapshot, hasEmptyMarker) switch
        {
            (false, false) => NpcTransferJournalDisposition.Missing,
            (true, false) => NpcTransferJournalDisposition.Snapshot,
            (false, true) => NpcTransferJournalDisposition.Empty,
            _ => NpcTransferJournalDisposition.Conflict
        };

    public static byte[] EmptyMarkerBytes => Encoding.ASCII.GetBytes(EmptyMarker);

    public static bool IsEmptyMarker(ReadOnlySpan<byte> content) =>
        content.SequenceEqual(Encoding.ASCII.GetBytes(EmptyMarker));
}
