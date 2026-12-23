using Patterns.Core.Services;

namespace Patterns.Core.LowerThirds;

/// <summary>
/// How the names stand, as the page that mends them says it: one light, its words, and the first findings a press
/// each. The same facts and the same standing as the Super Check's Names row, so the two never disagree; only a
/// level report without a finding is green.
/// </summary>
/// <param name="Words">What the band says; "" when there is nobody to say it of, and the band is not drawn.</param>
/// <param name="Lines">The findings with a line of their own, at most <see cref="LinesShown"/>.</param>
/// <param name="More">"and 3 more": the findings past those lines; "" with none.</param>
public sealed record NameBand(CheckLight Light, string Words, IReadOnlyList<NameFinding> Lines, string More)
{
    /// <summary>How many findings have a line of their own before the rest are counted.</summary>
    public const int LinesShown = 8;

    /// <summary>What leads a finding of a read the show has moved past since, whatever moved it: an edit, another design selected, a lower third that has left. Every reader that says one then says it with these words.</summary>
    public const string AtLastRead = "at the last read: ";

    /// <summary>
    /// The page is typed on while the names are read, so neither line the band has then is longer than the one it
    /// replaces by enough to wrap: a band that grew at each key would move the box under the typing hand.
    /// </summary>
    private const string BeingRead = "The names are being read";

    public static readonly NameBand None = new(CheckLight.Grey, "", Array.Empty<NameFinding>(), "");

    /// <summary>The light's shape beside its colour; "" with no words.</summary>
    public string Mark => Words.Length == 0 ? "" : LinkRecord.MarkOf(Light);

    /// <param name="people">Whether the library holds anybody: with nobody in it and nothing found before, an edit has no name to wait for.</param>
    public static NameBand Of(NameReport? report, NameStanding standing, bool people)
    {
        if (standing == NameStanding.Failed) return None with { Words = "The names could not be checked — whether each draws and fits is not known; the log says why, and an edit to a lower third tries again" };
        var found = report is { Findings.Count: > 0 };
        if (standing == NameStanding.Reading)
        {
            if (found) return Found(report!, AtLastRead + report!.Value);
            return people || report is { Checked: > 0 } ? None with { Words = BeingRead } : None;
        }
        if (report is null || (report.Checked == 0 && !found)) return None;
        if (!found) return None with { Light = CheckLight.Green, Words = report.Value + " on this machine" };
        return Found(report, report.InTrouble > 0 ? report.Value + " before doors" : report.Value);
    }

    private static NameBand Found(NameReport report, string words)
    {
        var rest = report.Findings.Count + report.More - LinesShown;
        return new NameBand(CheckLight.Amber, words, report.Findings.Take(LinesShown).ToList(), rest > 0 ? $"and {rest} more" : "");
    }

    /// <summary>The standing as the wire's one word: level, reading, failed; none while there is no report to stand by.</summary>
    public static string StandingWord(NameReport? report, NameStanding standing) => standing switch
    {
        NameStanding.Reading => "reading",
        NameStanding.Failed => "failed",
        _ => report is null ? "none" : "level",
    };
}
