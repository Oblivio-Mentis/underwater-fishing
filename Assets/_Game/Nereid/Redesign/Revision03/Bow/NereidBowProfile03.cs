using UnityEngine;
namespace Raid.Nereid
{
    // Coordinates in the existing FBX's bow frame, in metres. Everything inside the oral collar stays fixed.
    public static class NereidBowProfile03
    {
        const float Collar=19f, Ease=2.5f, AxialGain=.80f;
        static Vector2 Girth(float past)
        {
            float u=Mathf.SmoothStep(0,1,Mathf.Clamp01(past/8.5f));
            return new Vector2(1+.62f*u,1+.66f*u);
        }
        public static Vector3 ToModel(Vector3 rest)
        {
            float past=rest.z-Collar;
            if(past<=0) return rest;
            var girth=Girth(past);
            return new Vector3(rest.x*girth.x,3.5f+(rest.y-3.5f)*girth.y,
                rest.z+AxialGain*past*past/(past+Ease));
        }
        public static Vector3 ToRest(Vector3 model)
        {
            float d=model.z-Collar;
            if(d<=0) return model;
            // Positive root of d = p + g*p*p/(p+ease).
            float b=Ease-d;
            float past=(Mathf.Sqrt(b*b+4*(1+AxialGain)*Ease*d)-b)/(2*(1+AxialGain));
            var girth=Girth(past);
            return new Vector3(model.x/girth.x,3.5f+(model.y-3.5f)/girth.y,Collar+past);
        }
    }
}
