using System;
using System.Collections.Generic;
using TMPro;
using UI.Builder;
using UnityEngine;
using UnityEngine.UI;

namespace MapEnhancer;

public static class Extensions
{
	public static RectTransform AddDropdown(this UIPanelBuilder builder, List<TMP_Dropdown.OptionData> options, int currentSelectedIndex, Action<int> onSelect)
	{
		TMP_Dropdown tMP_Dropdown = builder.InstantiateInContainer<TMP_Dropdown>(builder._assets.dropdownControl);
		tMP_Dropdown.ClearOptions();
		tMP_Dropdown.AddOptions(options);
		tMP_Dropdown.value = currentSelectedIndex;
		tMP_Dropdown.onValueChanged.AddListener((int index) =>
		{
			onSelect(index);
		});
		tMP_Dropdown.template.sizeDelta = new Vector2(0f, (float)options.Count * 20f + 8f);
		GameObject gameObject = new GameObject("Item Image");
		gameObject.transform.SetParent(tMP_Dropdown.template.transform.Find("Viewport/Content/Item"), worldPositionStays: false);
		Image image = gameObject.AddComponent<Image>();
		RectTransform rectTransform = image.rectTransform;
		rectTransform.anchorMin = new Vector2(1f, 0f);
		rectTransform.anchorMax = new Vector2(1f, 1f);
		rectTransform.pivot = new Vector2(1f, 0.5f);
		rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 15f);
		rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 15f);
		tMP_Dropdown.itemImage = image;
		UnityEngine.Object.DestroyImmediate(tMP_Dropdown.template.transform.Find("Viewport/Content/Item/Item Checkmark").gameObject);
		tMP_Dropdown.template.transform.Find("Viewport/Content/Item/Item Label").GetComponent<RectTransform>().offsetMin = new Vector2(10f, 1f);
		return tMP_Dropdown.GetComponent<RectTransform>();
	}
}
