using System;
using System.Numerics;
using ImGuiNET;
using LibreLancer.Data.Ini;
using LibreLancer.Data.Schema.Missions;
using LibreLancer.ImUI;
using LibreLancer.ImUI.NodeEditor;
using LibreLancer.Missions.Conditions;

namespace LancerEdit.GameContent.MissionEditor.NodeTypes.Conditions;

public class CndShipDistanceVectorLabel : NodeTriggerEntry
{
    public override string Name => "On Ship Distance Change (Label)";

    public Cnd_DistVecLbl Data;
    public CndShipDistanceVectorLabel(Entry entry): base(NodeColours.Condition)
    {
        Data = entry is null ? new() : new(entry);

    }

    public override void RenderContent(GameDataContext gameData, PopupManager popup, EditorUndoBuffer undoBuffer,
        ref NodePopups nodePopups,
        ref NodeLookups lookups)
    {
        if (Controls.BeginEditorTable("OnShipDistanceVectorLabelFields", ImGui.GetContentRegionAvail().X))
        {
            Controls.CheckboxUndo("Any", undoBuffer, () => ref Data.Any);

            Controls.CheckboxUndo("Inside", undoBuffer, () => ref Data.Inside);
            nodePopups.HelpMarker(
                "Whether the source ship should be within (true) the specified distance, or if the condition is " +
                "triggered when the source ship is at least the specified distance away from the destination object.",
                true);

            nodePopups.StringCombo("Label", undoBuffer, () => ref Data.Label, lookups.Labels);
            Controls.InputFloat3Undo("Position", undoBuffer, () => ref Data.Position, "%.0f");
            Controls.InputFloatUndo("Radius", undoBuffer, () => ref Data.Distance);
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
            TriggerConditions.Cnd_DistVecLbl,
            BuildEntry()
        );
    }
    public override MissionAction CloneAction() => null;
}
