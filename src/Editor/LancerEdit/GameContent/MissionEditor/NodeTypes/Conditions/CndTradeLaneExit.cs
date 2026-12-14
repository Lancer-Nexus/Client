using System;
using System.Linq;
using ImGuiNET;
using LibreLancer.Data.GameData.World;
using LibreLancer.Data.Ini;
using LibreLancer.Data.Schema.Missions;
using LibreLancer.Data.Schema.Solar;
using LibreLancer.ImUI;
using LibreLancer.ImUI.NodeEditor;
using LibreLancer.Missions.Conditions;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace LancerEdit.GameContent.MissionEditor.NodeTypes.Conditions;

public class CndTradeLaneExit : NodeTriggerEntry
{
    public override string Name => "On TL Exit";

    public Cnd_TLExited Data;

    private bool lookupSystemInitialized;
    private string lookupSystem = string.Empty;

    private static bool IsTradeLaneRing(SystemObject obj) =>
        obj.Archetype?.Type == ArchetypeType.tradelane_ring &&
        obj.Dock?.Kind == DockKinds.Tradelane;

    public CndTradeLaneExit(Entry entry): base(NodeColours.Condition)
    {
        Data = entry is null ? new() : new(entry);
    }

    public override void RenderContent(GameDataContext gameData, PopupManager popup, EditorUndoBuffer undoBuffer,
        ref NodePopups nodePopups,
        ref NodeLookups lookups)
    {
        if (Controls.BeginEditorTable("OnTradeLaneExitFields", ImGui.GetContentRegionAvail().X))
        {
            nodePopups.StringCombo("Source Ship", undoBuffer, () => ref Data.Source, lookups.Ships);
            Controls.TableSeparator();

            if (!lookupSystemInitialized)
            {
                lookupSystemInitialized = true;
                lookupSystem = gameData.GameData.Items.Systems
                    .FirstOrDefault(system => system.Objects.Any(obj =>
                        IsTradeLaneRing(obj) &&
                        string.Equals(obj.Nickname, Data.StartRing,
                            StringComparison.OrdinalIgnoreCase)))
                    ?.Nickname ?? string.Empty;
            }

            var selectedSystem = gameData.GameData.Items.Systems.Get(lookupSystem);
            var rings = selectedSystem?.Objects
                .Where(IsTradeLaneRing)
                .Select(x => x.Nickname)
                .Order()
                .ToArray() ?? Array.Empty<string>();

            var startRing = selectedSystem?.Objects.FirstOrDefault(x =>
                string.Equals(x.Nickname, Data.StartRing, StringComparison.OrdinalIgnoreCase));
            var nextRings = startRing is null
                ? Array.Empty<string>()
                : new[] { startRing.Dock!.Target, startRing.Dock.TargetLeft }
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Where(x => selectedSystem!.Objects.Any(obj =>
                        IsTradeLaneRing(obj) &&
                        string.Equals(obj.Nickname, x, StringComparison.OrdinalIgnoreCase)))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Order()
                    .ToArray();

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
                            "Start Ring", () => ref Data.StartRing, string.Empty),
                        EditorPropertyModification<string>.Create(
                            "Next Ring", () => ref Data.NextRing, string.Empty)
                    ]));
                },
                true);

            ImGui.BeginDisabled(selectedSystem is null);
            nodePopups.StringCombo("Start Ring", undoBuffer, () => ref Data.StartRing, rings,
                changed =>
                {
                    if (string.Equals(changed, Data.StartRing, StringComparison.OrdinalIgnoreCase))
                        return;

                    undoBuffer.Commit(EditorAggregateAction.Create(
                    [
                        EditorPropertyModification<string>.Create(
                            "Start Ring", () => ref Data.StartRing, changed),
                        EditorPropertyModification<string>.Create(
                            "Next Ring", () => ref Data.NextRing, string.Empty)
                    ]));
                });
            ImGui.EndDisabled();

            ImGui.BeginDisabled(startRing is null);
            nodePopups.StringCombo("Next Ring", undoBuffer, () => ref Data.NextRing, nextRings, true);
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
            TriggerConditions.Cnd_TLExited,
            BuildEntry()
        );
    }
    public override MissionAction CloneAction() => null;
}
