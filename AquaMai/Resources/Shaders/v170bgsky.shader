Shader "AquaMai/v170BG/BGSky" {
	Properties {
		_Cutoff ("Mask Clip Value", Float) = 0.5
		_SkyColorA ("SkyColorA", Color) = (0.4039216,0.7921569,0.9725491,1)
		_SkyColorB ("SkyColorB", Color) = (0,0.5743771,0.8962264,1)
		_Color ("Color", Color) = (0.2431373,0.6627451,0.8980392,1)
		_ClipMinX ("ClipMinX", Float) = 0
		_ClipMaxX ("ClipMaxX", Float) = 1
		_ClipMinY ("ClipMinY", Float) = 0
		_ClipMaxY ("ClipMaxY", Float) = 1
		_CircleSharpness ("CircleSharpness", Range(0, 1)) = 1
		_CircleSize ("CircleSize", Range(0, 0.5)) = 0.235
		_BokehOffset ("BokehOffset", Range(0, 0.5)) = 0.2161663
		_BokehSharpness ("BokehSharpness", Range(0, 1)) = 0
		_BokehStrength ("BokehStrength", Float) = 0.09
		_RingRadius ("RingRadius", Range(0, 0.5)) = 0.31011
		_RingThickness ("RingThickness", Range(0, 0.5)) = 0.005882353
		_RingBlur ("RingBlur", Range(0, 0.5)) = 0
		_RingBokehThickness ("RingBokehThickness", Range(0, 0.5)) = 0.005882353
		_RingBokehBlur ("RingBokehBlur", Range(0, 0.5)) = 0.113906
		_RingBokehStrength ("RingBokehStrength", Float) = 0.09
		_FlarePoint ("FlarePoint", Vector) = (0.82,0,0,0)
		_Texture0 ("Texture 0", 2D) = "white" {}
		_Texture1 ("Texture 1", 2D) = "white" {}
		_Cloudspeed ("Cloudspeed", Range(0, 1)) = 0.005
		_CloudHeight ("CloudHeight", Float) = 0.17
		_CloudspeedOffset ("CloudspeedOffset", Range(0, 1)) = 0.017
		_Tilling01 ("Tilling01", Vector) = (-0.45,-0.9,0,0)
		_Tilling02 ("Tilling02", Vector) = (-0.5,-1,0,0)
		_Cloud ("Cloud", Color) = (1,1,1,1)
		_Maskheight01_Min ("Maskheight01_Min", Range(0, 1)) = 0.79
		_Maskheight01_MAX ("Maskheight01_MAX", Range(0, 1)) = 0.6
		_Maskheight02_Min ("Maskheight02_Min", Range(0, 1)) = 0.5058824
		_Maskheight02_MAX ("Maskheight02_MAX", Range(0, 1)) = 0.6588235
		_IsRainbow ("IsRainbow", Float) = 1
		_IsFrare ("IsFrare", Range(0, 1)) = 1
		_T_v170SubBG_Pattern ("T_v170SubBG_Pattern", 2D) = "white" {}
		_IsPattern ("IsPattern", Float) = 0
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
			float4 _SkyColorA;
			float4 _SkyColorB;
			float4 _Cloud;
			float2 _Tilling01;
			float _Cloudspeed;
			float _CloudHeight;
			float2 _Tilling02;
			float _CloudspeedOffset;
			float _Maskheight01_Min;
			float _Maskheight01_MAX;
			float _Maskheight02_Min;
			float _Maskheight02_MAX;
			float4 _Texture0_ST;
			float _IsRainbow;
			float4 _Color;
			float _CircleSize;
			float _CircleSharpness;
			float2 _FlarePoint;
			float _BokehOffset;
			float _BokehSharpness;
			float _BokehStrength;
			float _RingThickness;
			float _RingBlur;
			float _RingRadius;
			float _RingBokehThickness;
			float _RingBokehBlur;
			float _RingBokehStrength;
			float _IsFrare;
			float _IsPattern;
			float _ClipMaxX;
			float _ClipMinX;
			float _ClipMaxY;
			float _ClipMinY;
			float _Cutoff;
			sampler2D _Texture1;
			sampler2D _Texture0;
			sampler2D _T_v170SubBG_Pattern;
			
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
				float4 tmp2;
				float2 clipUv = inp.texcoord3.xy / inp.texcoord3.ww;
				float clipMask = (clipUv.x >= _ClipMinX && clipUv.x <= _ClipMaxX && clipUv.y >= _ClipMinY && clipUv.y <= _ClipMaxY) ? 1.0 : 0.0;
				if (clipMask - _Cutoff < 0.0) {
					discard;
				}
				tmp0.x = _Maskheight01_MAX - _Maskheight01_Min;
				tmp0.x = 1.0 / tmp0.x;
				tmp0.y = inp.texcoord.y - _Maskheight01_Min;
				tmp0.x = saturate(tmp0.x * tmp0.y);
				tmp0.y = tmp0.x * -2.0 + 3.0;
				tmp0.x = tmp0.x * tmp0.x;
				tmp0.x = tmp0.x * tmp0.y;
				tmp0.y = _Maskheight02_MAX - _Maskheight02_Min;
				tmp0.y = 1.0 / tmp0.y;
				tmp0.z = inp.texcoord.y - _Maskheight02_Min;
				tmp0.y = saturate(tmp0.y * tmp0.z);
				tmp0.z = tmp0.y * -2.0 + 3.0;
				tmp0.y = tmp0.y * tmp0.y;
				tmp0.y = tmp0.y * tmp0.z;
				tmp0.x = min(tmp0.y, tmp0.x);
				tmp1.y = _CloudHeight + 0.5;
				tmp0.y = _Cloudspeed + _CloudspeedOffset;
				tmp0.z = _Time.y + _Time.y;
				tmp1.x = tmp0.y * tmp0.z;
				tmp0.yw = inp.texcoord.xy * _Tilling02 + tmp1.xy;
				tmp1 = tex2D(_Texture1, tmp0.yw);
				tmp2.x = tmp0.z * _Cloudspeed;
				tmp0.y = sin(tmp0.z);
				tmp0.y = tmp0.y + 1.0;
				tmp0.y = tmp0.y * 0.5;
				tmp2.y = _CloudHeight;
				tmp0.zw = inp.texcoord.xy * _Tilling01 + tmp2.xy;
				tmp2 = tex2D(_Texture1, tmp0.zw);
				tmp0.z = max(tmp1.w, tmp2.w);
				tmp2.xyz = tmp2.xyz * _Cloud.xyz;
				tmp1.xyz = max(tmp1.xyz, tmp2.xyz);
				tmp0.x = min(tmp0.x, tmp0.z);
				tmp2.xyz = _SkyColorB.xyz - _SkyColorA.xyz;
				tmp2.xyz = inp.texcoord.yyy * tmp2.xyz + _SkyColorA.xyz;
				tmp1.xyz = tmp1.xyz - tmp2.xyz;
				tmp0.xzw = tmp0.xxx * tmp1.xyz + tmp2.xyz;
				tmp1.xy = inp.texcoord.xy * _Texture0_ST.xy + _Texture0_ST.zw;
				tmp1 = tex2D(_Texture0, tmp1.xy);
				tmp1.xyz = tmp1.xyz - tmp0.xzw;
				tmp2.x = _SinTime.w + 1.0;
				tmp2.x = tmp2.x * 0.2 + 0.4;
				tmp1.w = tmp1.w * tmp2.x;
				tmp1.w = tmp1.w * _IsRainbow;
				tmp0.xzw = tmp1.www * tmp1.xyz + tmp0.xzw;
				tmp1.x = _CircleSize + _BokehOffset;
				tmp1.y = -_BokehSharpness * tmp1.x + tmp1.x;
				tmp1.y = 1.0 / tmp1.y;
				tmp1.zw = inp.texcoord.xy - _FlarePoint;
				// 修正反编译 swizzle 错误：此处应计算距 _FlarePoint 的距离
				tmp1.z = dot(tmp1.zw, tmp1.zw);
				tmp1.z = sqrt(tmp1.z);
				tmp1.x = -_BokehSharpness * tmp1.x + tmp1.z;
				tmp1.x = saturate(tmp1.y * tmp1.x);
				tmp1.y = tmp1.x * -2.0 + 3.0;
				tmp1.x = tmp1.x * tmp1.x;
				tmp1.x = -tmp1.y * tmp1.x + 1.0;
				tmp1.x = tmp1.x * _BokehStrength;
				tmp1.y = -_CircleSharpness * _CircleSize + tmp1.z;
				tmp1.z = tmp1.z - _RingRadius;
				tmp1.w = -_CircleSharpness * _CircleSize + _CircleSize;
				tmp1.w = 1.0 / tmp1.w;
				tmp1.y = saturate(tmp1.w * tmp1.y);
				tmp1.w = tmp1.y * -2.0 + 3.0;
				tmp1.y = tmp1.y * tmp1.y;
				tmp1.y = -tmp1.w * tmp1.y + 1.0;
				tmp1.x = max(tmp1.x, tmp1.y);
				tmp1.y = abs(tmp1.z) - _RingBokehThickness;
				tmp1.z = abs(tmp1.z) - _RingThickness;
				tmp2.xy = float2(1.0, 1.0) / float2(_RingBlur, _RingBokehBlur);
				tmp1.yz = saturate(tmp1.yz * tmp2.yx);
				tmp1.w = tmp1.y * -2.0 + 3.0;
				tmp1.y = tmp1.y * tmp1.y;
				tmp1.y = -tmp1.w * tmp1.y + 1.0;
				tmp1.y = tmp1.y * _RingBokehStrength;
				tmp1.w = tmp1.z * -2.0 + 3.0;
				tmp1.z = tmp1.z * tmp1.z;
				tmp1.z = -tmp1.w * tmp1.z + 1.0;
				tmp1.y = max(tmp1.y, tmp1.z);
				tmp1.x = max(tmp1.y, tmp1.x);
				tmp0.y = tmp0.y * tmp1.x;
				tmp1.xyz = tmp0.yyy * _Color.xyz;
				tmp0.xyz = _IsFrare.xxx * tmp1.xyz + tmp0.xzw;
				tmp1.xy = inp.texcoord.xy - float2(0.5, 0.5);
				tmp1.xy = tmp1.xy * float2(1.0, 2.378) + float2(0.5, 0.5);
				tmp1 = tex2D(_T_v170SubBG_Pattern, tmp1.xy);
				tmp1.xyz = tmp1.xyz - tmp0.xyz;
				tmp0.w = tmp1.w * _IsPattern;
				tmp0.w = tmp0.w * 0.32;
				o.sv_target.xyz = tmp0.www * tmp1.xyz + tmp0.xyz;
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
				float3 texcoord : TEXCOORD0;
				float3 texcoord1 : TEXCOORD1;
				float4 texcoord2 : TEXCOORD2;
				float3 texcoord3 : TEXCOORD3;
				float4 texcoord4 : TEXCOORD4;
			};
			struct fout
			{
				float4 sv_target : SV_Target0;
			};
			float4x4 unity_WorldToLight;
			float _ClipMaxX;
			float _ClipMinX;
			float _ClipMaxY;
			float _ClipMinY;
			float _Cutoff;
			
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
				tmp2.x = dot(v.normal.xyz, unity_WorldToObject._m00_m10_m20);
				tmp2.y = dot(v.normal.xyz, unity_WorldToObject._m01_m11_m21);
				tmp2.z = dot(v.normal.xyz, unity_WorldToObject._m02_m12_m22);
				tmp2.w = dot(tmp2.xyz, tmp2.xyz);
				tmp2.w = rsqrt(tmp2.w);
				o.texcoord.xyz = tmp2.www * tmp2.xyz;
				o.texcoord1.xyz = unity_ObjectToWorld._m03_m13_m23 * v.vertex.www + tmp0.xyz;
				tmp0 = unity_ObjectToWorld._m03_m13_m23_m33 * v.vertex.wwww + tmp0;
				tmp1.y = tmp1.y * _ProjectionParams.x;
				tmp2.xzw = tmp1.xwy * float3(0.5, 0.5, 0.5);
				o.texcoord2.zw = tmp1.zw;
				o.texcoord2.xy = tmp2.zz + tmp2.xw;
				tmp1.xyz = tmp0.yyy * unity_WorldToLight._m01_m11_m21;
				tmp1.xyz = unity_WorldToLight._m00_m10_m20 * tmp0.xxx + tmp1.xyz;
				tmp0.xyz = unity_WorldToLight._m02_m12_m22 * tmp0.zzz + tmp1.xyz;
				o.texcoord3.xyz = unity_WorldToLight._m03_m13_m23 * tmp0.www + tmp0.xyz;
				o.texcoord4 = float4(0.0, 0.0, 0.0, 0.0);
				return o;
			}
			fout frag(v2f inp)
			{
				fout o;
				float2 clipUv = inp.texcoord2.xy / inp.texcoord2.ww;
				float clipMask = (clipUv.x >= _ClipMinX && clipUv.x <= _ClipMaxX && clipUv.y >= _ClipMinY && clipUv.y <= _ClipMaxY) ? 1.0 : 0.0;
				if (clipMask - _Cutoff < 0.0) {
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
				float4 texcoord1 : TEXCOORD1;
			};
			struct fout
			{
				float4 sv_target : SV_Target0;
			};
			float _ClipMaxX;
			float _ClipMinX;
			float _ClipMaxY;
			float _ClipMinY;
			float _Cutoff;
			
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
				float4 sp = tmp0;
				sp.y = sp.y * _ProjectionParams.x;
				float3 spTmp = sp.xwy * float3(0.5, 0.5, 0.5);
				o.texcoord1.zw = sp.zw;
				o.texcoord1.xy = spTmp.zz + spTmp.xy;
				return o;
			}
			fout frag(v2f inp)
			{
				fout o;
				float2 clipUv = inp.texcoord1.xy / inp.texcoord1.ww;
				float clipMask = (clipUv.x >= _ClipMinX && clipUv.x <= _ClipMaxX && clipUv.y >= _ClipMinY && clipUv.y <= _ClipMaxY) ? 1.0 : 0.0;
				if (clipMask - _Cutoff < 0.0) {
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
