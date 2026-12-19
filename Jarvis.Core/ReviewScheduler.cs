namespace Jarvis.Core;

public sealed record ReviewState
{
    public DateTimeOffset? LastReviewedAt { get; init; }
    public DateTimeOffset? DueAt { get; init; }
    public int IntervalDays { get; init; }
    public int Reviews { get; init; }
    public int Lapses { get; init; }
}

public enum Rating { Again, Hard, Good, Easy }

public static class ReviewScheduler
{
    // A missed card comes back this session. Correct answers grow the previous interval.
    public static TimeSpan Interval(int previousDays, Rating rating)
    {
        var days = rating switch
        {
            Rating.Again => 0,
            Rating.Hard => Math.Max(1, previousDays * 1.2),
            Rating.Good => Math.Max(2, previousDays * 2.5),
            Rating.Easy => Math.Max(4, previousDays * 3.5),
            _ => throw new VocabularyException("Unknown review rating.")
        };
        return rating == Rating.Again ? TimeSpan.FromMinutes(10)
            : TimeSpan.FromDays(Math.Min(3650, Math.Ceiling(days)));
    }

    public static ReviewState Advance(ReviewState state, Rating rating, DateTimeOffset now)
    {
        var interval = Interval(state.IntervalDays, rating);
        return new()
        {
            Reviews = state.Reviews + 1,
            Lapses = state.Lapses + (rating == Rating.Again ? 1 : 0),
            IntervalDays = interval.Days,
            LastReviewedAt = now,
            DueAt = now + interval
        };
    }
}
