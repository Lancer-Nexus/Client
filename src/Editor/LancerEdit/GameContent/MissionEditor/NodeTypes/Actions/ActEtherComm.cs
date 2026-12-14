using System;
using System.Linq;
using ImGuiNET;
using LibreLancer;
using LibreLancer.Data;
using LibreLancer.Data.Ini;
using LibreLancer.Data.Schema.Missions;
using LibreLancer.ImUI;
using LibreLancer.ImUI.NodeEditor;
using LibreLancer.Missions;
using LibreLancer.Missions.Actions;

namespace LancerEdit.GameContent.MissionEditor.NodeTypes.Actions;

public sealed class ActEtherComm : NodeTriggerEntry
{
    public override string Name => "Ether Comm";

    public readonly Act_EtherComm Data;
    public ActEtherComm(MissionAction action): base( NodeColours.Action)
    {
        Data = action is null ? new() : new Act_EtherComm(action);

        Inputs.Add(new NodePin(this, LinkType.Action, PinKind.Input));
    }

    public override void RenderContent(GameDataContext gameData, PopupManager popup, EditorUndoBuffer undoBuffer,
        ref NodePopups nodePopups,
        ref NodeLookups lookups)
    {
        if (Controls.BeginEditorTable("", ImGui.GetContentRegionAvail().X))
        {
            var voices = gameData.GameData.Items.Voices
                .Select(x => x.Nickname)
                .Order()
                .ToArray();
            var selectedVoice = gameData.GameData.Items.Voices.Get(Data.Voice);
            var lines = selectedVoice?.Lines.Keys.Order().ToArray() ?? Array.Empty<string>();
            var heads = gameData.GameData.Items.Bodyparts
                .Where(x => x.Path?.Replace('\\', '/').Contains("/heads/", StringComparison.OrdinalIgnoreCase) == true)
                .Select(x => x.Nickname)
                .Order()
                .ToArray();
            var bodies = gameData.GameData.Items.Bodyparts
                .Where(x => x.Path?.Replace('\\', '/').Contains("/bodies/", StringComparison.OrdinalIgnoreCase) == true)
                .Select(x => x.Nickname)
                .Order()
                .ToArray();
            var accessories = gameData.GameData.Items.Accessories
                .Select(x => x.Nickname)
                .Order()
                .ToArray();

            nodePopups.StringCombo("Voice", undoBuffer, () => ref Data.Voice, voices, changed =>
            {
                if (string.Equals(changed, Data.Voice, StringComparison.OrdinalIgnoreCase))
                    return;

                undoBuffer.Commit(EditorAggregateAction.Create(
                [
                    EditorPropertyModification<string>.Create("Voice", () => ref Data.Voice, changed),
                    EditorPropertyModification<string>.Create("Line", () => ref Data.Line, string.Empty)
                ]));
            });

            Controls.IdsInputStringUndo("Name", gameData, popup, undoBuffer, () => ref Data.IdsName);
            nodePopups.StringCombo("Target", undoBuffer, () => ref Data.Target, lookups.ShipsSolarsWithPlayer, true);

            ImGui.BeginDisabled(selectedVoice is null);
            nodePopups.StringCombo("Line", undoBuffer, () => ref Data.Line, lines);
            ImGui.EndDisabled();

            Controls.InputIntUndo("Unknown", undoBuffer, () => ref Data.Unknown);
            nodePopups.StringCombo("Head", undoBuffer, () => ref Data.Head, heads, true);
            nodePopups.StringCombo("Body", undoBuffer, () => ref Data.Body, bodies, true);
            nodePopups.StringCombo("Accessory", undoBuffer, () => ref Data.Accessory, accessories, true);

            if (ImGui.Button("Play Line " + Icons.Play))
            {
                gameData.Sounds.PlayVoiceLine(Data.Voice, Data.Line);
            }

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
            TriggerActions.Act_EtherComm,
            BuildEntry()
        );
    }
}
