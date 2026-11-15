// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Numerics;
using System.Collections.Generic;
using LibreLancer.Data;
using LibreLancer.Data.GameData.Archetypes;
using LibreLancer.Data.Schema.Effects;

namespace LibreLancer.Data.GameData.World;

public class SystemObject : NicknameItem
{
    public int IdsName;
    public int IdsInfo;
    public Base? Base; //used for linking IdsInfo
    public Archetype? Archetype;
    public Sun? Star;
    public Vector3 Position = Vector3.Zero;
    public Vector3 Spin = Vector3.Zero;
    public Quaternion Rotation = Quaternion.Identity;
    public ObjectLoadout? Loadout;
    public DockAction? Dock;
    public Faction? Reputation;
    public VisitFlags Visit;

    public int TradelaneSpaceName;
    public int IdsLeft;
    public int IdsRight;

    //Properties not yet used in game, but copied from ini for round trip support
    public Pilot? Pilot;
    public Faction? Faction;
    public int DifficultyLevel;
    public string? Behavior; //Unused? Always NOTHING in vanilla
    public float AtmosphereRange;
    public string? MsgIdPrefix;
    public Color4? BurnColor;
    public Color4? AmbientColor;
    public string? Parent;
    public string? Voice;
    public string[]? SpaceCostume;
    public string? JumpEffect;
    public JumpGateEffect? JumpEffectData;
    public GateTunnel? GateTunnelData;
    public string? RingZone;
    public string? RingFile;
    public Zone? RingBounds;
    public Color4 RingColor = Color4.White;
    public float RingOpacity = 0.7f;
    public float RingInnerEdge = 0.1f;
    public float RingOuterEdge = 0.3f;
    public int RingSegments = 64;
    public TextureShape? RingTextureShape;
    public TextureShape? RingDetailTextureShape;
    public string[] RingTextureLibraries = [];
    public Dictionary<string, TextureShape> RingTextureShapes = new(StringComparer.OrdinalIgnoreCase);
    public Vector2 RingDetailTile = Vector2.One;
    public Vector2? RingFadeRange;
    public float RingTransitionDistance;
    public int RingPuffCount;
    public int RingPuffRadius;
    public int RingPuffMaxDistance;
    public Color3f RingPuffColorA;
    public Color3f RingPuffColorB;
    public float RingPuffMaxAlpha = 1;
    public List<string> RingPuffShapes = [];
    public int[] RingPuffWeights = [];
    public float RingPuffDrift;
    public Vector2 RingPuffNearFade;

    //Editor only
    public string? Comment;

    public SystemObject Clone()
    {
        var o = (SystemObject)MemberwiseClone();
        o.SpaceCostume = SpaceCostume.ShallowCopy()!;
        return o;
    }

    public SystemObject ()
    {
    }
}
