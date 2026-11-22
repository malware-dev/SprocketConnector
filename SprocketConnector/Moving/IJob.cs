using System;

namespace SprocketConnector.Moving
{
    /// <summary>Work on the server done a transfer at a time, sharing each tick's few searches of the conveyor network.</summary>
    public interface IJob
    {
        /// <summary>Returns true once the job has nothing left to do.</summary>
        bool IsDone { get; }

        /// <summary>Takes one step, which may cost one search of the conveyor network; returns true if it did.</summary>
        bool Step(TimeSpan now);

        /// <summary>Ends the job after a step failed.</summary>
        void Fail();
    }
}
