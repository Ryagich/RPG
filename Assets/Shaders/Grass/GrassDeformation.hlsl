#ifndef RPG_GRASS_DEFORMATION_INCLUDED
#define RPG_GRASS_DEFORMATION_INCLUDED
Texture2D<float4> _RpgGrassField;
SamplerState sampler_RpgGrassField;
Texture2D<float4> _RpgGrassVisibleField;
Texture2D<float2> _RpgGrassTrail;
SamplerState sampler_RpgGrassTrail;
Texture2D<float2> _RpgGrassCenterPhase;
SamplerState sampler_RpgGrassCenterPhase;
float4 _RpgGrassRecovery; // unused, angular frequency, linear filtering supported, centre flattening
float4 _RpgGrassField_TexelSize;
float4 _RpgGrassFieldRect; // xy = world minimum XZ, z = inverse size, w = enabled
float4 _RpgGrassBend; // horizontal, downward, height tolerance, max blade height

float3 RpgGrassOffsetFromField(float3 positionWS, float2 uv, float4 field, float tipMask)
{
    float relativeHeight = positionWS.y - field.a / field.b;
    float heightMask = smoothstep(-_RpgGrassBend.z, 0, relativeHeight)
        * (1 - smoothstep(_RpgGrassBend.w, _RpgGrassBend.w + _RpgGrassBend.z, relativeHeight));
    float mask = saturate(tipMask) * heightMask;
    // Recovery was evaluated per texel before filtering, including recontact.
    float2 direction = _RpgGrassVisibleField.SampleLevel(sampler_RpgGrassField, uv, 0).rg;
    float2 trail = _RpgGrassTrail.SampleLevel(sampler_RpgGrassTrail, uv, 0);
    float2 horizontal = direction * (_RpgGrassBend.x * mask);
    // Approximate a bend about the ground rather than shearing the blade flat.
    float height = max(0, relativeHeight);
    float horizontalLength = length(horizontal);
    horizontal *= min(1, height * 0.8 / max(horizontalLength, 0.0001));
    float down = (height - sqrt(max(0, height * height - dot(horizontal, horizontal))))
        * saturate(_RpgGrassBend.y);
    // The centre is pressed towards the ground separately from the side bend.
    // Keep its horizontal reach within the renderer bounds reserved for bending.
    float centerPressure = trail.y;
    float storedAmplitude;
    if (_RpgGrassRecovery.z > 0.5)
    {
        centerPressure = _RpgGrassTrail.SampleLevel(sampler_RpgGrassField, uv, 0).y;
        storedAmplitude = _RpgGrassCenterPhase.SampleLevel(sampler_RpgGrassField, uv, 0).y;
    }
    else
        storedAmplitude = _RpgGrassCenterPhase.SampleLevel(sampler_RpgGrassCenterPhase, uv, 0).y;
    float centerAmplitude = centerPressure > 0.00001 ? saturate(storedAmplitude / centerPressure) : 0;
    float flatten = saturate(centerPressure * _RpgGrassRecovery.w) * mask;
    // Do not magnify uncertainty if neighbouring projected directions cancel.
    float directionScale = max(length(direction), max(field.b * centerAmplitude, 0.0001));
    float2 centerDirection = direction / directionScale * centerAmplitude;
    horizontal = lerp(horizontal, centerDirection * min(height, max(0, _RpgGrassBend.x)), flatten);
    down = lerp(down, height, flatten);
    return float3(horizontal.x, -down, horizontal.y);
}

float3 RpgGrassOffset(float3 positionWS, float3 sampleWS, float tipMask)
{
    if (_RpgGrassFieldRect.w < 0.5 || tipMask <= 0) return 0;
    float2 uv = (sampleWS.xz - _RpgGrassFieldRect.xy) * _RpgGrassFieldRect.z;
    if (any(uv <= 0) || any(uv >= 1)) return 0;
    float4 field = _RpgGrassField.SampleLevel(sampler_RpgGrassField, uv, 0);
    if (field.b < 0.001) return 0;
    return RpgGrassOffsetFromField(positionWS, uv, field, tipMask);
}

// A tall plant shares the grass interaction field but bends around its own root.
// Sampling the crown footprint lets contact away from the stem affect the plant as a whole.
float3 RpgTallPlantOffset(float3 positionWS, float3 rootWS, float3 tipWS,
    float3 radiusXWS, float3 radiusZWS, float rigidFrom)
{
    if (_RpgGrassFieldRect.w < 0.5) return 0;
    float3 rootToTip = tipWS - rootWS;
    float plantHeight = length(rootToTip);
    if (plantHeight <= 0.0001) return 0;

    float totalStrength = 0;
    float3 weightedOffset = 0;
    [unroll]
    for (int x = -2; x <= 2; x++)
    {
        [unroll]
        for (int z = -2; z <= 2; z++)
        {
            if (x * x + z * z > 4) continue;
            float3 sampleWS = rootWS + radiusXWS * (x * 0.5) + radiusZWS * (z * 0.5);
            float2 uv = (sampleWS.xz - _RpgGrassFieldRect.xy) * _RpgGrassFieldRect.z;
            if (any(uv <= 0) || any(uv >= 1)) continue;
            float4 field = _RpgGrassField.SampleLevel(sampler_RpgGrassField, uv, 0);
            if (field.b < 0.001) continue;
            float relativeHeight = tipWS.y - field.a / field.b;
            float heightMask = smoothstep(-_RpgGrassBend.z, 0, relativeHeight)
                * (1 - smoothstep(_RpgGrassBend.w, _RpgGrassBend.w + _RpgGrassBend.z, relativeHeight));
            float strength = field.b * heightMask;
            if (strength <= 0) continue;
            weightedOffset += RpgGrassOffsetFromField(tipWS, uv, field, 1) * strength;
            totalStrength += strength;
        }
    }
    if (totalStrength <= 0) return 0;

    // Blend neighbouring responses so their independent contact and recovery clocks
    // cannot cause a sudden switch of direction or height.
    float3 tipOffset = weightedOffset / totalStrength;
    float3 targetTip = rootToTip + tipOffset;
    float3 up = rootToTip / plantHeight;
    float weight = saturate(dot(positionWS - rootWS, up) / (plantHeight * max(0.05, rigidFrom)));
    float3 horizontalOffset = tipOffset - up * dot(tipOffset, up);
    float3 axis = cross(up, horizontalOffset);
    float axisLength = length(axis);
    if (axisLength <= 0.00001) return tipOffset * weight;
    axis /= axisLength;
    // The sideways displacement tends to zero smoothly even when the compressed
    // tip approaches the root, where normalizing targetTip is unstable.
    float angle = asin(saturate(axisLength / plantHeight));
    float s, c;
    sincos(angle * weight, s, c);
    float3 relative = positionWS - rootWS;
    float3 rotated = relative * c + cross(axis, relative) * s + axis * dot(axis, relative) * (1 - c);
    float tipS, tipC;
    sincos(angle, tipS, tipC);
    float3 rotatedTip = rootToTip * tipC + cross(axis, rootToTip) * tipS
        + axis * dot(axis, rootToTip) * (1 - tipC);
    // The existing grass response may compress the tip as well as tilt it.
    return rotated - relative + (targetTip - rotatedTip) * weight;
}
#endif
