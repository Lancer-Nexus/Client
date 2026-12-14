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

public sealed class ActDockRequest : NodeTriggerEntry
{
    public override string Name => "Start Dock Request with Object";

    private string lookupSystem = string.Empty;
    private bool lookupSystemInitialized;

    public readonly Act_DockRequest Data;
    public ActDockRequest(MissionAction action): base( NodeColours.Action)
    {
        Data = action is null ? new() : new Act_DockRequest(action);

        Inputs.Add(new NodePin(this, LinkType.Action, PinKind.Input));
    }

    public override void RenderContent(GameDataContext gameData, PopupManager popup, EditorUndoBuffer undoBuffer,
        ref NodePopups nodePopups,
        ref NodeLookups lookups)
    {
        if (Controls.BeginEditorTable("ActDockRequestFields", ImGui.GetContentRegionAvail().X))
        {
            if (!lookupSystemInitialized)
            {
                lookupSystemInitialized = true;
                lookupSystem = gameData.GameData.Items.Systems
                    .FirstOrDefault(system => system.Objects.Any(obj =>
                        obj.Dock is not null &&
                        string.Equals(obj.Nickname, Data.Object, StringComparison.OrdinalIgnoreCase)))
                    ?.Nickname ?? string.Empty;
            }

            var selectedSystem = gameData.GameData.Items.Systems.Get(lookupSystem);
            var dockTargets = selectedSystem?.Objects
                .Where(x => x.Dock is not null)
                .Select(x => x.Nickname)
                .Order()
                .ToArray() ?? Array.Empty<string>();

            nodePopups.StringCombo(
                "System", undoBuffer,
                () => ref lookupSystem,
                gameData.SystemsByName,
                changed =>
                {
                    if (string.Equals(changed, lookupSystem, StringComparison.OrdinalIgnoreCase))
                        return;

                    undoBuffer.Commit(EditorAggregateAction.Create(
                    [
                        EditorPropertyModification<string>.Create(
                            "System", () => ref lookupSystem, changed),
                        EditorPropertyModification<string>.Create(
                            "Object", () => ref Data.Object, string.Empty)
                    ]));
                },
                true);

            ImGui.BeginDisabled(selectedSystem is null);
            nodePopups.StringCombo("Object", undoBuffer, () => ref Data.Object, dockTargets);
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
            TriggerActions.Act_DockRequest,
            BuildEntry()
        );
    }
}
