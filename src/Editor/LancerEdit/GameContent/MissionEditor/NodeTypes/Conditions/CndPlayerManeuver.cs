using System;
using System.Linq;
using ImGuiNET;
using LibreLancer.Data.Ini;
using LibreLancer.Data.Schema.Missions;
using LibreLancer.ImUI;
using LibreLancer.ImUI.NodeEditor;
using LibreLancer.Missions;
using LibreLancer.Missions.Conditions;

namespace LancerEdit.GameContent.MissionEditor.NodeTypes.Conditions;

public class CndPlayerManeuver : NodeTriggerEntry
{
    public override string Name => "On Player Maneuver";

    public Cnd_PlayerManeuver Data;
    public CndPlayerManeuver(Entry entry): base(NodeColours.Condition)
    {
        Data = entry is null ? new() : new(entry);

    }

    public override void RenderContent(GameDataContext gameData, PopupManager popup, EditorUndoBuffer undoBuffer,
        ref NodePopups nodePopups,
        ref NodeLookups lookups)
    {
        if (Controls.BeginEditorTable("OnPlayerManeuverFields", ImGui.GetContentRegionAvail().X))
        {
            nodePopups.Combo("Maneuver", undoBuffer, () => ref Data.Type, changed =>
            {
                if (changed == Data.Type)
                    return;

                undoBuffer.Commit(EditorAggregateAction.Create(
                [
                    EditorPropertyModification<ManeuverType>.Create(
                        "Maneuver", () => ref Data.Type, changed),
                    EditorPropertyModification<string>.Create(
                        "Target", () => ref Data.Target, string.Empty)
                ]));
            });

            switch (Data.Type)
            {
                case ManeuverType.Formation:
                    var formationTargets = lookups.Ships
                        .Select(x => x.Nickname)
                        .Append("inverse")
                        .ToArray();
                    nodePopups.StringCombo("Target", undoBuffer, () => ref Data.Target, formationTargets);
                    break;
                case ManeuverType.Dock:
                    var dockTargets = lookups.Solars
                        .Select(x => x.Nickname)
                        .Concat(gameData.GameData.Items.Systems
                            .SelectMany(x => x.Objects)
                            .Select(x => x.Nickname))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .Order()
                        .ToArray();
                    nodePopups.StringCombo("Target", undoBuffer, () => ref Data.Target, dockTargets);
                    break;
                default:
                    Controls.InputTextIdUndo("Target", undoBuffer, () => ref Data.Target);
                    break;
            }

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
            TriggerConditions.Cnd_PlayerManeuver,
            BuildEntry()
        );
    }
    public override MissionAction CloneAction() => null;
}
