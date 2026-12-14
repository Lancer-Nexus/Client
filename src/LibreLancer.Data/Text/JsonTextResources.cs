using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using LibreLancer.Data.Dll;
using LibreLancer.Data.IO;

namespace LibreLancer.Data.Text;

/// <summary>
/// Overlays text from the extracted JSON resource files onto the DLL-backed
/// <see cref="ResourceDll"/> list.
///
/// The extractor (Data/tools/extract_text_resources.py) writes
/// <c>texts/manifest.json</c> plus one file per (DLL, language) below
/// <c>texts/&lt;language&gt;/</c>. Each entry keeps the DLL order from
/// <c>[Resources]</c>, and the client composes ids as
/// <c>order * 65536 + localId</c>, exactly like the DLL parser does.
///
/// Language resolution follows language -> default language -> DLL text, so a
/// partial translation keeps the untranslated strings instead of blanking them.
/// </summary>
public static class JsonTextResources
{
    /// <summary>Language requested by the configuration or command line; null uses the manifest default.</summary>
    public static string? RequestedLanguage { get; set; }

    /// <summary>Directory name below the data root that holds the extracted JSON.</summary>
    public const string DirectoryName = "texts";

    public sealed record Result(int Strings, int Infocards, string Language, string? FallbackLanguage);

    private readonly record struct Counts(int Strings, int Infocards);

    public static Result? Apply(FileSystem vfs, List<ResourceDll> resources)
    {
        if (resources.Count == 0)
        {
            return null;
        }

        var manifestPath = DirectoryName + "/manifest.json";
        if (!vfs.FileExists(manifestPath))
        {
            return null;
        }

        string defaultLanguage;
        List<(int Order, string File, string Language)> entries = [];
        try
        {
            using var manifest = JsonDocument.Parse(vfs.ReadAllBytes(manifestPath));
            var root = manifest.RootElement;
            defaultLanguage = root.TryGetProperty("defaultLanguage", out var fallback)
                ? fallback.GetString() ?? "en"
                : "en";
            if (root.TryGetProperty("resources", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in list.EnumerateArray())
                {
                    if (!item.TryGetProperty("order", out var order) ||
                        !item.TryGetProperty("file", out var file))
                    {
                        continue;
                    }

                    var entryLanguage = item.TryGetProperty("language", out var lang)
                        ? lang.GetString() ?? defaultLanguage
                        : defaultLanguage;
                    entries.Add((order.GetInt32(), file.GetString() ?? "", entryLanguage));
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or FormatException)
        {
            FLLog.Warning("Text", $"Could not read {manifestPath}: {ex.Message}");
            return null;
        }

        if (entries.Count == 0)
        {
            return null;
        }

        var language = string.IsNullOrWhiteSpace(RequestedLanguage) ? defaultLanguage : RequestedLanguage!;
        string? fallbackLanguage = null;
        if (!string.Equals(language, defaultLanguage, StringComparison.OrdinalIgnoreCase))
        {
            // A language is available when at least one listed resource file exists
            // for it; the manifest itself always describes the extracted language.
            var available = entries.Any(e =>
                vfs.FileExists($"{DirectoryName}/{language}/{FilePart(e.File)}"));
            if (!available)
            {
                FLLog.Warning("Text", $"No JSON texts for '{language}'; using '{defaultLanguage}'");
                language = defaultLanguage;
            }
            else
            {
                fallbackLanguage = defaultLanguage;
            }
        }

        var strings = 0;
        var infocards = 0;
        foreach (var entry in entries)
        {
            if (entry.Order < 0 || entry.Order >= resources.Count)
            {
                continue;
            }

            var target = resources[entry.Order];
            // manifest 'file' is relative to the texts root and already carries the
            // language directory; the requested language is applied separately.
            var fileName = FilePart(entry.File);
            if (fallbackLanguage != null)
            {
                var fallbackCounts = ApplyFile(vfs, fallbackLanguage, fileName, target);
                strings += fallbackCounts.Strings;
                infocards += fallbackCounts.Infocards;
            }

            var counts = ApplyFile(vfs, language, fileName, target);
            strings += counts.Strings;
            infocards += counts.Infocards;
        }

        FLLog.Info("Text",
            $"Applied {strings} strings and {infocards} infocards from JSON (language '{language}'" +
            (fallbackLanguage != null ? $", fallback '{fallbackLanguage}'" : "") + ")");
        return new Result(strings, infocards, language, fallbackLanguage);
    }

    private static string FilePart(string manifestPath) =>
        manifestPath.Contains('/')
            ? manifestPath[(manifestPath.LastIndexOf('/') + 1)..]
            : manifestPath;

    private static Counts ApplyFile(FileSystem vfs, string language, string file, ResourceDll target)
    {
        var path = $"{DirectoryName}/{language}/{file}";
        if (!vfs.FileExists(path))
        {
            return default;
        }

        var strings = 0;
        var infocards = 0;
        try
        {
            using var document = JsonDocument.Parse(vfs.ReadAllBytes(path));
            var root = document.RootElement;
            strings += Overlay(root, "strings", target.Strings);
            infocards += Overlay(root, "infocards", target.Infocards);
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            FLLog.Warning("Text", $"Could not read {path}: {ex.Message}");
        }

        return new Counts(strings, infocards);
    }

    private static int Overlay(JsonElement root, string property, Dictionary<int, string> target)
    {
        if (!root.TryGetProperty(property, out var table) || table.ValueKind != JsonValueKind.Object)
        {
            return 0;
        }

        var applied = 0;
        foreach (var entry in table.EnumerateObject())
        {
            if (!int.TryParse(entry.Name, out var id) || entry.Value.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            // An empty value means "not translated yet"; keep the fallback or DLL text.
            var text = entry.Value.GetString();
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            target[id] = text;
            applied++;
        }

        return applied;
    }
}