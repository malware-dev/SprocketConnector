using System;

namespace SprocketConnector.Moving
{
    /// <summary>Work on the server done a transfer at a time, sharing each tick's few searches of the conveyor network.</summary>
    public interface IJob
    {
        /// <summary>Returns true once the job is gone for good, as when its pair unlocked.</summary>
        bool IsDone { get; }

        /// <summary>When the job next needs a step, in play time: at or before now while it has work, <see cref="TimeSpan.MaxValue" /> until woken.</summary>
        TimeSpan DueAt { get; }

        /// <summary>Takes one step, which may cost one search of the conveyor network; returns true if it did.</summary>
        bool Step(TimeSpan now);

        /// <summary>Notes that a step threw at <paramref name="now" />: the job rests before it tries again.</summary>
        void Fail(TimeSpan now);
    }
}
