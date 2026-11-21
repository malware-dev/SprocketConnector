using VRage;
using VRage.Utils;

namespace SprocketConnector
{
    /// <summary>The mod's texts, loaded into the game's own table of texts and read back out of it by key.</summary>
    /// <remarks>
    ///     Static because the game's table is: it is one for the whole game, and terminal controls read their titles from it
    ///     by id. <c>MyTexts.LoadTexts</c> reads every <c>.resx</c> in the folder whose name holds <c>MyTexts</c>, and lays
    ///     each file's culture over the file with none, so a key a translation lacks keeps its English.
    /// </remarks>
    public static class Texts
    {
        /// <summary>The language last loaded, or null before the first load.</summary>
        public static MyLanguagesEnum? Language { get; private set; }

        /// <summary>Loads the texts in <paramref name="folder" />, the mod's own <c>Data\Localization</c>, for <paramref name="language" />.</summary>
        /// <remarks>The game does not reload a mod's texts itself, so a change of language needs another load.</remarks>
        public static void Load(string folder, MyLanguagesEnum language)
        {
            MyTexts.MyLanguageDescription description;
            if (!MyTexts.Languages.TryGetValue(language, out description) || description == null)
                MyTexts.LoadTexts(folder);
            else
                MyTexts.LoadTexts(folder, description.CultureName, description.SubcultureName);
            Language = language;
        }

        /// <summary>Returns the text under <paramref name="key" />, or the key itself where none is loaded.</summary>
        public static string Get(string key)
        {
            var id = MyStringId.GetOrCompute(key);
            return MyTexts.Exists(id) ? MyTexts.GetString(id) : key;
        }

        /// <summary>Returns the text under <paramref name="key" /> with <c>{<paramref name="name" />}</c> filled in by <paramref name="value" />.</summary>
        public static string Fill(string key, string name, string value) => Get(key).Replace("{" + name + "}", value);

        /// <summary>Returns the id of the text under <paramref name="key" />, for what the game looks up itself, such as a terminal control's title.</summary>
        public static MyStringId Id(string key) => MyStringId.GetOrCompute(key);
    }
}
