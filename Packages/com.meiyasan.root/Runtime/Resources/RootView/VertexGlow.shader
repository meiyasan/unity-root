// The light where the collision happens, for the outreach look: a white-hot point with a soft glow of its
// own colour around it, of a size on screen (pixels) that grows with its strength. It lights when the clock
// reaches the collision, with a flash that settles (in about _RVGlowFade ns of the event: half a second at the
// pace played) into a steady glow, as strong as _RVGlowLight says (0 none, 1 the strongest), for as long as
// the event is shown. Added to what is behind it (black stays black), and drawn over the detector: nothing
// hides where the event begins.
Shader "RootView/VertexGlow"
{
    Properties
    {
        _RVClock ("Clock (ns)", Float) = 1000000000000
        _RVGlowFade ("Flash settles in (ns)", Float) = 3
        _RVGlowLight ("Strength", Range(0, 1)) = 0.6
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
                float _RVGlowLight;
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
                float2 at : TEXCOORD0;       // from the middle, 1 at the glow's edge
                float2 when : TEXCOORD1;     // x: the collision's time; y: how much of the flash is left, 0 to 1
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float4 here = TransformWorldToHClip(TransformObjectToWorld(input.positionOS.xyz));
                float since = _RVClock - input.when.x;
                float flare = since >= 0 ? exp(-since / max(_RVGlowFade, 0.05)) : 0;
                float grow = 0.8 + 0.7 * flare; // wider at the moment of the collision, settling to its steady size
                float radius = 0.5 * max(input.when.y, 2.0) * grow;
                here.xy += input.corner * radius * max(_RVPictureScale, 1.0) * 2.0 / _ScreenParams.xy * here.w;
                output.positionCS = here;
                output.color = input.color;
                output.at = input.corner;
                output.when = float2(input.when.x, flare);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                if (input.when.x > _RVClock || _RVGlowLight <= 0.001) discard; // not yet, or no light
                float d = length(input.at);
                // a hot core an eighth of the glow across, white at its middle, and a halo that fades to nothing at the edge
                float core = saturate((0.12 - d) / 0.04);
                float edge = saturate(1.0 - d);
                float halo = (1.2 * exp(-d * d * 8.0) + 0.8 * exp(-d * d * 40.0)) * edge * edge;
                // steady as strong as asked, and brighter still while the flash lasts
                float bright = _RVGlowLight * (1.4 + 2.2 * input.when.y);
                half3 colour = lerp(input.color.rgb * halo, half3(1, 1, 1), core) * input.color.a * bright;
                return half4(colour, 1);
            }
            ENDHLSL
        }
    }
}
