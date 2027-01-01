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
		_DropoutFillStrength ("Dropout Fill Strength", Range(0, 1)) = 0.85
		_DropoutSpark ("Dropout Leading Spark", Range(0, 1)) = 0.35
		_DropoutDriftSpeed ("Dropout Drift Speed (UV/s)", Range(0, 1.5)) = 0.18
		_DropoutTilt ("Dropout Track Tilt", Range(-0.04, 0.04)) = -0.012
		_PllPullStrength ("PLL Sync Pull", Range(0, 1)) = 0.65
		_PllDecay ("PLL Sync Decay", Range(0.35, 0.92)) = 0.62
		_HeadSwitchDrift ("Head Switch Position Drift", Range(0, 1)) = 0.45
	}
	CustomEditor "VhsMaterialInspector"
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
			float _DropoutFillStrength;
			float _DropoutSpark;
			float _DropoutDriftSpeed;
			float _DropoutTilt;
			float _PllPullStrength;
			float _PllDecay;
			float _HeadSwitchDrift;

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

			float HashCell(uint laneKey, uint cellU, uint salt)
			{
				return HashDropout(laneKey ^ PcgHash(cellU + salt * 1013u), salt);
			}

			float HashSlot(uint rowKey, uint tapIndex, uint slotU, uint salt)
			{
				uint k = (rowKey ^ PcgHash(slotU + tapIndex * 7919u)) ^ PcgHash(salt * 131071u + tapIndex * 17u);
				return float(PcgHash(k) & 0x00FFFFFFu) * (1.0 / 16777216.0);
			}

			float PllImpulse(uint rowKey, uint tapIndex, uint slotU)
			{
				float hOn = HashSlot(rowKey, tapIndex, slotU, 1u);
				float hSig = HashSlot(rowKey, tapIndex, slotU, 2u);
				return hOn > 0.88 ? (hSig * 2.0 - 1.0) : 0.0;
			}

			// 15 Hz control slots blend smoothly so sparse sync impulses decay into following lines instead of 33 ms pops.
			float PllTap(float yLine, uint tapIndex, float slotT)
			{
				uint rowKey = (uint)max(0.0, floor(yLine * max(_ScanlineCount, 1.0)) + 131072.0);
				float s0 = floor(slotT);
				float u = smoothstep(0.0, 1.0, slotT - s0);
				uint slot0 = (uint)max(0.0, s0);
				uint slot1 = (uint)max(0.0, s0 + 1.0);
				return lerp(PllImpulse(rowKey, tapIndex, slot0), PllImpulse(rowKey, tapIndex, slot1), u);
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

			// Trigger probability is latched at cell start: a sweeping tracking band must not flip an active streak mid-life.
			float2 LaneDropout(float L, float tiltLaneCoord, float t, float sigX)
			{
				uint laneKey = (uint)max(0.0, L + 65536.0);
				float cellDur = lerp(0.32, 0.85, HashDropout(laneKey, 17u));
				float cellIndex = floor(t / cellDur);
				float age = t - cellIndex * cellDur;
				uint cellU = (uint)max(0.0, cellIndex);
				float t0 = cellIndex * cellDur;
				float scanC = max(_ScanlineCount, 1.0);
				float barH = max(_HeadSwitchHeight, 1e-4);

				float laneY = (L + 0.5) / scanC;
				float bandC0 = frac(t0 * 0.055 + 0.35);
				float laneDb0 = abs(frac(laneY - bandC0 + 0.5) - 0.5);
				float laneBandM = 1.0 - smoothstep(0.026 * 0.35, 0.026, laneDb0);
				float dcB0 = abs(frac(bandC0 + 0.5) - 0.5);
				float barC0 = barH * 0.5 + _HeadSwitchDrift * (0.065 * exp(-(dcB0 * dcB0) / 0.003) + VNoise1(t0 * 0.23, 53.0) * 0.11);
				float laneBarM = (1.0 - smoothstep(barH * 0.25, barH, abs(laneY - barC0))) * step(0.0001, _HeadSwitchHeight);
				float laneLoss = saturate(_TrackingStrength * laneBandM * 0.85 + laneBarM * 0.95);
				float prob = saturate(_DropoutAmount * (0.06 + 5.0 * laneLoss));
				float active = (prob > 0.0 && HashCell(laneKey, cellU, 1u) < prob) ? 1.0 : 0.0;

				// Life stays below 0.8 cellDur so the envelope reaches exact zero at every cell rollover.
				float life = min(lerp(0.09, 0.28, HashCell(laneKey, cellU, 2u)), cellDur * 0.8);
				float halfW = lerp(0.40, 1.0, HashCell(laneKey, cellU, 6u));
				float len = max(lerp(0.022, 0.13, HashCell(laneKey, cellU, 3u)), 0.02);
				float vel = _DropoutDriftSpeed * lerp(0.4, 1.6, HashCell(laneKey, cellU, 5u));
				float hX0 = HashCell(laneKey, cellU, 4u);
				float hAmp = HashCell(laneKey, cellU, 7u);

				float dyL = abs(tiltLaneCoord - (L + 0.5));
				float vProf = saturate(1.0 - dyL / halfW);
				vProf = vProf * vProf * (3.0 - 2.0 * vProf);
				float envT = smoothstep(0.0, 0.06, age) * (1.0 - smoothstep(life * 0.45, life, age));
				float xC = lerp(-0.12, 0.95, hX0) + vel * age;
				float sx = smoothstep(xC, xC + 0.0035, sigX) * (1.0 - smoothstep(xC + len - 0.008, xC + len, sigX));
				float sparkB = smoothstep(xC, xC + 0.001, sigX) * (1.0 - smoothstep(xC + 0.002, xC + 0.005, sigX));
				float baseE = active * envT * vProf;
				return float2(baseE * sx * (0.8 + 0.4 * hAmp), baseE * sparkB);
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

				// Bottom head-switch bar: local soft band whose center arches up with tracking phase and wanders smoothly.
				float barH = max(_HeadSwitchHeight, 1e-4);
				float dcBottom = abs(frac(bandCenter + 0.5) - 0.5);
				float trackBump = 0.065 * exp(-(dcBottom * dcBottom) / 0.003);
				float barWander = VNoise1(t * 0.23, 53.0) * 0.11;
				float barCenterY = barH * 0.5 + _HeadSwitchDrift * (trackBump + barWander);
				float rag = (VNoise1(uv.x * 14.0 + fieldT * 0.17, 23.0) - 0.5) * barH * 0.35;
				float dBar = abs(uv.y - (barCenterY + rag));
				float barMask = (1.0 - smoothstep(barH * 0.25, barH, dBar)) * step(0.0001, _HeadSwitchHeight);

				// Unified signal loss drives tearing, desaturation, dropouts, and noise together.
				float loss = saturate(_TrackingStrength * bandMask * 0.85 + barMask * 0.95);
				loss = saturate(loss + 0.06 * _Intensity * (VNoise1(uv.y * 7.0 + t * 0.4, 37.0) - 0.5));

				// One horizontal displacement curve for luma, chroma, and dropout streaks.
				float wander = (VNoise1(uv.y * 18.0 + t * 0.8, fmod(fieldT * 0.13, 512.0)) - 0.5) * 2.0;
				float fine = (VNoise1(uv.y * 190.0, fieldT) - 0.5) * 2.0;
				float baseDx = (wander * 0.65 + fine * 0.35) * _LineJitter * 0.8;
				float tearCoarse = (VNoise1(uv.y * 260.0, fmod(fieldT * 1.7 + 5.0, 4096.0)) - 0.5) * 2.0;
				float tearMed = (VNoise1(uv.y * 750.0, fmod(fieldT * 2.3 + 9.0, 4096.0)) - 0.5) * 2.0;
				float disturbanceOld = tearCoarse * 0.8 + tearMed * 0.2;
				// First-order pull tail from six rows above; norm 0.52 matches legacy tear RMS at default decay 0.62.
				float pllNorm = 0.52;
				float slotT = t * 15.0;
				float scanC = max(_ScanlineCount, 1.0);
				float d2 = _PllDecay * _PllDecay;
				float d4 = d2 * d2;
				float d7 = d4 * d2 * _PllDecay;
				float d11 = d7 * d4;
				float pllSum =
					PllTap(uv.y, 0u, slotT) +
					PllTap(uv.y + 1.0 / scanC, 1u, slotT) * _PllDecay +
					PllTap(uv.y + 2.0 / scanC, 2u, slotT) * d2 +
					PllTap(uv.y + 4.0 / scanC, 4u, slotT) * d4 +
					PllTap(uv.y + 7.0 / scanC, 7u, slotT) * d7 +
					PllTap(uv.y + 11.0 / scanC, 11u, slotT) * d11;
				float pllPull = pllSum / pllNorm;
				float pllBandScale = 0.35 + 0.65 * saturate(loss * 1.2);
				float disturbance = lerp(disturbanceOld, pllPull * pllBandScale, _PllPullStrength);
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

				// Three tilt-adjacent lanes are exact because halfWidthLanes <= 1.0 keeps all other lanes beyond 1.5 lane units.
				float lineIdx = floor(uv.y * _ScanlineCount);
				float tiltLaneCoord = (uv.y + (uv.x - 0.5) * _DropoutTilt) * max(_ScanlineCount, 1.0);
				float baseL = floor(tiltLaneCoord);
				float2 r0 = LaneDropout(baseL - 1.0, tiltLaneCoord, t, sigX);
				float2 r1 = LaneDropout(baseL, tiltLaneCoord, t, sigX);
				float2 r2 = LaneDropout(baseL + 1.0, tiltLaneCoord, t, sigX);
				float dropEnv = saturate(r0.x + r1.x + r2.x) * _Intensity;
				float sparkEnv = saturate(r0.y + r1.y + r2.y);

				// Borrow 1.5 lines above so dropouts fill with neighbor signal instead of additive white light.
				float yBorrow = min(uv.y + 1.5 / max(_ScanlineCount, 1.0), 1.0);
				float3 borrowedRgb = 0.25 * SampleLuma(sigX - lumaStep, yBorrow) + 0.5 * SampleLuma(sigX, yBorrow) + 0.25 * SampleLuma(sigX + lumaStep, yBorrow);
				rgb = lerp(rgb, borrowedRgb, saturate(dropEnv * _DropoutFillStrength));
				rgb += sparkEnv * _DropoutSpark * (0.06 + 0.10 * Y) * _Intensity;
				rgb += (VNoise1(sigX * 90.0, 71.0) - 0.5) * 0.025 * dropEnv;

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
