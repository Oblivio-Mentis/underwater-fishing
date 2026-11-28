#ifndef RAID_REMORA_STRETCH
#define RAID_REMORA_STRETCH

float3 StretchRemora(float3 world, float4 jaw, float3 direction, float3 pull)
{
    if(jaw.w<=0)return world;
    float3 fromJaw=world-jaw.xyz;
    float along=dot(fromJaw,direction);
    float weight=smoothstep(0,1,along*jaw.w);
    float taper=saturate(length(pull)*jaw.w*.62)*weight*.34;
    return world+pull*weight-(fromJaw-direction*along)*taper;
}

#endif
