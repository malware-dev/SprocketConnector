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

        // A setup read from its saved text, whose every line must have been read.
        static ConnectorSetup Setup(string text)
        {
            var setup = new ConnectorSetup();
            setup.Read("1\n" + text);
            Assert.Equal(text.TrimEnd('\n'), setup.Write().Substring(2).TrimEnd('\n'));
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
        public void TotalsMoveNothingYet()
        {
            var from = Setup("offer Total 50 MyObjectBuilder_Component/SteelPlate\n");
            var to = Setup("request Total 50 MyObjectBuilder_Component/SteelPlate\n");
            Assert.Equal(0, TransferRules.Offered(from.Offers, Steel, ItemKind.Component, 500));
            Assert.Equal(0, TransferRules.Wanted(to.Requests, Steel, ItemKind.Component, 0));
        }

        [Fact]
        public void GasesAreNotItems()
        {
            var gas = new MyDefinitionId(typeof(MyObjectBuilder_GasProperties), "Hydrogen");
            Assert.Equal(0, TransferRules.Amount(Setup("offer except\n"), Setup("request except\n"), gas, ItemKind.Gas, 500, 0));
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
        public void UnreadableSetupMovesNothing()
        {
            var newer = new ConnectorSetup();
            newer.Read("2\nsomething new\n");
            Assert.Equal(0, TransferRules.Amount(newer, Setup("request except\n"), Steel, ItemKind.Component, 100, 0));
        }

        [Fact]
        public void AutomaticRoundTrips()
        {
            var setup = new ConnectorSetup { IsAutomatic = false, KeepsClear = true };
            var copy = setup.Copy();
            Assert.False(copy.IsAutomatic);
            Assert.True(copy.KeepsClear);
            Assert.True(new ConnectorSetup().IsAutomatic);
            Assert.False(copy.IsEmpty);
        }
    }
}
