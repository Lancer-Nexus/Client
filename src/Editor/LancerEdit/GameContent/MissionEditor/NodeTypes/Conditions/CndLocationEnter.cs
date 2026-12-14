using System;
using System.Linq;
using ImGuiNET;
using LibreLancer.Data.Ini;
using LibreLancer.Data.Schema.Missions;
using LibreLancer.ImUI;
using LibreLancer.ImUI.NodeEditor;
using LibreLancer.Missions.Conditions;

namespace LancerEdit.GameContent.MissionEditor.NodeTypes.Conditions;

public class CndLocationEnter : NodeTriggerEntry
{
    public override string Name => "On Location Enter";

    public Cnd_LocEnter Data;
    public CndLocationEnter(Entry entry): base(NodeColours.Condition)
    {
        Data = entry is null ? new() : new(entry);

    }

    public override void RenderContent(GameDataContext gameData, PopupManager popup, EditorUndoBuffer undoBuffer,
        ref NodePopups nodePopups,
        ref NodeLookups lookups)
    {
        var selectedBase = gameData.GameData.Items.Bases.Get(Data.Base);
        var rooms = selectedBase?.Rooms
            .Select(x => x.Nickname)
            .Order()
            .ToArray() ?? Array.Empty<string>();

        if (Controls.BeginEditorTable("OnLocationEnterFields", ImGui.GetContentRegionAvail().X))
        {
            nodePopups.StringCombo("Base", undoBuffer, () => ref Data.Base, gameData.BasesByName);

            ImGui.BeginDisabled(selectedBase is null);
            nodePopups.StringCombo("Location", undoBuffer, () => ref Data.Room, rooms);
            ImGui.EndDisabled();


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
            TriggerConditions.Cnd_LocEnter,
            BuildEntry()
        );
    }
    public override MissionAction CloneAction() => null;
}
