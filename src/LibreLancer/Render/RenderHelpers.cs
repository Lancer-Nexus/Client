// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Numerics;
using LibreLancer.Data.GameData;

namespace LibreLancer.Render
{
	public static class RenderHelpers
	{
        internal const int MAX_LIGHTS = 8;
		public static float GetZ(Matrix4x4 world, Vector3 cameraPosition, Vector3 vec)
		{
			var res =  Vector3.DistanceSquared(Vector3.Transform(vec,world), cameraPosition);
			return res;
		}
		public static float GetZ(Vector3 cameraPosition, Vector3 vec)
		{
			var res = Vector3.DistanceSquared(vec, cameraPosition);
			return res;
		}
		public static Lighting ApplyLights(SystemLighting src, int lightGroup, Vector3 c, float r, NebulaRenderer? nebula, bool lambient = true, bool ldynamic = true, bool nofog = false)
		{
            if (!ldynamic && !lambient)
            {
                return Lighting.Empty;
            }

			ldynamic = ldynamic && src.DynamicLightsEnabled;
            bool fogenabled = false;
            Color4? ambient = null;
            Vector2 fogrange = Vector2.Zero;
            Color4 fogcolor = Color4.Black;
            RenderLight? lightning = null;
            if (nebula != null)
                nebula.GetLighting(out fogenabled, out ambient, out fogrange, out fogcolor, out lightning);
            var reserveNebulaLight = ldynamic && lightning.HasValue && src.NumberOfTilesX == -1;
            var maxSelectedLights = reserveNebulaLight ? MAX_LIGHTS - 1 : MAX_LIGHTS;
            var lights = Lighting.Create();
            lights.Ambient = lambient ? new Color3f(src.Ambient.R, src.Ambient.G, src.Ambient.B) : Color3f.Black;
            if (lambient && src.SunAmbientEnabled)
                lights.Ambient = ApplySunAmbient(src, lightGroup, c, r, lights.Ambient);
            lights.NumberOfTilesX = src.NumberOfTilesX;
			if (nofog)
			{
				lights.FogMode = FogModes.None;
			}
			else
			{
				lights.FogMode = src.FogMode;
                lights.FogColor = new Color3f(src.FogColor.R, src.FogColor.G, src.FogColor.B);
                if (src.FogMode == FogModes.Linear)
                {
                    lights.FogRange = src.FogRange;
                }
                else
                {
                    lights.FogRange = new Vector2(src.FogDensity, 0);
                }
            }
            var lc = 0;
			if (ldynamic)
			{
                lights.Lights.SourceLighting = src;
                lights.Lights.HasCompactSourceLightSelection = 1;

                Span<int> selected = stackalloc int[MAX_LIGHTS];
                Span<float> priorities = stackalloc float[MAX_LIGHTS];
				for (var i = 0; i < src.FrameLights.Count; i++)
				{
					if (src.FrameLights[i].LightGroup != lightGroup)
                    {
                        continue;
                    }

                    if (!src.FrameLights[i].Active)
                    {
                        continue;
                    }

					var l = src.FrameLights[i].Light;
					var r2 = r + l.Range;
					// l.Kind > 0 - test if not directional
					if (l.Kind > 0 && Vector3.DistanceSquared(l.Position, c) > (r2 * r2))
                    {
                        continue;
                    }

                    // Advanced spotlight cull
					if ((l.Kind == LightKind.Spotlight) && SpotlightTest(ref l, c, r))
                    {
                        continue;
                    }

                    var priority = ReferenceEquals(src.FrameLights[i], RenderMaterial.ShadowLight)
                        ? float.MaxValue
                        : CalculateLightPriority(l, c, r);
                    if (priority <= 0)
                        continue;

                    if (i >= BitArray128.Capacity)
                    {
                        continue;
                    }

                    var insertAt = 0;
                    while (insertAt < lc && priorities[insertAt] >= priority)
                        insertAt++;
                    if (insertAt >= maxSelectedLights)
                        continue;

                    var newCount = Math.Min(lc + 1, maxSelectedLights);
                    for (var move = newCount - 1; move > insertAt; move--)
                    {
                        selected[move] = selected[move - 1];
                        priorities[move] = priorities[move - 1];
                    }

                    selected[insertAt] = i;
                    priorities[insertAt] = priority;
                    lc = newCount;
				}

                lights.Lights.SelectedSourceLightCount = (byte)lc;
                for (var i = 0; i < lc; i++)
                {
                    lights.Lights.SourceEnabled[selected[i]] = true;
                    lights.Lights.SelectedSourceLightIndices |= (ulong)(byte)selected[i] << (i * 8);
                }
			}

            if (nebula == null)
            {
                return lights;
            }

            if (ambient != null)
            {
                lights.Ambient = new Color3f(ambient.Value.R, ambient.Value.G, ambient.Value.B);
                if (lambient && src.SunAmbientEnabled)
                    lights.Ambient = ApplySunAmbient(src, lightGroup, c, r, lights.Ambient);
            }

            if (fogenabled)
            {
                lights.FogMode = FogModes.Linear;
                lights.FogColor = new Color3f(fogcolor.R, fogcolor.G, fogcolor.B);
                lights.FogRange = fogrange;
            }

			if (!ldynamic || lightning == null || src.NumberOfTilesX != -1)
            {
                return lights;
            }

            if ((lc + 1) > MAX_LIGHTS)
            {
                throw new Exception("Too many lights!");
            }

            lights.Lights.Nebula0 = lightning.Value;
            lights.Lights.NebulaCount = 1;
            return lights;
		}

        internal static Color3f ApplySunAmbient(SystemLighting source, int lightGroup,
            Vector3 center, float radius, Color3f ambient)
        {
            var originalAmbient = ambient;
            var hdrLinear = source.SunAmbientHdr;

            var sunTintBlend = float.IsFinite(source.SunAmbientStrength)
                ? Math.Clamp(source.SunAmbientStrength, 0f, 1f)
                : 0.25f;
            if (sunTintBlend <= 0f) return ambient;
            var colorSum = Color3f.Black;
            var weightSum = 0f;
            foreach (var dynamicLight in source.SunAmbientLights)
            {
                if (!dynamicLight.Active || dynamicLight.LightGroup != lightGroup)
                    continue;

                var light = dynamicLight.Light;
                var weight = GetSunAmbientWeight(light, center, radius);
                if (weight <= 0 || !float.IsFinite(light.Color.R) || !float.IsFinite(light.Color.G) ||
                    !float.IsFinite(light.Color.B))
                    continue;

                var lightColor = new Color3f(Math.Max(0, light.Color.R), Math.Max(0, light.Color.G),
                    Math.Max(0, light.Color.B));
                if (hdrLinear) lightColor = DecodeSrgb(lightColor);
                colorSum += lightColor * weight;
                weightSum += weight;
            }

            if (weightSum <= 0 || !float.IsFinite(weightSum))
                return ambient;

            var sunColor = colorSum * (1f / weightSum);
            if (sunColor.R <= 0 && sunColor.G <= 0 && sunColor.B <= 0)
                return ambient;

            if (hdrLinear)
                ambient = DecodeSrgb(ambient);

            // Blend toward the weighted sun color, then preserve the authored
            // ambient's Rec. 709 luminance where the output range allows it.
            var tintedAmbient = ambient * (1f - sunTintBlend) + sunColor * sunTintBlend;
            var ambientLuminance = GetLuminance(ambient);
            var tintedLuminance = GetLuminance(tintedAmbient);
            if (!float.IsFinite(ambientLuminance) || ambientLuminance <= 0 ||
                !float.IsFinite(tintedLuminance) || tintedLuminance <= 0)
                return originalAmbient;

            var luminanceScale = ambientLuminance / tintedLuminance;
            var maximumChannel = Math.Max(tintedAmbient.R,
                Math.Max(tintedAmbient.G, tintedAmbient.B));
            // Preserve the legacy LDR range when HDR scene rendering is not active.
            // The HDR target stores scene-linear values above one for later tone mapping.
            if (!hdrLinear && maximumChannel * luminanceScale > 1f)
                luminanceScale = 1f / maximumChannel;

            tintedAmbient *= luminanceScale;
            return hdrLinear ? EncodeSrgb(tintedAmbient) : tintedAmbient;
        }

        private static Color3f DecodeSrgb(Color3f color) => new(
            DecodeSrgbChannel(color.R), DecodeSrgbChannel(color.G), DecodeSrgbChannel(color.B));

        internal static Color4 PrepareSceneClearColor(Color4 color, bool hdrOutput)
        {
            if (!hdrOutput) return color;
            return DecodeSrgb(color);
        }

        internal static Color4 DecodeSrgb(Color4 color) => new(
            DecodeSrgbChannel(color.R), DecodeSrgbChannel(color.G),
            DecodeSrgbChannel(color.B), color.A);

        internal static Color4 EncodeSrgb(Color4 color) => new(
            EncodeSrgbChannel(color.R), EncodeSrgbChannel(color.G),
            EncodeSrgbChannel(color.B), color.A);

        private static Color3f EncodeSrgb(Color3f color) => new(
            EncodeSrgbChannel(color.R), EncodeSrgbChannel(color.G), EncodeSrgbChannel(color.B));

        private static float DecodeSrgbChannel(float value)
        {
            value = Math.Max(0f, value);
            return value <= 0.04045f ? value / 12.92f : MathF.Pow((value + 0.055f) / 1.055f, 2.4f);
        }

        private static float EncodeSrgbChannel(float value)
        {
            value = Math.Max(0f, value);
            return value <= 0.0031308f ? value * 12.92f : 1.055f * MathF.Pow(value, 1f / 2.4f) - 0.055f;
        }

        private static float GetLuminance(Color3f color) =>
            color.R * 0.2126f + color.G * 0.7152f + color.B * 0.0722f;

        private static float GetSunAmbientWeight(RenderLight light, Vector3 center, float radius)
        {
            if (light.Kind == LightKind.Directional)
                return 1f;

            if (!float.IsFinite(light.Range) || light.Range <= 0)
                return 0;
            var distance = Math.Max(0, Vector3.Distance(light.Position, center) - Math.Max(0, radius));
            if (!float.IsFinite(distance) || distance > light.Range)
                return 0;

            float denominator;
            if (light.Kind == LightKind.PointAttenCurve)
            {
                var normalizedDistance = distance / Math.Max(light.Range, 1);
                denominator = light.Attenuation.X * normalizedDistance * normalizedDistance +
                              light.Attenuation.Y * normalizedDistance + light.Attenuation.Z;
            }
            else
            {
                denominator = light.Attenuation.X + light.Attenuation.Y * distance +
                              light.Attenuation.Z * distance * distance;
            }

            if (!float.IsFinite(denominator) || denominator <= 0)
                return 0;
            var weight = 1f / denominator;
            return float.IsFinite(weight) ? weight : 0;
        }

        internal static float CalculateLightPriority(RenderLight light, Vector3 objectCenter, float objectRadius)
        {
            var color = light.Color;
            var ambient = light.Ambient;
            var intensity = Math.Max(0, color.R) * 0.2126f +
                            Math.Max(0, color.G) * 0.7152f +
                            Math.Max(0, color.B) * 0.0722f +
                            Math.Max(0, ambient.R) * 0.2126f +
                            Math.Max(0, ambient.G) * 0.7152f +
                            Math.Max(0, ambient.B) * 0.0722f;
            if (!float.IsFinite(intensity) || intensity <= 0)
                return 0;

            if (light.Kind == LightKind.Directional)
                return intensity;

            var distance = Math.Max(0, Vector3.Distance(light.Position, objectCenter) - Math.Max(0, objectRadius));
            var attenuation = light.Attenuation;
            float factor;
            if (light.Kind == LightKind.PointAttenCurve)
            {
                var normalizedDistance = distance / Math.Max(light.Range, 1);
                factor = attenuation.X * normalizedDistance * normalizedDistance +
                         attenuation.Y * normalizedDistance + attenuation.Z;
            }
            else
            {
                var denominator = attenuation.X + attenuation.Y * distance +
                                  attenuation.Z * distance * distance;
                factor = denominator > 0 && float.IsFinite(denominator) ? 1f / denominator : 0;
            }

            var priority = intensity * Math.Max(0, factor);
            return float.IsFinite(priority) ? priority : 0;
        }

        internal static float CalculateFrameLightPriority(RenderLight light, Vector3 cameraPosition)
        {
            if (light.Kind == LightKind.Directional)
                return CalculateLightPriority(light, cameraPosition, 0);

            var range = light.Range;
            if (!float.IsFinite(range) || range <= 0)
                return 0;

            var distanceSquared = Vector3.DistanceSquared(light.Position, cameraPosition);
            if (!float.IsFinite(distanceSquared))
                return 0;

            if (distanceSquared <= range * range)
                return CalculateLightPriority(light, cameraPosition, 0);

            // Frame selection must retain a light if the camera is outside its
            // radius: visible objects near the emitter may still be illuminated.
            // Per-object lighting applies the actual radius and attenuation later.
            var color = light.Color;
            var ambient = light.Ambient;
            var intensity = Math.Max(0, color.R) * 0.2126f +
                            Math.Max(0, color.G) * 0.7152f +
                            Math.Max(0, color.B) * 0.0722f +
                            Math.Max(0, ambient.R) * 0.2126f +
                            Math.Max(0, ambient.G) * 0.7152f +
                            Math.Max(0, ambient.B) * 0.0722f;
            if (!float.IsFinite(intensity) || intensity <= 0)
                return 0;

            var distance = MathF.Sqrt(distanceSquared);
            var projectedRange = range / (distance + range);
            var priority = intensity * projectedRange * projectedRange;
            return float.IsFinite(priority) ? priority : 0;
        }

		// Returns whether or not a spotlight can be culled
        private static bool SpotlightTest(ref RenderLight light, Vector3 objPos, float objRadius)
		{
			var V = objPos - light.Position;
			var VLenSq = V.LengthSquared();
			var V1len = Vector3.Dot(V, light.Direction);
			var distClosestPoint = (float)(Math.Cos(light.Phi) * Math.Sqrt(VLenSq - V1len * V1len) - V1len * Math.Sin(light.Phi));
			var angleCull = distClosestPoint > objRadius;
			var frontCull = V1len > objRadius + light.Range;
			var backCull = V1len < -objRadius;
			return angleCull || frontCull || backCull;
		}
	}
}

