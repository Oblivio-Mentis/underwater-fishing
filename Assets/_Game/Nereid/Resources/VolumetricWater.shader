Shader "Hidden/RAID/Volumetric Water"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        // Half-resolution in-scatter: sunlight through the column and every active
        // lamp, integrated along the real camera ray up to the opaque surface.
        Pass
        {
            Name "Scatter"
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragScatter
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "NereidWaterOptics.hlsl"
            #include "NereidSunOpenings.hlsl"

            float _NereidTurbidity;
            float _NereidVolumetricStrength;
            float _NereidVolumetricSteps;
            float _NereidVolumetricDistance;
            float4 _NereidSunDirection;
            float4 _NereidSunRadiance;
            float4 _NereidSunPhase;
            float4 _NereidLampForward, _NereidLampOriginRange, _NereidLampCone;
            #include "NereidWorkLights.hlsl"
            float _RaidLampsActive;
            float4 _RaidLampOrigins[4], _RaidLampDirections[4], _RaidLampOptics[4], _RaidLampInnerCos[4];
            float4 _NereidPeerLampPositions[4], _NereidPeerLampDirections[4], _NereidPeerLampRadiance[4];
            float _NereidPeerLampCount;
            float _NereidLampScatterGain;
            float _NereidWorkLightWaterScatter;

            // Per-pixel low-discrepancy jitter (R2 addition sequence). The previous
            // 4x4 ordered pattern was indexed with full-resolution coordinates while
            // this pass renders at half resolution, so only four of its sixteen levels
            // were ever used and the upsampled in-scatter showed an ordered halftone.
            // R2 covers the whole interval at the resolution this buffer really has,
            // and its offsets decorrelate neighbouring pixels instead of tiling.
            float NereidJitter(float2 pixel)
            {
                return frac(dot(floor(pixel), float2(.7548776662, .5698402910)));
            }

            // In-scattered radiance of one spot lamp at a sample point, in the
            // direction of the camera ray. Cone edges are feathered by the light's
            // own inner angle so shafts have no hard outline.
            float3 NereidLampScatter(float3 p, float3 ray, float3 origin, float3 axis,
                float cosOuter, float cosInner, float3 radiance, float reflectorWeight = 0.)
            {
                float3 v = p - origin;
                float d2 = max(dot(v, v), .04);
                float d = sqrt(d2);
                float3 dir = v / d;
                float alignment = dot(dir, axis);
                float cone = smoothstep(cosOuter, max(cosInner, cosOuter + .0001), alignment);
                // The deck optic has a central reflector under its wide diffuser. Scale the
                // solid angle (1-cos), so concentrating the core preserves integrated light.
                if (reflectorWeight > 0.)
                {
                    const float coreArea = .36;
                    float2 core = 1. - (1. - float2(cosOuter, cosInner)) * coreArea;
                    float focused = smoothstep(core.x, max(core.y, core.x + .0001), alignment);
                    cone = lerp(cone, focused / coreArea, reflectorWeight);
                }
                float phase = NereidPhase(dot(dir, -ray), .35);
                // The emitter itself never blooms: the first half metre of a helmet
                // beam recedes instead of painting a disc across the screen.
                return radiance * (cone * phase * smoothstep(.25, 2.2, d) / (d2 + 1.));
            }

            // Restrict integration to the visible section of the companion's actual cone.
            // A metre-wide shaft beside the camera otherwise falls between samples in a long ocean ray.
            float3 CrewBeam(float3 ray, float sceneDistance, float3 sigma, int lamp)
            {
                float4 source = _NereidPeerLampPositions[lamp];
                float4 axis = _NereidPeerLampDirections[lamp];
                float3 rel = _WorldSpaceCameraPos - source.xyz;
                float z = dot(rel, axis.xyz), dz = dot(ray, axis.xyz);
                float enter = 0., leave = sceneDistance;
                if (abs(dz) > 1e-5)
                {
                    float2 ends = (float2(.03, source.w) - z) / dz;
                    enter = max(enter, min(ends.x, ends.y));
                    leave = min(leave, max(ends.x, ends.y));
                }
                else if (z <= 0. || z >= source.w) return 0.;
                if (leave <= enter) return 0.;

                const float cosOuter = .883;
                const float c2 = cosOuter * cosOuter;
                float a = c2 - dz * dz;
                float b = c2 * dot(rel, ray) - z * dz;
                float c = c2 * dot(rel, rel) - z * z;
                if (abs(a) < 1e-5)
                {
                    if (abs(b) < 1e-5) { if (c > 0.) return 0.; }
                    else if (b > 0.) leave = min(leave, -.5 * c / b);
                    else enter = max(enter, -.5 * c / b);
                }
                else
                {
                    float disc = b * b - a * c;
                    if (disc < 0.) { if (a > 0.) return 0.; }
                    else
                    {
                        float2 hit = (-b + float2(-1,1) * sqrt(disc)) / a;
                        if (a > 0.) { enter = max(enter, hit.x); leave = min(leave, hit.y); }
                        else if (dz > 0.) enter = max(enter, hit.x);
                        else leave = min(leave, hit.y);
                    }
                }
                if (leave <= enter) return 0.;
                float stepLength = (leave - enter) * .2;
                float3 light = 0.;
                [unroll] for (int j=0; j<5; j++)
                {
                    float t = enter + (j + .5) * stepLength;
                    float3 v = rel + ray * t;
                    float d = sqrt(max(dot(v,v),.001));
                    float along = dot(v, axis.xyz);
                    float cone = smoothstep(cosOuter, .978, along / d);
                    float fade = smoothstep(.08,.50,d) * (1.-smoothstep(source.w*.65,source.w,along));
                    light += exp(-sigma*(t+d)) * (cone * fade * NereidPhase(dot(-ray,v/d), .27) / (.24+d*d));
                }
                return light * stepLength * axis.w * _NereidPeerLampRadiance[lamp].rgb;
            }

            half4 FragScatter(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 uv = i.texcoord;

                float rawDepth = SampleSceneDepth(uv);
                float3 world = ComputeWorldSpacePosition(uv, rawDepth, UNITY_MATRIX_I_VP);
                float3 toPoint = world - _WorldSpaceCameraPos;
                float pathLength = length(toPoint);
                if (pathLength < .001)
                {
                    // A pixel cleared to the far plane reconstructs to the far plane,
                    // so the ray itself stays valid; fall back to the camera forward.
                    toPoint = -TransformWorldToViewDir(float3(0, 0, -1), false) * _NereidVolumetricDistance;
                    pathLength = _NereidVolumetricDistance;
                }
                float3 ray = toPoint / pathLength;
                float marchLength = min(pathLength, _NereidVolumetricDistance);

                int steps = (int)clamp(_NereidVolumetricSteps, 4., 48.);
                float dt = marchLength / steps;
                // Symmetric jitter stratifies the samples inside each interval; sampling
                // at the interval midpoint keeps the integral second-order, so step
                // boundaries no longer show as horizontal bands on open water.
                float jitter = NereidJitter(i.positionCS.xy) - .5;

                // Each shaft already integrates many depth samples. Use the four-tap
                // soft kernel in the volume and the profile's full filter on surfaces.
                ShadowSamplingData volumeShadow = GetMainLightShadowSamplingData();
                volumeShadow.softShadowQuality = SOFT_SHADOW_QUALITY_LOW;
                float3 sunUp = normalize(_NereidSunDirection.xyz);
                float sunPhase = NereidPhase(dot(ray, sunUp), _NereidSunPhase.x);
                float3 sigma = NereidExtinction();
                float3 scatterCoefficient = sigma * .0795775;
                float3 accumulated = 0;
                float3 gardenLight = lerp(_NereidSunRadiance.rgb,
                    dot(_NereidSunRadiance.rgb,float3(.21,.72,.07))*float3(.84,1.10,1.16),.55);
                bool gardenRay = _NereidGardenSunlight > .001 && _NereidSunRadiance.w > .001 &&
                    NereidRayThroughOpening(NereidSunFoot(_WorldSpaceCameraPos), NereidSunFoot(_WorldSpaceCameraPos+ray*marchLength));

                [loop]
                for (int step = 0; step < steps; step++)
                {
                    float t = (step + .5 + jitter) * dt;
                    if (t >= marchLength) break;
                    float3 p = _WorldSpaceCameraPos + ray * t;
                    float3 transmittance = exp(-sigma * t);
                    // Keep the contact with the surface crisp: the last metre of
                    // in-scatter would otherwise read as a translucent sheet over craft.
                    float surfaceFade = smoothstep(0., 1.5, marchLength - t);

                    float shadow = 1;
                    #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE) || defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    shadow = MainLightRealtimeShadow(TransformWorldToShadowCoord(p), GetMainLightShadowParams(), volumeShadow);
                    #endif
                    float depthFade = lerp(1., smoothstep(-26., -8., p.y), _NereidSunPhase.y);
                    float3 daylight = _NereidSunRadiance.rgb * _NereidSunRadiance.w *
                        (sunPhase * shadow * depthFade);
                    // Broad, slow surface light field: wide refracted patches that make
                    // the upper water read as a living mass instead of a flat gradient.
                    float surfaceField = lerp(1., smoothstep(-32., 4., p.y), _NereidSunPhase.y);
                    float patches = .55 + .45 * sin(dot(p.xz, float2(.055, .083)) - _Time.y * .11
                        + .6 * sin(p.x * .07 + _Time.y * .09));
                    daylight += _NereidSunRadiance.rgb * _NereidSunRadiance.w *
                        (sunPhase * shadow * surfaceField * patches * .35);
                    if (gardenRay)
                    {
                        float2 foot = NereidSunFoot(p);
                        half opening = NereidOpening(foot);
                        if (opening > .008)
                            daylight += gardenLight * (_NereidSunRadiance.w * shadow *
                                min(sunPhase + 1.9, 6.) * opening * NereidSunFolds(foot,_Time.y) *
                                _NereidGardenSunlight * 11.);
                    }

                    float3 lamps = 0;
                    // Helmet inspection lamp.
                    if (_NereidLampForward.w > 0.)
                    {
                        lamps += NereidLampScatter(p, ray, _NereidLampOriginRange.xyz, _NereidLampForward.xyz,
                            _NereidLampCone.x, _NereidLampCone.y, _NereidLampForward.w * float3(.91, .96, 1.));
                    }
                    // NEREID exterior work lamps.
                    UNITY_BRANCH if (NereidInWorkLightRange(p))
                    {
                        [unroll]
                        for (int w = 0; w < NEREID_WORK_LIGHT_COUNT; w++)
                        {
                            float4 source = _NereidWorkLightPositions[w];
                            float3 offset = p - source.xyz;
                            float fraction = dot(offset, offset) * source.w;
                            if (source.w <= 0. || fraction >= 1.) continue;
                            float attenuation = saturate(1. - fraction * fraction);
                            float4 axis = _NereidWorkLightDirections[w];
                            float4 radiance = _NereidWorkLightRadiance[w];
                            lamps += NereidLampScatter(p, ray, source.xyz, axis.xyz, axis.w,
                                axis.w + rcp(max(radiance.w, .001)), radiance.rgb * (attenuation * attenuation * _NereidWorkLightWaterScatter), .52);
                        }
                    }
                    // Raid searchlights on the hull.
                    if (_RaidLampsActive > .5)
                    {
                        [unroll]
                        for (int r = 0; r < 4; r++)
                        {
                            float4 origin = _RaidLampOrigins[r];
                            float4 axis = _RaidLampDirections[r];
                            float4 optics = _RaidLampOptics[r];
                            lamps += NereidLampScatter(p, ray, origin.xyz, axis.xyz,
                                optics.w, _RaidLampInnerCos[r], optics.rgb * axis.w);
                        }
                    }
                    accumulated += transmittance * scatterCoefficient * (daylight + lamps * _NereidLampScatterGain) * dt * surfaceFade;
                }
                // Red is chiefly absorbed by seawater. Suspended grains near a white
                // inspection light scatter a neutral spectrum; Beer extinction still tints its tail.
                float3 suspended = dot(scatterCoefficient,float3(.21,.72,.07)) * float3(.93,1.,1.05);
                [loop] for (int crew=0; crew<(int)_NereidPeerLampCount; crew++)
                    accumulated += CrewBeam(ray, marchLength, sigma, crew) * suspended * _NereidLampScatterGain;
                return half4(accumulated, marchLength);
            }
            ENDHLSL
        }

        // Full-resolution composite: apply the same Beer-Lambert transmittance to the
        // scene, restore the authored water column, and add the in-scattered light.
        Pass
        {
            Name "Composite"
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragComposite
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "NereidWaterColumn.hlsl"

            float _NereidTurbidity;
            float _NereidVolumetricDistance;
            float _NereidVisibilityFloor;
            float _NereidCoastHorizon;
            float4 _HalfTexel;
            float3 _NereidReefClarity;
            TEXTURE2D_X(_VolumetricColor);
            // Blit.hlsl already declares sampler_LinearClamp

            half4 FragComposite(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 uv = i.texcoord;
                half3 source = SAMPLE_TEXTURE2D_X(_VolumetricColor, sampler_LinearClamp, uv).rgb;

                float rawDepth = SampleSceneDepth(uv);
                float eyeDepth = LinearEyeDepth(rawDepth, _ZBufferParams);
                float3 world = ComputeWorldSpacePosition(uv, rawDepth, UNITY_MATRIX_I_VP);
                float3 toPoint = world - _WorldSpaceCameraPos;
                float opticalLength = length(toPoint);
                float pathLength = min(opticalLength, _NereidVolumetricDistance);
                float3 ray = toPoint / max(opticalLength, .0001);

                // Depth-aware upsample of the half-resolution in-scatter. A 1-2-1 tent
                // folded into the bilinear weights spans 4x4 half-res texels, which
                // resolves the per-pixel march jitter into a smooth gradient. Each tap
                // is weighted by how close its optical length is to the full-resolution
                // one, so lamp shafts do not bleed across silhouettes.
                float2 texel = _HalfTexel.xy;
                float2 centered = uv / texel - .5;
                float2 base = (floor(centered) + .5) * texel;
                float2 f = frac(centered);
                float4 wx = float4((1 - f.x) * .25, (1 - f.x) * .5 + f.x * .25, (1 - f.x) * .25 + f.x * .5, f.x * .25);
                float4 wy = float4((1 - f.y) * .25, (1 - f.y) * .5 + f.y * .25, (1 - f.y) * .25 + f.y * .5, f.y * .25);
                half3 inscatterSum = 0;
                float weightSum = 0;
                [unroll] for (int y = 0; y < 4; y++)
                {
                    [unroll] for (int x = 0; x < 4; x++)
                    {
                        half4 tap = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, base + float2(x - 1, y - 1) * texel);
                        float w = wx[x] * wy[y] / (1. + abs(tap.a - pathLength) * 2.5);
                        inscatterSum += tap.rgb * w;
                        weightSum += w;
                    }
                }
                half3 inscatter = inscatterSum / max(weightSum, .0001);

                // Continue analytical extinction beyond the last scattering sample without
                // stretching the marching steps or increasing their cost near the diver.
                half3 transmittance = NereidTransmittance(lerp(pathLength,opticalLength,_NereidCoastHorizon));
                half3 column = WaterColumnColor(ray, _NereidReefClarity.x);
                // Distant objects keep a floor of their own contrast, so the design's
                // detection range survives night and the defense blackout. That floor
                // belongs to the encounter range only: past it the column must win,
                // otherwise rock and hulls read as if they were see-through.
                half floorWeight = 1. - smoothstep(26., 52., pathLength);
                half3 contrast = max(transmittance, _NereidVisibilityFloor * floorWeight);
                half3 veiled = source * contrast + column * (1. - transmittance) + inscatter;
                // Eyes, lanterns and the backlit creature silhouettes are self-lit.
                // They keep their radiance instead of dissolving into the column.
                half brightest = max(source.r, max(source.g, source.b));
                half protect = smoothstep(1.05, 2.4, brightest)
                    * (1. - smoothstep(20., 40., pathLength));
                veiled = lerp(veiled, source + inscatter * .25, protect * .85);
                return half4(lerp(source, veiled, saturate(_NereidTurbidity)), 1);
            }
            ENDHLSL
        }
    }
}
