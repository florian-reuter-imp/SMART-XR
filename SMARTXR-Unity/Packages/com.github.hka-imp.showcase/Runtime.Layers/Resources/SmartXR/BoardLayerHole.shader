// Stanzt ein Loch ins Augenbild: schreibt Farbe und Alpha 0 und dazu Tiefe.
//
// WOZU
// ----
// Fuer die Tafel als Compositor-Ebene UNTER der Szene (Underlay). Der
// Compositor zeigt eine solche Ebene nur dort, wo das Augenbild durchsichtig
// ist. Dieses Viereck liegt genau auf der Tafel und macht das Augenbild dort
// durchsichtig. Weil es Tiefe schreibt, verdeckt es, was HINTER der Tafel
// steht; was DAVOR gezeichnet wird (Strahl, Controller, Roboter), malt
// darueber und deckt die Ebene ab. So verhaelt sich die Ebene wie ein Ding
// in der Welt und nicht wie ein Aufkleber auf der Brille.
//
// Schwarz und nicht nur Alpha 0: Die Szene geht vormultipliziert an den
// Compositor, und dort waere jede Restfarbe ein Schleier ueber der Tafel.
//
// Ein einfacher Vertex-Fragment-Shader ohne Beleuchtung laeuft in jeder
// Pipeline; unter URP ueber den LightMode SRPDefaultUnlit, wie
// SmartXR/Overlay. Die Stereo-Makros sind Pflicht: Ohne sie zeichnet
// Single-Pass-Instanced nur das linke Auge, und rechts saehe man die Ebene
// nicht.
Shader "Hidden/SmartXR/BoardLayerHole"
{
    SubShader
    {
        // Vor den uebrigen undurchsichtigen Dingen: Dann scheitert alles
        // dahinter am Tiefentest, statt erst gezeichnet und dann
        // ueberschrieben zu werden.
        Tags { "Queue" = "Geometry-10" "RenderType" = "Opaque" "IgnoreProjector" = "True" }

        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ZWrite On
            ZTest LEqual
            Cull Back
            Blend Off
            ColorMask RGBA

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                return fixed4(0, 0, 0, 0);
            }
            ENDCG
        }

        // Nur Tiefe, fuer Pipelines mit Tiefenvorlauf. Ohne diesen Durchgang
        // fehlte das Loch in der Tiefentextur, und was dahinter steht, kaeme
        // dort wieder zum Vorschein.
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask 0
            Cull Back

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                return 0;
            }
            ENDCG
        }
    }
}
