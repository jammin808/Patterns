namespace Patterns.App.Services;

/// <summary>THIRDPARTY-NOTICES.md as this build carries it: the parts and the fonts others made, and their licences in full.</summary>
public static class ThirdPartyNotices
{
    public static string Read()
    {
        using var stream = typeof(ThirdPartyNotices).Assembly.GetManifestResourceStream("THIRDPARTY-NOTICES.md")
            ?? throw new InvalidOperationException("This build carries no THIRDPARTY-NOTICES.md.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
