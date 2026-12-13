using System;
using System.Linq;
using ImGuiNET;
using LibreLancer.Data.Ini;
using LibreLancer.Data.Schema.Missions;
using LibreLancer.ImUI;
using LibreLancer.ImUI.NodeEditor;
using LibreLancer.Missions.Conditions;

namespace LancerEdit.GameContent.MissionEditor.NodeTypes.Conditions;

public class CndRumourHeard : NodeTriggerEntry
{
    public override string Name => "Has Rumour Been Heard";

    public Cnd_RumorHeard Data;
    private string lookupSystem = string.Empty;
    private string lookupBase = string.Empty;
    private string lookupRoom = string.Empty;
    private string lookupNpc = string.Empty;
    private bool lookupInitialized;
    public CndRumourHeard(Entry entry): base(NodeColours.Condition)
    {
        Data = entry is null ? new() : new(entry);

    }

    public override void RenderContent(GameDataContext gameData, PopupManager popup, EditorUndoBuffer undoBuffer,
        ref NodePopups nodePopups,
        ref NodeLookups lookups)
    {
        if (Controls.BeginEditorTable("OnFields", ImGui.GetContentRegionAvail().X))
        {
            ImGui.Text("This node has not been tested in game, and the values may be incorrect.");
            InitializeLookup(gameData);

            var system = gameData.GameData.Items.Systems.Get(lookupSystem);
            var bases = gameData.GameData.Items.Bases
                .Where(x => system is not null && string.Equals(x.System, system.Nickname, StringComparison.OrdinalIgnoreCase))
                .Select(x => x.Nickname)
                .Order()
                .ToArray();
            var selectedBase = gameData.GameData.Items.Bases.Get(lookupBase);
            if (selectedBase is null || system is null ||
                !string.Equals(selectedBase.System, system.Nickname, StringComparison.OrdinalIgnoreCase))
            {
                lookupBase = string.Empty;
                selectedBase = null;
            }

            var rooms = selectedBase?.Rooms.Select(x => x.Nickname).Order().ToArray() ?? Array.Empty<string>();
            var selectedRoom = selectedBase?.Rooms.Get(lookupRoom);
            if (selectedRoom is null)
                lookupRoom = string.Empty;

            var npcs = selectedRoom?.Npcs.Select(x => x.Nickname).Order().ToArray() ?? Array.Empty<string>();
            var selectedNpc = selectedRoom?.Npcs.FirstOrDefault(x =>
                string.Equals(x.Nickname, lookupNpc, StringComparison.OrdinalIgnoreCase));
            if (selectedNpc is null)
                lookupNpc = string.Empty;

            var rumorIds = selectedNpc?.Rumors
                .Where(x => x.Ids != 0)
                .Select(x => x.Ids)
                .Distinct()
                .Order()
                .ToArray() ?? Array.Empty<int>();
            var rumorDisplay = rumorIds
                .Select(x => $"{x}: {gameData.GameData.GetString(x)}")
                .ToArray();

            nodePopups.StringCombo("System", undoBuffer, () => ref lookupSystem, gameData.SystemsByName, true);
            ImGui.BeginDisabled(system is null);
            nodePopups.StringCombo("Base", undoBuffer, () => ref lookupBase, bases, true);
            ImGui.EndDisabled();
            ImGui.BeginDisabled(selectedBase is null);
            nodePopups.StringCombo("Room", undoBuffer, () => ref lookupRoom, rooms, true);
            ImGui.EndDisabled();
            ImGui.BeginDisabled(selectedRoom is null);
            nodePopups.StringCombo("NPC", undoBuffer, () => ref lookupNpc, npcs, true);
            ImGui.EndDisabled();
            ImGui.BeginDisabled(selectedNpc is null);
            if (rumorIds.Length > 0)
                nodePopups.Combo("Rumour Id", undoBuffer, () => ref Data.RumorId, rumorIds, rumorDisplay);
            else
                Controls.InputIntUndo("Rumour Id", undoBuffer, () => ref Data.RumorId);
            ImGui.EndDisabled();
            Controls.CheckboxUndo("Has Heard Rumour", undoBuffer, () => ref Data.HasHeardRumor);


            Controls.EndEditorTable();
        }

    }

    private void InitializeLookup(GameDataContext gameData)
    {
        if (lookupInitialized)
            return;

        lookupInitialized = true;
        if (Data.RumorId == 0)
            return;

        foreach (var system in gameData.GameData.Items.Systems)
        foreach (var @base in gameData.GameData.Items.Bases.Where(x =>
                     string.Equals(x.System, system.Nickname, StringComparison.OrdinalIgnoreCase)))
        foreach (var room in @base.Rooms)
        {
            var npc = room.Npcs.FirstOrDefault(x => x.Rumors.Any(rumor => rumor.Ids == Data.RumorId));
            if (npc is null)
                continue;

            lookupSystem = system.Nickname;
            lookupBase = @base.Nickname;
            lookupRoom = room.Nickname;
            lookupNpc = npc.Nickname;
            return;
        }
    }

    public override void WriteEntry(IniBuilder.IniSectionBuilder sectionBuilder)
    {
        Data.Write(sectionBuilder);
    }

    public override MissionCondition CloneCondition()
    {
        return new MissionCondition(
            TriggerConditions.Cnd_RumorHeard,
            BuildEntry()
        );
    }
    public override MissionAction CloneAction() => null;
}
