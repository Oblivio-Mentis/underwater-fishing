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

        internal static Vector3 PullToward(Vector3 jaw,Vector3 grip,Vector3 source,float length)
        {
            var line=source-grip;
            float travel=Mathf.Min(length,Mathf.Max(0,line.magnitude-.54f));
            var direction=line.normalized;
            Vector3 toJaw=jaw-grip;
            float along=Vector3.Dot(direction,toJaw);
            float width=Mathf.Min(.28f,toJaw.magnitude*.57f);
            float distanceSquared=(toJaw-direction*along).sqrMagnitude;
            if(along>0 && distanceSquared<width*width)
                travel=Mathf.Clamp(along-Mathf.Sqrt(width*width-distanceSquared),0,travel);
            return direction*travel;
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
            float step=Mathf.InverseLerp(.13f,1,along*inverseLength);
            float weight=step*step*(3-2*step);
            float bend=step*(1-step)*6*inverseLength/.87f;
            Vector3 tangent=(direction+displacement*bend).normalized;
            Vector3 radial=fromJaw-direction*along;
            Vector3 arc=Vector3.Cross(direction,tangent);
            radial+=Vector3.Cross(arc,radial)+Vector3.Cross(arc,Vector3.Cross(arc,radial))/
                Mathf.Max(.02f,1+Vector3.Dot(direction,tangent));
            float taper=Mathf.Lerp(1,.56f,Mathf.Clamp01(displacement.magnitude*inverseLength*.72f)*Mathf.Sin(weight*Mathf.PI*.74f));
            return mouth+direction*along+displacement*weight+radial*taper;
        }
    }
}
