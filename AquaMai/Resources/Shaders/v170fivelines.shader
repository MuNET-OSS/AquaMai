Shader "AquaMai/v170BG/FiveLines" {
	Properties {
		_AnimationUV ("AnimationUV", Vector) = (0,-0.1,0,0)
		_Texture0 ("Texture 0", 2D) = "white" {}
		_ClipMinX ("ClipMinX", Float) = 0
		_ClipMaxX ("ClipMaxX", Float) = 1
		_ClipMinY ("ClipMinY", Float) = 0
		_ClipMaxY ("ClipMaxY", Float) = 1
		_min ("min", Float) = 0.4
		_TimeOffset ("TimeOffset", Float) = 0
		_max ("max", Float) = 1
		_IsVisible ("IsVisible", Float) = 1
		[HideInInspector] _texcoord ("", 2D) = "white" {}
	}
	SubShader {
		LOD 100
		Tags { "QUEUE" = "AlphaTest" "RenderType" = "Transparent" }
		Pass {
			Name "Unlit"
			LOD 100
			Tags { "LIGHTMODE" = "FORWARDBASE" "QUEUE" = "AlphaTest" "RenderType" = "Transparent" }
			Blend OneMinusDstColor One, OneMinusDstColor One
			ZWrite Off
			Cull Off
			CGPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			
			#include "UnityCG.cginc"
			struct v2f
			{
				float4 position : SV_POSITION0;
				float4 texcoord : TEXCOORD0;
				float4 texcoord1 : TEXCOORD1;
				float4 texcoord2 : TEXCOORD2;
			};
			struct fout
			{
				float4 sv_target : SV_Target0;
			};
			float _TimeOffset;
			float2 _AnimationUV;
			float _min;
			float _max;
			float _IsVisible;
			float4 _Texture0_ST;
			float _ClipMaxX;
			float _ClipMinX;
			float _ClipMaxY;
			float _ClipMinY;
			sampler2D _Texture0;
			
			v2f vert(appdata_full v)
			{
				v2f o;
				float4 tmp0;
				float4 tmp1;
				tmp0 = v.vertex.yyyy * unity_ObjectToWorld._m01_m11_m21_m31;
				tmp0 = unity_ObjectToWorld._m00_m10_m20_m30 * v.vertex.xxxx + tmp0;
				tmp0 = unity_ObjectToWorld._m02_m12_m22_m32 * v.vertex.zzzz + tmp0;
				tmp0 = tmp0 + unity_ObjectToWorld._m03_m13_m23_m33;
				tmp1 = tmp0.yyyy * unity_MatrixVP._m01_m11_m21_m31;
				tmp1 = unity_MatrixVP._m00_m10_m20_m30 * tmp0.xxxx + tmp1;
				tmp1 = unity_MatrixVP._m02_m12_m22_m32 * tmp0.zzzz + tmp1;
				tmp0 = unity_MatrixVP._m03_m13_m23_m33 * tmp0.wwww + tmp1;
				o.position = tmp0;
				o.texcoord.xy = v.texcoord.xy;
				o.texcoord.zw = float2(0.0, 0.0);
				tmp1.xyz = v.vertex.yyy * unity_ObjectToWorld._m01_m11_m21;
				tmp1.xyz = unity_ObjectToWorld._m00_m10_m20 * v.vertex.xxx + tmp1.xyz;
				tmp1.xyz = unity_ObjectToWorld._m02_m12_m22 * v.vertex.zzz + tmp1.xyz;
				o.texcoord1.xyz = unity_ObjectToWorld._m03_m13_m23 * v.vertex.www + tmp1.xyz;
				o.texcoord1.w = 0.0;
				tmp0.y = tmp0.y * _ProjectionParams.x;
				tmp1.xzw = tmp0.xwy * float3(0.5, 0.5, 0.5);
				o.texcoord2.zw = tmp0.zw;
				o.texcoord2.xy = tmp1.zz + tmp1.xw;
				return o;
			}
			fout frag(v2f inp)
			{
				fout o;
				float4 tmp0;
				float4 tmp1;
				float4 tmp2;
				float4 tmp3;
				tmp0.x = inp.texcoord1.y + inp.texcoord1.x;
				tmp0.x = tmp0.x + inp.texcoord1.z;
				tmp0.x = tmp0.x * 0.0008333 + _Time.y;
				tmp0.x = tmp0.x + _TimeOffset;
				tmp0.xy = tmp0.xx * _AnimationUV;
				tmp0.z = inp.texcoord.y * 2.21;
				tmp0.z = tmp0.y * 8.0 + tmp0.z;
				tmp0.xy = inp.texcoord.xy * float2(1.0, 0.08) + tmp0.xy;
				tmp1 = tex2D(_Texture0, tmp0.xy);
				tmp0.x = tmp1.z - _min;
				tmp0.y = frac(tmp0.z);
				tmp1 = tmp0.yyyy - float4(0.0058442, 0.2105287, 0.3742733, 0.5555505);
				tmp0.yz = tmp0.yy - float2(0.7134508, 0.8187076);
				tmp0.yz = tmp0.yz * float2(9.500574, 5.515951);
				tmp1 = saturate(tmp1 * float4(4.885568, 6.107072, 5.516413, 6.333111));
				tmp2.xyz = tmp1.xxx * float3(0.0, 0.1504069, 0.9621772) + float3(1.0, 0.4392157, 0.0);
				tmp3.xyz = float3(0.4037348, 0.3960785, 1.0) - tmp2.xyz;
				tmp2.xyz = tmp1.yyy * tmp3.xyz + tmp2.xyz;
				tmp3.xyz = float3(0.5764706, 1.0, 0.9623892) - tmp2.xyz;
				tmp1.xyz = tmp1.zzz * tmp3.xyz + tmp2.xyz;
				tmp2.xyz = float3(0.3285867, 0.9811321, 0.3814958) - tmp1.xyz;
				tmp1.xyz = tmp1.www * tmp2.xyz + tmp1.xyz;
				tmp2.xyz = float3(1.0, 0.9682271, 0.4386792) - tmp1.xyz;
				tmp0.y = saturate(tmp0.y);
				tmp0.z = max(tmp0.z, 0.0);
				tmp1.xyz = tmp0.yyy * tmp2.xyz + tmp1.xyz;
				tmp2.xyz = float3(1.0, 0.4373046, 0.0) - tmp1.xyz;
				tmp1.xyz = tmp0.zzz * tmp2.xyz + tmp1.xyz;
				tmp0.y = _max - _min;
				tmp0.y = 1.0 / tmp0.y;
				tmp0.x = saturate(tmp0.y * tmp0.x);
				tmp0.y = tmp0.x * -2.0 + 3.0;
				tmp0.x = tmp0.x * tmp0.x;
				tmp0.z = tmp0.x * tmp0.y;
				tmp0.x = -tmp0.y * tmp0.x + 1.0;
				tmp0.x = _IsVisible * tmp0.x + tmp0.z;
				tmp1.w = 1.0;
				tmp0 = tmp0.xxxx * tmp1 + float4(-0.0, -0.0, -0.0, -1.0);
				tmp1.xy = inp.texcoord.xy * _Texture0_ST.xy + _Texture0_ST.zw;
				tmp1 = tex2D(_Texture0, tmp1.xy);
				tmp0 = tmp1.xxxx * tmp0 + float4(0.0, 0.0, 0.0, 1.0);
				float2 clipUv = inp.texcoord2.xy / inp.texcoord2.ww;
				float clipMask = (clipUv.x >= _ClipMinX && clipUv.x <= _ClipMaxX && clipUv.y >= _ClipMinY && clipUv.y <= _ClipMaxY) ? 1.0 : 0.0;
				o.sv_target = tmp0 * clipMask;
				return o;
			}
			ENDCG
		}
	}
}
