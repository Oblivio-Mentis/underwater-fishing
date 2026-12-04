using System;
using System.Linq;
using Raid.Factory;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Raid.Nereid.Editor
{
    public static class ServiceDeckMill
    {
        const string Assembly = "Port mill bay - overhead gravity distributor";
        const string Root = "Assets/_Game/Nereid/ShipRebuild/";

        public static void Apply(Transform ship)
        {
            var factory = Object.FindObjectsByType<FactoryVisuals>()
                .Single(f => f.gameObject.scene == ship.gameObject.scene);
            var supports = ship.Find("Separation manifold and support skids");
            var lanes = factory.processingLanes;
            if (!supports || lanes.Length != 4 || !factory.processRoute || !factory.processRoute.destination)
                throw new InvalidOperationException("The finished four-lane separation workshop must be installed first.");
            var installed = ship.Find(Assembly);
            if (installed)
            {
                FitReceiver(ship, installed, factory.processRoute);
                return;
            }

            var banks = lanes.GroupBy(l => l.spout.GetComponentInParent<ProcessorDriveVisual>())
                .OrderBy(b => ship.InverseTransformPoint(b.First().cutter.position).z).ToArray();
            if (banks.Length != 2 || banks.Any(b => !b.Key || b.Count() != 2))
                throw new InvalidOperationException("Each separator needs two working belts and a shared discharge bell.");

            Disable(supports.Find("Open press inspection saddles"));
            Disable(ship.Find("Watch deck revision/Grinder distribution manifold"));
            var outlet = ship.InverseTransformPoint(factory.processRoute.destination.transform.position);
            var assembly = new GameObject(Assembly).transform;
            assembly.SetParent(ship, false);

            for (int i = 0; i < banks.Length; i++)
            {
                var bank = banks[i];
                var pair = bank.ToArray();
                var cutter = ship.InverseTransformPoint((pair[0].cutter.position + pair[1].cutter.position) * .5f);
                var landing = ship.InverseTransformPoint((pair[0].landing.position + pair[1].landing.position) * .5f);
                var target = new Vector3(-4.45f, cutter.y, i == 0 ? -14.10f : -9.90f);
                var towardCutter = Vector3.ProjectOnPlane(cutter - landing, Vector3.up);
                var yaw = Quaternion.AngleAxis(Vector3.SignedAngle(towardCutter, Vector3.left, Vector3.up), Vector3.up);
                var worldYaw = ship.rotation * yaw * Quaternion.Inverse(ship.rotation);

                void Place(Transform t)
                {
                    var p = ship.InverseTransformPoint(t.position);
                    t.SetPositionAndRotation(ship.TransformPoint(target + yaw * (p - cutter)), worldYaw * t.rotation);
                    Save(t);
                }

                // Both proxy colliders and their visual plinth belong to the actual press.
                var baseParts = supports.Cast<Transform>().Where(t =>
                    (t.name == "Isolated press plinth" || t.name == "Press physical envelope")
                    && (ship.InverseTransformPoint(t.position).z < -12f) == (i == 0)).ToArray();
                if (baseParts.Length != 2) throw new InvalidOperationException("Missing mill base or physical envelope.");
                foreach (var t in baseParts) Place(t);
                Place(bank.Key.transform);
                foreach (var lane in pair) Place(lane.landing.parent);

                // Keep the existing replicated lane references. Their shared spout is the actual
                // transfer waypoint used by the fish after leaving the common pressure pipe.
                var bell = bank.Key.intakeCollar;
                var heads = pair.Select(l => ship.InverseTransformPoint(l.landing.position)).ToArray();
                var discharge = (heads[0] + heads[1]) * .5f + Vector3.up * .94f;
                bell.position = ship.TransformPoint(discharge);
                Save(bell);
                foreach (var r in bell.GetComponentsInChildren<MeshRenderer>(true))
                {
                    r.enabled = false;
                    Save(r);
                }
                BuildChute(assembly, i, outlet, discharge, heads);
            }

            factory.processorIntake.position = lanes[1].intake.position;
            factory.processorGrinder.position = lanes[1].cutter.position;
            Save(factory.processorIntake);
            Save(factory.processorGrinder);
            FitReceiver(ship, assembly, factory.processRoute);
            Physics.SyncTransforms();
        }

        static void FitReceiver(Transform ship, Transform parent, NereidPipeRoute pipe)
        {
            const string label = "Bolted two-way pressure head";
            if (parent.Find(label)) return;
            var end = ship.InverseTransformPoint(pipe.destination.transform.position);
            var axis = (end - ship.InverseTransformPoint(pipe.WorldPoint(.985f))).normalized;
            var side = Vector3.Cross(Vector3.up,axis).normalized;
            if (side.sqrMagnitude < .01f) side = Vector3.right;
            var up = Vector3.Cross(axis,side).normalized;
            var distance = pipe.transform.TransformVector(Vector3.right*pipe.radius).magnitude;
            float radius = ship.InverseTransformVector(ship.right*distance).magnitude;
            var mesh = new ShipSectionMesh(parent, Vector3.zero, label, end);
            var blue = Finish("Atlantic blue pressure steel");
            var graphite = Finish("Graphite forged frames");
            var silver = Finish("Machined titanium");
            var front = end+axis*(radius*.68f);
            mesh.Tube(blue,end-axis*.055f,front,radius*1.03f,radius*.85f,12);
            mesh.Tube(graphite,front,front+axis*.035f,radius*.88f,-1,12);
            mesh.Tube(silver,front+axis*.035f,front+axis*.056f,radius*.78f,-1,12);
            mesh.Tube(blue,front+axis*.056f,front+axis*.078f,radius*.63f,-1,12);
            for (int i=0;i<6;i++)
            {
                float t = (i+.5f)*Mathf.PI/3;
                var radial = Mathf.Cos(t)*up+Mathf.Sin(t)*side;
                var a = front+axis*.056f+radial*(radius*.70f);
                mesh.Tube(graphite,a,a+axis*.019f,.017f,-1,6);
            }
            mesh.Store(Root+"Meshes/ServiceDeckMillReceiver.asset");
        }

        static void BuildChute(Transform parent, int bank, Vector3 outlet, Vector3 discharge, Vector3[] beltHeads)
        {
            var steel = Finish("Atlantic blue pressure steel");
            var frame = Finish("Graphite forged frames");
            var edge = Finish("Machined titanium");
            var yellow = Finish("Rescue ochre");
            var lamp = Finish("Amber work light");

            var mesh = new ShipSectionMesh(parent, Vector3.zero,
                bank == 0 ? "Aft mill - lined feed flume" : "Forward mill - lined feed flume", discharge);
            var travel = (discharge - outlet).normalized;
            var side = Vector3.Cross(Vector3.up, travel).normalized;
            var normal = Vector3.Cross(travel, side);
            var bedStart = outlet - normal * .15f;
            var bedEnd = discharge - normal * .14f;

            // Folded, open-topped gravity flume. Its interior follows the same straight line
            // as an incoming fish. The hems and transverse cradles visibly meet the shell.
            mesh.Beam(steel, bedStart, bedEnd, .34f, .036f);
            foreach (int sign in new[] {-1,1})
            {
                var lip = side * (.168f * sign) + normal * .049f;
                mesh.Beam(steel, bedStart + lip, bedEnd + lip, .032f, .12f);
                lip += normal * .060f;
                mesh.Tube(edge, bedStart + lip, bedEnd + lip, .017f, -1, 8);
            }
            foreach (float t in new[] {.21f,.54f,.87f})
            {
                var bearing = Vector3.Lerp(bedStart,bedEnd,t) - normal * .030f;
                mesh.Beam(frame,bearing-side*.20f,bearing+side*.20f,.062f,.043f);
            }

            // Split the flow into two paths directly above the full-size conveyor heads.
            // The rails end early so the player sees the remaining free fall.
            foreach (var head in beltHeads)
            {
                float sign = Mathf.Sign(head.z - discharge.z);
                var upper = discharge + Vector3.forward * (sign * .022f) - Vector3.up * .13f;
                var lower = Vector3.Lerp(discharge,head,.65f);
                lower.y = discharge.y + (head.y - discharge.y) * (.65f * .65f) - .13f;
                var mid = (upper + lower) * .5f + Vector3.up * .043f;
                foreach (float dx in new[] {-.10f,.10f})
                {
                    var lift = Vector3.right * dx;
                    mesh.Tube(edge,upper+lift,mid+lift,.023f,-1,8);
                    mesh.Tube(edge,mid+lift,lower+lift,.023f,-1,8);
                }
                mesh.Beam(steel,upper,mid,.18f,.033f);
                mesh.Beam(steel,mid,lower,.18f,.033f);

                var foot = head + new Vector3(-.12f, -.13f, sign*.33f);
                var top = new Vector3(foot.x, discharge.y-.16f, foot.z);
                var support = new Vector3(discharge.x,discharge.y-.15f,foot.z);
                mesh.Box(frame,foot,new Vector3(.20f,.075f,.15f));
                mesh.Beam(steel,foot,top,.061f,.081f);
                mesh.Beam(frame,top,support,.065f,.08f);
                mesh.Beam(frame,support,discharge-Vector3.up*.15f,.065f,.08f);
                mesh.Beam(edge,Vector3.Lerp(foot,top,.75f),Vector3.Lerp(support,discharge-Vector3.up*.15f,.38f),.034f,.037f);
                mesh.Box(yellow,top-Vector3.up*.12f,new Vector3(.072f,.095f,.089f));
                mesh.Box(lamp,top+Vector3.right*.034f-Vector3.up*.12f,new Vector3(.012f,.02f,.052f));
            }
            string path = Root + "Meshes/ServiceDeckMillFeed" + (bank + 1) + ".asset";
            mesh.UpdateStoredGeometry(AssetDatabase.LoadAssetAtPath<Mesh>(path));
            mesh.Store(path);
        }

        static Material Finish(string name)
        {
            return AssetDatabase.LoadAssetAtPath<Material>(Root + "Materials/" + name + ".mat")
                ?? throw new InvalidOperationException("Missing mill finish " + name);
        }

        static void Disable(Transform t)
        {
            if (!t) return;
            t.gameObject.SetActive(false);
            Save(t.gameObject);
        }

        static void Save(Object obj)
        {
            EditorUtility.SetDirty(obj);
            if (PrefabUtility.IsPartOfPrefabInstance(obj))
                PrefabUtility.RecordPrefabInstancePropertyModifications(obj);
        }
    }
}
