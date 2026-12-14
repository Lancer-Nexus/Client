// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using LibreLancer;
using LibreLancer.Graphics;
using LibreLancer.Utf.Cmp;

namespace LibreLancer.Render
{
	public class CommandBuffer : IDisposable
	{
        private const int INITIAL_TRANSPARENT_COMMANDS = 16384;

		// public List<RenderCommand> Commands = new List<RenderCommand>();
		// RenderCommand[] Commands = new RenderCommand[MAX_COMMANDS];
        private RenderCommand[] Transparents = new RenderCommand[INITIAL_TRANSPARENT_COMMANDS];
        private readonly KeyComparer transparentComparer;
        private int currentCommand = 0;
        private int transparentCommand = 0;
        private int depthOnlyDrawCalls;
        private int depthOnlyAlphaTestDrawCalls;
        private readonly List<string> depthOnlyAlphaTestTextures = [];
        private readonly List<string> depthOnlyAlphaTestSources = [];
        private RenderContext rstate;
        internal TransparentDrawCallGroup ProfileDrawCallGroup { get; set; }
        public StorageBuffer BonesBuffer;
        public int BonesMax;
        public int BonesOffset;
        public bool DepthOnlyPass;
        public int DepthOnlyDrawCalls => depthOnlyDrawCalls;
        public int DepthOnlyAlphaTestDrawCalls => depthOnlyAlphaTestDrawCalls;
        public string DepthOnlyAlphaTestTextureNames => string.Join(",", depthOnlyAlphaTestTextures);
        public string DepthOnlyAlphaTestSources => string.Join(",", depthOnlyAlphaTestSources);
        internal string? ShadowDepthDiagnosticSource { get; set; }
        public WorldMatrixBuffer WorldBuffer;
        public ICamera? Camera;
        public CommandBuffer(RenderContext context)
        {
            rstate = context;
            transparentComparer = new KeyComparer(Transparents);
            BonesBuffer = new StorageBuffer(context, 65536, 64);
            WorldBuffer = new WorldMatrixBuffer();
        }

        internal static bool ShouldQueueTransparentCommand(bool depthOnlyPass, bool transparent, float opacity) =>
            !depthOnlyPass && (transparent || opacity < 1);

        internal void ResetDepthOnlyDrawDiagnostics()
        {
            depthOnlyDrawCalls = 0;
            depthOnlyAlphaTestDrawCalls = 0;
            depthOnlyAlphaTestTextures.Clear();
            depthOnlyAlphaTestSources.Clear();
            ShadowDepthDiagnosticSource = null;
        }

        public void StartFrame(RenderContext rstate)
		{
			currentCommand = 0;
			transparentCommand = 0;
            ProfileDrawCallGroup = TransparentDrawCallGroup.Other;
            WorldBuffer.Reset();
            this.rstate = rstate;
		}

		public void AddCommand(
            RenderMaterial material,
            MaterialAnim? anim,
            WorldMatrixHandle world,
            Lighting lights,
            VertexBuffer buffer,
            float opacity,
            PrimitiveTypes primitive,
            int baseVertex,
            int start,
            int count,
            int layer,
            float z = 0,
            DfmSkinning? skinning = null,
            int offset = 0,
            int userData = 0,
            string? envMap = null)
		{
            if (count == 0)
            {
                throw new ArgumentException("count cannot be 0");
            }
			if (ShouldQueueTransparentCommand(DepthOnlyPass, material.IsTransparent, opacity))
			{
				ReserveTransparentCommand();
				Transparents[transparentCommand++] = new RenderCommand()
				{
                    Key = RenderCommand.MakeKey(RenderType.Transparent, material.Key, layer, z, offset),
					Source = material,
					MaterialAnim = anim,
					Lights = lights,
					Buffer = buffer,
					BaseVertex = baseVertex,
					Start = start,
					Count = count,
                    Type = RenderCommand.MakeType(RenderCmdType.Material, primitive),
                    World = world,
                    UserData = userData,
                    Hash = Unsafe.BitCast<float,int>(opacity),
                    EnvMap = envMap,
                    Bones = skinning == null ? null : BonesBuffer,
                    BoneOffset = skinning?.BufferOffset ?? 0,
                    DrawCallGroup = ProfileDrawCallGroup
                };
			}
			else
			{
                if (DepthOnlyPass)
                {
                    depthOnlyDrawCalls++;
                    if (material is Materials.BasicMaterial { AlphaTest: true })
                    {
                        depthOnlyAlphaTestDrawCalls++;
                        var diffuse = ((Materials.BasicMaterial)material).DtSampler;
                        if (!string.IsNullOrWhiteSpace(diffuse) && !depthOnlyAlphaTestTextures.Contains(diffuse,
                                StringComparer.OrdinalIgnoreCase))
                            depthOnlyAlphaTestTextures.Add(diffuse);
                        if (!string.IsNullOrWhiteSpace(ShadowDepthDiagnosticSource) &&
                            !depthOnlyAlphaTestSources.Contains(ShadowDepthDiagnosticSource,
                                StringComparer.OrdinalIgnoreCase))
                            depthOnlyAlphaTestSources.Add(ShadowDepthDiagnosticSource);
                    }
                }
                if (skinning != null)
                {
                    material.Bones = BonesBuffer;
                    material.BufferOffset = skinning.BufferOffset;
                }
                else
                {
                    material.Bones = null;
                }
                material.MaterialAnim = anim;
                material.World = world;
                material.EnvMap = envMap;
                var previousDepthOnlyPass = material.DepthOnlyPass;
                material.DepthOnlyPass = DepthOnlyPass;
                var previousCull = rstate.Cull;
                var previousCullFace = rstate.CullFace;
                if (previousCull && !material.DoubleSided && world.IsMirrored)
                    rstate.CullFace = previousCullFace == CullFaces.Back ? CullFaces.Front : CullFaces.Back;
                if (material.DoubleSided) rstate.Cull = false;
                try {
                    material.Use(rstate, buffer.VertexType, ref lights, userData);
                    try
                    {
                        if(baseVertex == -1) buffer.Draw(primitive, start, count);
                        else buffer.Draw(primitive, baseVertex, start, count);
                    }
                    catch (Exception drawException)
                    {
                        FLLog.Error("Renderer", $"Draw failed for material={material.GetType().FullName}, " +
                            $"materialKey={material.Key}, vertexType={buffer.VertexType.GetType().FullName}, " +
                            $"primitive={primitive}, baseVertex={baseVertex}, start={start}, count={count}: " +
                            drawException.Message);
                        throw;
                    }
                } finally {
                    try {
                        material.AfterDraw(rstate);
                    } finally {
                        material.DepthOnlyPass = previousDepthOnlyPass;
                        rstate.Cull = previousCull;
                        rstate.CullFace = previousCullFace;
                    }
                }
            }
		}
		public void AddCommandFade(
            RenderMaterial material,
            WorldMatrixHandle world,
            Lighting lights,
            VertexBuffer buffer,
            PrimitiveTypes primitive,
            int baseVertex,
            int start,
            int count,
            int layer,
            Vector2 fadeParams,
            float z = 0,
            int offset = 0,
            int userData = 0,
            MaterialAnim? anim = null)
		{
			ReserveTransparentCommand();
			Transparents[transparentCommand++] = new RenderCommand()
			{
                Key = RenderCommand.MakeKey(RenderType.Transparent, material.Key, layer, z, offset),
				Source = material,
				MaterialAnim = anim,
				Lights = lights,
				Buffer = buffer,
				Start = start,
				Count = count,
                Type = RenderCommand.MakeType(RenderCmdType.MaterialFade, primitive),
                BaseVertex = baseVertex,
                Hash = Unsafe.BitCast<float,int>(fadeParams.X),
				Index = Unsafe.BitCast<float, int>(fadeParams.Y),
				World = world,
                UserData = userData,
                DrawCallGroup = ProfileDrawCallGroup
            };
		}

        public void AddCommand(Billboards billboards, int hash, int index, int sortLayer, float z)
		{
			ReserveTransparentCommand();
			Transparents[transparentCommand++] = new RenderCommand()
			{
                Key = RenderCommand.MakeKey(RenderType.Transparent, 0, sortLayer, z, 0),
				Type = RenderCommand.MakeType(RenderCmdType.Billboard),
				Source = billboards,
				Hash = hash,
				Index = index,
                DrawCallGroup = TransparentDrawCallGroup.Billboards
            };
		}

		public void DrawOpaque(RenderContext context)
		{
            SortTransparent();
            FillBillboards();
		}

        private void FillBillboards()
		{
			for (var i = transparentCommand - 1; i >= 0; i--)
			{
				if (Transparents[cmdptr[i]].CmdType == RenderCmdType.Billboard)
				{
					var bb = (Billboards)Transparents[cmdptr[i]].Source;
					bb.FillIbo();
					break;
				}
			}
		}

        private void SortTransparent()
		{
			if (transparentCommand == 0)
				return;
			for (var i = 0; i < transparentCommand; i++)
			{
				cmdptr[i] = i;
			}
			Array.Sort<int>(cmdptr, 0, transparentCommand, transparentComparer);
			for (var i = transparentCommand - 1; i >= 0; i--)
			{
				if (Transparents[cmdptr[i]].CmdType == RenderCmdType.Billboard)
				{
					var bb = (Billboards)Transparents[cmdptr[i]].Source;
					bb.AddIndices(Transparents[cmdptr[i]].Index);
				}
			}
		}

        private int[] cmdptr = new int[INITIAL_TRANSPARENT_COMMANDS];
        private int transparentCount = 0;
		internal int TransparentCommandCount => transparentCommand;
		internal int TransparentCommandCapacity => Transparents.Length;
		internal int TransparentSortCapacity => cmdptr.Length;
		internal TransparentCommandCounts GetTransparentCommandCounts() =>
			CountTransparentCommands(Transparents.AsSpan(0, transparentCommand));

		internal static TransparentCommandCounts CountTransparentCommands(ReadOnlySpan<RenderCommand> commands)
		{
			var materials = 0;
			var fades = 0;
			var overrides = 0;
			var billboards = 0;
			foreach (var command in commands)
			{
				switch (command.CmdType)
				{
					case RenderCmdType.Material: materials++; break;
					case RenderCmdType.MaterialFade: fades++; break;
					case RenderCmdType.MaterialOverride: overrides++; break;
					case RenderCmdType.Billboard: billboards++; break;
					default:
						throw new InvalidOperationException($"Unknown transparent render command type: {command.CmdType}");
				}
			}
			return new TransparentCommandCounts(materials, fades, overrides, billboards);
		}
		private void ReserveTransparentCommand()
		{
			if (transparentCommand == int.MaxValue)
				throw new InvalidOperationException("Transparent render-command limit was exceeded");
			var required = transparentCommand + 1;
			if (required <= Transparents.Length)
				return;
			var capacity = GetExpandedCapacity(Transparents.Length, required);
			Array.Resize(ref Transparents, capacity);
			Array.Resize(ref cmdptr, capacity);
			transparentComparer.UpdateCommands(Transparents);
		}

		internal static int GetExpandedCapacity(int currentCapacity, int requiredCapacity)
		{
			if (currentCapacity < 0)
				throw new ArgumentOutOfRangeException(nameof(currentCapacity));
			if (requiredCapacity < 0)
				throw new ArgumentOutOfRangeException(nameof(requiredCapacity));
			if (requiredCapacity <= currentCapacity)
				return currentCapacity;

			var capacity = Math.Max(currentCapacity, 16);
			while (capacity < requiredCapacity)
			{
				if (capacity > int.MaxValue / 2)
					return requiredCapacity;
				capacity *= 2;
			}
			return capacity;
		}

		public void DrawTransparent(RenderContext context)
		{
			var profileDrawCalls = context.GpuTimingEnabled;
		  	Billboards? lastbb = null;
			for (var i = transparentCommand - 1; i >= 0; i--)
			{
				if (lastbb != null && Transparents[cmdptr[i]].CmdType != RenderCmdType.Billboard)
				{
					FlushBillboards(lastbb, context, profileDrawCalls);
					lastbb = null;
				}
				lastbb = (Transparents[cmdptr[i]].Source as Billboards);
				var command = Transparents[cmdptr[i]];
				var before = profileDrawCalls ? VertexBuffer.TotalDrawcalls : 0;
				command.Run(context);
				if (profileDrawCalls && command.CmdType != RenderCmdType.Billboard)
					GpuPassProfile.AddTransparentDrawCalls(command.DrawCallGroup,
						VertexBuffer.TotalDrawcalls - before);
			}
			if (lastbb != null)
				FlushBillboards(lastbb, context, profileDrawCalls);
		}

		private static void FlushBillboards(Billboards billboards, RenderContext context, bool profileDrawCalls)
		{
			var before = profileDrawCalls ? VertexBuffer.TotalDrawcalls : 0;
			billboards.FlushCommands(context);
			if (profileDrawCalls)
				GpuPassProfile.AddTransparentDrawCalls(TransparentDrawCallGroup.Billboards,
					VertexBuffer.TotalDrawcalls - before);
		}

        public void Dispose()
        {
            BonesBuffer.Dispose();
            WorldBuffer.Dispose();
        }

	}

	internal readonly record struct TransparentCommandCounts(int Materials = 0, int Fades = 0,
		int Overrides = 0, int Billboards = 0)
	{
		public int Total => Materials + Fades + Overrides + Billboards;
	}

    internal class KeyComparer : IComparer<int>
	{
        private RenderCommand[] cmds;
		public KeyComparer(RenderCommand[] commands)
		{
			cmds = commands;
		}
		public void UpdateCommands(RenderCommand[] commands) => cmds = commands;
		public int Compare(int x, int y)
		{
            return cmds[x].Key.CompareTo(cmds[y].Key);
		}
	}
	public enum RenderCmdType : byte
	{
		Material,
        MaterialFade,
        MaterialOverride,
		Billboard
	}

    public enum RenderType
    {
        Opaque,
        Transparent,
    }
	public struct RenderCommand
	{
        private static ulong float2index(float f)
        {
            var i = BitConverter.SingleToInt32Bits(f);
            var mask = (uint)(-(i >> 31)) | 0x80000000;
            return (ulong) (i ^ mask);
        }
        public static ulong MakeKey(RenderType type, int matKey, int sortlayer, float z, int index)
        {
            if (type == RenderType.Transparent)
            {
                return (2UL << 62) | ((ulong) sortlayer << 54) | float2index(-z) << 22 | ((ulong) index & 0x3fffff);
            }
            else if (type == RenderType.Opaque)
            {
                return (ulong) matKey;
            }
            else
            {
                return (1UL << 62); // starsphere
            }
        }

        public static byte MakeType(RenderCmdType cmdType, PrimitiveTypes prims = PrimitiveTypes.Points)
        {
            return (byte) (((byte)cmdType << 4) | (byte) prims);
        }

        public ulong Key;
		public byte Type;
		public object Source;
        public WorldMatrixHandle World;
		public VertexBuffer Buffer;
		public int BaseVertex;
		public int Start;
		public int Count;
        public Lighting Lights;
        public MaterialAnim? MaterialAnim;
		public int Hash;
		public int Index;
        public int UserData;
        public string? EnvMap;
        public StorageBuffer? Bones;
        public int BoneOffset;
        internal TransparentDrawCallGroup DrawCallGroup;

        public RenderCmdType CmdType => (RenderCmdType) (Type >> 4);
        public PrimitiveTypes Primitive => (PrimitiveTypes) (Type & 0xF);
		public override string ToString()
		{
			return string.Format("[Key: {0}]", Key);
		}
		public unsafe void Run(RenderContext context)
        {
            if (CmdType >= RenderCmdType.Billboard)
            {
                var Billboards = (Billboards)Source;
                Billboards.Render(Index, Hash, context);
            }
            else
			{
				var Material = (RenderMaterial)Source;
				if (Material == null)
					return;
				Material.MaterialAnim = MaterialAnim;
				Material.World = World;
                Material.OpacityMultiplier = 1;
                Material.EnvMap = EnvMap;
                Material.Bones = Bones;
                Material.BufferOffset = BoneOffset;
                var materialFade = CmdType == RenderCmdType.MaterialFade;
                Material.SetFadeState(materialFade,
                    materialFade ? Unsafe.BitCast<int, float>(Hash) : 0,
                    materialFade ? Unsafe.BitCast<int, float>(Index) : 0);
                if (materialFade)
				{
                    Material.OpacityMultiplier = 1;
                }
                else
                {
                    Material.OpacityMultiplier = Unsafe.BitCast<int, float>(Hash);
                }
                var previousCull = context.Cull;
                var previousCullFace = context.CullFace;
                var disableCull = Material.DisableCull || Material.DoubleSided;
                if (previousCull && !disableCull && World.IsMirrored)
                    context.CullFace = previousCullFace == CullFaces.Back ? CullFaces.Front : CullFaces.Back;
                if (disableCull) context.Cull = false;
                try {
                    Material.Use(context, Buffer.VertexType, ref Lights, UserData);
                    try
                    {
                        if ((CmdType != RenderCmdType.MaterialFade) && BaseVertex != -1)
                            Buffer.Draw(Primitive, BaseVertex, Start, Count);
                        else
                            Buffer.Draw(Primitive, Start, Count);
                    }
                    catch (Exception drawException)
                    {
                        FLLog.Error("Renderer", $"Queued draw failed for material={Material.GetType().FullName}, " +
                            $"materialKey={Material.Key}, vertexType={Buffer.VertexType.GetType().FullName}, " +
                            $"primitive={Primitive}, baseVertex={BaseVertex}, start={Start}, count={Count}, " +
                            $"commandType={CmdType}: {drawException.Message}");
                        throw;
                    }
                } finally {
                    try {
                        Material.AfterDraw(context);
                    } finally {
                        context.Cull = previousCull;
                        context.CullFace = previousCullFace;
                    }
                }
			}
		}
	}
}

