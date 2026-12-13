using System.Numerics;
using ImGuiNET;
using LibreLancer.Data.Ini;
using LibreLancer.Data.Schema.Missions;
using LibreLancer.ImUI;
using LibreLancer.ImUI.NodeEditor;
using LibreLancer.Missions.Conditions;

namespace LancerEdit.GameContent.MissionEditor.NodeTypes.Conditions;

public class CndShipDistanceCircle : NodeTriggerEntry
{
    public override string Name => "On Ship Distance Change (Circle)";

    public Cnd_DistCircle Data;

    public CndShipDistanceCircle(Entry entry): base(NodeColours.Condition)
    {
        Data = entry is null ? new() : new(entry);

    }

    public override void RenderContent(GameDataContext gameData, PopupManager popup, EditorUndoBuffer undoBuffer,
        ref NodePopups nodePopups,
        ref NodeLookups lookups)
    {
        if (Controls.BeginEditorTable("OnShipDistanceCircleFields", ImGui.GetContentRegionAvail().X))
        {
            nodePopups.StringCombo("Source Ship", undoBuffer, () => ref Data.SourceShip, lookups.Ships);
            nodePopups.StringCombo("Dest Object", undoBuffer, () => ref Data.DestObject, lookups.ShipsSolarsAndLabels);

            Controls.EndEditorTable();
        }
    }

    public override void WriteEntry(IniBuilder.IniSectionBuilder sectionBuilder)
    {
        Data.Write(sectionBuilder);
    }

    public override MissionCondition CloneCondition()
    {
        return new MissionCondition(
            TriggerConditions.Cnd_DistCircle,
            BuildEntry()
        );
    }
    public override MissionAction CloneAction() => null;
}
