using AccentHold.Accents;

namespace AccentHold.Tests;

[TestClass]
internal sealed class AccentTableTests
{
    [TestMethod]
    public void A_capital_has_variants_of_its_own()
    {
        var table = new AccentTable();

        CollectionAssert.AreEqual(new[] { "ß", "ş", "ș", "ś", "š" }, table.VariantsOf('s'));
        CollectionAssert.AreEqual(new[] { "ẞ", "Ś", "Š", "Ş", "Ș" }, table.VariantsOf('S'));
    }

    [TestMethod]
    public void A_capital_without_a_line_borrows_the_lowercase_one()
    {
        var table = new AccentTable(new Dictionary<char, string[]> { ['s'] = ["ß", "ş"], ['1'] = ["¹"] });

        CollectionAssert.AreEqual(new[] { "ẞ", "Ş" }, table.VariantsOf('S'));
    }

    [TestMethod]
    public void A_character_without_a_line_has_no_menu()
    {
        Assert.IsEmpty(new AccentTable().VariantsOf('b'));
        Assert.IsEmpty(new AccentTable().VariantsOf('B'));
    }

    [TestMethod]
    public void An_empty_table_leaves_the_usual_one_in_place()
    {
        var table = new AccentTable(new Dictionary<char, string[]>());

        CollectionAssert.AreEqual(AccentTable.Defaults['e'], table.VariantsOf('e'));
    }
}
