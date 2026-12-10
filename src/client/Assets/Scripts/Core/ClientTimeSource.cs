using System;
using System.Diagnostics;

namespace EsportsTraining.Client.Core
{
    public interface IClientTimeSource
    {
        long GetMonotonicTimestamp();
        long MonotonicFrequency { get; }
        DateTimeOffset UtcNow { get; }
    }

    public sealed class SystemClientTimeSource : IClientTimeSource
    {
        public long GetMonotonicTimestamp() { return Stopwatch.GetTimestamp(); }
        public long MonotonicFrequency { get { return Stopwatch.Frequency; } }
        public DateTimeOffset UtcNow { get { return DateTimeOffset.UtcNow; } }

        public static long ElapsedMilliseconds(IClientTimeSource source, long startTimestamp, long endTimestamp)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (source.MonotonicFrequency <= 0) throw new InvalidOperationException("Monotonic clock frequency must be positive.");
            var elapsedTicks = Math.Max(0L, endTimestamp - startTimestamp);
            return (long)(elapsedTicks * 1000.0 / source.MonotonicFrequency);
        }
    }
}
