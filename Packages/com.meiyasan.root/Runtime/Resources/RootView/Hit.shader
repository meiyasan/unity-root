// Hits: where the detector scored a particle. Each is a round mark at the place of the hit, that
// appears when the clock reaches the hit's time — with a brief flare while the event plays, so that a
// shower is seen arriving — and stays. Fainter where the detector is in front of it. Its size is a
// size in the detector, larger as the view comes closer, within a least and a most on screen; or a
// fixed size on screen (_RVHitWorld 0).
Shader "RootView/Hit"
{
    Properties
    {
        _RVHitTime ("Clock (ns)", Float) = 1000000000000
        _RVHitFlare ("Flare lasts (ns; 0 none)", Float) = 0
        _RVHitFlareGrow ("Flaring, larger by at most", Float) = 0.6
        _RVHitWorld ("Diameter in the world (m; 0 fixed on screen)", Float) = 0
        _RVHitAsked ("Diameter asked (pixels), that the marks' sizes are shares of", Float) = 7
        _RVHitLeast ("Least diameter on screen (pixels)", Float) = 2
        _RVHitMost ("Most diameter on screen (pixels)", Float) = 24
        _RVHiddenOpacity ("Opacity behind the detector", Range(0, 1)) = 0.35
        _RVDecodeSRGB ("Colours are sRGB numbers, to decode (the plain look)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+25" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Colours.hlsl"

        float _RVPictureScale; // a picture drawn larger than the view it is of: how many of its pixels make one of the view's (0 or 1: none)

        float _RVGlassSolid; // the detector's Opacity above its half: 0 as see-through as the rest makes it, 1 solid (set for all by the detector)
        float4 _RVGlass;     // x: 1 while the outreach look is on (the detector as glass)

        CBUFFER_START(UnityPerMaterial)
            float _RVHitTime;
            float _RVHitFlare;      // ns the flare takes to settle; 0: none (the event does not play)
            float _RVHiddenOpacity;
            float _RVDecodeSRGB; // 1: the marks' colours are sRGB numbers, as their chips show them (the plain look); 0: used as they are (the outreach look)
            float _RVHitFlareGrow;  // how much larger a mark is as it flares, at most (0.6: 1.6 times)
            float _RVHitWorld;      // a mark's diameter in the world, m, the detector's scale with it; 0: its size in pixels whatever the zoom
            float _RVHitAsked;      // the diameter asked, pixels: a mark's own size (a quiet one's, a picked one's) is a share of it
            float _RVHitLeast;      // the least and the most a mark's diameter is on screen as it scales, the view's pixels
            float _RVHitMost;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float2 corner : TEXCOORD0;   // which corner of the mark: -1 or +1 each way
            float2 when : TEXCOORD1;     // x: time, ns; y: diameter, pixels (below zero: a ring of that diameter); in the world, its share of the size asked
            half4 color : COLOR;
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            half4 color : COLOR;
            float3 mark : TEXCOORD0;     // xy: pixels from the mark's middle; z: its radius, pixels
            float2 when : TEXCOORD1;     // x: time, ns; y: how much it flares now, 0 to 1
            float open : TEXCOORD2;      // 1: a ring (what the reconstruction missed), 0: a full mark
        };

        Varyings Vert(Attributes input)
        {
            Varyings output;
            float4 here = TransformWorldToHClip(TransformObjectToWorld(input.positionOS.xyz));
            // Just arrived, while the event plays: larger and a little lighter, settling in the time the flare lasts.
            float since = _RVHitTime - input.when.x;
            float flare = since >= 0 && _RVHitFlare > 0 ? exp(-since / max(_RVHitFlare, 1e-6)) : 0;
            float picture = max(_RVPictureScale, 1.0);
            float diameter = max(abs(input.when.y), 1.0);
            if (_RVHitWorld > 0)
            {
                // The view's pixels a metre makes at the hit's depth: the projection's scale up the screen over the depth (w,
                // the distance along the view in perspective; 1, with the scale one over the half height, in orthographic),
                // the picture's pixels back into the view's — as the offset below turns them into the picture's, so that a
                // mark is its size in the world in a picture saved larger or a Game view shrunk. (The scale is the length of
                // the projection's second row: flipped for a texture, or turned with a screen, it is still the one.) The
                // mark's world size so, within the least and the most on screen; a quiet mark, or a picked one, keeps its
                // share of it at any zoom.
                float perMetre = 0.5 * _ScreenParams.y * length(UNITY_MATRIX_P._m10_m11) / max(here.w, 1e-4) / picture;
                float share = abs(input.when.y) / max(_RVHitAsked, 1e-3);
                diameter = clamp(_RVHitWorld * perMetre, _RVHitLeast, max(_RVHitMost, _RVHitLeast)) * share;
            }
            // A ring (what the reconstruction missed) is a line round nothing: under seven pixels it is not seen as one.
            if (input.when.y < 0) diameter = max(diameter, 7.0);
            float radius = 0.5 * diameter * (1.0 + _RVHitFlareGrow * flare);
            output.open = input.when.y < 0 ? 1.0 : 0.0;
            float reach = radius + 1.0; // a pixel more, for the soft edge
            here.xy += input.corner * reach * picture * 2.0 / _ScreenParams.xy * here.w; // sizes are in the view's pixels
            output.positionCS = here;
            output.color = input.color;
            // The plain look's colours are those of their chips in the windows, sRGB numbers: decoded, or they
            // come out pale. (The outreach look's are used as they are: its picture was set by eye that way.)
            if (_RVDecodeSRGB > 0.5) output.color.rgb = (half3)RVFromSRGB(input.color.rgb);
            output.mark = float3(input.corner * reach, radius);
            output.when = float2(input.when.x, flare);
            return output;
        }

        // solid: how far the mark is drawn as what it has seen over black, nothing through it (the detector's
        // Opacity above its half).
        half4 Shade(Varyings input, float opacity, float solid)
        {
            if (input.when.x > _RVHitTime) discard; // not yet
            float cover = saturate((input.mark.z + 0.5 - length(input.mark.xy)) * max(_RVPictureScale, 1.0));
            // a ring: nothing inside, a line a pixel and a half wide left at the edge
            if (input.open > 0.5) cover *= saturate((length(input.mark.xy) - (input.mark.z - 1.5)) * max(_RVPictureScale, 1.0));
            // Flaring, a quarter of the way to white at most: its colour (a judgement's, a collision's) still read as it.
            half3 colour = lerp(input.color.rgb, half3(1, 1, 1), 0.25 * input.when.y);
            // As solid as the detector is made (its Opacity); its round edge stays soft.
            // (In the colour it has seen over black: the same picture, nothing through it.)
            float through = input.color.a * opacity;
            return half4(colour * lerp(1.0, through, solid), lerp(through, 1.0, solid) * cover);
        }
        ENDHLSL

        Pass
        {
            Name "Hit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings input) : SV_Target { return Shade(input, 1.0, saturate(_RVGlassSolid)); }
            ENDHLSL
        }

        Pass
        {
            Name "HitHidden"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Greater
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            // Behind a part of the plain detector a mark is fainter, down to nothing: the solid rule is the glass's
            // (through glass nothing is behind anything), and made a faint mark a dark, opaque one here.
            half4 Frag(Varyings input) : SV_Target { return Shade(input, _RVHiddenOpacity, _RVGlass.x > 0.5 ? saturate(_RVGlassSolid) : 0.0); }
            ENDHLSL
        }
    }
}
