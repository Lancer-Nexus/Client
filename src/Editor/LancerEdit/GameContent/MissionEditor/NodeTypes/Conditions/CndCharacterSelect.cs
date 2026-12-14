using System;
using System.Linq;
using ImGuiNET;
using LibreLancer.Data.Ini;
using LibreLancer.Data.Schema.Missions;
using LibreLancer.ImUI;
using LibreLancer.ImUI.NodeEditor;
using LibreLancer.Missions.Conditions;

namespace LancerEdit.GameContent.MissionEditor.NodeTypes.Conditions;

public class CndCharacterSelect : NodeTriggerEntry
{
    public override string Name => "On Character Select";

    public Cnd_CharSelect Data;
    public CndCharacterSelect(Entry entry): base(NodeColours.Condition)
    {
        Data = entry is null ? new() : new(entry);

    }

    public override void RenderContent(GameDataContext gameData, PopupManager popup, EditorUndoBuffer undoBuffer,
        ref NodePopups nodePopups,
        ref NodeLookups lookups)
    {
        if (Controls.BeginEditorTable(
                "OnCharacterSelectFields",
                ImGui.GetContentRegionAvail().X))
        {
            nodePopups.StringCombo("Base", undoBuffer, () => ref Data.Base, gameData.BasesByName);

            var selectedBase = gameData.GameData.Items.Bases.Get(Data.Base);
            var rooms = selectedBase?.Rooms.Select(x => x.Nickname).Order().ToArray() ?? Array.Empty<string>();
            var selectedRoom = selectedBase?.Rooms.Get(Data.Room);

            if (selectedBase is not null && !string.IsNullOrEmpty(Data.Room) && selectedRoom is null)
            {
                undoBuffer.Set("Location", () => ref Data.Room, string.Empty);
                if (!string.IsNullOrEmpty(Data.Character))
                    undoBuffer.Set("Character", () => ref Data.Character, string.Empty);
            }

            ImGui.BeginDisabled(selectedBase is null);
            nodePopups.StringCombo("Location", undoBuffer, () => ref Data.Room, rooms);
            ImGui.EndDisabled();

            var characters = selectedRoom?.Npcs.Select(x => x.Nickname).Order().ToArray() ?? Array.Empty<string>();
            if (selectedRoom is not null && !string.IsNullOrEmpty(Data.Character) &&
                !selectedRoom.Npcs.Any(x => x.Nickname.Equals(Data.Character, StringComparison.OrdinalIgnoreCase)))
            {
                undoBuffer.Set("Character", () => ref Data.Character, string.Empty);
            }

            ImGui.BeginDisabled(selectedRoom is null);
            nodePopups.StringCombo("Character", undoBuffer, () => ref Data.Character, characters);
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
            TriggerConditions.Cnd_CharSelect,
            BuildEntry()
        );
    }
    public override MissionAction CloneAction() => null;
}
