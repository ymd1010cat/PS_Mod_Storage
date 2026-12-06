using System;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace CommissaryMixedPay.Patches
{
    /// <summary>
    /// 在配给站界面「已兑换配给站票券」文本的右侧，追加一个显示玩家现金余额的标签。
    ///
    /// 纯显示：不读写任何原版数值，只克隆 <see cref="CommissaryUIManager.redeemedCredit"/> 那个 TMP 文本，
    /// 继承它的字体/字号/颜色，向右偏移放在同一父节点下。
    /// RefreshUI 是原版"打开界面"与"每次购买后"都会调用的方法，所以余额会跟着刷新。
    /// 与混合支付共用总开关：关掉 mixed_pay_enabled 时连标签都不创建。
    /// </summary>
    [HarmonyPatch(typeof(CommissaryUIManager), nameof(CommissaryUIManager.RefreshUI))]
    internal static class CommissaryCashBalancePatch
    {
        private const string LabelName = "CommissaryMixedPay.CashBalance";
        private const float GapPixels = 24f;

        private static TextMeshProUGUI _label;
        private static int _lastCash = int.MinValue;

        [HarmonyPostfix]
        private static void Postfix(CommissaryUIManager __instance)
        {
            if (!MixedPayRuntime.Enabled) return;
            try
            {
                TextMeshProUGUI template = __instance != null ? __instance.redeemedCredit : null;
                if (template == null) return;

                TextMeshProUGUI label = EnsureLabel(template);
                if (label == null) return;

                PlayerStore store = PlayerStore.Instance;
                int cash = store != null ? store.GetCash() : 0;
                if (cash == _lastCash && !string.IsNullOrEmpty(label.text)) return;

                _lastCash = cash;
                string text = ModHelper.GetLocalized(ModInfo.Id, "cmp_cash_balance", new object[] { cash });
                if (string.IsNullOrEmpty(text) || text == "cmp_cash_balance") text = "Credits: " + cash;
                label.text = text;
            }
            catch (Exception e)
            {
                MixedPayRuntime.Error("cash balance label failed: " + e.Message);
            }
        }

        private static TextMeshProUGUI EnsureLabel(TextMeshProUGUI template)
        {
            if (_label != null) return _label;

            Transform parent = template.transform.parent;
            if (parent == null) return null;

            GameObject clone = UnityEngine.Object.Instantiate(template.gameObject, parent);
            if (clone == null) return null;
            clone.name = LabelName;

            TextMeshProUGUI label = clone.GetComponent<TextMeshProUGUI>();
            if (label == null)
            {
                UnityEngine.Object.Destroy(clone);
                return null;
            }

            RectTransform src = template.rectTransform;
            RectTransform dst = label.rectTransform;
            dst.anchorMin = src.anchorMin;
            dst.anchorMax = src.anchorMax;
            dst.pivot = src.pivot;
            dst.sizeDelta = src.sizeDelta;
            dst.localRotation = src.localRotation;
            dst.localScale = src.localScale;
            dst.anchoredPosition = src.anchoredPosition + new Vector2(src.rect.width + GapPixels, 0f);

            label.raycastTarget = false;
            label.text = string.Empty;
            _label = label;
            return label;
        }
    }
}
