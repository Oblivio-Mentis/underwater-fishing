#ifndef NEREID_SUN_OPENINGS_INCLUDED
#define NEREID_SUN_OPENINGS_INCLUDED

float4 _NereidSurfaceOpenings[3];
float _NereidGardenSunlight;

// Keep the sunbeams in the water, the leaf backlighting and their footprints in register.
float2 NereidSunFoot(float3 world)
{
    return world.xz + float2(.49,.21) * ((world.y + 17.) / .84);
}

half NereidOpening(float2 foot)
{
    half strongest = 0;
    [unroll] for (int j = 0; j < 3; j++)
    {
        float4 opening = _NereidSurfaceOpenings[j];
        float2 delta = (foot-opening.xy) * opening.zw;
        float inside = saturate(1. - dot(delta,delta) * .52);
        strongest = max(strongest, step(.001,opening.z) * inside * inside);
    }
    return strongest;
}

bool NereidRayThroughOpening(float2 start, float2 finish)
{
    [unroll] for (int j = 0; j < 3; j++)
    {
        float4 opening = _NereidSurfaceOpenings[j];
        float2 offset = (start-opening.xy)*opening.zw;
        float2 span = (finish-start)*opening.zw;
        float u = saturate(-dot(offset,span)/max(.0001,dot(span,span)));
        float2 closest = offset+span*u;
        if (opening.z > 0. && dot(closest,closest) < 1./.52) return true;
    }
    return false;
}

half NereidSunFolds(float2 foot, float time)
{
    float bend = sin(dot(foot,float2(.14,.23)) + time*.17);
    float broad = sin(dot(foot,float2(.86,-.41)) + bend*1.7 + time*.27);
    float fine = sin(dot(foot,float2(1.49,.28)) - bend + time*.19);
    return .18 + .82 * smoothstep(-.44,.81,broad + .44*fine);
}
#endif
