using System.Text;

namespace Patterns.LowerThirds;

/// <summary>
/// The tool's standard output: words, one line at a time, UTF-8, from any thread. The last line starts OK or ERR. What the
/// drawing warns of goes to standard error, where the log writes when no folder is given to it.
/// </summary>
internal sealed class ToolOut : IDisposable
{
    private readonly object _gate = new();
    private readonly StreamWriter _writer;

    public ToolOut(Stream stdout)
    {
        _writer = new StreamWriter(stdout, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
    }

    /// <summary>One line; a person's name with a line break in it does not start another.</summary>
    public void Line(string words)
    {
        lock (_gate)
        {
            try
            {
                _writer.WriteLine(words.ReplaceLineEndings(" "));
            }
            catch (IOException)
            {
                // the reader has gone (its end of the pipe closed): the export goes on and its exit code tells how it ended
            }
        }
    }

    public void Dispose()
    {
        lock (_gate) _writer.Dispose();
    }
}
