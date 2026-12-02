using Raid.Vfx;
using UnityEngine;

namespace Raid.Nereid
{
    public sealed partial class NereidCreatureMotion
    {
        [Tooltip("Anatomical rest-frame coordinates. The scene gizmos show the fitted position on the enlarged gills. Mirrored on both sides.")]
        public Vector3 forwardGill=new(6.54f,8.80f,35.9f);
        public Vector3 rearGill=new(7.03f,9.50f,39.6f);
        int swallowWaterStep=3,releaseWaterStep=3;
        float lastPhase=-1,nextEmission;
        Camera viewer;

        void PresentGillWater(float phase,float inhale,float meal,float alarm,float irritation)
        {
            // Water is expelled once on the falling flank of the same cycle which expands the gills.
            bool exhaling=lastPhase>=0 && lastPhase<2.17f && phase>=2.17f;
            lastPhase=phase;
            if(waterResponse<=0 || Time.time<nextEmission || !WaterFx.PresentationEnabled) return;
            bool mealDue=meal>=.23f+swallowWaterStep*.22f && swallowWaterStep<3;
            bool releaseDue=alarm>=.025f+releaseWaterStep*.24f && releaseWaterStep<3;
            if(!exhaling && !mealDue && !releaseDue) return;
            if(!viewer || !viewer.isActiveAndEnabled) viewer=Camera.main;
            if(!viewer) return;

            int stage=releaseDue ? releaseWaterStep++ : mealDue ? swallowWaterStep++ : 0;
            float strength=releaseDue ? Mathf.Lerp(.75f,1.65f,irritation) : mealDue ? .79f : .24f;
            float along=releaseDue || mealDue ? stage*.47f : .32f;
            Vector3 port=Vector3.Lerp(forwardGill,rearGill,along);
            port.x+=inhale*.28f;
            nextEmission=Time.time+.16f;
            for(int side=-1;side<=1;side+=2)
            {
                Vector3 local=port;
                local.x=side<0?-local.x+Mathf.Lerp(1.19f,.84f,along):local.x;
                var point=transform.TransformPoint(local);
                if((viewer.transform.position-point).sqrMagnitude>waterRange*waterRange || !WaterFx.WaterAt(point)) continue;
                float curl=(side<0 ? -.07f : .08f)+stage*.11f;
                Vector3 direction=transform.TransformDirection(new Vector3(side*(.23f+curl),
                    .16f+.15f*stage+curl*.30f,.91f)).normalized;
                Vector3 cross=transform.TransformDirection(new Vector3(side,.3f,-.14f));
                float power=strength*waterResponse;
                if(releaseDue)
                {
                    // Each slit releases a different section of an open fan; a tubular jet would
                    // project an isolated, bright ring past the silhouette in the bow spotlights.
                    var look=FishingArt.Active;
                    float span=(1.16f+.24f*stage)*Mathf.Sqrt(power);
                    FishingWake.Emit(point,direction,cross,span,span*(2.17f+.27f*stage),
                        look.deflection*power*1.14f,.87f+.19f*stage,false,
                        stage==1 ? FishingWaterForm.Crescent : FishingWaterForm.Fan,
                        .94f+.14f*stage,look.currentVisibility*power*.83f);
                }
                else
                    FishingWake.PredatorImpulse(AttackWaterMotion.TailRoll,point,direction,cross,
                        Mathf.Lerp(.67f,2.05f,Mathf.Clamp01(power)),1.8f+power*2,
                        power*1.26f,.86f+power*.38f);
                var air=new FishingWaterStyle { count=releaseDue ? 3 : mealDue ? 2 : 1, contrast=1.12f,
                    lifetime=1.22f, speed=1.08f };
                WaterFx.Emit(WaterFxKind.FlankBubbleCluster,point,direction,Mathf.Clamp(power,.12f,1.65f),
                    direction*(.89f+power*.73f)+transform.up*.22f,.50f+.82f*power,fishing:air);
            }
        }

#if UNITY_EDITOR
        void OnDrawGizmosSelected()
        {
            Gizmos.color=new Color(.43f,.83f,.89f,.8f);
            foreach(var anchor in new[]{forwardGill,rearGill})
                for(int side=-1;side<=1;side+=2)
                    Gizmos.DrawWireSphere(transform.TransformPoint(new Vector3(side<0?-anchor.x+(anchor==forwardGill?1.19f:.84f):anchor.x,anchor.y,anchor.z)),.19f);
        }
#endif

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        [ContextMenu("Visual preview/Rest")]
        void PreviewRest() => PreviewMantleForArtReview("idle");
        [ContextMenu("Visual preview/Swallow")]
        void PreviewMeal() => PreviewMantleForArtReview("feed");
        [ContextMenu("Visual preview/Irritated discharge")]
        void PreviewAlarm() => PreviewMantleForArtReview("anger");

        public void PreviewMantleForArtReview(string state)
        {
            if(!Application.isPlaying) return;
            ClearFeedingReaction();
            switch(state)
            {
                case "feed": ConfirmedSwallow(); break;
                case "charge": PrepareBurp(1.4f); break;
                case "anger": ConfirmedBurp(2.3f); break;
            }
        }
#endif
    }
}
