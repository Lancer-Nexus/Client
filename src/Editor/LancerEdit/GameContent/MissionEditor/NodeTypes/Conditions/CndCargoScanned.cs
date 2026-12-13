using System;
using ImGuiNET;
using LibreLancer.Data.Ini;
using LibreLancer.Data.Schema.Missions;
using LibreLancer.ImUI;
using LibreLancer.ImUI.NodeEditor;
using LibreLancer.Missions.Conditions;

namespace LancerEdit.GameContent.MissionEditor.NodeTypes.Conditions;

public class CndCargoScanned : NodeTriggerEntry
{

    public override string Name => "On Cargo Scanned";

    public Cnd_CargoScanned Data;
    public CndCargoScanned(Entry entry): base(NodeColours.Condition)
    {
        Data = entry is null ? new() : new(entry);

    }

    public override void RenderContent(GameDataContext gameData, PopupManager popup, EditorUndoBuffer undoBuffer,
        ref NodePopups nodePopups,
        ref NodeLookups lookups)
    {

        if (Controls.BeginEditorTable(
                "CargoScannedFields",
                ImGui.GetContentRegionAvail().X))
        {
            nodePopups.StringCombo("Scanning Ship", undoBuffer, () => ref Data.ScanningShip, lookups.ShipsAndSolars);
            nodePopups.StringCombo("Scanned Ship", undoBuffer, () => ref Data.ScanningShip, lookups.ShipsAndSolars);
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
            TriggerConditions.Cnd_CargoScanned,
            BuildEntry()
        );
    }
    public override MissionAction CloneAction() => null;
}
