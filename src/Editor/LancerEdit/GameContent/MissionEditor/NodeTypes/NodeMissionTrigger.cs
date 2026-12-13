using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using ImGuiNET;
using LancerEdit.GameContent.MissionEditor.Popups;
using LibreLancer;
using LibreLancer.Data.Ini;
using LibreLancer.Data.Schema.Missions;
using LibreLancer.ImUI;
using LibreLancer.ImUI.NodeEditor;
using LibreLancer.Missions.Actions;
using LibreLancer.Missions.Conditions;

namespace LancerEdit.GameContent.MissionEditor.NodeTypes;

public class NodeMissionTrigger : Node
{
    public readonly TriggerHeader Data;
    public List<NodeTriggerEntry> Conditions = new();
    public List<NodeTriggerEntry> Actions = new();

    private NodeSuspendState suspend = new();
    private MissionScriptEditorTab tab;
    public bool IsCollapsed = false;
    private bool isEditingName = false;

    public NodeMissionTrigger(MissionTrigger data, MissionScriptEditorTab tab) : base(NodeColours.Trigger)
    {
        var src = data ?? new MissionTrigger();
        Data = new TriggerHeader()
        {
            Nickname = src.Nickname,
            System = src.System,
            Repeatable = src.Repeatable,
            InitState = src.InitState
        };

        Inputs.Add(new NodePin(this, LinkType.Trigger, PinKind.Input));
        Outputs.Add(new NodePin(this, LinkType.Trigger, PinKind.Output));

        foreach (var c in src.Conditions)
        {
            Conditions.Add(NodeTriggerEntry.ConditionToNode(c.Type, c.Entry));
        }

        foreach (var a in src.Actions)
        {
            Actions.Add(NodeTriggerEntry.ActionToNode(a.Type, a));
        }

        this.tab = tab;
    }

    public override string Name => string.IsNullOrWhiteSpace(Data.Nickname) ? "Mission Trigger" : Data.Nickname;
    public override string InternalId => Data.Nickname;

    private static bool StartChild(int index, List<NodeTriggerEntry> list, out bool remove, out int reorder)
    {
        reorder = 0;
        var node = list[index];
        ImGui.PushStyleColor(ImGuiCol.Header, node.Color);
        ImGui.PushStyleColor(ImGuiCol.Button, node.Color);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 0);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(0, 0));

        ImGui.BeginDisabled(list.Count <= 1 || index == 0);
        if (ImGui.Button(ImGuiExt.IDWithExtra($"{Icons.ArrowUp}", node.Id)))
        {
            reorder = -1;
        }

        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.BeginDisabled(list.Count <= 1 || index == list.Count - 1);
        if (ImGui.Button(ImGuiExt.IDWithExtra($"{Icons.ArrowDown}", node.Id)))
        {
            reorder = 1;
        }

        ImGui.EndDisabled();

        ImGui.SameLine();
        remove = ImGui.Button(ImGuiExt.IDWithExtra($"{Icons.TrashAlt}", node.Id));

        ImGui.SameLine();
        var label = $"{node.Name}##{node.Id}";

        var render = node.HasContent ? ImGui.CollapsingHeader(label) : false;

        if (!node.HasContent)
        {
            ImGui.CollapsingHeader(
                label,
                ImGuiTreeNodeFlags.Leaf | ImGuiTreeNodeFlags.NoTreePushOnOpen);
        }

        ImGui.PopStyleVar(2);
        ImGui.PopStyleColor(2);

        ImGui.BeginGroup();
        return render;
    }

    private static void EndChild(bool render)
    {
        if (render)
        {
            ImGui.Separator();
        }

        ImGui.EndGroup();
    }

    private float[]? cachedHeightsCond;
    private float[]? cachedHeightsAct;

    private static float GetHeight(float[] cache, float fh, int index)
    {
        if (cache == null || index >= cache.Length ||
            cache[index] < float.Epsilon)
            return fh;
        return cache[index];
    }


    public float EstimateHeight()
    {
        var iHeight = 24;

        var maxItems = Math.Max(Conditions.Count, Actions.Count);

        return (maxItems * iHeight * 1.85f) + iHeight * 7; //7 controls + 1.85x items
    }

    public override bool OnContextMenu(PopupManager popups, EditorUndoBuffer undoBuffer)
    {
        if (ImGui.MenuItem("Add Action"))
        {
            popups.OpenPopup(new NewActionPopup(action =>
            {
                var node = NodeTriggerEntry.ActionToNode(action, null);
                undoBuffer.Commit(new ListAdd<NodeTriggerEntry>("Action", Actions, node));
            }));
        }

        if (ImGui.MenuItem("Add Condition"))
        {
            popups.OpenPopup(new NewConditionPopup(condition =>
            {
                var node = NodeTriggerEntry.ConditionToNode(condition, null);
                undoBuffer.Commit(new ListAdd<NodeTriggerEntry>("Condition", Conditions, node));
            }));
        }

        if (ImGui.MenuItem("Add All Actions and Conditions (Testing)"))
        {
            var additions = new List<EditorAction>();
            foreach (var action in Enum.GetValues<TriggerActions>()
                         .Where(x => !ScriptedAction.Unsupported.Contains(x))
                         .OrderBy(x => x.ToString()))
            {
                additions.Add(new ListAdd<NodeTriggerEntry>("Action", Actions,
                    NodeTriggerEntry.ActionToNode(action, null)));
            }

            foreach (var condition in Enum.GetValues<TriggerConditions>()
                         .Where(x => !ScriptedCondition.Unsupported.Contains(x))
                         .OrderBy(x => x.ToString()))
            {
                additions.Add(new ListAdd<NodeTriggerEntry>("Condition", Conditions,
                    NodeTriggerEntry.ConditionToNode(condition, null)));
            }

            undoBuffer.Commit(EditorAggregateAction.Create(additions.ToArray()));
        }

        return ImGui.MenuItem("Delete Trigger");
    }

    public sealed override void Render(GameDataContext gameData, PopupManager popup, EditorUndoBuffer undoBuffer,
        ref NodeLookups lookups)
    {
        var conditionPin = Conditions.Any(t => t.Inputs.Count > 0);
        var actionPin = Actions.Any(t => t.Outputs.Count > 0);

        var nb = NodeBuilder.Begin(Id, suspend);

        RenderHeader(undoBuffer, ref nb);

        const int szPin = 70;
        const int szContent = 300;
        var szRight = szContent + (actionPin ? szPin : 0);
        var szLeft = szContent + (conditionPin ? szPin : 0);
        var pad = ImGui.GetStyle().FramePadding.X;
        var tWidth = szLeft + szRight + 8 * pad;

        RenderPins(tWidth, pad);

        if (IsCollapsed)
        {
            nb.Dispose();
            return;
        }

        Controls.Separator(tWidth);

        RenderTriggerData(nb.Clipped, tWidth, szLeft, pad, gameData, undoBuffer, ref nb.Popups);
        RenderEntriesTable(ref nb, conditionPin, actionPin, szPin, szContent, szLeft, szRight, pad, tWidth,
            gameData, popup, undoBuffer, ref lookups);
        nb.Dispose();
    }

    private void RenderHeader(EditorUndoBuffer undoBuffer, ref NodeBuilder nb)
    {
        nb.Header(Color);

        ImGui.PushStyleColor(ImGuiCol.Border, 0);
        ImGui.PushStyleColor(ImGuiCol.Button, 0);
        if (ImGui.Button(IsCollapsed ? Icons.ArrowDown : Icons.ArrowUp))
        {
            IsCollapsed = !IsCollapsed;
        }

        ImGui.PopStyleColor(2);
        ImGui.SameLine();
        if (!isEditingName)
        {
            ImGui.Text(Name);

            if (ImGui.IsItemHovered() &&
                ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
            {
                isEditingName = true;
            }
        }
        else
        {
            var width = MathF.Max(
                120f,
                ImGui.CalcTextSize(Data.Nickname).X + 24f);

            ImGui.SetNextItemWidth(width);

            ImGuiExt.InputTextLogged(
                "##trigger-name",
                ref Data.Nickname,
                250,
                (oldName, newName) =>
                {
                    var duplicate = tab.GetTrigger(newName);

                    if (string.IsNullOrWhiteSpace(newName) ||
                        (duplicate != null && duplicate != this))
                    {
                        Data.Nickname = oldName;
                        return;
                    }

                    undoBuffer.Commit(
                        tab.OnRenameTrigger(this, oldName, newName));
                },
                inputId: true);

            if (ImGui.IsItemDeactivated())
            {
                isEditingName = false;
            }
        }

        nb.EndHeader();
    }

    private void RenderPins(float tWidth, float pad)
    {
        var iconSize = new Vector2(24);
        var pinPadding = new Vector2(pad * 1.5f, 3);

        NodeEditor.BeginPin(Inputs[0].Id, PinKind.Input);
        NodeEditor.PinPivotAlignment(new Vector2(0f, 0.5f));
        NodeEditor.PinPivotSize(new Vector2(0, 0));

        var inputPinY = ImGui.GetCursorPosY();
        VectorIcons.Icon(iconSize, VectorIcon.Flow, false, Color4.Green);
        var inputPinMin = ImGui.GetItemRectMin();
        ImGui.SameLine();
        ImGui.SetCursorPosY(inputPinY +
                            (iconSize.Y - ImGui.GetTextLineHeight()) * 0.5f);
        ImGui.Text(Inputs[0].LinkType.ToString());
        var inputPinMax = ImGui.GetItemRectMax();
        var pinRectMinY = inputPinMin.Y - pinPadding.Y - 10f;
        var pinRectMaxY = inputPinMax.Y + pinPadding.Y;
        NodeEditor.PinRect(
            inputPinMin - pinPadding,
            inputPinMax + pinPadding);
        NodeEditor.EndPin();

        var szTriggerPin = 75;
        ImGui.SameLine();
        ImGui.Dummy(new Vector2(tWidth - 2 * szTriggerPin, 1));
        ImGui.SameLine();
        ImGui.SetCursorPosY(inputPinY);

        NodeEditor.BeginPin(Outputs[0].Id, PinKind.Output);
        NodeEditor.PinPivotAlignment(new Vector2(1f, 0.5f));
        NodeEditor.PinPivotSize(new Vector2(0, 0));
        var outputPinY = ImGui.GetCursorPosY();
        ImGui.SetCursorPosY(outputPinY +
                            (iconSize.Y - ImGui.GetTextLineHeight()) * 0.5f);
        ImGui.Text(Outputs[0].LinkType.ToString());
        var outputPinMin = ImGui.GetItemRectMin();
        ImGui.SameLine();
        ImGui.SetCursorPosY(outputPinY);
        VectorIcons.Icon(iconSize, VectorIcon.Flow, false, Color4.Green);
        var outputPinMax = ImGui.GetItemRectMax();
        NodeEditor.PinRect(
            new Vector2(outputPinMin.X - pinPadding.X, pinRectMinY),
            new Vector2(outputPinMax.X + pinPadding.X, pinRectMaxY));
        NodeEditor.EndPin();
    }

    private void RenderTriggerData(bool clipped, float tWidth, float szLeft, float pad,
        GameDataContext gameData, EditorUndoBuffer undoBuffer, ref NodePopups nodePopups)
    {
        if (clipped)
        {
            ImGui.Dummy(new(
                180,
                ImGui.GetFrameHeightWithSpacing() * 3 +
                ImGui.GetFrameHeight() * 1.5f));
        }
        else
        {
            var repeatableWidth =
                ImGui.CalcTextSize("Repeatable").X +
                ImGui.GetFrameHeightWithSpacing() +
                2 * ImGui.GetStyle().CellPadding.X;

            if (ImGui.BeginTable(
                    "##triggerDataLayout",
                    3,
                    ImGuiTableFlags.PreciseWidths,
                    new Vector2(tWidth, 0)))
            {
                ImGui.TableSetupColumn(
                    "##triggerDataLeft",
                    ImGuiTableColumnFlags.WidthFixed,
                    szLeft + 2 * pad);
                ImGui.TableSetupColumn(
                    "##triggerDataCenter",
                    ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableSetupColumn(
                    "##triggerDataRight",
                    ImGuiTableColumnFlags.WidthFixed,
                    repeatableWidth);


                ImGui.TableNextRow();

                ImGui.TableNextColumn();
                if (Controls.BeginEditorTable(
                        "MissionTriggerData",
                        ImGui.GetContentRegionAvail().X))
                {
                    nodePopups.StringCombo("System", undoBuffer, () => ref Data.System, gameData.SystemsByName, true);
                    nodePopups.Combo("Initial State", undoBuffer, () => ref Data.InitState);
                    Controls.EndEditorTable();
                }

                ImGui.TableNextColumn();
                ImGui.TableNextColumn();
                if (Controls.BeginEditorTable(
                        "MissionTriggerRepeatable",
                        ImGui.GetContentRegionAvail().X))
                {
                    Controls.CheckboxUndo("Repeatable", undoBuffer, () => ref Data.Repeatable);
                    Controls.EndEditorTable();
                }

                ImGui.EndTable();
            }

            ImGui.Dummy(new Vector2(0, ImGui.GetFrameHeight() * 0.5f));
        }
    }

    private void RenderEntriesTable(ref NodeBuilder nb, bool conditionPin, bool actionPin,
        float szPin, float szContent, float szLeft, float szRight, float pad, float tWidth,
        GameDataContext gameData, PopupManager popup, EditorUndoBuffer undoBuffer, ref NodeLookups lookups)
    {
        ImGui.BeginTable("##trigger", 2, ImGuiTableFlags.PreciseWidths, new Vector2(tWidth, 0));
        ImGui.TableSetupColumn("Conditions", ImGuiTableColumnFlags.WidthFixed, szLeft + 2 * pad);
        ImGui.TableSetupColumn("Actions", ImGuiTableColumnFlags.WidthFixed, szRight + 2 * pad);
        ImGui.TableHeadersRow();
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        RenderConditions(nb.Clipped, conditionPin, szPin, szContent, pad, gameData, popup, undoBuffer, ref nb.Popups,
            ref lookups);
        ImGui.TableNextColumn();
        RenderActions(nb.Clipped, actionPin, szPin, szContent, pad, gameData, popup, undoBuffer, ref nb.Popups,
            ref lookups);
        ImGui.EndTable();
    }

    private void RenderConditions(bool clipped, bool usePins, float szPin, float szContent, float pad,
        GameDataContext gameData, PopupManager popups, EditorUndoBuffer undoBuffer, ref NodePopups nodePopups,
        ref NodeLookups nodeLookups)
    {
        if (usePins)
        {
            ImGui.BeginTable("##conditions", 2, ImGuiTableFlags.PreciseWidths, new Vector2(szPin + szContent + pad, 0));
            ImGui.TableSetupColumn("##pins", ImGuiTableColumnFlags.WidthFixed, szPin);
            ImGui.TableSetupColumn("##content", ImGuiTableColumnFlags.WidthFixed, szContent);
        }

        var fh = ImGui.GetFrameHeightWithSpacing();

        KeyValuePair<int, int>? nodeSwap = null;

        for (var i = 0; i < Conditions.Count; i++)
        {
            var e = Conditions[i];
            if (usePins)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                foreach (var input in e.Inputs)
                {
                    var iconSize = new Vector2(16);
                    NodeEditor.BeginPin(input.Id, PinKind.Input);
                    NodeEditor.PinPivotAlignment(new Vector2(0f, 0.5f));
                    NodeEditor.PinPivotSize(new Vector2(0, 0));
                    VectorIcons.Icon(iconSize, VectorIcon.Diamond, false, Color4.Green);
                    ImGui.SameLine();
                    ImGui.Text(input.LinkType.ToString());
                    NodeEditor.EndPin();
                }

                ImGui.TableNextColumn();
            }

            if (clipped)
            {
                ImGui.Dummy(new Vector2(1, GetHeight(cachedHeightsCond, fh, i)));
            }
            else
            {
                if (cachedHeightsCond == null || cachedHeightsCond.Length != Conditions.Count)
                {
                    cachedHeightsCond = new float[Conditions.Count];
                }

                var sp = ImGui.GetCursorPosY();
                bool c = StartChild(i, Conditions, out var remove, out var reorder);

                if (reorder == -1)
                {
                    nodeSwap = new KeyValuePair<int, int>(i, i - 1);
                }
                else if (reorder == 1)
                {
                    nodeSwap = new KeyValuePair<int, int>(i, i + 1);
                }

                if (c)
                {
                    ImGui.PushID(i);
                    ImGui.Dummy(new Vector2(1, 4)); //pad
                    e.RenderContent(gameData, popups, undoBuffer, ref nodePopups, ref nodeLookups);
                    ImGui.Dummy(new Vector2(1, 4)); //pad
                    ImGui.PopID();
                }

                EndChild(c);
                if (remove)
                {
                    tab.DeleteCondition(this, i);
                    i--;
                }

                if (cachedHeightsCond != null && i < cachedHeightsCond.Length && i >= 0)
                {
                    cachedHeightsCond[i] = ImGui.GetCursorPosY() - sp;
                }
            }
        }

        if (usePins)
        {
            ImGui.EndTable();
        }

        if (nodeSwap is not null)
        {
            (Conditions[nodeSwap.Value.Key], Conditions[nodeSwap.Value.Value]) =
                (Conditions[nodeSwap.Value.Value], Conditions[nodeSwap.Value.Key]);
        }
    }

    private void RenderActions(bool clipped, bool usePins, float szPin, float szContent, float pad,
        GameDataContext gameData, PopupManager popups, EditorUndoBuffer undoBuffer, ref NodePopups nodePopups,
        ref NodeLookups nodeLookups)
    {
        var fh = ImGui.GetFrameHeightWithSpacing();

        if (usePins)
        {
            ImGui.BeginTable("##actions", 2, ImGuiTableFlags.PreciseWidths, new Vector2(szPin + szContent + pad, 0));
            ImGui.TableSetupColumn("##content", ImGuiTableColumnFlags.WidthFixed, szContent);
            ImGui.TableSetupColumn("##pins", ImGuiTableColumnFlags.WidthFixed, szPin);
        }

        KeyValuePair<int, int>? nodeSwap = null;

        for (var i = 0; i < Actions.Count; i++)
        {
            var e = Actions[i];
            if (usePins)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
            }

            if (clipped)
            {
                ImGui.Dummy(new Vector2(1, GetHeight(cachedHeightsAct, fh, i)));
            }
            else
            {
                if (cachedHeightsAct == null || cachedHeightsAct.Length != Actions.Count)
                    cachedHeightsAct = new float[Actions.Count];
                var sp = ImGui.GetCursorPosY();
                bool c = StartChild(i, Actions, out var remove, out var reorder);

                if (reorder == -1)
                {
                    nodeSwap = new KeyValuePair<int, int>(i, i - 1);
                }
                else if (reorder == 1)
                {
                    nodeSwap = new KeyValuePair<int, int>(i, i + 1);
                }

                if (c)
                {
                    ImGui.PushID(i);
                    ImGui.Dummy(new Vector2(1, 4)); //pad
                    e.RenderContent(gameData, popups, undoBuffer, ref nodePopups, ref nodeLookups);
                    ImGui.Dummy(new Vector2(1, 4)); //pad
                    ImGui.PopID();
                }

                EndChild(c);
                if (remove)
                {
                    tab.DeleteAction(this, i);
                    i--;
                }

                if (cachedHeightsAct != null && i < cachedHeightsAct.Length && i >= 0)
                {
                    cachedHeightsAct[i] = ImGui.GetCursorPosY() - sp;
                }
            }

            if (usePins)
            {
                ImGui.TableNextColumn();
                foreach (var o in e.Outputs)
                {
                    var iconSize = new Vector2(16);
                    NodeEditor.BeginPin(o.Id, PinKind.Output);
                    NodeEditor.PinPivotAlignment(new Vector2(1f, 0.5f));
                    NodeEditor.PinPivotSize(new Vector2(0, 0));
                    ImGui.Text(o.LinkType.ToString());
                    ImGui.SameLine();
                    VectorIcons.Icon(iconSize, VectorIcon.Diamond, false, Color4.Green);
                    NodeEditor.EndPin();
                }
            }
        }

        if (usePins)
        {
            ImGui.EndTable();
        }

        if (nodeSwap is not null)
        {
            (Actions[nodeSwap.Value.Key], Actions[nodeSwap.Value.Value]) =
                (Actions[nodeSwap.Value.Value], Actions[nodeSwap.Value.Key]);
        }
    }


    public void WriteNode(IniBuilder builder)
    {
        var s = builder.Section("Trigger");

        if (string.IsNullOrWhiteSpace(Data.Nickname))
        {
            return;
        }

        s.Entry("nickname", Data.Nickname);
        if (Data.InitState != TriggerInitState.INACTIVE)
            s.Entry("InitState", Data.InitState.ToString());
        if (Data.System != string.Empty)
        {
            s.Entry("system", Data.System);
        }

        s.OptionalEntry("repeatable", Data.Repeatable);

        foreach (var condition in Conditions)
        {
            condition.WriteEntry(s);
        }

        foreach (var action in Actions)
        {
            action.WriteEntry(s);
        }
    }

    public override Node Clone(MissionScriptEditorTab sourceTab)
    {
        var newTrigger = new MissionTrigger
        {
            Nickname = sourceTab.GenerateUniqueTriggerName(Data.Nickname),
            System = Data.System,
            Repeatable = Data.Repeatable,
            InitState = Data.InitState
        };

        foreach (var cond in Conditions)
        {
            var cloned = cond.CloneCondition();
            if (cloned != null)
                newTrigger.Conditions.Add(cloned);
        }

        foreach (var act in Actions)
        {
            var cloned = act.CloneAction();
            if (cloned != null)
                newTrigger.Actions.Add(cloned);
        }

        return new NodeMissionTrigger(newTrigger, sourceTab)
        {
            IsCollapsed = this.IsCollapsed
        };
    }
}
