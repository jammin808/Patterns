namespace Patterns.Core.LowerThirds;

/// <summary>The words an element that names somebody shows: what the air draws and what the checks ask about, from one place.</summary>
public static class LowerThirdWords
{
    /// <summary>The name, the role or the company; an empty company is the brand kit's. "" for an element that shows none of the three.</summary>
    public static string Of(LowerThirdTextKind kind, string name, string role, string company, string brandCompany) => kind switch
    {
        LowerThirdTextKind.Name => name,
        LowerThirdTextKind.Role => role,
        LowerThirdTextKind.Company => company.Length > 0 ? company : brandCompany,
        _ => "",
    };
}
