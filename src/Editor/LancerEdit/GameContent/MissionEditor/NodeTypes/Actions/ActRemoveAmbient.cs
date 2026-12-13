using ImGuiNET;
using LibreLancer.Data.Ini;
using LibreLancer.Data.Schema.Missions;
using LibreLancer.ImUI;
using LibreLancer.ImUI.NodeEditor;
using LibreLancer.Missions;
using LibreLancer.Missions.Actions;

namespace LancerEdit.GameContent.MissionEditor.NodeTypes.Actions;

public sealed class ActRemoveAmbient : NodeTriggerEntry
{
    public override string Name => "Remove Ambient";

    public readonly Act_RemoveAmbient Data;
    public ActRemoveAmbient(MissionAction action): base( NodeColours.Action)
    {
        Data = action is null ? new() : new Act_RemoveAmbient(action);

        Inputs.Add(new NodePin(this, LinkType.Action, PinKind.Input));
    }

    public override void RenderContent(GameDataContext gameData, PopupManager popup, EditorUndoBuffer undoBuffer,
        ref NodePopups nodePopups,
        ref NodeLookups lookups)
    {
        if (Controls.BeginEditorTable("ActRemoveAmbientFields", ImGui.GetContentRegionAvail().X))
        {
            Controls.InputTextIdUndo("Script", undoBuffer, () => ref Data.Script);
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
            TriggerActions.Act_RemoveAmbient,
            BuildEntry()
        );
    }
}
