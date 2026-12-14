using System;
using System.Collections.Generic;
using System.Linq;

namespace LibreLancer.Data.Ini;

public static class ParseHelpers
{
    public static uint Hash(string s)
    {
        uint num = 0x811c9dc5;

        for (int i = 0; i < s.Length; i++)
        {
            var c = (int) s[i];
            if ((c >= 65 && c <= 90))
                c ^= (1 << 5);
            num = ((uint) c ^ num) * 0x1000193;
        }

        return num;
    }

    public static bool ComponentCheck(int c, Section s, Entry e, int min = -1)
    {
        if (min == -1) min = c;
        // Mod data contains "key = " lines; an empty value is not an error, the
        // field simply stays unset.
        if (e.Count == 0)
        {
            FLLog.Debug("Ini", "Empty value for " + e.Name + IniDiagnostic.FormatLine(s.File, e.Line, s));
            return false;
        }
        if (e.Count > c)
            FLLog.Warning("Ini", "Too many components for " + e.Name + IniDiagnostic.FormatLine(s.File, e.Line, s));
        if (e.Count >= min)
            return true;
        FLLog.Error("Ini", "Not enough components for " + e.Name + IniDiagnostic.FormatLine(s.File, e.Line, s));
        return false;
    }


    /// <summary>
    /// Discovery writes some scalar values with a decimal comma ("0,5"). The INI
    /// reader splits on ',' and hands two integer-looking components to a single
    /// float field, which used to be truncated to 0. Recognise that shape and
    /// join it back instead of warning about extra components.
    /// </summary>
    public static bool IsDecimalCommaPair(Entry e) =>
        e.Count == 2 && LooksLikeInteger(e[0]) && LooksLikeInteger(e[1]);

    private static bool LooksLikeInteger(ValueBase? value)
    {
        var text = value?.ToString();
        return !string.IsNullOrEmpty(text) &&
               int.TryParse(text, System.Globalization.NumberStyles.AllowLeadingSign,
                   System.Globalization.CultureInfo.InvariantCulture, out _);
    }

    public static float ScalarFloat(Entry e)
    {
        if (IsDecimalCommaPair(e))
        {
            var whole = e[0].ToString();
            var fraction = e[1].ToString();
            return float.Parse($"{whole}.{fraction}", System.Globalization.CultureInfo.InvariantCulture);
        }

        return e[0].ToSingle();
    }

    public static bool ScalarFloatCheck(Section s, Entry e) =>
        IsDecimalCommaPair(e) || ComponentCheck(1, s, e);

    private static bool HasIgnoreCase(string[] array, string value) => array.Any(t => t.Equals(value, StringComparison.OrdinalIgnoreCase));

    public static IEnumerable<Section> Chunk(string[] delimiters, Section parent)
    {
        Section? currentSection = null;

        foreach (var e in parent)
        {
            if (HasIgnoreCase(delimiters, e.Name))
            {
                if (currentSection != null)
                    yield return currentSection;
                currentSection = new Section(parent.Name)
                {
                    File = parent.File,
                    Line = parent.Line
                };
            }

            if (currentSection != null)
                currentSection.Add(e);
            else
                IniDiagnostic.EntryWithoutObject(e, parent);
        }

        if (currentSection != null) yield return currentSection;
    }
}
