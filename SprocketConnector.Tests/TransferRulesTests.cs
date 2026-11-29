using System.Collections.Generic;
using SprocketConnector.Moving;
using SprocketConnector.Setup;
using VRage.Game;
using VRage.Game.ObjectBuilders.Definitions;
using VRage.ObjectBuilders;
using Xunit;

namespace SprocketConnector.Tests
{
    public class TransferRulesTests
    {
        static readonly MyDefinitionId Steel = new MyDefinitionId(typeof(MyObjectBuilder_Component), "SteelPlate");
        static readonly MyDefinitionId Iron = new MyDefinitionId(typeof(MyObjectBuilder_Ingot), "Iron");

        // Item ids are read back by their type's name, which the game's type table knows only once the game fills it at start.
        static TransferRulesTests() => MyObjectBuilderType.RegisterFromAssembly(typeof(MyObjectBuilder_Component).Assembly, true);

        // A setup as the notation describes it, after a trip through its stored form, which must keep every entry.
        static ConnectorSetup Setup(string text)
        {
            var setup = new ConnectorSetup();
            setup.Load(ProtoRoundTrip.Of(SetupNotation.Parse(text).ToStored()));
            Assert.Equal(text, SetupNotation.Write(setup));
            return setup;
        }

        [Fact]
        public void NoSetupMovesNothing()
        {
            Assert.Equal(0, TransferRules.Amount(new ConnectorSetup(), Setup("request except\n"), Steel, ItemKind.Component, 500, 0));
            Assert.Equal(0, TransferRules.Amount(Setup("offer except\n"), new ConnectorSetup(), Steel, ItemKind.Component, 500, 0));
        }

        [Fact]
        public void EverythingToEverythingMovesAll()
        {
            Assert.Equal(500, TransferRules.Amount(Setup("offer except\n"), Setup("request except\n"), Steel, ItemKind.Component, 500, 0));
        }

        [Fact]
        public void HoldBackOffersWhatIsAbove()
        {
            var from = Setup("offer Stock 200 MyObjectBuilder_Component/SteelPlate\n");
            Assert.Equal(300, TransferRules.Offered(from.Offers, Steel, ItemKind.Component, 500));
            Assert.Equal(0, TransferRules.Offered(from.Offers, Steel, ItemKind.Component, 150));
        }

        [Fact]
        public void StockWantsWhatIsShort()
        {
            var to = Setup("request Stock 1000 MyObjectBuilder_Component/SteelPlate\n");
            Assert.Equal(100, TransferRules.Wanted(to.Requests, Steel, ItemKind.Component, 900));
            Assert.Equal(0, TransferRules.Wanted(to.Requests, Steel, ItemKind.Component, 1200));
        }

        [Fact]
        public void AmountIsTheLeastOfOfferedAndWanted()
        {
            var from = Setup("offer Stock 200 MyObjectBuilder_Component/SteelPlate\n");
            var to = Setup("request Stock 1000 MyObjectBuilder_Component/SteelPlate\n");
            Assert.Equal(100, TransferRules.Amount(from, to, Steel, ItemKind.Component, 500, 900));
            Assert.Equal(300, TransferRules.Amount(from, to, Steel, ItemKind.Component, 500, 0));
        }

        [Fact]
        public void UnlistedMovesOnlyInAllExcept()
        {
            var only = Setup("offer None 0 MyObjectBuilder_Ingot/Iron\n");
            Assert.Equal(0, TransferRules.Offered(only.Offers, Steel, ItemKind.Component, 500));
            var except = Setup("offer except\noffer None 0 MyObjectBuilder_Ingot/Iron\n");
            Assert.Equal(500, TransferRules.Offered(except.Offers, Steel, ItemKind.Component, 500));
            Assert.Equal(0, TransferRules.Offered(except.Offers, Iron, ItemKind.Ingot, 500));
        }

        [Fact]
        public void WholeKindIsAllOrNone()
        {
            var only = Setup("request None 0 kind:Ingot\n");
            Assert.Equal(TransferRules.NoLimit, TransferRules.Wanted(only.Requests, Iron, ItemKind.Ingot, 50));
            var except = Setup("request except\nrequest None 0 kind:Ingot\n");
            Assert.Equal(0, TransferRules.Wanted(except.Requests, Iron, ItemKind.Ingot, 50));
            Assert.Equal(TransferRules.NoLimit, TransferRules.Wanted(except.Requests, Steel, ItemKind.Component, 50));
        }

        [Fact]
        public void ItemEntryWinsOverItsKind()
        {
            var setup = Setup("offer None 0 kind:Ingot\noffer Stock 40 MyObjectBuilder_Ingot/Iron\n");
            Assert.Equal(60, TransferRules.Offered(setup.Offers, Iron, ItemKind.Ingot, 100));
        }

        [Fact]
        public void TotalsGiveAndTakeUpToWhatIsLeft()
        {
            var from = Setup("offer Total 50 MyObjectBuilder_Component/SteelPlate\n");
            var to = Setup("request Total 80 MyObjectBuilder_Component/SteelPlate\n");
            Assert.Equal(50, TransferRules.Offered(from.Offers, Steel, ItemKind.Component, 500));
            Assert.Equal(30, TransferRules.Offered(from.Offers, Steel, ItemKind.Component, 30));
            // A requested total ignores what is held: it is how many more, ever.
            Assert.Equal(80, TransferRules.Wanted(to.Requests, Steel, ItemKind.Component, 1000));
            Assert.Equal(50, TransferRules.Amount(from, to, Steel, ItemKind.Component, 500, 1000));
        }

        [Fact]
        public void TotalsCountDownAndGoAtZero()
        {
            var setup = Setup("offer Total 50 MyObjectBuilder_Component/SteelPlate\noffer Stock 10 MyObjectBuilder_Ingot/Iron\n");
            Assert.True(TransferRules.CountDown(setup.Offers, Steel, ItemKind.Component, 20));
            Assert.Equal(30, setup.Offers.Find(Steel).Amount);
            Assert.False(TransferRules.CountDown(setup.Offers, Iron, ItemKind.Ingot, 5));
            Assert.Equal(10, setup.Offers.Find(Iron).Amount);
            Assert.True(TransferRules.CountDown(setup.Offers, Steel, ItemKind.Component, 30));
            Assert.Null(setup.Offers.Find(Steel));
        }

        [Fact]
        public void AUsedUpTotalBesideItsKindLeavesTheKind()
        {
            // As only a saved setup holds: the item's own total wins over its kind while it lasts; used up, it goes, and the
            // kind covers the item, as the list says.
            var setup = Setup("offer None 0 kind:Ingot\noffer Total 50 MyObjectBuilder_Ingot/Iron\n");
            Assert.Equal(50, TransferRules.Offered(setup.Offers, Iron, ItemKind.Ingot, 500));
            TransferRules.CountDown(setup.Offers, Iron, ItemKind.Ingot, 50);
            Assert.Null(setup.Offers.Find(Iron));
            Assert.Equal(500, TransferRules.Offered(setup.Offers, Iron, ItemKind.Ingot, 500));
        }

        [Fact]
        public void AnIngotTotalKeepsItsFraction()
        {
            var setup = Setup("request Total 10.5 MyObjectBuilder_Ingot/Iron\n");
            TransferRules.CountDown(setup.Requests, Iron, ItemKind.Ingot, 10);
            var read = new ConnectorSetup();
            read.Load(ProtoRoundTrip.Of(setup.ToStored()));
            Assert.Equal(0.5, read.Requests.Find(Iron).Amount, 6);
        }

        [Fact]
        public void UneditedTotalsKeepTheServersCount()
        {
            var shown = Setup("offer Total 50 MyObjectBuilder_Component/SteelPlate\noffer Total 40 MyObjectBuilder_Component/Computer\n"
                              + "offer Total 30 MyObjectBuilder_Component/MetalGrid\n");
            var current = Setup("offer Total 20 MyObjectBuilder_Component/SteelPlate\noffer Total 10 MyObjectBuilder_Component/Computer\n");
            // Steel left alone, computers changed by the player, metal grids left alone but used up meanwhile, motors added.
            var sent = Setup("offer Total 50 MyObjectBuilder_Component/SteelPlate\noffer Total 45 MyObjectBuilder_Component/Computer\n"
                             + "offer Total 30 MyObjectBuilder_Component/MetalGrid\noffer Total 5 MyObjectBuilder_Component/Motor\n");
            sent.KeepCounted(shown, current);
            Assert.Equal(20, sent.Offers.Find(Steel).Amount);
            Assert.Equal(45, sent.Offers.Find(Component("Computer")).Amount);
            Assert.Null(sent.Offers.Find(Component("MetalGrid")));
            Assert.Equal(5, sent.Offers.Find(Component("Motor")).Amount);
        }

        [Fact]
        public void ATotalShownTwiceIsLeftAloneAsEither()
        {
            // An ask answered twice under lag: the window was made from the first, the server noted both.
            var first = Setup("offer Total 50 MyObjectBuilder_Component/SteelPlate\n");
            var second = Setup("offer Total 30 MyObjectBuilder_Component/SteelPlate\n");
            var current = Setup("offer Total 20 MyObjectBuilder_Component/SteelPlate\n");
            var sent = Setup("offer Total 50 MyObjectBuilder_Component/SteelPlate\n");
            sent.KeepCounted(new[] { first, second }, current);
            Assert.Equal(20, sent.Offers.Find(Steel).Amount);
        }

        [Fact]
        public void AConstructPassesOnOnlyWhatItBothWantsAndGives()
        {
            // In by one connector, out by another: the loop rule's step through a construct.
            var takesAll = Setup("request None 0 MyObjectBuilder_Component/SteelPlate\n");
            var givesAll = Setup("offer None 0 MyObjectBuilder_Component/SteelPlate\n");
            Assert.True(TransferRules.PassesOn(takesAll, givesAll, Steel, ItemKind.Component));
            // Wants below 500 and gives above 1000: it settles between, and passes nothing on.
            var stocks = Setup("request Stock 500 MyObjectBuilder_Component/SteelPlate\n");
            var holdsBack = Setup("offer Stock 1000 MyObjectBuilder_Component/SteelPlate\n");
            Assert.False(TransferRules.PassesOn(stocks, holdsBack, Steel, ItemKind.Component));
            // Gives nothing on: no step through.
            Assert.False(TransferRules.PassesOn(takesAll, Setup("offer None 0 MyObjectBuilder_Ingot/Iron\n"), Steel, ItemKind.Component));
        }

        static MyDefinitionId Component(string subtype) => new MyDefinitionId(typeof(MyObjectBuilder_Component), subtype);

        [Fact]
        public void AllExceptListsMoveGasesToo()
        {
            // Stage 5: gases sit beside items under the same model, so all-except lists move them as they move items.
            var gas = new MyDefinitionId(typeof(MyObjectBuilder_GasProperties), "Hydrogen");
            Assert.Equal(500, TransferRules.Amount(Setup("offer except\n"), Setup("request except\n"), gas, ItemKind.Gas, 500, 0, 1000, 1000));
        }

        [Fact]
        public void CountedItemsMoveWhole()
        {
            // Ingots are weighed, so a part moves; a counted item's amount is whole already on reading, and a part of one
            // held, as a mod's odd inventory might report, never moves.
            var from = Setup("offer except\noffer Stock 0.5 MyObjectBuilder_Ingot/Iron\n");
            var to = Setup("request except\n");
            Assert.Equal(9.5, TransferRules.Amount(from, to, Iron, ItemKind.Ingot, 10, 0));
            Assert.Equal(9, TransferRules.Amount(from, to, Steel, ItemKind.Component, 9.5, 0));
        }

        [Fact]
        public void ContradictingListsMoveNeitherWay()
        {
            var a = Setup("offer except\nrequest except\n");
            var b = Setup("offer except\nrequest except\n");
            Assert.True(TransferRules.MovesBothWays(a, b, Steel, ItemKind.Component));
            var oneWay = Setup("offer except\n");
            Assert.False(TransferRules.MovesBothWays(a, oneWay, Steel, ItemKind.Component));
            // Stock levels on both sides still contradict: whichever side counts short would draw the steel back.
            var stocking = Setup("offer Stock 0 MyObjectBuilder_Component/SteelPlate\nrequest Stock 2000 MyObjectBuilder_Component/SteelPlate\n");
            var stocked = Setup("offer Stock 100 MyObjectBuilder_Component/SteelPlate\nrequest Stock 500 MyObjectBuilder_Component/SteelPlate\n");
            Assert.True(TransferRules.MovesBothWays(stocking, stocked, Steel, ItemKind.Component));
            // A side that gives only above the stock it wants below settles there: nothing goes back and forth.
            var settling = Setup("offer Stock 1000 MyObjectBuilder_Component/SteelPlate\nrequest Stock 1000 MyObjectBuilder_Component/SteelPlate\n");
            Assert.False(TransferRules.MovesBothWays(settling, a, Steel, ItemKind.Component));
            Assert.Equal(500, TransferRules.Amount(settling, a, Steel, ItemKind.Component, 1500, 0));
        }

        [Fact]
        public void NothingStoredReadsEmpty()
        {
            var setup = SetupNotation.Parse("offer None 0 MyObjectBuilder_Component/SteelPlate\n");
            setup.Load(null);
            Assert.True(setup.IsEmpty);
        }

        [Fact]
        public void AStoredSetupFromAnywhereKeepsTheScreensBounds()
        {
            var stored = new StoredSetup
            {
                Offers = new StoredList
                {
                    IsAllExcept = true,
                    Entries = new List<StoredEntry>
                    {
                        new StoredEntry { What = Steel, Limit = EntryLimit.Total, Amount = 50 },
                        new StoredEntry { What = Iron, Limit = EntryLimit.Stock, Amount = double.NaN },
                        new StoredEntry { What = Iron, Limit = (EntryLimit)7, Amount = 1 },
                        new StoredEntry { IsKind = true, Kind = (ItemKind)99 },
                        new StoredEntry { What = new SerializableDefinitionId { TypeIdString = "MyObjectBuilder_NoSuchType", SubtypeName = "X" }, Limit = EntryLimit.None }
                    }
                },
                Requests = new StoredList { Entries = new List<StoredEntry>() }
            };
            for (var i = 0; i < ConnectorSetup.MostEntries + 50; i++)
                stored.Requests.Entries.Add(new StoredEntry { What = new MyDefinitionId(typeof(MyObjectBuilder_Component), "Part" + i), Limit = EntryLimit.Stock, Amount = 1.5 });
            var setup = new ConnectorSetup();
            setup.Load(ProtoRoundTrip.Of(stored));
            // The total in an all-except list turns None; the rest of the offers do not read.
            Assert.True(setup.Offers.IsAllExcept);
            Assert.Single(setup.Offers.Entries);
            Assert.Equal(EntryLimit.None, setup.Offers.Entries[0].Limit);
            Assert.Equal(0, setup.Offers.Entries[0].Amount);
            // No more than a list holds, each counted item's amount whole.
            Assert.Equal(ConnectorSetup.MostEntries, setup.Requests.Entries.Count);
            Assert.Equal(2, setup.Requests.Entries[0].Amount);
        }

        [Fact]
        public void ASetupLoadedFromAnotherHoldsTheSameLists()
        {
            // As the setup screen makes its draft from a connector's setup.
            var setup = SetupNotation.Parse("offer except\nrequest Total 5 MyObjectBuilder_Component/SteelPlate\nrequest None 0 kind:Ingot\n");
            var copy = new ConnectorSetup();
            copy.Load(setup.ToStored());
            Assert.True(copy.HasSameLists(setup));
            copy.Requests.Entries[0].Amount = 4;
            Assert.False(copy.HasSameLists(setup));
            Assert.False(new ConnectorSetup().HasSameLists(setup));
        }

        [Theory]
        [InlineData("Docks", "Docks")]
        [InlineData("  Docks ", "Docks")]
        [InlineData("default", "Default")]
        [InlineData("  DEFAULT ", "Default")]
        [InlineData("", "Default")]
        [InlineData("   ", "Default")]
        [InlineData(null, "Default")]
        public void GroupNamesAreTrimmedAndDefaultIsOne(string typed, string name)
        {
            Assert.Equal(name, GroupNames.Clean(typed));
        }

        [Fact]
        public void GroupNamesMatchWithoutCase()
        {
            Assert.True(GroupNames.AreSame("docks ", "Docks"));
            Assert.True(GroupNames.AreSame("", "DEFAULT"));
            Assert.False(GroupNames.AreSame("Docks", "Hangar"));
            Assert.Equal(GroupNames.LongestName, GroupNames.Clean(new string('x', 60)).Length);
        }

        static readonly MyDefinitionId Hydrogen = new MyDefinitionId(typeof(MyObjectBuilder_GasProperties), "Hydrogen");

        [Fact]
        public void AGasStockLevelIsAShareOfItsTanks()
        {
            // Tanks of 1000 litres in all, holding 500: a stock level of 80% wants 300 more.
            var to = Setup("request Stock 80 MyObjectBuilder_GasProperties/Hydrogen\n");
            Assert.Equal(300, TransferRules.Wanted(to.Requests, Hydrogen, ItemKind.Gas, 500, 1000), 6);
            Assert.Equal(0, TransferRules.Wanted(to.Requests, Hydrogen, ItemKind.Gas, 900, 1000), 6);
        }

        [Fact]
        public void AGasHoldBackIsAShareOfItsTanks()
        {
            // Tanks of 2000 litres in all, holding 1000: holding back 30% gives 400.
            var from = Setup("offer Stock 30 MyObjectBuilder_GasProperties/Hydrogen\n");
            Assert.Equal(400, TransferRules.Offered(from.Offers, Hydrogen, ItemKind.Gas, 1000, 2000), 6);
        }

        [Fact]
        public void AGasMovesAsTheListsSay()
        {
            var from = Setup("offer None 0 MyObjectBuilder_GasProperties/Hydrogen\n");
            var to = Setup("request Stock 100 MyObjectBuilder_GasProperties/Hydrogen\n");
            Assert.Equal(400, TransferRules.Amount(from, to, Hydrogen, ItemKind.Gas, 5000, 600, 10000, 1000), 6);
            Assert.True(TransferRules.Allows(from, to, Hydrogen, ItemKind.Gas));
            Assert.False(TransferRules.Allows(to, from, Hydrogen, ItemKind.Gas));
        }

        [Fact]
        public void AGasTotalIsLitresAndGoesBelowALitre()
        {
            var setup = Setup("request Total 100 MyObjectBuilder_GasProperties/Hydrogen\n");
            Assert.Equal(100, TransferRules.Wanted(setup.Requests, Hydrogen, ItemKind.Gas, 0, 1000000));
            TransferRules.CountDown(setup.Requests, Hydrogen, ItemKind.Gas, 99.5);
            Assert.Null(setup.Requests.Find(Hydrogen));
        }
    }
}
