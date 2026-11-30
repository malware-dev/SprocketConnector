namespace SprocketConnector.Moving
{
    /// <summary>Running counts of the moving work's costly steps, and the time the mod's update takes, on the server.</summary>
    /// <remarks>
    ///     Read by the performance game test, which proves the work's costs by these numbers. Each is one increment where the
    ///     work happens, never reset by the mod.
    /// </remarks>
    public class WorkCounts
    {
        /// <summary>How many steps records and keep-clear jobs took.</summary>
        public long Steps;

        /// <summary>How many times a record normalized: worked out what to move.</summary>
        public long Plans;

        /// <summary>How many times one connector's listing of a construct's inventories was made.</summary>
        public long Listings;

        /// <summary>How many walks over a construct's blocks were made, which the listings of one tick share.</summary>
        public long Walks;

        /// <summary>How many times one construct's inventories were counted, a pass over every item they hold.</summary>
        public long CountPasses;

        /// <summary>How many transfers were tried, each a search of the conveyor network.</summary>
        public long Transfers;

        /// <summary>How many gas steps moved gas, each a tick's worth across every joined tank of one gas.</summary>
        public long GasSteps;

        /// <summary>How many times the docked network's directions were listed, after it changed.</summary>
        public long NetworkListings;

        /// <summary>How many times one type's loops were searched for.</summary>
        public long LoopSearches;

        /// <summary>How many ticks the work stopped with more to do, its time or its searches spent.</summary>
        public long Limited;

        /// <summary>How many session updates were timed.</summary>
        public long Updates;

        /// <summary>The time all timed session updates took together, in <see cref="System.Diagnostics.Stopwatch" /> ticks.</summary>
        public long UpdateTicks;

        /// <summary>The longest timed session update, in <see cref="System.Diagnostics.Stopwatch" /> ticks; set to 0 by a reader to time afresh.</summary>
        public long LongestUpdateTicks;

        /// <summary>The time the setup groups' sorting took, in Stopwatch ticks.</summary>
        public long GroupsTicks;

        /// <summary>The longest sorting of the setup groups, in Stopwatch ticks; set to 0 by a reader to time afresh.</summary>
        public long LongestGroupsTicks;

        /// <summary>The time telling players of setups took, in Stopwatch ticks.</summary>
        public long SyncTicks;

        /// <summary>The time transfers took, the game's conveyor search included, in Stopwatch ticks.</summary>
        public long TransferTicks;

        /// <summary>The longest transfer, in Stopwatch ticks; set to 0 by a reader to time afresh.</summary>
        public long LongestTransferTicks;

        /// <summary>The longest step, in Stopwatch ticks; set to 0 by a reader to time afresh.</summary>
        public long LongestStepTicks;

        /// <summary>The time count passes took, in Stopwatch ticks.</summary>
        public long CountTicks;

        /// <summary>The time listings took, their walks included, in Stopwatch ticks.</summary>
        public long ListingTicks;

        /// <summary>Notes one session update that took <paramref name="ticks" /> Stopwatch ticks.</summary>
        public void Timed(long ticks)
        {
            Updates++;
            UpdateTicks += ticks;
            if (ticks > LongestUpdateTicks)
                LongestUpdateTicks = ticks;
        }
    }
}
