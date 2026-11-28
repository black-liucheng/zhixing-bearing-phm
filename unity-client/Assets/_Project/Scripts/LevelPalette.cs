// 等级配色：与网页版、PPT 保持同一套颜色。
// 归属：吴宣。放在 Assets/_Project/Scripts/UI/ 下。

using UnityEngine;

namespace Zhixing.UI
{
    public static class LevelPalette
    {
        public static readonly string NormalHex = "#2E9E5B";    // 绿
        public static readonly string AttentionHex = "#D99A00"; // 琥珀
        public static readonly string WarningHex = "#E8762C";   // 橙
        public static readonly string SevereHex = "#D6453D";    // 红
        public static readonly string IdleHex = "#9AA9BE";      // 未接入

        public static Color Of(string level)
        {
            Color c;
            switch (level)
            {
                case "normal": ColorUtility.TryParseHtmlString(NormalHex, out c); return c;
                case "attention": ColorUtility.TryParseHtmlString(AttentionHex, out c); return c;
                case "warning": ColorUtility.TryParseHtmlString(WarningHex, out c); return c;
                case "severe": ColorUtility.TryParseHtmlString(SevereHex, out c); return c;
                default: ColorUtility.TryParseHtmlString(IdleHex, out c); return c;
            }
        }
    }
}
