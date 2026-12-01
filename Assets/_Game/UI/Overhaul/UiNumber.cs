using System;
using System.Globalization;
using System.Text;

namespace Raid.UI
{
    public static class UiNumber
    {
        static readonly CultureInfo Russian = CreateRussian();

        static CultureInfo CreateRussian()
        {
            var culture = (CultureInfo)CultureInfo.GetCultureInfo("ru-RU").Clone();
            culture.NumberFormat.NumberGroupSeparator = "\u00a0";
            culture.NumberFormat.CurrencyGroupSeparator = "\u00a0";
            return culture;
        }

        public static string Integer(long value) => value.ToString("#,0", Russian);

        public static string Decimal(decimal value, int maximumDecimals = 3)
        {
            string format = maximumDecimals == 3 ? "#,0.###" : maximumDecimals == 2 ? "#,0.##" : maximumDecimals <= 0 ? "#,0" : "#,0." + new string('#', maximumDecimals);
            return value.ToString(format, Russian);
        }

        public static string Grams(decimal value) => Decimal(value) + "\u00a0г";
        public static string SignedGrams(decimal value) => (value >= 0 ? "+" : "") + Grams(value);
        public static string Percent(decimal value) => Decimal(value, 2) + "%";
        public static string SignedPercent(decimal value) => (value >= 0 ? "+" : "") + Percent(value);

        public static string CompactTime(float seconds)
        {
            int value = Math.Max(0, (int)Math.Ceiling(seconds));
            return $"{value / 60:00}:{value % 60:00}";
        }
    }
}
