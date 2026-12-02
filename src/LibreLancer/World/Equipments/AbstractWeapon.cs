using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using LibreLancer.Data.GameData;
using LibreLancer.Data.GameData.Items;
using LibreLancer.Data.Schema;
using LibreLancer.Render;
using LibreLancer.Resources;
using LibreLancer.World.Components;

namespace LibreLancer.World.Equipments;

public abstract class AbstractWeapon : EquipmentModelObject<Equipment>
{
    public double CurrentCooldown = 0;

    public Vector2 Angles = new(0, 0);
    private float restRotation;
    private float restPitch;

    protected abstract float TurnRate { get; }

    public abstract float MaxRange { get; }

    private List<ParticleEffectRenderer> flashFx = [];
    private readonly LightAnim? muzzleLightAnimation;
    private readonly float muzzleLightRadius;
    private readonly Hardpoint[] muzzleLightHardpoints;
    private readonly DynamicLight[] muzzleLights;
    private float muzzleLightAge = -1;


    protected AbstractWeapon(
        GameObject parent,
        Hardpoint? attachment,
        Equipment equipment,
        EquipmentType type,
        ResourceManager resources,
        LightAnim? lightAnimation = null,
        float lightRadius = 0) : base(parent, attachment, equipment, type, resources, true)
    {
        muzzleLightAnimation = lightAnimation is { Duration: > 0 } &&
            float.IsFinite(lightAnimation.Duration) && float.IsFinite(lightRadius) && lightRadius > 0
            ? lightAnimation
            : null;
        muzzleLightRadius = muzzleLightAnimation == null ? 0 : lightRadius;
        muzzleLightHardpoints = muzzleLightAnimation == null
            ? []
            : GetHardpoints()
                .Where(x => x.Name.StartsWith("hpfire", StringComparison.OrdinalIgnoreCase))
                .ToArray();
        muzzleLights = muzzleLightHardpoints.Select(_ => new DynamicLight()).ToArray();
    }


    protected void AddFlashEffect(ResolvedFx? fx, ResourceManager resources)
    {
        var effect = fx?.GetEffect(resources);
        if (effect == null)
            return;

        var hpfires = GetHardpoints()
            .Where(x => x.Name.StartsWith("hpfire", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        foreach (var fire in hpfires)
        {
            var pr = new ParticleEffectRenderer(effect)
            {
                Active = false,
                Attachment = fire
            };
            pr.SetEffectLight(fx?.DynamicLightAnimation,
                fx?.LightRadius ?? 0,
                fx?.LightTimeScale ?? 1f);
            flashFx.Add(pr);
        }
    }

    protected void RunMuzzleFlash()
    {
        if (muzzleLights.Length > 0)
            muzzleLightAge = 0;

        foreach (var fire in flashFx)
        {
            fire.Active = true;
            fire.Restart();
        }
    }

    public override void PrepareRender(ICamera camera, NebulaRenderer? nr, SystemRenderer sys, bool parentCull)
    {
        base.PrepareRender(camera, nr, sys, parentCull);
        foreach (var fx in flashFx)
        {
            fx.PrepareRender(camera, nr, sys, parentCull);
        }

        if (parentCull || !sys.Settings.RenderWeaponMuzzleLights || muzzleLightAge < 0 || muzzleLightAnimation == null)
            return;

        var sample = muzzleLightAnimation.Sample(muzzleLightAge);
        var color = new Color3f(sample.Color) * sample.Intensity;
        var worldTransform = GetTransform();
        for (var i = 0; i < muzzleLightHardpoints.Length; i++)
        {
            var light = muzzleLights[i];
            light.LightGroup = Parent.RenderComponent?.LightGroup ?? 0;
            light.Active = true;
            light.Light = new RenderLight
            {
                Kind = LightKind.PointAttenCurve,
                Position = (muzzleLightHardpoints[i].Transform * worldTransform).Position,
                Attenuation = new Vector3(0, -1, 1),
                Color = color,
                Range = muzzleLightRadius
            };
            sys.SystemLighting.AddWeaponMuzzleLight(light);
        }
    }

    public override void RenderUpdate(double delta)
    {
        base.RenderUpdate(delta);
        if (muzzleLightAge >= 0 && muzzleLightAnimation != null)
        {
            if (!double.IsFinite(delta) || delta <= 0 ||
                delta >= muzzleLightAnimation.Duration - muzzleLightAge)
            {
                muzzleLightAge = -1;
            }
            else
            {
                muzzleLightAge += (float)delta;
            }
        }

        if (flashFx.Count > 0 && double.IsFinite(delta) && delta > 0)
        {
            var tr = GetTransform();
            foreach (var fx in flashFx)
            {
                fx.Update(delta, tr);
            }
        }
    }

    public override void OnUpdate(double time, GameWorld world)
    {
        CurrentCooldown -= time;
        if (CurrentCooldown < 0)
        {
            CurrentCooldown = 0;
        }

        if (_targetX > -1000)
        {
            DoRotation(_targetX, _targetY, time);
        }
    }

    private void DoRotation(float x, float y, double time)
    {
        if (Model == null)
            return;
        var hp = Attachment!;
        var rads = MathHelper.DegreesToRadians(TurnRate);
        var delta = (float)(time * rads);

        if (hp.Revolute)
        {
            var target = MathHelper.Clamp(x, hp.RevolveMin, hp.RevolveMax);
            var current = MoveTowards(hp.CurrentRevolution, target, delta);

            if (Math.Abs(target - current) < float.Epsilon)
            {
                NeedUpdateTransform();
            }

            hp.Revolve(current);
            Angles.X = hp.CurrentRevolution;
        }

        // TODO: Finding barrel construct properly?
        Utf.RevConstruct? barrel = null;
        foreach (var mdl in Model.RigidModel.AllParts)
        {
            if (mdl.Construct is Utf.RevConstruct revCon)
            {
                barrel = revCon;
            }
        }

        if (barrel != null)
        {
            var target = MathHelper.Clamp(y, barrel.Min, barrel.Max);
            var current = MoveTowards(barrel.Current, target, delta);

            if (Math.Abs(target - current) < float.Epsilon)
            {
                NeedUpdateTransform();
            }

            barrel.Update(current, Quaternion.Identity);
            Angles.Y = barrel.Current;
            Model.RigidModel.UpdateTransform();
        }
    }

    private static float MoveTowards(float current, float target, float maxDelta)
    {
        var difference = target - current;
        if (MathF.Abs(difference) <= maxDelta)
            return target;
        return current + MathF.CopySign(maxDelta, difference);
    }

    private float _targetX = -1000;
    private float _targetY = -1000;

    public void RotateTowards(float x, float y)
    {
        _targetX = x;
        _targetY = y;
    }

    public void AimTowards(Vector3 point, double time)
    {
        if (TryGetAimAngles(point, out var x, out var y))
            DoRotation(x, y, time);
    }

    protected void CaptureRestPose()
    {
        restRotation = Attachment?.CurrentRevolution ?? 0;
        restPitch = GetBarrelConstruct()?.Current ?? 0;
        Angles = new(restRotation, restPitch);
    }

    public bool ReturnToRest(double time)
    {
        DoRotation(restRotation, restPitch, time);
        return MathF.Abs(Angles.X - restRotation) < 1e-3f && MathF.Abs(Angles.Y - restPitch) < 1e-3f;
    }

    internal void RestoreAngles(Vector2 angles)
    {
        if (!float.IsFinite(angles.X) || !float.IsFinite(angles.Y))
            throw new ArgumentOutOfRangeException(nameof(angles));
        if (Attachment is { Revolute: true } mount)
            mount.Revolve(MathHelper.Clamp(angles.X, mount.RevolveMin, mount.RevolveMax));
        var barrel = GetBarrelConstruct();
        if (barrel != null)
            barrel.Update(MathHelper.Clamp(angles.Y, barrel.Min, barrel.Max), Quaternion.Identity);
        Angles = new(Attachment?.CurrentRevolution ?? 0, barrel?.Current ?? 0);
        Model?.RigidModel.UpdateTransform();
        NeedUpdateTransform();
    }

    public bool CanAimAt(Vector3 point)
    {
        if (!TryGetAimAngles(point, out var rotation, out var pitch) || Attachment == null)
            return false;
        if (Attachment.Revolute && (rotation < Attachment.RevolveMin || rotation > Attachment.RevolveMax))
            return false;
        var barrel = GetBarrelConstruct();
        return barrel == null || (pitch >= barrel.Min && pitch <= barrel.Max);
    }

    private bool TryGetAimAngles(Vector3 point, out float rotation, out float pitch)
    {
        rotation = pitch = 0;
        if (Attachment == null)
            return false;
        var baseTransform = (Attachment.TransformNoRotate * Parent.Transform).Matrix();
        if (!Matrix4x4.Invert(baseTransform, out var inverse))
            return false;
        var local = TransformGL(point, inverse).Normalized();
        rotation = -local.X * MathF.PI;
        pitch = local.Y * MathF.PI;
        return float.IsFinite(rotation) && float.IsFinite(pitch);
    }

    private LibreLancer.Utf.RevConstruct? GetBarrelConstruct()
    {
        if (Model == null)
            return null;
        foreach (var part in Model.RigidModel.AllParts)
            if (part.Construct is LibreLancer.Utf.RevConstruct barrel)
                return barrel;
        return null;
    }

    private static Vector3 TransformGL(Vector3 position, Matrix4x4 matrix)
    {
        return new Vector3(
            position.X * matrix.M11 + position.Y * matrix.M21 + position.Z * matrix.M31 + matrix.M41,
            position.X * matrix.M12 + position.Y * matrix.M22 + position.Z * matrix.M32 + matrix.M42,
            position.X * matrix.M13 + position.Y * matrix.M23 + position.Z * matrix.M33 + matrix.M43);
    }

    protected static float GetAngle(Vector3 pointA, Vector3 pointB)
    {
        var angle = MathF.Acos(Vector3.Dot(pointA.Normalized(), pointB.Normalized()));
        return angle;
    }

    protected abstract bool OnFire(Vector3 point, GameWorld world, GameObject? target, bool server);

    public bool Fire(Vector3 point, GameWorld world, GameObject? target = null, bool fromServer = false)
    {
        if (!fromServer && Parent.TryGetComponent<ShipPhysicsComponent>(out var flight) &&
            flight.EngineState is EngineStates.Cruise or EngineStates.CruiseCharging)
        {
            return false;
        }

        if (CurrentCooldown > 0 && !fromServer)
        {
            return false;
        }

        // Cloaked ships can't fire weapons
        return !Parent.Flags.HasFlag(GameObjectFlags.Cloaked) && OnFire(point, world, target, fromServer);
    }
}
