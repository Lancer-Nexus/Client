using System;
using ImGuiNET;
using LibreLancer.Data.Ini;
using LibreLancer.Data.Schema.Missions;
using LibreLancer.ImUI;
using LibreLancer.ImUI.NodeEditor;
using LibreLancer.Missions.Conditions;

namespace LancerEdit.GameContent.MissionEditor.NodeTypes.Conditions;

public class CndTetherBreak : NodeTriggerEntry
{
    public override string Name => "On Tether Break";

    public Cnd_TetherBroke Data;
    public CndTetherBreak(Entry entry): base(NodeColours.Condition)
    {
        Data = entry is null ? new() : new(entry);

    }

    public override void RenderContent(GameDataContext gameData, PopupManager popup, EditorUndoBuffer undoBuffer,
        ref NodePopups nodePopups,
        ref NodeLookups lookups)
    {
        if (Controls.BeginEditorTable("OnTetherBreakFields", ImGui.GetContentRegionAvail().X))
        {
            nodePopups.StringCombo("Source Ship", undoBuffer, () => ref Data.SourceShip, lookups.Ships);
            nodePopups.StringCombo("Dest Ship", undoBuffer, () => ref Data.DestShip, lookups.Ships);

            Controls.InputFloatUndo("Distance", undoBuffer, () => ref Data.Distance);
            Controls.InputIntUndo("Count", undoBuffer, () => ref Data.Count, 1, 10, default, new(1, 300));

            Controls.InputFloatUndo("Unknown", undoBuffer, () => ref Data.Unknown);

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
            TriggerConditions.Cnd_TetherBroke,
            BuildEntry()
        );
    }
    public override MissionAction CloneAction() => null;
}
