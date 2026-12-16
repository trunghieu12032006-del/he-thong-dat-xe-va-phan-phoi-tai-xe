namespace Shared.Contracts.Enums;

public enum TripStatus
{
    Requested,
    Matched,
    InProgress,
    Completed,
    Cancelled
}

public static class TripStatusTransitions
{
    private static readonly Dictionary<TripStatus, HashSet<TripStatus>> AllowedTransitions = new()
    {
        [TripStatus.Requested] = new() { TripStatus.Matched, TripStatus.Cancelled },
        [TripStatus.Matched] = new() { TripStatus.InProgress, TripStatus.Cancelled },
        [TripStatus.InProgress] = new() { TripStatus.Completed, TripStatus.Cancelled },
        [TripStatus.Completed] = new(),
        [TripStatus.Cancelled] = new()
    };

    public static bool IsValidTransition(TripStatus current, TripStatus next)
    {
        return AllowedTransitions.TryGetValue(current, out var allowed) && allowed.Contains(next);
    }

    public static string GetAllowedTransitionsDescription(TripStatus current)
    {
        if (!AllowedTransitions.TryGetValue(current, out var allowed) || allowed.Count == 0)
        {
            return "Không có trạng thái tiếp theo hợp lệ (trạng thái kết thúc).";
        }

        return string.Join(", ", allowed);
    }
}
