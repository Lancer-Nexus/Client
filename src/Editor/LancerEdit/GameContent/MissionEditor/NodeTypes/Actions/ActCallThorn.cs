using ImGuiNET;
using LibreLancer.Data.Ini;
using LibreLancer.Data.Schema.Missions;
using LibreLancer.ImUI;
using LibreLancer.ImUI.NodeEditor;
using LibreLancer.Missions;
using LibreLancer.Missions.Actions;

namespace LancerEdit.GameContent.MissionEditor.NodeTypes.Actions;

public sealed class ActCallThorn : NodeTriggerEntry
{
    public override string Name => "Call Thorn";

    public readonly Act_CallThorn Data;
    public ActCallThorn(MissionAction action): base( NodeColours.Action)
    {
        Data = action is null ? new() : new Act_CallThorn(action);

        Inputs.Add(new NodePin(this, LinkType.Action, PinKind.Input));
    }

    public override void RenderContent(GameDataContext gameData, PopupManager popup, EditorUndoBuffer undoBuffer,
        ref NodePopups nodePopups,
        ref NodeLookups lookups)
    {
        if (Controls.BeginEditorTable("OnInSpaceFields", ImGui.GetContentRegionAvail().X))
        {
            nodePopups.StringCombo("Script", undoBuffer, () => ref Data.Thorn, gameData.ThornScripts.Scripts);
            nodePopups.StringCombo("Main Object", undoBuffer, () => ref Data.MainObject,
                lookups.ShipsSolarsWithPlayer, true);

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
            TriggerActions.Act_CallThorn,
            BuildEntry()
        );
    }
}
