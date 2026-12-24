using SkiaSharp;

namespace Patterns.Rendering.Media;

/// <summary>
/// The pictures of a drawing that stands apart from the running show. A sink that holds one
/// (<see cref="SinkState.Offline"/>) draws from its design and the instant alone: no sting's surge, no
/// quality ladder, no live input, no picture from the cache the air decodes into, and every moving part
/// at the exact instant whatever was drawn before it.
/// </summary>
public interface IOfflinePictures
{
    /// <summary>
    /// The picture for a path exactly as the design or the brand kit holds it, or null when there is none.
    /// The path is never looked for anywhere else: whoever made the drawing settled what it means.
    /// </summary>
    SKImage? PictureOf(string path);
}
