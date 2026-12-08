using System;
using UnityEngine;

namespace Raid.World
{
    [Serializable]
    public struct SeabedSalvageRecord
    {
        public string stableId;
        public string slotId;
        public int generation;
        public int worldSeed;
        public byte resource;
        public byte variant;
        public Vector3 position;
        public Quaternion rotation;
        public float scale;

        public static SeabedSalvageRecord FromSlot(TeamProgress.SeabedSalvageSlotState slot, int worldSeed) => new()
        {
            stableId = slot.InstanceId(worldSeed),
            slotId = slot.slotId,
            generation = slot.generation,
            worldSeed = worldSeed,
            resource = (byte)slot.resource,
            variant = (byte)slot.variant,
            position = slot.position,
            rotation = slot.rotation,
            scale = slot.scale
        };

        public SeabedSalvagePlacement Placement => new()
        {
            stableId = stableId,
            resource = (SeabedSalvageResource)resource,
            variant = variant,
            position = position,
            rotation = rotation,
            scale = scale
        };
    }
}
