// Zeichnet obenauf: ZTest Always (Vorgabe), kein Tiefenschreiben, Queue Overlay.
//
// _ZTest schaltet das um: 8 = Always (obenauf), 4 = LessEqual (gewoehnlich
// verdeckt). Gesetzt ueber VisualMaterial.SetFramesInFront, die globale
// Einstellung der Schau ("Frames: in front").
//
// WOZU
// ----
// Befund aus der Brille am 12.11.: "ui Elemente in vorderes layer. damit man
// die einblendungen sieht und sie nicht im inneren der roboter liegen".
// Dreibeine sitzen in Gelenken, also im Netz des Roboters, und ein
// gewoehnliches Material verschwindet dort. Dieses Material nicht.
//
// Ein einfacher Vertex-Fragment-Shader ohne Beleuchtung laeuft in jeder
// Pipeline; unter URP ueber den LightMode SRPDefaultUnlit. Vertexfarben
// werden mitgenommen, damit ein LineRenderer sie nutzen kann, und _MainTex
// erlaubt gestrichelte Linien ueber eine gekachelte Textur.
Shader "SmartXR/Overlay"
{
    Properties
    {
        _BaseColor ("Color", Color) = (1, 1, 1, 1)
        _MainTex ("Texture", 2D) = "white" {}
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("ZTest", Float) = 8
    }
    SubShader
    {
        Tags { "Queue" = "Overlay" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ZTest [_ZTest]
            ZWrite Off
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed4 _BaseColor;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.color = v.color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                return tex2D(_MainTex, i.uv) * _BaseColor * i.color;
            }
            ENDCG
        }
    }
}
