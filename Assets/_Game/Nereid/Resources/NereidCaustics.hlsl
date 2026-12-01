#ifndef NEREID_CAUSTICS_INCLUDED
#define NEREID_CAUSTICS_INCLUDED

// Refracted sunlight focused by the swell. One model for seabed, rock and hull:
// the net is cast along the real sun direction from the surface, so it shears
// across slopes and walls, broadens and dims with depth, and is only lit where
// the sun reaches (callers multiply by the main-light shadow and colour).

float3 NereidSunUp() { return float3(-.49, .84, -.21) * rsqrt(.49 * .49 + .84 * .84 + .21 * .21); }

float2 NereidCausticHash(float2 cell)
{
    float2 q = float2(dot(cell, float2(127.1, 311.7)), dot(cell, float2(269.5, 183.3)));
    return frac(sin(q) * 43758.5453);
}

// Bright filaments along the borders of drifting cells: the lens network a
// wavy surface throws on the floor. Width grows with depth, so deep light is soft.
half NereidCausticNet(float2 uv, float time, float blur)
{
    float2 cell = floor(uv);
    float2 f = frac(uv);
    float f1 = 8., f2 = 8.;
    [unroll] for (int y = -1; y <= 1; y++)
    [unroll] for (int x = -1; x <= 1; x++)
    {
        float2 g = float2(x, y);
        float2 h = NereidCausticHash(cell + g);
        float2 o = .5 + .40 * sin(time * (.55 + .45 * h) + 6.2831 * h.yx);
        float2 r = g + o - f;
        float d = dot(r, r);
        if (d < f1) { f2 = f1; f1 = d; }
        else if (d < f2) f2 = d;
    }
    float edge = sqrt(f2) - sqrt(f1);
    float width = .05 + blur + max(fwidth(uv.x), fwidth(uv.y)) * 1.2;
    return 1. - smoothstep(0., width, edge);
}

// 0..~1.6 intensity of the caustic light falling on a surface.
half NereidCaustics(float3 positionWS, half3 normalWS, float time)
{
    float3 up = NereidSunUp();
    // The shelf's sea surface sits about 20 m above world zero (the gauge reads
    // -23 m at y = -3). Depth below it sets blur and dimming.
    float depth = max(0., 20. - positionWS.y);
    // Follow the ray back to the surface: the pattern belongs to the swell above.
    float2 foot = positionWS.xz + up.xz * (depth / up.y);
    foot += .65 * sin(foot.yx * float2(.19, .23) + time * float2(.13, -.10));
    float blur = depth * .0035;
    float2 uv = foot * .52;
    half a = NereidCausticNet(uv, time * .85, blur);
    half b = NereidCausticNet(uv * 1.41 + float2(3.1, -1.7), time * 1.1 + 2., blur * 1.3);
    // Crossings of the two nets are where light actually focuses: thin bright
    // knots on dimmer filaments, so the floor reads as a moving lens net.
    half net = a * .45 + b * .25 + a * b * 1.6;
    net = net * net * 1.25 + net * .35;
    half facing = saturate(dot(normalWS, up) * 1.3 - .05);
    half deepFade = exp2(-max(0., depth - 18.) * .045);
    return net * facing * deepFade;
}

#endif
