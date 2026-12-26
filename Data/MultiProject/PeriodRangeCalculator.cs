using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Data.MultiProject
{
    public class ResolvedPeriodRange
    {
        public DateTime FromInclusive { get; set; }
        public DateTime ToExclusive { get; set; }
        public string PeriodType { get; set; }
        public string PeriodKey { get; set; }
        public string Label { get; set; }
        public bool IsStandardPeriod { get; set; }
    }

    /// <summary>
    /// DAS-21: Flexible reporting period resolver respecting per-project PeriodStartDay (NULL/1 = calendar month, 26 = CD45, 30 = clamped Feb).
    /// </summary>
    public static class PeriodRangeCalculator
    {
        public static ResolvedPeriodRange Resolve(
            string periodType,
            string periodKey,
            byte? periodStartDay,
            DateTime? customFrom = null,
            DateTime? customTo = null,
            DateTime? now = null)
        {
            string type = string.IsNullOrWhiteSpace(periodType) ? "MONTH" : periodType.Trim().ToUpperInvariant();
            DateTime refDate = now ?? DateTime.Now;
            int startDay = (periodStartDay.HasValue && periodStartDay.Value >= 2 && periodStartDay.Value <= 31)
                ? periodStartDay.Value
                : 1;

            if (type == "CUSTOM_RANGE")
            {
                DateTime f = (customFrom ?? new DateTime(refDate.Year, refDate.Month, 1)).Date;
                DateTime t = (customTo ?? refDate).Date;
                if (t < f) t = f;
                return new ResolvedPeriodRange
                {
                    FromInclusive = f,
                    ToExclusive = t.AddDays(1),
                    PeriodType = "CUSTOM_RANGE",
                    PeriodKey = string.Format("{0:yyyyMMdd}-{1:yyyyMMdd}", f, t),
                    Label = string.Format("{0:dd/MM/yyyy} – {1:dd/MM/yyyy}", f, t),
                    IsStandardPeriod = false
                };
            }

            if (type == "YEAR")
            {
                int year = refDate.Year;
                if (!string.IsNullOrWhiteSpace(periodKey) && int.TryParse(periodKey.Trim(), out int parsedY) && parsedY >= 1990 && parsedY <= 2100)
                    year = parsedY;

                var f = new DateTime(year, 1, 1);
                var t = new DateTime(year + 1, 1, 1);
                return new ResolvedPeriodRange
                {
                    FromInclusive = f,
                    ToExclusive = t,
                    PeriodType = "YEAR",
                    PeriodKey = year.ToString(CultureInfo.InvariantCulture),
                    Label = "Năm " + year,
                    IsStandardPeriod = true
                };
            }

            if (type == "QUARTER")
            {
                int year = refDate.Year;
                int quarter = ((refDate.Month - 1) / 3) + 1;
                if (!string.IsNullOrWhiteSpace(periodKey))
                {
                    var m = Regex.Match(periodKey.Trim(), @"^(\d{4})-?Q([1-4])$", RegexOptions.IgnoreCase);
                    if (m.Success)
                    {
                        year = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                        quarter = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                    }
                }
                int startMonth = ((quarter - 1) * 3) + 1;
                var f = new DateTime(year, startMonth, 1);
                var t = f.AddMonths(3);
                return new ResolvedPeriodRange
                {
                    FromInclusive = f,
                    ToExclusive = t,
                    PeriodType = "QUARTER",
                    PeriodKey = string.Format("{0}-Q{1}", year, quarter),
                    Label = string.Format("Quý {0}/{1}", quarter, year),
                    IsStandardPeriod = true
                };
            }

            // MONTH / CUSTOM_MONTH
            int mYear = refDate.Year;
            int mMonth = refDate.Month;
            if (!string.IsNullOrWhiteSpace(periodKey))
            {
                var m = Regex.Match(periodKey.Trim(), @"^(\d{4})-(\d{1,2})$");
                if (m.Success)
                {
                    int py = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                    int pm = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                    if (py >= 1990 && py <= 2100 && pm >= 1 && pm <= 12)
                    {
                        mYear = py;
                        mMonth = pm;
                    }
                }
            }

            DateTime fromInc;
            DateTime toExc;
            if (startDay == 1)
            {
                fromInc = new DateTime(mYear, mMonth, 1);
                toExc = fromInc.AddMonths(1);
            }
            else
            {
                var prev = new DateTime(mYear, mMonth, 1).AddMonths(-1);
                int prevDay = Math.Min(startDay, DateTime.DaysInMonth(prev.Year, prev.Month));
                int currDay = Math.Min(startDay, DateTime.DaysInMonth(mYear, mMonth));
                fromInc = new DateTime(prev.Year, prev.Month, prevDay);
                toExc = new DateTime(mYear, mMonth, currDay);
            }

            return new ResolvedPeriodRange
            {
                FromInclusive = fromInc,
                ToExclusive = toExc,
                PeriodType = startDay == 1 ? "MONTH" : "CUSTOM_MONTH",
                PeriodKey = string.Format("{0:0000}-{1:00}", mYear, mMonth),
                Label = string.Format("Tháng {0:00}/{1:0000} ({2:dd/MM/yyyy} – {3:dd/MM/yyyy})", mMonth, mYear, fromInc, toExc.AddDays(-1)),
                IsStandardPeriod = true
            };
        }
    }
}
