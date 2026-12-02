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
#endif
