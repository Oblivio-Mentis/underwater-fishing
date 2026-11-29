using UnityEngine;

namespace Raid
{
    [CreateAssetMenu(menuName="RAID/VFX/Device water ports")]
    public sealed class DeviceWaterPorts : ScriptableObject
    {
        [System.Serializable]
        public class Outlets
        {
            public string device;
            [Tooltip("Local-space outlet positions on the installed shell. Slots fire in order.")]
            public Vector3[] ports;
            public Vector3 direction=Vector3.up;
            [Min(.04f)] public float interval=.5f;
            [Range(0,2)] public float intensity=1;
        }
        public Outlets[] devices;
        static DeviceWaterPorts instance;

        internal static Outlets Find(string device)
        {
            if(!instance)instance=Resources.Load<DeviceWaterPorts>("DeviceWaterPorts");
            if(instance && instance.devices!=null)
                foreach(var set in instance.devices)
                    if(set!=null && set.device==device && set.ports!=null && set.ports.Length>0)return set;
            return null;
        }
    }
}
