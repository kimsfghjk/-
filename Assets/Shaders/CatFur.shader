// M13: procedural cat coat for the ithappy Kitty mesh (URP).
// Patterns are evaluated in BIND-POSE object space (stored in UV1 by Editor/OneOff/M13CatFur) so stripes stay
// glued to the body while the skeleton animates. Bind space: +z = head, -z = tail, +y = up, x = sides.
// Region constants below match Kitty_001 (z -0.40..0.22, y 0..0.30, half width ~0.06).
Shader "StrayGodHand/CatFur"
{
    Properties
    {
        _BaseColor ("Tint (corpse decay multiplies this)", Color) = (1,1,1,1)
        _ColorA ("Coat", Color) = (0.45,0.38,0.3,1)
        _ColorB ("Stripe / dark markings", Color) = (0.12,0.1,0.09,1)
        _ColorP ("Patch (second colour)", Color) = (0.8,0.45,0.2,1)
        _ColorW ("White markings", Color) = (0.95,0.94,0.9,1)
        _ColorPink ("Ear / nose skin", Color) = (0.85,0.55,0.55,1)
        _StripeStrength ("Stripe strength", Range(0,1)) = 0.8
        _StripeFreq ("Stripe frequency", Float) = 110
        _StripeWarp ("Stripe warp", Float) = 3
        _PatchAmount ("Patch amount", Range(0,1)) = 0
        _WhiteChest ("White chest", Range(0,1)) = 0
        _WhiteBelly ("White belly", Range(0,1)) = 0
        _WhitePaws ("White paws", Range(0,1)) = 0
        _WhiteMuzzle ("White muzzle", Range(0,1)) = 0
        _WhiteBlaze ("White forehead blaze", Range(0,1)) = 0
        _WhiteTailTip ("White tail tip", Range(0,1)) = 0
        _Wrap ("Light wrap (fur softness)", Range(0,1)) = 0.35
        _RimStrength ("Fur rim light", Range(0,1)) = 0.35
        _Sheen ("Fur sheen", Range(0,0.5)) = 0.08
        _Seed ("Pattern seed", Float) = 0
        _ColorEye ("Iris", Color) = (0.7,0.8,0.2,1)
        _EyeScale ("Eye size", Float) = 1
        _Char ("Scorch (fire, 0..1)", Range(0,1)) = 0
        _Ember ("Ember glow (fire, 0..1)", Range(0,1)) = 0
        _Roast ("Roast (spit, 0..1 golden brown + glaze)", Range(0,1)) = 0
        _Frost ("Frost (0..1 icy coat)", Range(0,1)) = 0
        _Shock ("Shock X-ray flash (0/1)", Range(0,1)) = 0
        _EyeLostL ("Left eye (x<0) put out (0/1)", Range(0,1)) = 0
        _EyeLostR ("Right eye (x>0) put out (0/1)", Range(0,1)) = 0
        _EyeOpen ("Eyelids open (0 closed .. 1 open)", Range(0,1)) = 1
        _Pupil ("Pupil width (0.15 slit .. 0.9 round)", Range(0.1,1)) = 0.42
        _ShellK ("Fur shell height (0 skin .. 1 tips, set per draw by CatFurShells)", Range(0,1)) = 0
        _FurLength ("Fur length (object units)", Float) = 0.007
        _ShellCount ("Fur shell count (instanced shells: layer = (instance + 1) / count)", Float) = 10
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor, _ColorA, _ColorB, _ColorP, _ColorW, _ColorPink;
            half _StripeStrength, _StripeFreq, _StripeWarp, _PatchAmount;
            half _WhiteChest, _WhiteBelly, _WhitePaws, _WhiteMuzzle, _WhiteBlaze, _WhiteTailTip;
            half _Wrap, _RimStrength, _Sheen, _Seed, _EyeScale, _Char, _Ember, _Roast, _Frost, _Shock, _EyeLostL, _EyeLostR, _EyeOpen, _Pupil, _ShellK, _FurLength, _ShellCount;
            half4 _ColorEye;
        CBUFFER_END
        // M21 wound marks (set per renderer through a MaterialPropertyBlock by CatWounds): xyz = bind pos, w = radius;
        // info.x = kind (0 stab, 1 bald, 2 burn, 3 frostbite, 4 scrape, 5 acid melt), info.y = random.
        float4 _WoundPos[12];
        float4 _WoundInfo[12];
        float _WoundCount;

        float hash13(float3 p)
        {
            p = frac(p * 0.1031);
            p += dot(p, p.zyx + 31.32);
            return frac((p.x + p.y) * p.z);
        }
        float vnoise(float3 p)
        {
            float3 i = floor(p), f = frac(p);
            f = f * f * (3.0 - 2.0 * f);
            float n000 = hash13(i), n100 = hash13(i + float3(1,0,0)), n010 = hash13(i + float3(0,1,0)), n110 = hash13(i + float3(1,1,0));
            float n001 = hash13(i + float3(0,0,1)), n101 = hash13(i + float3(1,0,1)), n011 = hash13(i + float3(0,1,1)), n111 = hash13(i + float3(1,1,1));
            return lerp(lerp(lerp(n000, n100, f.x), lerp(n010, n110, f.x), f.y),
                        lerp(lerp(n001, n101, f.x), lerp(n011, n111, f.x), f.y), f.z);
        }

        // Shared shell coverage test so DepthNormals writes normals exactly where ForwardLit keeps a shell.
        void CatFurClipShells(float3 bindPos, float3 normalWS, float3 positionWS, float shellK)
        {
        #ifdef _FURSHELL
            float3 sp = bindPos + _Seed * 1.7;
            float strand = vnoise(sp * 1500.0) * 0.7 + vnoise(sp * 240.0) * 0.3;
            float facing = saturate(dot(normalize(normalWS), GetWorldSpaceNormalizeViewDir(positionWS)));
            clip(strand - (0.28 + shellK * 0.5 + smoothstep(0.3, 0.75, facing) * 0.45));
            clip(0.3 - (_Char * 1.5 + _Roast + _Frost + _Shock));
        #endif
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            // _CLUSTER_LIGHT_LOOP is Unity 6's replacement for the old _FORWARD_PLUS keyword:
            // it drives URP's LIGHT_LOOP_BEGIN in both Forward and Forward+ renderers.
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_local _ _FURSHELL // runtime-only keyword (CatFurShells): must not be stripped from builds
            #pragma multi_compile_instancing // M28: CatFurShells draws all shells of a cat as one instanced call
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float3 bindPos : TEXCOORD1; float3 bindNormal : TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 bindPos : TEXCOORD2;
                float3 bindNormal : TEXCOORD3;
            #ifdef _FURSHELL
                float shellK : TEXCOORD4;
            #endif
            #ifdef _ADDITIONAL_LIGHTS_VERTEX
                half3 vertexLight : TEXCOORD5;
            #endif
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 posOS = v.positionOS.xyz;
            #ifdef _FURSHELL
                // M27 shell fur: each layer is pushed out along the normal, tips droop a little.
                // M28: instanced, the layer comes from the instance index (one draw per cat instead of one per shell)
                #ifdef UNITY_INSTANCING_ENABLED
                float k = (unity_InstanceID + 1.0) / max(_ShellCount, 1.0);
                #else
                float k = _ShellK;
                #endif
                o.shellK = k;
                posOS += normalize(v.normalOS) * (_FurLength * k);
                posOS.y -= _FurLength * k * k * 0.35;
            #endif
                VertexPositionInputs pi = GetVertexPositionInputs(posOS);
                o.positionCS = pi.positionCS;
                o.positionWS = pi.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.bindPos = v.bindPos;
                o.bindNormal = v.bindNormal;
            #ifdef _ADDITIONAL_LIGHTS_VERTEX
                o.vertexLight = VertexLighting(pi.positionWS, o.normalWS);
            #endif
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 p = i.bindPos;
                float3 sp = p + _Seed * 1.7;
                float nFine = vnoise(sp * 260.0);
                float nMid = vnoise(sp * 60.0);
                float nBig = vnoise(sp * 22.0);
            #ifdef _FURSHELL
                // Strand thinning, facing fade and burnt/frozen shell clipping are shared with DepthNormals.
                CatFurClipShells(p, i.normalWS, i.positionWS, i.shellK);
            #endif

                // ---- regions (bind space) ----
                float head = smoothstep(0.115, 0.135, p.z) * smoothstep(0.165, 0.185, p.y);
                float tail = 1.0 - smoothstep(-0.20, -0.15, p.z);
                float tailTip = 1.0 - smoothstep(-0.36, -0.32, p.z);
                float paws = 1.0 - smoothstep(0.035, 0.065, p.y);
                float torso = smoothstep(-0.20, -0.15, p.z) * (1.0 - smoothstep(0.10, 0.12, p.z));
                float belly = (1.0 - smoothstep(0.10, 0.15, p.y)) * (1.0 - smoothstep(0.03, 0.05, abs(p.x))) * torso;
                float chest = smoothstep(0.075, 0.10, p.z) * (1.0 - smoothstep(0.19, 0.215, p.y)) * smoothstep(0.08, 0.12, p.y) * (1.0 - smoothstep(0.035, 0.055, abs(p.x)));
                float muzzle = smoothstep(0.175, 0.195, p.z) * (1.0 - smoothstep(0.235, 0.255, p.y));
                float blaze = head * (1.0 - smoothstep(0.006, 0.014, abs(p.x))) * smoothstep(0.235, 0.26, p.y);

                // ---- tabby stripes: bands around the body, warped by noise ----
                float phase = p.z * _StripeFreq + (nMid - 0.5) * _StripeWarp + p.y * 25.0;
                float bands = smoothstep(0.42, 0.62, sin(phase) * 0.5 + 0.5);
                float side = smoothstep(0.012, 0.04, abs(p.x)) + smoothstep(0.02, 0.05, abs(p.x));
                float legRings = smoothstep(0.42, 0.62, sin(p.y * _StripeFreq * 1.4 + nMid * 2.0) * 0.5 + 0.5) * (1.0 - smoothstep(0.10, 0.16, p.y)) * (1.0 - paws);
                float tailRings = smoothstep(0.4, 0.6, sin(p.z * _StripeFreq * 1.7) * 0.5 + 0.5) * tail;
                float dorsal = (1.0 - smoothstep(0.0, 0.012, abs(p.x))) * smoothstep(0.17, 0.25, p.y) * torso;
                float forehead = head * smoothstep(0.24, 0.27, p.y) * smoothstep(0.5, 0.75, sin(p.x * 420.0) * 0.5 + 0.5);
                float cheek = head * (1.0 - smoothstep(0.235, 0.255, p.y)) * smoothstep(0.03, 0.045, abs(p.x)) * smoothstep(0.5, 0.75, sin(p.z * 260.0 + p.y * 60.0) * 0.5 + 0.5);
                float stripe = saturate(bands * saturate(side) * torso + legRings + tailRings + dorsal + forehead * 0.9 + cheek * 0.6) * _StripeStrength;

                half3 col = _ColorA.rgb;
                float patch = smoothstep(0.52, 0.62, nBig) * _PatchAmount;
                col = lerp(col, _ColorP.rgb, patch);
                col = lerp(col, _ColorB.rgb, stripe);

                // ---- white markings with ragged noisy edges ----
                float w = max(max(chest * _WhiteChest, belly * _WhiteBelly), max(paws * _WhitePaws, muzzle * _WhiteMuzzle));
                w = max(w, max(blaze * _WhiteBlaze, tailTip * _WhiteTailTip));
                w = smoothstep(0.42, 0.58, w + (nMid - 0.5) * 0.35);
                col = lerp(col, _ColorW.rgb, w);

                // ---- skin: inner ears + nose ----
                float ear = smoothstep(0.255, 0.27, p.y) * smoothstep(0.02, 0.03, abs(p.x)) * smoothstep(0.12, 0.14, p.z) * (1.0 - smoothstep(0.17, 0.19, p.z));
                float noseW = (p.y - 0.2245) * 0.8; // small inverted triangle on the muzzle tip
                float nose = smoothstep(0.209, 0.213, p.z) * (1.0 - smoothstep(noseW - 0.0015, noseW, abs(p.x))) * step(0.0, noseW) * (1.0 - smoothstep(0.236, 0.238, p.y));
                col = lerp(col, _ColorPink.rgb * 0.8, ear * 0.7);
                col = lerp(col, _ColorPink.rgb * 0.75, nose);
            #ifdef _FURSHELL
                clip(0.5 - max(ear, nose));
            #endif

                // ---- painted eyes on the mesh's own front-facing eye bumps (x=+-0.022, y=0.2425, z~0.19-0.20) ----
                // projected along +z so both eyes look forward; round iris, soft vertical-oval pupil, glint, thin dark rim.
                float eyeFront = smoothstep(0.176, 0.184, p.z);
                float eyeSign = p.x >= 0.0 ? 1.0 : -1.0;
                // only surfaces that face forward (keeps the eye from smearing onto the side of the head)
                float3 bn = normalize(i.bindNormal + 1e-5);
                eyeFront *= smoothstep(0.45, 0.7, dot(bn, normalize(float3(eyeSign * 0.35, 0.0, 0.94))));
                float2 e = float2((p.x - eyeSign * 0.0215) / (0.0115 * _EyeScale), (p.y - 0.2425) / (0.011 * _EyeScale));
                float d = length(e);
                half3 furCol = col;
                float inEye = (1.0 - smoothstep(0.92, 1.0, d)) * eyeFront;
            #ifdef _FURSHELL
                clip(0.3 - (1.0 - smoothstep(1.05, 1.4, d)) * eyeFront);
            #endif
                float liner = smoothstep(0.9, 1.0, d) * (1.0 - smoothstep(1.08, 1.2, d)) * eyeFront;
                col = lerp(col, col * 0.3, liner * 0.85);
                half3 irisCol = lerp(_ColorEye.rgb * 1.15, _ColorEye.rgb * 0.55, smoothstep(0.2, 0.95, d));
                float pupil = 1.0 - smoothstep(0.85, 1.0, length(float2(e.x / _Pupil, e.y / 0.82)));
                irisCol = lerp(irisCol, half3(0.02, 0.02, 0.025), pupil);
                float glint = 1.0 - smoothstep(0.14, 0.22, length(e - float2(-0.32 * eyeSign, 0.36)));
                float glint2 = 1.0 - smoothstep(0.05, 0.1, length(e - float2(0.28 * eyeSign, -0.3)));
                irisCol = lerp(irisCol, half3(1, 1, 1), max(glint, glint2 * 0.7));
                col = lerp(col, irisCol, inEye);
                // M27 eyelids: the upper lid slides down (blink / sleep / content half-lids); closed = a dark smiling line
                float lidY = lerp(-0.25, 1.15, saturate(_EyeOpen)) - e.x * e.x * 0.35;
                float lid = smoothstep(lidY - 0.05, lidY + 0.05, e.y) * (1.0 - smoothstep(1.0, 1.12, d)) * eyeFront;
                col = lerp(col, furCol * 0.9, lid);
                float lidLine = (1.0 - smoothstep(0.03, 0.11, abs(e.y - lidY))) * (1.0 - smoothstep(0.92, 1.05, d)) * eyeFront * step(_EyeOpen, 0.98);
                col = lerp(col, furCol * 0.18, lidLine * 0.9);
                inEye *= 1.0 - lid;
                // M23: a put-out eye is an empty bloody socket with a trail of blood down the cheek
                float eyeGone = p.x < 0.0 ? _EyeLostL : _EyeLostR;
                if (eyeGone > 0.5)
                {
                    float sock = (1.0 - smoothstep(0.75, 1.15, d)) * eyeFront;
                    float trail = (1.0 - smoothstep(0.006, 0.009 + nFine * 0.004, abs(p.x - eyeSign * 0.0215))) * step(p.y, 0.2425)
                                * (1.0 - smoothstep(0.2, 0.235, 0.2425 - p.y + 0.2)) * smoothstep(0.17, 0.185, p.z);
                    col = lerp(col, half3(0.5, 0.03, 0.03), saturate(trail * 0.9 + sock));
                    col = lerp(col, half3(0.06, 0.0, 0.0), (1.0 - smoothstep(0.35, 0.8, d)) * eyeFront);
                    inEye = 0.0;
                }

                // fur clumping
                col *= 1.0 + (nFine - 0.5) * 0.16 + (nMid - 0.5) * 0.08;
                col *= _BaseColor.rgb;

                // ---- roast (M19): fur turns golden-brown, darker in the crevices (coarse noise), glazed below
                if (_Roast > 0.001)
                {
                    half3 roastCol = lerp(half3(0.45, 0.2, 0.07), half3(0.8, 0.47, 0.17), smoothstep(0.25, 0.75, nMid))
                                   * (0.85 + nFine * 0.3);
                    col = lerp(col, roastCol, saturate(_Roast) * (1.0 - inEye * 0.3));
                }

                // ---- wound marks (M21), glued to bind space
                float woundGloss = 0.0;
                // Short-circuit: an unwounded cat (the common case) skips the whole 12-slot loop on every shell.
                if (_WoundCount > 0.5)
                {
                    int wc = min((int)_WoundCount, 12);
                    for (int wi = 0; wi < wc; wi++)
                    {
                        float4 wp = _WoundPos[wi];
                        float kind = _WoundInfo[wi].x;
                        float3 dv = p - wp.xyz;
                        float edge = (nMid - 0.5) * 0.5;
                        float dd = length(dv) / wp.w + edge;
                        float blot = 1.0 - smoothstep(0.55, 1.0, dd);
                        if (kind < 0.5)
                        {
                            // stab: dark hole, bloody ring, a trickle running down (bind -y)
                            float hole = 1.0 - smoothstep(0.15, 0.35, dd);
                            float drip = (1.0 - smoothstep(0.0, wp.w * (0.25 + nFine * 0.2), abs(dv.x + dv.z * 0.2)))
                                       * step(dv.y, 0.0) * (1.0 - smoothstep(wp.w * 1.5, wp.w * 4.0, -dv.y));
                            col = lerp(col, half3(0.45, 0.03, 0.03), saturate(blot * 0.9 + drip * 0.85));
                            col = lerp(col, half3(0.08, 0.0, 0.0), hole);
                            woundGloss += saturate(blot + drip);
                        }
                        else if (kind < 1.5)
                        {
                            // fur ripped out: raw pink skin, red dots
                            half3 raw = lerp(half3(0.85, 0.45, 0.42), half3(0.7, 0.15, 0.12), step(0.8, nFine));
                            col = lerp(col, raw, blot);
                            woundGloss += blot * 0.6;
                #ifdef _FURSHELL
                            clip(0.4 - blot);
                #endif
                        }
                        else if (kind < 2.5)
                        {
                            // burn blister: black crust, angry red rim
                            float rim = saturate(blot - (1.0 - smoothstep(0.35, 0.7, dd)));
                            col = lerp(col, half3(0.6, 0.12, 0.06), rim);
                            col = lerp(col, half3(0.05, 0.03, 0.02), 1.0 - smoothstep(0.3, 0.7, dd));
                        }
                        else if (kind < 3.5)
                        {
                            // frostbite: pale bluish-white, purple edge
                            col = lerp(col, half3(0.45, 0.3, 0.5), blot);
                            col = lerp(col, half3(0.85, 0.9, 0.97), 1.0 - smoothstep(0.2, 0.65, dd));
                        }
                        else if (kind > 4.5)
                        {
                            // acid melt: slimy yellow-green rim, raw dissolving flesh, bone showing through in the middle
                            float rim = saturate(blot - (1.0 - smoothstep(0.55, 0.85, dd)));
                            col = lerp(col, half3(0.55, 0.6, 0.12), rim * 0.9);
                            float flesh = 1.0 - smoothstep(0.5, 0.8, dd);
                            col = lerp(col, lerp(half3(0.55, 0.06, 0.05), half3(0.8, 0.3, 0.25), nFine), flesh);
                            float bone = (1.0 - smoothstep(0.18, 0.4, dd + (nMid - 0.5) * 0.3));
                            col = lerp(col, half3(0.9, 0.86, 0.75) * (0.8 + nFine * 0.3), bone);
                            woundGloss += blot * 1.3;
                        }
                        else
                        {
                            // scrape: streaky red abrasion
                            float streak = step(0.5, frac(dv.z / wp.w * 3.0 + nFine));
                            col = lerp(col, lerp(half3(0.6, 0.1, 0.08), half3(0.8, 0.35, 0.3), streak), blot);
                        }
                    }
                }

                // ---- scorch (M16): burnt patches spread over the noise field as _Char rises. Charcoal fur,
                // raw singed-red rim around each patch, glowing ember cracks while _Ember is on.
                float ch = _Char * 1.15;
                float charMask = 0.0;
                float charEdge = 0.0;
                half3 emberGlow = half3(0, 0, 0);
                if (_Char > 0.001)
                {
                    float cn = vnoise(sp * 30.0) * 0.6 + vnoise(sp * 90.0) * 0.4;
                    charMask = smoothstep(cn - 0.02, cn + 0.12, ch);
                    charEdge = smoothstep(cn - 0.14, cn - 0.01, ch) * (1.0 - charMask);
                    half3 charCol = lerp(half3(0.03, 0.026, 0.024), half3(0.1, 0.085, 0.075), nFine);
                    col = lerp(col, half3(0.42, 0.11, 0.07) * (0.6 + nMid * 0.4), charEdge * 0.85);
                    col = lerp(col, charCol, charMask);
                    // sparse cracks: thin lines of one noise, only where a second, coarser noise is high
                    float crack = (1.0 - smoothstep(0.0, 0.035, abs(vnoise(sp * 70.0) - 0.5)))
                                * smoothstep(0.5, 0.7, vnoise(sp * 18.0 + 7.3)) * charMask;
                    emberGlow = half3(1.0, 0.32, 0.05) * (crack * 2.2 + charEdge * 0.9) * _Ember;
                }
                float eyeGlow = inEye * (1.0 - charMask);

                // ---- frost (M21): the coat ices over, frozen spikes of fur, bluish-white
                float frost = 0.0;
                if (_Frost > 0.001)
                {
                    frost = saturate(_Frost);
                    half3 iceCol = lerp(half3(0.62, 0.78, 0.92), half3(0.92, 0.97, 1.0), nFine) * lerp(1.0, 0.85, nMid);
                    col = lerp(col, lerp(col * half3(0.7, 0.85, 1.05), iceCol, 0.75), frost);
                }

                // ---- lighting (wrapped diffuse = soft fur, + ambient, rim, sheen) ----
                float3 N = normalize(i.normalWS);
                float3 V = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                float ndl = dot(N, mainLight.direction);
                float wrap = saturate((ndl + _Wrap) / (1.0 + _Wrap));
                half3 diffuse = mainLight.color * (wrap * mainLight.shadowAttenuation);
                half3 ambient = SampleSH(N);
            #ifdef _FURSHELL
                col *= lerp(0.88, 1.02, i.shellK); // deeper layers sit in the coat's own shadow (M29: gentle, a strong step reads as grain)
            #endif
                half3 lit = col * (diffuse + ambient);

                // ---- URP additional lights (alley neon, VFX point lights) with the same fur wrap ----
            #if defined(_ADDITIONAL_LIGHTS)
                // InputData exists for LIGHT_LOOP_BEGIN: the Forward+ cluster path reads normalizedScreenSpaceUV.
                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.normalWS = N;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                uint pixelLightCount = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(pixelLightCount)
                    Light addLight = GetAdditionalLight(lightIndex, i.positionWS);
                    float nl = dot(N, addLight.direction);
                    float addWrap = saturate((nl + _Wrap) / (1.0 + _Wrap));
                    lit += col * addLight.color * (addWrap * addLight.distanceAttenuation);
                LIGHT_LOOP_END
            #elif defined(_ADDITIONAL_LIGHTS_VERTEX)
                lit += col * i.vertexLight;
            #endif

                float fres = pow(1.0 - saturate(dot(N, V)), 3.0);
                lit += col * fres * _RimStrength * (ambient + mainLight.color * 0.5 * mainLight.shadowAttenuation);
                float3 H = normalize(mainLight.direction + V);
                lit += mainLight.color * pow(saturate(dot(N, H)), 12.0) * _Sheen * mainLight.shadowAttenuation * (0.5 + nFine);
                // roast glaze: tight glossy highlight of the fat, gone where it charred
                lit += mainLight.color * pow(saturate(dot(N, H)), 48.0) * saturate(_Roast) * 0.6 * (1.0 - charMask) * mainLight.shadowAttenuation;
                lit = lerp(lit, col, eyeGlow * 0.45); // eyes are glossy/self-lit
                lit += emberGlow;
                // wet wounds glisten; ice sparkles and gets a cold rim
                lit += mainLight.color * pow(saturate(dot(N, H)), 60.0) * saturate(woundGloss) * 0.5 * mainLight.shadowAttenuation;
                float sparkle = step(0.93, vnoise(sp * 400.0 + _Time.y * 0.5)) * frost;
                lit += (mainLight.color * pow(saturate(dot(N, H)), 30.0) * 0.8 + sparkle * 1.5 + fres * half3(0.5, 0.7, 1.0) * 0.6) * frost;

                // ---- electrocution X-ray (M21): body turns dark blue, the skeleton lights up
                if (_Shock > 0.5)
                {
                    float spine = (1.0 - smoothstep(0.004, 0.009, abs(p.x))) * smoothstep(0.16, 0.18, p.y) * (1.0 - smoothstep(0.215, 0.235, p.y))
                                * smoothstep(-0.22, -0.18, p.z) * (1.0 - smoothstep(0.12, 0.14, p.z));
                    float ribs = step(0.55, frac(p.z * 60.0)) * torso * smoothstep(0.08, 0.1, p.y) * (1.0 - smoothstep(0.2, 0.22, p.y))
                               * (1.0 - smoothstep(0.04, 0.055, abs(p.x)));
                    float3 hc = float3(0.0, 0.232, 0.17);
                    float skullD = length((p - hc) / float3(0.045, 0.04, 0.05));
                    float skull = head * smoothstep(0.55, 0.7, skullD) * (1.0 - smoothstep(0.85, 1.0, skullD));
                    float sockets = head * (1.0 - smoothstep(0.009, 0.013, length(float2(abs(p.x) - 0.0215, p.y - 0.2425)))) * eyeFront;
                    float legBones = (1.0 - smoothstep(0.1, 0.13, p.y)) * (1.0 - tail) * step(0.6, frac(p.x * 45.0 + 0.3));
                    float tailBone = tail * step(0.7, frac(p.z * 90.0));
                    float bones = saturate(spine + ribs * 0.8 + skull + legBones * 0.6 + tailBone * 0.6);
                    bones *= 1.0 - sockets;
                    lit = lerp(half3(0.02, 0.05, 0.16), half3(0.85, 0.95, 1.0) * 1.6, bones) + fres * half3(0.2, 0.4, 1.0);
                }
                return half4(lit, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0 Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float3 _LightPosition;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(v.normalOS);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDirectionWS = normalize(_LightPosition - positionWS);
            #else
                float3 lightDirectionWS = _LightDirection;
            #endif
                float4 cs = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
            #if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE * cs.w);
            #else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE * cs.w);
            #endif
                o.positionCS = cs;
                return o;
            }
            half4 frag(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask R Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings vert(Attributes v) { Varyings o; o.positionCS = TransformObjectToHClip(v.positionOS.xyz); return o; }
            half4 frag(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }

        // URP SSAO (Source: DepthNormals) needs this pass to reconstruct normals & depth for the cats.
        // The shell layers are drawn imperatively with Graphics.RenderMeshInstanced, which bypasses the
        // SRP prepass, so this pass only ever runs for the real (base) cat renderers, writing their
        // un-offset normals and depth — exactly what SSAO needs.
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float3 normalWS = NormalizeNormalPerPixel(i.normalWS);
            #if defined(_GBUFFER_NORMALS_OCT)
                // 8-bit octahedron encoding, matching URP's own Lit DepthNormals output.
                float2 octNormalWS = saturate(PackNormalOctQuadEncode(normalWS) * 0.5 + 0.5);
                return half4(PackFloat2To888(octNormalWS), 0.0);
            #else
                return half4(normalWS, 0.0);
            #endif
            }
            ENDHLSL
        }
    }
    FallBack Off
}
