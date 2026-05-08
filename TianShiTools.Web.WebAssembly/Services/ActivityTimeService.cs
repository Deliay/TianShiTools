using System.Globalization;
using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Web.WebAssembly.Services;

public enum ActivityTimeStatus
{
    None,
    Ongoing,
    Permanent,
    Expired,
    Upcoming
}

public record ActivityTimeInfo(
    ActivityTimeStatus Status,
    TimeRange? TimeRange
);

public class ActivityTimeService
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
    private const string TimeFormat = "yyyy/M/d H:mm:ss";

    public ActivityTimeInfo GetTimeInfo(string activityId, IReadOnlyDictionary<string, TimeRangeData> timeRangeTable)
    {
        if (TryFindTimeRange(activityId, timeRangeTable, out var timeRange) && timeRange is { } tr)
        {
            var status = DetermineStatus(tr);
            return new ActivityTimeInfo(status, tr);
        }

        return new ActivityTimeInfo(ActivityTimeStatus.None, null);
    }

    private static bool TryFindTimeRange(
        string activityId,
        IReadOnlyDictionary<string, TimeRangeData> timeRangeTable,
        out TimeRange? timeRange)
    {
        // 1. time_activity_{id}
        if (TryMatch(timeRangeTable, $"time_activity_{activityId}", out timeRange)) return true;

        // 2. time_{id}
        if (TryMatch(timeRangeTable, $"time_{activityId}", out timeRange)) return true;

        // 3. {id}_mission_time
        if (TryMatch(timeRangeTable, $"{activityId}_mission_time", out timeRange)) return true;

        // 4. CharacterGuide 系列: time_CharacterGuide_{name}
        if (activityId.StartsWith("CharacterGuide_"))
        {
            var name = activityId["CharacterGuide_".Length..];
            if (TryMatch(timeRangeTable, $"time_CharacterGuide_{name}", out timeRange)) return true;
        }

        // 5. high_difficulty 系列: time_high_difficulty_{suffix}
        if (activityId.StartsWith("activity_high_difficulty_"))
        {
            var suffix = activityId["activity_high_difficulty_".Length..];
            if (TryMatch(timeRangeTable, $"time_high_difficulty_{suffix}", out timeRange)) return true;
        }

        timeRange = null;
        return false;
    }

    private static bool TryMatch(
        IReadOnlyDictionary<string, TimeRangeData> timeRangeTable,
        string key,
        out TimeRange? timeRange)
    {
        if (timeRangeTable.TryGetValue(key, out var data) && data.timeRangeList is { Length: > 0 })
        {
            timeRange = data.timeRangeList[0];
            return true;
        }

        timeRange = null;
        return false;
    }

    private static ActivityTimeStatus DetermineStatus(TimeRange timeRange)
    {
        // closeTime 为空 → 常驻活动
        if (string.IsNullOrWhiteSpace(timeRange.closeTime))
            return ActivityTimeStatus.Permanent;

        // 判断是否进行中: openTime <= now < closeTime
        var now = DateTime.UtcNow.AddHours(8); // UTC+8

        if (DateTime.TryParseExact(timeRange.openTime, TimeFormat, Culture, DateTimeStyles.None, out var openTime)
            && DateTime.TryParseExact(timeRange.closeTime, TimeFormat, Culture, DateTimeStyles.None, out var closeTime))
        {
            if (now < openTime)
                return ActivityTimeStatus.Upcoming;
            if (now >= openTime && now < closeTime)
                return ActivityTimeStatus.Ongoing;
            if (now >= closeTime)
                return ActivityTimeStatus.Expired;
        }

        return ActivityTimeStatus.None;
    }

    public static string? FormatTimeRange(TimeRange? timeRange)
    {
        if (timeRange is not { } tr) return null;

        var open = FormatSingleTime(tr.openTime);
        if (string.IsNullOrWhiteSpace(tr.closeTime))
            return $"{open} ~ 常驻";

        var close = FormatSingleTime(tr.closeTime);
        return $"{open} ~ {close}";
    }

    private static string FormatSingleTime(string timeStr)
    {
        if (DateTime.TryParseExact(timeStr, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
        {
            return dt.ToString("yyyy/M/d HH:mm");
        }

        return timeStr;
    }
}
