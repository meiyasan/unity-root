// The interaction point, for the outreach look: a small white-hot point with a soft glow of its own
// colour around it, of a fixed size on screen. It flashes when the clock reaches the collision and
// dies away (in _RVGlowFade ns of the event: about half a second at the pace played), so that it marks
// the moment of the collision, not the whole event. Added to what is behind it (black stays black), and
// drawn over the detector: nothing hides where the event begins.
Shader "RootView/VertexGlow"
{
    Properties
    {
        _RVClock ("Clock (ns)", Float) = 1000000000000
        _RVGlowFade ("Fades in (ns)", Float) = 3
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+60" }

        Pass
        {
            Name "VertexGlow"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            Blend One One
            ZWrite Off
            ZTest Always
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float _RVPictureScale; // a picture drawn larger than the view it is of: how many of its pixels make one of the view's (0 or 1: none)

            CBUFFER_START(UnityPerMaterial)
                float _RVClock;
                float _RVGlowFade;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 corner : TEXCOORD0;   // which corner: -1 or +1 each way
                float2 when : TEXCOORD1;     // x: the collision's time, ns; y: the glow's diameter, pixels
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 at : TEXCOORD0;       // from the middle, 1 at the glow's edge as it is when settled
                float2 when : TEXCOORD1;     // x: the collision's time; y: how much of the flash is left, 0 to 1
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float4 here = TransformWorldToHClip(TransformObjectToWorld(input.positionOS.xyz));
                float since = _RVClock - input.when.x;
                float flare = since >= 0 ? exp(-since / max(_RVGlowFade, 0.05)) : 0;
                float grow = 0.5 + 2.0 * flare; // wide at the moment of the collision, shrinking as it dies
                float radius = 0.5 * max(input.when.y, 2.0) * grow;
                here.xy += input.corner * radius * max(_RVPictureScale, 1.0) * 2.0 / _ScreenParams.xy * here.w;
                output.positionCS = here;
                output.color = input.color;
                output.at = input.corner * grow;
                output.when = float2(input.when.x, flare);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                if (input.when.x > _RVClock || input.when.y < 0.01) discard; // not yet, or over
                float d = length(input.at);
                // a hot core an eighth of the glow across, white at its middle, and a halo that fades to nothing at the edge
                float core = saturate((0.12 - d) / 0.04);
                float edge = saturate(1.0 - d);
                float halo = (1.2 * exp(-d * d * 8.0) + 0.8 * exp(-d * d * 40.0)) * edge * edge;
                float bright = 2.5 * input.when.y;
                half3 colour = lerp(input.color.rgb * halo, half3(1, 1, 1), core) * input.color.a * bright;
                return half4(colour, 1);
            }
            ENDHLSL
        }
    }
}
