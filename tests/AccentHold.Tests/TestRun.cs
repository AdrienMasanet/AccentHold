// The tests are about internals, and as such internal themselves.
[assembly: DiscoverInternals]

namespace AccentHold.Tests;

[TestClass]
internal static class TestRun
{
    // Errors provoked on purpose stay out of the log of the installed application.
    [AssemblyInitialize]
    public static void Start(TestContext context) => ErrorLog.Path = Path.Combine(context.TestRunDirectory!, "error.log");
}
