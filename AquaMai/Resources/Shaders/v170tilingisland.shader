Shader "AquaMai/v170BG/TilingIsland" {
	Properties {
		_Cutoff ("Mask Clip Value", Float) = 0.5
		_BC ("BC", 2D) = "white" {}
		_ClipMinX ("ClipMinX", Float) = 0
		_ClipMaxX ("ClipMaxX", Float) = 1
		_ClipMinY ("ClipMinY", Float) = 0
		_ClipMaxY ("ClipMaxY", Float) = 1
		[HideInInspector] _texcoord ("", 2D) = "white" {}
		[HideInInspector] __dirty ("", Float) = 1
	}
	SubShader {
		Tags { "IsEmissive" = "true" "QUEUE" = "Geometry+0" "RenderType" = "TransparentCutout" }
		Pass {
			Name "FORWARD"
			Tags { "IsEmissive" = "true" "LIGHTMODE" = "FORWARDBASE" "QUEUE" = "Geometry+0" "RenderType" = "TransparentCutout" "SHADOWSUPPORT" = "true" }
			CGPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			
			#include "UnityCG.cginc"
			struct v2f
			{
				float4 position : SV_POSITION0;
				float2 texcoord : TEXCOORD0;
				float3 texcoord1 : TEXCOORD1;
				float3 texcoord2 : TEXCOORD2;
				float4 texcoord3 : TEXCOORD3;
				float3 texcoord4 : TEXCOORD4;
				float4 texcoord6 : TEXCOORD6;
				float4 texcoord7 : TEXCOORD7;
			};
			struct fout
			{
				float4 sv_target : SV_Target0;
			};
			float4 _texcoord_ST;
			float4 _BC_ST;
			float _ClipMaxX;
			float _ClipMinX;
			float _ClipMaxY;
			float _ClipMinY;
			float _Cutoff;
			sampler2D _BC;
			
			v2f vert(appdata_full v)
			{
				v2f o;
				float4 tmp0;
				float4 tmp1;
				tmp0 = v.vertex.yyyy * unity_ObjectToWorld._m01_m11_m21_m31;
				tmp0 = unity_ObjectToWorld._m00_m10_m20_m30 * v.vertex.xxxx + tmp0;
				tmp0 = unity_ObjectToWorld._m02_m12_m22_m32 * v.vertex.zzzz + tmp0;
				tmp1 = tmp0 + unity_ObjectToWorld._m03_m13_m23_m33;
				o.texcoord2.xyz = unity_ObjectToWorld._m03_m13_m23 * v.vertex.www + tmp0.xyz;
				tmp0 = tmp1.yyyy * unity_MatrixVP._m01_m11_m21_m31;
				tmp0 = unity_MatrixVP._m00_m10_m20_m30 * tmp1.xxxx + tmp0;
				tmp0 = unity_MatrixVP._m02_m12_m22_m32 * tmp1.zzzz + tmp0;
				tmp0 = unity_MatrixVP._m03_m13_m23_m33 * tmp1.wwww + tmp0;
				o.position = tmp0;
				o.texcoord.xy = v.texcoord.xy * _texcoord_ST.xy + _texcoord_ST.zw;
				tmp1.x = dot(v.normal.xyz, unity_WorldToObject._m00_m10_m20);
				tmp1.y = dot(v.normal.xyz, unity_WorldToObject._m01_m11_m21);
				tmp1.z = dot(v.normal.xyz, unity_WorldToObject._m02_m12_m22);
				tmp1.w = dot(tmp1.xyz, tmp1.xyz);
				tmp1.w = rsqrt(tmp1.w);
				o.texcoord1.xyz = tmp1.www * tmp1.xyz;
				tmp0.y = tmp0.y * _ProjectionParams.x;
				tmp1.xzw = tmp0.xwy * float3(0.5, 0.5, 0.5);
				o.texcoord3.zw = tmp0.zw;
				o.texcoord3.xy = tmp1.zz + tmp1.xw;
				o.texcoord4.xyz = float3(0.0, 0.0, 0.0);
				o.texcoord6 = float4(0.0, 0.0, 0.0, 0.0);
				o.texcoord7 = float4(0.0, 0.0, 0.0, 0.0);
				return o;
			}
			fout frag(v2f inp)
			{
				fout o;
				float4 tmp0;
				float4 tmp1;
				float2 clipUv = inp.texcoord3.xy / inp.texcoord3.ww;
				tmp0.x = (clipUv.x >= _ClipMinX && clipUv.x <= _ClipMaxX && clipUv.y >= _ClipMinY && clipUv.y <= _ClipMaxY) ? 1.0 : 0.0;
				tmp0.yz = inp.texcoord.xy * _BC_ST.xy + _BC_ST.zw;
				tmp1 = tex2D(_BC, tmp0.yz);
				tmp0.y = tmp1.w - 0.62;
				o.sv_target.xyz = tmp1.xyz;
				tmp0.y = saturate(tmp0.y * 2.631579);
				tmp0.z = tmp0.y * -2.0 + 3.0;
				tmp0.y = tmp0.y * tmp0.y;
				tmp0.y = tmp0.y * tmp0.z;
				tmp0.x = tmp0.x * tmp0.y + -_Cutoff;
				tmp0.x = tmp0.x < 0.0;
				if (tmp0.x) {
					discard;
				}
				o.sv_target.w = 1.0;
				return o;
			}
			ENDCG
		}
		Pass {
			Name "FORWARD"
			Tags { "IsEmissive" = "true" "LIGHTMODE" = "FORWARDADD" "QUEUE" = "Geometry+0" "RenderType" = "TransparentCutout" "SHADOWSUPPORT" = "true" }
			Blend One One, One One
			ZWrite Off
			CGPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			
			#include "UnityCG.cginc"
			struct v2f
			{
				float4 position : SV_POSITION0;
				float2 texcoord : TEXCOORD0;
				float3 texcoord1 : TEXCOORD1;
				float3 texcoord2 : TEXCOORD2;
				float4 texcoord3 : TEXCOORD3;
				float3 texcoord4 : TEXCOORD4;
				float4 texcoord5 : TEXCOORD5;
			};
			struct fout
			{
				float4 sv_target : SV_Target0;
			};
			float4x4 unity_WorldToLight;
			float4 _texcoord_ST;
			float4 _BC_ST;
			float _ClipMaxX;
			float _ClipMinX;
			float _ClipMaxY;
			float _ClipMinY;
			float _Cutoff;
			sampler2D _BC;
			
			v2f vert(appdata_full v)
			{
				v2f o;
				float4 tmp0;
				float4 tmp1;
				float4 tmp2;
				tmp0 = v.vertex.yyyy * unity_ObjectToWorld._m01_m11_m21_m31;
				tmp0 = unity_ObjectToWorld._m00_m10_m20_m30 * v.vertex.xxxx + tmp0;
				tmp0 = unity_ObjectToWorld._m02_m12_m22_m32 * v.vertex.zzzz + tmp0;
				tmp1 = tmp0 + unity_ObjectToWorld._m03_m13_m23_m33;
				tmp2 = tmp1.yyyy * unity_MatrixVP._m01_m11_m21_m31;
				tmp2 = unity_MatrixVP._m00_m10_m20_m30 * tmp1.xxxx + tmp2;
				tmp2 = unity_MatrixVP._m02_m12_m22_m32 * tmp1.zzzz + tmp2;
				tmp1 = unity_MatrixVP._m03_m13_m23_m33 * tmp1.wwww + tmp2;
				o.position = tmp1;
				o.texcoord.xy = v.texcoord.xy * _texcoord_ST.xy + _texcoord_ST.zw;
				tmp2.x = dot(v.normal.xyz, unity_WorldToObject._m00_m10_m20);
				tmp2.y = dot(v.normal.xyz, unity_WorldToObject._m01_m11_m21);
				tmp2.z = dot(v.normal.xyz, unity_WorldToObject._m02_m12_m22);
				tmp2.w = dot(tmp2.xyz, tmp2.xyz);
				tmp2.w = rsqrt(tmp2.w);
				o.texcoord1.xyz = tmp2.www * tmp2.xyz;
				o.texcoord2.xyz = unity_ObjectToWorld._m03_m13_m23 * v.vertex.www + tmp0.xyz;
				tmp0 = unity_ObjectToWorld._m03_m13_m23_m33 * v.vertex.wwww + tmp0;
				tmp1.y = tmp1.y * _ProjectionParams.x;
				tmp2.xzw = tmp1.xwy * float3(0.5, 0.5, 0.5);
				o.texcoord3.zw = tmp1.zw;
				o.texcoord3.xy = tmp2.zz + tmp2.xw;
				tmp1.xyz = tmp0.yyy * unity_WorldToLight._m01_m11_m21;
				tmp1.xyz = unity_WorldToLight._m00_m10_m20 * tmp0.xxx + tmp1.xyz;
				tmp0.xyz = unity_WorldToLight._m02_m12_m22 * tmp0.zzz + tmp1.xyz;
				o.texcoord4.xyz = unity_WorldToLight._m03_m13_m23 * tmp0.www + tmp0.xyz;
				o.texcoord5 = float4(0.0, 0.0, 0.0, 0.0);
				return o;
			}
			fout frag(v2f inp)
			{
				fout o;
				float4 tmp0;
				float4 tmp1;
				float2 clipUv = inp.texcoord3.xy / inp.texcoord3.ww;
				tmp0.x = (clipUv.x >= _ClipMinX && clipUv.x <= _ClipMaxX && clipUv.y >= _ClipMinY && clipUv.y <= _ClipMaxY) ? 1.0 : 0.0;
				tmp0.yz = inp.texcoord.xy * _BC_ST.xy + _BC_ST.zw;
				tmp1 = tex2D(_BC, tmp0.yz);
				tmp0.y = tmp1.w - 0.62;
				tmp0.y = saturate(tmp0.y * 2.631579);
				tmp0.z = tmp0.y * -2.0 + 3.0;
				tmp0.y = tmp0.y * tmp0.y;
				tmp0.y = tmp0.y * tmp0.z;
				tmp0.x = tmp0.x * tmp0.y + -_Cutoff;
				tmp0.x = tmp0.x < 0.0;
				if (tmp0.x) {
					discard;
				}
				o.sv_target = float4(0.0, 0.0, 0.0, 1.0);
				return o;
			}
			ENDCG
		}
		Pass {
			Name "ShadowCaster"
			Tags { "IsEmissive" = "true" "LIGHTMODE" = "SHADOWCASTER" "QUEUE" = "Geometry+0" "RenderType" = "TransparentCutout" "SHADOWSUPPORT" = "true" }
			CGPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma multi_compile_shadowcaster
			
			#include "UnityCG.cginc"
			struct v2f
			{
				#if defined(SHADOWS_CUBE) && !defined(SHADOWS_CUBE_IN_DEPTH_TEX)
				float3 shadowVec : TEXCOORD7;
				#endif
				float4 position : SV_POSITION0;
				float2 texcoord1 : TEXCOORD1;
				float4 texcoord2 : TEXCOORD2;
			};
			struct fout
			{
				float4 sv_target : SV_Target0;
			};
			float4 _texcoord_ST;
			float4 _BC_ST;
			float _ClipMaxX;
			float _ClipMinX;
			float _ClipMaxY;
			float _ClipMinY;
			float _Cutoff;
			sampler2D _BC;
			
			v2f vert(appdata_full v)
			{
				v2f o;
				float4 tmp0;
				float4 tmp1;
				float4 tmp2;
				tmp0.x = dot(v.normal.xyz, unity_WorldToObject._m00_m10_m20);
				tmp0.y = dot(v.normal.xyz, unity_WorldToObject._m01_m11_m21);
				tmp0.z = dot(v.normal.xyz, unity_WorldToObject._m02_m12_m22);
				tmp0.w = dot(tmp0.xyz, tmp0.xyz);
				tmp0.w = rsqrt(tmp0.w);
				tmp0.xyz = tmp0.www * tmp0.xyz;
				tmp1 = v.vertex.yyyy * unity_ObjectToWorld._m01_m11_m21_m31;
				tmp1 = unity_ObjectToWorld._m00_m10_m20_m30 * v.vertex.xxxx + tmp1;
				tmp1 = unity_ObjectToWorld._m02_m12_m22_m32 * v.vertex.zzzz + tmp1;
				tmp1 = unity_ObjectToWorld._m03_m13_m23_m33 * v.vertex.wwww + tmp1;
				tmp2.xyz = -tmp1.xyz * _WorldSpaceLightPos0.www + _WorldSpaceLightPos0.xyz;
				tmp0.w = dot(tmp2.xyz, tmp2.xyz);
				tmp0.w = rsqrt(tmp0.w);
				tmp2.xyz = tmp0.www * tmp2.xyz;
				tmp0.w = dot(tmp0.xyz, tmp2.xyz);
				tmp0.w = -tmp0.w * tmp0.w + 1.0;
				tmp0.w = sqrt(tmp0.w);
				tmp0.w = tmp0.w * unity_LightShadowBias.z;
				tmp0.xyz = -tmp0.xyz * tmp0.www + tmp1.xyz;
				tmp0.w = unity_LightShadowBias.z != 0.0;
				tmp0.xyz = tmp0.www ? tmp0.xyz : tmp1.xyz;
				#if defined(SHADOWS_CUBE) && !defined(SHADOWS_CUBE_IN_DEPTH_TEX)
				o.shadowVec = tmp0.xyz - _LightPositionRange.xyz;
				#endif
				tmp2 = tmp0.yyyy * unity_MatrixVP._m01_m11_m21_m31;
				tmp2 = unity_MatrixVP._m00_m10_m20_m30 * tmp0.xxxx + tmp2;
				tmp0 = unity_MatrixVP._m02_m12_m22_m32 * tmp0.zzzz + tmp2;
				tmp0 = unity_MatrixVP._m03_m13_m23_m33 * tmp1.wwww + tmp0;
				tmp0 = UnityApplyLinearShadowBias(tmp0);
				o.position = tmp0;
				o.texcoord1.xy = v.texcoord.xy * _texcoord_ST.xy + _texcoord_ST.zw;
				float4 sp = tmp0;
				sp.y = sp.y * _ProjectionParams.x;
				float3 spTmp = sp.xwy * float3(0.5, 0.5, 0.5);
				o.texcoord2.zw = sp.zw;
				o.texcoord2.xy = spTmp.zz + spTmp.xy;
				return o;
			}
			fout frag(v2f inp)
			{
				fout o;
				float4 tmp0;
				float4 tmp1;
				float2 clipUv = inp.texcoord2.xy / inp.texcoord2.ww;
				tmp0.x = (clipUv.x >= _ClipMinX && clipUv.x <= _ClipMaxX && clipUv.y >= _ClipMinY && clipUv.y <= _ClipMaxY) ? 1.0 : 0.0;
				tmp0.yz = inp.texcoord1.xy * _BC_ST.xy + _BC_ST.zw;
				tmp1 = tex2D(_BC, tmp0.yz);
				tmp0.y = tmp1.w - 0.62;
				tmp0.y = saturate(tmp0.y * 2.631579);
				tmp0.z = tmp0.y * -2.0 + 3.0;
				tmp0.y = tmp0.y * tmp0.y;
				tmp0.y = tmp0.y * tmp0.z;
				tmp0.x = tmp0.x * tmp0.y + -_Cutoff;
				tmp0.x = tmp0.x < 0.0;
				if (tmp0.x) {
					discard;
				}
				#if defined(SHADOWS_CUBE) && !defined(SHADOWS_CUBE_IN_DEPTH_TEX)
				o.sv_target = UnityEncodeCubeShadowDepth((length(inp.shadowVec) + unity_LightShadowBias.x) * _LightPositionRange.w);
				#else
				o.sv_target = float4(0.0, 0.0, 0.0, 0.0);
				#endif
				return o;
			}
			ENDCG
		}
	}
	Fallback "Diffuse"
}
