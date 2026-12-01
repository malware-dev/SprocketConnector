using System.IO;

namespace SprocketConnector.GameTests
{
    /// <summary>Signals between the server and the client of a joined run, each an empty file of its name in the run's signals folder.</summary>
    public sealed class Signals
    {
        readonly string _folder;

        /// <summary>Creates the signals kept in <paramref name="folder" />, the run's signals folder.</summary>
        public Signals(string folder)
        {
            _folder = folder;
        }

        /// <summary>Raises the signal <paramref name="name" />.</summary>
        public void Raise(string name) => File.WriteAllText(Path.Combine(_folder, name), "");

        /// <summary>Returns true if the signal <paramref name="name" /> has been raised.</summary>
        public bool IsRaised(string name) => File.Exists(Path.Combine(_folder, name));
    }
}
