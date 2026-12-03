using System.Collections.Generic;
using Raid.World;
using UnityEngine;

namespace Raid.Nereid
{
    public sealed partial class ProceduralReef
    {
        // ---- Towers -----------------------------------------------------------------------

        void BuildTowers()
        {
            for (int towerIndex = 0; towerIndex < Layout.Towers.Count; towerIndex++)
            {
                var tower = Layout.Towers[towerIndex];
                var random = new ReefRandom(BuiltSeed, ReefRandom.Combine(9801, towerIndex));
                var g = Into(Batch.Rock, tower.position);
                float height = tower.height, radius = tower.radius;
                // A continuous broken fin with a dipping seam. Every toe intersects its local
                // terrain triangle, including the downhill side of a steep canyon.
                var foot = OnMeshBed(new Vector2(tower.position.x,tower.position.z),-.26f);
                var turn = Quaternion.Euler(0,tower.yaw + random.Range(-14f,14f),0);
                var lean = turn*new Vector3(random.Range(.11f,.24f),0,random.Range(-.08f,.08f));
                var tone = Color.Lerp(StoneLow,StoneHigh,random.Range(.5f,.87f));
                const int facets=9, levels=7;
                float[] heights = {0,.16f,.34f,.43f,.63f,.83f,1f};
                float[] widths = {1.38f,1.05f,.85f,.88f,.70f,.47f,.18f};
                var rings = new Vector3[levels,facets];
                var edges = new float[facets];
                for(int j=0;j<facets;j++) edges[j]=random.Range(.79f,1.16f);
                for(int k=0;k<levels;k++)
                for(int j=0;j<facets;j++)
                {
                    float t=heights[k], theta=j*Mathf.PI*2/facets;
                    var xy=turn*new Vector3(Mathf.Cos(theta)*1.18f,0,Mathf.Sin(theta)*.62f);
                    var pos=foot+xy*(radius*widths[k]*edges[j])+lean*height*t*t;
                    float bed=OnMeshBed(new Vector2(pos.x,pos.z)).y;
                    pos.y=k==0?bed-1.2f:Mathf.Lerp(foot.y,foot.y+height,t)+radius*.25f*Mathf.Cos(theta+.63f)*t;
                    rings[k,j]=pos;
                }
                BuryRockRing(rings, facets);
                var distant = g.BeginDistantShape();
                for(int j=0;j<facets;j++)
                {
                    int next=(j+1)%facets;
                    int firstBand = g.VertexCount;
                    for(int k=1;k<levels;k++)
                    {
                        int band = g.VertexCount;
                        Flat(g,rings[k-1,j],rings[k,j],rings[k,next],rings[k-1,next],
                            tone*Mathf.Lerp(.70f,1.07f,heights[k])*(k==3?.76f:1f));
                        // Keep the entire footprint, every angular facet, the middle
                        // shoulder and the uneven summit. Only vertical bands merge.
                        if (k == 1 || k == 3 || k == levels-1)
                        {
                            DistantQuad(distant, firstBand, band+1, band+2, firstBand+3);
                            firstBand = g.VertexCount;
                        }
                    }
                    if(j>0 && j<facets-1)
                    {
                        int n=g.Add(rings[levels-1,0],tone);g.Add(rings[levels-1,next],tone);g.Add(rings[levels-1,j],tone);
                        g.Face(n,n+1,n+2);
                        distant.Add(n); distant.Add(n+1); distant.Add(n+2);
                    }
                }
                g.EndDistantShape();
                // Weed and coral cling to the middle of the column.
                for (int k = 0; k < 6; k++)
                {
                    float f = random.Range(.05f, .55f);
                    var spread = random.InCircle(radius * Mathf.Lerp(1f, .4f, f) * .9f);
                    var at = foot + Vector3.up * (height * f) + lean * (height * f * f) + new Vector3(spread.x, 0, spread.y);
                    Into(Batch.Growth, at).Kelp(at + Vector3.up * .1f, random.Range(.4f, 1.1f), random.Range(0, 6.283f), AlgaeLow[0], AlgaeHigh[random.Next(2)]);
                }
            }
        }

        // ---- Shells -----------------------------------------------------------------------

        static Vector2 Offset(ReefRandom random, float radius) { var v = random.InCircle(radius); return v; }

        static readonly Color ShellOuter = new(.44f, .40f, .33f), ShellInner = new(.66f, .55f, .47f), ShellPearl = new(.62f, .70f, .66f);

        void BuildShells()
        {
            for (int s = 0; s < Layout.Shells.Count; s++)
            {
                var shell = Layout.Shells[s];
                var random = new ReefRandom(BuiltSeed, ReefRandom.Combine(9901, s));
                var g = Into(Batch.Arch, shell.position);
                if (shell.variant == 0) ClamShell(g, shell, ref random);
                else SpiralShell(g, shell, ref random);
            }
        }

        // Half of a giant clam, hinged open and lying on the bed: divers walk into the bowl.
        void ClamShell(ReefGeometry g, Feature shell, ref ReefRandom random)
        {
            var spin = Quaternion.Euler(0, shell.yaw, 0);
            var up = spin * Vector3.up;
            var forward = spin * Vector3.forward;
            var side = spin * Vector3.right;
            float size = shell.radius, open = random.Range(38, 62) * Mathf.Deg2Rad;
            int ribs = 11, arc = 12;
            for (int half = 0; half < 2; half++)
            {
                float tilt = half == 0 ? -open * .5f : Mathf.PI - open * .5f;
                var hinge = shell.position;
                var axis = Quaternion.AngleAxis(tilt * Mathf.Rad2Deg, side) * forward;
                var normal = Quaternion.AngleAxis(tilt * Mathf.Rad2Deg, side) * up;
                for (int r = 0; r < ribs; r++)
                for (int a = 0; a < arc; a++)
                {
                    float t0 = r / (float)ribs, t1 = (r + 1) / (float)ribs;
                    float a0 = Mathf.PI * a / arc, a1 = Mathf.PI * (a + 1) / arc;
                    Vector3 P(float t, float angle)
                    {
                        float ridge = 1 + .07f * Mathf.Cos(t * ribs * 2 * Mathf.PI / 1.2f);
                        var radial = axis * Mathf.Cos(angle) + side * Mathf.Sin(angle);
                        return hinge + radial * (size * t * ridge) + normal * (Mathf.Pow(t, 1.7f) * size * .42f * ridge);
                    }
                    var outer = Color.Lerp(ShellOuter, ShellInner, .25f + .35f * random.Value());
                    var inner = Color.Lerp(ShellInner, ShellPearl, half == 1 ? .35f : .1f);
                    Flat(g, P(t0, a0), P(t1, a0), P(t1, a1), P(t0, a1), half == 0 ? outer : inner * 1.08f);
                }
            }
            // A crust of weed along the hinge.
            for (int k = 0; k < 5; k++)
            {
                var at = shell.position + spin * new Vector3(random.Range(-size * .6f, size * .6f), .1f, random.Range(-.2f, .3f) * size);
                Into(Batch.Growth, at).Kelp(at, random.Range(.3f, .7f), random.Range(0, 6.283f), AlgaeLow[0], AlgaeHigh[1]);
            }
        }

        // A gastropod shell standing on its side, the size of a small hut.
        void SpiralShell(ReefGeometry g, Feature shell, ref ReefRandom random)
        {
            var spin = Quaternion.Euler(0, shell.yaw, 0) * Quaternion.Euler(random.Range(-12, 12), 0, random.Range(-8, 8));
            var right = spin * Vector3.right;
            var up = spin * Vector3.up;
            var axis = spin * Vector3.forward;
            float size = shell.radius;
            var centre = shell.position + up * (size * .62f);
            int turns = 3, steps = 30, tube = 10;
            var outer = ShellOuter * random.Range(.9f, 1.1f);
            var inner = ShellInner * random.Range(.92f, 1.12f);
            Vector3 Spine(float u)
            {
                float angle = u * Mathf.PI * 2f * turns;
                float coil = size * (1f - u * .64f);
                return centre + right * (Mathf.Cos(angle) * coil)
                             + up * (Mathf.Sin(angle) * coil + (u - .58f) * size * .78f);
            }
            Vector3 Ring(float u, float angle)
            {
                const float h = .004f;
                var tangent = (Spine(Mathf.Min(u + h, 1f)) - Spine(Mathf.Max(u - h, 0f))).normalized;
                var across = Vector3.Cross(axis, tangent);
                if (across.sqrMagnitude < 1e-4f) across = Vector3.Cross(up, tangent);
                across.Normalize();
                float flare = u > .92f ? Mathf.Lerp(1f, 1.35f, (u - .92f) / .08f) : 1f;
                float r = size * Mathf.Lerp(.29f, .075f, Mathf.Pow(u, .85f)) * flare;
                return Spine(u) + (axis * Mathf.Cos(angle) + across * Mathf.Sin(angle)) * r;
            }
            for (int i = 0; i < steps; i++)
            {
                float u0 = i / (float)steps, u1 = (i + 1) / (float)steps;
                var tone = Color.Lerp(outer, inner, .12f + .34f * random.Value());
                for (int a = 0; a < tube; a++)
                {
                    float a0 = Mathf.PI * 2 * a / tube, a1 = Mathf.PI * 2 * (a + 1) / tube;
                    Flat(g, Ring(u0, a0), Ring(u0, a1), Ring(u1, a1), Ring(u1, a0), tone);
                }
            }
            // Lip and foot.
            for (int k = 0; k < 4; k++)
            {
                var at = OnMeshBed(new Vector2(shell.position.x, shell.position.z) + Offset(random, size * 1.1f), -.15f);
                Stone(Into(Batch.Rock, at), at, random.Range(.8f, 1.8f), Color.Lerp(StoneLow, StoneHigh, random.Value()), ref random);
            }
            Into(Batch.Growth, shell.position + Vector3.up * .3f).Kelp(shell.position + Vector3.up * .3f, size * .5f, shell.yaw, AlgaeLow[0], AlgaeHigh[0]);
        }
    }
}
