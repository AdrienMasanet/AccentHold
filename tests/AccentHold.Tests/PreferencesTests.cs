using AccentHold.Accents;
using AccentHold.Configuration;
using AccentHold.Input;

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
        Assert.IsNull(written.Layout);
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
    [DataRow("azerty", "AZERTY")]
    [DataRow("QWERTZ", "QWERTZ")]
    [DataRow("auto", null)]
    [DataRow("dvorak", null)]
    public void The_layout_is_one_of_those_known_or_that_of_Windows(string written, string? expected) =>
        Assert.AreEqual(expected, Preferences.Parse($"[general]\nlayout = {written}\n").Layout?.Name);

    [TestMethod]
    public void A_file_from_an_older_version_follows_Windows() =>
        Assert.IsNull(Preferences.Parse("[general]\nhold_delay_ms = 180\nscale = 1.0\n").Layout);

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

    [TestMethod]
    public void Every_layout_can_be_named_in_the_file()
    {
        foreach (var layout in FixedLayout.All)
            Assert.AreSame(layout, Preferences.Parse($"[general]\nlayout = {layout.Name.ToLowerInvariant()}\n").Layout);
    }
}
