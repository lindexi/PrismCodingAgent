using System;
using System.Globalization;
using PrismCodingAgent.CodingShell.Localizations;

namespace PrismCodingAgent.CodingShell.Services.Integrations;

internal static class QuotaTimeFormatter
{
    internal static string FormatWindowDuration(decimal windowMinutes)
    {
        if (windowMinutes >= 1440) return Lang.Format(Lang.Current.Quota.Window.Days, decimal.Floor(windowMinutes / 1440));
        if (windowMinutes >= 60) return Lang.Format(Lang.Current.Quota.Window.Hours, decimal.Floor(windowMinutes / 60));
        return Lang.Format(Lang.Current.Quota.Window.Minutes, decimal.Floor(windowMinutes));
    }

    internal static string FormatResetTime(DateTimeOffset? resetAt, DateTimeOffset now)
    {
        if (resetAt is not { } reset) return Lang.Current.Quota.Unknown;
        TimeSpan remaining = reset - now;
        string countdown;
        if (remaining <= TimeSpan.Zero) countdown = Lang.Current.Quota.Countdown.Due;
        else if (remaining.TotalMinutes < 1) countdown = Lang.Current.Quota.Countdown.UnderMinute;
        else
        {
            string duration;
            if (remaining.TotalDays >= 1)
                duration = JoinUnits(Lang.Format(Lang.Current.Quota.Countdown.Days, remaining.Days), remaining.Hours, Lang.Format(Lang.Current.Quota.Countdown.Hours, remaining.Hours));
            else if (remaining.TotalHours >= 1)
                duration = JoinUnits(Lang.Format(Lang.Current.Quota.Countdown.Hours, remaining.Hours), remaining.Minutes, Lang.Format(Lang.Current.Quota.Countdown.Minutes, remaining.Minutes));
            else duration = Lang.Format(Lang.Current.Quota.Countdown.Minutes, remaining.Minutes);
            countdown = Lang.Format(Lang.Current.Quota.Countdown.Remaining, duration);
        }
        return Lang.Format(Lang.Current.Quota.ResetRemaining,
            reset.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), countdown);
    }

    private static string JoinUnits(string first, int second, string secondText)
        => second == 0 ? first : Lang.Format(Lang.Current.Quota.Countdown.Units, first, secondText);
}
