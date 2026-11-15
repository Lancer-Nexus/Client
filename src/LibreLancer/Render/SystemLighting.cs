// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Collections.Generic;
using System.Numerics;
using LibreLancer.Data.GameData;

namespace LibreLancer.Render
{
	public class SystemLighting
	{
        public int MaxFrameLights { get; set; } = 32;

        public int ID = Environment.TickCount;
		public Color4 Ambient = Color4.Black;
		public List<DynamicLight> Lights = [];
		public List<DynamicLight> SunAmbientLights = [];
		public bool SunAmbientEnabled;
        public bool SunAmbientHdr;
        public float SunAmbientStrength = 0.25f;
		private readonly List<DynamicLight> frameLights = new(64);
        private readonly List<float> frameLightPriorities = new(64);
		private readonly HashSet<DynamicLight> frameWeaponMuzzleLights = [];
		private bool frameStarted;
		public List<DynamicLight> FrameLights => frameStarted ? frameLights : Lights;
		public int FrameTransientLightCount => frameStarted ? Math.Max(0, frameLights.Count - transientStart) : 0;
		public int FrameWeaponMuzzleLightCount
		{
			get
			{
				if (!frameStarted)
					return 0;
				var count = 0;
				for (var i = transientStart; i < frameLights.Count; i++)
					if (frameWeaponMuzzleLights.Contains(frameLights[i]))
						count++;
				return count;
			}
		}
		public bool DynamicLightsEnabled = true;
		public FogModes FogMode = FogModes.None;
		public float FogDensity = 0f;
		public Color4 FogColor = Color4.Black;
		public Vector2 FogRange = Vector2.Zero;
		public int NumberOfTilesX;

        private int transientStart;
        private Vector3 frameCameraPosition;

        private float GetFrameLightPriority(DynamicLight source)
        {
            var light = source.Light;
            if (light.Kind != LightKind.Directional)
            {
                var range = light.Range;
                var distanceSquared = Vector3.DistanceSquared(frameCameraPosition, light.Position);
                if (!float.IsFinite(range) || range <= 0 || distanceSquared > range * range)
                    return 0;
            }

            return RenderHelpers.CalculateLightPriority(light, frameCameraPosition, 0);
        }

        private static bool IsFinite(RenderLight light) =>
            float.IsFinite(light.Position.X) && float.IsFinite(light.Position.Y) && float.IsFinite(light.Position.Z) &&
            float.IsFinite(light.Direction.X) && float.IsFinite(light.Direction.Y) && float.IsFinite(light.Direction.Z) &&
            float.IsFinite(light.Attenuation.X) && float.IsFinite(light.Attenuation.Y) && float.IsFinite(light.Attenuation.Z) &&
            float.IsFinite(light.Color.R) && float.IsFinite(light.Color.G) && float.IsFinite(light.Color.B) &&
            float.IsFinite(light.Ambient.R) && float.IsFinite(light.Ambient.G) && float.IsFinite(light.Ambient.B) &&
            float.IsFinite(light.Range) && float.IsFinite(light.Falloff) &&
            float.IsFinite(light.Theta) && float.IsFinite(light.Phi);

        public void BeginFrame(Vector3 cameraPosition)
        {
            frameCameraPosition = cameraPosition;
            frameLights.Clear();
            frameLightPriorities.Clear();
            frameWeaponMuzzleLights.Clear();
            for (var i = 0; i < Lights.Count && frameLights.Count < BitArray128.Capacity; i++)
            {
                if (!IsFinite(Lights[i].Light))
                    continue;
                frameLights.Add(Lights[i]);
                frameLightPriorities.Add(0);
            }
            transientStart = frameLights.Count;
            frameStarted = true;
        }

        public bool AddFrameLight(DynamicLight light) => AddFrameLight(light, false);

        public bool AddWeaponMuzzleLight(DynamicLight light)
        {
            var accepted = AddFrameLight(light, true);
            if (accepted)
                frameWeaponMuzzleLights.Add(light);
            return accepted;
        }

        public bool AddFrameLight(DynamicLight light, bool mayIlluminateVisibleObjectsOutsideCameraRange)
        {
            if (!DynamicLightsEnabled || !light.Active || !IsFinite(light.Light))
                return false;
            var maxTransientLights = Math.Clamp(MaxFrameLights, 0, 32);
            if (maxTransientLights == 0)
                return false;

            if (!frameStarted)
                BeginFrame(frameCameraPosition);

            var priority = mayIlluminateVisibleObjectsOutsideCameraRange
                ? RenderHelpers.CalculateFrameLightPriority(light.Light, frameCameraPosition)
                : GetFrameLightPriority(light);
            if (priority <= 0)
                return false;

            if (frameLights.Count >= BitArray128.Capacity)
                return false;

            var transientCount = frameLights.Count - transientStart;
            if (transientCount < maxTransientLights)
            {
                frameLights.Add(light);
                frameLightPriorities.Add(priority);
                return true;
            }

            var lowestIndex = transientStart;
            var lowestPriority = frameLightPriorities[lowestIndex];
            for (var i = transientStart + 1; i < frameLights.Count; i++)
            {
                var candidatePriority = frameLightPriorities[i];
                if (candidatePriority < lowestPriority)
                {
                    lowestIndex = i;
                    lowestPriority = candidatePriority;
                }
            }

            if (priority <= lowestPriority)
                return false;

            frameLights[lowestIndex] = light;
            frameLightPriorities[lowestIndex] = priority;
            return true;
        }
	}
}
