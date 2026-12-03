#ifndef RAID_NEREID_WORK_LIGHTS_INCLUDED
#define RAID_NEREID_WORK_LIGHTS_INCLUDED
#define NEREID_WORK_LIGHT_COUNT 4
float4 _NereidWorkLightPositions[NEREID_WORK_LIGHT_COUNT];
float4 _NereidWorkLightDirections[NEREID_WORK_LIGHT_COUNT];
float4 _NereidWorkLightRadiance[NEREID_WORK_LIGHT_COUNT];
float4 _NereidWorkLightRegion;

bool NereidInWorkLightRange(float3 p)
{
    float3 offset = p - _NereidWorkLightRegion.xyz;
    return dot(offset, offset) < _NereidWorkLightRegion.w;
}

// Broad hull lamps vary slowly across a frond or a small fish. Sample at its
// animated vertices so faraway shoals and banks need no extra fragment lights.
half3 NereidWorkLightDiffuse(float3 p, half3 normal, half transmission)
{
    half3 light = 0;
    UNITY_BRANCH if (NereidInWorkLightRange(p))
    {
        [unroll] for (int i = 0; i < NEREID_WORK_LIGHT_COUNT; i++)
        {
            float4 source = _NereidWorkLightPositions[i];
            float3 ray = p - source.xyz;
            float distance2 = max(dot(ray, ray), .01);
            float range = distance2 * source.w;
            if (source.w <= 0 || range >= 1) continue;
            float3 direction = ray * rsqrt(distance2);
            float4 axis = _NereidWorkLightDirections[i], flux = _NereidWorkLightRadiance[i];
            float spot = saturate((dot(axis.xyz, direction) - axis.w) * flux.w);
            float window = 1 - range * range;
            half incidence = dot(normal, -direction);
            half diffuse = saturate(incidence) + transmission * saturate(-incidence);
            light += min(2.8, flux.rgb * (spot * spot * window * window / max(4., distance2))) * diffuse;
        }
    }
    return light;
}
#endif
