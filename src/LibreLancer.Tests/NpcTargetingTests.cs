using System;
using System.Numerics;
using LibreLancer.Data.Schema.Pilots;
using LibreLancer.Data.Schema.Ships;
using LibreLancer.Server.Components;
using LibreLancer.Server;
using LibreLancer.Server.Ai;
using LibreLancer.World;
using LibreLancer.World.Components;
using Xunit;
using GameDataShip = LibreLancer.Data.GameData.Ship;

namespace LibreLancer.Tests;

public class NpcTargetingTests
{
    [Theory]
    [InlineData(ShipType.Fighter, AttackTarget.Fighter)]
    [InlineData(ShipType.Freighter, AttackTarget.Freighter)]
    [InlineData(ShipType.Gunboat, AttackTarget.Gunboat)]
    [InlineData(ShipType.Cruiser, AttackTarget.Cruiser)]
    [InlineData(ShipType.Transport, AttackTarget.Transport)]
    [InlineData(ShipType.Capital, AttackTarget.Capital)]
    [InlineData(ShipType.Mining, AttackTarget.Anything)]
    public void ClassifiesShipAttackTargets(ShipType shipType, AttackTarget expected)
    {
        var obj = new GameObject();
        obj.AddComponent(new ShipComponent(new GameDataShip { ShipType = shipType }, obj));

        Assert.Equal(expected, SNPCComponent.ClassifyAttackTarget(obj));
    }

    [Fact]
    public void AimTargetMotion_FallsBackToTransformWithoutPhysicsBody()
    {
        var obj = new GameObject();
        var position = new Vector3(12, 34, 56);
        obj.SetTransform(new Transform3D(position, Quaternion.Identity));

        var (restoredPosition, velocity) = SNPCComponent.GetAimTargetMotion(obj);

        Assert.Equal(position, restoredPosition);
        Assert.Equal(Vector3.Zero, velocity);
    }

    [Fact]
    public void AttackTarget_StaleSpatialLookupEntryIsIgnoredAfterRemoval()
    {
        var obj = new GameObject();

        Assert.False(SNPCComponent.IsAvailableAttackTarget(obj));

        obj.Flags |= GameObjectFlags.Exists;
        Assert.True(SNPCComponent.IsAvailableAttackTarget(obj));

        obj.Flags &= ~GameObjectFlags.Exists;
        Assert.False(SNPCComponent.IsAvailableAttackTarget(obj));
    }

    [Fact]
    public void UnresolvedAmbientAttackTarget_CanBeDroppedOnlyForNpcAttackDirectives()
    {
        var npcTarget = new NpcAiTransferExtensionV1
        {
            DirectiveTarget = new NpcTransferObjectReferenceV1("npc", NpcId: Guid.NewGuid())
        };
        var characterTarget = npcTarget with
        {
            DirectiveTarget = new NpcTransferObjectReferenceV1("character", CharacterId: 1)
        };

        Assert.True(NPCManager.CanDropUnresolvedAmbientNpcAttackTarget(nameof(AiAttackState), npcTarget,
            hasMissionRuntime: false));
        Assert.False(NPCManager.CanDropUnresolvedAmbientNpcAttackTarget(nameof(AiAttackState), npcTarget,
            hasMissionRuntime: true));
        Assert.False(NPCManager.CanDropUnresolvedAmbientNpcAttackTarget(nameof(AiDockState), npcTarget,
            hasMissionRuntime: false));
        Assert.False(NPCManager.CanDropUnresolvedAmbientNpcAttackTarget(nameof(AiAttackState), characterTarget,
            hasMissionRuntime: false));
        Assert.False(NPCManager.CanDropUnresolvedAmbientNpcAttackTarget("none", npcTarget,
            hasMissionRuntime: false));
    }
}
