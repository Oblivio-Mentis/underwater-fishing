using System;
using System.Collections.Generic;
using Raid.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace Raid.Nereid
{
    public sealed partial class ProceduralReef
    {
        [Serializable]
        sealed class RockForm
        {
            public Vector3[] vertices;
            public int[] triangles;
            [NonSerialized] public Vector3[] placed;
            [NonSerialized] public float height;
        }

        static RockForm[] rockForms;
        static readonly string[] RockNames = { "rock_largeC", "rock_smallFlatB", "rock_tallH" };

        static RockForm[] Forms()
        {
            if (rockForms != null) return rockForms;
            rockForms = new RockForm[RockNames.Length];
            for (int i = 0; i < RockNames.Length; i++)
            {
                var source = Resources.Load<TextAsset>("ReefRockForms/" + RockNames[i]);
                if (!source) continue;
                var form = JsonUtility.FromJson<RockForm>(source.text);
                // Normalise to one metre across so a size reads as a diameter.
                float width = .01f;
                foreach (var v in form.vertices) width = Mathf.Max(width, Mathf.Abs(v.x) * 2, Mathf.Abs(v.z) * 2);
                for (int k = 0; k < form.vertices.Length; k++) form.vertices[k] /= width;
                form.placed = new Vector3[form.vertices.Length];
                foreach (var v in form.vertices) form.height = Mathf.Max(form.height, v.y);
                rockForms[i] = form;
            }
            return rockForms;
        }

        // ---- Primitive helpers --------------------------------------------------------------

        static void Flat(ReefGeometry g, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color tone)
        {
            int first = g.Add(a, tone * .94f); g.Add(b, tone); g.Add(c, tone * 1.03f); g.Add(d, tone);
            g.Quad(first, first + 1, first + 2, first + 3);
        }

        // Face whose outward normal is v x u.
        static void Face(ReefGeometry g, Vector3 centre, Vector3 u, Vector3 v, Color tone) =>
            Flat(g, centre - u - v, centre - u + v, centre + u + v, centre + u - v, tone);

        internal static void Box(ReefGeometry g, Vector3 centre, Vector3 size, Quaternion rotation, Color tone)
        {
            var x = rotation * Vector3.right * size.x * .5f;
            var y = rotation * Vector3.up * size.y * .5f;
            var z = rotation * Vector3.forward * size.z * .5f;
            Face(g, centre + y, x, z, tone * 1.06f);
            Face(g, centre - y, z, x, tone * .62f);
            Face(g, centre + x, z, y, tone * .92f);
            Face(g, centre - x, y, z, tone * .86f);
            Face(g, centre + z, y, x, tone * .97f);
            Face(g, centre - z, x, y, tone * .81f);
        }

        // Broad patches of encrusting growth follow the exposed shoulders. Store the
        // pigment on the existing faces so the rock and its collider keep the same outline.
        static readonly Color Encrustation = new(.108f, .162f, .135f);

        void Stone(ReefGeometry g, Vector3 basePoint, float size, Color tint, ref ReefRandom random)
        {
            var forms = Forms();
            int style = random.Next(forms.Length + 1);
            if (style >= forms.Length || forms[style] == null) { RockHeap(g, basePoint, size * .5f, size * random.Range(.38f, .62f), tint, ref random, true); return; }
            var form = forms[style];
            var scale = new Vector3(size, size * random.Range(.8f, 1.35f), size * random.Range(.8f, 1.15f));
            var rotation = Quaternion.Euler(random.Range(-9, 9), random.Range(0, 360), random.Range(-9, 9));
            PlaceStoneForm(g, form, basePoint, scale, rotation, tint);
        }

        void PlaceStoneForm(ReefGeometry g, RockForm form, Vector3 basePoint, Vector3 scale, Quaternion rotation, Color tint)
        {
            var min = basePoint;
            var max = basePoint;
            for (int k = 0; k < form.vertices.Length; k++)
            {
                var vertex = form.vertices[k];
                var p = form.placed[k] = basePoint + rotation * Vector3.Scale(vertex, scale);
                if (vertex.y > .0001f) continue;
                min = Vector3.Min(min,p);
                max = Vector3.Max(max,p);
            }
            float footing = RockFooting(min,max);
            for (int k = 0; k < form.vertices.Length; k++)
            {
                float skirt = 1 - Mathf.SmoothStep(0,1,form.vertices[k].y / (.52f*form.height));
                var p = form.placed[k];
                form.placed[k].y += skirt * Mathf.Min(0,footing-p.y);
            }
            float colony = Mathf.SmoothStep(0, 1, (ReefNoise.Value(basePoint.x * .09f, basePoint.z * .09f, BuiltSeed + 1247) - .46f) * 4f);
            for (int i = 0; i < form.triangles.Length; i += 3)
            {
                var a = form.vertices[form.triangles[i]];
                var b = form.vertices[form.triangles[i + 1]];
                var c = form.vertices[form.triangles[i + 2]];
                float lit = Mathf.Clamp01((a.y + b.y + c.y) * 1.1f);
                float exposure = Mathf.Clamp01((a.y + b.y + c.y) / (3f * form.height) + (a.x+b.x+c.x)*.22f - .35f);
                var colour = Color.Lerp(tint, Encrustation, colony * exposure) * Mathf.Lerp(.75f, 1.12f, lit);
                int face = g.Add(form.placed[form.triangles[i]], colour);
                g.Add(form.placed[form.triangles[i+1]], colour);
                g.Add(form.placed[form.triangles[i+2]], colour);
                g.Face(face, face + 1, face + 2);
            }
        }

        static readonly float[] OutcropRadius = { 1, .93f, .83f, .86f, .70f, .68f, .47f, .36f };
        static readonly float[] OutcropElevation = { 0, .18f, .35f, .40f, .61f, .72f, .96f, 1 };
        static readonly float[] PebbleRadius = { 1, .88f, .62f, .36f };
        static readonly float[] PebbleElevation = { 0, .38f, .75f, 1 };

        // An eight-sided weathered boulder, as on the hand-built reef.
        Vector3 RockHeap(ReefGeometry g, Vector3 basePoint, float width, float height, Color tint, ref ReefRandom random, bool ground = false)
        {
            const int sides = 8;
            var radii = new float[sides];
            for (int i = 0; i < sides; i++) radii[i] = random.Range(.77f, 1.15f);
            float spin = random.Range(0, 6), lean = random.Range(-.27f, .27f);
            bool pebble = ground && width <= .65f;
            var shape = pebble ? PebbleRadius : OutcropRadius;
            var elevation = pebble ? PebbleElevation : OutcropElevation;
            var rings = new Vector3[shape.Length, sides];
            for (int j = 0; j < shape.Length; j++)
            for (int i = 0; i < sides; i++)
            {
                float angle = spin + 2 * Mathf.PI * i / sides, r = width * radii[i] * shape[j];
                float dip = .08f * height * Mathf.Sin(angle + .55f) * elevation[j];
                rings[j, i] = basePoint + new Vector3(Mathf.Cos(angle) * r + lean * height * elevation[j], height * elevation[j] + dip, Mathf.Sin(angle) * r * .81f);
            }
            if (ground) BuryRockRing(rings, sides);
            var low = tint * .55f;
            var lichen = Color.Lerp(tint, Encrustation, .30f);
            int last = shape.Length - 1;
            var top = basePoint + new Vector3(lean * height, height, 0);
            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                float vein = random.Range(.79f, 1.09f);
                for (int j = 1; j < shape.Length; j++)
                    Flat(g, rings[j - 1, i], rings[j, i], rings[j, next], rings[j - 1, next], Color.Lerp(low, lichen, elevation[j] * .8f) * vein);
                int c = g.Add(top, lichen), a = g.Add(rings[last, next], lichen * vein), b = g.Add(rings[last, i], lichen);
                g.Face(c, a, b);
            }
            return top;
        }

        void BuryRockRing(Vector3[,] rings, int sides)
        {
            for (int i = 0; i < sides; i++)
            {
                int next = (i+1) % sides;
                float floor = RockFooting(rings[0,i], rings[0,next]);
                rings[0,i].y = Mathf.Min(rings[0,i].y,floor);
                rings[0,next].y = Mathf.Min(rings[0,next].y,floor);
            }
        }

        static void Sponge(ReefGeometry g, Vector3 p, float size, Color tint)
        {
            const int sides = 7;
            var axis = new Vector3(.13f, .92f, .11f) * size;
            for (int i = 0; i < sides; i++)
            {
                float a = i * (2 * Mathf.PI / sides), b = (i + 1) * (2 * Mathf.PI / sides);
                var va = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * size;
                var vb = new Vector3(Mathf.Cos(b), 0, Mathf.Sin(b)) * size;
                Flat(g, p + va * .11f, p + axis + va * .16f, p + axis + vb * .16f, p + vb * .11f, tint);
                Flat(g, p + axis + va * .16f, p + axis + va * .096f, p + axis + vb * .096f, p + axis + vb * .16f, tint * 1.48f);
                Flat(g, p + axis + va * .096f, p + axis * .78f + va * .059f, p + axis * .78f + vb * .059f, p + axis + vb * .096f, tint * .24f);
            }
        }

        static void Fan(ReefGeometry g, Vector3 p, float angle, float size, Color tint)
        {
            Vector3 axis = new(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            Vector3 curl = Vector3.Cross(axis, Vector3.up);
            for (int k = -3; k <= 3; k++)
            {
                float arm = k * .33f;
                Vector3 stem = p + (axis * (arm * .56f) + Vector3.up * (.67f - .10f * Mathf.Abs(arm)) + curl * (arm * arm * .14f)) * size;
                Vector3 tip = stem + (axis * (arm * .48f) + Vector3.up * (.51f - .18f * Mathf.Abs(arm)) + curl * .11f) * size;
                g.Tube(new[] { p, stem, tip }, new[] { .046f * size, .031f * size, .009f * size }, tint, 4);
                var from = Vector3.Lerp(stem, tip, .29f + .07f * Mathf.Sin(k * 4.13f));
                var fork = from + (Vector3.up * (.16f + .035f * Mathf.Cos(k * 3.2f)) - axis * .145f) * size;
                g.Tube(new[] { stem, from, fork }, new[] { .026f * size, .019f * size, .008f * size }, tint * 1.16f, 4);
            }
        }

        // A lobed barrel has a flared lip, folded flanks and a recessed opening
        // that remains visible from the diver's low approach angle.
        void BarrelSponge(ReefGeometry g, Vector3 foot, float size, float yaw, Color skin)
        {
            const int sides = 16;
            var lean = new Vector3(Mathf.Cos(yaw), 0, Mathf.Sin(yaw)) * .24f;
            var wall = new Vector3[2,sides];
            int first = g.VertexCount;
            for (int ring = 0; ring < 6; ring++)
            {
                float radius = ring switch { 0 => .52f, 1 => .82f, 2 => .75f, 3 => .84f, 4 => .66f, _ => .30f };
                float height = ring switch { 0 => -.15f, 1 => .40f, 2 => .92f, 3 => 1.07f, 4 => 1.02f, _ => .29f };
                for (int j = 0; j < sides; j++)
                {
                    float a = yaw + j * 2 * Mathf.PI / sides;
                    float fold = j % 2 == 0 ? 1f : .89f;
                    var radial = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    float lip = (.09f * Mathf.Sin(3*a + yaw) + .08f * Mathf.Cos(a - yaw)) * Mathf.Max(0, height);
                    var vertex = foot + size * (radial * (radius * fold) + lean * height + Vector3.up * (height + lip));
                    if (ring == 0) vertex.y = Mathf.Min(vertex.y, OnMeshBed(new Vector2(vertex.x,vertex.z),-.08f).y);
                    if (ring == 1 || ring == 2) wall[ring-1,j] = vertex;
                    var pigment = ring switch
                    {
                        0 => skin * .35f, 1 => skin * .75f, 2 => skin,
                        3 => Color.Lerp(skin, new Color(.55f,.52f,.47f), .33f),
                        4 => skin * .84f, _ => skin * .12f
                    };
                    float flute = j % 2 == 0 ? 1.05f : .90f;
                    g.Add(vertex, pigment * (flute + .025f * Mathf.Sin(a*3)));
                }
                if (ring == 0) continue;
                int lower = first + (ring-1)*sides;
                for (int j = 0; j < sides; j++)
                {
                    int next = (j+1) % sides;
                    int a = lower+j, b = lower+sides+j, c = lower+sides+next, d = lower+next;
                    if (ring != 2 || j % 3 == 0)
                    {
                        g.Quad(a,b,c,d);
                        continue;
                    }
                    // Carve the pore directly into this panel. The pigmented inlet has actual depth.
                    var up = (wall[1,j]-wall[0,j] + wall[1,next]-wall[0,next])*.5f;
                    var across = (wall[1,next]-wall[1,j] + wall[0,next]-wall[0,j])*.5f;
                    var middle = (wall[0,j]+wall[0,next])*.5f + up*(.48f+.17f*Mathf.Sin(2*j+yaw));
                    var normal = Vector3.Cross(up,across).normalized;
                    int mouth = g.Add(middle-across*.22f, skin*.77f);
                    g.Add(middle+up*.17f,skin*.64f);
                    g.Add(middle+across*.23f,skin*.68f);
                    g.Add(middle-up*.14f,skin*.93f);
                    g.Quad(a,b,mouth+1,mouth); g.Quad(b,c,mouth+2,mouth+1);
                    g.Quad(c,d,mouth+3,mouth+2); g.Quad(d,a,mouth,mouth+3);
                    int recess = g.Add(middle-normal*(size*.073f),skin*.19f);
                    for (int k = 0; k < 4; k++) g.Face(recess,mouth+k,mouth+(k+1)%4);
                }
            }
            int throat = g.Add(foot + size * Vector3.up * .17f, skin * .065f);
            for (int j = 0; j < sides; j++)
                g.Face(throat, first+5*sides+(j+1)%sides, first+5*sides+j);
        }

        // Low, spreading red algae join the outcrops into a garden. Each blade
        // folds towards the local current so the slope reads from a distance.
        static void RedAlgae(ReefGeometry g, Vector3 foot, Vector3 drift, Color pigment, float height, ref ReefRandom random)
        {
            for (int j = 0; j < 8; j++)
            {
                float a = j * 2.4f + random.Range(-.3f,.3f);
                var axis = new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                var side = Vector3.Cross(Vector3.up,axis);
                var tip = foot + height * (axis * random.Range(.45f,.86f) + Vector3.up * random.Range(.45f,.95f) + drift * .31f);
                var mid = Vector3.Lerp(foot,tip,.52f) + Vector3.up * height*.18f;
                int v = g.Add(foot, pigment * .28f);
                g.Add(mid - side * height*.13f, pigment*.69f);
                g.Add(mid + axis * height*.08f, pigment);
                g.Add(mid + side * height*.16f, pigment*.85f);
                g.Add(tip, Color.Lerp(pigment,new Color(.41f,.34f,.38f),.18f));
                g.Quad(v,v+1,v+4,v+2);
                g.Quad(v,v+2,v+4,v+3);
            }
        }

        void BuildSpongeGarden(Feature reef, int index)
        {
            var random = new ReefRandom(BuiltSeed, ReefRandom.Combine(9271, index));
            var centre = new Vector2(reef.position.x, reef.position.z);
            var flow = Layout.Current(centre);
            var side = new Vector2(-flow.y,flow.x);
            var drift = new Vector3(flow.x,0,flow.y);
            var pigment = Color.Lerp(new Color(.16f,.20f,.17f), new Color(.32f,.18f,.22f), random.Value());
            for (int group = 0; group < tuning.gardenOutcrops; group++)
            {
                float t = (group + .5f) / tuning.gardenOutcrops;
                var p = centre + reef.radius * (flow * (t-.5f)*1.44f + side * (.25f*Mathf.Sin(5*t+reef.variant)));
                if (InDungeon(p,0) || InCave(p) || Layout.PlateauDistance(p.x,p.y)<1.02f) continue;
                int barrels = random.Between(2,4);
                for (int j = 0; j < barrels; j++)
                {
                    var q = p + (j == 0 ? Vector2.zero : random.InCircle(1.7f));
                    if (InDungeon(q,0) || InCave(q)) continue;
                    var at = OnMeshBed(q,-.08f);
                    float size = (j == 0 ? 1.5f : .79f)*random.Range(.70f,1.22f);
                    var skin = Color.Lerp(new Color(.31f,.26f,.19f),pigment,random.Value());
                    BarrelSponge(Into(Batch.Growth,at),at,size,random.Range(0,6.28f),skin);
                }
                for (int j = 0; j < 22; j++)
                {
                    float along = random.Range(-3.1f,3.1f);
                    var q = p + flow*along + side*(.7f*Mathf.Sin(along) + random.Range(-1.35f,1.35f));
                    if (InDungeon(q,0) || InCave(q)) continue;
                    var at = OnMeshBed(q,-.035f);
                    RedAlgae(Into(Batch.Growth,at), at, drift, pigment*random.Range(.72f,1.18f), random.Range(.34f,.84f), ref random);
                }
            }
        }

        static void Coral(ReefGeometry g, Vector3 basePoint, float size, Color bark, Color tips, ref ReefRandom random)
        {
            for (int i = 0; i < 5; i++)
            {
                float angle = i * 2.39996f + random.Range(-.24f, .24f);
                var spread = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                var fork = Vector3.Cross(spread, Vector3.up);
                float height = random.Range(.65f, 1.3f);
                var joint = basePoint + (spread * .33f + Vector3.up * height * .61f) * size;
                var crown = joint + (spread * .20f + Vector3.up * height * .34f) * size;
                g.Tube(new[] { basePoint + spread * .11f * size, joint, crown }, new[] { .12f * size, .093f * size, .032f * size }, bark, 5, .81f);
                for (int side = -1; side <= 1; side += 2)
                {
                    var branch = joint + (fork * (side * .18f) + Vector3.up * random.Range(.13f, .28f)) * size;
                    var bud = branch + (spread * .1f + Vector3.up * random.Range(.10f, .22f)) * size;
                    g.Tube(new[] { joint, branch, bud }, new[] { .079f * size, .051f * size, .021f * size }, tips, 4);
                }
            }
        }

        // A wide plate coral on a short foot.
        static void TableCoral(ReefGeometry g, Vector3 p, float size, Color tint, ref ReefRandom random)
        {
            g.Tube(new[] { p, p + Vector3.up * .45f * size }, new[] { .14f * size, .09f * size }, tint * .7f, 6);
            const int sides = 9;
            var top = p + Vector3.up * .5f * size;
            int centre = g.Add(top + Vector3.up * .04f * size, tint * 1.15f);
            int first = g.VertexCount;
            for (int i = 0; i < sides; i++)
            {
                float a = 2 * Mathf.PI * i / sides;
                float r = size * random.Range(.62f, .82f);
                g.Add(top + new Vector3(Mathf.Cos(a) * r, -.05f * size, Mathf.Sin(a) * r), tint * random.Range(.85f, 1.1f));
            }
            for (int i = 0; i < sides; i++)
            {
                int a = first + i, b = first + (i + 1) % sides;
                g.Face(centre, b, a);
                // The two-sided shader also draws the underside using these normals.
            }
        }

        // ---- Scatter ------------------------------------------------------------------------

        bool InDungeon(Vector2 p, float inset)
        {
            if (Layout.InPassage(p, 1f)) return true;
            foreach (var d in Layout.Dungeons)
                if (Vector2.Distance(new Vector2(d.origin.x, d.origin.z), p) < d.radius - inset) return true;
            foreach (var site in Layout.SurveySites)
                if ((new Vector2(site.position.x, site.position.z) - p).sqrMagnitude < site.radius * site.radius) return true;
            return false;
        }

        bool InCave(Vector2 p)
        {
            foreach (var c in Layout.Caves)
                if (Vector2.Distance(new Vector2(c.position.x, c.position.z), p) < c.radius + .5f) return true;
            return false;
        }

        float NearFeature(Vector2 p)
        {
            float boost = 0;
            foreach (var a in Layout.Arches)
                if (Vector2.Distance(new Vector2(a.position.x, a.position.z), p) < a.radius * 1.6f) boost += .35f;
            foreach (var c in Layout.Caves)
                if (Vector2.Distance(new Vector2(c.position.x, c.position.z), p) < c.radius * 2.1f) boost += .45f;
            return boost;
        }

        static readonly Color StoneLow = new(.071f, .095f, .111f), StoneHigh = new(.196f, .222f, .234f);

        // Sand scours and anchoring beds follow the same flow field as the dunes and kelp.
        // Leave irregular windows through the meadow rather than distributing weeds independently.
        float StonyBank(Vector2 p, float scour)
        {
            var flow = Layout.Flow;
            float across = p.y * flow.x - p.x * flow.y;
            float along = Vector2.Dot(p, flow);
            float bend = 5f * (ReefNoise.Value(along * .046f, across * .025f, BuiltSeed + 3482) - .5f);
            float bank = ReefNoise.Value((across + bend) * .065f, along * .032f, BuiltSeed + 3483);
            float fringe = ReefNoise.Value(p.x * .12f, p.y * .12f, BuiltSeed + 3484);
            float surface = bank + .22f * (fringe - .5f) - .47f * scour;
            surface -= .10f * (1f - Mathf.InverseLerp(6f, 27f, ReefLayout.HullDistance(p)));
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(tuning.bankThreshold - .16f, tuning.bankThreshold + .14f, surface));
        }

        void BuildBerthShoulders()
        {
            var forms = Forms();
            foreach (var site in Layout.BerthShoulders)
            {
                var random = new ReefRandom(BuiltSeed, ReefRandom.Combine(19279, site.variant));
                float a = site.yaw * Mathf.Deg2Rad;
                var along = new Vector2(Mathf.Sin(a), Mathf.Cos(a));
                var side = new Vector2(along.y, -along.x);
                var centre = new Vector2(site.position.x, site.position.z);
                var tint = Color.Lerp(StoneLow, StoneHigh, random.Range(.43f, .74f));
                // Three plates from the old rock kit fracture along a common strike.
                // Largest at the leading end, each is separately founded on the sloping bed.
                for (int k = 0; k < 3; k++)
                {
                    float t = .5f * k;
                    var xy = centre + along * (site.radius * (t * 1.62f - .29f)) +
                        side * (site.size * (k == 1 ? .44f : -.22f));
                    float width = site.size * Mathf.Lerp(1f, .46f, t);
                    float length = site.radius * Mathf.Lerp(1f, .45f, t);
                    float height = site.height * Mathf.Lerp(1f, .31f, t);
                    var foot = OnMeshBed(xy, -.17f * height);
                    var rock = Into(Batch.Rock, foot);
                    var form = forms[k == 2 ? 1 : 0];
                    if (form == null) RockHeap(rock, foot, length, height, tint, ref random, true);
                    else PlaceStoneForm(rock, form, foot, new Vector3(2f * width, height / form.height, 2f * length),
                        Quaternion.Euler(random.Range(-4f, 4f), site.yaw + random.Range(-13f, 13f) + k * 173f, random.Range(-5f, 5f)),
                        tint * (1f - .07f * k));
                }
                var current = Layout.Current(centre);
                var flow = new Vector3(current.x, 0f, current.y);
                // The lee supports a broken strip of eelgrass and just two conspicuous
                // fan / tube colonies. Taller blades grow off the outer flank of the bank.
                for (int k = 0; k < 14; k++)
                {
                    float t = (k + random.Value()) / 14f;
                    var xy = centre + along * ((t * 2.67f - 1.18f) * site.radius) +
                        side * (random.Range(.84f, 1.24f) * site.size * (k % 4 == 0 ? -1f : 1f));
                    var foot = OnMeshBed(xy, -.085f);
                    var plants = Into(Batch.Growth, foot);
                    bool tall = k == 1 || k == 10;
                    Eelgrass(plants, foot, flow, tall ? random.Range(2.9f, 4.65f) : random.Range(.78f, 1.64f),
                        k % 5 == 0 ? 1 : 0, ref random, tall);
                    if (k == 3 || k == 12)
                    {
                        var tone = k == 3 ? new Color(.40f,.25f,.31f) : new Color(.37f,.32f,.25f);
                        for (int bud = 0; bud < 4; bud++)
                        {
                            var at = OnMeshBed(xy + along * (.48f * bud) + random.InCircle(.29f), -.09f);
                            float h = (1.45f - bud * .18f) * random.Range(.9f, 1.16f);
                            if (k == 3) Fan(plants, at, a + random.Range(-.43f,.43f), h, tone);
                            else BarrelSponge(plants, at, h * .87f, a + bud, tone);
                        }
                    }
                }
            }
        }

        IEnumerable<object> BuildRocks()
        {
            BuildSurveyCable();
            BuildBerthShoulders();
            var s = tuning.layout;
            float cell = tuning.rockCell, reach = s.radius + s.wallStart + s.wallRise;
            int n = Mathf.CeilToInt(reach / cell);
            for (int j = -n; j <= n; j++)
            for (int i = -n; i <= n; i++)
            {
                if (i == -n) yield return null;
                var random = new ReefRandom(BuiltSeed, ReefRandom.Combine(9001, i, j));
                var p = new Vector2((i + random.Range(.1f, .9f)) * cell, (j + random.Range(.1f, .9f)) * cell);
                float r = p.magnitude;
                if (r > reach || Layout.AtCargoBerth(p, 7) || ReefLayout.HullDistance(p) < 3 || InDungeon(p, 1) || InCave(p)) continue;
                float rocky = Layout.RockMask(p.x, p.y);
                float wall = r > s.radius - 12 ? Mathf.InverseLerp(1.5f, s.wallHeight * .5f, Layout.OuterCoastRelief(p)) : 0;
                if (r > s.radius + s.wallStart && wall < .1f) continue;
                float riseX = OnMeshBed(p + Vector2.right * 4).y - OnMeshBed(p - Vector2.right * 4).y;
                float riseZ = OnMeshBed(p + Vector2.up * 4).y - OnMeshBed(p - Vector2.up * 4).y;
                float slope = Mathf.Sqrt(riseX * riseX + riseZ * riseZ) / 4f;
                bool cliff = slope > .7f;
                float bank = StonyBank(p, Layout.Scour(p));
                float exposed = Mathf.Max(Mathf.Max(rocky, wall), bank * .70f);
                float chance = (.035f + exposed * .86f) * (1f + .5f * Mathf.Clamp01(slope));
                if (!random.Chance(tuning.rockChance * chance + NearFeature(p))) continue;

                // One up-current shoulder, chipped blocks beside it, then diminishing talus in its lee.
                var flow = Layout.Current(p);
                var side = new Vector2(-flow.y, flow.x);
                float diameter = random.Range(1.8f, cliff ? 7.3f : 5.2f) * Mathf.Lerp(.68f, 1.1f, exposed);
                int count = random.Between(2, cliff ? 6 : 5);
                var pigment = Color.Lerp(StoneLow, StoneHigh, random.Range(.27f, .82f));
                for (int k = 0; k < count; k++)
                {
                    float t = k / (count - 1f);
                    float size = diameter * Mathf.Lerp(1f, .16f, Mathf.Sqrt(t)) * random.Range(.83f, 1.16f);
                    var at = p + flow * (diameter * t * 1.6f) + side * (diameter * random.Range(-.34f, .34f));
                    float hullGap = ReefLayout.HullDistance(at);
                    if (hullGap < size + 2f || Layout.AtCargoBerth(at, size + 3f) ||
                        Layout.InPassage(at, size * .65f + 2f) || InDungeon(at, size * .5f) || InCave(at)) continue;
                    size = Mathf.Min(size, Mathf.Lerp(2.4f, 6.8f, Mathf.InverseLerp(5f, 18f, hullGap)));
                    var foot = OnMeshBed(at, -size * .14f);
                    Stone(Into(size > 1.3f ? Batch.Rock : Batch.Growth, foot), foot, size, pigment * random.Range(.88f, 1.08f), ref random);
                }
            }
        }

        // A stranded survey umbilical marks the occupied arm of the fork. Exposed
        // sections follow the triangulated bed and dive back under patches of silt.
        void BuildSurveyCable()
        {
            var station = Layout.Dungeons.Find(d => d.inRift && d.kind == DungeonKind.FloodedStation);
            if (station == null) return;
            var route = Layout.Rifts.Find(r => r.tributary && r.points[0] == Layout.FirstFork);
            if (route == null) return;

            var destination = new Vector2(station.origin.x, station.origin.z);
            float chainage = 0;
            for (int leg = 1; leg < route.points.Length; leg++)
            {
                var start = route.points[leg-1];
                var delta = route.points[leg] - start;
                float distance = delta.magnitude;
                var along = delta.normalized;
                var bank = new Vector2(-along.y,along.x);
                int sections = Mathf.Max(1,Mathf.RoundToInt(distance / 7f));
                for (int section = 0; section < sections; section++)
                {
                    const int rings = 9;
                    var path = new Vector3[rings];
                    var radii = new float[rings];
                    for (int j = 0; j < rings; j++)
                    {
                        float t = j/(rings-1f);
                        float fraction = (section + Mathf.Lerp(.04f,.93f,t))/sections;
                        float s = chainage + distance*fraction;
                        var p = start + delta*fraction + bank*(3.25f + .56f*Mathf.Sin(.39f*s));
                        if ((p-destination).sqrMagnitude < Mathf.Pow(station.radius+2,2)) return;
                        float exposed = Mathf.Sin(Mathf.PI*t);
                        path[j] = OnMeshBed(p, Mathf.Lerp(-.14f,.15f,exposed));
                        radii[j] = .105f;
                    }
                    var body = Into(Batch.Growth,path[rings/2]);
                    body.Tube(path,radii,new Color(.19f,.126f,.065f),6);
                    var mid = path[rings/2];
                    var axis = (path[rings/2+1]-path[rings/2-1]).normalized;
                    body.Tube(new[]{mid-axis*.14f,mid+axis*.14f},new[]{.126f,.126f},BrushedSteel,7);

                    // A low survey peg still catches the mask light after most of its
                    // cable has disappeared. No gameplay collider in the swim channel.
                    if ((section + leg)%2 == 0) continue;
                    var top = mid + new Vector3(bank.x*.19f,.77f,bank.y*.19f);
                    body.Tube(new[]{mid-Vector3.up*.24f,top},new[]{.095f,.07f},Enamel*.64f,6);
                    Into(Batch.Glow,top).Tube(new[]{Vector3.Lerp(mid,top,.76f),Vector3.Lerp(mid,top,.90f)},
                        new[]{.078f,.078f},new Color(.39f,.64f,.52f),6);
                }
                chainage += distance;
            }
        }

        // Strike-parallel limestone beds crop out on the inner escarpments. Ledges are
        // rooted into the actual collision surface and share the existing rock batches.
        IEnumerable<object> BuildFaultLedges()
        {
            for (int chain = 0; chain < Layout.Chains.Count; chain++)
            {
                yield return null;
                var fault = Layout.Chains[chain];
                var random = new ReefRandom(BuiltSeed, ReefRandom.Combine(9031, chain));
                for (int i = 1; i < fault.points.Length - 1; i++)
                {
                    var along = (fault.points[i + 1] - fault.points[i]).normalized;
                    var normal = new Vector2(-along.y, along.x);
                    for (int j = 0; j < 3; j++)
                    {
                        float side = random.Chance(.5f) ? 1 : -1;
                        var p = Vector2.Lerp(fault.points[i], fault.points[i + 1], random.Value())
                            + normal * (side * fault.widths[i] * random.Range(.12f, .67f));
                        if (ReefLayout.HullDistance(p) < tuning.layout.hullClearance || InDungeon(p, -6) || InCave(p) || Layout.InPassage(p,8f) || Layout.RiftWeight(p.x, p.y) > .12f) continue;
                        float length = random.Range(3.2f, 7.3f), breadth = random.Range(1.5f, 3.1f);
                        var wall = new Vector3(normal.x * side, 0, normal.y * side);
                        var strike = new Vector3(along.x, 0, along.y);
                        var basePoint = OnMeshBed(p, -1.6f);
                        var g = Into(Batch.Rock, basePoint);
                        var pigment = Color.Lerp(StoneLow, StoneHigh, random.Range(.36f,.91f));
                        var rim = new Vector3[6]; var lower = new Vector3[6];
                        for (int k = 0; k < rim.Length; k++)
                        {
                            float angle = k * Mathf.PI / 3;
                            var delta = strike * (Mathf.Cos(angle) * length) + wall * (Mathf.Sin(angle) * breadth * random.Range(.82f,1.14f));
                            rim[k] = basePoint + delta + Vector3.up * (random.Range(2.3f,3.3f) - .11f * Vector3.Dot(delta,wall));
                            var foot = OnMeshBed(p + new Vector2(delta.x,delta.z), -.5f);
                            lower[k] = new Vector3(foot.x, Mathf.Min(foot.y, rim[k].y - 1.3f), foot.z);
                        }
                        // Walk around the cap clockwise from above for Unity front faces.
                        if (Vector3.Cross(rim[1]-rim[0],rim[2]-rim[0]).y < 0)
                        { Array.Reverse(rim); Array.Reverse(lower); }
                        for (int k = 0; k < rim.Length; k++)
                        {
                            int next = (k + 1) % rim.Length;
                            float floor = RockFooting(lower[k],lower[next]);
                            lower[k].y = Mathf.Min(lower[k].y,floor);
                            lower[next].y = Mathf.Min(lower[next].y,floor);
                        }
                        for (int k = 0; k < rim.Length; k++)
                        {
                            int next = (k + 1) % rim.Length;
                            Flat(g, lower[k], lower[next], rim[next], rim[k], pigment * random.Range(.70f,.89f));
                            if (k < 1 || k + 1 == rim.Length) continue;
                            int tri = g.Add(rim[0],pigment);
                            g.Add(rim[k],pigment * 1.09f); g.Add(rim[next],pigment);
                            g.Face(tri,tri+1,tri+2);
                        }
                    }
                }
            }
        }

        IEnumerable<object> BuildScouredBanks()
        {
            var random=new ReefRandom(BuiltSeed,14261);
            foreach (var rift in Layout.Rifts)
            for (int i=1;i<rift.points.Length-1;i++)
            {
                yield return null;
                var start=rift.points[i];
                var reach=rift.points[i+1]-start;
                var tangent=reach.normalized;
                for (int side=-1;side<=1;side+=2)
                {
                    var outward=new Vector2(-tangent.y,tangent.x)*side;
                    float width=rift.widths[i];
                    float t=random.Range(.22f,.72f);
                    var middle=start+reach*t+outward*(width*.52f);
                    float half=Mathf.Min(reach.magnitude*.41f,random.Range(4f,8f));
                    float rise=OnMeshBed(middle+outward*2.6f).y-OnMeshBed(middle-outward*2.6f).y;
                    if (rise<2.6f || ReefLayout.HullDistance(middle)<tuning.layout.hullClearance ||
                        InDungeon(middle,-half) || InCave(middle) || Layout.InPassage(middle,half+2)) continue;
                    var stone=Into(Batch.Limestone,OnMeshBed(middle));
                    var rings=new Vector3[2,5];
                    var pigment=SurfacePigment(OnMeshBed(middle));
                    for (int j=0;j<=8;j++)
                    {
                        float u=j/8f;
                        float taper=Mathf.SmoothStep(0,1,1-Mathf.Abs(2*u-1));
                        var p=middle+tangent*((2*u-1)*half)+outward*(.42f*Mathf.Sin(6*u+t));
                        var toe=OnMeshBed(p-outward*2.1f,-.55f);
                        var shoulder=OnMeshBed(p+outward*1.35f);
                        float lip=Mathf.Max(toe.y+.65f,shoulder.y+.42f);
                        var front=new Vector3(outward.x,0,outward.y);
                        int row=j%2;
                        rings[row,0]=toe;
                        rings[row,1]=Vector3.Lerp(toe,shoulder,.49f)+front*(taper*.42f);
                        rings[row,2]=new Vector3(shoulder.x,lip-.38f,shoulder.z)-front*(taper*2.65f);
                        rings[row,3]=rings[row,2]+Vector3.up*.39f+front*.24f;
                        rings[row,4]=OnMeshBed(p+outward*2.55f,-.46f);
                        // Pin both ends inside the bank, so the bedding plane dies out in solid rock.
                        for (int k=0;k<5;k++)
                        {
                            var v=rings[row,k];
                            v.y=Mathf.Lerp(OnMeshBed(new Vector2(v.x,v.z),-.48f).y,v.y,taper);
                            rings[row,k]=v;
                        }
                        if (j==0) continue;
                        for (int k=1;k<5;k++)
                        {
                            var a=rings[1-row,k-1]; var b=rings[row,k-1];
                            var c=rings[row,k]; var d=rings[1-row,k];
                            var shade=pigment*(k==2 ? .72f : k==3 ? 1.11f : .94f);
                            if (side>0) Flat(stone,a,d,c,b,shade); else Flat(stone,a,b,c,d,shade);
                        }
                    }
                    for (int j=0;j<4;j++)
                    {
                        var p=middle+tangent*random.Range(-half,half)-outward*random.Range(2.6f,4.2f);
                        var gravel = OnMeshBed(p,-.13f);
                        Stone(Into(Batch.Growth,gravel),gravel,random.Range(.23f,.74f),pigment,ref random);
                    }
                }
            }
        }

        static readonly Color[] AlgaeLow = { new(.042f, .079f, .056f), new(.061f, .078f, .040f), new(.045f, .074f, .069f) };
        static readonly Color[] AlgaeHigh = { new(.23f, .36f, .20f), new(.30f, .32f, .14f), new(.17f, .30f, .25f) };

        // Broad leaves spring from a shared crown. A folded centre picks up a different
        // highlight on each side, so a tuft keeps its silhouette when seen into the light.
        static void Eelgrass(ReefGeometry g, Vector3 root, Vector3 flow, float height, int palette, ref ReefRandom random, bool upright = false)
        {
            int blades = upright ? random.Between(3, 4) : random.Between(4, 6);
            float startAngle = random.Range(0f, 6.283f);
            for (int i = 0; i < blades; i++)
            {
                float angle = startAngle + 2.40f * i + random.Range(-.35f, .35f);
                var radial = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                var side = Vector3.Cross(Vector3.up, radial);
                float h = height * random.Range(.56f, 1.14f);
                float w = h * (upright ? random.Range(.058f, .092f) : random.Range(.085f, .15f));
                var basePoint = root + radial * (.09f * h);
                var middle = basePoint + (Vector3.up * .68f + radial * (upright ? .10f : .26f) + flow * .14f) * h;
                var tip = basePoint + (Vector3.up * random.Range(.71f, 1.05f) + radial * (upright ? .27f : .61f) + flow * (upright ? .23f : .44f)) * h;
                var leaf = AlgaeHigh[palette] * random.Range(.84f, 1.08f);
                int first = g.Add(basePoint - side * w * .42f, AlgaeLow[palette]);
                g.Add(basePoint + side * w * .42f, AlgaeLow[palette]);
                g.AddGrassLeaf(middle - side * w, leaf * .73f, h * .30f, angle);
                g.AddGrassLeaf(middle + radial * (w * .33f), leaf, h * .30f, angle);
                g.AddGrassLeaf(middle + side * w, leaf * .83f, h * .30f, angle);
                g.AddGrassLeaf(tip, leaf * 1.08f, h, angle);
                g.Quad(first, first + 2, first + 3, first + 1);
                g.Face(first + 1, first + 3, first + 4);
                g.Face(first + 2, first + 5, first + 3);
                g.Face(first + 3, first + 5, first + 4);
            }
        }

        // Broken seams of coarse sand outside the cargo pad catch shell grit. Fans and
        // finger sponges take root in these pockets, at different heights on the slope.
        void DressCargoTerrace()
        {
            var centre = tuning.layout.cargoBerth;
            float radius = tuning.layout.cargoBerthRadius;
            for (int bed = 0; bed < tuning.berthCoralPatches; bed++)
            {
                var random = new ReefRandom(BuiltSeed, ReefRandom.Combine(19339, bed));
                float a = bed * 2.4f + random.Range(-.27f, .27f);
                var radial = new Vector2(Mathf.Sin(a), Mathf.Cos(a));
                var along = new Vector2(radial.y, -radial.x);
                var head = centre + radial * (radius + random.Range(6f, 9.5f));
                for (int k = 0; k < 4; k++)
                {
                    float t = k / 3f;
                    var p = head + along * (3.3f * k) + radial * (3.6f * t * t)
                        + random.InCircle(.77f);
                    if (Layout.AtCargoBerth(p, 4f) || ReefLayout.HullDistance(p) < 1f
                        || Layout.InPassage(p, 2f) || InDungeon(p, 1f) || InCave(p)) continue;
                    var foot = OnMeshBed(p, -.11f);
                    var growth = Into(Batch.Growth, foot);
                    var current = Layout.Current(p);
                    float size = (1f - .46f * t) * random.Range(1.7f, 2.25f);
                    if (k == 0) Coral(growth, foot, size, CoralBark[0], CoralTips[0], ref random);
                    else if (k == 2) BarrelSponge(growth, foot, size * .82f, a, new Color(.37f, .29f, .22f));
                    else Eelgrass(growth, foot, new Vector3(current.x, 0f, current.y), size * 1.28f, 0, ref random, true);

                    // Thumb-sized rubble and a few larger chips stay in the decorative batch.
                    // Give each stone its own footing on the bank.
                    for (int chip = 0; chip < 4; chip++)
                    {
                        var xy = p - current * (chip * .56f) + random.InCircle(.69f);
                        var basePoint = OnMeshBed(xy, -.07f);
                        Stone(Into(Batch.Growth, basePoint), basePoint,
                            random.Range(.24f, .78f) * (1f - .46f * t), Color.Lerp(StoneLow, StoneHigh, random.Value()), ref random);
                    }
                }
            }
        }

        IEnumerable<object> BuildGrowth()
        {
            DressCargoTerrace();
            float cell = tuning.growthCell, reach = tuning.layout.radius + 4;
            int n = Mathf.CeilToInt(reach / cell);
            for (int j = -n; j <= n; j++)
            for (int i = -n; i <= n; i++)
            {
                if (i == -n) yield return null;
                var random = new ReefRandom(BuiltSeed, ReefRandom.Combine(9101, i, j));
                var p = new Vector2((i + random.Range(.05f, .95f)) * cell, (j + random.Range(.05f, .95f)) * cell);
                if (p.magnitude > reach || Layout.AtCargoBerth(p, 4) || ReefLayout.HullDistance(p) < 2) continue;
                float bank = StonyBank(p, Layout.Scour(p));
                if (!random.Chance(tuning.growthChance * bank) || InDungeon(p, 4) || InCave(p)) continue;
                if (Mathf.Abs(OnMeshBed(p + Vector2.right).y - OnMeshBed(p - Vector2.right).y) > 2.5f ||
                    Mathf.Abs(OnMeshBed(p + Vector2.up).y - OnMeshBed(p - Vector2.up).y) > 2.5f) continue;
                var current = Layout.Current(p);
                var side = new Vector2(-current.y, current.x);
                var drift = new Vector3(current.x, 0, current.y);
                float warmth = ReefNoise.Value(p.x * .045f, p.y * .044f, BuiltSeed + 3489);
                int palette = warmth < .32f ? 2 : warmth > .63f ? 1 : 0;
                float size = Mathf.Lerp(.36f, 1.28f, bank) * random.Range(.65f, 1.12f);
                int crowns = random.Between(2, 5);
                for (int k = 0; k < crowns; k++)
                {
                    float along = k / (crowns - 1f);
                    var plant = p + current * ((along - .5f) * 2.9f) + side * random.Range(-.68f, .68f);
                    var foot = OnMeshBed(plant, -.08f);
                    Eelgrass(Into(Batch.Growth, foot), foot, drift, size * (1.1f - .42f * along), palette, ref random);
                }

                // Separate colonies on exposed shoulders carry muted plum fans or ochre tubes.
                if (bank < .62f || Layout.RockMask(p.x, p.y) < .29f || !random.Chance(.26f)) continue;
                bool fans = warmth < .54f;
                int colony = random.Between(2, 4);
                for (int k = 0; k < colony; k++)
                {
                    var foot = OnMeshBed(p - current * (k * .64f) + side * random.Range(-.48f, .48f), -.09f);
                    float h = random.Range(.75f, 1.37f) * (1f - .14f * k);
                    if (fans) Fan(Into(Batch.Growth, foot), foot, Mathf.Atan2(current.y, current.x) + random.Range(-.3f, .3f),
                        h, Color.Lerp(new Color(.29f, .16f, .22f), new Color(.40f, .27f, .27f), warmth));
                    else Sponge(Into(Batch.Growth, foot), foot, h, Color.Lerp(new Color(.28f, .22f, .15f), new Color(.38f, .30f, .19f), warmth));
                }
            }
        }

        static readonly Color[] CoralBark = { new(.295f, .160f, .185f), new(.199f, .164f, .226f), new(.135f, .218f, .203f) };
        static readonly Color[] CoralTips = { new(.432f, .290f, .270f), new(.325f, .277f, .332f), new(.292f, .373f, .321f) };

        IEnumerable<object> BuildCoral()
        {
            for (int r = 0; r < Layout.CoralReefs.Count; r++)
            {
                yield return null;
                var reef = Layout.CoralReefs[r];
                BuildSpongeGarden(reef, r);
                var random = new ReefRandom(BuiltSeed, ReefRandom.Combine(9201, r));
                var centre = new Vector2(reef.position.x, reef.position.z);
                int items = Mathf.Clamp(Mathf.RoundToInt(reef.radius * 3.4f), 16, 36);
                int palette = reef.variant;
                for (int i = 0; i < items; i++)
                {
                    float angle = i * 2.39996f + random.Range(-.3f, .3f);
                    float dist = Mathf.Sqrt((i + .5f) / items) * reef.radius;
                    float along = Mathf.Cos(angle) * dist;
                    float across = Mathf.Sin(angle) * dist * .54f + reef.radius * .32f * Mathf.Sin(along * .29f + palette);
                    var drift = Quaternion.Euler(0, reef.yaw, 0) * new Vector3(across, 0, along * 1.18f);
                    var p = centre + new Vector2(drift.x, drift.z);
                    if (InDungeon(p, 0) || InCave(p)) continue;
                    var at = OnMeshBed(p, -.08f);
                    // A low rubble mound carries the colonies.
                    if (i % 2 == 0) Stone(Into(Batch.Growth, at), at - Vector3.up * .15f, random.Range(.7f, 1.8f), Color.Lerp(Silt, Chalk, random.Range(.4f, .8f)), ref random);
                    at.y += .18f;
                    var g = Into(Batch.Growth, at);
                    float pick = random.Value();
                    float scale = random.Range(.85f, 1.45f) * (1.15f - dist / reef.radius * .35f);
                    if (pick < .34f) Coral(g, at, scale, CoralBark[palette], CoralTips[palette], ref random);
                    else if (pick < .58f) Fan(g, at, angle, scale * 1.4f, CoralBark[(palette + 1) % 3] * 1.2f);
                    else if (pick < .78f) TableCoral(g, at, scale * 1.3f, CoralTips[(palette + 2) % 3] * .8f, ref random);
                    else Sponge(g, at, scale * .9f, new Color(.28f, .216f, .17f) * random.Range(.8f, 1.25f));
                }
                // A few cold glowing polyps make each reef a landmark in the dark.
                int lanterns = random.Between(3, 7);
                for (int i = 0; i < lanterns; i++)
                {
                    var at = OnMeshBed(centre + random.InCircle(reef.radius * .8f), .05f);
                    var g = Into(Batch.Glow, at);
                    for (int k = 0; k < 4; k++)
                    {
                        var top = at + new Vector3(random.Range(-.25f, .25f), random.Range(.35f, .8f), random.Range(-.25f, .25f));
                        g.Tube(new[] { at, top }, new[] { .05f, .02f }, new Color(.20f, .38f, .36f), 5);
                    }
                }
            }
        }

        void BuildArches()
        {
            foreach (var arch in Layout.Arches)
            {
                var turn = Quaternion.Euler(0, arch.yaw, 0);
                var along = turn * Vector3.forward;
                var side = turn * Vector3.right;
                var g = Into(Batch.Limestone, arch.position);
                const int bays = 7, ribs = 11;
                var distant = g.BeginDistantShape();
                var precedingWall = new int[ribs];
                var inner = new Vector3[bays, ribs];
                var outer = new Vector3[bays, ribs];
                var pigment = new Color[bays, ribs];
                var lip = new Vector3[bays, ribs];
                float phase = arch.variant * 2.71f;
                var flora = new ReefRandom(BuiltSeed,ReefRandom.Combine(9395,arch.variant));
                for (int i = 0; i < bays; i++)
                {
                    float t = i / (bays - 1f), bulge = Mathf.Sin(t * Mathf.PI);
                    var centre = arch.position + along * ((2 * t - 1) * arch.size)
                        + side * (.65f * bulge * Mathf.Sin(phase + 4 * t));
                    float grade = OnMeshBed(new Vector2(centre.x, centre.z)).y;
                    for (int j = 0; j < ribs; j++)
                    {
                        float angle = j * Mathf.PI / (ribs - 1), cx = Mathf.Cos(angle), lift = Mathf.Max(0,Mathf.Sin(angle));
                        float joint = Mathf.Sin(j * 2.6f + t * 5 + phase);
                        var p = centre + side * (cx * arch.radius * (.59f + .09f * joint));
                        p.y = grade - 1.1f + (arch.height + .65f * joint) * lift;
                        inner[i,j] = p;
                        // Reconstruct the unexcavated crest above the tunnel. Outside the cut this
                        // skin goes back under the parent terrain, so it has no separate outer silhouette.
                        var shoulder = centre + side * (cx * arch.radius * 1.22f)
                            + along * ((2*t-1) * (.36f*cx + .22f*joint));
                        float nativeRock = Layout.RawHeight(shoulder.x,shoulder.z);
                        float cutBed = OnMeshBed(new Vector2(shoulder.x,shoulder.z)).y;
                        float crest = Mathf.Max(p.y + 1.05f, nativeRock - .72f);
                        shoulder.y = Mathf.Lerp(cutBed - 1.2f,crest,Mathf.SmoothStep(0,1,lift*1.35f));
                        var face = Vector3.Lerp(p,shoulder,.42f);
                        lip[i,j] = face + along*((2*t-1)*(.17f + .17f*Mathf.Sin(j*.74f+phase)));
                        outer[i,j] = shoulder;
                        if ((i==0 || i==bays-1) && (j==2 || j==4 || j==ribs-3))
                            DressStoneLip(shoulder,p,Mathf.Min(2.7f,arch.height*.32f),ref flora);
                        var localRock = SurfacePigment(shoulder);
                        pigment[i,j] = Color.Lerp(localRock, localRock * (.77f+.16f*Mathf.Sin(phase+angle*2.7f+t)),lift);
                        if (j == 0) continue;
                        var tone = Color.Lerp(pigment[i,j],StoneLow,.28f + .14f * Mathf.Sin(j * 1.6f + phase + t * 2));
                        if (i > 0)
                        {
                            int wall = g.VertexCount;
                            Flat(g, inner[i,j-1],inner[i,j],inner[i-1,j],inner[i-1,j-1],tone * .62f);
                            int q = g.Add(outer[i-1,j-1],pigment[i-1,j-1]);
                            g.Add(outer[i-1,j],pigment[i-1,j]); g.Add(shoulder,pigment[i,j]); g.Add(outer[i,j-1],pigment[i,j-1]);
                            g.Quad(q,q+1,q+2,q+3);
                            // Join pairs of longitudinal bays at distance. All eleven
                            // ribs across the opening, including its crown, are retained.
                            if ((i & 1) != 0)
                                precedingWall[j] = wall;
                            else
                            {
                                int previous = precedingWall[j];
                                DistantQuad(distant, wall, wall+1, previous+2, previous+3);
                                int previousRoof = previous+4;
                                DistantQuad(distant, previousRoof, previousRoof+1, q+2, q+3);
                            }
                        }
                        int rim = g.VertexCount;
                        if (i == 0)
                        {
                            Flat(g, inner[i,j-1],inner[i,j],lip[i,j],lip[i,j-1],tone);
                            Flat(g, lip[i,j-1],lip[i,j],outer[i,j],outer[i,j-1],tone * 1.08f);
                        }
                        else if (i == bays-1)
                        {
                            Flat(g, outer[i,j-1],outer[i,j],lip[i,j],lip[i,j-1],tone * 1.08f);
                            Flat(g, lip[i,j-1],lip[i,j],inner[i,j],inner[i,j-1],tone);
                        }
                        if (i == 0 || i == bays-1)
                        {
                            DistantQuad(distant, rim, rim+1, rim+2, rim+3);
                            DistantQuad(distant, rim+4, rim+5, rim+6, rim+7);
                        }
                    }
                }
                g.EndDistantShape();
            }
        }

        void DressStoneLip(Vector3 roof, Vector3 underside, float reach, ref ReefRandom random)
        {
            var g=Into(Batch.Growth,roof);
            var flow=Layout.Current(new Vector2(roof.x,roof.z));
            var drift=new Vector3(flow.x,0,flow.y);
            g.Kelp(roof,random.Range(.55f,1.35f),Mathf.Atan2(flow.x,flow.y),AlgaeLow[0],AlgaeHigh[0]);
            if (random.Chance(.42f)) Sponge(g,roof,random.Range(.48f,1.05f),new Color(.38f,.19f,.22f));
            var span=Vector3.Cross(Vector3.up,drift);
            for (int j=0;j<4;j++)
            {
                var anchor=underside+span*random.Range(-.34f,.34f);
                float length=reach*random.Range(.39f,1f);
                var bend=anchor+(Vector3.down*.6f+drift*.18f)*length;
                var tip=anchor+(Vector3.down*.89f+drift*.51f)*length;
                float width=random.Range(.075f,.15f);
                int v=g.Add(anchor,new Color(.18f,.18f,.12f));
                g.Add(bend-span*width,AlgaeLow[0]); g.Add(bend+span*width,AlgaeHigh[0]);
                g.Add(tip,new Color(.41f,.34f,.16f)); g.Face(v,v+1,v+2); g.Face(v+1,v+3,v+2);
            }
        }

        void BuildCaves()
        {
            for (int i=0;i<Layout.CaveRoutes.Count;i++)
            {
                var route=Layout.CaveRoutes[i];
                var random=new ReefRandom(BuiltSeed,ReefRandom.Combine(9401,i));
                const int ribs=13;
                int rows=(route.floor.Length-1)*3+1;
                var inner=new Vector3[rows,ribs];
                var outer=new Vector3[rows,ribs];
                var rock=Into(Batch.Limestone,route.floor[2]);
                Vector3 previousBank=default, previousLip=default, previousSkirt=default;
                for (int row=0;row<rows;row++)
                {
                    int segment=Mathf.Min(row/3,route.floor.Length-2);
                    float t=(row-3*segment)/3f;
                    var centre=Vector3.Lerp(route.floor[segment],route.floor[segment+1],t);
                    var before=route.floor[Mathf.Max(0,segment-1)];
                    var after=route.floor[Mathf.Min(segment+2,route.floor.Length-1)];
                    var axis=Vector3.Lerp((route.floor[segment+1]-before).normalized,(after-route.floor[segment]).normalized,t);
                    var side=Vector3.Cross(Vector3.up,axis).normalized;
                    float width=Mathf.Lerp(route.widths[segment],route.widths[segment+1],t);
                    float height=Mathf.Lerp(route.heights[segment],route.heights[segment+1],t);
                    centre.y=OnMeshBed(new Vector2(centre.x,centre.z)).y;
                    for (int j=0;j<ribs;j++)
                    {
                        float angle=j*Mathf.PI/(ribs-1), lift=Mathf.Sin(angle), across=Mathf.Cos(angle);
                        float lamination=.32f*Mathf.Sin(3.2f*j+row*.43f+i)+.22f*Mathf.Cos(2.4f*j-row*.41f);
                        var rockFace=centre+side*((width+lamination)*across);
                        rockFace.y+=-.8f+(height+lamination)*lift;
                        inner[row,j]=rockFace;
                        // The fissure station is approached through a projecting bed of limestone.
                        // Taper its two buttresses into the surrounding rock behind the mouth.
                        float buttress=route.leadsToStation ? Mathf.SmoothStep(1,0,row/5f) : 0;
                        var shoulder=centre+side*((width+3.1f+buttress*(3.6f+1.1f*across))*across);
                        float ground=OnMeshBed(new Vector2(shoulder.x,shoulder.z)).y;
                        float crest=Mathf.Max(rockFace.y+1.5f+buttress*(1.9f+.9f*across)+.31f*lamination,Layout.RawHeight(shoulder.x,shoulder.z)-.8f);
                        shoulder.y=Mathf.Lerp(ground-1.6f,crest,Mathf.SmoothStep(0,1,lift*1.65f));
                        outer[row,j]=shoulder;
                        if (j==0) continue;
                        var tone=Color.Lerp(StoneLow,StoneHigh,.4f+.21f*lamination);
                        if (row>0)
                        {
                            Flat(rock,inner[row-1,j-1],inner[row,j-1],rockFace,inner[row-1,j],tone*.68f);
                            Flat(rock,outer[row-1,j-1],outer[row-1,j],shoulder,outer[row,j-1],SurfacePigment(shoulder)*.94f);
                        }
                        if(row==0) Flat(rock,inner[row,j-1],inner[row,j],shoulder,outer[row,j-1],tone);
                        if(row==rows-1) Flat(rock,outer[row,j-1],shoulder,inner[row,j],inner[row,j-1],tone);
                        if((row==0 || row==rows-1) && (j==2 || j==4 || j==10))
                            DressStoneLip(shoulder,rockFace,Mathf.Min(height*.32f,2),ref random);
                    }
                    if (route.splitLevel && row>=4 && row<=12)
                    {
                        // A suspended ledge against one wall splits the chamber vertically.
                        // Both the central channel and the gap above the shelf stay swimmable.
                        float swell=Mathf.Sin(Mathf.PI*(row-4)/8f);
                        var lip=centre+side*(width*(.94f-.72f*swell))+
                            Vector3.up*(height*(.45f+.07f*swell)+.13f*Mathf.Sin(row+i));
                        var bank=centre+side*(width*1.14f)+Vector3.up*(height*.44f);
                        var skirt=lip+side*(.22f+.57f*swell)-Vector3.up*(.19f+.74f*swell);
                        if (row>4)
                        {
                            Flat(rock,previousLip,lip,bank,previousBank,StoneHigh);
                            Flat(rock,previousBank-Vector3.up*.71f,bank-Vector3.up*.71f,skirt,previousSkirt,StoneLow);
                            Flat(rock,lip,previousLip,previousSkirt,skirt,StoneLow);
                        }
                        if(row==4 || row==12) Flat(rock,lip,skirt,bank-Vector3.up*.71f,bank,StoneHigh*.8f);
                        if(row==6 || row==9) DressStoneLip(Vector3.Lerp(lip,bank,.26f),skirt,1.3f,ref random);
                        previousLip=lip; previousBank=bank; previousSkirt=skirt;
                    }
                    if(row%4==2)
                    {
                        int rib=row%8==2?2:ribs-3;
                        var anchor=inner[row,rib];
                        var glow=Into(Batch.Glow,anchor);
                        for (int n=0;n<3;n++)
                        {
                            var at=Vector3.Lerp(anchor,inner[row,rib+1],n*.15f);
                            glow.Tube(new[]{at,at+Vector3.down*(.17f+n*.07f)},new[]{.064f,.021f},new Color(.19f,.60f,.62f),5);
                        }
                    }
                }
            }
        }

        static readonly Color Bone = new(.36f, .35f, .29f);

        void BuildBones()
        {
            for (int b = 0; b < Layout.BoneGardens.Count; b++)
            {
                var garden = Layout.BoneGardens[b];
                var random = new ReefRandom(BuiltSeed, ReefRandom.Combine(9501, b));
                var dir = Quaternion.Euler(0, garden.yaw, 0) * Vector3.forward;
                var side = Vector3.Cross(Vector3.up, dir);
                float length = garden.radius * 1.8f;
                var tail = garden.position - dir * length * .5f;
                var g = Into(Batch.Arch, garden.position);
                int vertebrae = Mathf.RoundToInt(length / .85f);
                for (int i = 0; i < vertebrae; i++)
                {
                    float t = i / (vertebrae - 1f);
                    var flat = new Vector2(tail.x, tail.z) + new Vector2(dir.x, dir.z) * (t * length) + new Vector2(side.x, side.z) * Mathf.Sin(t * 3.1f) * 1.2f;
                    var at = OnMeshBed(flat, .35f + Mathf.Sin(t * Mathf.PI) * .5f);
                    float size = Mathf.Lerp(.35f, .8f, Mathf.Sin(t * Mathf.PI));
                    Box(g, at, new Vector3(size * 1.4f, size, size * .7f), Quaternion.LookRotation(dir) * Quaternion.Euler(random.Range(-8, 8), 0, random.Range(-12, 12)), Bone * random.Range(.8f, 1.05f));
                    if (t > .25f && t < .8f && i % 2 == 0)
                    {
                        float rib = Mathf.Lerp(1.6f, 3.4f, Mathf.Sin((t - .25f) / .55f * Mathf.PI));
                        for (int s = -1; s <= 1; s += 2)
                        {
                            var o = side * s;
                            var path = new[] { at, at + o * rib * .45f + Vector3.up * rib * .55f, at + o * rib * .9f + Vector3.up * rib * .35f, at + o * rib * 1.05f - Vector3.up * (.5f + at.y - Layout.Height(at.x, at.z)) };
                            g.Tube(path, new[] { .16f, .13f, .1f, .07f }, Bone * random.Range(.85f, 1.05f), 5);
                        }
                    }
                }
                var head = OnMeshBed(new Vector2(tail.x, tail.z) + new Vector2(dir.x, dir.z) * (length + 1.6f), -.2f);
                RockHeap(g, head, 1.4f, 1.1f, Bone * .9f, ref random);
            }
        }

        // ---- Kelp forests -------------------------------------------------------------------

        // A broken current lane with a diverging finger. Along and across are in metres.
        static float KelpCover(float along, float across, float length, float width, int seed)
        {
            float t = along / length;
            if (Mathf.Abs(t) >= 1) return 0;
            float bend = (ReefNoise.Value(along * .065f, .4f, seed) - .5f) * width * 1.5f;
            float spread = width * (.32f + .38f * ReefNoise.Value(along * .09f, 4, seed));
            float spine = Mathf.Abs(across - bend) / spread;
            float spur = Mathf.Abs(across - bend - width * (t + .45f) * 1.18f) / (spread * .49f);
            float d = t > -.45f && t < .65f ? Mathf.Min(spine, spur) : spine;
            float fringe = ReefNoise.Value(along * .19f, across * .22f, seed + 3);
            return Mathf.Clamp01((1 - d + (fringe - .5f) * .65f) * 1.6f)
                * Mathf.SmoothStep(0, 1, (1 - Mathf.Abs(t)) * 4);
        }

        IEnumerable<object> BuildKelp(Transform parent)
        {
            var life = GetComponent<NereidWaterLife>();
            var material = life ? life.KelpMaterial : null;
            if (!material) yield break;
            const float groveCell = 14f;
            var cells = new Dictionary<Vector2Int, (ReefGeometry geometry, List<Vector3> midribs, List<int> distant, Vector3 centre)>();
            float density = tuning.kelpDensity, spacing = 1 / Mathf.Sqrt(density);

            (ReefGeometry geometry, List<Vector3> midribs, List<int> distant, Vector3 centre) GroveCell(Vector2 p)
            {
                var key = new Vector2Int(Mathf.FloorToInt(p.x / groveCell), Mathf.FloorToInt(p.y / groveCell));
                if (!cells.TryGetValue(key, out var cell))
                {
                    var c = new Vector2((key.x + .5f) * groveCell, (key.y + .5f) * groveCell);
                    cell = (new ReefGeometry(), new List<Vector3>(), new List<int>(), OnMeshBed(c));
                    cells[key] = cell;
                }
                return cell;
            }

            void Holdfast(Vector2 p, float height, ref ReefRandom random, float bladeWidth = 1f)
            {
                var cell = GroveCell(p);
                var root = OnMeshBed(p, -.05f) - cell.centre;
                float angle = random.Range(0, 6.283f), warm = random.Value();
                var current=Layout.Current(p);
                var drift=new Vector3(current.x,0,current.y);
                int blades = random.Between(2, 4);
                for (int j = 0; j < blades; j++)
                    KelpBlade(cell.geometry, cell.midribs, cell.distant, root, height * (j == 0 ? 1 : random.Range(.63f, .91f)), angle + j * 2.1f, drift, warm, ref random, bladeWidth);
            }

            for (int f = 0; f < Layout.KelpForests.Count; f++)
            {
                yield return null;
                var forest = Layout.KelpForests[f];
                var random = new ReefRandom(BuiltSeed, ReefRandom.Combine(9601, f));
                var rotation = Quaternion.Euler(0, forest.yaw, 0);
                float a = forest.radius, b = forest.radius * forest.size;
                float channel = random.Range(-b * .4f, b * .4f);
                int nu = Mathf.CeilToInt(a / spacing), nv = Mathf.CeilToInt(b * 1.6f / spacing);
                for (int i = -nu; i <= nu; i++)
                for (int j = -nv; j <= nv; j++)
                {
                    float u = (i + random.Range(-.4f, .4f)) * spacing, v = (j + random.Range(-.4f, .4f)) * spacing;
                    float cover = KelpCover(u, v, a, b, BuiltSeed + f);
                    if (!random.Chance(cover)) continue;
                    // A winding swim channel runs the length of the stand.
                    float bankDistance = Mathf.Abs(v - channel - Mathf.Sin(u * .15f) * 2.1f);
                    float halfChannel = Mathf.Min(b * .36f, 3.2f);
                    if (bankDistance < halfChannel) continue;
                    var offset = rotation * new Vector3(v, 0, u);
                    var p = new Vector2(forest.position.x + offset.x, forest.position.z + offset.z);
                    if (Layout.Scour(p)>.84f || Layout.InPassage(p,.9f)) continue;
                    if (InDungeon(p, -1) || InCave(p) || Layout.PlateauDistance(p.x, p.y) < 1.05f || ReefLayout.HullDistance(p) < 18) continue;
                    float centre = cover * Mathf.Lerp(.27f, 1f, Mathf.InverseLerp(halfChannel, halfChannel + 3.5f, bankDistance));
                    Holdfast(p, Mathf.Lerp(tuning.forestBladeHeight.x, tuning.forestBladeHeight.y, centre * .7f + random.Value() * .3f), ref random);
                }
            }
            // Giant kelp: stalks that climb twenty to thirty metres, with an understory at their feet.
            for (int f = 0; f < Layout.GiantKelp.Count; f++)
            {
                yield return null;
                var forest = Layout.GiantKelp[f];
                var random = new ReefRandom(BuiltSeed, ReefRandom.Combine(9603, f));
                var rotation = Quaternion.Euler(0, forest.yaw, 0);
                float a = forest.radius, b = forest.radius * forest.size;
                const float stalkSpacing = 4.65f;
                int nu = Mathf.CeilToInt(a / stalkSpacing), nv = Mathf.CeilToInt(b * 1.6f / stalkSpacing);
                for (int i = -nu; i <= nu; i++)
                for (int j = -nv; j <= nv; j++)
                {
                    float u = (i + random.Range(-.45f, .45f)) * stalkSpacing, v = (j + random.Range(-.45f, .45f)) * stalkSpacing;
                    float cover = KelpCover(u, v, a, b, BuiltSeed - 183 + f);
                    if (!random.Chance(cover)) continue;
                    // This axis runs with the local current. Gather the holdfasts onto the
                    // two banks of the scour instead of thinning out the whole forest.
                    float lane = b * .19f * Mathf.Sin(u * .13f + forest.yaw * Mathf.Deg2Rad);
                    float bank = v - lane;
                    float halfLane = 4.05f + .7f * Mathf.Cos(u * .18f);
                    v += Mathf.Sign(bank) * halfLane * Mathf.Exp(-Mathf.Abs(bank) / (b * .72f));
                    var offset = rotation * new Vector3(v, 0, u);
                    var p = new Vector2(forest.position.x + offset.x, forest.position.z + offset.z);
                    if (Layout.Scour(p)>.84f || Layout.InPassage(p,1.4f)) continue;
                    if (InDungeon(p, -1) || InCave(p) || Layout.PlateauDistance(p.x, p.y) < 1.05f || ReefLayout.HullDistance(p) < 18) continue;
                    var cell = GroveCell(p);
                    float height = forest.height * Mathf.Lerp(.62f, 1.05f, cover) * random.Range(.82f, 1.08f);
                    height *= Mathf.Lerp(.79f, 1.04f, Mathf.InverseLerp(-b * .34f, b * .46f, bank));
                    var flow=Layout.Current(p);
                    GiantStipe(cell.geometry, cell.midribs, cell.distant, OnMeshBed(p, -.05f) - cell.centre, height, Mathf.Atan2(flow.y,flow.x), ref random);
                    if (random.Chance(.36f)) Holdfast(p + random.InCircle(1.2f), random.Range(3f, 6f), ref random);
                }
            }

            // Giant ribbon kelp grows at the outer toes of the rocky berth shoulders.
            // Two interrupted groups flank each outcrop, leaving the working water between them open.
            foreach (var reef in Layout.BerthShoulders)
            {
                var centre = new Vector2(reef.position.x, reef.position.z);
                float turn = reef.yaw * Mathf.Deg2Rad;
                var along = new Vector2(Mathf.Sin(turn), Mathf.Cos(turn));
                var outward = new Vector2(along.y, -along.x) * Mathf.Sign(centre.x * along.y);
                var random = new ReefRandom(BuiltSeed, ReefRandom.Combine(19312, reef.variant));
                for (int end = -1; end <= 1; end += 2)
                {
                    var fringe = centre + along * (end * reef.radius * random.Range(1.7f, 2.5f))
                        + outward * (reef.size * random.Range(1.05f, 1.65f));
                    for (int tuft = 0; tuft < 3; tuft++)
                    {
                        var p = fringe + along * (end * tuft * 2.5f) + random.InCircle(1.3f);
                        if (Layout.AtCargoBerth(p, 4f) || Layout.InPassage(p, 2f)
                            || ReefLayout.HullDistance(p) < 11f || InDungeon(p, 1f) || InCave(p)) continue;
                        var bed = OnMeshBed(p);
                        float canopy = tuning.berthKelpHeight * random.Range(.83f, 1.12f);
                        float height = Mathf.Min(canopy, -5f - bed.y) * (1f - .29f * tuft);
                        if (height >= 2.4f) Holdfast(p, height, ref random, 1.65f);
                    }
                }
            }

            // A broken bank of kelp frames the sunlit coral from below. Keep the centre
            // and the long approach open; the two flanks rise to different heights.
            foreach (var reef in Layout.CoralReefs)
            {
                if (!Layout.IsSunlitGarden(reef)) continue;
                var centre = new Vector2(reef.position.x,reef.position.z);
                var random = new ReefRandom(BuiltSeed,ReefRandom.Combine(9657,Mathf.RoundToInt(centre.x*17+centre.y)));
                var sun = new Vector2(-.49f,-.21f).normalized;
                var side = new Vector2(-sun.y,sun.x);
                for (int j = 0; j < 10; j++)
                {
                    float arc = Mathf.Lerp(-1.35f,1.56f,j/9f) + random.Range(-.08f,.08f);
                    if (Mathf.Abs(arc-.30f)<.32f) continue;
                    var p = centre + (sun*Mathf.Cos(arc) + side*Mathf.Sin(arc)) *
                        (reef.radius*random.Range(.97f,1.22f)+1.2f) + random.InCircle(.8f);
                    if (InDungeon(p,0) || InCave(p) || Layout.Scour(p)>.84f || Layout.PlateauDistance(p.x,p.y)<1.07f || ReefLayout.HullDistance(p)<20) continue;
                    var cell = GroveCell(p);
                    var flow = Layout.Current(p);
                    float height = random.Range(.69f,1.05f)*Mathf.Lerp(tuning.forestBladeHeight.x,tuning.forestBladeHeight.y,j/9f);
                    GiantStipe(cell.geometry,cell.midribs,cell.distant,OnMeshBed(p,-.08f)-cell.centre,height,Mathf.Atan2(flow.y,flow.x),ref random);
                    Holdfast(p,height*.4f,ref random);
                }
            }

            // Single plants stand wherever the bed favours kelp.
            var scatter = new ReefRandom(BuiltSeed, 9602);
            for (int k = 0; k < 260; k++)
            {
                var p = scatter.InCircle(tuning.layout.radius - 6);
                if (StonyBank(p, Layout.Scour(p)) < .52f || Layout.InPassage(p, 2f) || Layout.KelpMask(p.x, p.y) < .35f || InDungeon(p, -2) || InCave(p) || Layout.PlateauDistance(p.x, p.y) < 1.1f || ReefLayout.HullDistance(p) < 20) continue;
                Holdfast(p, scatter.Range(3.5f, 8f), ref scatter);
            }

            var bendPad = life.Tuning ? 2 * (life.Tuning.bendMetres + .5f) : 3;
            foreach (var entry in cells)
            {
                yield return null;
                var cell = entry.Value;
                if (cell.geometry.VertexCount == 0) continue;
                var mesh = cell.geometry.Mesh("Generated laminaria");
                mesh.SetUVs(1, cell.midribs);
                mesh.lodCount = 2;
                mesh.SetIndices(cell.distant, MeshTopology.Triangles, 0, 1, false, 0);
                var bounds = mesh.bounds;
                bounds.Expand(bendPad);
                mesh.bounds = bounds;
                owned.Add(mesh);
                var grove = new GameObject("Laminaria " + entry.Key.x + "," + entry.Key.y);
                grove.transform.SetParent(parent, false);
                grove.transform.position = cell.centre;
                grove.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = grove.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.enabled = false;
                groves.Add(renderer);
                // Predators look for these patches; the squid uses the fronds as cover.
                var cover = new GameObject("Kelp cover");
                cover.transform.SetParent(grove.transform, false);
                cover.transform.position = cell.centre + Vector3.up * 1.25f;
                cover.AddComponent<OceanVegetation>().depth = 1;
            }
        }

        // One stalk of giant kelp: a narrow stipe rising to the canopy, blades on alternate sides and
        // gas floats at their bases. Vertex alpha carries the bend weight along the whole stalk.
        static void GiantStipe(ReefGeometry g, List<Vector3> midribs, List<int> distant, Vector3 root, float height, float current, ref ReefRandom random)
        {
            float lean = current + random.Range(-.46f, .46f);
            var flow = new Vector3(Mathf.Cos(lean), 0, Mathf.Sin(lean));
            var lateral = Vector3.Cross(Vector3.up, flow);
            var drift = flow * (height * random.Range(.23f, .41f));
            float sway = random.Range(0, 6.283f);
            Vector3 Point(float h) => root + Vector3.up * (height * (h - .11f*h*h*h)) + drift * (h*h*h) +
                lateral * (height * .072f * Mathf.Sin(h * 6 + sway) * Mathf.Sin(h * Mathf.PI));
            var stalk = new Color(.084f, .112f, .071f);
            int stalkStart = g.VertexCount;
            const int segments = 22;
            for (int row = 0; row <= segments; row++)
            {
                float h = row / (float)segments;
                var mid = Point(h);
                var tangent = (Point(Mathf.Min(1, h + .02f)) - Point(Mathf.Max(0, h - .02f))).normalized;
                var across = Vector3.Cross(tangent, Vector3.forward).normalized;
                var other = Vector3.Cross(tangent, across);
                float radius = Mathf.Lerp(.17f, .065f,h) + .25f * Mathf.Exp(-h * 42);
                var col = Color.Lerp(stalk * .66f, stalk, h); col.a = h;
                int first = g.VertexCount;
                for (int j = 0; j < 5; j++)
                {
                    float theta = j * Mathf.PI * .4f;
                    g.Add(mid + radius * (across * Mathf.Cos(theta) + other * Mathf.Sin(theta)), col);
                    midribs.Add(mid);
                }
                if (row > 0)
                    for (int j = 0; j < 5; j++)
                        g.Quad(first-5+j, first-5+(j+1)%5, first+(j+1)%5, first+j);
            }
            for (int row = 0; row < segments; row += 4)
            {
                int lower = stalkStart + row*5, upper = stalkStart + Mathf.Min(row+4,segments)*5;
                for (int side = 0; side < 5; side++)
                {
                    int next = (side+1)%5;
                    DistantQuad(distant,lower+side,lower+next,upper+next,upper+side);
                }
            }
            int blades = Mathf.Clamp(Mathf.RoundToInt(height / 1.45f), 10, 25);
            var leaf = Color.Lerp(new Color(.083f, .201f, .137f), new Color(.175f, .220f, .118f), random.Value());
            for (int k = 0; k < blades; k++)
            {
                float fraction = (k + random.Range(.1f, .9f)) / blades;
                float h = Mathf.Lerp(.19f, .97f, 1 - Mathf.Pow(1 - fraction, 1.35f));
                var at = Point(h);
                float yaw = lean + k * 2.39996f + random.Range(-.38f,.38f);
                var outward = new Vector3(Mathf.Cos(yaw), 0, Mathf.Sin(yaw));
                float length = random.Range(3.8f, 6.7f) * Mathf.Lerp(.66f,1.10f,Mathf.Sin(h*Mathf.PI*.79f));
                // The gas float: a small bead where the blade meets the stalk.
                var floatTone = new Color(.21f, .225f, .13f); floatTone.a = h;
                int f0 = g.Add(at + outward * .05f + Vector3.up * .12f, floatTone);
                int f1 = g.Add(at + outward * .22f, floatTone * 1.2f);
                int f2 = g.Add(at + outward * .05f - Vector3.up * .12f, floatTone);
                int f3 = g.Add(at + Vector3.Cross(outward, Vector3.up) * .12f + outward * .1f, floatTone);
                g.Face(f0, f1, f3); g.Face(f1, f2, f3); g.Face(f2, f0, f3);
                for (int i = 0; i < 4; i++) midribs.Add(at);
                const int rows = 8;
                var cross = Vector3.Cross(Vector3.up, outward);
                float ripple = random.Range(0, 6.283f);
                Vector3 BladePoint(float t) => at + outward * (.16f + length * .35f * t)
                    + flow * (length * (.21f * t + .53f * t*t))
                    + Vector3.up * (length * (.60f * t - (.67f + .09f * Mathf.Cos(ripple)) * t*t))
                    + cross * (.27f * Mathf.Sin(5*t + ripple) * t);
                int bladeStart = g.VertexCount;
                for (int r = 0; r <= rows; r++)
                {
                    float t = r / (float)rows;
                    var mid = BladePoint(t);
                    float width = (.47f + .055f * Mathf.Sin(t * 9 + ripple)) * Mathf.Sin(Mathf.PI * (.06f + .94f * t)) + .025f;
                    var col = Color.Lerp(leaf * .6f, leaf, t); col.a = Mathf.Min(1, h + .08f * t);
                    var folded = Quaternion.AngleAxis(44 * Mathf.Sin(yaw + t * 5), outward) * cross;
                    float cup = width * (.24f + .13f * Mathf.Sin(yaw + t * 7));
                    int a = g.Add(mid - folded * width, col);
                    var rib = Color.Lerp(col, leaf, .32f); rib.a = col.a;
                    g.Add(mid + Vector3.up * cup, rib);
                    g.Add(mid + folded * width * (.91f + .11f * Mathf.Sin(t * 9 + yaw)), col);
                    for (int i = 0; i < 3; i++) midribs.Add(mid);
                    if (r == 0) continue;
                    g.Quad(a - 3, a, a + 1, a - 2);
                    g.Quad(a - 2, a + 1, a + 2, a - 1);
                }
                DistantBlade(distant,bladeStart,rows);
                // Young blades follow the same flow from unevenly spaced nodes. In silhouette
                // a mature stipe reads as a streaming ribbon, with no tiers of horizontal boughs.
                for (int blade = 0; blade < 2; blade++)
                {
                    float t = .16f + blade*.28f + .07f*Mathf.Sin(yaw);
                    var mid = BladePoint(t);
                    float scale = length * (.31f + .07f*Mathf.Sin(ripple+blade));
                    var dir = (cross*(blade == 0 ? -.67f : .67f) + outward*.28f + flow).normalized;
                    var span = Vector3.Cross(Vector3.up,dir)*scale*.11f;
                    var ridge = mid + (dir*.46f + Vector3.up*.22f)*scale;
                    var end = mid + (dir*.68f + flow*.32f - Vector3.up*.25f)*scale;
                    var tint = leaf * (.63f+.24f*h); tint.a = h;
                    int v = g.Add(mid,tint);
                    g.Add(ridge-span,tint); g.Add(ridge+Vector3.up*scale*.075f,tint);
                    g.Add(ridge+span,tint); g.Add(end,tint);
                    midribs.Add(mid); midribs.Add(ridge); midribs.Add(ridge); midribs.Add(ridge); midribs.Add(end);
                    g.Face(v,v+1,v+2); g.Face(v,v+2,v+3);
                    g.Face(v+1,v+4,v+2); g.Face(v+2,v+4,v+3);
                    if (blade == 0) DistantQuad(distant,v,v+1,v+4,v+3);
                }
            }
            // Terminal blades unfurl at different levels. Their bases lift under buoyancy
            // and then furl downstream, leaving windows through the canopy.
            for (int k = 0; k < 4; k++)
            {
                float yaw = lean + (k - 1.5f)*.34f + random.Range(-.3f, .3f);
                var outward = new Vector3(Mathf.Cos(yaw), 0, Mathf.Sin(yaw));
                var cross = Vector3.Cross(Vector3.up, outward);
                const int rows = 6;
                float length = random.Range(4.5f, 7.5f) * Mathf.Lerp(.65f,1f,Mathf.InverseLerp(8,26,height));
                float h = 1f - .038f*k;
                var crown = Point(h);
                int bladeStart = g.VertexCount;
                for (int r = 0; r <= rows; r++)
                {
                    float t = r / (float)rows;
                    var mid = crown + length * (outward * (.58f*t) + flow * (.41f*t*t) +
                        Vector3.up * ((.81f - .12f*k)*t - .85f*t*t) +
                        cross * (.08f*t*Mathf.Sin(t*5+sway+k)));
                    float width = (.61f + .11f*Mathf.Sin(12*t+sway)) * Mathf.Sin(Mathf.PI*t) + .025f;
                    var col = Color.Lerp(leaf,new Color(.215f,.265f,.17f),.2f*t); col.a = Mathf.Lerp(h,1,t);
                    var folded = Quaternion.AngleAxis(44 * Mathf.Sin(yaw + t * 5), outward) * cross;
                    float cup = width * (.24f + .13f * Mathf.Sin(yaw + t * 7));
                    int a = g.Add(mid - folded * width, col);
                    var rib = Color.Lerp(col, leaf, .32f); rib.a = col.a;
                    g.Add(mid + Vector3.up * cup, rib);
                    g.Add(mid + folded * width * (.91f + .11f * Mathf.Sin(t * 9 + yaw)), col);
                    for (int i = 0; i < 3; i++) midribs.Add(mid);
                    if (r == 0) continue;
                    g.Quad(a - 3, a, a + 1, a - 2);
                    g.Quad(a - 2, a + 1, a + 2, a - 1);
                }
                DistantBlade(distant,bladeStart,rows);
            }
        }

        static void KelpBlade(ReefGeometry g, List<Vector3> midribs, List<int> distant, Vector3 root, float height, float angle, Vector3 current, float warm, ref ReefRandom random, float bladeWidth = 1f)
        {
            var heading = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            float wide = Mathf.Clamp(height * random.Range(.035f, .064f), .22f, .86f) * bladeWidth;
            var shade = Color.Lerp(new Color(.068f, .172f, .117f), new Color(.150f, .192f, .103f), warm);
            int bladeStart = g.VertexCount;
            const int segments = 12;
            for (int row = 0; row <= segments; row++)
            {
                float h = row / (float)segments;
                float blade = Mathf.SmoothStep(0, 1, (h - .12f) * 5);
                float shoulder = Mathf.Sin(h * Mathf.PI) * (1 + .09f * Mathf.Sin(h * 12 + angle));
                float breadth = wide * (.037f + blade * shoulder);
                var across = Quaternion.AngleAxis(46 * Mathf.Sin(6 * h + angle), Vector3.up) * Vector3.Cross(Vector3.up, heading);
                var mid = root + Vector3.up * height * (h - .14f * h * h * h) + height*(heading*(.07f*h+.15f*h*h)+current*(.25f*h*h*h));
                mid += across * (height * .078f * Mathf.Sin(h * 8 + angle) * h);
                var col = Color.Lerp(shade * .49f, shade, Mathf.SmoothStep(0f,1f,h));
                col.a = h;
                var rib = col; rib.r *= 1.12f; rib.g *= 1.09f;
                float ripple = .12f * breadth * Mathf.Sin(h * 9 + angle);
                int a = g.Add(mid - across * breadth + heading * ripple, col);
                g.Add(mid + heading * breadth * .27f, rib);
                g.Add(mid + across * breadth * (1 + .12f * Mathf.Sin(h * 7 + angle)) - heading * ripple, col);
                for (int i = 0; i < 3; i++) midribs.Add(mid);
                if (row == 0) continue;
                g.Quad(a - 3, a, a + 1, a - 2);
                g.Quad(a - 2, a + 1, a + 2, a - 1);
            }
            DistantBlade(distant,bladeStart,segments);
        }

        // Reuse the near mesh's actual edge vertices (and their animated midribs).
        // Skipping a few rows changes tessellation without changing the plants in a stand.
        static void DistantBlade(List<int> indices, int start, int rows)
        {
            for (int row = 0; row < rows; row += 3)
            {
                int a = start + row*3, b = start + Mathf.Min(row+3,rows)*3;
                DistantQuad(indices,a,b,b+2,a+2);
            }
        }

        static void DistantQuad(List<int> indices, int a, int b, int c, int d)
        {
            indices.Add(a); indices.Add(b); indices.Add(c);
            indices.Add(a); indices.Add(c); indices.Add(d);
        }
    }
}
