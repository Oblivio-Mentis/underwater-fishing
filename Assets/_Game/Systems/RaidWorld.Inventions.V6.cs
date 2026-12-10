using UnityEngine;

namespace Raid
{
    public sealed partial class RaidWorld
    {
        void TickV6EquipmentDelivery(TechRig rig, float dt)
        {
            if (team.rulesetId==TeamProgress.CurrentRuleset || rig.depth != CurrentDepth || rig.mode is "carried" or "dropped" or "spent" ||
                rig.contents.Count == 0) return;
            bool export = rig.kind switch
            {
                "vacuum" or "magnet" => GearFeature(rig, "auto"),
                "trap" or "cage" => GearFeature(rig, "delivery"),
                _ => false
            };
            if (!export || rig.kind == "cage" && (rig.baitId >= 0 || rig.mode != "captured")) return;

            rig.care -= dt;
            if (rig.care > 0) return;
            rig.care = 2f;
            if (IndustryManifest.Arrive(team, rig, progression, SaveTransaction) > 0)
            {
                if (rig.kind == "cage" && rig.contents.Count == 0)
                {
                    ClearGearHands(rig);
                    rig.mode = "placed";
                }
                Publish();
            }
        }
    }
}
