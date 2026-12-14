using System;
using System.Linq;
using ImGuiNET;
using LibreLancer.Data.Ini;
using LibreLancer.Data.Schema.Missions;
using LibreLancer.ImUI;
using LibreLancer.ImUI.NodeEditor;
using LibreLancer.Missions.Conditions;

namespace LancerEdit.GameContent.MissionEditor.NodeTypes.Conditions;

public class CndInZone : NodeTriggerEntry
{
    public override string Name => "In Zone";

    private Cnd_InZone Data;
    private string lookupSystem = string.Empty;
    private bool lookupSystemInitialized;
    public CndInZone(Entry entry): base(NodeColours.Condition)
    {
        Data = entry is null ? new() : new(entry);
    }

    public override void RenderContent(GameDataContext gameData, PopupManager popup, EditorUndoBuffer undoBuffer,
        ref NodePopups nodePopups,
        ref NodeLookups lookups)
    {
        if (Controls.BeginEditorTable("OnInZoneFields", ImGui.GetContentRegionAvail().X))
        {
            if (!lookupSystemInitialized)
            {
                lookupSystemInitialized = true;
                lookupSystem = gameData.GameData.Items.Systems
                    .FirstOrDefault(system => system.Zones.Any(zone =>
                        string.Equals(zone.Nickname, Data.Zone, StringComparison.OrdinalIgnoreCase)))
                    ?.Nickname ?? string.Empty;
            }

            var selectedSystem = gameData.GameData.Items.Systems.Get(lookupSystem);

            var zones = selectedSystem?.Zones
                .Select(zone => zone.Nickname)
                .Order()
                .ToArray() ?? Array.Empty<string>();

            nodePopups.StringCombo("Ship", undoBuffer, () => ref Data.Ship, lookups.Ships);
            nodePopups.StringCombo("System", undoBuffer, () => ref lookupSystem, gameData.SystemsByName, true);

            ImGui.BeginDisabled(selectedSystem is null);
            nodePopups.StringCombo("Zone", undoBuffer, () => ref Data.Zone, zones);
            ImGui.EndDisabled();

            ImGui.BeginDisabled(string.IsNullOrWhiteSpace(Data.Zone));
            Controls.CheckboxUndo("In Zone", undoBuffer, () => ref Data.InZone);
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
            TriggerConditions.Cnd_InZone,
            BuildEntry()
        );
    }
    public override MissionAction CloneAction() => null;
}
