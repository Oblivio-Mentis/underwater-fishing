#ifndef NEREID_WATER_COLUMN_INCLUDED
#define NEREID_WATER_COLUMN_INCLUDED
float4 _NereidWaterTint;
float _RaidDryHaze;
// Rec.601-ish luminance of a scene-linear colour; shared so every water fade agrees.
half NereidLuminance(half3 c){return dot(c,half3(.30,.55,.15));}
// Depth II is recognised by its squared-distance extinction (Depth I .00136-.0023, Depth II .00625-.0094).
half NereidDeepWater(float extinction){return smoothstep(.003,.005,extinction);}
// The backlit water column darkens downward. The broad lift is visible even in the rift.
half3 WaterColumnColor(float3 viewDirection,float extinction)
{
    half shallow=1-NereidDeepWater(extinction);
    half down=smoothstep(-.82,.05,viewDirection.y);
    half up=smoothstep(-.16,.68,viewDirection.y);
    half halo=pow(saturate(dot(viewDirection,normalize(float3(-.47,.86,-.20)))),9)*shallow;
    half3 tint=_NereidWaterTint.rgb;
    half3 neutral=NereidLuminance(tint);
    half3 hue=lerp(tint,neutral,.09);
    half drift=sin(dot(viewDirection,float3(7.6,3.9,-5.4))) * sin(dot(viewDirection,float3(2.0,7.8,3.7)));
    return hue*(lerp(.55,.91,down)+up*lerp(.28,.34,shallow)+halo*.24+drift*.075);
}
// The first few metres keep local contrast. Absorption and backscatter approach their
// distance limits at different rates, so the silhouette remains visible through the veil.
float NereidWaterPath(float d2,float extinction)
{
    float path=max(0,sqrt(d2)-2.8);
    float deep=NereidDeepWater(extinction);
    return extinction*lerp(.84,.62,deep)*path*path/(1+path*lerp(.028,.038,deep));
}

half3 NereidWaterFade(half3 close,float3 viewDirection,float d2,float extinction)
{
    half3 column=WaterColumnColor(viewDirection,extinction);
    float depth=NereidWaterPath(d2,extinction);
    half3 direct=exp2(-depth*half3(1.56,1.01,.92));
    half backscatter=1-exp2(-depth*.83);
    return close*direct+column*backscatter;
}
#endif
