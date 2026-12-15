using System;
using TMPro;
using UnityEngine;
using _Mirthwood.Scripts.Demo.Menus;

namespace Mirthwood.Echoes
{
    // The native Trade Window places its localized Station Name between Buy and
    // Sell. Keep the existing title and its localization and add a second line.
    internal sealed class ShopHours
    {
        RectTransform title;
        Vector2 original;
        GameObject line;

        internal void Show(TradeMenuController menu, string registerId)
        {
            try {
                string hours = ResidentSchedule.PostedHours(registerId);
                var source = menu.transform.Find("Trade Window/Station Name")?.GetComponent<TextMeshProUGUI>();
                if (!source || string.IsNullOrEmpty(hours)) return;
                var rect = source.rectTransform;
                line = new GameObject("Echoes shop hours", typeof(RectTransform));
                line.SetActive(false);
                line.layer = source.gameObject.layer;
                var label = line.AddComponent<TextMeshProUGUI>();
                label.rectTransform.SetParent(rect.parent, false);
                label.rectTransform.anchorMin = label.rectTransform.anchorMax = rect.anchorMin;
                label.rectTransform.sizeDelta = new Vector2(214f, 36f);
                label.rectTransform.anchoredPosition = rect.anchoredPosition + new Vector2(0, -34f);
                label.raycastTarget = false;
                label.font = source.font;
                label.fontSharedMaterial = source.fontSharedMaterial;
                label.color = source.color;
                label.alignment = TextAlignmentOptions.Center;
                label.enableWordWrapping = false;
                label.enableAutoSizing = true;
                label.fontSizeMin = 23f;
                label.fontSizeMax = label.fontSize = 32f;
                label.text = hours;
                original = rect.anchoredPosition;
                title = rect;
                title.anchoredPosition = original + new Vector2(0, 26f);
                line.SetActive(true);
            }
            catch (Exception error) {
                Close();
                Debug.LogWarning("Echoes could not display shop hours. " + error.GetBaseException().Message);
            }
        }

        internal void Close()
        {
            if (title) title.anchoredPosition = original;
            if (line) {
                line.SetActive(false);
                UnityEngine.Object.Destroy(line);
            }
            title = null;
            line = null;
        }
    }
}
