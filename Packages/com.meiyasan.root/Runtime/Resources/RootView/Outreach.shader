// Energy as event displays draw it: calorimeter towers and jet cones, for the outreach look.
//
// Unlit but shaded by how a face turns to the viewer, so a box and a cone read as solids; see-through,
// brighter at the outline. Each vertex says when it appears (uv1: x the time it is reached, ns;
// y how far it is from where it starts, metres): a tower when its first deposit is made, a cone
// growing out from the vertex at the speed of light. Drawn twice like the tracks: where nothing is
// in front, and where the (glass) detector is, a little fainter. As solid as the detector is made,
// but for what keeps some see-through (uv2.x 1: a tower's piece in a judgement's colour, or one
// standing in a reference), only so opaque (_RVSeeThroughOpacity, OutreachLayer.SeeThroughOpacity),
// so that the reference's end shows through it. No depth is written: what is drawn later lies over
// what was drawn before, in the order the layer draws them.
Shader "RootView/Outreach"
{
    Properties
    {
        _RVClock ("Clock (ns)", Float) = 1000000000000
        _RVHiddenOpacity ("Opacity where hidden", Range(0, 1)) = 0.85
        _RVSeeThroughOpacity ("Opacity kept see-through over a solid detector", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+10" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        float _RVGlassSolid; // the detector's Opacity above its half: 0 as see-through as the rest makes it, 1 solid (set for all by the detector)

        CBUFFER_START(UnityPerMaterial)
            float _RVClock;
            float _RVHiddenOpacity;
            float _RVSeeThroughOpacity; // how opaque what keeps see-through stays over a solid detector (set by OutreachLayer.SeeThroughOpacity)
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            half4 color : COLOR;
            float2 when : TEXCOORD1;
            float2 seeThrough : TEXCOORD2; // x: 1 keeps some see-through over a solid detector, 0 as solid as it
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float3 normalWS : TEXCOORD1;
            half4 color : COLOR;
            float2 when : TEXCOORD2;
            float seeThrough : TEXCOORD3;
        };

        Varyings Vert(Attributes input)
        {
            Varyings output;
            output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
            output.positionCS = TransformWorldToHClip(output.positionWS);
            output.normalWS = TransformObjectToWorldNormal(input.normalOS);
            output.color = input.color;
            output.when = input.when;
            output.seeThrough = input.seeThrough.x;
            return output;
        }

        half4 Shade(Varyings input, float opacity)
        {
            // Reached when light from its start would have got there: c = 0.2998 m/ns.
            if (input.when.y > (_RVClock - input.when.x) * 0.299792458) discard;
            float3 toViewer = unity_OrthoParams.w > 0.5 ? UNITY_MATRIX_V[2].xyz : normalize(GetCameraPositionWS() - input.positionWS);
            float facing = abs(dot(normalize(input.normalWS), toViewer));
            float edge = 1 - facing;
            half3 colour = input.color.rgb * (0.55 + 0.45 * facing) + input.color.rgb * 0.6 * edge * edge;
            // Towers and cones as solid as the detector is made (its Opacity): in the colour they have
            // seen over black, so the picture is the same and nothing shows through. What keeps some
            // see-through stays only so opaque: in that same colour over black, and the rest of what is
            // behind it showing through (the reference's end among it).
            float through = input.color.a * opacity * (0.75 + 0.25 * edge), solid = saturate(_RVGlassSolid);
            float kept = lerp(1.0, max(_RVSeeThroughOpacity, 0.05), saturate(input.seeThrough));
            return half4(colour * lerp(1.0, through / kept, solid), lerp(through, kept, solid));
        }
        ENDHLSL

        Pass
        {
            Name "Outreach"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings input) : SV_Target { return Shade(input, 1.0); }
            ENDHLSL
        }

        Pass
        {
            Name "OutreachHidden"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Greater
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings input) : SV_Target { return Shade(input, _RVHiddenOpacity); }
            ENDHLSL
        }
    }
}
