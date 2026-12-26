using Patterns.Core.Model;
using Patterns.Core.Services;

namespace Patterns.Core.LowerThirds;

/// <summary>
/// A line a device fires that names a person: a surface's pad, a button box, any row of a device's list. A person is the last
/// word of every line that names one, so the word can be read, and written, without touching the rest of the line. A line that
/// ends in * takes its last word from the device, and names nobody.
/// </summary>
/// <param name="Where">The device and what fires the line, as the operator finds it.</param>
/// <param name="Word">What names the person.</param>
/// <param name="Write">Puts another word in its place.</param>
public sealed record PersonLine(string Where, ShowActionKind Kind, string Word, Action<string> Write)
{
    public static IEnumerable<PersonLine> Of(IEnumerable<DeviceConfig> devices)
    {
        foreach (var (device, row) in devices.SelectMany(d => d.Triggers, (d, row) => (d, row)))
        {
            var command = row.Command.TrimEnd();
            if (command.Length == 0 || command.EndsWith('*')) continue;
            var said = ControlProtocol.Parse(command);
            if (!said.IsAction || ActionSpec.For(said.Action.Kind).Value != ValueKind.Person) continue;
            var word = said.Action.Value;
            if (word.Length == 0 || !command.EndsWith(word, StringComparison.Ordinal)) continue;
            yield return new PersonLine($"{device.Name} {row.Match}", said.Action.Kind, word, now => row.Command = command[..^word.Length] + now);
        }
    }
}
