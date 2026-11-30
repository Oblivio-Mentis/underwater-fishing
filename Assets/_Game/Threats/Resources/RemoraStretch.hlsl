#ifndef RAID_REMORA_STRETCH
#define RAID_REMORA_STRETCH

float3 StretchRemora(float3 world, float4 jaw, float3 direction, float3 pull)
{
    if(jaw.w<=0)return world;
    float3 fromJaw=world-jaw.xyz;
    float along=dot(fromJaw,direction);
    float t=saturate((along*jaw.w-.13)/.87);
    float weight=t*t*(3.-2.*t);
    float bend=t*(1.-t)*6.*jaw.w/.87;
    float3 guide=direction+pull*bend;
    float3 tangent=guide*rsqrt(max(.00001,dot(guide,guide)));
    float3 radial=fromJaw-direction*along;
    float3 arc=cross(direction,tangent);
    radial+=cross(arc,radial)+cross(arc,cross(arc,radial))/max(.02,1.+dot(direction,tangent));
    float taper=lerp(1.,.56,saturate(length(pull)*jaw.w*.72)*sin(weight*3.14159*.74));
    return jaw.xyz+direction*along+pull*weight+radial*taper;
}

#endif
