using System;
using LibreLancer.Resources;
using LibreLancer.Data.GameData.Items;
using LibreLancer.Server;
using LibreLancer.Server.Components;
using LibreLancer.World.Components;

namespace LibreLancer.World.Equipments;

public class Shield : EquipmentModelObject<ShieldEquipment>
{
    public float ShieldHealth
    {
        get => _health < MinHealth ? 0 : _health;
        set => _health = value;
    }

    public bool IsOnline => ShieldHealth >= MinHealth && rebuildTimeRemaining < 0;

    private float _health;
    private float MinHealth => Equipment.Def.OfflineThreshold * Equipment.Def.MaxCapacity;
    private double rebuildTimeRemaining = 0f;
    private double suppressTimer;
    private float suppressedRestoreHealth;
    private bool shieldHpActive = false;
    private readonly bool updateCapacities;

    public Shield(
        GameObject parent,
        Hardpoint? attachment,
        ShieldEquipment equipment,
        EquipmentType type,
        ResourceManager resources) : base(parent, attachment, equipment, type, resources, true)
    {
        ShieldHealth = equipment.Def.MaxCapacity;
        updateCapacities = type == EquipmentType.Server;
    }

    public void Suppress(double duration, GameWorld world)
    {
        suppressTimer = duration;
        suppressedRestoreHealth = Math.Max(suppressedRestoreHealth, _health);
        _health = 0;
    }

    internal NpcShieldTransferStateV1 CaptureTransferState() =>
        new(_health, Math.Max(0, suppressTimer), suppressedRestoreHealth);

    internal void RestoreTransferState(NpcShieldTransferStateV1 state)
    {
        _health = Math.Clamp(state.Health, 0, Equipment.Def.MaxCapacity);
        suppressedRestoreHealth = Math.Clamp(state.SuppressedRestoreHealth, 0, Equipment.Def.MaxCapacity);
        suppressTimer = Math.Max(0, state.SuppressionRemainingSeconds);
        if (suppressTimer > 0)
            _health = 0;
        shieldHpActive = false;
    }

    public bool Damage(float incomingDamage)
    {
        if (_health > MinHealth)
        {
            _health -= incomingDamage;
            if (_health <= MinHealth)
            {
                _health = 0;
            }

            if (Parent.TryGetComponent<SNPCComponent>(out var n))
                n.TakingDamage(incomingDamage);

            if (Parent.TryGetComponent<SSolarComponent>(out var s))
                s.SendSolarUpdate = true;

            // This hit has knocked out the shield, set the rebuild timer
            if (_health <= MinHealth)
            {
                rebuildTimeRemaining = Equipment.Def.OfflineRebuildTime;
            }

            return true;
        }

        return false;
    }

    void UpdateCapacities(double delta)
    {
        if (!updateCapacities)
            return;

        rebuildTimeRemaining -= delta;

        if (suppressTimer > 0)
        {
            _health = 0;
            suppressTimer = double.MaxNative(0, suppressTimer - delta);
            if (suppressTimer > 0)
            {
                _health = Math.Max(suppressedRestoreHealth, MinHealth);
                suppressedRestoreHealth = 0;
            }
        }
        else
        {
            _health += (float)(delta * Equipment.Def.RegenerationRate);
            _health = Math.Clamp(_health, 0, Equipment.Def.MaxCapacity);
        }
    }

    public override void OnUpdate(double delta, GameWorld world)
    {
        UpdateCapacities(delta);
        if (rebuildTimeRemaining < 0 && ShieldHealth >= MinHealth && !shieldHpActive)
        {
            shieldHpActive = true;
            if (Parent.TryGetComponent<ShipComponent>(out var ship))
            {
                ship.ActivateShieldBubble(Attachment!.Name);
            }
        }
        else if (ShieldHealth < MinHealth && shieldHpActive)
        {
            shieldHpActive = false;
            if (Parent.TryGetComponent<ShipComponent>(out var ship))
            {
                ship.DeactivateShieldBubble(Attachment!.Name);
            }
        }
    }
}
