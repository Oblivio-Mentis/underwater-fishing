#ifndef RAID_FAUNA_FINISH_INCLUDED
#define RAID_FAUNA_FINISH_INCLUDED
#include "NereidDiveLamp.hlsl"
#include "NereidWaterColumn.hlsl"

#include "NereidWorkLights.hlsl"

// The wet layer reflects the current light direction. It falls away with both
// the incident light and the local pigment mask; it cannot light a silhouette by itself.
half3 FaunaLitCoat(half3 n,half3 v,half3 l,half3 incident,half3 cool,half3 warm,half finish,half membrane)
{
    half incidence=dot(n,l);
    half halfway=saturate(dot(n,SafeNormalize(l+v)));
    half ridge=halfway*halfway;
    ridge*=ridge;
    ridge*=ridge;
    half tight=ridge*ridge;
    tight*=tight;
    half face=saturate(dot(n,v));
    half grazing=1-face;
    half3 gloss=cool*(.064*ridge+.29*tight*tight)*(.51+.49*grazing)*finish*smoothstep(-.04,.10,incidence);
    // Transmitted light warms the pigmented extremities as the blade crosses the source.
    half backlit=saturate(.18-.82*incidence);
    half across=1-abs(dot(l,v));
    half membraneLight=membrane*(.10*saturate(incidence)+.32*backlit)*(.20+.80*grazing*grazing)*(.5+.5*across);
    return incident*(gloss+warm*membraneLight);
}

// Diffuse skylight from the open shelf and the broad reflection it makes on a wet, turning flank.
half3 FaunaWaterReflection(half3 n, half3 view, half3 pigment, half3 coat, half3 fin,
    half membrane, half polish, half depth)
{
    half3 skyDir = half3(-.69, .66, -.30);
    half incident = saturate(.38 + .62 * dot(n, skyDir));
    half horizon = saturate(.5 + .5 * dot(reflect(-view, n), skyDir));
    half roll = horizon * horizon * incident;
    half grazing = 1 - saturate(dot(n, view));
    half3 colour = pigment * (.12 + .55 * incident) + coat * roll * (.075 + .28 * polish);
    colour += fin * membrane * grazing * (.075 + .16 * incident);
    // Extinguish the shelf reflection below the sunlit zone and in dry interiors.
    return colour * _NereidTurbidity * lerp(1., .16, depth);
}

// Resolve the diver's real beam and the individual ship cones. A searchlight
// crossing a fin from the side must not produce a camera-centred highlight.
half3 FaunaLampLight(float3 p,half3 n,half3 v,half3 pigment,half3 cool,half3 warm,half finish,half membrane)
{
    half3 result=0;
    if(_NereidLampForward.w>0)
    {
        float3 ray=p-_NereidLampOriginRange.xyz;
        float d2=max(dot(ray,ray),.001);
        half3 l=-ray*rsqrt(d2);
        half spot=smoothstep(_NereidLampCone.x,_NereidLampCone.y,dot(-l,_NereidLampForward.xyz));
        float q=d2/max(.001,_NereidLampOriginRange.w*_NereidLampOriginRange.w);
        float w=saturate(1-q*q);
        half3 flux=half3(.83,.94,1)*min(2.8,spot*w*w*_NereidLampForward.w/(d2+38.));
        result+=flux*pigment*(.14+.86*saturate(dot(l,n)));
        result+=FaunaLitCoat(n,v,l,flux,cool,warm,finish,membrane);
    }
    if(_RaidLampsActive>.5)
    {
        [unroll] for(int j=0;j<4;j++)
        {
            float3 ray=p-_RaidLampOrigins[j].xyz;
            float d2=max(dot(ray,ray),.001);
            half3 l=-ray*rsqrt(d2);
            half window=saturate(1-d2/max(.001,_RaidLampOrigins[j].w*_RaidLampOrigins[j].w));
            half spot=RaidLampCone(j,dot(-l,_RaidLampDirections[j].xyz));
            if(spot*window<=0)continue;
            half3 flux=_RaidLampOptics[j].rgb*min(2.8,spot*window*_RaidLampDirections[j].w*.65/(d2+115));
            result+=flux*pigment*(.12+.88*saturate(dot(n,l)));
            result+=FaunaLitCoat(n,v,l,flux,cool,warm,finish,membrane);
        }
    }
    // The work lights on the hull reveal a passing shoulder and warm fin tissue
    // against the cool water. Skip unassigned work lights in preview and other scenes.
    UNITY_BRANCH if (NereidInWorkLightRange(p))
    {
        [unroll] for(int k=0;k<NEREID_WORK_LIGHT_COUNT;k++)
        {
            float4 source=_NereidWorkLightPositions[k];
            if(source.w<=0)continue;
            float3 ray=p-source.xyz;
            float d2=max(dot(ray,ray),.01);
            half3 l=-ray*rsqrt(d2);
            float4 axis=_NereidWorkLightDirections[k],lamp=_NereidWorkLightRadiance[k];
            half spot=saturate((dot(axis.xyz,-l)-axis.w)*lamp.w);
            float q=d2*source.w;
            half window=saturate(1-q*q);
            if(spot*window<=0)continue;
            half3 flux=min(2.8,lamp.rgb*(spot*spot*window*window/max(4.,d2)));
            result+=flux*pigment*(.12+.88*saturate(dot(n,l)));
            result+=FaunaLitCoat(n,v,l,flux,cool,warm,finish,membrane);
        }
    }
    return result;
}
#endif
