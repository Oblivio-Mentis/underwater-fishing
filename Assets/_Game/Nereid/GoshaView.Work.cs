using Raid.Vfx;
using UnityEngine;

namespace Raid.Nereid
{
    internal sealed partial class GoshaView
    {
        Transform bag, net;
        Mesh bagMesh, netMesh;
        float travelled, nextBedSample;
        uint lastLungeSequence;
        byte lastLoad;
        Vector3 lastTrailPosition;
        bool observedWork;

        void PresentWork(GoshaSnapshot s,bool swimming,float dt)
        {
            var world=RaidWorld.Instance;
            var team=world?world.View:null;
            PresentGear(team?.TeamRank(SkillLine.GoshaClaws)??0,s);
            var at=creature.position;
            if (observedWork && s.Load > lastLoad)
                world?.Sounds?.Shot(WorldSound.GoshaHarvest, at);
            var step=at-lastTrailPosition;
            if(observedWork && swimming && creature.gameObject.activeSelf && step.sqrMagnitude<4 && dt>.0001f)
            {
                var velocity=step/dt;
                var stern=body.TransformPoint(new Vector3(0,-.18f,-.82f));
                travelled+=step.magnitude;
                if(s.Lunge!=lastLungeSequence)
                    WaterFx.Emit(WaterFxKind.Jet,stern,-creature.forward,.85f,velocity*.30f);
                if(travelled>.86f && velocity.sqrMagnitude>2)
                {
                    travelled%=.86f;
                    WaterFx.Emit(WaterFxKind.TailWash,stern,-creature.forward,
                        Mathf.Lerp(.25f,.57f,Mathf.Abs(bank)/30f),velocity*.25f);
                }
                if(s.Load>lastLoad)
                    WaterFx.Emit(WaterFxKind.Impact,body.TransformPoint(JawSocket),body.forward,.65f);
                if(Time.time>=nextBedSample && velocity.sqrMagnitude>2)
                {
                    nextBedSample=Time.time+.58f;
                    WaterFx.Ground(at,-velocity,.45f,.8f);
                }
            }
            else travelled=0;
            lastLungeSequence=s.Lunge;
            lastLoad=s.Load;
            lastTrailPosition=at;
            observedWork=true;
        }

        void PresentGear(int claws, GoshaSnapshot s)
        {
            bool showBag = claws >= 3 && s.Mode != GoshaMode.Cradled && s.Mode != GoshaMode.Riding;
            if (showBag && bag == null)
            {
                bag = Node(body, "Catch bag", new Vector3(0, .34f, -.35f));
                var g = new ReefGeometry();
                g.Tube(new[] { new Vector3(0, 0, -.42f), new Vector3(0, .07f, -.2f), new Vector3(0, .09f, .14f), new Vector3(0, .03f, .36f) },
                    new[] { .14f, .3f, .3f, .12f }, new Color(.21f, .19f, .14f), 10, .72f);
                g.Tube(new[] { new Vector3(-.26f, -.02f, .1f), new Vector3(.26f, -.02f, .1f) }, new[] { .04f, .04f }, new Color(.62f, .48f, .2f), 6);
                bagMesh = g.Mesh("Catch bag");
                bag.gameObject.AddComponent<MeshFilter>().sharedMesh = bagMesh;
                bag.gameObject.AddComponent<MeshRenderer>().sharedMaterial = shell;
            }
            if (bag != null) bag.gameObject.SetActive(showBag);
            // The bag swells with its load.
            if (bag != null && showBag) bag.localScale = Vector3.one * (1f + .18f * Mathf.Clamp(s.Load - 1, 0, 3));

            bool showNet = claws >= 5 && s.Mode == GoshaMode.Fishing && s.Load > 0 && s.Load < 3;
            if (showNet && net == null)
            {
                net = Node(body, "Crab trawl", new Vector3(0, -.12f, -1.1f));
                var g = new ReefGeometry();
                const int rows = 5, cols = 9;
                for (int j = 0; j <= rows; j++)
                    for (int i = 0; i < cols; i++)
                    {
                        float u = i / (float)(cols - 1), v = j / (float)rows;
                        var p = new Vector3((u - .5f) * 1.6f, -.25f * Mathf.Sin(v * Mathf.PI) * Mathf.Sin(u * Mathf.PI), -v * 1.4f);
                        g.Add(p, new Color(.78f, .74f, .55f, .55f));
                        if (j > 0 && i > 0) { int a = (j - 1) * cols + i - 1, b = (j - 1) * cols + i; g.Quad(a, b, b + cols, a + cols); }
                    }
                netMesh = g.Mesh("Crab trawl");
                net.gameObject.AddComponent<MeshFilter>().sharedMesh = netMesh;
                net.gameObject.AddComponent<MeshRenderer>().sharedMaterial = shell;
            }
            if (net != null) net.gameObject.SetActive(showNet);
        }

        void DisposeWork()
        {
            if (bagMesh != null) Destroy(bagMesh);
            if (netMesh != null) Destroy(netMesh);
        }
    }
}
