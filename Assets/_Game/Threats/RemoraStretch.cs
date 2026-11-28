using UnityEngine;

namespace Raid
{
    internal struct RemoraStretch
    {
        static readonly int Jaw=Shader.PropertyToID("_RemoraJaw");
        static readonly int Forward=Shader.PropertyToID("_RemoraForward");
        static readonly int Pull=Shader.PropertyToID("_RemoraPull");

        public Vector3 mouth, direction, displacement;
        public float inverseLength;

        internal static RemoraStretch Between(Vector3 mouth,Vector3 grip,Vector3 displacement)
        {
            var span=grip-mouth;
            float length=span.magnitude;
            if(length<.025f || displacement.sqrMagnitude<.000001f)return default;
            return new RemoraStretch {
                mouth=mouth,direction=span/length,displacement=displacement,inverseLength=1/length
            };
        }

        internal void Apply(MaterialPropertyBlock properties)
        {
            properties.SetVector(Jaw,new Vector4(mouth.x,mouth.y,mouth.z,inverseLength));
            properties.SetVector(Forward,direction);
            properties.SetVector(Pull,displacement);
        }

        internal Vector3 Point(Vector3 world)
        {
            if(inverseLength<=0)return world;
            Vector3 fromJaw=world-mouth;
            float along=Vector3.Dot(fromJaw,direction);
            float weight=Mathf.SmoothStep(0,1,along*inverseLength);
            float taper=Mathf.Clamp01(displacement.magnitude*inverseLength*.62f)*weight*.34f;
            return world+displacement*weight-(fromJaw-direction*along)*taper;
        }
    }
}
