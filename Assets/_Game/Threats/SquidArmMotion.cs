using System;
using UnityEngine;

namespace Raid
{
    // The Tripo artist rig has a single crown shared by the brachial chains and the head.
    // Length here is measured along each actual arm, including arms that curl back on themselves.
    [DisallowMultipleComponent]
    public sealed class SquidArmMotion : MonoBehaviour
    {
        public Transform crown, head, body;
        [Header("Arm posture (degrees)")]
        [Range(0,40)] public float swimSweep = 19f;
        [Range(0,65)] public float warningSpread = 39f;
        [Range(0,75)] public float holdingCurl = 48f;
        [Range(0,30)] public float tipRoll = 17f;

        struct Link
        {
            public int parent;
            public Vector3 edge, hinge;
            public float arc, phase, reach;
        }

        Link[] links;
        Vector3[] posed;
        int crownIndex;
        Matrix4x4 armFrame;
        Quaternion aim = Quaternion.identity;
        float warning, strike, hold, pump;
        public int ChainCount { get; private set; }

        internal void Bind(TripoSwimRig rig)
        {
            if (!crown || !head || !body) return;
            crownIndex = Array.IndexOf(rig.joints, crown);
            if (crownIndex < 0) return;
            links = new Link[rig.joints.Length];
            posed = new Vector3[links.Length];
            for (int i = 0; i < links.Length; i++) links[i].parent = -1;
            foreach (Transform root in crown)
            {
                if (root == head) continue;
                var tip = root;
                while (tip.childCount == 1) tip = tip.GetChild(0);
                int tipIndex = Array.IndexOf(rig.joints, tip);
                if (tipIndex < 0) continue;
                var radial = rig.bindPoints[tipIndex] - rig.bindPoints[crownIndex];
                radial.z = 0;
                if (radial.sqrMagnitude < .00001f) continue;
                Vector3 hinge = Vector3.Cross(Vector3.forward, radial.normalized);
                float phase = Mathf.Atan2(radial.y, radial.x);
                float distance = 0;
                int parent = crownIndex;
                for (Transform joint = root; joint; joint = joint.childCount == 1 ? joint.GetChild(0) : null)
                {
                    int i = Array.IndexOf(rig.joints, joint);
                    if (i < 0) break;
                    var edge = rig.bindPoints[i] - rig.bindPoints[parent];
                    distance += edge.magnitude;
                    links[i] = new Link { parent = parent, edge = edge, hinge = hinge, arc = distance, phase = phase };
                    parent = i;
                }
                if (distance < .001f) continue;
                // The two long catching arms aim first. Shorter oral arms curl to brace the beak.
                float reach = Mathf.InverseLerp(.6f, 1.65f, distance);
                for (int i = parent; i != crownIndex; i = links[i].parent)
                {
                    links[i].arc /= distance;
                    links[i].reach = reach;
                }
                ChainCount++;
            }
        }

        internal void SetIntent(float spread, bool firing, bool gripping, float jet, Vector3 targetDirection)
        {
            float follow = 1 - Mathf.Exp(-Time.deltaTime * 14);
            warning = Mathf.Lerp(warning, spread, follow);
            strike = Mathf.Lerp(strike, firing ? 1 : 0, follow);
            hold = Mathf.Lerp(hold, gripping ? 1 : 0, follow);
            pump = jet;
            var local = transform.InverseTransformDirection(targetDirection.normalized);
            var toward = local.sqrMagnitude > .5f
                ? Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(Vector3.forward, local), 30)
                : Quaternion.identity;
            aim = Quaternion.Slerp(aim, toward, follow);
        }

        internal bool Pose(int i, Vector3 bind, float phase, float effort, ref Vector3 position, ref Quaternion facing)
        {
            if (links == null) return false;
            if (i == crownIndex)
            {
                posed[i] = bind;
                position = body.TransformPoint(bind);
                facing = body.rotation;
                armFrame = transform.localToWorldMatrix * Matrix4x4.Rotate(body.localRotation);
                armFrame.SetColumn(3, new Vector4(position.x, position.y, position.z, 1));
                return true;
            }
            ref Link link = ref links[i];
            if (link.parent < 0) return false;

            float arc = link.arc;
            float offset = phase * .86f + link.phase;
            float wave = Mathf.Sin(offset - arc * 4.7f);
            float sweep = swimSweep * effort * (wave * .58f + .42f - pump);
            float spread = warning * warningSpread - strike * (15 + 18 * link.reach);
            float grip = hold * (Mathf.Sin(offset - arc * 3f) * 7 - holdingCurl * arc);
            float roll = tipRoll * Mathf.Sin(offset * .73f - arc * 4.1f) * arc * effort;
            var bend = Quaternion.AngleAxis(roll, Vector3.forward)
                * Quaternion.AngleAxis((sweep + spread + grip) * arc, link.hinge);
            bend = Quaternion.SlerpUnclamped(Quaternion.identity, aim, arc * link.reach * (strike + hold)) * bend;
            posed[i] = posed[link.parent] + bend * link.edge;
            // Keep each articulated segment its rest length after anchoring the crown on the breathing body.
            position = armFrame.MultiplyPoint3x4(posed[i] - posed[crownIndex]);
            facing = body.rotation * bend;
            return true;
        }
    }
}
