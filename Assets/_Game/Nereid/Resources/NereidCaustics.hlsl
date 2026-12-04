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

void NereidVisitCausticCell(float2 cell, float2 f, float2 g, float time, inout float first, inout float second)
{
    float2 h = NereidCausticHash(cell + g);
    float2 o = .5 + .40 * sin(time * (.55 + .45 * h) + 6.2831 * h.yx);
    float2 r = g + o - f;
    float d = dot(r,r);
    second = min(second,max(first,d));
    first = min(first,d);
}

void NereidVisitOuterCell(float2 cell, float2 f, float2 g, float time, inout float first, inout float second)
{
    // A lens centre stays within .4 of its cell centre. A more distant box
    // cannot supply either of the two edges, even at the crest of the swell.
    float2 nearBox = max(abs(g + .5 - f) - .4001, 0.);
    UNITY_BRANCH if (dot(nearBox,nearBox) < second)
        NereidVisitCausticCell(cell,f,g,time,first,second);
}

// Bright filaments along the borders of drifting cells, broadening with depth.
half NereidCausticNet(float2 uv, float time, float blur)
{
    float2 cell = floor(uv), f = frac(uv);
    float2 side = step(.5,f)*2.-1.;
    float2 dx = float2(side.x,0), dy = float2(0,side.y);
    float f1 = 8., f2 = 8.;
    NereidVisitCausticCell(cell,f,0.,time,f1,f2);
    NereidVisitCausticCell(cell,f,dx,time,f1,f2);
    NereidVisitCausticCell(cell,f,dy,time,f1,f2);
    NereidVisitCausticCell(cell,f,side,time,f1,f2);
    NereidVisitOuterCell(cell,f,-dx,time,f1,f2);
    NereidVisitOuterCell(cell,f,-dy,time,f1,f2);
    NereidVisitOuterCell(cell,f,dx-dy,time,f1,f2);
    NereidVisitOuterCell(cell,f,dy-dx,time,f1,f2);
    NereidVisitOuterCell(cell,f,-side,time,f1,f2);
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

// Both coatings reflect the same incident light; the surface supplies its own pigment.
half NereidCausticSun(half3 sunColor, half shadow)
{
    return smoothstep(.10,.55,NereidLuminance(sunColor)) * saturate(shadow);
}

half3 NereidCausticLight(float3 positionWS, half3 normalWS, float seconds, half sun)
{
    return half3(1.04,.99,.88) * NereidCaustics(positionWS,normalWS,seconds) * sun * 1.05;
}

#endif
