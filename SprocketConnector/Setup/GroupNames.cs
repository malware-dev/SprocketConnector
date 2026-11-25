using System;

namespace SprocketConnector.Setup
{
    /// <summary>Setup group names as players type them: trimmed, compared without case, and an empty one meaning Default.</summary>
    public static class GroupNames
    {
        /// <summary>The group every connector starts in.</summary>
        public const string Default = "Default";

        /// <summary>The longest name a group may have, in characters.</summary>
        public const int LongestName = 40;

        /// <summary>Returns <paramref name="typed" /> as a group name: trimmed and cut to the longest, Default where nothing is left, and Default's own spelling for any case of it.</summary>
        public static string Clean(string typed)
        {
            var name = (typed ?? "").Trim();
            if (name.Length > LongestName)
                name = name.Substring(0, LongestName).TrimEnd();
            return name.Length == 0 || IsDefault(name) ? Default : name;
        }

        /// <summary>Returns the key two names share when they name the same group.</summary>
        public static string KeyOf(string name) => Clean(name).ToUpperInvariant();

        /// <summary>Returns true if <paramref name="name" /> names the Default group.</summary>
        public static bool IsDefault(string name)
        {
            var trimmed = (name ?? "").Trim();
            return trimmed.Length == 0 || string.Equals(trimmed, Default, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Returns true if <paramref name="a" /> and <paramref name="b" /> name the same group.</summary>
        public static bool AreSame(string a, string b) => KeyOf(a) == KeyOf(b);
    }
}
