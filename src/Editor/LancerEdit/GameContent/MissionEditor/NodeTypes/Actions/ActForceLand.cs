using System.Linq;
using ImGuiNET;
using LibreLancer.Data.Ini;
using LibreLancer.Data.Schema.Missions;
using LibreLancer.ImUI;
using LibreLancer.ImUI.NodeEditor;
using LibreLancer.Missions;
using LibreLancer.Missions.Actions;

namespace LancerEdit.GameContent.MissionEditor.NodeTypes.Actions;

public sealed class ActForceLand : NodeTriggerEntry
{
    public override string Name => "Force Land";

    public readonly Act_ForceLand Data;
    public ActForceLand(MissionAction action): base( NodeColours.Action)
    {
        Data = action is null ? new() : new Act_ForceLand(action);

        Inputs.Add(new NodePin(this, LinkType.Action, PinKind.Input));
    }

    public override void RenderContent(GameDataContext gameData, PopupManager popup, EditorUndoBuffer undoBuffer,
        ref NodePopups nodePopups,
        ref NodeLookups lookups)
    {
        if (Controls.BeginEditorTable("ActForceLand", ImGui.GetContentRegionAvail().X))
        {
            nodePopups.StringCombo("Base", undoBuffer, () => ref Data.Base, gameData.BasesByName);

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
            TriggerActions.Act_ForceLand,
            BuildEntry()
        );
    }
}
