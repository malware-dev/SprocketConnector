using System;
using System.Globalization;
using System.Text;
using SprocketConnector.Setup;
using VRage.Game;

namespace SprocketConnector.Tests
{
    /// <summary>A short way for tests to write a setup: one line an entry, as <c>offer|request limit amount type/subtype</c>.</summary>
    /// <remarks>
    ///     Test notation only, never stored or sent: <c>offer except</c> makes a list all-except, and <c>kind:Ingot</c> names a
    ///     whole kind.
    /// </remarks>
    public static class SetupNotation
    {
        /// <summary>Returns the setup <paramref name="text" /> describes; throws on a line it cannot read.</summary>
        public static ConnectorSetup Parse(string text)
        {
            var setup = new ConnectorSetup();
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (line.Length == 0)
                    continue;
                var parts = line.Split(new[] { ' ' }, 4);
                var list = parts[0] == "offer" ? setup.Offers : parts[0] == "request" ? setup.Requests : null;
                if (list == null)
                    throw new FormatException("Not a setup line: " + line);
                if (parts.Length == 2 && parts[1] == "except")
                {
                    list.IsAllExcept = true;
                    continue;
                }

                if (parts.Length != 4)
                    throw new FormatException("Not a setup line: " + line);
                var entry = new TransferEntry
                {
                    Limit = (EntryLimit)Enum.Parse(typeof(EntryLimit), parts[1]),
                    Amount = double.Parse(parts[2], CultureInfo.InvariantCulture)
                };
                if (parts[3].StartsWith("kind:", StringComparison.Ordinal))
                    entry.Kind = (ItemKind)Enum.Parse(typeof(ItemKind), parts[3].Substring(5));
                else
                {
                    var slash = parts[3].IndexOf('/');
                    if (slash < 0 || !MyDefinitionId.TryParse(parts[3].Substring(0, slash), parts[3].Substring(slash + 1), out entry.What))
                        throw new FormatException("Not an item id: " + parts[3]);
                }

                list.Entries.Add(entry);
            }

            return setup;
        }

        /// <summary>Returns <paramref name="setup" /> in the notation <see cref="Parse" /> reads.</summary>
        public static string Write(ConnectorSetup setup)
        {
            var text = new StringBuilder();
            Write(text, "offer", setup.Offers);
            Write(text, "request", setup.Requests);
            return text.ToString();
        }

        static void Write(StringBuilder text, string word, TransferList list)
        {
            if (list.IsAllExcept)
                text.Append(word).Append(" except\n");
            foreach (var entry in list.Entries)
            {
                text.Append(word).Append(' ').Append(entry.Limit).Append(' ')
                    .Append(entry.Amount.ToString("R", CultureInfo.InvariantCulture)).Append(' ')
                    .Append(entry.IsKind ? "kind:" + entry.Kind.Value : entry.What.TypeId + "/" + entry.What.SubtypeName).Append('\n');
            }
        }
    }
}
