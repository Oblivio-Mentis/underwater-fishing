#ifndef NEREID_SPECIMEN_INSPECTION_INCLUDED
#define NEREID_SPECIMEN_INSPECTION_INCLUDED
float4 _NereidTankPortPosition, _NereidTankPortDirection, _NereidTankPortRadiance;
float4 _NereidTankStarboardPosition, _NereidTankStarboardDirection, _NereidTankStarboardRadiance;

half3 NereidTankLight(float3 world, half3 n,half3 view,half3 pigment,half gloss,
    float4 source,float4 direction,float4 radiance)
{
    float3 delta=source.xyz-world;
    float d2=max(.02,dot(delta,delta));
    half finite=saturate(1-d2*source.w);
    half3 ray=delta*rsqrt(d2);
    half cone=saturate((-dot(ray,direction.xyz)-direction.w)*radiance.w);
    half wrapped=saturate((dot(n,ray)+.34)/1.34);
    half glint=pow(saturate(dot(n,SafeNormalize(ray+view))),14)*gloss*.26;
    return (pigment*(.18+.82*wrapped)+glint)*radiance.rgb*(cone*cone*finite*finite/max(1,d2));
}
#endif
