// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using LibreLancer.Render;
using LibreLancer.Thorn;

namespace LibreLancer.Thn.Events
{
    public class StartPSysPropAnimEvent : ThnEvent
    {
        public StartPSysPropAnimEvent()
        {
        }

        public float SParam;
        public bool Set;

        public StartPSysPropAnimEvent(ThornTable table) : base(table)
        {
            if (GetProps(table, out var props))
            {
                if (!GetValue<ThornTable>(props, "psysprops", out var psys))
                {
                    return;
                }

                Set = GetValue(psys, "sparam", out SParam);
            }
        }

        public override void Run(ThnScriptInstance instance)
        {
            if (!Set) return;

            if (!instance.Objects.TryGetValue(Targets[0], out var obj))
            {
                FLLog.Error("Thn", $"Entity {Targets[0]} does not exist");
                return;
            }

            // A cutscene target can lack the particle renderer the script expects
            // (imported THN files reference effects the data does not bring). Skipping
            // the animation keeps the scene running instead of crashing the client.
            if (Duration <= float.Epsilon)
            {
                if (obj.Engine != null)
                {
                    obj.Engine.Speed = SParam;
                }
                else if (obj.Object?.RenderComponent is ParticleEffectRenderer ren)
                {
                    ren.SParam = SParam;
                }
                else
                {
                    FLLog.Warning("Thn", $"PSys target {Targets[0]} has no particle renderer");
                }
            }
            else
            {
                float startValue;

                if (obj.Engine != null)
                {
                    startValue = obj.Engine.Speed;
                }
                else if (obj.Object?.RenderComponent is ParticleEffectRenderer ren)
                {
                    startValue = ren.SParam;
                }
                else
                {
                    FLLog.Warning("Thn", $"PSys target {Targets[0]} has no particle renderer");
                    return;
                }

                instance.AddProcessor(new SParamAnimation(obj, this, startValue));
            }
        }

        private class SParamAnimation : ThnEventProcessor
        {
            public readonly ThnSceneObject SceneObject;
            public readonly StartPSysPropAnimEvent Event;
            public readonly float StartValue;

            private double time;

            public SParamAnimation(ThnSceneObject obj, StartPSysPropAnimEvent @event, float startValue)
            {
                SceneObject = obj;
                Event = @event;
                StartValue = startValue;
            }

            public override bool Run(double delta)
            {
                time += delta;
                var value = MathHelper.Lerp(StartValue, Event.SParam, Event.GetT((float) time));

                if (SceneObject.Engine != null)
                {
                    SceneObject.Engine.Speed = value;
                }
                else
                {
                    var ren = ((ParticleEffectRenderer)SceneObject.Object!.RenderComponent!);
                    ren.SParam = value;
                }

                return time < Event.Duration;
            }
        }
    }
}
