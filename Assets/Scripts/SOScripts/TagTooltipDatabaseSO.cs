using System;
using System.Collections.Generic;
using DefaultNamespace.SOScripts;
using UnityEngine;

/// <summary>
/// Maps each visible card Tag to its display name and tooltip description
/// (StringSO each). Single source of truth for every user-visible tag text:
/// the in-card tag print, the hover tooltip title, and &lt;tag:EnumName&gt;
/// placeholders inside cardDesc all resolve through GetTagDisplayName.
/// Any StringSO assigned here must have reset = false, otherwise
/// StringSO.OnEnable wipes the text.
/// </summary>
[CreateAssetMenu(fileName = "TagTooltipDatabase", menuName = "SORefs/TagTooltipDatabase")]
public class TagTooltipDatabaseSO : ScriptableObject
{
	private static TagTooltipDatabaseSO _me;

	public static TagTooltipDatabaseSO Me
	{
		get
		{
			if (_me == null)
			{
				_me = Resources.Load<TagTooltipDatabaseSO>("TagTooltipDatabase");
				if (_me == null)
				{
					Debug.LogError("[TagTooltipDatabaseSO] No TagTooltipDatabase asset found in Resources. Expected at Assets/Resources/TagTooltipDatabase.asset");
				}
			}
			return _me;
		}
	}

	[Serializable]
	public class Entry
	{
		public EnumStorage.Tag tag;
		public StringSO description;
		public StringSO displayName;
	}

	public List<Entry> entries = new List<Entry>();

	public StringSO GetDescription(EnumStorage.Tag tag)
	{
		if (entries == null) return null;
		for (int i = 0; i < entries.Count; i++)
		{
			if (entries[i] != null && entries[i].tag == tag)
			{
				return entries[i].description;
			}
		}
		return null;
	}

	public string GetDisplayName(EnumStorage.Tag tag)
	{
		if (entries != null)
		{
			for (int i = 0; i < entries.Count; i++)
			{
				if (entries[i] != null && entries[i].tag == tag
					&& entries[i].displayName != null && !string.IsNullOrEmpty(entries[i].displayName.value))
				{
					return entries[i].displayName.value;
				}
			}
		}
		return tag.ToString();
	}

	public static string GetTagDisplayName(EnumStorage.Tag tag)
	{
		TagTooltipDatabaseSO db = Me;
		return db != null ? db.GetDisplayName(tag) : tag.ToString();
	}
}
