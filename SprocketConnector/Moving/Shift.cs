using System;
using System.Collections.Generic;

namespace SprocketConnector.Moving
{
    /// <summary>One thing on the timetable: the tick it is due on, and what is done when it comes round.</summary>
    /// <remarks>Made once and moved on and off the timetable, so being due allocates nothing.</remarks>
    public sealed class Shift
    {
        /// <summary>Initializes a shift doing <paramref name="due" /> when it comes round.</summary>
        public Shift(Action due)
        {
            Due = due;
        }

        /// <summary>What is done when the shift comes round.</summary>
        public Action Due { get; }

        /// <summary>The tick the shift is due on.</summary>
        public int At;

        /// <summary>The timetable's list the shift sits in, or null while it is off it.</summary>
        public List<Shift> List;

        /// <summary>Where in <see cref="List" /> the shift sits, so it is taken out without a search.</summary>
        public int Index;
    }
}
