using AccentHold.Accents;
using AccentHold.Configuration;

namespace AccentHold.Tests;

[TestClass]
internal sealed class PreferencesTests
{
    [TestMethod]
    public void The_default_file_says_what_the_defaults_are()
    {
        var written = Preferences.Parse(Preferences.DefaultText());
        var builtIn = new Preferences();

        Assert.AreEqual(builtIn.HoldDelayMs, written.HoldDelayMs);
        Assert.AreEqual(builtIn.Scale, written.Scale);
        foreach (var (key, variants) in AccentTable.Defaults) CollectionAssert.AreEqual(variants, written.Accents.VariantsOf(key), $"for {key}");
    }

    [TestMethod]
    public void Values_out_of_range_are_brought_back()
    {
        var preferences = Preferences.Parse("[general]\nhold_delay_ms = 5\nscale = 9\n");

        Assert.AreEqual(50, preferences.HoldDelayMs);
        Assert.AreEqual(2.5, preferences.Scale);
    }

    [TestMethod]
    public void Accents_can_be_replaced()
    {
        var accents = Preferences.Parse("[accents]\ne = é  è,ê\nn =\n").Accents;

        CollectionAssert.AreEqual(new[] { "é", "è", "ê" }, accents.VariantsOf('e'));
        CollectionAssert.AreEqual(new[] { "É", "È", "Ê" }, accents.VariantsOf('E'));
        Assert.IsEmpty(accents.VariantsOf('n'));
        Assert.IsEmpty(accents.VariantsOf('a'));
    }

    [TestMethod]
    public void A_file_without_accents_keeps_the_built_in_ones() =>
        Assert.IsNotEmpty(Preferences.Parse("[general]\nscale = 1\n").Accents.VariantsOf('e'));
}
