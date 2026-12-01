using System;
using System.Collections;
using System.Globalization;
using System.Reflection;
using VRage.Game;

namespace SprocketConnector.GameTests
{
    /// <summary>A short way for game tests to write a connector's setup: one line an entry, as <c>offer|request limit amount type/subtype</c>.</summary>
    /// <remarks>
    ///     Test notation only, never stored or sent: <c>offer except</c> makes a list all-except, <c>kind:Ingot</c> names a
    ///     whole kind, <c>manual</c> turns Automatic off, <c>keep clear</c> turns Keep clear on, and <c>group Name</c> puts the
    ///     connector in that setup group, Default where none is named. The mod is compiled by the game, so it is reached by
    ///     reflection, through the server's setup groups.
    /// </remarks>
    public static class SetupNotation
    {
        /// <summary>Gives <paramref name="connector" />, the mod's ConnectorBlock, the setup <paramref name="text" /> describes, as the lists of its group; throws on a line it cannot read.</summary>
        public static void Apply(object connector, string text)
        {
            var connectorType = connector.GetType();
            var mod = connectorType.Assembly;
            var setupType = mod.GetType("SprocketConnector.Setup.ConnectorSetup", true);
            connectorType.GetField("IsAutomatic").SetValue(connector, true);
            connectorType.GetField("KeepsClear").SetValue(connector, false);
            string group;
            var setup = Read(mod, text, connector, out group);

            // Into the group as the setup screen puts it there, its lists then the group's.
            var session = mod.GetType("SprocketConnector.ConnectorSession", true).GetProperty("Instance").GetValue(null);
            var groups = session.GetType().GetProperty("Groups").GetValue(session);
            var setupGroup = groups.GetType().GetMethod("Move").Invoke(groups, new[] { connector, group, setup });
            var groupSetup = setupGroup.GetType().GetProperty("Setup").GetValue(setupGroup);
            var stored = setupType.GetMethod("ToStored").Invoke(setup, null);
            setupType.GetMethod("Load").Invoke(groupSetup, new[] { stored });
            setupGroup.GetType().GetProperty("HasLists").SetValue(setupGroup, true);
        }

        /// <summary>Returns the lists <paramref name="text" /> describes, as a ConnectorSetup of the mod's assembly <paramref name="mod" />; its other lines are left out.</summary>
        public static object Lists(Assembly mod, string text)
        {
            string group;
            return Read(mod, text, null, out group);
        }

        // The lists text describes, setting the switches it names on connector where one is given; throws on a line it cannot read.
        static object Read(Assembly mod, string text, object connector, out string group)
        {
            var setupType = mod.GetType("SprocketConnector.Setup.ConnectorSetup", true);
            var entryType = mod.GetType("SprocketConnector.Setup.TransferEntry", true);
            var limitType = mod.GetType("SprocketConnector.Setup.EntryLimit", true);
            var kindType = mod.GetType("SprocketConnector.Setup.ItemKind", true);
            var setup = Activator.CreateInstance(setupType);
            group = "Default";
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (line.Length == 0)
                    continue;
                if (line == "manual")
                {
                    connector?.GetType().GetField("IsAutomatic").SetValue(connector, false);
                    continue;
                }

                if (line == "keep clear")
                {
                    connector?.GetType().GetField("KeepsClear").SetValue(connector, true);
                    continue;
                }

                if (line.StartsWith("group ", StringComparison.Ordinal))
                {
                    group = line.Substring(6);
                    continue;
                }

                var parts = line.Split(new[] { ' ' }, 4);
                var listField = parts[0] == "offer" ? "Offers" : parts[0] == "request" ? "Requests" : null;
                if (listField == null)
                    throw new FormatException("Not a setup line: " + line);
                var list = setupType.GetField(listField).GetValue(setup);
                if (parts.Length == 2 && parts[1] == "except")
                {
                    list.GetType().GetField("IsAllExcept").SetValue(list, true);
                    continue;
                }

                if (parts.Length != 4)
                    throw new FormatException("Not a setup line: " + line);
                var entry = Activator.CreateInstance(entryType);
                entryType.GetField("Limit").SetValue(entry, Enum.Parse(limitType, parts[1]));
                entryType.GetField("Amount").SetValue(entry, double.Parse(parts[2], CultureInfo.InvariantCulture));
                if (parts[3].StartsWith("kind:", StringComparison.Ordinal))
                    entryType.GetField("Kind").SetValue(entry, Enum.Parse(kindType, parts[3].Substring(5)));
                else
                {
                    var slash = parts[3].IndexOf('/');
                    MyDefinitionId what;
                    if (slash < 0 || !MyDefinitionId.TryParse(parts[3].Substring(0, slash), parts[3].Substring(slash + 1), out what))
                        throw new FormatException("Not an item id: " + parts[3]);
                    entryType.GetField("What").SetValue(entry, what);
                }

                ((IList)list.GetType().GetField("Entries").GetValue(list)).Add(entry);
            }

            return setup;
        }

        /// <summary>Returns how many entries <paramref name="setup" />, the mod's ConnectorSetup, holds in its offers and requests together.</summary>
        public static int CountEntries(object setup)
        {
            var count = 0;
            foreach (var name in new[] { "Offers", "Requests" })
            {
                var list = setup.GetType().GetField(name).GetValue(setup);
                count += ((IList)list.GetType().GetField("Entries", BindingFlags.Public | BindingFlags.Instance).GetValue(list)).Count;
            }

            return count;
        }
    }
}
