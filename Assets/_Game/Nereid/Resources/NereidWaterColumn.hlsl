#ifndef NEREID_WATER_COLUMN_INCLUDED
#define NEREID_WATER_COLUMN_INCLUDED
float4 _NereidWaterTint;
float _RaidDryHaze;
// Rec.601-ish luminance of a scene-linear colour; shared so every water fade agrees.
half NereidLuminance(half3 c){return dot(c,half3(.30,.55,.15));}
// Depth II is recognised by its squared-distance extinction (Depth I .00136-.0023, Depth II .00625-.0094).
half NereidDeepWater(float extinction){return smoothstep(.003,.005,extinction);}
// Far water is a blue-grey column: the tint loses part of its chroma, darkens softly
// downward and lifts faintly upward. The sun halo and the upward lift exist only on Depth I.
half3 WaterColumnColor(float3 viewDirection,float extinction)
{
    half shallow=1-NereidDeepWater(extinction);
    half down=smoothstep(-.82,.05,viewDirection.y);
    half up=smoothstep(.05,.80,viewDirection.y)*shallow;
    half halo=pow(saturate(dot(viewDirection,normalize(float3(-.49,.84,-.21)))),5)*shallow;
    half3 tint=_NereidWaterTint.rgb;
    half3 grey=lerp(tint,NereidLuminance(tint),.14);
    half3 deep=grey*lerp(.56,1.,down);
    // Keep the open blue horizon behind the greener sunlit shelf. Use the same
    // directional light field for sky, terrain and swimming silhouettes.
    half3 basin=tint*half3(.40,.61,.79);
    half3 shelf=lerp(basin,tint,down)+tint*up*.27;
    // On the shaded side of the reef the horizon cools towards the open ocean.
    half backwater=saturate(dot(viewDirection,half3(.84,0,.52))*.5+.5);
    shelf*=lerp(half3(1.04,1.08,1.04),half3(.60,.77,1.04),backwater*down);
    // Forward-scattered daylight is aquamarine over the diver; the low horizon
    // retains a colder band, so silhouettes keep a contrasting backdrop.
    shelf+=half3(.054,.131,.130)*halo+tint*half3(.10,.24,.15)*up;
    return lerp(deep,shelf,shallow);
}
// Legacy form for shaders that do not read the clarity vector: Depth I behaviour.
half3 WaterColumnColor(float3 viewDirection){return WaterColumnColor(viewDirection,0);}
// Distance fade of a lit surface: chroma drops before luminance, then the remaining
// luminance settles into the column. d2 is the squared eye distance.
half3 NereidWaterFade(half3 close,float3 viewDirection,float d2,float extinction)
{
    half3 column=WaterColumnColor(viewDirection,extinction);
    half clarity=exp2(-d2*extinction);
    half shallow=1-NereidDeepWater(extinction);
    half chroma=exp2(-d2*extinction*lerp(2.6,1.12,shallow));
    half3 hue=column/max(NereidLuminance(column),.002);
    half3 greyed=lerp(NereidLuminance(close)*hue,close,chroma);
    return lerp(column,greyed,clarity);
}
#endif
