using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SprocketConnector.Moving
{
    /// <summary>A move still under way as the world saved: its two connectors, that way round, and whether it was a press.</summary>
    public struct SavedMove
    {
        /// <summary>Initializes a saved move.</summary>
        public SavedMove(long from, long to, bool isAutomatic)
        {
            From = from;
            To = to;
            IsAutomatic = isAutomatic;
        }

        /// <summary>The entity id of the connector whose construct items leave.</summary>
        public long From { get; }

        /// <summary>The entity id of the connector whose construct items go to.</summary>
        public long To { get; }

        /// <summary>Whether it was an automatic exchange's move, rather than a press.</summary>
        public bool IsAutomatic { get; }
    }

    /// <summary>The text the moves under way are saved as, with the world: a format line, then one move a line.</summary>
    /// <remarks>
    ///     Persisted: a world saved by this version is read by every later one. A move is <c>from to auto</c> or
    ///     <c>from to press</c>, by entity id. Only which moves were under way is kept, never amounts: those are always counted
    ///     afresh, so a move taken up again plans from what the constructs hold then.
    /// </remarks>
    public static class SavedMoves
    {
        // Persisted, with the words below.
        const string FormatLine = "moves 1";
        const string AutomaticWord = "auto";
        const string PressWord = "press";

        /// <summary>Writes <paramref name="moves" /> as text.</summary>
        public static string Write(IEnumerable<SavedMove> moves)
        {
            var text = new StringBuilder(FormatLine).Append('\n');
            foreach (var move in moves)
            {
                text.Append(move.From.ToString(CultureInfo.InvariantCulture)).Append(' ')
                    .Append(move.To.ToString(CultureInfo.InvariantCulture)).Append(' ')
                    .Append(move.IsAutomatic ? AutomaticWord : PressWord).Append('\n');
            }

            return text.ToString();
        }

        /// <summary>Reads the moves in <paramref name="text" /> into <paramref name="moves" />; returns why it could not, or empty.</summary>
        /// <remarks>Empty text is a world with no moves saved. Text of another format, as from a newer version, reads as none.</remarks>
        public static string Read(string text, List<SavedMove> moves)
        {
            moves.Clear();
            if (string.IsNullOrWhiteSpace(text))
                return "";
            var lines = text.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (lines[0].Trim().TrimStart('﻿') != FormatLine)
                return "the saved moves are of an unknown format";
            for (var i = 1; i < lines.Length; i++)
            {
                var line = lines[i].Trim();
                if (line.Length == 0)
                    continue;
                var words = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                long from, to;
                if (words.Length != 3
                    || !long.TryParse(words[0], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out from)
                    || !long.TryParse(words[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out to)
                    || (words[2] != AutomaticWord && words[2] != PressWord))
                {
                    moves.Clear();
                    return "a saved move could not be read";
                }

                moves.Add(new SavedMove(from, to, words[2] == AutomaticWord));
            }

            return "";
        }
    }
}
