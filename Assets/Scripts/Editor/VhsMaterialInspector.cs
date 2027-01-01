using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// ShaderLab Properties do not support [Tooltip] attribute (lexer rejects it),
// so tooltips are injected here via GUIContent instead of the shader file.
public class VhsMaterialInspector : ShaderGUI
{
	public static readonly Dictionary<string, string> Tooltips = new Dictionary<string, string>
	{
		{ "_Intensity", "整体 VHS 效果总强度，设为 0 时完全关闭，直接显示原画面" },
		{ "_ChromaShift", "色度相对亮度的横向偏移量，越大红蓝紫边越明显" },
		{ "_ChromaBlur", "色度横向模糊与渗色扩散的宽度" },
		{ "_ScanlineIntensity", "扫描线压暗强度，设为 0 关闭扫描线" },
		{ "_ScanlineCount", "模拟扫描线的行数，同时作为掉线条纹宽度的行距基准" },
		{ "_LineJitter", "每行横向微抖动的幅度，模拟行同步不稳" },
		{ "_TapeNoise", "磁带细噪点强度，信号弱的地方会更明显" },
		{ "_TrackingStrength", "跟踪干扰带的强度，越大横向错位撕裂和褪色越重" },
		{ "_HeadSwitchHeight", "屏幕底部磁头切换软带的厚度，设为 0 关闭切换带" },
		{ "_Saturation", "色彩饱和度倍率，调低会偏向黑白录像质感" },
		{ "_BlackLift", "黑位抬升程度，数值越大暗部越发灰" },
		{ "_LumaSoftness", "亮度横向柔化程度，模拟磁带带宽有限，纵向文字仍保持锐利" },
		{ "_DropoutAmount", "磁粉脱落条纹（掉线）出现的频率，设为 0 完全不掉线" },
		{ "_DropoutFillStrength", "掉线时借用上方行颜色填补缺口的强度，越高越看不出断层" },
		{ "_DropoutSpark", "掉线条纹最左端起始处的微弱火花亮刺亮度" },
		{ "_DropoutDriftSpeed", "掉线条纹从左向右漂移的速度" },
		{ "_DropoutTilt", "磁道倾角，正数向上斜、负数向下斜，让相邻行掉线凑成一小簇" },
		{ "_PllPullStrength", "行同步锁相拉回强度，设为 0 只有普通抖动，越大阶梯式撕扯越明显" },
		{ "_PllDecay", "锁相撕扯向下方相邻行传导的衰减系数，越大拖尾传得越远" },
		{ "_HeadSwitchDrift", "底部磁头切换带位置上下缓慢起伏漂移的幅度，设为 0 固定在底边" }
	};

	public static string GetTooltip(string propertyName)
	{
		string tip;
		if (propertyName != null && Tooltips.TryGetValue(propertyName, out tip))
		{
			return tip;
		}
		return string.Empty;
	}

	public override void OnGUI(MaterialEditor materialEditor, MaterialProperty[] properties)
	{
		if (materialEditor == null || properties == null)
		{
			return;
		}
		foreach (MaterialProperty prop in properties)
		{
			if (prop == null)
			{
				continue;
			}
			string tip = GetTooltip(prop.name);
			GUIContent label = string.IsNullOrEmpty(tip)
				? new GUIContent(prop.displayName)
				: new GUIContent(prop.displayName, tip);
			materialEditor.ShaderProperty(prop, label);
		}
	}
}
