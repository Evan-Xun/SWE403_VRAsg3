Shader "Kitchen/GlazedSurface" {
Properties { _MainTex("Surface",2D)="white" {} _Tint("Tint",Color)=(1,1,1,1) }
SubShader { Tags{"RenderType"="Opaque"} Pass {
CGPROGRAM
#pragma vertex vert
#pragma fragment frag
#include "UnityCG.cginc"
sampler2D _MainTex;float4 _Tint;
struct Out {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;float3 n:TEXCOORD1;float3 v:TEXCOORD2;};
Out vert(appdata_base i){Out o;o.pos=UnityObjectToClipPos(i.vertex);o.uv=i.texcoord.xy;o.n=UnityObjectToWorldNormal(i.normal);o.v=_WorldSpaceCameraPos-mul(unity_ObjectToWorld,i.vertex).xyz;return o;}
fixed4 frag(Out i):SV_Target{float3 n=normalize(i.n),l=normalize(float3(-.35,.85,-.45));float d=saturate(dot(n,l));float spec=pow(saturate(dot(n,normalize(l+normalize(i.v)))),32);return float4(tex2D(_MainTex,i.uv).rgb*_Tint.rgb*(.65+.35*d)+spec*.12,1);}
ENDCG
} } }
