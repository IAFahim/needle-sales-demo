namespace SalesLive.Tests;

static class Check
{
    public static int Passed, Failed;

    public static void That(string name, string got, string want)
    {
        if (got == want)
        {
            Passed++;
            Console.WriteLine("ok   " + name + " -> " + got);
        }
        else
        {
            Failed++;
            Console.Error.WriteLine("FAIL " + name + " -> " + got + " (expected " + want + ")");
        }
    }

    public static void True(string name, bool ok, string detail = "") => That(name, ok ? "true" : "false " + detail, "true");
}
