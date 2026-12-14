// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using LibreLancer.Graphics;
using LibreLancer.Graphics.Vertices;
using LibreLancer.Resources;
using LibreLancer.Shaders;
using LibreLancer.Utf.Mat;
using LibreLancer.Utf.Dfm;
using LibreLancer.Utf.Vms;

namespace LibreLancer.Render.Materials
{
	public class DetailMapMaterial : RenderMaterial
	{
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct MaterialParameters
        {
            public Color4 Ac;
            public Color4 Dc;
            public float TileRate;
            public float FlipU;
            public float FlipV;
			public float NormalStrength;
			public Vector4 Padding;
        }

        private MaterialParameters parameters;
        public ref Color4 Ac => ref parameters.Ac;
        public ref Color4 Dc => ref parameters.Dc;
        public ref float TileRate => ref parameters.TileRate;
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

		public string DmSampler;
		public SamplerFlags DmFlags;
		public string DtSampler;
		public SamplerFlags DtFlags;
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
		private SurfaceGpuTextureLease? activeSurfaceNormal;
		private Texture? previousSurfaceTexture;
		private bool surfaceTextureBound;
		private int surfaceImageLoadState;
		private long nextSurfaceImageAttempt;
		private volatile bool surfaceNormalLoadFailed;
		private float activeSurfaceNormalStrength;

        public DetailMapMaterial(ResourceManager library, string dtSampler, string dmSampler) : base(library)
        {
            DtSampler = dtSampler;
            DmSampler = dmSampler;
        }

		public override void Use (RenderContext rstate, IVertexType vertextype, ref Lighting lights, int userData)
		{
			pbrDrawActive = false;
			if (NeedsPbr(lights.Enabled))
			{
				UsePbr(rstate, vertextype, ref lights, userData);
				return;
			}

			TryAcquireSurfaceNormal(vertextype, rstate);
			rstate.DepthEnabled = true;
			rstate.BlendMode = OpacityMultiplier < 1.0f ? BlendMode.Normal : BlendMode.Opaque;

            var features = 0U;
            var hasTangents = vertextype is VertexPositionNormalTextureTangent or DfmTangentVertex or
                FVFVertex { Normal: true, TexCoords: 3 or 4 };
            if (VertexLighting && activeSurfaceNormal == null)
                features |= 1U;
            if (activeSurfaceNormal != null && hasTangents)
                features |= 2U;
            if (vertextype is VertexPositionNormalTextureTangent or DfmVertex or DfmTangentVertex ||
                vertextype is FVFVertex { TexCoords: 2 or 4 })
                features |= 4U;
			var skinnedDfm = Bones != null && vertextype is (DfmVertex or DfmTangentVertex);
			var sh = skinnedDfm
				? AllShaders.DetailMapMaterial_Skinned.Get(features)
				: AllShaders.DetailMapMaterial.Get(features);
			if (skinnedDfm)
				Bones!.BindTo(9, BufferOffset, 200);
            SetWorld(sh);
			parameters.Padding = new Vector4(OpacityMultiplier, 0, 0, 0);
			parameters.NormalStrength = activeSurfaceNormal != null ? activeSurfaceNormalStrength : 1f;
			sh.SetUniformBlock(3, ref parameters);

            Vector4 noAnim = new Vector4(0, 0, 1, 1);
            sh.SetUniformBlock(4, ref noAnim);

			BindTexture (rstate, 0, DtSampler, 0, DtFlags);
			BindTexture (rstate, 1, DmSampler, 1, DmFlags);
			if (activeSurfaceNormal != null)
				rstate.Textures[2] = activeSurfaceNormal.Texture;
			var normalFlags = SurfaceBinding?.NormalUvChannel == 1
				? SamplerFlags.SecondUV : SamplerFlags.Default;
			SetTextureCoordinates(sh, DtFlags, DmFlags, normalFlags);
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
			return Library?.SurfacePbrMapsEnabled == true &&
			       (binding?.RoughnessMap != null || binding?.MetallicMap != null ||
			        binding?.Roughness != null || binding?.Metallic != null);
		}

		private void UsePbr(RenderContext rstate, IVertexType vertexType, ref Lighting lights, int userData)
		{
			var pbr = pbrMaterial ??= new BasicMaterial("DetailMapMaterial", Library!);
			pbr.Library = Library;
			pbr.SurfaceBinding = SurfaceBinding;
			pbr.Dc = Dc;
			pbr.PbrAmbientScale = new Vector3(Ac.R, Ac.G, Ac.B);
			pbr.Ec = Color4.Black;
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
			pbr.BtSampler = DmSampler;
			pbr.BtFlags = DmFlags & ~SamplerFlags.SecondUV;
			pbr.DetailMapTilingEnabled = true;
			pbr.DetailMapTileRate = TileRate;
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

		private void TryAcquireSurfaceNormal(IVertexType vertexType, RenderContext rstate)
		{
			if (activeSurfaceNormal != null)
				throw new InvalidOperationException("Surface normal lease was not released after the preceding draw");
			var library = Library;
			var reference = SurfaceBinding?.Normal;
			var tangentFormat = vertexType is VertexPositionNormalTextureTangent or DfmTangentVertex or
				FVFVertex { Normal: true, TexCoords: 3 or 4 };
			if (surfaceNormalLoadFailed || library == null || !library.SurfaceNormalMapsEnabled ||
				(vertexType is VertexPositionNormalTextureTangent && !library.SurfaceGeneratedTangentsEnabled) ||
				library.SurfaceGpuTextures is not { } gpuCache ||
				reference == null || !tangentFormat)
				return;
			try
			{
				activeSurfaceNormal = gpuCache.TryAcquireResident(reference);
				if (activeSurfaceNormal == null)
				{
					using var cpuImage = library.SurfaceImages.TryAcquireResident(reference);
					if (cpuImage != null)
						activeSurfaceNormal = gpuCache.TryAcquire(reference, cpuImage);
					else
					{
						Interlocked.CompareExchange(ref surfaceImageLoadState, 0, 2);
						QueueSurfaceImageLoad(library, reference);
					}
				}
				if (activeSurfaceNormal == null) return;
				activeSurfaceNormalStrength = SurfaceBinding!.NormalStrength;
				previousSurfaceTexture = rstate.Textures[2];
				surfaceTextureBound = true;
			}
			catch (Exception ex) when (ex is IOException or InvalidDataException or KeyNotFoundException or NotSupportedException)
			{
				surfaceNormalLoadFailed = true;
				FLLog.Warning("Surface", $"Unable to load detail-map normal map for {DtSampler}: {ex.Message}");
			}
		}

		private void QueueSurfaceImageLoad(ResourceManager library, SurfaceTextureReference reference)
		{
			if (Volatile.Read(ref surfaceImageLoadState) != 0 || Environment.TickCount64 < Volatile.Read(ref nextSurfaceImageAttempt))
				return;
			if (Interlocked.CompareExchange(ref surfaceImageLoadState, 1, 0) != 0) return;
			_ = Task.Run(() => {
				SurfaceImageLease? image = null;
				try {
					image = library.SurfaceImages.TryAcquire(reference);
					if (image == null) {
						Volatile.Write(ref nextSurfaceImageAttempt, Environment.TickCount64 + 1000);
						Volatile.Write(ref surfaceImageLoadState, 0);
					} else {
						image.Dispose();
						image = null;
						Volatile.Write(ref surfaceImageLoadState, 2);
					}
				} catch (Exception ex) {
					surfaceNormalLoadFailed = true;
					Volatile.Write(ref surfaceImageLoadState, 3);
					FLLog.Warning("Surface", $"Unable to preload detail-map normal map for {DtSampler}: {ex.Message}");
				} finally {
					image?.Dispose();
				}
			});
		}

		public override void AfterDraw(RenderContext rstate)
		{
			if (pbrDrawActive)
			{
				pbrDrawActive = false;
				pbrMaterial!.AfterDraw(rstate);
				return;
			}
			if (activeSurfaceNormal == null) return;
			try {
				if (surfaceTextureBound) rstate.Textures[2] = previousSurfaceTexture;
			} finally {
				surfaceTextureBound = false;
				previousSurfaceTexture = null;
				activeSurfaceNormal.Dispose();
				activeSurfaceNormal = null;
			}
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

