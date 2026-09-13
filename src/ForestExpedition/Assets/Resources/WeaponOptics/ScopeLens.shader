Shader "ForestExpedition/ScopeLens"
{
    Properties
    {
        _MainTex ("Live optic world", 2D) = "black" {}
        _LensActive ("Live image enabled", Float) = 0
        _Alignment ("Eye alignment", Float) = 0
        _EyeOffset ("Eye offset", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="HDRenderPipeline" "RenderType"="Opaque" "Queue"="Geometry+20" }
        Pass
        {
            Tags { "LightMode"="ForwardOnly" }
            Cull Off ZWrite On ZTest LEqual
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_TexelSize;
                float4 _EyeOffset;
                float _LensActive, _Alignment;
            CBUFFER_END
            struct Attributes { float3 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes input)
            { Varyings output; output.positionCS=TransformObjectToHClip(input.positionOS); output.uv=input.uv; return output; }
            float4 Frag(Varyings input) : SV_Target
            {
                float2 p=input.uv*2-1; clip(.999-dot(p,p));
                float2 uv=input.uv;
                #if UNITY_UV_STARTS_AT_TOP
                if (_MainTex_TexelSize.y<0) uv.y=1-uv.y;
                #endif
                float3 scene=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,uv).rgb;
                float aperture=1-smoothstep(.68,.98,length(p+_EyeOffset.xy*.55));
                float edge=1-smoothstep(.85,1,length(p));
                float hair=max(1-smoothstep(.002,.007,abs(p.x)),1-smoothstep(.002,.007,abs(p.y)));
                hair*=step(.045,length(p))*step(length(p),.63);
                float ticks=(1-smoothstep(.003,.008,abs(frac(abs(p.y)*10+.5)-.5)))*step(abs(p.x),.028)*step(abs(p.y),.42);
                float center=1-smoothstep(.006,.013,length(p));
                scene*=1-saturate(max(hair,ticks))*.94;
                scene=lerp(scene,float3(.12,.011,.005),center*.85);
                float3 idle=float3(.006,.016,.021)+(pow(saturate(1-length(p-float2(-.35,.42))),8)*float3(.01,.028,.035));
                float3 color=lerp(idle,scene*aperture*edge,_LensActive*saturate(_Alignment*3));
                return float4(color,1);
            }
            ENDHLSL
        }
    }
}
