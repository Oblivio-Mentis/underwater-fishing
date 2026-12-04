using System.Collections.Generic;
using Raid.World;
using UnityEngine;

namespace Raid.Nereid
{
    public sealed partial class ProceduralReef
    {
        static readonly Color[] Paint =
        {
            new(.21f, .25f, .26f), new(.10f, .20f, .22f), new(.14f, .16f, .18f), new(.32f, .35f, .34f), new(.16f, .19f, .21f)
        };
        static readonly Color Enamel = new(.39f, .52f, .49f), BrushedSteel = new(.44f, .49f, .51f);
        static readonly Color Rust = new(.23f, .107f, .059f), Concrete = new(.20f, .225f, .205f), Algae = new(.085f, .135f, .085f);
        const float ContainerWidth = 2.44f, ContainerHeight = 2.59f;

        IEnumerable<object> BuildDungeons()
        {
            var siltShader = Resources.Load<Shader>("StationSuspension");
            Material suspension = null;
            if (siltShader)
            {
                suspension = new Material(siltShader) { name = "Flooded station suspension" };
                owned.Add(suspension);
            }
            bool firstLab = true;
            for (int d = 0; d < Layout.Dungeons.Count; d++)
            {
                yield return null;
                var plan = Layout.Dungeons[d];
                var random = new ReefRandom(BuiltSeed, ReefRandom.Combine(9701, d));
                if (plan.kind == DungeonKind.ContainerYard) BuildYard(plan, ref random);
                else
                {
                    bool specimen = firstLab || plan.stationType == StationType.Observatory;
                    BuildStation(plan, ref random, suspension, specimen);
                    firstLab = false;
                }
                BuoyLine(plan, ref random);
            }
        }

        // ---- Containers ---------------------------------------------------------------------

        void BuildYard(DungeonPlan plan, ref ReefRandom random)
        {
            foreach (var box in plan.containers) Container(box, ref random);
            if (plan.lostFreight!=null)
            {
                var end=new Vector2(plan.lostFreight.centre.x,plan.lostFreight.centre.z);
                var axis=(end-plan.slideHead).normalized;
                var side=new Vector2(-axis.y,axis.x);
                var turn=Quaternion.LookRotation(new Vector3(axis.x,0,axis.y));
                for (int j=0;j<2;j++)
                {
                    var rail=new Vector3[12];
                    float[] widths=new float[rail.Length];
                    for (int i=0;i<rail.Length;i++)
                    {
                        float t=i/(rail.Length-1f);
                        var p=Vector2.Lerp(plan.slideHead,end-axis*3.4f,t)+side*((j-.5f)*1.8f+.48f*Mathf.Sin(4*t));
                        rail[i]=OnMeshBed(p,.04f);
                        widths[i]=.05f+.095f*Mathf.Sin(t*Mathf.PI);
                    }
                    var g=Into(Batch.Growth,rail[0]);
                    g.Tube(rail,widths,Chalk*.88f,5);
                    var sling=rail[0];
                    g.Tube(new[]{sling+Vector3.up*1.28f,sling+Vector3.up*.64f,rail[1]+Vector3.up*.15f},
                        new[]{.08f,.062f,.025f},BrushedSteel,6);
                }
                var cover=OnMeshBed(Vector2.Lerp(plan.slideHead,end,.59f)+side*1.7f,.24f);
                Box(Into(Batch.Wreck,cover),cover,new Vector3(1.08f,.16f,1.76f),turn*Quaternion.Euler(9,24,7),Enamel);
            }
            // Snapped lashing bars and a spilled pallet or two.
            for (int i = 0; i < 6; i++)
            {
                var p = new Vector2(plan.origin.x, plan.origin.z) + random.InCircle(plan.radius - 2);
                var at = OnMeshBed(p, .08f);
                Box(Into(Batch.Wreck, at), at, new Vector3(random.Range(.6f, 1.2f), .16f, random.Range(.8f, 1.3f)),
                    Quaternion.Euler(random.Range(-6, 6), random.Range(0, 360), random.Range(-6, 6)), Rust * random.Range(.7f, 1.1f));
            }
        }

        void Container(ContainerPlan box, ref ReefRandom random)
        {
            var g = Into(Batch.Wreck, box.centre);
            var rotation = Quaternion.Euler(0, box.yaw, 0) * Quaternion.Euler(0, 0, box.roll);
            // Paint fades and fouls under the sea; the boxes still read from a distance.
            var paint = Color.Lerp(Paint[random.Next(Paint.Length)], Algae, random.Range(.25f, .45f)) * random.Range(.7f, .9f);
            var fittings = Color.Lerp(paint, Enamel, .54f);
            float half = box.length * .5f, w = ContainerWidth * .5f, h = ContainerHeight * .5f;
            Vector3 At(float x, float y, float z) => box.centre + rotation * new Vector3(x, y, z);
            // Sealed pressure cassettes: one octagonal skin, external load collars and two pressure leaves.
            Vector2[] profile = { new(-w * .68f, -h), new(w * .68f, -h), new(w, -h * .64f), new(w, h * .58f),
                                  new(w * .60f, h),   new(-w * .60f, h), new(-w, h * .58f), new(-w, -h * .64f) };
            int bands = box.length > 8 ? 5 : 3;
            for (int j = 0; j < profile.Length; j++)
            {
                var a = profile[j];
                var b = profile[(j + 1) % profile.Length];
                var tone = paint * (j == 0 ? .50f : (j == 3 || j == 5) ? 1.18f : .91f);
                Flat(g, At(a.x, a.y, -half), At(b.x, b.y, -half), At(b.x, b.y, half), At(a.x, a.y, half), tone);
                // Open cassettes have an inner pressure liner and a deck one can stand on.
                if (box.open)
                    Flat(g, At(a.x * .95f, a.y * .94f, half), At(b.x * .95f, b.y * .94f, half), At(b.x * .95f, b.y * .94f, -half),
                         At(a.x * .95f, a.y * .94f, -half), tone * .65f);
                for (int ring = 0; ring < bands; ring++)
                {
                    float z = Mathf.Lerp(.15f - half, half - .15f, ring / (bands - 1f));
                    var colour = ring == 0 || ring == bands - 1 ? fittings : paint * .56f;
                    var ap = At(a.x * 1.055f, a.y * 1.045f, z);
                    var bp = At(b.x * 1.055f, b.y * 1.045f, z);
                    var dz = rotation * Vector3.forward * .105f;
                    Flat(g, ap - dz, bp - dz, bp + dz, ap + dz, colour);
                    Flat(g, At(a.x, a.y, z - .14f), At(b.x, b.y, z - .14f), bp - dz, ap - dz, colour * .73f);
                    Flat(g, ap + dz, bp + dz, At(b.x, b.y, z + .14f), At(a.x, a.y, z + .14f), colour);
                }
                int tri = g.Add(At(0, 0, -half), paint * .63f);
                g.Add(At(b.x, b.y, -half), paint * .73f);
                g.Add(At(a.x, a.y, -half), paint * .8f);
                g.Face(tri, tri + 1, tri + 2);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                float swing = box.open ? side * random.Range(100, 127) : 0;
                var doorTurn = rotation * Quaternion.Euler(0, swing, 0);
                var hinge = At(side * w, 0, half);
                Vector3 Door(float x, float y, float z) => hinge + doorTurn * new Vector3(side * (x - w), y, z);
                Vector2[] outline = { new(.014f, -h * .96f),   new(w * .67f, -h * .96f), new(w * .97f, -h * .62f),
                                      new(w * .97f, h * .56f), new(w * .58f, h * .96f),  new(.014f, h * .96f) };
                for (int j = 0; j < outline.Length; j++)
                {
                    var a = outline[j];
                    var b = outline[(j + 1) % outline.Length];
                    var A = Door(a.x, a.y, .07f);
                    var B = Door(b.x, b.y, .07f);
                    int tri = g.Add(Door(w * .45f, 0, .07f), paint);
                    g.Add(A, paint);
                    g.Add(B, paint * .92f);
                    if (side > 0)
                        g.Face(tri, tri + 1, tri + 2);
                    else
                        g.Face(tri, tri + 2, tri + 1);
                    var back = doorTurn * Vector3.back * .12f;
                    Flat(g, A, B, B + back, A + back, fittings);
                    int inner = g.Add(Door(w * .45f, 0, -.05f), paint * .64f);
                    g.Add(A + back, paint * .64f);
                    g.Add(B + back, paint * .64f);
                    if (side > 0)
                        g.Face(inner, inner + 2, inner + 1);
                    else
                        g.Face(inner, inner + 1, inner + 2);
                }
                Box(g, Door(w * .38f, 0, .14f), new Vector3(.10f, 1.64f, .10f), doorTurn, fittings);
                Box(g, Door(w * .33f, -.2f, .21f), new Vector3(.34f, .09f, .12f), doorTurn, BrushedSteel);
                Box(g, At(side * w, .08f, -half + .95f), new Vector3(.09f, .46f, .84f), rotation, Enamel);
                for (int stripe = 0; stripe < 3; stripe++)
                    Box(g, At(side * (w + .025f), .25f, half - 1.10f - stripe * .21f), new Vector3(.065f, .52f, .095f),
                        rotation * Quaternion.Euler(16, 0, 0), BrushedSteel);
                Box(g, At(side * w * .58f, -h - .05f, 0), new Vector3(.23f, .23f, box.length + .18f), rotation, Rust * .68f);
            }
            // Fouling: weed and barnacle crusts on top.
            int tufts = random.Between(4, 9);
            for (int i = 0; i < tufts; i++)
            {
                var top = At(random.Range(-w + .3f, w - .3f), h, random.Range(-half + .4f, half - .4f));
                Into(Batch.Growth, top)
                    .Kelp(top, random.Range(.35f, .7f), random.Range(0, 6.283f), AlgaeLow[0], AlgaeHigh[random.Next(2)]);
            }
        }

        // ---- Flooded station ----------------------------------------------------------------

        void BuildStation(DungeonPlan plan, ref ReefRandom random, Material suspension, bool specimen)
        {
            var rotation = Quaternion.Euler(0, plan.yaw, 0);
            CoverStation(plan, ref random);
            var shell = Into(Batch.Cabin, plan.origin);
            var metal = shell;
            Vector3 At(Vector2 local, float y) => plan.World(local.x, y, local.y);
            const float thick = .3f;
            for (int index = 0; index < plan.rooms.Count; index++)
            {
                var room = plan.rooms[index];
                if (suspension)
                {
                    var motes = new ReefRandom(BuiltSeed, ReefRandom.Combine(177193, index, Mathf.RoundToInt(plan.origin.x)));
                    SuspendStationSediment(plan, room, suspension, ref motes);
                }
                int firstVertex = shell.VertexCount;
                var stain = Color.Lerp(Concrete, Algae, random.Range(.3f, .6f)) * .85f;
                Box(shell, At(room.centre, -.05f), new Vector3(room.size.x + .2f, .3f, room.size.y + .2f), rotation, stain * .8f);
                // An authored room from Resources/StationRooms replaces the generated shell.
                var prefab = PrefabRoom(index);
                if (prefab)
                {
                    var placed = Object.Instantiate(prefab, plan.World(room.centre.x, 0, room.centre.y), rotation * Quaternion.Euler(0, 0, 0));
                    placed.name = prefab.name + " · station prefab";
                    placed.transform.SetParent(region.transform, true);
                    owned.Add(placed);
                    if (random.Chance(.5f))
                    {
                        var glow = Into(Batch.Glow, At(room.centre, 1));
                        for (int k = 0; k < 4; k++)
                        {
                            var wp = At(room.centre + new Vector2(random.Range(-.4f, .4f) * room.size.x, random.Range(-.4f, .4f) * room.size.y), random.Range(.4f, room.height - .5f));
                            glow.Tube(new[] { wp, wp + Vector3.up * .22f }, new[] { .05f, .015f }, new Color(.40f, .80f, .55f), 4);
                        }
                    }
                    shell.SetPractical(firstVertex, At(room.salvageTray, 2.85f), room.exhibit);
                    continue;
                }
                for (int side = 0; side < 4; side++)
                {
                    int axis = side < 2 ? 0 : 1;
                    float sign = side % 2 == 0 ? 1 : -1;
                    float along = axis == 0 ? room.size.y : room.size.x;
                    var wallLine = room.centre + (axis == 0 ? new Vector2(sign * (room.size.x * .5f - thick * .5f), 0) : new Vector2(0, sign * (room.size.y * .5f - thick * .5f)));
                    var gaps = new List<WallGap>();
                    foreach (var gap in plan.gaps)
                    {
                        if (gap.axis != axis) continue;
                        float plane = axis == 0 ? room.centre.x + sign * room.size.x * .5f : room.centre.y + sign * room.size.y * .5f;
                        float coordinate = axis == 0 ? gap.at.x : gap.at.y;
                        float span = axis == 0 ? gap.at.y - room.centre.y : gap.at.x - room.centre.x;
                        if (Mathf.Abs(coordinate - plane) < .06f && Mathf.Abs(span) < along * .5f) gaps.Add(gap);
                    }
                    WallWithGaps(shell, plan, rotation, room, wallLine, axis, along, gaps, stain);
                    // Recessed service panels follow the usable spans, including the inside of a double bulkhead.
                    var axisTurn = rotation * Quaternion.Euler(0, axis == 0 ? (sign > 0 ? -90 : 90) : (sign > 0 ? 180 : 0), 0);
                    var inward = axisTurn * Vector3.forward;
                    var tangent = axis == 0 ? Vector2.up : Vector2.right;
                    float baySpan = room.hasGallery ? 3.15f : 2.45f;
                    int bays = Mathf.Max(1, Mathf.FloorToInt((along - 1.5f) / baySpan));
                    float pitch = (along - 1.5f) / bays;
                    for (int bay = 0; bay < bays; bay++)
                    {
                        var p = wallLine + tangent * ((bay + .5f - bays * .5f) * pitch);
                        float width = Mathf.Min(baySpan, pitch - .15f);
                        if (gaps.Exists(gap => Mathf.Abs(Vector2.Dot(p - gap.at, tangent)) < (gap.width + width) * .5f + .12f))
                            continue;
                        FitStationWallBay(shell, At(p, 0) + inward * .20f, axisTurn, width, (bay + index + side) % 4);
                    }
                    if (room.hasGallery)
                        FitGalleryUpperWall(shell, At(wallLine, 0) + inward * .20f, axisTurn, along, room, gaps, wallLine,
                            tangent, rotation * new Vector3(tangent.x, 0, tangent.y));
                    // Blanked portholes look into rock, with a mineral seam behind the protective grille.
                    foreach(var window in gaps)
                    {
                        if(window.bottom<.2f || (room==plan.escapeRoom && window.at==plan.EscapeDoor))continue;
                        var plate=At(window.at,(window.top+window.bottom)*.5f)-inward*.12f;
                        Box(shell,plate,new Vector3(window.width+.10f,window.top-window.bottom+.10f,.12f),axisTurn,StoneLow);
                        for(int bar=-1;bar<=1;bar++)
                            Box(shell,plate+inward*.19f+(axisTurn*Vector3.right)*(bar*window.width*.285f),
                                new Vector3(.095f,window.top-window.bottom,.09f),axisTurn,Enamel*.68f);
                    }

                    if (SharedInteriorWall(plan, room, axis, sign)) continue;
                    // Recessed structural ribs sit on solid corners, away from the aperture.
                    for (int end = -1; end <= 1; end += 2)
                    {
                        var rib = wallLine + tangent * (end * (along * .5f - .46f));
                        Box(metal, At(rib, room.height * .5f), new Vector3(.44f, room.height, .44f), rotation, Rust * .84f);
                    }
                    var normal = axis == 0 ? Vector2.right * sign : Vector2.up * sign;
                    var tangentWall = axis == 0 ? Vector2.up : Vector2.right;
                    var faceCentre = wallLine + normal * .23f;
                    Vector3 Span(float length, float height, float depth) => axis == 0
                        ? new Vector3(depth, height, length) : new Vector3(length, height, depth);
                    // The enamel cornice breaks at a missing roof. A salt-dark seam sits under it.
                    float rail = room.collapsed ? along * .52f : along;
                    var cap = faceCentre + tangentWall * ((along - rail) * .5f);
                    Box(metal, At(cap, room.height - .32f), Span(rail, .21f, .29f), rotation, Enamel * .76f);
                    Box(metal, At(cap, room.height - .59f), Span(rail, .085f, .25f), rotation, Rust * .63f);
                    var service = faceCentre + tangentWall * (along * .30f);
                    // Keep the service grille on the solid shoulder beside the door/window.
                    bool covered = gaps.Exists(gap => Mathf.Abs(Vector2.Dot(service - gap.at, tangentWall)) < gap.width * .5f + .78f);
                    if (!covered)
                    {
                        Box(metal, At(service, 2.08f), Span(1.39f, .96f, .21f), rotation, Paint[1] * .7f);
                        for (int louvre = 0; louvre < 4; louvre++)
                            Box(metal, At(service + normal * .13f, 1.77f + louvre * .2f),
                                Span(1.15f, .085f, .10f), rotation, Enamel * .75f);
                    }
                    foreach (var gap in gaps)
                    {
                        float openingHeight = gap.top - gap.bottom;
                        foreach (int sideSign in new[] { -1, 1 })
                        {
                            var jamb = gap.at + tangent * (sideSign * (gap.width * .5f + .11f));
                            Box(metal, At(jamb, gap.bottom + openingHeight * .5f), new Vector3(.48f, openingHeight, .48f), rotation, Enamel * .7f);
                            Box(metal, At(jamb, gap.top - .36f), new Vector3(.49f, .22f, .49f), rotation, BrushedSteel);
                        }
                        var beam = axis == 0 ? new Vector3(.50f, .23f, gap.width + .67f) : new Vector3(gap.width + .67f, .23f, .50f);
                        Box(metal, At(gap.at, gap.top + .12f), beam, rotation, Rust);
                        if (gap.bottom > .1f) continue;
                        var hood = gap.at + normal * .46f;
                        Box(metal, At(hood, gap.top + .36f), Span(gap.width + .72f, .18f, 1.24f), rotation, Enamel * .77f);
                        var lamp = Into(Batch.Glow, At(hood, gap.top));
                        for (int lens = -1; lens <= 1; lens++)
                            Box(lamp, At(hood + normal * .51f + tangentWall * (lens * .37f), gap.top + .28f),
                                Span(.28f, .08f, .11f), rotation, new Color(.66f, .70f, .71f));
                        var threshold = gap.at + normal * .64f;
                        for (int slat = -2; slat <= 2; slat++)
                            Box(metal, At(threshold + tangentWall * (slat * .45f), .04f),
                                Span(.30f, .09f, 1.18f), rotation, Enamel * .62f);
                    }
                }
                if (!room.collapsed)
                    Box(shell, At(room.centre, room.height + .12f), new Vector3(room.size.x, .25f, room.size.y), rotation, stain * 1.05f);
                else
                {
                    // A broken ceiling hangs from the crown instead of obstructing the connecting doors.
                    Box(shell, At(room.centre, room.height+.13f), new Vector3(room.size.x,.24f,room.size.y),rotation,stain*.56f);
                    var fallen = room.centre + Vector2.right * room.size.x * .26f;
                    Box(shell,At(fallen,room.height-.42f),new Vector3(room.size.x*.34f,.16f,room.size.y*.61f),
                        rotation * Quaternion.Euler(2,-7,-13),Enamel*.61f);
                }
                FitPressureRoom(plan,room,metal,rotation);
                shell.SetPractical(firstVertex, At(room.salvageTray, 2.85f), room.exhibit);
                if (!room.hasGallery) FitStationWorkBay(plan, room, metal, rotation);
                if (room.hasGallery)
                {
                    FitLiftHall(plan, room, metal, rotation);
                    FitStationMachinery(plan,room,metal,rotation);
                    shell.SetPractical(firstVertex, At(room.upperLocker, room.galleryDeck + 1.6f), 0);
                    FitHallDeck(plan, room, metal, rotation);
                    FitHallCrossframes(plan, room, metal, rotation);
                    FitGalleryBalcony(plan, room, metal, rotation);
                    if (specimen)
                    {
                        shell.SetPractical(firstVertex, At(room.salvageTray, 2.85f), room.exhibit);
                        FitSpecimenGantry(plan, room, metal, rotation);
                    }
                }
                // Some cable trays have come loose. Keep the sag above head height, away from loot and doors.
                if (room.collapsed || room.exhibit == 2)
                {
                    for (int cable=0;cable<3;cable++)
                    {
                        float dz = room.size.y * .28f + cable * .067f;
                        Vector3 Point(float x,float y,float z) => plan.World(room.centre.x+x,y,room.centre.y+z);
                        var wire = new[]{Point(-room.size.x*.43f,room.height-.42f,dz),
                            Point(-room.size.x*.19f,room.height-.84f,dz-.11f),
                            Point(room.size.x*.07f,room.height-1.02f-cable*.05f,dz+.09f),
                            Point(room.size.x*.32f,room.height-.59f,dz+.31f)};
                        metal.Tube(wire,new[]{.034f,.034f,.034f,.028f},cable==1?Rust:Paint[4]*.58f,5);
                    }
                }
                var pipeA = At(room.centre + new Vector2(-room.size.x * .5f + .4f, -room.size.y * .5f + .4f), room.height - .35f);
                var pipeB = At(room.centre + new Vector2(room.size.x * .5f - .4f, -room.size.y * .5f + .4f), room.height - .35f);
                metal.Tube(new[] { pipeA, Vector3.Lerp(pipeA, pipeB, .5f) + Vector3.down * random.Range(0, .3f), pipeB }, new[] { .09f, .09f, .09f }, Rust * 1.1f, 6);
                // Cold fungus on the inside walls makes the rooms readable in the dark.
                if (random.Chance(.65f))
                {
                    var g = Into(Batch.Glow, At(room.centre, 1));
                    for (int k = 0; k < 6; k++)
                    {
                        var at = At(room.centre + new Vector2(random.Range(-.4f, .4f) * room.size.x, (random.Chance(.5f) ? 1 : -1) * (room.size.y * .5f - thick - .02f)), random.Range(.3f, room.height - .4f));
                        g.Tube(new[] { at, at + Vector3.up * random.Range(.12f, .3f) }, new[] { .06f, .02f }, new Color(.40f, .80f, .55f), 5);
                    }
                }
                shell.SetPractical(firstVertex, At(room.salvageTray, 2.85f), room.exhibit);
            }
            LightStationPassages(plan, rotation);
            // Marine growth follows the outer rock; avoid planting blades through the station floor.
            var first = plan.rooms[0];
            var ground = At(first.centre + new Vector2(0, first.size.y * .5f + .35f), first.height - .84f);
            Into(Batch.Wreck,ground).Tube(new[] { ground + rotation * Vector3.left * 6, ground, ground + rotation * Vector3.right * 4 + Vector3.up * .2f }, new[] { .22f, .22f, .22f }, Rust, 8);
            for (int k = 0; k < 10; k++)
            {
                var offset = random.InCircle(plan.radius);
                if (Mathf.Abs(offset.x) < plan.EntryHalfWidth+1.5f && offset.y > 0) continue;
                if (plan.rooms.Exists(room => Mathf.Abs(offset.x-room.centre.x) < room.size.x*.5f+2
                    && Mathf.Abs(offset.y-room.centre.y) < room.size.y*.5f+2)) continue;
                var world = plan.World(offset.x, 0, offset.y);
                if (plan.hasVault && (new Vector2(world.x-plan.vault.x,world.z-plan.vault.z)).sqrMagnitude < 29f) continue;
                var at = OnMeshBed(new Vector2(world.x,world.z), -.04f);
                Into(Batch.Growth, at).Kelp(at, random.Range(.4f, 1f), random.Range(0, 6.283f), AlgaeLow[0], AlgaeHigh[0]);
            }
            if (plan.hasVault) BuildVault(plan, ref random);
        }

        // Two portals pierce this cap. The rear culvert follows the deepest compartment.
        void CoverStation(DungeonPlan plan, ref ReefRandom random)
        {
            var rock = Into(Batch.Limestone, plan.origin);
            var steel = Into(Batch.Wreck, plan.origin);
            float left = 0, right = 0, back = 0, ceiling = 0;
            foreach (var room in plan.rooms)
            {
                left = Mathf.Min(left, room.centre.x - room.size.x * .5f);
                right = Mathf.Max(right, room.centre.x + room.size.x * .5f);
                back = Mathf.Min(back, room.centre.y - room.size.y * .5f);
                ceiling = Mathf.Max(ceiling, room.height);
            }
            float door = plan.rooms[0].size.y * .5f, nose = door + DungeonPlan.EntryVestibule;
            float mouth = plan.EntryHalfWidth, crownEdge = mouth * .65f;
            float[] across = { left - 7,    left - 3,  left - .7f, (left - mouth) * .5f, -mouth, -crownEdge, 0, crownEdge, mouth, (right + mouth) * .5f,
                               right + .7f, right + 3, right + 7 };
            float[] depth = { back - 8,    back - 4, back - .7f, Mathf.Lerp(back, door, .24f), Mathf.Lerp(back, door, .52f),
                              door - .45f, nose };
            float escapeX=plan.EscapeDoor.x;
            var columns=new SortedSet<float>(across);
            foreach (float dx in new[]{-3.5f,-DungeonPlan.EscapeHalfWidth,-1.45f,0f,1.45f,DungeonPlan.EscapeHalfWidth,3.5f})
            {
                float column=escapeX+dx;
                if (columns.GetViewBetween(column-.08f,column+.08f).Count==0) columns.Add(column);
            }
            across=new List<float>(columns).ToArray();
            var cap = new Vector3[depth.Length, across.Length];
            var contactVertices = new int[depth.Length, across.Length];
            Vector3 Foot(float x, float z)
            {
                var at = plan.World(x, 0, z);
                return OnMeshBed(new Vector2(at.x, at.z), -.7f);
            }
            for (int i = 0; i < depth.Length; i++)
                for (int j = 0; j < across.Length; j++)
                {
                    bool rim = j == 0 || j == across.Length - 1 || i == 0;
                    float z = depth[i] + (i==0 || i==depth.Length-1 ? 0 : random.Range(-.38f,.38f));
                    float x = across[j];
                    var bed = Foot(x, z);
                    float rise = ceiling + random.Range(1.05f, 2.85f) + 1.65f * Mathf.Sin(j * .67f + i * .55f);
                    float blend = rim ? 0 : Mathf.Min(1,(x-across[0])/5f,(across[across.Length-1]-x)/5f,(z-depth[0])/6f);
                    float envelope = 4.65f;
                    foreach (var room in plan.rooms)
                    {
                        float dx = Mathf.Max(0, Mathf.Abs(x - room.centre.x) - room.size.x * .5f);
                        float dz = Mathf.Max(0, Mathf.Abs(z - room.centre.y) - room.size.y * .5f);
                        envelope = Mathf.Max(envelope, room.height + 1.25f - .82f * Mathf.Sqrt(dx * dx + dz * dz));
                    }
                    var roof = plan.World(x, envelope + Mathf.Max(.35f, rise - ceiling - 1.1f), z);
                    roof.y = Mathf.Lerp(bed.y, Mathf.Max(bed.y + .6f, roof.y), blend);
                    if (z < plan.EscapeDoor.y+1.5f)
                    {
                        float opening=1-Mathf.SmoothStep(0,1,(Mathf.Abs(x-escapeX)-DungeonPlan.EscapeHalfWidth)/1.32f);
                        roof.y=Mathf.Max(roof.y,Mathf.Lerp(bed.y,plan.origin.y+plan.EscapeSill+DungeonPlan.EscapeHeight+.64f,opening));
                    }
                    cap[i, j] = roof;
                    // Keep the original per-point RNG draw for the exposed portal strata.
                    var tone = Color.Lerp(StoneLow, StoneHigh, random.Range(.48f, 1f));
                    contactVertices[i, j] = rock.Add(roof, tone);
                    if (i > 0 && j > 0)
                        rock.ContactQuad(contactVertices[i - 1, j - 1], contactVertices[i, j - 1],
                            contactVertices[i, j], contactVertices[i - 1, j]);
                    if (i != depth.Length - 1 || j == 0)
                        continue;
                    // The soffit meets the beveled liner; the flanks continue into the sediment.
                    Vector3 FaceFoot(int k)
                    {
                        if (Mathf.Abs(across[k]) <= mouth)
                            return plan.World(across[k], Mathf.Lerp(DungeonPlan.EntryCrown, DungeonPlan.EntrySpring, Mathf.InverseLerp(crownEdge, mouth, Mathf.Abs(across[k]))), nose);
                        var v = cap[i, k];
                        return OnMeshBed(new Vector2(v.x, v.z), -.85f);
                    }
                    var A = FaceFoot(j - 1);
                    var B = FaceFoot(j);
                    // Exposed strata step forward in the fault face, cross the portal and dip toward the scree.
                    var oldA = A;
                    var oldB = B;
                    for (int layer = 1; layer <= 4; layer++)
                    {
                        float v = layer * .25f;
                        Vector3 Stratum(Vector3 low, Vector3 high, int col)
                        {
                            float dip = v * (1 - v) * .23f * Mathf.Sin(col * .83f);
                            float shelf = layer == 4 ? 0 : (.74f + .22f * Mathf.Sin(col + layer)) * Mathf.Sin(v * Mathf.PI);
                            return Vector3.Lerp(low, high, v + dip) + (plan.World(0, 0, 1) - plan.origin) * shelf;
                        }
                        var shelfA = Stratum(A, cap[i, j - 1], j - 1);
                        var shelfB = Stratum(B, roof, j);
                        Flat(rock, oldA, oldB, shelfB, shelfA, tone * (layer % 2 == 0 ? .97f : .72f));
                        oldA = shelfA;
                        oldB = shelfB;
                    }
                    bool leftEdge=Mathf.Approximately(across[j],-mouth), rightEdge=Mathf.Approximately(across[j-1],mouth);
                    if (leftEdge || rightEdge)
                    {
                        int k = leftEdge ? j : j-1;
                        var upper = FaceFoot(k);
                        var lower = Foot(across[k], nose);
                        var tip = FaceFoot(leftEdge ? j-1 : j);
                        int n = rock.Add(upper, tone * .85f);
                        rock.Add(lower, tone * .7f);
                        rock.Add(tip, tone);
                        if (leftEdge)
                            rock.Face(n, n + 2, n + 1);
                        else
                            rock.Face(n, n + 1, n + 2);
                    }
                }
            DrawStationSand(plan, rock, cap, across, depth);
            // Open ring frames and a displaced grille lead to daylight, above the lock sill.
            float sill=plan.EscapeSill;
            Vector3 E(float x,float y,float z)=>plan.World(escapeX+x,sill+y,z);
            float inner=plan.EscapeDoor.y-.12f, outer=plan.EscapeOutlet-.08f;
            // Return the broken rock face to the metal collar, including above the lintel.
            Vector3 RearFace(int k)
            {
                float x=across[k]-escapeX;
                var ground=Foot(across[k],plan.EscapeOutlet);
                float y=Mathf.Lerp(DungeonPlan.EscapeHeight,2.80f,Mathf.InverseLerp(1.45f,DungeonPlan.EscapeHalfWidth,Mathf.Abs(x)));
                float rockShoulder=Mathf.SmoothStep(0,1,(Mathf.Abs(x)-DungeonPlan.EscapeHalfWidth)/1.38f);
                return Vector3.Lerp(E(x,y,outer),ground,rockShoulder);
            }
            for(int j=1;j<across.Length;j++)
            {
                var a=RearFace(j-1); var b=RearFace(j);
                Flat(rock,a,cap[0,j-1],cap[0,j],b,Color.Lerp(StoneLow,StoneHigh,.54f));
            }
            FitStationEscapeTrunk(plan, steel, inner, outer);
            FitStationDock(plan, steel, door, nose);
        }

        // A broad cap triangle can cut through a flat room lid between its sampled corners.
        // Drape the visible sediment over that existing solid surface. PhysX retains the
        // original cap triangles, ceiling slabs and both portal liners.
        void DrawStationSand(DungeonPlan plan, ReefGeometry rock, Vector3[,] cap, float[] across, float[] depth)
        {
            // Share rows and columns across cell boundaries so the shading normals also join.
            List<(int cell, float t)> Samples(float[] axis)
            {
                var samples = new List<(int, float)>();
                for (int i = 0; i < axis.Length - 1; i++)
                {
                    int divisions = Mathf.Max(1, Mathf.CeilToInt((axis[i + 1] - axis[i]) / 1.5f));
                    for (int j = 0; j < divisions; j++) samples.Add((i, (float)j / divisions));
                }
                samples.Add((axis.Length - 2, 1));
                return samples;
            }
            var xs = Samples(across);
            var zs = Samples(depth);
            var toLocal = Quaternion.Inverse(Quaternion.Euler(0, plan.yaw, 0));
            rock.BeginVisualSurface();
            for (int z = 0; z < zs.Count; z++)
            for (int x = 0; x < xs.Count; x++)
            {
                var (j, u) = xs[x];
                var (i, v) = zs[z];
                var a = cap[i, j];
                var diagonal = cap[i + 1, j + 1] - a;
                var point = a + diagonal * Mathf.Min(u, v)
                    + (cap[i, j + 1] - a) * Mathf.Max(0, u - v)
                    + (cap[i + 1, j] - a) * Mathf.Max(0, v - u);
                var local = toLocal * (point - plan.origin);
                float support = point.y;
                foreach (var room in plan.rooms)
                {
                    float dx = Mathf.Max(0, Mathf.Abs(local.x - room.centre.x) - room.size.x * .5f);
                    float dz = Mathf.Max(0, Mathf.Abs(local.z - room.centre.y) - room.size.y * .5f);
                    float outside = Mathf.Sqrt(dx * dx + dz * dz);
                    // A small shoulder beyond the lid catches its corners between samples.
                    float crown = plan.origin.y + room.height + .34f - Mathf.Max(0, outside - 1.2f) * .85f;
                    support = Mathf.Max(support, crown);
                }
                float rim = Mathf.Min(Mathf.Min(local.x - across[0], across[across.Length - 1] - local.x),
                    Mathf.Min(local.z - depth[0], depth[depth.Length - 1] - local.z));
                point.y = Mathf.Lerp(point.y, support, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(rim)));
                int k = rock.AddStationSand(point, SurfacePigment(point));
                if (x > 0 && z > 0) rock.Quad(k - xs.Count - 1, k - 1, k, k - xs.Count);
            }
            rock.EndVisualSurface();
        }

        void FitPressureRoom(DungeonPlan plan, RoomPlan room, ReefGeometry g, Quaternion turn)
        {
            var glow = Into(Batch.Glow, plan.origin);
            Vector3 Local(float x, float y, float z) => plan.World(room.centre.x + x, y, room.centre.y + z);
            float w = room.size.x * .5f - .20f, d = room.size.y * .5f - .20f, h = room.height;
            // Raised seam covers partition the deck into service bays. Recessed grate and keeper bolts remain below fin height.
            for (int j = -1; j <= 1; j++)
            {
                float z = j * d * .61f;
                Box(g, Local(0, .122f, z), new Vector3(w * 1.82f, .032f, .054f), turn, Enamel * .59f);
                for (int side = -1; side <= 1; side += 2)
                {
                    Box(g, Local(side * w * .69f, .123f, z + .31f), new Vector3(.68f, .036f, .43f), turn, Paint[4] * .42f);
                    for (int slat = 0; slat < 4; slat++)
                        Box(g, Local(side * w * .69f, .151f, z + .16f + slat * .095f), new Vector3(.61f, .031f, .037f), turn,
                            Enamel * .77f);
                }
            }
            // Continuous angled shoulders and overhead frames recall the vessel pressure hull.
            for (int side = -1; side <= 1; side += 2)
            {
                var a = Local(side * w, h - 1.10f, -d);
                var b = Local(side * (w - 1.12f), h - .05f, -d);
                var fore = turn * Vector3.forward * 2 * d;
                Flat(g, a, b, b + fore, a + fore, Enamel * .48f);
                for (int z = -1; z <= 1; z++)
                {
                    float frameZ = z * d * .81f;
                    var path = new[] { Local(side * (w - .12f), h - 1.15f, frameZ), Local(side * (w - .18f), h - .97f, frameZ),
                                       Local(side * (w - 1.22f), h - .19f, frameZ), Local(0, h - .19f, frameZ) };
                    g.Tube(path, new[] { .12f, .16f, .16f, .10f }, Enamel * .80f, 6);
                }
                for (int end = -1; end <= 1; end += 2)
                {
                    var A = Local(side * (w - 1.02f), .10f, end * d);
                    var B = Local(side * w, .10f, end * (d - 1.02f));
                    Flat(g, A, B, B + Vector3.up * (h - .52f), A + Vector3.up * (h - .52f), Enamel * .45f);
                }
            }
            var station = plan.World(room.salvageTray.x, 0, room.salvageTray.y);
            var toCentre = plan.World(room.centre.x, 0, room.centre.y) - station;
            var facing = Quaternion.LookRotation(toCentre.normalized);
            Vector3 Mount(float x, float y, float z) => station + facing * new Vector3(x, y, z);
            var trim = room.exhibit == 0 ? Enamel : room.exhibit == 1 ? BrushedSteel : new Color(.24f, .46f, .46f);
            var lens = room.exhibit == 1 ? new Color(.78f, .81f, .83f) : new Color(.63f, .67f, .70f);
            Box(g, Mount(0, .52f, -.12f), new Vector3(1.48f, 1f, .79f), facing, Paint[1]);
            Box(g, Mount(0, 1.04f, 0), new Vector3(1.7f, .13f, 1.06f), facing, trim);
            // The salvage actor is placed on the clear front tray. Equipment occupies the back wall.
            if (room.exhibit == 0) // Survey console and recessed telemetry display.
            {
                var slope = facing * Quaternion.Euler(-14, 0, 0);
                Box(g, Mount(0, 1.86f, -.64f), new Vector3(1.72f, 1.14f, .22f), slope, Enamel);
                Box(g, Mount(0, 1.87f, -.49f), new Vector3(1.48f, .90f, .07f), slope, Paint[1] * .45f);
                for (int row = 0; row < 5; row++)
                    Box(glow, Mount(-.24f, 1.59f + .11f * row, -.39f - .028f * row),
                        new Vector3(.35f + .33f * Mathf.Abs(Mathf.Sin(row)), .028f, .031f), slope, lens * .72f);
            }
            else if (room.exhibit == 1) // Paired pump heads and a shared return.
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    var pipe = new[] { Mount(side * .62f, .35f, -.75f), Mount(side * .62f, 1.83f, -.75f),
                                       Mount(side * .42f, 2.16f, -.75f), Mount(0, 2.16f, -.75f) };
                    g.Tube(pipe, new[] { .25f, .25f, .18f, .18f }, trim, 9);
                    g.Tube(new[] { Mount(side * .62f, 1.62f, -.47f), Mount(side * .62f, 1.62f, -.39f) }, new[] { .23f, .23f }, Enamel,
                           12);
                }
            }
            else // Slotted instrument archive, with occupied and empty cradles.
            {
                Box(g, Mount(0, 1.87f, -.73f), new Vector3(1.65f, 1.35f, .35f), facing, Paint[4]);
                for (int k = 0; k < 5; k++)
                {
                    float x = (k - 2) * .295f;
                    Box(g, Mount(x, 1.85f, -.50f), new Vector3(.21f, .95f, .16f), facing, k == 1 ? Paint[1] * .4f : Enamel);
                    if (k != 1)
                        Box(glow, Mount(x, 2.15f, -.40f), new Vector3(.12f, .05f, .04f), facing, lens);
                }
            }
            // Bundled conduits return to the adjacent bulkheads at skirting level.
            var trayOffset = room.salvageTray - room.centre;
            float hand = Mathf.Sign(trayOffset.x), endWall = Mathf.Sign(trayOffset.y);
            for (int k = 0; k < 2; k++)
            {
                float y = .43f + k * .25f;
                var run =
                    new[] { Local(hand * (w - .22f), y, -endWall * d * .37f), Local(hand * (w - .22f), y, endWall * (d - 1.16f)),
                            Local(hand * (w - 1.16f), y, endWall * (d - .22f)), Local(hand * w * .28f, y, endWall * (d - .22f)) };
                g.Tube(run, new[] { .09f, .09f, .09f, .09f }, k == 0 ? BrushedSteel * .82f : Enamel, 8);
            }
            var pipeUp =
                new[] { Mount(-.90f, .18f, -.72f), Mount(-.90f, 2.52f, -.72f), Mount(-.60f, 2.85f, -.55f), Mount(.62f, 2.85f, -.55f) };
            g.Tube(pipeUp, new[] { .08f, .08f, .10f, .12f }, trim, 6);
            Box(glow, Mount(0, 2.78f, -.51f), new Vector3(1.18f, .09f, .16f), facing, lens);
        }

        void FitStationMachinery(DungeonPlan plan, RoomPlan hall, ReefGeometry metal, Quaternion turn)
        {
            float w=hall.size.x*.5f, d=hall.size.y*.5f, deck=hall.galleryDeck;
            Vector3 At(float x,float y,float z)=>plan.World(hall.centre.x+x,y,hall.centre.y+z);
            if (plan.stationType==StationType.PumpWell)
            {
                for(int j=0;j<2;j++)
                {
                    float x=-w+.78f, z=d*(.26f+j*.29f);
                    var pipe=new[]{At(x,.1f,z),At(x,deck+.48f,z),At(x,deck+.95f,z-.48f),At(x,hall.height-.78f,z-.48f)};
                    metal.Tube(pipe,new[]{.31f,.31f,.24f,.24f},j==0 ? Rust : Enamel,10);
                    for(int k=0;k<4;k++)
                    {
                        var joint=At(x,.47f+k*(deck-.28f)/3,z);
                        metal.Tube(new[]{joint,joint+Vector3.up*.14f},new[]{.39f,.39f},BrushedSteel*.62f,10);
                    }
                }
            }
            else if(plan.stationType==StationType.Observatory)
            {
                // Two pressure instruments overlook the port and starboard wing doors from above.
                for(int sign=-1;sign<=1;sign+=2)
                {
                    var mount=At(sign*(w-1.6f),deck+1.62f,-d+1.08f);
                    var lensAxis=(turn*new Vector3(-sign*.76f,.34f,.78f)).normalized;
                    metal.Tube(new[]{mount-Vector3.up*.8f,mount},new[]{.22f,.13f},Enamel,8);
                    metal.Tube(new[]{mount-lensAxis*.38f,mount+lensAxis*.45f,mount+lensAxis*.93f},
                        new[]{.25f,.31f,.39f},Paint[1],10);
                    var lens=mount+lensAxis*.95f;
                    Into(Batch.Glow,lens).Tube(new[]{lens,lens+lensAxis*.035f},new[]{.30f,.29f},new Color(.14f,.38f,.37f),10);
                }
            }
            else
            {
                var overhead=At(-w+.98f,hall.height-.88f,d*.02f);
                Box(metal,overhead,new Vector3(.37f,.32f,hall.size.y*.60f),turn,BrushedSteel*.78f);
                var load=overhead-Vector3.up*2.15f;
                Box(metal,load,new Vector3(1.25f,.91f,1.34f),turn*Quaternion.Euler(4,-8,6),Paint[0]);
                for(int sign=-1;sign<=1;sign+=2)
                {
                    var corner=load+turn*new Vector3(sign*.50f,.47f,sign*.55f);
                    metal.Tube(new[]{corner,overhead+turn*Vector3.forward*(sign*.18f)},
                        new[]{.042f,.052f},Enamel,6);
                }
            }
        }

        void FitLiftHall(DungeonPlan plan, RoomPlan room, ReefGeometry steel, Quaternion turn)
        {
            float w = room.size.x * .5f, d = room.size.y * .5f, deck = room.galleryDeck;
            Vector3 At(float x, float y, float z) => plan.World(room.centre.x + x, y, room.centre.y + z);
            void Plate(float x, float y, float z, Vector3 size, Color tone) => Box(steel, At(x, y, z), size, turn, tone);
            var markers = Into(Batch.Glow, plan.origin);
            void Lens(float x, float y, float z, Vector3 size) =>
                Box(markers, At(x, y, z), size, turn, new Color(.43f, .68f, .65f) * .63f);
            var gunmetal = Paint[4] * .72f;
            // L-shaped upper landing with an open centre. The diver can ascend through the hoist or beside the broken railing.
            const float galleryWidth = 2.12f;
            float edge = w - galleryWidth, rear = -d + galleryWidth;
            Plate(w - galleryWidth * .5f, deck - .12f, 0, new Vector3(galleryWidth, .24f, room.size.y - .52f), gunmetal);
            float shaftEdge = -w + 2.55f;
            Plate((shaftEdge + edge) * .5f, deck - .12f, rear - galleryWidth * .5f, new Vector3(edge - shaftEdge, .24f, galleryWidth),
                  gunmetal);
            for (float z = -d + .55f; z < d - .45f; z += 1.36f)
            {
                Plate(edge + .94f, deck - .39f, z, new Vector3(1.86f, .23f, .16f), Enamel * .68f);
                if (z < rear + .3f || Mathf.Abs(z - d * .55f) < 1.65f || Mathf.Abs(z + d * .14f) < 1.88f)
                    continue;
                Plate(edge + .08f, deck + .48f, z, new Vector3(.085f, .96f, .085f), Enamel);
                Plate(edge + .08f, deck + .94f, z, new Vector3(.095f, .095f, 1.39f), BrushedSteel * .78f);
            }
            for (float x = shaftEdge + .38f; x < edge - .1f; x += 1.4f)
            {
                Plate(x, deck + .44f, rear, new Vector3(.095f, .88f, .09f), Enamel * .82f);
                Plate(x, deck + .88f, rear, new Vector3(1.42f, .085f, .10f), BrushedSteel * .74f);
            }
            // Decommissioned cage lift. Only the guide rails and rear cage are continuous; the shaft stays swimmable.
            float hx = -w + 1.54f, hz = -d + 1.65f;
            for (int side = -1; side <= 1; side += 2)
            {
                Plate(hx + side * .86f, room.height * .48f, hz, new Vector3(.13f, room.height * .93f, .15f), Enamel * .78f);
                var rope =
                    new[] { At(hx + side * .56f, deck + 1.86f, hz + .15f), At(hx + side * .52f, room.height - .37f, hz + .12f) };
                steel.Tube(rope, new[] { .045f, .045f }, Rust * .63f, 6);
            }
            Plate(hx, deck + 1.82f, hz, new Vector3(1.75f, .15f, 1.45f), BrushedSteel * .71f);
            for (int k = -2; k <= 2; k++)
                Plate(hx + k * .36f, deck + 2.42f, hz - .65f, new Vector3(.05f, 1.22f, .06f), Enamel);
            for (int k = 0; k < Mathf.CeilToInt(deck / .43f); k++)
                Plate(w - .45f, .40f + .43f * k, d * .48f, new Vector3(.17f, .066f, .75f), BrushedSteel);
            Lens(w - .45f, deck + .20f, d * .48f, new Vector3(.15f, .12f, .65f));
            // An upper electrical cabinet doubles as a distinct loot berth on the upper route.
            float cx = room.upperLocker.x - room.centre.x, cz = room.upperLocker.y - room.centre.y;
            Plate(cx, deck + .45f, cz, new Vector3(1.36f, .88f, .91f), Paint[1]);
            Plate(cx, deck + .93f, cz, new Vector3(1.52f, .10f, 1.04f), Enamel);
            Lens(cx - .73f, deck + .65f, cz, new Vector3(.035f, .055f, .44f));
            // A maintenance diver can enter the return-air trunk at deck level and emerge on the gallery.
            // Frames are rings, not capped tubes. The open service side faces the central well.
            float ductX = edge - 1.18f, ductZ = d * .55f;
            Vector3 Duct(float x, float y, float z) => At(ductX + x, y, ductZ + z);
            Vector2[] duct = { new(-.91f, -.58f), new(-.58f, -.91f), new(.58f, -.91f), new(.91f, -.58f),
                               new(.91f, .58f),   new(.58f, .91f),   new(-.58f, .91f), new(-.91f, .58f) };
            for (int j = 0; j < duct.Length; j++)
            {
                var a = duct[j];
                var b = duct[(j + 1) % duct.Length];
                // Remove the entire lower inspection door; the upper access faces the walkway.
                float bottom = j == 7 ? .08f + 1.93f : .16f;
                float top = j == 3 ? deck + .15f : deck + 1.65f;
                var A = Duct(a.x, bottom, a.y);
                var B = Duct(b.x, bottom, b.y);
                var C = Duct(b.x, top, b.y);
                var D = Duct(a.x, top, a.y);
                Flat(steel, A, B, C, D, Enamel * .47f);
                var inwardOffset = (A + B) * .5f - Duct(0, bottom, 0);
                inwardOffset.y = 0;
                inwardOffset = -inwardOffset.normalized * .04f;
                Flat(steel, D + inwardOffset, C + inwardOffset, B + inwardOffset, A + inwardOffset, gunmetal);
                for (int k = 0; k < 3; k++)
                {
                    float y = 2.2f + k * (deck - 2.1f) * .5f;
                    steel.Tube(new[] { Duct(a.x, y, a.y), Duct(b.x, y, b.y) }, new[] { .058f, .058f }, Rust, 5);
                }
            }
            Plate(ductX + .99f, deck - .10f, ductZ, new Vector3(.65f, .14f, 1.30f), gunmetal);
            Lens(ductX - .95f, 1.92f, ductZ, new Vector3(.09f, .055f, .71f));
            Lens(ductX + .91f, deck + 1.57f, ductZ, new Vector3(.09f, .055f, .71f));
            // Twin insulated mains rise from the upper deck and turn through a recessed ventilation header.
            for (int k = 0; k < 2; k++)
            {
                float x = -w + .57f + k * .45f;
                var run = new[] { At(x, deck + .25f, d * .48f), At(x, room.height - 1.10f, d * .48f),
                                  At(x + .46f, room.height - .64f, d * .48f), At(w - 1.65f, room.height - .64f, d * .48f) };
                steel.Tube(run, new[] { .17f, .17f, .17f, .17f }, k == 0 ? BrushedSteel * .73f : Enamel, 8);
            }
            Plate(-w + .31f, deck + 1.85f, 0, new Vector3(.32f, 1.40f, 2.52f), Paint[4]);
            for (int vane = 0; vane < 7; vane++)
                Box(steel, At(-w + .51f, deck + 1.31f + vane * .17f, 0), new Vector3(.21f, .09f, 2.22f),
                    turn * Quaternion.Euler(0, 0, -18), Enamel * .70f);
        }

        // A buried service room under the station pit, reached through a hatch in its roof.
        void BuildVault(DungeonPlan plan, ref ReefRandom random)
        {
            var at = plan.vault;
            var shell = Into(Batch.Arch, at);
            var metal = Into(Batch.Wreck, at);
            var glow = Into(Batch.Glow, at);
            float r = plan.vaultRadius, height = 4.4f;
            var stain = Color.Lerp(Concrete, Algae, random.Range(.35f, .6f)) * .8f;
            // Floor, four walls and a roof, all set below the pit floor.
            Box(shell, at + Vector3.up * .08f, new Vector3(r * 2, .3f, r * 2), Quaternion.identity, stain);
            for (int side = 0; side < 4; side++)
            {
                bool alongX = side < 2;
                float sign = side % 2 == 0 ? 1 : -1;
                var n = alongX ? new Vector3(sign * (r - .2f), 0, 0) : new Vector3(0, 0, sign * (r - .2f));
                var size = alongX ? new Vector3(.4f, height + .4f, r * 2) : new Vector3(r * 2, height + .4f, .4f);
                Box(shell, at + Vector3.up * (height * .5f) + n, size, Quaternion.identity, stain * random.Range(.9f, 1.05f));
            }
            // Roof slabs leave a hatch-sized hole over the well.
            const float hole = 2.2f;
            float band = (r - hole) * .5f;
            Box(shell, at + new Vector3(0, height, (hole + r) * .5f), new Vector3(r * 2, .3f, band * 2), Quaternion.identity, stain * 1.05f);
            Box(shell, at + new Vector3(0, height, -(hole + r) * .5f), new Vector3(r * 2, .3f, band * 2), Quaternion.identity, stain * 1.05f);
            Box(shell, at + new Vector3((hole + r) * .5f, height, 0), new Vector3(band * 2, .3f, hole * 2), Quaternion.identity, stain);
            Box(shell, at + new Vector3(-(hole + r) * .5f, height, 0), new Vector3(band * 2, .3f, hole * 2), Quaternion.identity, stain);
            // A riveted hatch rim and a cable hanging into the dark.
            var rim = new Vector3[13];
            var radii = new float[13];
            for (int i = 0; i < rim.Length; i++)
            {
                float a = Mathf.PI * 2 * i / (rim.Length - 1);
                rim[i] = at + new Vector3(Mathf.Cos(a) * (hole + .4f), height + .18f, Mathf.Sin(a) * (hole + .4f));
                radii[i] = .14f;
            }
            metal.Tube(rim, radii, Rust * 1.15f, 6);
            metal.Tube(new[] { at + new Vector3(hole * .5f, height + .2f, -hole * .9f), at + Vector3.up * .45f },
                new[] { .07f, .07f }, Rust, 5);
            // Ladder rungs down one wall, crates left behind, cold fungus for light.
            for (int k = 0; k < 8; k++)
                Box(metal, at + new Vector3(-r + .35f, .35f + k * .52f, 0), new Vector3(.07f, .07f, 1.2f), Quaternion.identity, Rust);
            Box(metal, at + new Vector3(-r * .45f, .55f, r * .45f), new Vector3(1.3f, 1f, .9f),
                Quaternion.Euler(0, random.Range(0, 40), 0), Paint[random.Next(Paint.Length)] * .8f);
            Box(metal, at + new Vector3(r * .5f, .45f, -r * .3f), new Vector3(.9f, .8f, 1.1f),
                Quaternion.Euler(0, random.Range(0, 90), 0), Rust * .9f);
            for (int k = 0; k < 8; k++)
            {
                var p = at + new Vector3(random.Range(-r + .5f, r - .5f), random.Range(.3f, height - .4f), random.Range(-r + .5f, r - .5f));
                glow.Tube(new[] { p, p + Vector3.up * random.Range(.1f, .28f) }, new[] { .055f, .018f }, new Color(.42f, .82f, .58f), 5);
            }
            for (int k = 0; k < 6; k++)
            {
                var p = at + new Vector3(random.Range(-r, r), height + .35f, random.Range(-r, r));
                Into(Batch.Growth, p).Kelp(p, random.Range(.4f, .9f), random.Range(0, 6.283f), AlgaeLow[0], AlgaeHigh[0]);
            }
        }

        static bool SharedInteriorWall(DungeonPlan plan, RoomPlan room, int axis, float sign)
        {
            // Decorate each shared opening once, on its positive face.
            if (sign > 0) return false;
            float face = room.centre[axis] - room.size[axis] * .5f;
            foreach (var other in plan.rooms)
                if (other != room && Mathf.Abs(other.centre[axis] + other.size[axis] * .5f - face) < .06f &&
                    Mathf.Abs(other.centre[1-axis] - room.centre[1-axis]) < (other.size[1-axis] + room.size[1-axis]) * .5f - .1f) return true;
            return false;
        }

        void WallWithGaps(ReefGeometry g, DungeonPlan plan, Quaternion rotation, RoomPlan room, Vector2 line, int axis, float length, List<WallGap> gaps, Color tone)
        {
            const float thick = .3f;
            float h = room.height;
            // Wall-local coordinate u runs along the wall from -length/2 to +length/2.
            var spans = new List<(float from, float to, float bottom, float top)>();
            gaps.Sort((a, b) => (axis == 0 ? a.at.y : a.at.x).CompareTo(axis == 0 ? b.at.y : b.at.x));
            float cursor = -length * .5f;
            foreach (var gap in gaps)
            {
                float centre = (axis == 0 ? gap.at.y - room.centre.y : gap.at.x - room.centre.x);
                float from = Mathf.Max(cursor, centre - gap.width * .5f), to = Mathf.Min(length * .5f, centre + gap.width * .5f);
                if (to <= from) continue;
                if (from > cursor) spans.Add((cursor, from, 0, h));
                if (gap.bottom > 0) spans.Add((from, to, 0, gap.bottom));
                if (gap.top < h) spans.Add((from, to, Mathf.Min(gap.top, h), h));
                cursor = to;
            }
            if (cursor < length * .5f) spans.Add((cursor, length * .5f, 0, h));
            foreach (var s in spans)
            {
                float mid = (s.from + s.to) * .5f, width = s.to - s.from, height = s.top - s.bottom;
                if (width < .02f || height < .02f) continue;
                var local = axis == 0 ? new Vector2(line.x, room.centre.y + mid) : new Vector2(room.centre.x + mid, line.y);
                var size = axis == 0 ? new Vector3(thick, height, width) : new Vector3(width, height, thick);
                Box(g, plan.World(local.x, s.bottom + height * .5f, local.y), size, rotation, tone * (s.bottom > 0 ? .95f : 1));
            }
        }

        // A mooring line runs from each wreck site up into the dark: it can be seen from far away.
        void BuoyLine(DungeonPlan plan, ref ReefRandom random)
        {
            var g = Into(Batch.Wreck, plan.origin);
            var anchor = plan.World(random.Range(-3, 3), .2f, random.Range(-3, 3)) + Vector3.up * (plan.kind == DungeonKind.FloodedStation ? 3.8f : 2.8f);
            float rise = random.Range(16, 26);
            var drift = new Vector3(random.Range(-2.5f, 2.5f), 0, random.Range(-2.5f, 2.5f));
            var path = new Vector3[6];
            var radii = new float[6];
            for (int i = 0; i < path.Length; i++)
            {
                float t = i / (path.Length - 1f);
                path[i] = anchor + Vector3.up * rise * t + drift * t * t;
                radii[i] = .045f;
            }
            g.Tube(path, radii, Rust * .8f, 5);
            var buoy = path[path.Length - 1];
            g.Tube(new[] { buoy + Vector3.down * .55f, buoy, buoy + Vector3.up * .55f }, new[] { .25f, .62f, .25f }, new Color(.35f, .40f, .42f), 9);
        }
    }
}
