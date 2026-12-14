using System;
using System.Collections.Generic;

namespace LibreLancer.Graphics;

/// <summary>Maps one logical resource to a compatible physical allocation slot.</summary>
public readonly record struct SystemRenderResourceAllocation(
    SystemRenderResourceId Resource,
    int Slot,
    int FirstUse,
    int LastUse,
    SystemRenderResourceDescription Description);

/// <summary>
/// Backend-neutral slot assignments derived from a compiled resource lifetime
/// plan. The backend still resolves extents and formats and creates the targets.
/// </summary>
public sealed class SystemRenderResourceAllocationPlan
{
    private sealed class Slot(SystemRenderResourceDescription description)
    {
        public SystemRenderResourceDescription Description { get; } = description;
        public List<SystemRenderResourceId> Resources { get; } = new();
    }

    private readonly SystemRenderResourceAllocation[] allocations;
    private readonly SystemRenderResourceDescription[] slots;

    private SystemRenderResourceAllocationPlan(SystemRenderResourceAllocation[] allocations,
        SystemRenderResourceDescription[] slots)
    {
        this.allocations = allocations;
        this.slots = slots;
    }

    public ReadOnlySpan<SystemRenderResourceAllocation> Allocations => allocations;
    public int SlotCount => slots.Length;

    public SystemRenderResourceDescription GetSlotDescription(int slot)
    {
        if ((uint)slot >= (uint)slots.Length)
            throw new ArgumentOutOfRangeException(nameof(slot));
        return slots[slot];
    }

    public static SystemRenderResourceAllocationPlan Create(SystemRenderResourceLifetimePlan lifetimes,
        bool includeConditional = false)
    {
        ArgumentNullException.ThrowIfNull(lifetimes);
        var ordered = new List<SystemRenderResourceLifetime>();
        foreach (var lifetime in lifetimes.Lifetimes)
            if (lifetimes.CanAllocateTransient(lifetime.Resource, includeConditional))
                ordered.Add(lifetime);
        ordered.Sort(static (a, b) =>
        {
            var firstUse = a.FirstUse.CompareTo(b.FirstUse);
            return firstUse != 0 ? firstUse : ((int)a.Resource).CompareTo((int)b.Resource);
        });

        var slots = new List<Slot>();
        var assignments = new List<SystemRenderResourceAllocation>(ordered.Count);
        foreach (var lifetime in ordered)
        {
            var slotIndex = -1;
            for (var i = 0; i < slots.Count; i++)
            {
                var compatible = true;
                foreach (var other in slots[i].Resources)
                {
                    if (lifetimes.CanAlias(lifetime.Resource, other, includeConditional))
                        continue;
                    compatible = false;
                    break;
                }
                if (!compatible)
                    continue;
                slotIndex = i;
                break;
            }

            if (slotIndex < 0)
            {
                slotIndex = slots.Count;
                slots.Add(new Slot(lifetime.Description));
            }
            slots[slotIndex].Resources.Add(lifetime.Resource);
            assignments.Add(new SystemRenderResourceAllocation(lifetime.Resource, slotIndex,
                lifetime.FirstUse, lifetime.LastUse, lifetime.Description));
        }

        var descriptions = new SystemRenderResourceDescription[slots.Count];
        for (var i = 0; i < slots.Count; i++)
            descriptions[i] = slots[i].Description;
        return new SystemRenderResourceAllocationPlan(assignments.ToArray(), descriptions);
    }
}
