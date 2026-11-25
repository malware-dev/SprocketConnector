using System.Collections.Generic;

namespace SprocketConnector.Moving
{
    /// <summary>The timetable of what waits for a later tick: each shift is looked at only on the tick it is due, or once in a hundred ticks before.</summary>
    /// <remarks>
    ///     Sprocket's rota's design (`Sprocket.Host.SpaceEngineers/Framework/Running/Rota.cs`), as the mod's own code: the mod
    ///     runs without Sprocket. A shift sits in the list for its tick's place in a turn of a hundred, so a tick visits one
    ///     list, and a shift due further off is passed over once a turn until its tick.
    /// </remarks>
    public sealed class Rota
    {
        /// <summary>How many places a turn has: a shift due further off than this is looked at once a turn until due.</summary>
        public const int Places = 100;

        readonly List<Shift>[] _places = new List<Shift>[Places];
        readonly List<Shift> _due = new List<Shift>();
        int _last;
        bool _isStarted;

        /// <summary>Initializes an empty timetable.</summary>
        public Rota()
        {
            for (var i = 0; i < Places; i++)
                _places[i] = new List<Shift>();
        }

        /// <summary>How many shifts are on the timetable.</summary>
        public int Count { get; private set; }

        /// <summary>Puts <paramref name="shift" /> on the timetable for <paramref name="tick" />, or for the next tick run if that has passed.</summary>
        public void At(Shift shift, int tick)
        {
            Leave(shift);
            if (_isStarted && tick <= _last)
                tick = _last + 1;
            shift.At = tick;
            var list = _places[Place(tick)];
            shift.List = list;
            shift.Index = list.Count;
            list.Add(shift);
            Count++;
        }

        /// <summary>Takes <paramref name="shift" /> off the timetable; one off it already is left as it is.</summary>
        public void Leave(Shift shift)
        {
            var list = shift.List;
            if (list == null)
                return;
            var last = list.Count - 1;
            var moved = list[last];
            list[shift.Index] = moved;
            moved.Index = shift.Index;
            list.RemoveAt(last);
            shift.List = null;
            Count--;
        }

        /// <summary>Takes off and does every shift due from the tick after the last one run up to <paramref name="tick" />.</summary>
        public void Run(int tick)
        {
            // A first run, or a counter gone back, starts here; a gap longer than a turn owes no more than one turn's places.
            if (!_isStarted || tick <= _last)
                _last = tick - 1;
            else if (tick - _last > Places)
                _last = tick - Places;
            _isStarted = true;
            while (_last < tick)
            {
                _last++;
                Turn(_last);
            }
        }

        void Turn(int tick)
        {
            _due.Clear();
            var list = _places[Place(tick)];
            // One by one: the framework the game runs copies a list added whole through an array of its own.
            for (var i = 0; i < list.Count; i++)
            {
                if (list[i].At <= tick)
                    _due.Add(list[i]);
            }

            foreach (var shift in _due)
            {
                // Taken off or moved by a shift done before it this tick.
                if (shift.List != list || shift.At > tick)
                    continue;
                Leave(shift);
                shift.Due();
            }

            _due.Clear();
        }

        static int Place(int tick)
        {
            var at = tick % Places;
            return at < 0 ? at + Places : at;
        }
    }
}
