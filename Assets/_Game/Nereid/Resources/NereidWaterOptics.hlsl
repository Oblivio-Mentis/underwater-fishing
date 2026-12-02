#ifndef NEREID_WATER_OPTICS_INCLUDED
#define NEREID_WATER_OPTICS_INCLUDED

// One physical model for the sea: absorption plus scattering as a per-channel
// extinction in 1/metre, and a single in-scatter integral for the fullscreen
// volumetric pass. Material fades and the pass must read the same numbers.
float3 _NereidExtinction;
// 1 while the volumetric pass owns distance fog; materials then return their
// un-veiled surface radiance only, so no pixel is fogged twice.
float _NereidUnified;
float2 _NereidCoastRanges;

// Screen-door coverage lets the more distant water or reef show between the leaves.
// The same threshold in Forward and DepthOnly keeps their silhouettes in register.
void NereidRangeClip(float distanceWS, float range, float2 pixel)
{
    if (range <= 0. || distanceWS < range * .66) return;
    float noise = frac(52.9829189 * frac(dot(floor(pixel),float2(.06711056,.00583715))));
    clip(1. - smoothstep(range*.66,range,distanceWS) - noise - .0001);
}

float3 NereidExtinction()
{
    return max(_NereidExtinction, float3(0.00001, 0.00001, 0.00001));
}

// Beer-Lambert transmittance of a straight optical path.
float3 NereidTransmittance(float pathMetres)
{
    return exp(-NereidExtinction() * max(0., pathMetres));
}

// Henyey-Greenstein phase, normalised so isotropic scattering (g = 0) is 1.
// `cosTheta` is measured from the incoming light towards the outgoing ray.
float NereidPhase(float cosTheta, float g)
{
    float g2 = g * g;
    float denom = max(1e-4, 1. + g2 - 2. * g * cosTheta);
    return (1. - g2) / (denom * sqrt(denom));
}

// Transparent surfaces draw after the volumetric composite, so its veil never
// reaches them: distant glass and light shafts kept full contrast and read as if
// seen through the rock and hulls around them. Scale their coverage by the same
// Beer-Lambert transmittance; at range they dissolve into the veiled water behind.
half NereidTransparentVeil(float3 positionWS, float turbidity)
{
    if (_NereidUnified < .5) return 1;
    float3 transmittance = NereidTransmittance(distance(positionWS, _WorldSpaceCameraPos));
    return lerp(1., dot(transmittance, float3(.30, .55, .15)), saturate(turbidity));
}

#endif
