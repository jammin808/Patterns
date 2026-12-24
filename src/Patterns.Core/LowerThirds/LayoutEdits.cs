namespace Patterns.Core.LowerThirds;

/// <summary>
/// The desk's edits of a design's layouts, by the word a menu's entry and the page's buttons carry: "lt.layout.add:tall".
/// None has a line on the wire: where a box sits is judged by eye, at the desk.
/// </summary>
public static class LayoutEdits
{
    public const string Add = "add";
    public const string Copy = "copy";
    public const string Remove = "remove";

    private const string Prefix = "lt.layout.";

    public static bool Is(string edit) => edit.StartsWith(Prefix, StringComparison.Ordinal);

    /// <summary>The word of an edit of one shape's layout.</summary>
    public static string Of(string verb, LowerThirdShape shape) => $"{Prefix}{verb}:{LowerThirdShapes.Word(shape)}";

    /// <summary>What a word asks and of which shape; ("", Wide) for one that is none of these, or that names no shape a layout can have.</summary>
    public static (string Verb, LowerThirdShape Shape) Parse(string edit)
    {
        foreach (var shape in LowerThirdShapes.Extra)
        {
            foreach (var verb in new[] { Add, Copy, Remove })
            {
                if (edit == Of(verb, shape)) return (verb, shape);
            }
        }
        return ("", LowerThirdShape.Wide);
    }
}
