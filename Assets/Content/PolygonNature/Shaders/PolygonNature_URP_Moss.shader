Shader "RPG/Polygon Nature/URP Moss"
{
    Properties
    {
        _Texture("Base texture", 2D) = "white" {}
        _MossTexture("Moss texture", 2D) = "white" {}
        _Mask("Top mask", 2D) = "white" {}
        _Black("Side mask", 2D) = "black" {}
        _FallOff("Falloff", Range(0,100)) = 100
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Cull Back
        Pass
        {
            Name "ForwardLit" Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_Texture); SAMPLER(sampler_Texture);
            TEXTURE2D(_MossTexture); SAMPLER(sampler_MossTexture);
            TEXTURE2D(_Mask); SAMPLER(sampler_Mask);
            TEXTURE2D(_Black); SAMPLER(sampler_Black);
            CBUFFER_START(UnityPerMaterial)
            float4 _Texture_ST, _MossTexture_ST;
            float _FallOff;
            CBUFFER_END
            struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS:SV_POSITION; float3 positionWS:TEXCOORD0; half3 normalWS:TEXCOORD1; float2 uv:TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO };
            Varyings Vert(Attributes v) { Varyings o=(Varyings)0; UNITY_SETUP_INSTANCE_ID(v); UNITY_TRANSFER_INSTANCE_ID(v,o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); VertexPositionInputs p=GetVertexPositionInputs(v.positionOS.xyz); o.positionCS=p.positionCS; o.positionWS=p.positionWS; o.normalWS=TransformObjectToWorldNormal(v.normalOS); o.uv=v.uv; return o; }
            half4 Frag(Varyings i):SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i); half3 n=normalize(i.normalWS); float3 w=pow(abs(n),_FallOff); w/=dot(w,float3(1,1,1))+0.00001;
                float3 sg=sign(n); float mask=SAMPLE_TEXTURE2D(_Black,sampler_Black,i.positionWS.zy*float2(sg.x,1)).r*w.x;
                mask+=SAMPLE_TEXTURE2D(_Mask,sampler_Mask,i.positionWS.xz*float2(sg.y,1)).r*max(0,w.y*sg.y);
                mask+=SAMPLE_TEXTURE2D(_Black,sampler_Black,i.positionWS.xz*float2(sg.y,1)).r*max(0,-w.y*sg.y);
                mask+=SAMPLE_TEXTURE2D(_Black,sampler_Black,i.positionWS.xy*float2(-sg.z,1)).r*w.z;
                half3 albedo=lerp(SAMPLE_TEXTURE2D(_Texture,sampler_Texture,TRANSFORM_TEX(i.uv,_Texture)).rgb,SAMPLE_TEXTURE2D(_MossTexture,sampler_MossTexture,TRANSFORM_TEX(i.uv,_MossTexture)).rgb,mask);
                Light l=GetMainLight(TransformWorldToShadowCoord(i.positionWS)); half3 lighting=SampleSH(n)+l.color*saturate(dot(n,l.direction))*l.distanceAttenuation*l.shadowAttenuation;
                #if defined(_ADDITIONAL_LIGHTS)
                uint count=GetAdditionalLightsCount(); for(uint j=0;j<count;j++){Light a=GetAdditionalLight(j,i.positionWS);lighting+=a.color*saturate(dot(n,a.direction))*a.distanceAttenuation*a.shadowAttenuation;}
                #endif
                return half4(albedo*lighting,1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
}
