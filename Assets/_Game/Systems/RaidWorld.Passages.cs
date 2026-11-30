using FishNet.Object.Synchronizing;
using Raid.Nereid;

namespace Raid
{
    public sealed partial class RaidWorld
    {
        readonly SyncVar<PassageMotion> machineryDoor = new();
        readonly SyncVar<PassageMotion> pumpDoor = new();

        readonly SyncVar<PassageMotion> researchDoor = new();
        readonly SyncVar<PassageMotion> separationDoor = new();

        SyncVar<PassageMotion> Passage(PassageId id) => id switch
        {
            PassageId.Machinery => machineryDoor,
            PassageId.Pump => pumpDoor,
            PassageId.Research => researchDoor,
            PassageId.Separation => separationDoor,
            _ => throw new System.ArgumentOutOfRangeException(nameof(id))
        };

        internal PassageMotion PassageState(PassageId id) => Passage(id).Value;

        internal void SetPassageState(PassageId id, PassageMotion motion)
        {
            if (!IsServerInitialized) return;
            Passage(id).Value = motion;
        }
    }
}
