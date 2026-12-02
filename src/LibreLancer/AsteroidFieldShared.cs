// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using LibreLancer.Data.GameData.World;

namespace LibreLancer
{
	public static class AsteroidFieldShared
    {
        public static readonly float DynamicAsteroidMass = 1.5f;

        public static Vector3 GetCloseCube(Vector3 cameraPos, int cubeSize)
        {
            var posX = (int) (cameraPos.X < 0 ? cameraPos.X - 0.1f : cameraPos.X + 0.1f);
            var posY = (int) (cameraPos.Y < 0 ? cameraPos.Y - 0.1f : cameraPos.Y + 0.1f);
            var posZ = (int) (cameraPos.Z < 0 ? cameraPos.Z - 0.1f : cameraPos.Z + 0.1f);
            int sz = (int) ((cubeSize + 1.0f) * 0.5f);
            var center = new Vector3(
                posX < 1 ? sz : -sz,
                posY < 1 ? sz : -sz,
                posZ < 1 ? sz : -sz
            );
            var cubePos = new Vector3(
                (posX / cubeSize) * cubeSize,
                (posY / cubeSize) * cubeSize,
                (posZ / cubeSize) * cubeSize
            );
            return cubePos + center;
        }
		// TODO: This function seems to work, but should probably be analyzed to see if the outputs are any good
		/// <summary>
		/// Function to determine whether or not a cube is present in a field based on fill_rate
		/// </summary>
		/// <returns><c>true</c> if the cube is present, <c>false</c> otherwise.</returns>
		/// <param name="cubePos">Cube position.</param>
		/// <param name="fill_rate">Fill rate.</param>
        public static bool CubeExists(Vector3 cubePos, float emptyFrequency, out int selectedRotation)
		{
			// Check for fill rate
			selectedRotation = 0;
            if (emptyFrequency >= 1)
				return false;
			// integer hash
            var hashValue = PositionHash(cubePos);
            if (hashValue > emptyFrequency)
            {
                var rot = emptyFrequency > float.Epsilon
                    ? (hashValue - emptyFrequency) / (1.0f - emptyFrequency)
                    : hashValue;
                selectedRotation = (int) (rot * 63);
                return true;
            }
            return false;
        }

        // A zone-level empty-cube frequency replaces the field value. Retail
        // walks exclusion zones in load order: a matching unset frequency
        // excludes the cube, while each later matching frequency replaces
        // the prior value.
        public static bool TryGetEmptyCubeFrequency(
            Vector3 cubePos,
            float fieldFrequency,
            IReadOnlyList<AsteroidExclusionZone> exclusionZones,
            out float emptyFrequency)
        {
            emptyFrequency = fieldFrequency;
            foreach (var exclusion in exclusionZones)
            {
                if (!(exclusion.Zone?.ContainsPoint(cubePos) ?? false))
                    continue;

                if (exclusion.EmptyCubeFrequency is not float frequency || frequency < 0)
                    return false;

                emptyFrequency = frequency;
            }
            return true;
        }

        // Retail's asteroid-field loader sets the dynamic-exclusion distance
        // limit to 10000. The manager compares it with the squared inward
        // distance from a sphere/ellipsoid boundary.
        public static bool IsDynamicAsteroidExcluded(
            Vector3 position,
            IReadOnlyList<AsteroidExclusionZone> exclusionZones)
        {
            const float MaxDynamicExclusionDistanceSquared = 10000f;
            foreach (var exclusion in exclusionZones)
            {
                var zone = exclusion.Zone;
                if (!exclusion.ExcludeDynamicAsteroids || zone == null ||
                    zone.Shape is not (ShapeKind.Sphere or ShapeKind.Ellipsoid) ||
                    !zone.ContainsPoint(position))
                    continue;

                var centerDistance = Vector3.Distance(position, zone.Position);
                float boundaryDistance;
                if (zone.Shape == ShapeKind.Sphere)
                {
                    boundaryDistance = zone.Size.X - centerDistance;
                }
                else
                {
                    var normalizedRadius = MathF.Sqrt(zone.ScaledDistance(position));
                    if (normalizedRadius <= float.Epsilon)
                        continue;
                    var radialBoundary = centerDistance / normalizedRadius;
                    boundaryDistance = radialBoundary - centerDistance;
                }

                if (boundaryDistance < 0)
                    boundaryDistance = 0;
                if (boundaryDistance * boundaryDistance <= MaxDynamicExclusionDistanceSquared)
                    return true;
            }

            return false;
        }

        public static bool TryGetBillboardDensity(
            Vector3 position,
            float fieldDensity,
            IReadOnlyList<AsteroidExclusionZone> exclusionZones,
            out float density)
        {
            bool foundDensity = false;
            density = fieldDensity;
            foreach (var exclusion in exclusionZones)
            {
                if (!(exclusion.Zone?.ContainsPoint(position) ?? false))
                    continue;

                if (exclusion.ExcludeBillboards)
                    return false;

                if (!foundDensity && exclusion.BillboardDensity > 0)
                {
                    density = exclusion.BillboardDensity;
                    foundDensity = true;
                }
            }

            return true;
        }

        // Common asteroid cubes use the last matching nonnegative zone density.
        // A negative density excludes the cube immediately, matching Retail's
        // common-asteroid query. No matching zone keeps the field density.
        public static bool TryGetCommonAsteroidDensity(
            Vector3 position,
            float fieldDensity,
            IReadOnlyList<AsteroidExclusionZone> exclusionZones,
            out float density)
        {
            density = fieldDensity;
            foreach (var exclusion in exclusionZones)
            {
                if (!(exclusion.Zone?.ContainsPoint(position) ?? false))
                    continue;

                if (exclusion.BillboardDensity < 0)
                    return false;

                density = exclusion.BillboardDensity;
            }

            return true;
        }

        public static unsafe float PositionHash(Vector3 cubePos)
        {
            var u = (uint*)&cubePos;
            uint h = hash(u[0]);
            unchecked
            {
                h = (3 * h) + hash(u[1]);
                h = (7 * h) + hash(u[2]);
            }
            // get float
            return constructFloat(h);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
		// return a float between [0,1] for a hash
        private static unsafe float constructFloat(uint m)
		{
			const uint ieeeMantissa = 0x007FFFFFu;
			const uint ieeeOne = 0x3F800000u;
			m &= ieeeMantissa;
			m |= ieeeOne;
			float f = *(float*)&m;
			return f - 1.0f;
		}
		// simple hash function
        private static uint hash(uint x)
		{
            unchecked
            {
                x += (x << 10);
                x ^= (x >> 6);
                x += (x << 3);
                x ^= (x >> 11);
                x += (x << 15);
                return x;
            }
		}
	}
}

