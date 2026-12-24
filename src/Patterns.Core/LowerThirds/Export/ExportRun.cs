namespace Patterns.Core.LowerThirds.Export;

/// <summary>Where a set's files go while it is made. One writer, one file after the other.</summary>
public interface IExportFiles
{
    /// <summary>One whole file under its path inside the set, with '/'.</summary>
    void Write(string path, ReadOnlySpan<byte> bytes);
}

/// <summary>How far an export is: the pictures written and the bytes they took, out of so many pictures.</summary>
public readonly record struct ExportProgress(long Done, long Files, long Bytes);

/// <summary>A title that could not be drawn whole. A picture with a piece missing is no picture: nothing of the set is kept.</summary>
public sealed class ExportDrawException : Exception
{
    public ExportDrawException()
    {
    }

    public ExportDrawException(string message) : base(message)
    {
    }

    public ExportDrawException(string message, Exception inner) : base(message, inner)
    {
    }
}
