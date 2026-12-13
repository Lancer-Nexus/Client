using System;
using System.Linq;
using ImGuiNET;
using LibreLancer.Data.GameData.World;
using LibreLancer.Data.Ini;
using LibreLancer.Data.Schema.Missions;
using LibreLancer.Data.Schema.Solar;
using LibreLancer.ImUI;
using LibreLancer.ImUI.NodeEditor;
using LibreLancer.Missions;
using LibreLancer.Missions.Actions;

namespace LancerEdit.GameContent.MissionEditor.NodeTypes.Actions;

public sealed class ActDisableTradelane : NodeTriggerEntry
{
    public override string Name => "Disable Tradelane";

    public readonly Act_DisableTradelane Data;

    private bool lookupSystemInitialized;
    private string lookupSystem = string.Empty;
    private static bool IsTradeLaneRing(SystemObject obj) =>
        obj.Archetype?.Type == ArchetypeType.tradelane_ring &&
        obj.Dock?.Kind == DockKinds.Tradelane;

    public ActDisableTradelane(MissionAction action): base( NodeColours.Action)
    {
        Data = action is null ? new() : new Act_DisableTradelane(action);

        Inputs.Add(new NodePin(this, LinkType.Action, PinKind.Input));
    }

    public override void RenderContent(GameDataContext gameData, PopupManager popup, EditorUndoBuffer undoBuffer,
        ref NodePopups nodePopups,
        ref NodeLookups lookups)
    {
        if (Controls.BeginEditorTable("", ImGui.GetContentRegionAvail().X))
        {
            if (!lookupSystemInitialized)
            {
                lookupSystemInitialized = true;
                lookupSystem = gameData.GameData.Items.Systems
                    .FirstOrDefault(system => system.Objects.Any(obj =>
                        IsTradeLaneRing(obj) &&
                        string.Equals(obj.Nickname, Data.Tradelane,
                            StringComparison.OrdinalIgnoreCase)))
                    ?.Nickname ?? string.Empty;
            }

            var selectedSystem = gameData.GameData.Items.Systems.Get(lookupSystem);
            var rings = selectedSystem?.Objects
                .Where(IsTradeLaneRing)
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
                            "Target TL", () => ref Data.Tradelane, string.Empty)
                    ]));
                },
                true);

            ImGui.BeginDisabled(selectedSystem is null);
            nodePopups.StringCombo("Target TL", undoBuffer, () => ref Data.Tradelane, rings,
                changed =>
                {
                    if (string.Equals(changed, Data.Tradelane, StringComparison.OrdinalIgnoreCase))
                        return;

                    undoBuffer.Commit(EditorAggregateAction.Create(
                    [
                        EditorPropertyModification<string>.Create(
                            "Target TL", () => ref Data.Tradelane, changed),
                    ]));
                });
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
            TriggerActions.Act_DisableTradelane,
            BuildEntry()
        );
    }
}
