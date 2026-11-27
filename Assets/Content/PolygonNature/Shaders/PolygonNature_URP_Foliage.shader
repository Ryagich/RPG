Shader "RPG/Polygon Nature/URP Foliage"
{
    Properties
    {
        _MainTexture("Texture", 2D) = "white" {}
        _ColorTint("Tint", Color) = (1,1,1,1)
        _Cutoff("Alpha cutoff", Range(0,1)) = 0.5
        _ColorMask("LOD color mask", 2D) = "white" {}
        _EmissionMask("LOD emission mask", 2D) = "white" {}
        _Emission("Emission map", 2D) = "white" {}
        _EmissionColor("Emission color", Color) = (0,0,0,0)
        _LODEmission("LOD emission", Color) = (0,0,0,0)
        _Tree_NoiseTexture("Tree wind noise", 2D) = "white" {}
        _Leaves_NoiseTexture("Leaf wind noise", 2D) = "white" {}
        _TextureSample0("Vine wind noise", 2D) = "white" {}
        _Big_Wave("Tree wave", Float) = 0
        _Big_Windspeed("Tree wind speed", Float) = 0
        _Big_WindAmount("Tree wind amount", Float) = 0
        _Small_Wave("Leaf wave", Float) = 0
        _Small_WindSpeed("Leaf wind speed", Float) = 0
        _Small_WindAmount("Leaf wind amount", Float) = 0
        _Wave("Vine wave", Float) = 0
        _WindSpeed("Vine wind speed", Float) = 0
        _Amount("Vine wind amount", Float) = 0
        [Enum(Tree,0,LOD,1,Vine,2)] _NatureMode("Plant type", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest" "DisableBatching"="True" }
        Cull Off
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        TEXTURE2D(_MainTexture); SAMPLER(sampler_MainTexture);
        TEXTURE2D(_ColorMask); SAMPLER(sampler_ColorMask);
        TEXTURE2D(_EmissionMask); SAMPLER(sampler_EmissionMask);
        TEXTURE2D(_Emission); SAMPLER(sampler_Emission);
        TEXTURE2D(_Tree_NoiseTexture); SAMPLER(sampler_Tree_NoiseTexture);
        TEXTURE2D(_Leaves_NoiseTexture); SAMPLER(sampler_Leaves_NoiseTexture);
        TEXTURE2D(_TextureSample0); SAMPLER(sampler_TextureSample0);
        CBUFFER_START(UnityPerMaterial)
        float4 _MainTexture_ST, _ColorMask_ST, _EmissionMask_ST, _Emission_ST;
        half4 _ColorTint, _EmissionColor, _LODEmission;
        float _Cutoff, _NatureMode, _Big_Wave, _Big_Windspeed, _Big_WindAmount;
        float _Small_Wave, _Small_WindSpeed, _Small_WindAmount, _Wave, _WindSpeed, _Amount;
        CBUFFER_END
        struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
        struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; half3 normalWS : TEXCOORD1; float2 uv : TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO };
        float WaveDenominator(float wave) { float d = 1.0 - wave; return abs(d) < 0.0001 ? (d < 0 ? -0.0001 : 0.0001) : d; }
        Varyings Vert(Attributes input)
        {
            Varyings o = (Varyings)0; UNITY_SETUP_INSTANCE_ID(input); UNITY_TRANSFER_INSTANCE_ID(input,o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            float3 p = input.positionOS.xyz;
            if (_NatureMode < 0.5)
            {
                float smallUV = (p.x + _Time.y * _Small_WindSpeed) / WaveDenominator(_Small_Wave);
                float small = (SAMPLE_TEXTURE2D_LOD(_Leaves_NoiseTexture, sampler_Leaves_NoiseTexture, smallUV.xx, 0).r - 0.5) * (1-input.color.r);
                float bigUV = (_Time.y * _Big_Windspeed) / WaveDenominator(_Big_Wave);
                float big = _Big_WindAmount * (SAMPLE_TEXTURE2D_LOD(_Tree_NoiseTexture, sampler_Tree_NoiseTexture, bigUV.xx, 0).r - 0.5) * (1-input.color.b);
                p.x += _Small_WindAmount * small + big;
            }
            else if (_NatureMode > 1.5)
            {
                float windUV = (_Time.y * _WindSpeed) / WaveDenominator(_Wave);
                float3 wind = SAMPLE_TEXTURE2D_LOD(_TextureSample0, sampler_TextureSample0, windUV.xx, 0).rgb * (_Amount * (1-input.color.r) / -60.0);
                p.xy += wind.xz;
            }
            VertexPositionInputs pos = GetVertexPositionInputs(p); o.positionCS=pos.positionCS; o.positionWS=pos.positionWS;
            o.normalWS=TransformObjectToWorldNormal(input.normalOS); o.uv=input.uv; return o;
        }
        half4 SamplePlant(Varyings input, out half3 emission)
        {
            half4 tex = SAMPLE_TEXTURE2D(_MainTexture,sampler_MainTexture,TRANSFORM_TEX(input.uv,_MainTexture));
            clip(tex.a-_Cutoff);
            if (_NatureMode > 0.5 && _NatureMode < 1.5)
            {
                half4 mask=SAMPLE_TEXTURE2D(_ColorMask,sampler_ColorMask,TRANSFORM_TEX(input.uv,_ColorMask));
                half4 emask=SAMPLE_TEXTURE2D(_EmissionMask,sampler_EmissionMask,TRANSFORM_TEX(input.uv,_EmissionMask));
                emission=lerp(_LODEmission.rgb,half3(0,0,0),emask.rgb);
                tex.rgb*=lerp(_ColorTint.rgb,half3(1,1,1),mask.rgb);
            }
            else { tex.rgb*=_ColorTint.rgb; emission=_NatureMode < 0.5 ? SAMPLE_TEXTURE2D(_Emission,sampler_Emission,TRANSFORM_TEX(input.uv,_Emission)).rgb * _EmissionColor.rgb : half3(0,0,0); }
            return tex;
        }
        half4 Frag(Varyings input) : SV_Target
        {
            UNITY_SETUP_INSTANCE_ID(input); half3 emission; half4 albedo=SamplePlant(input,emission);
            half3 n=normalize(input.normalWS); Light light=GetMainLight(TransformWorldToShadowCoord(input.positionWS));
            half3 illumination=SampleSH(n)+light.color * saturate(dot(n,light.direction)) * light.distanceAttenuation * light.shadowAttenuation;
            #if defined(_ADDITIONAL_LIGHTS)
            uint count=GetAdditionalLightsCount(); for(uint i=0;i<count;i++){Light l=GetAdditionalLight(i,input.positionWS);illumination+=l.color*saturate(dot(n,l.direction))*l.distanceAttenuation*l.shadowAttenuation;}
            #endif
            return half4(albedo.rgb*illumination+emission,1);
        }
        float3 _LightDirection;
        float3 _LightPosition;
        Varyings ShadowVert(Attributes input)
        {
            Varyings o=Vert(input);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
            float3 lightDirectionWS=normalize(_LightPosition-o.positionWS);
            #else
            float3 lightDirectionWS=_LightDirection;
            #endif
            o.positionCS=TransformWorldToHClip(ApplyShadowBias(o.positionWS,normalize(o.normalWS),lightDirectionWS));
            #if UNITY_REVERSED_Z
            o.positionCS.z=min(o.positionCS.z,o.positionCS.w*UNITY_NEAR_CLIP_VALUE);
            #else
            o.positionCS.z=max(o.positionCS.z,o.positionCS.w*UNITY_NEAR_CLIP_VALUE);
            #endif
            return o;
        }
        half4 ShadowFrag(Varyings input) : SV_Target { half3 e; SamplePlant(input,e); return 0; }
        ENDHLSL
        Pass
        {
            Name "ForwardLit" Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster" Tags { "LightMode"="ShadowCaster" } ZWrite On ColorMask 0
            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly" Tags { "LightMode"="DepthOnly" } ZWrite On ColorMask 0
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing
            ENDHLSL
        }
    }
}
