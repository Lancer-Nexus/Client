// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Numerics;

namespace LibreLancer.Utf.Cmp
{
	public class MaterialAnim
    {
        public Segment[] Segments = [default];
        public float Duration;


        public record struct Segment(float Duration, Vector4 Key, Vector4 Deltas);

        private const int DeltaStride = 5;
        private const int KeyStride = 4;


		public MaterialAnim(IntermediateNode node)
        {
            float[]? maDeltas = null;
            float[]? maKeys = null;
            int maCount = 0;
			foreach (var child in node.Children)
			{
				if (child is IntermediateNode)
					throw new Exception("Invalid node in MaterialAnim " + child.Name);
				var leaf = child as LeafNode;

				switch (leaf!.Name.ToLowerInvariant())
				{
					case "macount":
                        maCount = leaf.Int32Data ?? 0;
						break;
					case "maflags":
                        // Not used
						break;
					case "madeltas":
						maDeltas = leaf.SingleArrayData;
						break;
					case "makeys":
                        maKeys = leaf.SingleArrayData;
						break;
				}
			}

            try
            {
                if (maCount == 0)
                    return;
                var seg = new Segment[maCount];
                float duration = 0;
                if (maDeltas == null)
                {
                    FLLog.Warning("MaterialAnim", "Missing MADeltas");
                    return;
                }
                for (int i = 0; i < maCount; i++)
                {
                    var d = i * DeltaStride;
                    var k = (i - 1) * KeyStride;
                    duration += maDeltas[d];
                    seg[i] = new(
                        maDeltas[d],
                        i <= 0 || maKeys == null ? Vector4.Zero : new(maKeys[k], maKeys[k + 1], maKeys[k + 2], maKeys[k + 3]),
                        new (maDeltas[d + 1], maDeltas[d + 2], maDeltas[d + 3],  maDeltas[d + 4])
                    );
                }
                Segments = seg;
                Duration = duration;
            }
            catch (Exception e)
            {
                FLLog.Warning("MaterialAnim", $"Failed loading. {e}");
            }
		}

        public float UOffset => current.X;

        public float VOffset => current.Y;
        public float UScale => current.Z;

        public float VScale => current.W;
        private Vector4 current = new(0, 0, 1, 1);
		/// <summary>
		/// Update the MaterialAnim.
		/// </summary>
		/// <param name="totalTime">Total time (get from FreelancerGame).</param>
		public void Update(float totalTime)
        {
            current = new Vector4(0, 0, 1, 1);

            if (Duration <= 0)
                return;
            var time = MathHelper.WrapF(totalTime, Duration);
            for (int i = 0; i < Segments.Length; i++)
            {
                ref var seg = ref Segments[i];
                if (time > seg.Duration)
                {
                    time -= seg.Duration;
                    continue;
                }

                current += seg.Key + (time * seg.Deltas);
                break;
            }
        }
    }
}
