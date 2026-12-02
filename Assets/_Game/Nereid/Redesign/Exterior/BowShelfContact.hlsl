#ifndef NEREID_BOW_SHELF_INCLUDED
#define NEREID_BOW_SHELF_INCLUDED
TEXTURE2D(_NereidContactBed);
SAMPLER(sampler_NereidContactBed);

// The artist paints how much of a metre of seabed motion each segment
// follows. All vertices across a cup share the arm's displacement.
void FitToShelf(inout float3 positionWS, inout float3 normalWS, float weight)
{
    if (_NereidContactPlane.y < .5 || weight <= .0001) return;
    float2 uv = (positionWS.xz - _NereidContactWindow.xy) * _NereidContactWindow.zw;
    float3 bed = SAMPLE_TEXTURE2D_LOD(_NereidContactBed, sampler_NereidContactBed, uv, 0).rgb;
    normalWS.xz -= normalWS.y * weight * bed.yz;
    normalWS = normalize(normalWS);
    positionWS.y += weight * bed.x;
}
#endif
