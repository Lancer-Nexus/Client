using ImGuiNET;
using LibreLancer.Data.Ini;
using LibreLancer.Data.Schema.Missions;
using LibreLancer.ImUI;
using LibreLancer.ImUI.NodeEditor;
using LibreLancer.Missions.Conditions;

namespace LancerEdit.GameContent.MissionEditor.NodeTypes.Conditions;

public class CndRtcComplete : NodeTriggerEntry
{
    public override string Name => "On Real-Time Cutscene Complete";

    public Cnd_RTCDone Data;
    public CndRtcComplete(Entry entry): base(NodeColours.Condition)
    {
        Data = entry is null ? new() : new(entry);

    }

    public override void RenderContent(GameDataContext gameData, PopupManager popup, EditorUndoBuffer undoBuffer,
        ref NodePopups nodePopups,
        ref NodeLookups lookups)
    {
        if (Controls.BeginEditorTable("OnRTCCompleteFields", ImGui.GetContentRegionAvail().X))
        {
            nodePopups.StringCombo("Rtc INI File", undoBuffer, () => ref Data.IniFile, gameData.Rtcs.Scripts);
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
            TriggerConditions.Cnd_RTCDone,
            BuildEntry()
        );
    }
    public override MissionAction CloneAction() => null;
}
