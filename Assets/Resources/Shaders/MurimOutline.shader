// 에픽 몬스터 테두리: 몸을 화면 기준으로 일정한 두께만큼 부풀린 뒷면을 빛나는 색으로 칠한다 (깜빡이며 숨 쉬듯)
Shader "Murim/Outline"
{
    Properties
    {
        _Color ("Color", Color) = (1, 0.8, 0.2, 1)
        _Width ("Width", Float) = 0.006
    }
    SubShader
    {
        Tags { "Queue" = "Geometry+10" "RenderType" = "Opaque" }
        Pass
        {
            Cull Front
            ZWrite On
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _Color;
            float _Width;
            struct v2f { float4 pos : SV_POSITION; };
            v2f vert (appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                float3 n = mul((float3x3)UNITY_MATRIX_IT_MV, v.normal);
                float2 off = TransformViewToProjection(n.xy);
                float len = max(1e-4, length(off));
                o.pos.xy += off / len * o.pos.w * _Width;
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                float p = 0.8 + 0.2 * sin(_Time.y * 6.0);
                return fixed4(_Color.rgb * p * 1.4, 1);
            }
            ENDCG
        }
    }
}
