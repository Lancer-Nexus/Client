// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System.Numerics;
using System.Runtime.InteropServices;
using System;
using LibreLancer.Graphics;
using LibreLancer.Graphics.Vertices;
using LibreLancer.Resources;
using LibreLancer.Shaders;
using LibreLancer.Utf.Mat;

namespace LibreLancer.Render.Materials
{
	public class IllumDetailMapMaterial : RenderMaterial
	{
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct MaterialParameters
        {
            public Color4 Ac;
            public Color4 Dc;
            public float TileRate0;
            public float TileRate1;
            public float FlipU;
            public float FlipV;
            public Vector4 Padding;
        }

        private MaterialParameters parameters;
        public ref Color4 Ac => ref parameters.Ac;
        public ref Color4 Dc => ref parameters.Dc;
        public ref float TileRate0 => ref parameters.TileRate0;
        public ref float TileRate1 => ref parameters.TileRate1;
        public int FlipU
        {
            get => (int)parameters.FlipU;
            set => parameters.FlipU = value;
        }

        public int FlipV
        {
            get => (int)parameters.FlipV;
            set => parameters.FlipV = value;
        }

		public string DtSampler;
		public SamplerFlags DtFlags;
		public string Dm0Sampler;
		public SamplerFlags Dm0Flags;
		public string Dm1Sampler;
		public SamplerFlags Dm1Flags;
        public string? NmSampler;
        public SamplerFlags NmFlags;
        public string? MtSampler;
        public SamplerFlags MtFlags;
        public string? RtSampler;
        public SamplerFlags RtFlags;
        public float? Metallic;
        public float? Roughness;
        public SurfaceMaterialBinding? SurfaceBinding;
        private BasicMaterial? pbrMaterial;
        private bool pbrDrawActive;

        public IllumDetailMapMaterial(ResourceManager library, string dtSampler, string dm0Sampler, string dm1Sampler) :
            base(library)
        {
            DtSampler = dtSampler;
            Dm0Sampler = dm0Sampler;
            Dm1Sampler = dm1Sampler;
        }

		public override void Use(RenderContext rstate, IVertexType vertextype, ref Lighting lights, int userData)
		{
			pbrDrawActive = false;
			if (NeedsPbr(lights.Enabled))
			{
				UsePbr(rstate, vertextype, ref lights, userData);
				return;
			}
            rstate.DepthEnabled = true;
			rstate.BlendMode = OpacityMultiplier < 1.0f ? BlendMode.Normal : BlendMode.Opaque;
            var sh = AllShaders.IllumDetailMapMaterial.Get(VertexLighting ? 1U : 0U);
            SetWorld(sh);
            parameters.Padding = new Vector4(OpacityMultiplier, 0, 0, 0);
            sh.SetUniformBlock(3, ref parameters);
            Vector4 noAnim = new Vector4(0, 0, 1, 1);
            sh.SetUniformBlock(4, ref noAnim);
            BindTexture (rstate, 0, DtSampler, 0, DtFlags);
            BindTexture (rstate, 1, Dm0Sampler, 1, Dm0Flags);
            BindTexture (rstate, 2, Dm1Sampler, 2, Dm1Flags);
            SetLights(sh, ref lights, rstate.FrameNumber, rstate.HdrOutputActive);
            rstate.Shader = sh;
        }

		private bool NeedsPbr(bool lightingEnabled)
		{
			if (!lightingEnabled)
				return false;
			if (!string.IsNullOrWhiteSpace(NmSampler) || !string.IsNullOrWhiteSpace(MtSampler) ||
			    !string.IsNullOrWhiteSpace(RtSampler) || Metallic.HasValue || Roughness.HasValue)
				return true;
			var binding = SurfaceBinding;
			return (Library?.SurfaceNormalMapsEnabled == true && binding?.Normal != null) ||
			       (Library?.SurfacePbrMapsEnabled == true &&
			        (binding?.RoughnessMap != null || binding?.MetallicMap != null ||
			         binding?.Roughness != null || binding?.Metallic != null));
		}

		private void UsePbr(RenderContext rstate, IVertexType vertexType, ref Lighting lights, int userData)
		{
			var pbr = pbrMaterial ??= new BasicMaterial("IllumDetailMapMaterial", Library!);
			pbr.Library = Library;
			pbr.SurfaceBinding = SurfaceBinding;
			pbr.ForcePbr = true;
			pbr.SuppressDxt1AlphaForPbr = true;
			pbr.PbrVertexColorEnabled = false;
			pbr.Dc = Dc;
			pbr.Oc = 1f;
			pbr.PbrAmbientScale = new Vector3(Ac.R, Ac.G, Ac.B);
			pbr.Ec = Color4.Black;
			pbr.EtEnabled = false;
			pbr.DtSampler = DtSampler;
			pbr.DtFlags = DtFlags & ~SamplerFlags.SecondUV;
			pbr.NmSampler = NmSampler ?? string.Empty;
			pbr.NmFlags = NmFlags;
			pbr.MtSampler = MtSampler ?? string.Empty;
			pbr.MtFlags = MtFlags;
			pbr.RtSampler = RtSampler ?? string.Empty;
			pbr.RtFlags = RtFlags;
			pbr.Metallic = Metallic;
			pbr.Roughness = Roughness;
			pbr.BtEnabled = true;
			pbr.BtSampler = Dm0Sampler;
			pbr.BtFlags = Dm0Flags & ~SamplerFlags.SecondUV;
			pbr.SecondaryBtEnabled = true;
			pbr.SecondaryBtSampler = Dm1Sampler;
			pbr.SecondaryBtFlags = Dm1Flags & ~SamplerFlags.SecondUV;
			pbr.SecondaryBtMaskSelectEnabled = false;
			pbr.IllumDetailMapEnabled = true;
			pbr.DetailMapTilingEnabled = true;
			pbr.DetailMapTileRate = TileRate0;
			pbr.DetailMapSecondaryTileRate = TileRate1;
			pbr.DetailMapFlipU = FlipU;
			pbr.DetailMapFlipV = FlipV;
			pbr.EnvMap = EnvMap;
			pbr.MaterialAnim = MaterialAnim;
			pbr.World = World;
			pbr.Bones = Bones;
			pbr.BufferOffset = BufferOffset;
			pbr.DepthOnlyPass = DepthOnlyPass;
			pbr.OpacityMultiplier = OpacityMultiplier;
			pbr.DoubleSided = DoubleSided;
			pbr.Use(rstate, vertexType, ref lights, userData);
			pbrDrawActive = true;
		}

		public override void AfterDraw(RenderContext rstate)
		{
			if (!pbrDrawActive) return;
			pbrDrawActive = false;
			pbrMaterial!.AfterDraw(rstate);
		}

		public override bool IsTransparent
		{
			get
			{
				return OpacityMultiplier < 1.0f;
			}
		}
	}
}

