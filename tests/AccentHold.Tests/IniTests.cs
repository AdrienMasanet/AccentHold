using AccentHold.Configuration;

namespace AccentHold.Tests;

[TestClass]
internal sealed class IniTests
{
    [TestMethod]
    public void Reads_keys_by_section_and_skips_comments()
    {
        var ini = Ini.Parse("; note\n[general]\ndelay = 200\n# note\n[other]\ndelay = 300\n");

        Assert.AreEqual(200, ini.GetInt("general", "delay", 0));
        Assert.AreEqual(300, ini.GetInt("OTHER", "delay", 0));
    }

    [TestMethod]
    public void A_setting_may_carry_a_comment_on_its_line()
    {
        var ini = Ini.Parse("[general]\nscale = 1.5 ; larger\n");

        Assert.AreEqual(1.5, ini.GetDouble("general", "scale", 1));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("[general]\nscale =\n")]
    [DataRow("[general]\nscale = 1,5\n")]
    [DataRow("[general]\nscale = large\n")]
    public void An_unreadable_value_falls_back(string text) =>
        Assert.AreEqual(1.0, Ini.Parse(text).GetDouble("general", "scale", 1.0));

    [TestMethod]
    public void The_equals_sign_can_be_a_key()
    {
        var line = Ini.Parse("[accents]\n= = ≠ ≈\n").Section("accents").Single();

        Assert.AreEqual("=", line.Key);
        Assert.AreEqual("≠ ≈", line.Value);
    }

    [TestMethod]
    public void Setting_a_value_leaves_everything_else_alone()
    {
        const string text = "; mine\r\n[general]\r\nlayout = auto\r\nscale = 1.0\r\n\r\n[accents]\r\ne = é\r\n";

        Assert.AreEqual(text.Replace("auto", "azerty"), Ini.Set(text, "general", "layout", "azerty"));
    }

    [TestMethod]
    public void A_missing_key_joins_its_section()
    {
        const string text = "[general]\r\nscale = 1.0\r\n; end\r\n\r\n[accents]\r\ne = é\r\n";

        Assert.AreEqual("[general]\r\nscale = 1.0\r\nlayout = azerty\r\n; end\r\n\r\n[accents]\r\ne = é\r\n",
            Ini.Set(text, "general", "layout", "azerty"));
    }

    [TestMethod]
    public void A_missing_section_is_added()
    {
        var ini = Ini.Parse(Ini.Set("[accents]\ne = é\n", "general", "layout", "azerty"));

        Assert.AreEqual("azerty", ini.Get("general", "layout"));
        Assert.AreEqual("é", ini.Get("accents", "e"));
    }
}
