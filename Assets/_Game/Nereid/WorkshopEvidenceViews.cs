#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using UnityEngine;
using Raid.Factory;

namespace Raid.Nereid.Editor
{
    // One deterministic shot catalogue for the editor contact sheets and live QA recorder.
    public static class WorkshopEvidenceViews
    {
        public const int Count = 48;
        public static void SetPose(Camera eye, FactoryVisuals mill, Transform hull, int number)
        {
            if (number < 0 || number >= Count) throw new ArgumentOutOfRangeException(nameof(number));
            var lanes = mill.processingLanes;
            Vector3 landing=Vector3.zero,cut=Vector3.zero;
            foreach(var lane in lanes)
            {
                landing+=lane.landing.position/lanes.Length;
                cut+=lane.intake.position/lanes.Length;
            }
            Vector3 up=hull.up, along=Vector3.ProjectOnPlane(cut-landing,up).normalized;
            Vector3 side=Vector3.Cross(up,along).normalized;
            Vector3 focus=Vector3.Lerp(landing,cut,.46f);
            float metre=hull.TransformVector(Vector3.up).magnitude, span=0;
            foreach(var lane in lanes)
                span=Mathf.Max(span,Mathf.Abs(Vector3.Dot(lane.landing.position-landing,side)));

            Vector3 eyePos,screenUp;
            int n=number%16;
            if(number<16)
            {
                // A nearly overhead inspection view, below the ceiling, with the
                // widest dimension of the four-track bed across the screen.
                float height=new[]{1f,1.27f,1.55f,1.82f}[n/4];
                float offset=new[]{-.75f,-.35f,.2f,.65f}[n%4];
                eyePos=focus+(up*height+along*offset)*metre;
                screenUp=along;
            }
            else if(number<32)
            {
                // Oblique views from both ends of the room, forward and rear corners.
                float sign=n<8?-1:1;
                float height=(n&1)==0 ? 1.00f : 1.52f;
                float longitudinal=(n&2)==0 ? -.75f : .65f;
                float margin=(n&4)==0 ? .33f : 1.15f;
                eyePos=focus+side*sign*(span+margin*metre)+(up*height+along*longitudinal)*metre;
                screenUp=up;
            }
            else
            {
                // Central aisle and cross-gallery viewpoints immediately inside the bay.
                float lateral=new[]{-.70f,-.24f,.24f,.70f}[n%4];
                float height=n<8 ? 1.03f : 1.58f;
                float longitudinal=(n&4)==0 ? -1.02f : 1.04f;
                eyePos=focus+(up*height+along*longitudinal)*metre+side*lateral*span;
                screenUp=up;
            }
            eye.transform.SetPositionAndRotation(eyePos,Quaternion.LookRotation(focus-eyePos,screenUp));
            eye.ResetWorldToCameraMatrix();
            eye.ResetProjectionMatrix();
            eye.orthographic=false;
            eye.aspect=16f/9f;
            float tangent=0;
            foreach(var lane in lanes)
                foreach(var target in new[]{lane.landing.position,lane.intake.position,lane.cutter.position})
                {
                    Vector3 p=eye.transform.InverseTransformPoint(target);
                    tangent=Mathf.Max(tangent,Mathf.Max(Mathf.Abs(p.y),Mathf.Abs(p.x)/eye.aspect)/Mathf.Max(.08f,p.z));
                }
            eye.fieldOfView=Mathf.Clamp(2*Mathf.Atan(tangent*1.12f)*Mathf.Rad2Deg,44,124);
            eye.nearClipPlane=.03f;
        }
    }
}
#endif
