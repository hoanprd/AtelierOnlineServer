namespace AOOfflineServer.Core.Adb;

/// <summary>
/// Pure static parser for <c>adb shell dumpsys activity activities</c> output across Android 7-14.
/// Distinguishes live foreground/Recents ActivityRecords from headless background/BOOT_COMPLETED
/// processes (cch-empty) and finishing/destroyed activities.
/// </summary>
public static class AdbActivityParser
{
    private static readonly string[] ValidDumpMarkers =
    [
        "ACTIVITY MANAGER",
        "Display #",
        "Stack #",
        "Task{",
        "TaskRecord{",
        "Hist ",
        "mResumedActivity",
        "topResumedActivity",
        "ResumedActivity"
    ];

    private static readonly string[] IgnoredLineMarkers =
    [
        "mLastPausedActivity",
        "mLastReportedActivity",
        "mPreviousProcess",
        "FinishingActivities",
        "LastPaused"
    ];

    private static readonly string[] LiveStatePrefixes =
    [
        "mResumedActivity",
        "ResumedActivity:",
        "topResumedActivity",
        "mFocusedActivity",
        "FocusedActivity:"
    ];

    public static bool LooksLikeValidActivitiesDump(string? dumpsysOutput)
    {
        if (string.IsNullOrWhiteSpace(dumpsysOutput))
            return false;

        foreach (var marker in ValidDumpMarkers)
        {
            if (dumpsysOutput.Contains(marker, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    public static bool HasLiveActivityInDumpsys(string? dumpsysOutput, string packageName)
    {
        if (string.IsNullOrWhiteSpace(dumpsysOutput) || string.IsNullOrWhiteSpace(packageName))
            return false;

        var pkg = packageName.Trim();
        var pkgSpace = " " + pkg + "/";
        var pkgBrace = "{" + pkg + "/";
        var lines = dumpsysOutput.Split('\n');

        for (var i = 0; i < lines.Length; i++)
        {
            var rawLine = lines[i].TrimEnd('\r');
            var trimmed = rawLine.TrimStart();
            if (trimmed.Length == 0) continue;

            if (ContainsAnyOrdinalIgnoreCase(trimmed, IgnoredLineMarkers))
                continue;

            var isHistLine = trimmed.Contains("Hist #", StringComparison.Ordinal)
                || trimmed.Contains("Hist  #", StringComparison.Ordinal);
            var isLiveStateLine = StartsWithAnyOrdinalIgnoreCase(trimmed, LiveStatePrefixes);
            if (!isHistLine && !isLiveStateLine)
                continue;

            if (!trimmed.Contains("ActivityRecord{", StringComparison.Ordinal))
                continue;

            if (!trimmed.Contains(pkgSpace, StringComparison.Ordinal)
                && !trimmed.Contains(pkgBrace, StringComparison.Ordinal))
                continue;

            if (IsInlineDeadRecord(trimmed))
                continue;

            if (isHistLine && IsHistRecordDeadInDetails(lines, i, rawLine.Length - trimmed.Length))
                continue;

            return true;
        }

        return false;
    }

    private static bool IsInlineDeadRecord(string line) =>
        line.Contains(" f}", StringComparison.Ordinal)
        || line.Contains(" f}}", StringComparison.Ordinal)
        || line.Contains("finishing=true", StringComparison.OrdinalIgnoreCase)
        || line.Contains("state=DESTROYED", StringComparison.OrdinalIgnoreCase);

    private static bool IsHistRecordDeadInDetails(string[] lines, int histIndex, int histIndent)
    {
        for (var j = histIndex + 1; j < lines.Length; j++)
        {
            var nextRaw = lines[j].TrimEnd('\r');
            var nextTrimmed = nextRaw.TrimStart();
            if (nextTrimmed.Length == 0)
                break;

            var nextIndent = nextRaw.Length - nextTrimmed.Length;
            if (nextIndent <= histIndent)
                break;

            if (nextTrimmed.Contains("ActivityRecord{", StringComparison.Ordinal)
                || nextTrimmed.StartsWith("* Task", StringComparison.Ordinal)
                || nextTrimmed.StartsWith("* Hist", StringComparison.Ordinal))
                break;

            if (nextTrimmed.Contains("finishing=true", StringComparison.OrdinalIgnoreCase)
                || nextTrimmed.Contains("state=DESTROYED", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static bool ContainsAnyOrdinalIgnoreCase(string text, string[] markers)
    {
        foreach (var marker in markers)
        {
            if (text.Contains(marker, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static bool StartsWithAnyOrdinalIgnoreCase(string text, string[] prefixes)
    {
        foreach (var prefix in prefixes)
        {
            if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }
}
