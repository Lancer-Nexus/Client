using System;
using System.Linq;
using ImGuiNET;
using LibreLancer.Data.Ini;
using LibreLancer.Data.Schema.Missions;
using LibreLancer.ImUI;
using LibreLancer.ImUI.NodeEditor;
using LibreLancer.Missions;
using LibreLancer.Missions.Actions;

namespace LancerEdit.GameContent.MissionEditor.NodeTypes.Actions;

public sealed class ActAddAmbient : NodeTriggerEntry
{
    public override string Name => "Add Ambient";

    public readonly Act_AddAmbient Data;

    private string lookupSystem = string.Empty;
    public ActAddAmbient(MissionAction action): base( NodeColours.Action)
    {
        Data = action is null ? new() : new Act_AddAmbient(action);

        Inputs.Add(new NodePin(this, LinkType.Action, PinKind.Input));
    }

    public override void RenderContent(GameDataContext gameData, PopupManager popup, EditorUndoBuffer undoBuffer,
        ref NodePopups nodePopups,
        ref NodeLookups lookups)
    {
        if (Controls.BeginEditorTable("OnActAddAbianceFields", ImGui.GetContentRegionAvail().X))
        {
            var selectedSystem = gameData.GameData.Items.Systems.Get(lookupSystem);

            var bases = gameData.GameData.Items.Bases
                .Where(x => selectedSystem is not null &&
                            string.Equals(x.System, selectedSystem.Nickname,
                                StringComparison.OrdinalIgnoreCase))
                .Select(x => x.Nickname)
                .Order()
                .ToArray();

            var selectedBase = gameData.GameData.Items.Bases.Get(Data.Base);

            var rooms = selectedBase?.Rooms
                .Select(x => x.Nickname)
                .Order()
                .ToArray() ?? Array.Empty<string>();

            nodePopups.StringCombo("System", undoBuffer, () => ref lookupSystem, gameData.SystemsByName, true);

            ImGui.BeginDisabled(selectedSystem is null);
            nodePopups.StringCombo("Base", undoBuffer, () => ref Data.Base, bases, true);
            ImGui.EndDisabled();

            ImGui.BeginDisabled(selectedBase is null);
            nodePopups.StringCombo("Room", undoBuffer, () => ref Data.Room, rooms, true);
            ImGui.EndDisabled();

            Controls.EndEditorTable();
        }
    }

    public override void WriteEntry(IniBuilder.IniSectionBuilder sectionBuilder)
    {
        Data.Write(sectionBuilder);
    }

    public override MissionCondition CloneCondition() => null;
    public override MissionAction CloneAction()
    {
        return new MissionAction(
            TriggerActions.Act_AddAmbient,
        BuildEntry()
        );
    }
}
