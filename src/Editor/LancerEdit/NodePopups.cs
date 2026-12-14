using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using ImGuiNET;
using LancerEdit.GameContent.MissionEditor;
using LibreLancer.ImUI;
using LibreLancer.ImUI.NodeEditor;

namespace LancerEdit;

public class NodeSuspendState
{
    private int waitFrames = 0;
    public void FlagSuspend()
    {
        waitFrames = 5;
    }
    public bool ShouldSuspend()
    {
        if (waitFrames > 0)
        {
            waitFrames--;
            return true;
        }
        return false;
    }
}

public struct NodePopups
{
    private string setTooltip;
    private int comboIndex;
    private ComboData[] combos;
    private NodeSuspendState suspend;
    record struct ComboData(bool Open, Action<int> Set, string Id, string[] Values, Vector2 Position);
    private IntComboData[] intCombos;
    private int intComboIndex;
    record struct IntComboData(bool Open, Action<int> Set, string Id, int[] Values, string[] Display, Vector2 Position);

    private StringComboData[] strCombos;
    private int strComboIndex;
    record struct StringComboData(bool Open, Action<string> Set, string Id, IEnumerable<string> Values, bool AllowEmpty, Vector2 Position);
    private MissionStringComboData[] missionStrCombos;
    private int missionStrComboIndex;

    record struct MissionStringComboData(
        bool Open,
        Action<string> Set,
        string Id,
        MissionTriggerLookup[] Values,
        bool AllowEmpty,
        Vector2 Position
    );
    public NodeId CurrentId;

    public static NodePopups Begin(NodeId id, NodeSuspendState suspend) => new()
    {
        CurrentId = id,
        combos = ArrayPool<ComboData>.Shared.Rent(16),
        intCombos = ArrayPool<IntComboData>.Shared.Rent(16),
        strCombos = ArrayPool<StringComboData>.Shared.Rent(16),
        missionStrCombos = ArrayPool<MissionStringComboData>.Shared.Rent(16),
        suspend = suspend
    };

    public void Tooltip(string tooltip)
    {
        setTooltip = tooltip;
    }

    public void HelpMarker(string helpText, bool sameLine = false)
    {
        if (sameLine)
            ImGui.SameLine();

        ImGui.TextDisabled("(?)");
        if (ImGui.IsItemHovered())
            Tooltip(helpText);
    }

    private void Combo(string title, int selectedValue, Action<int> set, string[] values)
    {
        Controls.EditControlSetup(title, 0);
        ImGui.SetNextItemWidth(-float.Epsilon);


        bool activated = ImGuiExt.ComboButton($"##{title}", values[selectedValue]);
        var id = ImGui.GetItemID();

        EnsureCapacity(ref combos, comboIndex);
        combos[comboIndex++] = new ComboData(
            activated,
            set,
            $"{title}##{id}",
            values,
            PopupPosition()
        );
    }

    public void Combo(string title, EditorUndoBuffer buffer, FieldAccessor<int> accessor,
        int[] values, string[] display)
    {
        Controls.EditControlSetup(title, 0);
        ImGui.SetNextItemWidth(-float.Epsilon);

        var selected = accessor();
        var selectedIndex = Array.IndexOf(values, selected);
        var preview = selectedIndex >= 0 ? display[selectedIndex] : selected.ToString();
        var activated = ImGuiExt.ComboButton($"##{title}", preview);
        var id = ImGui.GetItemID();

        EnsureCapacity(ref intCombos, intComboIndex);
        intCombos[intComboIndex++] = new IntComboData(
            activated,
            updated => buffer.Set(title, accessor, updated),
            $"{title}##{id}",
            values,
            display,
            PopupPosition());
    }

    public void StringCombo(string title, EditorUndoBuffer undoBuffer, FieldAccessor<string> accessor, string[] values, bool allowEmpty = false)
    {
        Controls.EditControlSetup(title, 0);
        ImGui.SetNextItemWidth(-float.Epsilon);
        StringComboButton(title, accessor(), updated => undoBuffer.Set(title, accessor, updated), values, allowEmpty);
    }

    public void StringCombo(string title, EditorUndoBuffer undoBuffer, FieldAccessor<string> accessor,
        string[] values, Action<string> changed, bool allowEmpty = false)
    {
        Controls.EditControlSetup(title, 0);
        ImGui.SetNextItemWidth(-1);
        StringComboButton(title, accessor(), changed, values, allowEmpty);
    }

    public void StringCombo(string title, EditorUndoBuffer undoBuffer, FieldAccessor<string> accessor,
        MissionTriggerLookup[] values, bool allowEmpty = false)
    {
        Controls.EditControlSetup(title, 0);
        ImGui.SetNextItemWidth(-float.Epsilon);
        StringComboButton(title, accessor(), updated => undoBuffer.Set(title, accessor, updated), values, allowEmpty);
    }

    public void StringComboList(string title, EditorUndoBuffer undoBuffer, List<string> list,
        string[] values, bool rmButtonOnEveryElement = true)
    {
        StringComboList(title, undoBuffer, list, values, false, rmButtonOnEveryElement);
    }

    public void StringComboList(string title, EditorUndoBuffer undoBuffer, List<string> list,
        MissionTriggerLookup[] values, bool rmButtonOnEveryElement = true)
    {
        StringComboList(title, undoBuffer, list, values, true, rmButtonOnEveryElement);
    }

    private void StringComboList(string title, EditorUndoBuffer undoBuffer, List<string> list,
        object values, bool missionValues, bool rmButtonOnEveryElement)
    {
        ImGui.PushID(title);
        Controls.EditControlSetup(title, 0);
        if (list.Count == 0)
        {
            AddListControls();
            ImGui.PopID();
            return;
        }

        for (var index = 0; index < list.Count; index++)
        {
            ImGui.PushID(index);
            var currentIndex = index;
            var oldValue = list[currentIndex];
            ImGui.SetNextItemWidth(150f);
            if (missionValues)
            {
                StringComboButton("###", oldValue, updated =>
                    undoBuffer.Commit(new ListSet<string>(title, list, currentIndex, oldValue, updated)),
                    (MissionTriggerLookup[])values);
            }
            else
            {
                StringComboButton("###", oldValue, updated =>
                    undoBuffer.Commit(new ListSet<string>(title, list, currentIndex, oldValue, updated)),
                    (string[])values);
            }

            if (index + 1 != list.Count && rmButtonOnEveryElement)
            {
                ImGui.SameLine();
                if (ImGui.Button(Icons.X))
                    undoBuffer.Commit(new ListRemove<string>(title, list, index, list[index]));
            }

            ImGui.PopID();
        }

        AddListControls();
        ImGui.PopID();

        void AddListControls()
        {
            ImGui.SameLine();
            if (ImGui.Button(Icons.PlusCircle))
            {
                undoBuffer.Commit(new ListAdd<string>(title, list, ""));
                return;
            }

            ImGui.SameLine();
            ImGui.BeginDisabled(list.Count == 0);
            if (ImGui.Button(Icons.X))
                undoBuffer.Commit(new ListRemove<string>(title, list, list.Count - 1, list[^1]));
            ImGui.EndDisabled();
        }
    }

    private void StringComboButton(string id, string selectedValue, Action<string> set,
        string[] values, bool allowEmpty = false)
    {
        var display = values.FirstOrDefault(x => x.Equals(selectedValue, StringComparison.OrdinalIgnoreCase)) ?? selectedValue;
        if (allowEmpty && string.IsNullOrEmpty(display))
            display = "(none)";

        var activated = ImGuiExt.ComboButton($"##{id}", display);
        var itemId = ImGui.GetItemID();
        EnsureCapacity(ref strCombos, strComboIndex);
        strCombos[strComboIndex++] = new StringComboData(
            activated, set, $"{id}##{itemId}", values, allowEmpty, PopupPosition());
    }

    private void StringComboButton(string id, string selectedValue, Action<string> set,
        MissionTriggerLookup[] values, bool allowEmpty = false)
    {
        var match = values.FirstOrDefault(x =>
            string.Equals(x.Nickname, selectedValue, StringComparison.OrdinalIgnoreCase));
        var display = match.Nickname is null
            ? selectedValue
            : $"{GetMissionTriggerIcon(match.Kind)} {match.Nickname}";
        if (allowEmpty && string.IsNullOrEmpty(display))
            display = "(none)";

        var activated = ImGuiExt.ComboButton($"##{id}", display);
        var itemId = ImGui.GetItemID();
        EnsureCapacity(ref missionStrCombos, missionStrComboIndex);
        missionStrCombos[missionStrComboIndex++] = new MissionStringComboData(
            activated, set, $"{id}##{itemId}", values, allowEmpty, PopupPosition());
    }
    private static Vector2 PopupPosition()
    {
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        // Item rectangles are in canvas coordinates until the editor is suspended.
        return NodeEditor.CanvasToScreen(new Vector2(min.X, max.Y));
    }

    private static void EnsureCapacity<T>(ref T[] items, int index)
    {
        if (index < items.Length)
            return;
        var old = items;
        items = ArrayPool<T>.Shared.Rent(old.Length * 2);
        Array.Copy(old, items, index);
        ArrayPool<T>.Shared.Return(old, clearArray: true);
    }

    private void ReturnBuffers()
    {
        ArrayPool<ComboData>.Shared.Return(combos, clearArray: true);
        ArrayPool<IntComboData>.Shared.Return(intCombos, clearArray: true);
        ArrayPool<StringComboData>.Shared.Return(strCombos, clearArray: true);
        ArrayPool<MissionStringComboData>.Shared.Return(missionStrCombos, clearArray: true);
    }

    private static readonly Dictionary<Type, string[]> _nullables = new();
    public void Combo<T>(string title, EditorUndoBuffer buffer, FieldAccessor<T?> accessor) where T : struct, Enum
    {
        T? FromInt(int r)
        {
            if (r == 0) return null;
            var x = r - 1;
            return Unsafe.As<int, T>(ref x);
        }

        int FromT(T? value)
        {
            if (value == null) return 0;
            var v = value.Value;
            return Unsafe.As<T, int>(ref v) + 1;
        }

        if (!_nullables.TryGetValue(typeof(T), out var values))
        {
            values = Enum.GetNames<T>().Prepend("(none)").ToArray();
            _nullables[typeof(T)] = values;
        }

        Combo(title,
            FromT(accessor()),
            x => buffer.Set(title, accessor, FromInt(x)), values);
    }


    private static readonly Dictionary<Type, string[]> _enums = new();
    public void Combo<T>(string title, EditorUndoBuffer buffer, FieldAccessor<T> accessor) where T : struct, Enum
    {
        if (!_enums.TryGetValue(typeof(T), out var values)) {
            values = Enum.GetNames<T>();
            _enums[typeof(T)] = values;
        }
        Combo(title,
            Unsafe.As<T, int>(ref accessor()),
            x => buffer.Set(title, accessor, Unsafe.As<int, T>(ref x)), values);
    }

    public void Combo<T>(string title, EditorUndoBuffer buffer, FieldAccessor<T> accessor,
        Action<T> changed) where T : struct, Enum
    {
        if (!_enums.TryGetValue(typeof(T), out var values)) {
            values = Enum.GetNames<T>();
            _enums[typeof(T)] = values;
        }
        Combo(title,
            Unsafe.As<T, int>(ref accessor()),
            x => changed(Unsafe.As<int, T>(ref x)), values);
    }

    void UpdateSuspendState()
    {
        if (!string.IsNullOrWhiteSpace(setTooltip))
        {
            suspend.FlagSuspend();
            return;
        }

        for (int i = 0; i < comboIndex; i++)
        {
            if (combos[i].Open)
            {
                suspend.FlagSuspend();
                return;
            }
        }

        for (int i = 0; i < intComboIndex; i++)
        {
            if (intCombos[i].Open)
            {
                suspend.FlagSuspend();
                return;
            }
        }

        for (int i = 0; i < strComboIndex; i++)
        {
            if (strCombos[i].Open)
            {
                suspend.FlagSuspend();
                return;
            }
        }

        for (int i = 0; i < missionStrComboIndex; i++)
        {
            if (missionStrCombos[i].Open)
            {
                suspend.FlagSuspend();
                return;
            }
        }

    }

    public void End()
    {
        // Skip processing this if not needed
        // Suspend()/Resume() can be expensive added up
        UpdateSuspendState();
        if (!suspend.ShouldSuspend())
        {
            ReturnBuffers();
            return;
        }
        NodeEditor.Suspend();

        if (!string.IsNullOrWhiteSpace(setTooltip))
        {
            ImGui.BeginTooltip();
            ImGui.PushTextWrapPos(ImGui.GetFontSize() * 35.0f);
            ImGui.Text(setTooltip);
            ImGui.PopTextWrapPos();
            ImGui.EndTooltip();
        }

        ImGui.PushID((int)CurrentId);

        for (var i = 0; i < comboIndex; i++)
        {
            var c = combos[i];
            combos[i] = default;
            if(c.Open)
                ImGui.OpenPopup(c.Id);
            ImGui.SetNextWindowPos(c.Position);
            SetPopupConstraints(c.Position);
            if (!ImGui.BeginPopup(c.Id, ImGuiWindowFlags.Popup))
                continue;
            suspend.FlagSuspend();
            for (var j = 0; j < c.Values.Length; j++)
            {
                ImGui.PushID(j);
                if (ImGui.MenuItem(c.Values[j]))
                    c.Set(j);
                ImGui.PopID();
            }
            ImGui.EndPopup();
        }

        for (var i = 0; i < intComboIndex; i++)
        {
            var c = intCombos[i];
            intCombos[i] = default;
            if (c.Open)
                ImGui.OpenPopup(c.Id);
            ImGui.SetNextWindowPos(c.Position);
            SetPopupConstraints(c.Position);
            if (!ImGui.BeginPopup(c.Id, ImGuiWindowFlags.Popup))
                continue;

            suspend.FlagSuspend();
            for (var j = 0; j < c.Values.Length; j++)
            {
                if (ImGui.MenuItem(c.Display[j]))
                {
                    c.Set(c.Values[j]);
                    ImGui.CloseCurrentPopup();
                }
            }
            ImGui.EndPopup();
        }

        for (var i = 0; i < strComboIndex; i++)
        {
            var c = strCombos[i];
            strCombos[i] = default;
            if (c.Open)
                ImGui.OpenPopup(c.Id);
            ImGui.SetNextWindowPos(c.Position);
            SetPopupConstraints(c.Position);
            if (!ImGui.BeginPopup(c.Id, ImGuiWindowFlags.Popup))
                continue;
            suspend.FlagSuspend();
            if (c.AllowEmpty && ImGui.MenuItem("(none)##Empty"))
            {
                c.Set("");
                ImGui.CloseCurrentPopup();
            }

            var j = 0;
            foreach(var v in c.Values)
            {
                ImGui.PushID(j++);
                if (ImGui.MenuItem(v))
                {
                    c.Set(v);
                    ImGui.CloseCurrentPopup();
                }
                ImGui.PopID();
            }
            ImGui.EndPopup();
        }

        for (var i = 0; i < missionStrComboIndex; i++)
        {
            var c = missionStrCombos[i];
            missionStrCombos[i] = default;
            if (c.Open)
                ImGui.OpenPopup(c.Id);
            ImGui.SetNextWindowPos(c.Position);
            SetPopupConstraints(c.Position);
            if (!ImGui.BeginPopup(c.Id, ImGuiWindowFlags.Popup))
                continue;

            suspend.FlagSuspend();
            if (c.AllowEmpty && ImGui.MenuItem("(none)##Empty"))
            {
                c.Set("");
                ImGui.CloseCurrentPopup();
            }

            for (var j = 0; j < c.Values.Length; j++)
            {
                var value = c.Values[j];
                ImGui.PushID(j);
                if (ImGui.MenuItem($"{GetMissionTriggerIcon(value.Kind)} {value.Nickname}"))
                {
                    c.Set(value.Nickname);
                    ImGui.CloseCurrentPopup();
                }
                ImGui.PopID();
            }

            ImGui.EndPopup();
        }


        ImGui.PopID();
        ReturnBuffers();
        NodeEditor.Resume();
    }

    private static string GetMissionTriggerIcon(MissionTriggerKind kind) => kind switch
    {
        MissionTriggerKind.Ship => Icons.Ship.ToString(),
        MissionTriggerKind.Solar => Icons.Solar.ToString(),
        MissionTriggerKind.Label => Icons.Label.ToString(),
        MissionTriggerKind.Objective => Icons.Objective.ToString(),
        MissionTriggerKind.Formation => Icons.Formation.ToString(),
        MissionTriggerKind.Loot => Icons.Gift.ToString(),
        MissionTriggerKind.ObjList => Icons.ObjectiveList.ToString(),
        MissionTriggerKind.Dialog => Icons.Dialog.ToString(),
        _ => string.Empty
    };
    private static void SetPopupConstraints(Vector2 position)
    {
        const float margin = 8f;
        const float preferredMaxHeight = 400f;

        var viewport = ImGui.GetMainViewport();
        var spaceBelow =
            viewport.WorkPos.Y + viewport.WorkSize.Y - position.Y - margin;
        var maxHeight = MathF.Max(
            ImGui.GetFrameHeight(),
            MathF.Min(preferredMaxHeight, spaceBelow));

        ImGui.SetNextWindowSizeConstraints(
            Vector2.Zero,
            new Vector2(float.MaxValue, maxHeight));
    }
}
