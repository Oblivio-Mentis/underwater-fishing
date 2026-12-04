using UnityEngine;

namespace Raid.Nereid
{
    // Both the bridge lock and the dry passageways use the authoritative physical leaf travel.
    public sealed class DoorIndicators : MonoBehaviour
    {
        public Renderer[] windows;
        public Transform[] dogs;
        [ColorUsage(false, true)] public Color latched = new(.51f,.59f,.63f);
        [ColorUsage(false, true)] public Color moving = new(1.13f,1.28f,1.34f);
        [ColorUsage(false, true)] public Color clear = new(.80f,.94f,1.02f);
        MaterialPropertyBlock ink;
        float last = -1;
        static readonly int Tint = Shader.PropertyToID("_BaseColor"), Emission = Shader.PropertyToID("_EmissionColor");

        internal void Show(float opening)
        {
            opening = Mathf.Clamp01(opening);
            if (Mathf.Abs(opening-last) < .001f) return;
            last = opening;
            ink ??= new MaterialPropertyBlock();
            // Cams release before the broad face travels, and seat last on closing.
            float turn = Mathf.SmoothStep(0,1,Mathf.Clamp01(opening * 4));
            foreach (var dog in dogs)
                if (dog) dog.localRotation = Quaternion.AngleAxis(-68f * turn, Vector3.forward);
            for (int i=0; i<windows.Length; i++)
            {
                if (!windows[i]) continue;
                float reached = Mathf.SmoothStep(0,1,opening*3-(i%3));
                Color light = opening <= .005f ? latched : Color.Lerp(moving,clear,reached);
                ink.SetColor(Tint,light);
                ink.SetColor(Emission,light * (opening > .005f ? 1.35f : .48f));
                windows[i].SetPropertyBlock(ink);
            }
        }
    }
}
