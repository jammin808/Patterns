using Patterns.Core.LowerThirds;
using Patterns.Core.Media;
using Patterns.Rendering.LowerThirds;
using Patterns.Rendering.Media;
using Patterns.Core.Services;

namespace Patterns.Rendering;

/// <summary>
/// The render module announcing itself to the core: what the core asks of a drawing side and
/// cannot do alone — the bytes the picture cache, the frame pools and the retiring frames hold
/// (the media memory view and the pressure ladder read them), the picture codec the
/// assistant's attachments use and the probe that says whether a name draws and fits. A composition
/// root that draws calls this once; a role that never draws leaves the hooks empty and the core's
/// answers are honest for it (nothing held, no pictures read, no name asked about).
/// </summary>
public static class RenderingModule
{
    private static int _registered;

    /// <summary>Whether a drawing side registered in this process.</summary>
    public static bool Registered => Volatile.Read(ref _registered) != 0;

    /// <summary>The fonts being asked for behind the start: null until a drawing side registers, and true once every one of them answered.</summary>
    public static Task<bool>? FontsWarmed { get; private set; }

    public static void Register()
    {
        if (Interlocked.Exchange(ref _registered, 1) != 0) return;
        MediaMemory.Source = static () => new MediaMemory.MediaBytes(
            ImageCache.Bytes, RetiredFrames.BytesOf(RetiredFrames.Kind.Picture),
            FramePools.Bytes, FramePools.RetiringBytes, RetiredFrames.BytesOf(RetiredFrames.Kind.Frame));
        Pictures.Shrinker = PictureShrinker.Shrink;
        TextProbe.Ask = TextFitProbe.Ask;
        FontsWarmed = Task.Run(WarmTheFonts);
    }

    /// <summary>
    /// The first line in each script waits for its fonts, the shaper and the machine's answers, which is a frame lost on the air:
    /// they are asked for here, behind the start. Nothing waits for this, and a line that comes before it is done is laid out all the same.
    /// </summary>
    private static bool WarmTheFonts()
    {
        try
        {
            FontBook.Shared.Warm();
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn("The fonts could not all be asked for at the start; a line asks for its own when it is drawn.", ex);
            return false;
        }
    }
}
