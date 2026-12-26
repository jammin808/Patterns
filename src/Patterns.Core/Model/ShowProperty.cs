using System.Reflection;
using System.Text.Json.Serialization;

namespace Patterns.Core.Model;

/// <summary>
/// What a property of the show is to whoever copies, saves or publishes it: the one place that reads
/// <see cref="JsonIgnoreAttribute"/>.
/// </summary>
public static class ShowProperty
{
    /// <summary>
    /// The property is never written into a show: a tally, a status line, a number worked out from others. One that is left
    /// out only while it holds nothing (<see cref="JsonIgnoreCondition.WhenWritingNull"/>,
    /// <see cref="JsonIgnoreCondition.WhenWritingDefault"/>) is part of the show like any other, and a write that empties it
    /// is an edit: it is published, saved and mirrored.
    /// </summary>
    public static bool IsRuntimeOnly(PropertyInfo property)
        => property.GetCustomAttribute<JsonIgnoreAttribute>() is { Condition: JsonIgnoreCondition.Always or JsonIgnoreCondition.WhenWriting };
}
