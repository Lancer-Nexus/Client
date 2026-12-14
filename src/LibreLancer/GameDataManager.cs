using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using LibreLancer.Data;
using LibreLancer.Data.GameData;
using LibreLancer.Data.GameData.World;
using LibreLancer.Data.IO;
using LibreLancer.Graphics;
using LibreLancer.Physics;
using LibreLancer.Resources;
using LibreLancer.Utf.Anm;

namespace LibreLancer;

public class GameDataManager
{
    public ResourceManager Resources;
    private GameResourceManager? glResource;
    public GameItemDb Items;

    public FileSystem VFS => Items.VFS;

    private AnmFile? characterAnimations;

    public GameDataManager(GameItemDb items, ResourceManager resources)
    {
        Resources = resources;
        Items = items;
        glResource = Resources as GameResourceManager;
    }

    public void LoadData(IUIThread? ui, bool preloadCharacterAnimations = false, Action? onIniLoaded = null)
    {
        Items.LoadData(() =>
        {
            Resources.SurfaceMaps = Items.Ini.SurfaceMaps;
            if (glResource != null && ui != null)
            {
                var preloadFiles = Items.Ini.EffectShapes.Files.AsEnumerable();
                if (Items.Ini.Stars != null)
                {
                    // stararch.ini [Texture] sections declare the sun texture library
                    // (fx\sun.txm: stripe_narrow, sunglow, lensglow1 ...). It is never
                    // referenced by a .mat, so without an explicit preload the sun
                    // glow/spines bind an untextured white quad and render as hard
                    // rectangles.
                    preloadFiles = preloadFiles.Concat(
                        Items.Ini.Stars.TextureFiles.SelectMany(texture => texture.Files));
                }

                glResource.AddPreload(
                    preloadFiles.Select(txmfile => Items.DataPath(txmfile)).Where(x => x != null)
                        .OfType<string>()
                );

                foreach (var shape in Items.Ini.EffectShapes.Shapes)
                {
                    glResource.AddShape(shape.Key, shape.Value);
                }

                if (Items.Ini.Stars != null)
                {
                    foreach (var shape in Items.Ini.Stars.TextureFiles.SelectMany(x => x.Shapes))
                    {
                        if (!glResource.TryGetShape(shape, out _))
                        {
                            glResource.AddShape(shape,
                                new TextureShape(shape, shape, new RectangleF(0, 0, 1, 1)));
                        }
                    }
                }

                ui.QueueUIThread(() => glResource.Preload());
            }

            if (ui != null && onIniLoaded != null)
            {
                ui.QueueUIThread(onIniLoaded);
            }

            if (preloadCharacterAnimations)
            {
                GetCharacterAnimations();
            }
        });
    }

    public AnmFile GetCharacterAnimations()
    {
        if (characterAnimations != null)
        {
            return characterAnimations;
        }

        characterAnimations = new AnmFile();
        var stringTable = new StringDeduplication();

        foreach (var path in Items.Ini.Bodyparts.Animations.Select(file => Items.DataPath(file)).Where(x => x != null)
                     .OfType<string>())
        {
            using var stream = Items.VFS.Open(path);
            AnmFile.ParseToTable(characterAnimations.Scripts, characterAnimations.Buffer, stringTable, stream, path);
        }

        characterAnimations.Buffer.Commit();

        return characterAnimations;
    }

    public IEnumerable<Maneuver> GetManeuvers()
    {
        return Items.Ini.Hud.Maneuvers.Select(m => new Maneuver()
        {
            Action = m.Action,
            InfocardA = GetString(m.InfocardA),
            InfocardB = GetString(m.InfocardB),
            ActiveModel = m.ActiveModel,
            InactiveModel = m.InactiveModel,
        });
    }

    public Texture2D? GetSplashScreen()
    {
        const string splashTextureFileName = "startupscreen.tga";
        const string splashTextureFileNameLarge = "startupscreen_1280.tga";

        if (glResource is null)
        {
            return null;
        }

        if (glResource.TextureExists(splashTextureFileNameLarge))
        {
            return Resources.FindTexture(splashTextureFileNameLarge) as Texture2D;
        }

        if (glResource.TextureExists(splashTextureFileName))
        {
            return Resources.FindTexture(splashTextureFileName) as Texture2D;
        }

        if (Items.VFS.FileExists(Items.Ini.Freelancer.DataPath + $"INTERFACE/INTRO/IMAGES/{splashTextureFileNameLarge}"))
        {
            glResource.AddTexture(
                splashTextureFileNameLarge,
                Items.DataPath($"INTERFACE/INTRO/IMAGES/{splashTextureFileNameLarge}")!
            );

            return glResource.FindTexture(splashTextureFileNameLarge) as Texture2D;
        }

        if (Items.VFS.FileExists(Items.Ini.Freelancer.DataPath + $"INTERFACE/INTRO/IMAGES/{splashTextureFileName}"))
        {
            glResource.AddTexture(
                splashTextureFileName,
                Items.DataPath($"INTERFACE/INTRO/IMAGES/{splashTextureFileName}")!
            );

            return glResource.FindTexture(splashTextureFileName) as Texture2D;
        }

        FLLog.Error("Splash", "Splash screen not found");
        return Resources.WhiteTexture;
    }

    private void PreloadSur(IDrawable dr, ResourceManager res)
    {
        if (dr is not IRigidModelFile rm)
        {
            return;
        }

        var mdl = rm.CreateRigidModel(res is GameResourceManager, res);
        var surpath = Path.ChangeExtension(mdl.Path, ".sur");
        if (!Items.VFS.FileExists(surpath))
        {
            return;
        }

        var cvx = res.ConvexCollection.UseFile(surpath);

        if (mdl.Source == RigidModelSource.SinglePart)
        {
            res.ConvexCollection.CreateShape(cvx, new ConvexShapeId(0, 0));
        }
        else
        {
            foreach (var p in mdl.AllParts)
                res.ConvexCollection.CreateShape(cvx, new ConvexShapeId(0, CrcTool.FLModelCrc(p.Name)));
        }
    }

    public void PreloadObjects(PreloadObject[]? objs, ResourceManager? resources = null)
    {
        resources ??= Resources;
        if (objs == null)
        {
            return;
        }

        foreach (var o in objs)
        {
            switch (o.Type)
            {
                case PreloadType.Ship:
                {
                    foreach (var v in o.Values)
                    {
                        var sh = Items.Ships.Get(v);
                        sh?.ModelFile?.LoadFile(resources);
                    }

                    break;
                }
                case PreloadType.Equipment:
                {
                    foreach (var v in o.Values)
                    {
                        var eq = Items.Equipment.Get(v);
                        eq?.ModelFile?.LoadFile(resources);
                    }

                    break;
                }
            }
        }
    }

    private bool cursorsDone = false;

    public void PopulateCursors()
    {
        if (cursorsDone)
        {
            return;
        }

        cursorsDone = true;

        Resources.LoadResourceFile(Items.DataPath(Items.Ini.Mouse.TxmFile!)!);

        foreach (var lc in Items.Ini.Mouse.Cursors)
        {
            var shape = Items.Ini.Mouse.Shapes.First(arg => arg.Name!.Equals(lc.Shape, StringComparison.OrdinalIgnoreCase));
            var cur = new Cursor
            {
                Nickname = lc.Nickname,
                Scale = lc.Scale,
                Spin = lc.Spin,
                Color = lc.Color,
                Hotspot = lc.Hotspot,
                Dimensions = shape.Dimensions,
                Texture = Items.Ini.Mouse.TextureName
            };

            glResource?.AddCursor(cur, cur.Nickname);
        }
    }

    public IEnumerable<Data.Schema.Audio.AudioEntry> AllSounds => Items.Ini.Audio.Entries;

    public Data.Schema.Audio.AudioEntry? GetAudioEntry(string id)
    {
        var audio = Items.Ini.Audio.Entries.FirstOrDefault((arg) =>
            string.Equals(arg.Nickname, id, StringComparison.InvariantCultureIgnoreCase));

        if (audio == null)
        {
            FLLog.Warning("Audio", $"Audio entry '{id}' not found");
        }

        return audio;
    }

    // Only the file name is renamed; directories keep their spelling.
    private static string ReplaceFileNameSpaces(string path)
    {
        var separator = path.LastIndexOfAny(new[] { '\\', '/' });
        return separator < 0
            ? path.Replace(' ', '_')
            : path[..(separator + 1)] + path[(separator + 1)..].Replace(' ', '_');
    }

    public Stream? GetAudioStream(string id)
    {
        var audio = Items.Ini.Audio.Entries.FirstOrDefault((arg) =>
            string.Equals(arg.Nickname, id, StringComparison.InvariantCultureIgnoreCase));

        if (audio != null)
        {
            var path = Items.DataPathRaw(audio.File);
            if (Items.VFS.FileExists(path))
            {
                return Items.VFS.Open(path);
            }
            // Discovery ships most retail .wav assets converted to .ogg, and renames the
            // spaced retail names to underscores (audio\sounds\fx\med explo 1.wav is
            // med_explo_1.ogg). Try the extension and the file name separately.
            var candidates = new List<string>();
            if (path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                candidates.Add(path[..^4] + ".ogg");
            if (path.Contains(' '))
            {
                var underscored = ReplaceFileNameSpaces(path);
                candidates.Add(underscored);
                if (underscored.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                    candidates.Add(underscored[..^4] + ".ogg");
            }
            foreach (var candidate in candidates)
            {
                if (Items.VFS.FileExists(candidate))
                {
                    FLLog.Debug("GameData", $"Audio file {path} resolved to {candidate}");
                    return Items.VFS.Open(candidate);
                }
            }

            FLLog.Error("GameData", $"Audio file {path} not found");
            return null;
        }

        FLLog.Warning("Audio", $"Audio entry '{id}' not found");
        return null;

    }

    public string? GetVoicePath(string id)
    {
        return Items.DataPath("AUDIO\\" + id + ".utf");
    }

    public string? GetInfocardText(int id, FontManager fonts)
    {
        var res = Items.Ini.Infocards.GetXmlResource(id);
        return res == null ? null : Infocards.RDLParse.Parse(res).ExtractText();
    }

    public Infocards.Infocard GetInfocard(int id)
    {
        return Infocards.RDLParse.Parse(Items.Ini.Infocards.GetXmlResource(id));
    }

    public bool GetRelatedInfocard(int ogId, [MaybeNullWhen(false)] out Infocards.Infocard ic)
    {
        ic = null;

        if (!Items.Ini.InfocardMap.Map.TryGetValue(ogId, out int newId))
        {
            return false;
        }

        ic = GetInfocard(newId);
        return true;

    }

    public string GetString(int id)
    {
        return Items.Ini.Infocards.GetStringResource(id);
    }

    public IntroScene GetIntroScene()
    {
        var rand = new Random();
        return Items.IntroScenes[rand.Next(0, Items.IntroScenes.Count)];
    }
#if DEBUG
        public IntroScene GetIntroSceneSpecific(int i)
        {
            if (i > Items.IntroScenes.Count)
                return null;
            return Items.IntroScenes[i];
        }
#endif

    public IEnumerator<object?> LoadSystemResources(StarSystem sys)
    {
        if (Items.Ini.Stars != null)
        {
            foreach (var txmFile in Items.Ini.Stars.TextureFiles
                         .SelectMany(x => x.Files))
            {
                Resources.LoadResourceFile(Items.DataPath(txmFile));
            }
        }

        yield return null;
        sys.StarsBasic?.LoadFile(Resources);
        sys.StarsComplex?.LoadFile(Resources);
        sys.StarsNebula?.LoadFile(Resources);
        yield return null;
        long a = 0;

        if (glResource != null)
        {
            foreach (var obj in sys.Objects)
            {
                obj.Archetype?.ModelFile?.LoadFile(glResource);
                if (a % 3 == 0)
                {
                    yield return null;
                }

                a++;
            }
        }

        foreach (var resFile in sys.ResourceFiles)
        {
            Resources.LoadResourceFile(resFile);
            if (a % 3 == 0)
            {
                yield return null;
            }

            a++;
        }
    }

    public void LoadAllSystem(StarSystem system)
    {
        var iterator = LoadSystemResources(system);

        while (iterator.MoveNext())
        {
        }
    }

    public (ModelResource?, float[]?) GetSolar(string solar)
    {
        var at = Items.Archetypes.Get(solar);
        return (at?.ModelFile?.LoadFile(Resources), at?.LODRanges);
    }

    public IDrawable? GetProp(string prop)
    {
        if (Items.Ini.PetalDb.Props.TryGetValue(prop, out var path))
        {
            return Resources.GetDrawable(Items.DataPath(path))?.Drawable;
        }

        FLLog.Error("PetalDb", "No prop exists: " + prop);
        return null;
    }

    public IDrawable? GetCart(string cart)
    {
        return Resources.GetDrawable(Items.DataPath(Items.Ini.PetalDb.Carts[cart]))?.Drawable;
    }

    public IDrawable? GetRoom(string room)
    {
        return Resources.GetDrawable(Items.DataPath(Items.Ini.PetalDb.Rooms[room]))?.Drawable;
    }

    public Dictionary<string, string> GetBaseNavbarIcons()
    {
        return Items.Ini.BaseNavBar.Navbar;
    }

    public string? GetCostumeForNPC(string npc)
    {
        return Items.Ini.SpecificNPCs.Npcs
            .FirstOrDefault(x => string.Equals(x?.Nickname, npc, StringComparison.OrdinalIgnoreCase))
            ?.BaseAppr;
    }
}
