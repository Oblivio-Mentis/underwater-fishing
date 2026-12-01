#ifndef NEREID_WATER_FLOW_INCLUDED
#define NEREID_WATER_FLOW_INCLUDED

// A single visual current shared by suspended matter, kelp, particles and silt.
// It is a presentation field only: it never drives gameplay movement, fishing or oxygen.
float4 _NereidFlow;      // xyz: horizontal heading, w: speed in m/s
float _NereidFlowTime;

float3 NereidFlowAt(float3 positionWS)
{
    float t = _NereidFlowTime;
    float3 base = _NereidFlow.xyz * _NereidFlow.w;
    // Slow spatial meander and local eddies, so the whole sea never sways in step.
    float3 swirl;
    swirl.x = sin(positionWS.z * .11 + t * .17) + .45 * sin(positionWS.y * .23 - t * .09);
    swirl.y = .28 * sin(positionWS.x * .13 - t * .11) + .18 * sin(positionWS.z * .07 + t * .05);
    swirl.z = cos(positionWS.x * .09 + t * .15) + .5 * cos(positionWS.y * .19 + t * .07);
    return base + swirl * (.045 * _NereidFlow.w);
}

#endif
