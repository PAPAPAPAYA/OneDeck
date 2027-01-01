// Minimal VHS tape fullscreen post-process for URP Full Screen Pass Renderer Feature.
// Runs after post-processing: samples _BlitTexture directly without gamma conversion.
Shader "Custom/VhsFullscreen"
{
	Properties
	{
		_Intensity ("Master Intensity", Range(0, 1)) = 1
		_ChromaShift ("Chroma Shift (UV)", Range(0, 0.01)) = 0.0025
		_ChromaBlur ("Chroma Blur (UV)", Range(0, 0.01)) = 0.0015
		_ScanlineIntensity ("Scanline Intensity", Range(0, 0.5)) = 0.12
		_ScanlineCount ("Scanline Count", Range(120, 720)) = 360
		_LineJitter ("Line Jitter (UV)", Range(0, 0.005)) = 0.0007
		_TapeNoise ("Tape Noise", Range(0, 0.3)) = 0.045
		_TrackingStrength ("Tracking Band Strength", Range(0, 1)) = 0.5
		_HeadSwitchHeight ("Bottom Noise Bar Height", Range(0, 0.15)) = 0.02
		_Saturation ("Saturation", Range(0.5, 1.5)) = 0.9
		_BlackLift ("Black Lift", Range(0, 0.1)) = 0.02
	}
	SubShader
	{
		Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
		LOD 100
		ZWrite Off
		Cull Off
		ZTest Always

		Pass
		{
			Name "VhsFullscreen"

			HLSLPROGRAM
			#pragma target 3.5
			#pragma vertex Vert
			#pragma fragment Frag

			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
			#include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

			float _Intensity;
			float _ChromaShift;
			float _ChromaBlur;
			float _ScanlineIntensity;
			float _ScanlineCount;
			float _LineJitter;
			float _TapeNoise;
			float _TrackingStrength;
			float _HeadSwitchHeight;
			float _Saturation;
			float _BlackLift;

			float Hash21(float2 p)
			{
				p = frac(p * float2(123.34, 456.21));
				p += dot(p, p + 45.32);
				return frac(p.x * p.y);
			}

			half4 Frag(Varyings input) : SV_Target
			{
				float2 uv = input.texcoord;
				float t = _Time.y;

				// Per-scanline micro jitter (quantized to 30 Hz tape cadence).
				float row = floor(uv.y * _ScanlineCount);
				float jitter = (Hash21(float2(row, fmod(floor(t * 30.0), 4096.0))) - 0.5) * 2.0 * _LineJitter * _Intensity;

				// Slowly rolling tracking band (~9 s period, ~0.05 UV tall, wrap-aware distance).
				float bandPos = frac(t * 0.11);
				float dBand = abs(frac(uv.y - bandPos + 0.5) - 0.5);
				float bandMask = (1.0 - smoothstep(0.012, 0.028, dBand)) * _TrackingStrength;
				float bandShift = (Hash21(float2(floor(uv.y * 240.0), fmod(floor(t * 24.0), 4096.0))) - 0.5) * 2.0 * 0.012 * bandMask * _Intensity;

				// Bottom head-switch noise bar near uv.y = 0 (guarded against divide-by-zero / zero height).
				float barHeight = max(_HeadSwitchHeight, 1e-4);
				float barMask = (1.0 - smoothstep(barHeight * 0.65, barHeight, uv.y)) * step(0.0001, _HeadSwitchHeight);
				float barShift = (Hash21(float2(floor(uv.y * 480.0), fmod(floor(t * 60.0), 4096.0))) - 0.5) * 2.0 * 0.02 * barMask * _Intensity;

				float2 baseUv = float2(saturate(uv.x + jitter + bandShift + barShift), uv.y);

				// Sharp center luma from the unblurred tap.
				float3 c0 = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, baseUv, 0).rgb;
				float Y = dot(c0, float3(0.299, 0.587, 0.114));

				// 5-tap Gaussian chroma blur shifted horizontally (VHS chroma delay + bandwidth loss).
				float chromaCenterX = baseUv.x + _ChromaShift * _Intensity;
				float blurStep = _ChromaBlur * _Intensity;
				float3 blurRgb = float3(0, 0, 0);
				blurRgb += 1.0 * SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, float2(saturate(chromaCenterX - 2.0 * blurStep), uv.y), 0).rgb;
				blurRgb += 2.0 * SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, float2(saturate(chromaCenterX - 1.0 * blurStep), uv.y), 0).rgb;
				blurRgb += 3.0 * SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, float2(saturate(chromaCenterX), uv.y), 0).rgb;
				blurRgb += 2.0 * SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, float2(saturate(chromaCenterX + 1.0 * blurStep), uv.y), 0).rgb;
				blurRgb += 1.0 * SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, float2(saturate(chromaCenterX + 2.0 * blurStep), uv.y), 0).rgb;
				blurRgb /= 9.0;

				float I = dot(blurRgb, float3(0.596, -0.274, -0.322));
				float Q = dot(blurRgb, float3(0.211, -0.523, 0.312));

				// YIQ -> RGB keeping the sharp luma channel.
				float3 rgb;
				rgb.r = Y + 0.956 * I + 0.621 * Q;
				rgb.g = Y - 0.272 * I - 0.647 * Q;
				rgb.b = Y - 1.106 * I + 1.703 * Q;

				// Saturation and black lift (both neutral when _Intensity == 0).
				rgb = lerp(float3(Y, Y, Y), rgb, lerp(1.0, _Saturation, _Intensity));
				rgb = lerp(rgb, rgb * (1.0 - _BlackLift) + _BlackLift, _Intensity);

				// Scanlines attenuated by screen-space derivative to avoid moire at small view sizes.
				float phase = uv.y * _ScanlineCount * 6.2831853;
				float atten = saturate(1.0 - fwidth(phase) / 3.14159265);
				float scan = 1.0 - _ScanlineIntensity * _Intensity * atten * (0.5 - 0.5 * cos(phase));
				rgb *= scan;

				// Monochrome tape noise (stronger inside tracking band and bottom head-switch bar).
				float2 noiseSeed = float2(fmod(floor(t * 60.0), 256.0), fmod(floor(t * 43.0), 256.0));
				float noise = Hash21(floor(uv * _ScreenParams.xy) + noiseSeed) - 0.5;
				rgb += noise * _TapeNoise * _Intensity * (1.0 + bandMask * 3.0 + barMask * 12.0);

				return half4(saturate(rgb), 1.0);
			}
			ENDHLSL
		}
	}
}
