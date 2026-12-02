using UnityEngine;

namespace Raid.World
{
    public sealed partial class ReefLayout
    {
        public readonly ShelfForm Form;
        public readonly Vector2 Flow;
        float[] sediment;
        int erosionSide;
        float erosionStep, erosionExtent;
        readonly float rimPhase;

        float RimOffset(float bearing) => 4.8f*Mathf.Sin(3*bearing+rimPhase)
            + 3.6f*Mathf.Sin(5*bearing-rimPhase) + 2.2f*Mathf.Cos(9*bearing+rimPhase);

        public float OuterCoastRelief(Vector2 p)
        {
            float angle = Mathf.Atan2(p.y,p.x);
            float offset = p.magnitude - Settings.radius - RimOffset(angle);
            float rise = Mathf.Max(8,Settings.wallRise);
            float t = (offset-Settings.wallStart)/rise;
            float weather = ReefNoise.Fbm(p.x*.026f,p.y*.026f,Seed+51,3);
            float notch = Mathf.Sin(3*angle+rimPhase+.52f*Mathf.Sin(7*angle)) +
                .56f*Mathf.Cos(8*angle-rimPhase) + (weather-.5f)*.48f;
            float headland = Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.45f,.68f,notch));
            float scarp = Mathf.SmoothStep(0,1,(t+.05f)*1.8f);
            float backSlope = 1-.72f*Mathf.SmoothStep(0,1,(t-.67f)*1.13f);
            float beds = scarp*backSlope;
            beds = Mathf.Lerp(beds, Mathf.Round(beds*9)/9,.32f);
            float pillar = Mathf.SmoothStep(0,1,1-Mathf.Abs(t-1.42f)*2.8f)
                * Mathf.SmoothStep(0,1,Mathf.InverseLerp(.32f,.78f,weather));
            float cut = Mathf.SmoothStep(0,1,t+.32f)*(1-headland);
            return Settings.wallHeight*(headland*beds*(.65f+.70f*weather)+pillar*.90f-cut*.82f);
        }

        // Metres per second. The outward part of the swimmer's stroke is attenuated separately
        // so even upgraded fins cannot pass through an open strait into the end of the mesh.
        public Vector2 BoundaryCurrent(Vector2 p, out float strength)
        {
            strength = 0;
            float width = Mathf.Clamp(Settings.boundaryBand,8,Mathf.Max(8,Settings.radius*.3f));
            float inner = Settings.radius+Settings.wallStart-width*.66f;
            if (p.sqrMagnitude < (inner-12)*(inner-12)) return Vector2.zero;
            float r=p.magnitude;
            if (r<1) return Vector2.zero;
            float angle = Mathf.Atan2(p.y,p.x);
            strength = Mathf.SmoothStep(0,1,Mathf.InverseLerp(0,width,r-inner-RimOffset(angle)));
            Vector2 outward=p/r, along=new(-outward.y,outward.x);
            float sweep = Mathf.Sin(angle*3+rimPhase)+.30f*Mathf.Sin(angle*7-rimPhase);
            return Mathf.Max(.5f,Settings.returnCurrent)*strength*(-outward + along*(.76f*sweep));
        }

        public Vector3 ApplyBoundaryCurrent(Vector3 position, Vector3 velocity)
        {
            var point = new Vector2(position.x,position.z);
            var current = BoundaryCurrent(point,out float strength);
            if (strength <= 0) return velocity;
            var outward = point.normalized;
            float stroke = Mathf.Max(0,velocity.x*outward.x+velocity.z*outward.y);
            var drift=current-outward*(stroke*strength);
            return velocity+new Vector3(drift.x,0,drift.y);
        }

        float RegionalRelief(Vector2 p)
        {
            float scale = Mathf.Max(1, Settings.radius);
            float along = Vector2.Dot(p, Flow) / scale;
            float across = (p.y * Flow.x - p.x * Flow.y) / scale;
            float meander = .064f * Mathf.Sin(7 * along + .8f) + .032f * Mathf.Sin(15 * along);
            float bank = across - meander;
            float Envelope(float distance, float width) => Mathf.Exp(-distance * distance / (width * width));
            switch (Form)
            {
                case ShelfForm.ForkedSound:
                    float split = .24f * Mathf.SmoothStep(0, 1, (along - .13f) / .46f);
                    return 11f * Envelope(bank, .30f) - 16f * Mathf.Max(Envelope(bank - split, .10f), Envelope(bank + split, .085f));
                case ShelfForm.TwinRidges:
                    float notches = 1 - .86f * Mathf.Max(Envelope(along + .26f, .095f), Envelope(along - .37f, .12f));
                    return (23 * Envelope(bank - .28f, .13f) + 16 * Envelope(bank + .34f, .18f)) * notches;
                default:
                    float basin = Mathf.Sqrt(along * along * .84f + bank * bank * 1.9f);
                    return -15 * Envelope(basin, .54f) + 16 * Envelope(basin - .63f, .14f) * (1 - .82f * Envelope(bank + .16f, .18f));
            }
        }

        public Vector2 Current(Vector2 p)
        {
            var across = new Vector2(-Flow.y, Flow.x);
            float along = Vector2.Dot(p, Flow);
            float turn = .48f * Mathf.Sin(along * .026f) + .75f * (ReefNoise.Value(p.x * .014f, p.y * .014f, Seed + 825) - .5f);
            return (Flow + across * turn).normalized;
        }

        // Alternating scoured strips and sheltered interbeds in the same frame used by the canopy.
        public float Scour(Vector2 p)
        {
            float along = Vector2.Dot(p, Flow);
            float across = p.y * Flow.x - p.x * Flow.y;
            float stream = across + 18.46f * Mathf.Cos(along * .026f) + 4 * (ReefNoise.Value(p.x * .022f, p.y * .022f, Seed + 825) - .5f);
            return Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.58f, .96f, Mathf.Cos(stream * .185f)));
        }

        // A bounded relaxation pass transfers loose material to a downhill neighbour.
        // Resistant beds retain sharper lips. Each transfer deposits the mass it removes.
        void WeatherShelf()
        {
            if (Settings.weathering <= 0)
                return;
            erosionExtent = Settings.radius + Settings.wallStart + Settings.wallRise + 16;
            erosionSide = Mathf.Clamp(Mathf.CeilToInt(2 * erosionExtent / 4f) + 1, 17, 193);
            erosionStep = 2 * erosionExtent / (erosionSide - 1);
            int count = erosionSide * erosionSide;
            var heights = new float[count];
            var hardness = new float[count];
            var currents = new Vector2[count];
            sediment = new float[count];
            var delta = new float[count];
            for (int j = 0; j < erosionSide; j++)
                for (int i = 0; i < erosionSide; i++)
                {
                    int k = i + j * erosionSide;
                    var p = new Vector2(i * erosionStep - erosionExtent, j * erosionStep - erosionExtent);
                    heights[k] = Bedrock(p.x, p.y);
                    currents[k] = Current(p);
                    hardness[k] = Mathf.Lerp(.54f, 1.35f, ReefNoise.Value(p.x * .031f, p.y * .031f, Seed + 804)) +
                                  .24f * Mathf.Sin(heights[k] * .83f - p.x * .06f);
                }
            for (int pass = 0; pass < 10; pass++)
            {
                System.Array.Clear(delta, 0, count);
                for (int j = 1; j < erosionSide - 1; j++)
                    for (int i = 1; i < erosionSide - 1; i++)
                    {
                        int k = i + j * erosionSide, dest = k;
                        float excess = 0;
                        for (int z = -1; z <= 1; z++)
                            for (int x = -1; x <= 1; x++)
                            {
                                if (x == 0 && z == 0)
                                    continue;
                                int neighbour = k + x + z * erosionSide;
                                float length = x * z == 0 ? 1f : 1.414214f;
                                float alignment = (currents[k].x * x + currents[k].y * z) / length;
                                float drop = (heights[k] - heights[neighbour]) / length - erosionStep * (hardness[k] - .27f * alignment);
                                if (drop > excess)
                                {
                                    excess = drop;
                                    dest = neighbour;
                                }
                            }
                        float moved = Mathf.Min(1.25f, excess * .19f) * Mathf.Clamp(Settings.weathering, 0, 1.5f);
                        delta[k] -= moved;
                        delta[dest] += moved;
                    }
                for (int k = 0; k < count; k++)
                {
                    heights[k] += delta[k];
                    sediment[k] += delta[k];
                }
            }
        }

        public float SedimentShift(float x, float z)
        {
            if (sediment == null)
                return 0;
            float u = (x + erosionExtent) / erosionStep, v = (z + erosionExtent) / erosionStep;
            int i = Mathf.FloorToInt(u), j = Mathf.FloorToInt(v);
            if (i < 0 || j < 0 || i >= erosionSide - 1 || j >= erosionSide - 1)
                return 0;
            int k = i + j * erosionSide;
            return Mathf.Lerp(Mathf.Lerp(sediment[k], sediment[k + 1], u - i),
                              Mathf.Lerp(sediment[k + erosionSide], sediment[k + erosionSide + 1], u - i), v - j);
        }
    }
}
