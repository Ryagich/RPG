#ifndef RPG_GRASS_DEFORMATION_INCLUDED
#define RPG_GRASS_DEFORMATION_INCLUDED
Texture2D<float4> _RpgGrassField;
SamplerState sampler_RpgGrassField;
Texture2D<float4> _RpgGrassVisibleField;
Texture2D<float2> _RpgGrassTrail;
SamplerState sampler_RpgGrassTrail;
Texture2D<float2> _RpgGrassCenterPhase;
SamplerState sampler_RpgGrassCenterPhase;
float4 _RpgGrassRecovery; // hold duration, angular frequency, linear filtering supported, centre flattening
float4 _RpgGrassField_TexelSize;
float4 _RpgGrassFieldRect; // xy = world minimum XZ, z = inverse size, w = enabled
float4 _RpgGrassBend; // horizontal, downward, height tolerance, max blade height

float3 RpgGrassOffset(float3 positionWS, float3 sampleWS, float tipMask)
{
    if (_RpgGrassFieldRect.w < 0.5 || tipMask <= 0) return 0;
    float2 uv = (sampleWS.xz - _RpgGrassFieldRect.xy) * _RpgGrassFieldRect.z;
    if (any(uv <= 0) || any(uv >= 1)) return 0;
    float4 field = _RpgGrassField.SampleLevel(sampler_RpgGrassField, uv, 0);
    if (field.b < 0.001) return 0;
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
#endif
