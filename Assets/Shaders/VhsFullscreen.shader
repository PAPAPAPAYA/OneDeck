// Minimal VHS tape fullscreen post-process for URP Full Screen Pass Renderer Feature.
// Runs after post-processing: samples _BlitTexture directly without gamma conversion.
Shader "Custom/VhsFullscreen"
{
	Properties
	{
		_Intensity ("Master Intensity", Range(0, 1)) = 1
		_ChromaShift ("Chroma Shift (UV)", Range(0, 0.01)) = 0.0018
		_ChromaBlur ("Chroma Blur (UV)", Range(0, 0.01)) = 0.0018
		_ScanlineIntensity ("Scanline Intensity", Range(0, 0.5)) = 0.04
		_ScanlineCount ("Scanline Count", Range(120, 720)) = 360
		_LineJitter ("Line Jitter (UV)", Range(0, 0.005)) = 0.00045
		_TapeNoise ("Tape Noise", Range(0, 0.3)) = 0.045
		_TrackingStrength ("Tracking Band Strength", Range(0, 1)) = 0.45
		_HeadSwitchHeight ("Bottom Noise Bar Height", Range(0, 0.15)) = 0.018
		_Saturation ("Saturation", Range(0.5, 1.5)) = 0.92
		_BlackLift ("Black Lift", Range(0, 0.1)) = 0.02
		_LumaSoftness ("Luma Softness (H Bandwidth)", Range(0, 1)) = 0.65
		_DropoutAmount ("Dropout Streaks", Range(0, 1)) = 0.35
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
			float _LumaSoftness;
			float _DropoutAmount;

			float Hash21(float2 p)
			{
				p = frac(p * float2(123.34, 456.21));
				p += dot(p, p + 45.32);
				return frac(p.x * p.y);
			}

			uint PcgHash(uint v)
			{
				uint state = v * 747796405u + 2891336453u;
				uint word = ((state >> ((state >> 28u) + 4u)) ^ state) * 277803737u;
				return (word >> 22u) ^ word;
			}

			// Integer hash for dropout: Hash21's 2-decimal multipliers collapse fieldT into ~210 discrete h0 values per row.
			float HashDropout(uint row, uint fieldSeed)
			{
				uint h = PcgHash(row ^ PcgHash(fieldSeed + 374761393u));
				return float(h & 0x00FFFFFFu) * (1.0 / 16777216.0);
			}

			// Smooth 1D value noise so neighboring scanlines share correlated offsets.
			float VNoise1(float x, float seed)
			{
				float i = floor(x);
				float f = frac(x);
				float u = f * f * (3.0 - 2.0 * f);
				return lerp(Hash21(float2(i, seed)), Hash21(float2(i + 1.0, seed)), u);
			}

			float3 SampleLuma(float x, float y)
			{
				return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, float2(saturate(x), y), 0).rgb;
			}

			float3 ChromaPair(float x, float y1, float y2)
			{
				float3 a = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, float2(saturate(x), y1), 0).rgb;
				float3 b = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, float2(saturate(x), y2), 0).rgb;
				return 0.75 * a + 0.25 * b;
			}

			half4 Frag(Varyings input) : SV_Target
			{
				float2 uv = input.texcoord;
				float t = _Time.y;

				// Exact passthrough when master intensity is zero.
				if (_Intensity <= 0.00001)
				{
					return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0);
				}

				// Single NTSC field clock shared by displacement, chroma, dropouts, and noise.
				float fieldT = fmod(floor(t * 29.97), 4096.0);

				// Tracking band: slow drift, slight tilt, and soft width-varying envelope.
				float bandCenter = frac(t * 0.055 + 0.35);
				float bandY = uv.y + (uv.x - 0.5) * 0.025;
				float dBand = abs(frac(bandY - bandCenter + 0.5) - 0.5);
				float bandHalfWidth = 0.022 + 0.008 * VNoise1(uv.x * 5.0 + t * 0.3, 11.0);
				float bandMask = 1.0 - smoothstep(bandHalfWidth * 0.35, bandHalfWidth, dBand);

				// Bottom head-switch bar: ragged soft top edge that melts out at screen bottom.
				float barEdge = max(_HeadSwitchHeight * (0.85 + 0.3 * VNoise1(uv.x * 14.0 + fieldT * 0.17, 23.0)) + 0.002 * sin(t * 0.7), 1e-4);
				float barMask = (1.0 - smoothstep(barEdge * 0.45, barEdge, uv.y)) * step(0.0001, _HeadSwitchHeight);

				// Unified signal loss drives tearing, desaturation, dropouts, and noise together.
				float loss = saturate(_TrackingStrength * bandMask * 0.85 + barMask * 0.95);
				loss = saturate(loss + 0.06 * _Intensity * (VNoise1(uv.y * 7.0 + t * 0.4, 37.0) - 0.5));

				// One horizontal displacement curve for luma, chroma, and dropout streaks.
				float wander = (VNoise1(uv.y * 18.0 + t * 0.8, fmod(fieldT * 0.13, 512.0)) - 0.5) * 2.0;
				float fine = (VNoise1(uv.y * 190.0, fieldT) - 0.5) * 2.0;
				float baseDx = (wander * 0.65 + fine * 0.35) * _LineJitter * 0.8;
				float tearCoarse = (VNoise1(uv.y * 260.0, fmod(fieldT * 1.7 + 5.0, 4096.0)) - 0.5) * 2.0;
				float tearMed = (VNoise1(uv.y * 750.0, fmod(fieldT * 2.3 + 9.0, 4096.0)) - 0.5) * 2.0;
				float disturbance = tearCoarse * 0.8 + tearMed * 0.2;
				float dx = (baseDx + disturbance * (loss * 0.0032 + _TrackingStrength * bandMask * 0.0012)) * _Intensity;
				float sigX = uv.x + dx;

				// Luma bandwidth limit: horizontal-only 5-tap blur keeps vertical strokes crisp.
				float lumaStep = 0.0011 * (1.0 + loss * 1.6);
				float yC = uv.y;
				float3 cM2 = SampleLuma(sigX - 2.0 * lumaStep, yC);
				float3 cM1 = SampleLuma(sigX - 1.0 * lumaStep, yC);
				float3 c0 = SampleLuma(sigX, yC);
				float3 cP1 = SampleLuma(sigX + 1.0 * lumaStep, yC);
				float3 cP2 = SampleLuma(sigX + 2.0 * lumaStep, yC);
				float3 yWeights = float3(0.299, 0.587, 0.114);
				float sharpY = dot(c0, yWeights);
				float blurY = dot((cM2 + 4.0 * cM1 + 6.0 * c0 + 4.0 * cP1 + cP2) * 0.0625, yWeights);
				float lumaSoft = saturate(_LumaSoftness * _Intensity);
				float Y = lerp(sharpY, blurY, lumaSoft);

				// Chroma follows the same line tear plus its own delay, with 2-line vertical bleed.
				float chromaX = sigX + (_ChromaShift + dx * 0.35) * _Intensity;
				float blurStep = _ChromaBlur * _Intensity * (1.0 + loss * 0.8);
				float v2 = saturate(uv.y - 1.0 / max(_ScanlineCount, 1.0));
				float3 cBlur = float3(0, 0, 0);
				cBlur += ChromaPair(chromaX - 2.0 * blurStep, uv.y, v2) * 1.0;
				cBlur += ChromaPair(chromaX - 1.0 * blurStep, uv.y, v2) * 2.0;
				cBlur += ChromaPair(chromaX, uv.y, v2) * 3.0;
				cBlur += ChromaPair(chromaX + 1.0 * blurStep, uv.y, v2) * 2.0;
				cBlur += ChromaPair(chromaX + 2.0 * blurStep, uv.y, v2) * 1.0;
				cBlur /= 9.0;

				float I = dot(cBlur, float3(0.596, -0.274, -0.322));
				float Q = dot(cBlur, float3(0.211, -0.523, 0.312));

				float3 rgbFromYIQ;
				rgbFromYIQ.r = Y + 0.956 * I + 0.621 * Q;
				rgbFromYIQ.g = Y - 0.272 * I - 0.647 * Q;
				rgbFromYIQ.b = Y - 1.106 * I + 1.703 * Q;

				// Chroma burst weakens with loss so degraded regions fade toward monochrome.
				float satNow = lerp(1.0, _Saturation, _Intensity) * (1.0 - 0.65 * loss * _Intensity);
				float3 rgb = lerp(float3(Y, Y, Y), rgbFromYIQ, satNow);

				// Dropout streaks: soft-ended horizontal streaks sharing line offset dx.
				float lineIdx = floor(uv.y * _ScanlineCount);
				uint row = uint(max(lineIdx, 0.0));
				float h0 = HashDropout(row, uint(fmod(fieldT + 101.0, 4096.0)));
				float h1 = HashDropout(row, uint(fmod(fieldT + 202.0, 4096.0)));
				float h2 = HashDropout(row, uint(fmod(fieldT + 303.0, 4096.0)));
				float prob = _DropoutAmount * (0.015 + loss * 0.55);
				// Strict gate with prob > 0 so prob = 0 never fires even if h0 = 0.
				float active = (prob > 0.0 && h0 < prob) ? 1.0 : 0.0;
				float x0 = HashDropout(row, uint(fmod(fieldT + 404.0, 4096.0))) * 0.95;
				float len = max(lerp(0.03, 0.22, h1) * (0.5 + loss), 0.016);
				float streak = smoothstep(x0, x0 + 0.004, sigX) * (1.0 - smoothstep(x0 + len - 0.008, x0 + len, sigX)) * active;
				rgb += streak * (0.12 + 0.18 * h2) * _Intensity;

				// Scanlines stay faint and moire-attenuated.
				float phase = uv.y * _ScanlineCount * 6.2831853;
				float atten = saturate(1.0 - fwidth(phase) / 3.14159265);
				float scan = 1.0 - _ScanlineIntensity * _Intensity * atten * (0.5 - 0.5 * cos(phase));
				rgb *= scan;

				// Black lift and fine grain concentrated in weak-signal regions.
				rgb = lerp(rgb, rgb * (1.0 - _BlackLift) + _BlackLift, _Intensity);
				float2 grainCell = float2(floor(uv.x * _ScreenParams.x * 0.5), lineIdx);
				float noise = Hash21(grainCell + float2(fieldT, fmod(fieldT * 3.1, 256.0))) - 0.5;
				rgb += noise * _TapeNoise * _Intensity * (0.12 + 0.9 * loss);

				return half4(saturate(rgb), 1.0);
			}
			ENDHLSL
		}
	}
}
