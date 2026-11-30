using System;
using System.Collections.Generic;
using System.IO;
using Lumel.Screens;
using Lumel.Sim;
using SprocketConnector.Admin;
using SprocketConnector.Setup;
using SprocketConnector.SetupScreen;
using VRage.Game;
using VRage.Game.ObjectBuilders.Definitions;
using VRage.Utils;
using VRageMath;

namespace SprocketConnector.Shots
{
    /// <summary>Writes pictures of the setup screen over a made-up setup into the folder given, or the current one.</summary>
    public static class Program
    {
        // The mod's repository: the folder holding the solution, found upward from the harness's own output folder, whatever
        // depth the build configuration and platform put it at.
        static readonly string Repository = FindRepository();

        static string FindRepository()
        {
            for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
            {
                if (File.Exists(Path.Combine(folder.FullName, "SprocketConnector.slnx")))
                    return folder.FullName;
            }

            throw new InvalidOperationException("No SprocketConnector.slnx above " + AppContext.BaseDirectory);
        }

        // Lumel's own materials and pictures, which the mod packs from the package: the sim reads them from the package itself.
        static readonly string LumelContent = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".nuget", "packages", "mal.mdkmodmixin.lumel", LumelVersion(), "contentFiles", "cs", "any", "Shared", "Content");

        // The Lumel version the harness is built against, which its project file hands it.
        static string LumelVersion()
        {
            foreach (System.Reflection.AssemblyMetadataAttribute data in typeof(Program).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false))
            {
                if (data.Key == "LumelVersion")
                    return data.Value;
            }

            throw new InvalidOperationException("The project file names no Lumel version.");
        }

        /// <summary>Writes the pictures.</summary>
        [STAThread]
        public static void Main(string[] arguments)
        {
            var folder = arguments.Length > 0 ? arguments[0] : Environment.CurrentDirectory;
            Directory.CreateDirectory(folder);
            if (MyLog.Default == null)
                MyLog.Default = new MyLog();
            var content = new SimContent().Mod(LumelContent).Mod(Path.Combine(Repository, "SprocketConnector", "Content"))
                .Mod(Path.Combine(Repository, "..", "Maltek.Symbols", "Maltek.Symbols", "Content"));
            Texts.Load(Path.Combine(Repository, "SprocketConnector", "Content", "Data", "Localization"), VRage.MyLanguagesEnum.English);
            var catalog = Catalog();

            var workspace = new Workspace();
            new SetupWindow(workspace, catalog, "Connector setup - Dock 3", Setup(), View("Default", 1), delegate { }, delegate { });
            Save(Path.Combine(folder, "setup.png"), content, workspace);

            // The setup group, shared and with its list open, to judge how it reads.
            workspace = new Workspace();
            new SetupWindow(workspace, catalog, "Connector setup - Dock 3", Setup(), View("Docks", 4), delegate { }, delegate { });
            Save(Path.Combine(folder, "setup-group.png"), content, workspace);
            workspace = new Workspace();
            var grouped = new SetupWindow(workspace, catalog, "Connector setup - Dock 3", Setup(), View("Default", 1), delegate { }, delegate { });
            grouped.OpenGroups();
            Save(Path.Combine(folder, "setup-group-open.png"), content, workspace);

            var allExcept = Setup();
            allExcept.Offers.IsAllExcept = true;
            allExcept.Offers.Entries.RemoveAll(entry => entry.Limit == EntryLimit.Total);
            workspace = new Workspace();
            new SetupWindow(workspace, catalog, "Connector setup - Dock 3", allExcept, View("Default", 1), delegate { }, delegate { });
            Save(Path.Combine(folder, "setup-all-except.png"), content, workspace);

            // Every kind held whole, to judge the kinds' marks side by side.
            var kinds = new ConnectorSetup();
            foreach (ItemKind kind in Enum.GetValues(typeof(ItemKind)))
                kinds.Offers.Add(new TransferEntry { Kind = kind });
            workspace = new Workspace();
            new SetupWindow(workspace, catalog, "Connector setup - Dock 3", kinds, View("Default", 1), delegate { }, delegate { });
            Save(Path.Combine(folder, "setup-kinds.png"), content, workspace);

            workspace = new Workspace();
            // A list holding ingots whole, so the picker shows that kind covered; ores ticked as a kind, a component on its own.
            var held = new TransferList();
            held.Add(new TransferEntry { Kind = ItemKind.Ingot });
            var picker = new ItemPicker(workspace, catalog, held, delegate { });
            picker.Open(workspace);
            Tick(picker, "Ores", "Steel Plate");
            Save(Path.Combine(folder, "picker.png"), content, workspace);

            // A list holding Uranium Ingot on its own: ticking the Ingots heading and adding asks first.
            var single = new TransferList();
            single.Add(new TransferEntry { What = Ingot("Uranium"), Limit = EntryLimit.Stock, Amount = 20 });
            workspace = new Workspace();
            picker = new ItemPicker(workspace, catalog, single, delegate { });
            picker.Open(workspace);
            Tick(picker, "Ingots");
            foreach (var button in Find<Lumel.Controls.Button>(picker))
            {
                if (button.Text != null && button.Text.StartsWith("Add ("))
                    button.Command.Execute();
            }

            Save(Path.Combine(folder, "picker-replace.png"), content, workspace);

            // The admin window before the server's first answer, and with a busy second shown.
            workspace = new Workspace();
            new AdminWindow(workspace, delegate { });
            Save(Path.Combine(folder, "admin-waiting.png"), content, workspace);
            workspace = new Workspace();
            new AdminWindow(workspace, delegate { }).Show(new AdminStats
            {
                MillisecondsPerTick = 1,
                AverageMilliseconds = 1.34f,
                LongestMilliseconds = 4.71f,
                Ticks = 60,
                LimitedTicks = 52,
                Transfers = 588,
                DockedPairs = 40,
                ExchangingPairs = 37
            });
            Save(Path.Combine(folder, "admin.png"), content, workspace);
        }

        // A view of Station Alpha's groups, with the connector in name, shared by members.
        static SetupView View(string name, int members) => new SetupView
        {
            Group = name,
            Construct = "Station Alpha",
            Groups = new List<GroupView>
            {
                new GroupView { Name = "Default", Members = name == "Default" ? members : 3 },
                new GroupView { Name = "Docks", Members = name == "Docks" ? members : 4 },
                new GroupView { Name = "Hangar", Members = 2 }
            }
        };

        // Presses the box of each row naming one of names, as a player's clicks would: the picker keeps its rows to itself.
        static void Tick(ItemPicker picker, params string[] names)
        {
            foreach (var row in Find<PickerRow>(picker))
            {
                foreach (var label in Find<Lumel.Text.Label>(row))
                {
                    if (Array.IndexOf(names, label.Text) < 0)
                        continue;
                    foreach (var box in Find<Lumel.Controls.CheckBox>(row))
                        box.Command.Execute();
                }
            }
        }

        static IEnumerable<T> Find<T>(Lumel.Element root) where T : Lumel.Element
        {
            if (root is T found)
                yield return found;
            var children = root switch
            {
                Lumel.ContentControl content => content.Content == null ? Array.Empty<Lumel.Element>() : new[] { content.Content },
                Lumel.Panel panel => (IEnumerable<Lumel.Element>)panel.Children,
                _ => Array.Empty<Lumel.Element>()
            };
            foreach (var child in children)
            {
                foreach (var inner in Find<T>(child))
                    yield return inner;
            }
        }

        static void Save(string file, SimContent content, Workspace workspace)
        {
            SimShot.Save(file, 1920, 1080, content, workspace, SimShot.Plain(new Color(13, 20, 25)));
            Console.WriteLine(file);
        }

        static void Open(this ItemPicker picker, Workspace workspace) => workspace.Open(picker);

        static MyDefinitionId Component(string subtype) => new MyDefinitionId(typeof(MyObjectBuilder_Component), subtype);

        static MyDefinitionId Ingot(string subtype) => new MyDefinitionId(typeof(MyObjectBuilder_Ingot), subtype);

        static MyDefinitionId Ore(string subtype) => new MyDefinitionId(typeof(MyObjectBuilder_Ore), subtype);

        static MyDefinitionId Gas(string subtype) => new MyDefinitionId(typeof(MyObjectBuilder_GasProperties), subtype);

        static ItemCatalog Catalog()
        {
            var named = new List<KeyValuePair<MyDefinitionId, string>>();
            void Name(MyDefinitionId id, string name) => named.Add(new KeyValuePair<MyDefinitionId, string>(id, name));
            Name(Gas("Hydrogen"), "Hydrogen");
            Name(Gas("Oxygen"), "Oxygen");
            Name(Ore("Iron"), "Iron Ore");
            Name(Ore("Ice"), "Ice");
            Name(Ingot("Iron"), "Iron Ingot");
            Name(Ingot("Uranium"), "Uranium Ingot");
            Name(Component("SteelPlate"), "Steel Plate");
            Name(Component("InteriorPlate"), "Interior Plate");
            Name(Component("Construction"), "Construction Comp.");
            Name(Component("MetalGrid"), "Metal Grid");
            Name(Component("Computer"), "Computer");
            Name(Component("Motor"), "Motor");
            return new ItemCatalog(named);
        }

        static ConnectorSetup Setup()
        {
            var setup = new ConnectorSetup();
            setup.Offers.Entries.Add(new TransferEntry { What = Component("SteelPlate"), Limit = EntryLimit.Stock, Amount = 200 });
            setup.Offers.Entries.Add(new TransferEntry { What = Gas("Hydrogen"), Limit = EntryLimit.Stock, Amount = 30 });
            setup.Offers.Entries.Add(new TransferEntry { What = Component("Computer"), Limit = EntryLimit.Total, Amount = 500 });
            setup.Requests.Entries.Add(new TransferEntry { What = Ingot("Uranium"), Limit = EntryLimit.Stock, Amount = 50 });
            setup.Requests.Entries.Add(new TransferEntry { What = Gas("Oxygen"), Limit = EntryLimit.Stock, Amount = 80 });
            setup.Requests.Entries.Add(new TransferEntry { What = Ore("Ice"), Limit = EntryLimit.None });
            setup.Offers.Entries.Add(new TransferEntry { What = Ore("Iron"), Limit = EntryLimit.None });
            setup.Offers.Entries.Add(new TransferEntry { Kind = ItemKind.Ingot, Limit = EntryLimit.None });
            return setup;
        }
    }
}
