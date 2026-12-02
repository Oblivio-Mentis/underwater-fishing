using UnityEngine;
namespace Raid.Nereid
{
    // Coordinates in the existing FBX's bow frame, in metres. Everything inside the oral collar stays fixed.
    public static class NereidBowProfile03
    {
        const float Collar=19f, Ease=2.5f, AxialGain=1.49f, GirdleHeight=7f;
        static Vector2 Girth(float past)
        {
            float width=Mathf.SmoothStep(0,1,Mathf.Clamp01(past/10.5f));
            float depth=Mathf.SmoothStep(0,1,Mathf.Clamp01((past-.9f)/11f));
            return new Vector2(1+1.02f*width,1+3.48f*depth);
        }
        static float ShelfDrop(float modelZ) =>
            3.2f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(35,48,modelZ))+
            10.2f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(52,67,modelZ))+
            1.2f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(35,42,modelZ))*
                (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(47,54,modelZ)));

        public static Vector3 ToModel(Vector3 rest)
        {
            float past=rest.z-Collar;
            if(past<=0) return rest;
            var girth=Girth(past);
            float z=rest.z+AxialGain*past*past/(past+Ease);
            return new Vector3(rest.x*girth.x,GirdleHeight+(rest.y-GirdleHeight)*girth.y-ShelfDrop(z),z);
        }
        public static Vector3 ToRest(Vector3 model)
        {
            float d=model.z-Collar;
            if(d<=0) return model;
            // Positive root of d = p + g*p*p/(p+ease).
            float b=Ease-d;
            float past=(Mathf.Sqrt(b*b+4*(1+AxialGain)*Ease*d)-b)/(2*(1+AxialGain));
            var girth=Girth(past);
            return new Vector3(model.x/girth.x,GirdleHeight+(model.y+ShelfDrop(model.z)-GirdleHeight)/girth.y,Collar+past);
        }
    }
}
