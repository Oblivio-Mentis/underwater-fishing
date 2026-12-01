#ifndef NEREID_WATER_COLUMN_INCLUDED
#define NEREID_WATER_COLUMN_INCLUDED
#include "NereidWaterOptics.hlsl"
float4 _NereidWaterTint;
float4 _NereidWaterLight; // x: shelf (-1) / rift (1), y: fraction of daylight obscured by the raid
float _RaidDryHaze;
// Rec.601-ish luminance of a scene-linear colour; shared so every water fade agrees.
half NereidLuminance(half3 c){return dot(c,half3(.30,.55,.15));}
half NereidDeepWater(float extinction)
{
    // Keep the shelf pigment and strata stable as a cloud darkens the water.
    // Editor previews without a diver use their selected extinction instead.
    return _NereidWaterLight.x==0 ? smoothstep(.003,.005,extinction) : saturate(_NereidWaterLight.x);
}
// The backlit water column darkens downward. The broad lift is visible even in the rift.
half3 WaterColumnColor(float3 viewDirection,float extinction)
{
    half shallow=1-NereidDeepWater(extinction);
    half down=smoothstep(-.82,.05,viewDirection.y);
    half up=smoothstep(.05,.80,viewDirection.y)*shallow;
    half halo=pow(saturate(dot(viewDirection,normalize(float3(-.49,.84,-.21)))),5)*shallow;
    half3 tint=_NereidWaterTint.rgb;
    half3 grey=lerp(tint,NereidLuminance(tint),.14);
    half3 deep=grey*(lerp(.56,.95,down)+.26*smoothstep(-.16,.68,viewDirection.y));
    // Keep the open blue horizon behind the greener sunlit shelf. Use the same
    // directional light field for sky, terrain and swimming silhouettes.
    half3 basin=tint*half3(.40,.61,.79);
    half3 shelf=lerp(basin,tint,down)+tint*up*.27;
    // On the shaded side of the reef the horizon cools towards the open ocean.
    half backwater=saturate(dot(viewDirection,half3(.84,0,.52))*.5+.5);
    shelf*=lerp(half3(1.04,1.08,1.04),half3(.60,.77,1.04),backwater*down);
    // Forward-scattered daylight is aquamarine over the diver; the low horizon
    // retains a colder band, so silhouettes keep a contrasting backdrop.
    shelf+=(half3(.054,.131,.130)*halo+tint*half3(.10,.24,.15)*up)*(1-_NereidWaterLight.y);
    // Just enough scattered light remains above the thermocline to separate a
    // turning flank from the horizon. Ink attenuates this with the water pigment.
    shelf+=tint*half3(.05,.24,.43)*(_NereidWaterLight.y*halo);
    return lerp(deep,shelf,shallow);
}
// The first few metres keep local contrast. Absorption and backscatter approach their
// distance limits at different rates, so the silhouette remains visible through the veil.
float NereidWaterPath(float d2,float extinction)
{
    float path=max(0,sqrt(d2)-2.8);
    float deep=NereidDeepWater(extinction);
    return extinction*lerp(.84,.62,deep)*path*path/(1+path*lerp(.028,.038,deep));
}

half3 NereidWaterFade(half3 close,float3 viewDirection,float d2,float extinction,float keepFade=0)
{
    // The fullscreen volumetric pass now integrates transmittance along the
    // real camera ray. Materials contribute only their surface radiance.
    // Transparent effects rendered after that pass keep their own fade.
    if(_NereidUnified>.5 && keepFade<.5)return close;
    half3 column=WaterColumnColor(viewDirection,extinction);
    float depth=NereidWaterPath(d2,extinction);
    half3 direct=exp2(-depth*half3(1.56,1.01,.92));
    half backscatter=1-exp2(-depth*.83);
    return close*direct+column*backscatter;
}
#endif
