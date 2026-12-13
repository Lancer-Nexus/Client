// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Collections.Generic;
using LibreLancer.Data.Schema.Goods;
using LibreLancer.Data.Schema.Equipment;
using LibreLancer.Data.Schema.Solar;
using LibreLancer.Data.Schema.Characters;
using LibreLancer.Data.Schema.Universe;
using LibreLancer.Data.Schema.Ships;
using LibreLancer.Data.Schema.Audio;
using LibreLancer.Data.Schema.Cameras;
using LibreLancer.Data.Schema.Effects;
using LibreLancer.Data.Schema.Fuses;
using LibreLancer.Data.Ini;
using LibreLancer.Data.Schema.Interface;
using LibreLancer.Data.IO;
using LibreLancer.Data.Schema.Constants;
using LibreLancer.Data.Schema.Fonts;
using LibreLancer.Data.Schema.GCS;
using LibreLancer.Data.Schema.InitialWorld;
using LibreLancer.Data.Schema.MBases;
using LibreLancer.Data.Schema.Missions;
using LibreLancer.Data.Schema.Mouse;
using LibreLancer.Data.Schema.NewCharDB;
using LibreLancer.Data.Schema.PetalDb;
using LibreLancer.Data.Schema.Pilots;
using LibreLancer.Data.Schema.RandomMissions;
using LibreLancer.Data.Schema.Voices;
using LibreLancer.Data.Schema.Storyline;
using LibreLancer.Data.Text;

namespace LibreLancer.Data.Schema;

public class FreelancerData
{
    //Config
    public DacomIni Dacom = null!;
    public FreelancerIni Freelancer;
    public FileSystem VFS;
    //Data
    public CameraIni Cameras = null!;
    public InfocardManager Infocards = null!;
    public SurfaceMapProfile SurfaceProfile = SurfaceMapProfile.Full;
    public SurfaceMapsIni SurfaceMaps = new();
    public EffectsIni Effects = null!;
    public JumpEffectsIni JumpEffects = new();
    public GateTunnelsIni GateTunnels = new();
    public ExplosionsIni Explosions = null!;
    public FuseIni Fuses = null!;
    public EquipmentIni? Equipment;
    public HpTypesIni HpTypes = null!;
    public LoadoutsIni Loadouts = null!;
    public SolararchIni Solar = null!;
    public StararchIni? Stars = null!;
    public BodypartsIni Bodyparts = null!;
    public CostumesIni Costumes = null!;
    public UniverseIni? Universe;
    public ShiparchIni? Ships;
    public AudioIni Audio = null!;
    public GoodsIni? Goods;
    public MarketsIni? Markets;
    public GraphIni Graphs = null!;
    public LightAnimIni LightAnimations = new();
    public TexturePanels EffectShapes = null!;
    public MouseIni Mouse = null!;
    public AsteroidArchIni Asteroids = null!;
    public FontsIni Fonts = null!;
    public RichFontsIni RichFonts = null!;
    public NewsIni News = null!;
    public PetalDbIni PetalDb = null!;
    public HudIni Hud = null!;
    public BaseNavBarIni BaseNavBar = null!;
    public MBasesIni? MBases;
    public NewCharDBIni NewCharDB = null!;
    public ContentDll ContentDll = null!;
    public InfocardMapIni InfocardMap = null!;
    public InitialWorldIni InitialWorld = null!;
    public FactionPropIni FactionProps = null!;
    public FormationsIni Formations = null!;
    public EmpathyIni Empathy = null!;
    public NavmapIni? Navmap = null!; //Extension
    public NPCShipIni? NPCShips;
    public PilotsIni Pilots = null!;

    // Discovery renamed several retail snake_case files to CamelCase without
    // underscores (pilots_story.ini -> PilotsStory.ini). The VFS is
    // case-insensitive but not underscore-insensitive, so prefer the Discovery
    // name and fall back to the retail one.
    private string? DataFile(string discovery, string retail)
    {
        var preferred = Freelancer.DataPath + discovery;
        if (VFS.FileExists(preferred))
            return preferred;
        var fallback = Freelancer.DataPath + retail;
        return VFS.FileExists(fallback) ? fallback : null;
    }
    public StateGraphDb StateGraphDb = null!;
    public KeymapIni Keymap = null!;
    public KeyListIni KeyList = null!;
    public RolloverIni Rollover = null!;
    public VoicesIni Voices = null!;
    public VoicePropertiesIni MsnVoiceProps = new();
    public ShipClassesIni ShipClasses = null!;
    public StorylineIni Storyline = null!;
    public Diff2MoneyIni Diff2Money = null!;
    public RankDiffIni RankDiff = null!;
    public VignetteParamsIni? VignetteParams;
    public GenericScriptsIni GenericScripts;
    public ConstantsIni Constants = new();
    public string? DataVersion;
    public bool Loaded = false;

    public bool LoadDacom = true;

    public SpecificNPCIni SpecificNPCs = null!;

    public MissionIni? LoadMissionIni(StoryMission item)
    {
        if (VFS.FileExists(Freelancer.DataPath + item.File))
        {
            var m = new MissionIni(Freelancer.DataPath + item.File, VFS);
            if (m.Info?.NpcShipFile != null)
            {
                m.ShipIni = new NPCShipIni(Freelancer.DataPath + m.Info.NpcShipFile, VFS);
            }

            return m;
        }

        return null;
    }


    public FreelancerData(FreelancerIni fli, FileSystem vfs)
    {
        Freelancer = fli;
        VFS = vfs;
    }

    public void LoadData()
    {
        if (Loaded)
            return;
        if (LoadDacom)
        {
            if (!string.IsNullOrEmpty(Freelancer.DacomPath)) {
                Dacom = new DacomIni(Freelancer.DacomPath, VFS);
            }
            else {
                // ReSharper disable once ObjectCreationAsStatement
                new MaterialMap(); //no dacom, make default global thing
                //todo: fix this
            }
        }

        var stringPool = new IniStringPool();

        // Extracted JSON texts overlay the DLL strings; a partial language keeps
        // the untranslated entries from the fallback language and the DLLs.
        JsonTextResources.Apply(VFS, Freelancer.Resources);
        Infocards = new InfocardManager(Freelancer.Resources);

        List<Action> tasks = [];

        void Run(Action a) => tasks.Add(a);

        Run(() =>
        {
            SurfaceMaps = new SurfaceMapsIni();
            SurfaceMaps.Load(Freelancer.SurfaceMapPaths, VFS, Freelancer.DataPath, stringPool, SurfaceProfile);
        });

        Run(() =>
        {
            Equipment = new EquipmentIni();
            Equipment.ParseAllInis(Freelancer.EquipmentPaths, this, stringPool);
        });
        Run(() =>
        {
            Solar = new SolararchIni();
            foreach (var file in Freelancer.SolarPaths)
            {
                Solar.AddSolararchIni(file, this, stringPool);
            }

            if (Freelancer.StarsPath != null)
                Stars = new StararchIni(Freelancer.StarsPath, VFS, stringPool);
            else
                Stars = new StararchIni(Freelancer.DataPath + "SOLAR\\stararch.ini", VFS, stringPool);
        });
        Run(() =>
        {
            Asteroids = new AsteroidArchIni();
            foreach (var ast in Freelancer.AsteroidPaths)
                Asteroids.AddFile(ast, VFS, stringPool);
        });
        Run(() =>
        {
            SpecificNPCs = new SpecificNPCIni();
            var specificNpc = DataFile("MISSIONS\\SpecificNpc.ini", "MISSIONS\\specific_npc.ini");
            if (specificNpc != null)
            {
                SpecificNPCs.AddFile(specificNpc, VFS, stringPool);
            }
        });
        Run(() =>
        {
            Loadouts = new LoadoutsIni();
            foreach (var lo in Freelancer.LoadoutPaths)
                Loadouts.AddLoadoutsIni(lo, this, stringPool);
        });
        Run(() =>
        {
            Universe = new UniverseIni(Freelancer.UniversePath!, this, stringPool);
            FLLog.Debug("Universe",
                $"path={Freelancer.UniversePath}; backing={VFS.GetBackingFileName(Freelancer.UniversePath!)}; bases={Universe.Bases.Count}; systems={Universe.Systems.Count}");
        });
        //Pilots
        Run(() =>
        {
            Pilots = new PilotsIni();
            var population = DataFile("MISSIONS\\PilotsPopulation.ini", "MISSIONS\\pilots_population.ini");
            if (population != null)
            {
                Pilots.AddFile(population, VFS, stringPool);
            }
            var story = DataFile("MISSIONS\\PilotsStory.ini", "MISSIONS\\pilots_story.ini");
            if (story != null)
            {
                Pilots.AddFile(story, VFS, stringPool);
            }
        });
        //Graphs
        Run(() =>
        {
            Graphs = new GraphIni();
            foreach (var g in Freelancer.GraphPaths)
                Graphs.AddGraphIni(g, VFS, stringPool);
        });
        Run(() =>
        {
            const string lightAnimPath = "FX\\lightanim.ini";
            var path = Freelancer.DataPath + lightAnimPath;
            LightAnimations = new LightAnimIni();
            if (VFS.FileExists(path))
                LightAnimations.Load(path, VFS, stringPool);
        });
        //Shapes
        Run(() =>
        {
            if (string.IsNullOrEmpty(Freelancer.EffectShapesPath))
                throw new Exception("Need one effect_shapes entry");
            EffectShapes = new TexturePanels(Freelancer.EffectShapesPath, VFS, stringPool);
        });
        //Effects
        Run(() =>
        {
            Effects = new EffectsIni();
            foreach (var fx in Freelancer.EffectPaths)
                Effects.AddIni(fx, VFS, stringPool);
        });
        Run(() =>
        {
            if (Freelancer.JumpEffectsPath is { } jumpEffectsPath && VFS.FileExists(jumpEffectsPath))
                JumpEffects.Load(jumpEffectsPath, VFS, stringPool);
            if (Freelancer.GateTunnelsPath is { } gateTunnelsPath && VFS.FileExists(gateTunnelsPath))
                GateTunnels.Load(gateTunnelsPath, VFS, stringPool);
        });
        Run(() =>
        {
            Explosions = new ExplosionsIni();
            foreach (var fx in Freelancer.ExplosionPaths)
                Explosions.AddFile(fx, VFS, stringPool);
        });
        Run(() =>
        {
            //Mouse
            Mouse = new MouseIni(Freelancer.MousePath, VFS, stringPool);
            //Fonts
            RichFonts = new RichFontsIni();
            foreach (var rf in Freelancer.RichFontPaths)
                RichFonts.AddRichFontsIni(rf, VFS, stringPool);
            Fonts = new FontsIni();
            foreach (var f in Freelancer.FontPaths)
                Fonts.AddFontsIni(f, VFS, stringPool);
        });
        Run(() =>
        {
            //PetalDb
            PetalDb = new PetalDbIni();
            foreach (var pt in Freelancer.PetalDbPaths)
                PetalDb.AddFile(pt, VFS, stringPool);
        });
        Run(() =>
        {
            //Hud
            Hud = new HudIni();
            if (string.IsNullOrEmpty(Freelancer.HudPath)) throw new Exception("Need one hud path");
            Hud.AddIni(Freelancer.HudPath, VFS, stringPool);
            //navbar.ini
            BaseNavBar = new BaseNavBarIni(Freelancer.DataPath, VFS, stringPool);
            if (!string.IsNullOrEmpty(Freelancer.NavmapPath))
                Navmap = new NavmapIni(Freelancer.NavmapPath, VFS, stringPool);
        });
        Run(() =>
        {
            InfocardMap = new InfocardMapIni();
            InfocardMap.AddMap(Freelancer.DataPath + "/INTERFACE/infocardmap.ini", VFS, stringPool);
        });
        Run(() =>
        {
            //mbases.ini
            MBases = new MBasesIni();
            if (Freelancer.MBasesPaths is { Count: > 0 })
            {
                foreach (var f in Freelancer.MBasesPaths)
                    MBases.AddFile(f, VFS, stringPool);
            }
            else
            {
                MBases.AddFile(Freelancer.DataPath + "MISSIONS\\mbases.ini", VFS, stringPool);
            }
        });
        Run(() =>
        {
            Formations = new FormationsIni();
            if (VFS.FileExists(Freelancer.DataPath + "MISSIONS\\formations.ini"))
            {
                Formations.AddFile(Freelancer.DataPath + "MISSIONS\\formations.ini", VFS, stringPool);
            }
        });
        Run(() =>
        {
            Voices = new VoicesIni();
            foreach (var voice in Freelancer.VoicePaths)
                Voices.AddVoicesIni(voice, VFS, stringPool);
        });
        Run(() =>
        {
            var voice = DataFile("MISSIONS\\VoiceProperties.ini", "MISSIONS\\voice_properties.ini");
            if (voice != null)
            {
                MsnVoiceProps.AddIni(voice, VFS, stringPool);
            }
        });
        Run(() =>
        {
            News = new NewsIni();
            if (VFS.FileExists(Freelancer.DataPath + "MISSIONS\\news.ini"))
            {
                News.AddNewsIni(Freelancer.DataPath + "MISSIONS\\news.ini", VFS, stringPool);
            }
        });
        Run(() =>
        {
            Fuses = new FuseIni();
            foreach (var fi in Freelancer.FusePaths)
                Fuses.AddFuseIni(fi, VFS, stringPool);
        });
        //newchardb
        Run(() =>
        {
            NewCharDB = new NewCharDBIni();
            foreach (var nc in Freelancer.NewCharDBPaths)
                NewCharDB.AddNewCharDBIni(nc, VFS, stringPool);
        });
        Run(() =>
        {
            Bodyparts = new BodypartsIni(Freelancer.BodypartsPath!, this, stringPool);
            Costumes = new CostumesIni(Freelancer.CostumesPath!, VFS, stringPool);
        });
        Run(() =>
        {
            Audio = new AudioIni();
            foreach (var snd in Freelancer.SoundPaths)
                Audio.AddIni(snd, VFS, stringPool);
        });
        Run(() =>
        {
            Ships = new ShiparchIni();
            Ships.ParseAllInis(Freelancer.ShiparchPaths, this, stringPool);
        });
        Run(() =>
        {
            Goods = new GoodsIni();
            foreach (var gd in Freelancer.GoodsPaths)
                Goods.AddGoodsIni(gd, VFS, stringPool);
        });
        Run(() =>
        {
            Markets = new MarketsIni();
            foreach (var mkt in Freelancer.MarketsPaths)
                Markets.AddMarketsIni(mkt, VFS, stringPool);
        });
        Run(() =>
        {
            if (VFS.FileExists(Freelancer.DataPath + "missions\\npcships.ini"))
                NPCShips = new NPCShipIni(Freelancer.DataPath + "missions\\npcships.ini", VFS, stringPool);
        });
        Run(() =>
        {
            Cameras = new CameraIni(Freelancer.CamerasPath, VFS, stringPool);
        });
        Run(() =>
        {
            HpTypes = new HpTypesIni();
            HpTypes.LoadDefault();
        });
        Run(() =>
        {
            Keymap = new KeymapIni(Freelancer.DataPath + "interface\\keymap.ini", VFS, stringPool);
            KeyList = new KeyListIni(Freelancer.DataPath + "interface\\keylist.ini", VFS, stringPool);
            Rollover = new RolloverIni();
            Rollover.AddFile(Freelancer.DataPath + "interface\\rollover.ini", VFS);
        });
        Run(() =>
        {
            InitialWorld = new InitialWorldIni();
            InitialWorld.AddFile(Freelancer.DataPath + "initialworld.ini", VFS, stringPool);
        });
        Run(() =>
        {
            FactionProps = new FactionPropIni();
            var factionProp = DataFile("missions\\FactionProp.ini", "missions\\faction_prop.ini");
            if (factionProp != null)
            {
                FactionProps.AddFile(factionProp, VFS, stringPool);
            }
        });
        Run(() =>
        {
            Empathy = new EmpathyIni();
            Empathy.AddFile(Freelancer.DataPath + "missions\\empathy.ini", VFS, stringPool);
        });
        Run(() =>
        {
            StateGraphDb = new StateGraphDb(Freelancer.DataPath + "AI\\state_graph.db", VFS);
        });
        Run(() =>
        {
            Storyline = new StorylineIni();
            Storyline.AddDefault();
        });
        Run(() =>
        {
            if (VFS.FileExists(Freelancer.DataPath + "randommissions\\vignetteparams.ini"))
            {
                VignetteParams = new();
                VignetteParams.AddFile(Freelancer.DataPath + "randommissions\\vignetteparams.ini", VFS);
            }
        });
        Run(() =>
        {
            Diff2Money = new();
            if (VFS.FileExists(Freelancer.DataPath + "randommissions\\diff2money.ini"))
            {
                Diff2Money.AddFile(Freelancer.DataPath + "randommissions\\diff2money.ini", VFS);
            }
        });
        Run(() =>
        {
            RankDiff = new();
            if (VFS.FileExists(Freelancer.DataPath + "missions\\rankdiff.ini"))
            {
                RankDiff.AddFile(Freelancer.DataPath + "missions\\rankdiff.ini", VFS);
            }
        });
        Run(() =>
        {
            GenericScripts = new();
            if (VFS.FileExists(Freelancer.DataPath + "scripts\\gcs\\genericscripts.ini"))
            {
                GenericScripts.AddFile(Freelancer.DataPath + "scripts\\gcs\\genericscripts.ini", VFS, stringPool);
            }
        });
        Run(() =>
        {
            ShipClasses = new();
            if (VFS.FileExists(Freelancer.DataPath + "missions\\shipclasses.ini"))
            {
                ShipClasses.AddFile(Freelancer.DataPath + "missions\\shipclasses.ini", VFS, stringPool);
            }
        });
        Run(() =>
        {
            ContentDll = new ContentDll();
            var contentDllPath = VFS.FileExists("content.dll")
                ? "content.dll"
                : "DLLS\\BIN\\content.dll";
            if (VFS.FileExists(contentDllPath))
                ContentDll.Load(VFS.ReadAllBytes(contentDllPath));
            if (!string.IsNullOrEmpty(Freelancer.DataVersion))
                DataVersion = Freelancer.DataVersion;
            else
                DataVersion = "FL-1";
        });
        Run(() =>
        {
            if (!string.IsNullOrEmpty(Freelancer.ConstantsPath) &&
                VFS.FileExists(Freelancer.DataPath + Freelancer.ConstantsPath))
            {
                Constants.AddIni(Freelancer.DataPath + Freelancer.ConstantsPath, VFS, stringPool);
            }
        });
        using var pool = new ParallelActionRunner(Environment.ProcessorCount);
        pool.RunActions(x => tasks[x](), tasks.Count);
        Loaded = true;
    }
}