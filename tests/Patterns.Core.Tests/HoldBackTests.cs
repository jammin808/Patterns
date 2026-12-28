using System.Text;
using Patterns.Core.LowerThirds;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Patterns.Tests;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>
/// Who is held back from the contact sheet of a delivery package. The mark is there so that nobody reads a winner off a sheet that is
/// shown around: whatever reads it falls to the side where it stays, and says where it could not.
/// </summary>
public class HoldBackTests
{
    private readonly ShowState _show = SettingsStore.Fresh();

    private IList<LowerThirdEntry> People => _show.LowerThirds.Entries;

    private IEnumerable<string> Held => People.Where(e => e.HoldBack).Select(e => e.Name);

    private LowerThirdDesigner.PeopleImport Import(string csv, bool append = false)
    {
        using var dir = TempRun.Folder("patterns-hold-back-");
        var path = Path.Combine(dir.Path, "people.csv");
        File.WriteAllText(path, csv, Encoding.UTF8);
        return new LowerThirdDesigner(_show.LowerThirds).ImportPeople(path, append, _show.Stacks, _show.Interactive.Devices);
    }

    [Theory]
    [InlineData(true, "yes", "YES", "y", "Y", "true", "TRUE", "1", "x", "X", " yes ")]
    [InlineData(false, "", " ", "no", "No", "n", "false", "FALSE", "0")]
    public void EveryWordForYesAndForNo(bool held, params string[] words)
    {
        foreach (var header in new[] { "Hold back", "HOLD BACK", "Held back", "Holdback", "Hold-back", "Hold back?", "Hold back (yes/no)", "Hold_back", "Hold  back", "HoldBack:", "Hold back from the contact sheet" })
        {
            var read = LowerThirdLibrary.Import(CsvTable.Parse($"Name,{header}\n" + string.Concat(words.Select((w, i) => $"Person {i},{w}\n"))));
            Assert.Equal("", read.Refusal);
            Assert.True(read.HasHolds);
            Assert.Equal(words.Select(_ => held), read.Entries.Select(e => e.HoldBack));
        }
    }

    /// <summary>A word nobody understood would show who wins: the sheet is refused, with the row, and nothing at all has changed.</summary>
    [Theory]
    [InlineData("maybe")]
    [InlineData("ja")]
    [InlineData("2")]
    [InlineData("winner")]
    [InlineData("yes?")]
    [InlineData("-")]
    [InlineData("\u2713")]
    public void AWordThatIsNeitherRefusesTheSheet(string word)
    {
        Import("Id,Name,Role,Hold back\n1,Jane Doe,Chair,yes\n2,Sam Patel,Guest,\n");
        var cue = new RunCueConfig { Number = "1", Name = "On" };
        cue.Actions.Add(new CueActionConfig { Kind = ShowActionKind.LowerThirdShow, Value = "Sam Patel" });
        CueStacks.Caller(_show).Cues.Add(cue);
        var before = JsonUtil.Serialize(_show);
        foreach (var append in new[] { false, true })
        {
            // the row without a name counts too: whose word it is nobody can say
            foreach (var row in new[] { $"3,Alex Kim,Host,{word}", $"3,,Host,{word}" })
            {
                var import = Import($"Id,Name,Role,Hold back\n1,Jane Doe,Chair,yes\n{row}\n", append);
                Assert.False(import.Ok);
                Assert.Equal($"Could not read people.csv: Row 3 has '{word}' under 'Hold back', which is neither yes (yes, y, true, 1, x) nor no (no, n, false, 0, or nothing). Nothing was read: mend it, or take the column out.", import.Words);
                Assert.Equal(before, JsonUtil.Serialize(_show));
            }
        }
    }

    /// <summary>A column that looks like the one and is not called so is never passed over in silence: whoever wrote it believes a winner is held back.</summary>
    [Theory]
    [InlineData("Hold")]
    [InlineData("Held")]
    [InlineData("HOLD?")]
    [InlineData("On hold")]
    [InlineData("On-hold")]
    [InlineData("Hold back from sheet")]
    [InlineData("HoldbackFromSheet")]
    [InlineData("Held for later")]
    [InlineData("Contact sheet: hold back")]
    [InlineData("Winner (hold back)")]
    [InlineData("Winner - hold back")]
    [InlineData("To hold back")]
    [InlineData("Is held back")]
    [InlineData("Must be held back")]
    [InlineData("Please hold back")]
    [InlineData("Not on the contact sheet")]
    [InlineData("Contact Sheet Ref")]
    [InlineData("NotOnContactSheet")]
    [InlineData("Keep_held_back")]
    [InlineData("Withhold")]
    [InlineData("Withheld?")]
    [InlineData("Embargo")]
    public void AColumnThatMayBeItRefusesTheSheetByItsName(string header)
    {
        Import("Id,Name,Role,Hold back\n1,Jane Doe,Chair,yes\n");
        var before = JsonUtil.Serialize(_show);
        foreach (var append in new[] { false, true })
        {
            foreach (var headers in new[] { $"Id,Name,Role,{header}", $"Id,Name,{header},Hold back" })
            {
                var import = Import($"{headers}\n1,Jane Doe,yes,yes\n", append);
                Assert.Equal((false, $"Could not read people.csv: The column '{header}' may say who is held back, and that one is called 'Hold back'. Nothing was read: call it that, with yes or no in it, or take it out."), (import.Ok, import.Words));
                Assert.Equal(before, JsonUtil.Serialize(_show));
            }
        }
        Assert.Equal("Could not read people.csv: Two columns say who is held back, 'Hold back' and 'Held back'. Nothing was read: take one of them out.", Import("Name,Hold back,Held back\nJane Doe,,yes\n").Words);
        // a word that only begins so is another
        Assert.True(Import("Name,Holding company,Holder\nJane Doe,Acme,x\n").Ok);
    }

    /// <summary>
    /// "Hold" is a word of a running order too: such a column says nobody is held back where it has nothing in it, or only times. Ones and noughts say yes and no, and so
    /// does a word. A name that says it outright is refused with nothing under it too: whoever wrote it is about to use it.
    /// </summary>
    [Theory]
    [InlineData("Hold time", true, "")]
    [InlineData("Hold (s)", true, "8", "12.5", "1")]
    [InlineData("Held at", true, "19:00", "", "7:30 pm")]
    [InlineData("Hold", true, "8 s", "10 sec", "1.5 min.")]
    [InlineData("Hold", true, "8 Sek.", "1m30s", "1 h 5 min", "9.25925925925926E-005", "9.2592592592592588E-5")]
    [InlineData("Handheld backup", true, "yes")]
    [InlineData("Handheld backup mic", true, "2")]
    [InlineData("Hand held backup", true, "x")]
    [InlineData("HandheldBackup", true, "yes")]
    [InlineData("Withholding tax", true, "20")]
    [InlineData("Hold music", true, "")]
    [InlineData("Hold", false, "1", "0")]
    [InlineData("Hold", false, "1.0", "0")]
    [InlineData("Hold", false, "12 May")]
    [InlineData("holdBackMic", false, "")]
    [InlineData("Hold", false, "8", "x")]
    [InlineData("Hold", false, "winner")]
    [InlineData("Hold music", false, "yes")]
    [InlineData("Held at", false, "-")]
    [InlineData("Embargo", false, "")]
    [InlineData("Winner (hold back)", false, "")]
    public void AColumnOfTimesHoldsNobodyBack(string header, bool read, params string[] cells)
    {
        Import("Name,Hold back\nPerson 0,yes\n");
        var import = Import($"Name,{header}\n" + string.Concat(cells.Select((c, i) => $"Person {i},{c}\n")));
        Assert.True(read == import.Ok, import.Words);
        Assert.Equal(["Person 0"], Held);
        if (read) Assert.EndsWith($" — Column not read: '{header}'.", import.Words, StringComparison.Ordinal);
        else Assert.Contains($"The column '{header}' may say who is held back", import.Words, StringComparison.Ordinal);
    }

    /// <summary>Whoever wrote a column believes it is read: one that is not is said by its name, behind what is said of the rows.</summary>
    [Fact]
    public void AColumnThatIsNotReadIsSaid()
    {
        var read = LowerThirdLibrary.Import(CsvTable.Parse("Name,ROLE,Secret,Id,,Prize,Hold back?\n,Host,yes,1,,2,\nJane Doe,Chair,,2,x,,yes\n"));
        Assert.Equal(["Row 2: no name — skipped.", "Columns not read: 'Secret', 'Prize'."], read.Notes);
        Assert.Empty(LowerThirdLibrary.Import(CsvTable.Parse(LowerThirdLibrary.Template())).Notes);

        // a second column for one thing is not read either, whatever its name; a name in two columns is, and so is the whole one beside it
        static IEnumerable<string> Notes(string csv) => LowerThirdLibrary.Import(CsvTable.Parse(csv)).Notes;
        Assert.Equal(["Columns not read: 'Title', 'Speaker', 'Comments'."], Notes("Title,Name,Speaker,Role,Notes,Comments\nChair,Jane Doe,Sam,Host,a,b\n"));
        Assert.Equal(["Column not read: 'Role'."], Notes("Name,Role,Role\nJane Doe,Host,Chair\n"));
        Assert.Empty(Notes("Name,First name,Last name\nJane Doe,,\n,Sam,Patel\n"));
    }

    /// <summary>The desk's words have room for one note of the rows; the column that is not read is said beside it, for a row without a name is in every running order.</summary>
    [Fact]
    public void TheDeskSaysAColumnThatIsNotReadWhateverIsSaidOfTheRows()
    {
        var words = Import("Time,Item,Speaker,Role,Secret\n19:00,Film,,,\n19:10,Award,Jane Doe,Best Actor,yes\n19:20,Film,,,\n").Words;
        Assert.EndsWith(" — Columns not read: 'Time', 'Item', 'Secret'. — Row 2: no name — skipped.", words, StringComparison.Ordinal);
        Assert.EndsWith(" — Row 2: no name — skipped.", Import("Name,Role\n,Host\nJane Doe,Chair\n").Words, StringComparison.Ordinal);
    }

    [Fact]
    public void ASheetWithoutTheColumnLeavesTheMarksAndSaysSo()
    {
        Import("Id,Name,Role\n1,Jane Doe,Chair\n2,Sam Patel,Guest\n");
        People[1].HoldBack = true;
        var id = People[1].Id;

        // in place, in another order, and added to the list
        Assert.Contains(" — no 'Hold back' column: 1 person stays held back", Import("Id,Name,Role\n2,Sam Patel,Host\n1,Jane Doe,Chair\n").Words, StringComparison.Ordinal);
        Assert.Equal(["Sam Patel"], Held);
        Assert.Equal(id, People[0].Id);
        Assert.Contains(" — no 'Hold back' column: 1 person stays held back", Import("Name\nSam Patel\nAlex Kim\n", append: true).Words, StringComparison.Ordinal);
        Assert.Equal(["Sam Patel"], Held);

        // nobody held back, nothing to say
        People[0].HoldBack = false;
        Assert.DoesNotContain("old back", Import("Id,Name,Role\n2,Sam Patel,Host\n1,Jane Doe,Chair\n").Words, StringComparison.Ordinal);
    }

    /// <summary>In place, the sheet says it of everybody; added to the list, an empty cell says nothing of whoever is there, as for every other field.</summary>
    [Fact]
    public void ASheetWithTheColumnSaysWhoIs()
    {
        Import("Name,Hold back\nJane Doe,yes\nSam Patel,\nAlex Kim,x\n");
        Assert.Equal(["Jane Doe", "Alex Kim"], Held);
        Assert.Contains(" — held back no more: 'Jane Doe'", Import("Name,Hold back\nJane Doe,\nSam Patel,y\nAlex Kim,1\n").Words, StringComparison.Ordinal);
        Assert.Equal(["Sam Patel", "Alex Kim"], Held);

        var words = Import("Name,Hold back\nSam Patel,\nAlex Kim,no\nLena Fox,yes\n", append: true).Words;
        Assert.Contains(" — held back no more: 'Alex Kim'", words, StringComparison.Ordinal);
        Assert.Equal(["Sam Patel", "Lena Fox"], Held);

        // two rows of one person: the one that holds them back counts, whichever comes first
        foreach (var append in new[] { false, true })
        {
            foreach (var rows in new[] { "Jane Doe,no\nJane Doe,yes\n", "Jane Doe,yes\nJane Doe,no\n" })
            {
                People.Clear();
                Import("Name\nJane Doe\n");
                Import("Name,Hold back\n" + rows, append);
                Assert.Equal(["Jane Doe"], Held);
            }
        }
    }

    /// <summary>A sheet whose numbers are other people's now gives the desk's own id, and the mark, to somebody else: whoever is of the marked name has it too.</summary>
    [Fact]
    public void AMarkIsNotLostToAnotherPerson()
    {
        Import("Id,Name,Role,Hold back\n1,Zoe Hart,,yes\n2,Ana Cole,,\n");
        var words = Import("Id,Name,Role\n1,Tom Baker,\n2,Ana Cole,\n7,Lena Fox,\n").Words;
        Assert.Contains(" — no 'Hold back' column: 1 person stays held back, and 'Zoe Hart' is now 'Tom Baker'", words, StringComparison.Ordinal);
        Assert.Equal(["Tom Baker"], Held);

        // whoever left is said, for nobody holds their mark; and whoever comes in under their name has it
        Import("Id,Name,Hold back\n1,Zoe Hart,yes\n2,Ana Cole,\n");
        words = Import("Id,Name\n2,Ana Cole\n").Words;
        Assert.Contains(" — held back, and in the list no more: 'Zoe Hart'", words, StringComparison.Ordinal);
        Assert.Empty(Held);

        Import("Id,Name,Role,Hold back\n1,Kim Lee,CEO,yes\n2,Kim Lee,Chair,\n");
        Import("Id,Name,Role\n8,Kim Lee,Host\n9,Kim Lee,Guest\n");
        Assert.Equal(2, Held.Count());
    }

    /// <summary>
    /// Of two of one name the number does not say who is who once their rows change places: the mark goes to both, and it is said. The same people in
    /// another order, or one of them with a new role whose name nobody shares, are sure.
    /// </summary>
    [Fact]
    public void AMarkIsNotPassedBetweenNamesakes()
    {
        const string two = "Id,Name,Role,Hold back\n1,Ann Lee,CEO,yes\n2,Ann Lee,CFO,\n";
        foreach (var append in new[] { false, true })
        {
            People.Clear();
            Import(two);
            var words = Import("Id,Name,Role\n1,Ann Lee,CFO\n2,Ann Lee,CEO\n", append).Words;
            Assert.Contains(" — no 'Hold back' column: 2 people stay held back, everybody called 'Ann Lee' among them", words, StringComparison.Ordinal);
            Assert.Equal(2, Held.Count());

            People.Clear();
            Import(two);
            words = Import("Id,Name,Role\n2,Ann Lee,CFO\n1,Ann Lee,CEO\n", append).Words;
            Assert.Contains(" — no 'Hold back' column: 1 person stays held back — ", words, StringComparison.Ordinal);
            Assert.Equal("CEO", Assert.Single(People, e => e.HoldBack).Role);

            // whoever was the only one of the name is in doubt once there are two and neither is as they were
            People.Clear();
            Import("Id,Name,Role,Hold back\n1,Ann Lee,CEO,yes\n");
            Import("Id,Name,Role\n1,Ann Lee,Chair\n", append);
            Assert.Equal("Chair", Assert.Single(People, e => e.HoldBack).Role);
            Import("Id,Name,Role\n1,Ann Lee,Host\n2,Ann Lee,Guest\n", append);
            Assert.Equal(2, Held.Count());
        }
    }

    /// <summary>With the column a mark that is given to nobody any more is said, whoever has the name now.</summary>
    [Fact]
    public void AMarkThatIsGoneWithItsPersonIsSaid()
    {
        Import("Id,Name,Role,Hold back\n1,Ann Lee,CEO,yes\n2,Ann Lee,CFO,\n3,Zoe Hart,,yes\n");
        var words = Import("Id,Name,Role,Hold back\n8,Ann Lee,Host,\n9,Ann Lee,Guest,\n").Words;
        Assert.Contains(" — held back, and in the list no more: 'Ann Lee, CEO', 'Zoe Hart'", words, StringComparison.Ordinal);
        Assert.Empty(Held);

        // whoever is held back under the name has the mark
        Import("Id,Name,Role,Hold back\n1,Ann Lee,CEO,yes\n2,Ann Lee,CFO,\n");
        Assert.DoesNotContain("in the list no more", Import("Id,Name,Role,Hold back\n8,Ann Lee,Host,yes\n9,Ann Lee,Guest,\n").Words, StringComparison.Ordinal);
    }

    /// <summary>A sheet that is read beside a show, and taken into none, has the marks the import of it would leave, row for row.</summary>
    [Theory]
    [InlineData("1,Ann Winner,Best Actor\n2,Bob Guest,Guest\n3,Kim Lee,CEO\n4,Kim Lee,CFO")]
    [InlineData("2,Bob Guest,Guest\n1,Ann Winner,Best Actor")]
    [InlineData(",Bob Guest,Guest\n,Ann Winner,")]
    [InlineData("1,Anne Winner,Best Actor\n2,Bob Guest,Guest")]
    [InlineData("1,Bob Guest,Guest\n2,Ann Winner,Best Actor")]
    [InlineData("3,Kim Lee,CFO\n4,Kim Lee,CEO\n5,Ann Winner,Host\n6,Ann Winner,Guest")]
    [InlineData("8,Kim Lee,Host\n9,Tom Baker,")]
    [InlineData("4,Kim Lee,CFO\n7,Lena Fox,")]
    [InlineData("1,Zoe New,Host\n2,Bob Guest,Guest\n3,Kim Lee,CEO\n4,Kim Lee,CFO\n5,Anne Winner,Best Actor")]
    public void ASheetReadBesideAShowHoldsWhomItsImportWould(string rows)
    {
        Import("Id,Name,Role,Hold back\n1,Ann Winner,Best Actor,yes\n2,Bob Guest,Guest,\n3,Kim Lee,CEO,yes\n4,Kim Lee,CFO,\n");
        var library = People.Select(e => e.Clone()).ToList();
        var sheet = "Id,Name,Role\n" + rows + "\n";
        var read = LowerThirdLibrary.Import(CsvTable.Parse(sheet)).Entries;
        var (notes, refusal) = LowerThirdLibrary.HoldAsIn(library, read);
        var words = Import(sheet).Words;
        // whoever has the number of somebody the sheet does not name may be anybody
        var gone = words.Contains(" — held back, and in the list no more: ", StringComparison.Ordinal) || (words.Contains("'Ann Winner, Best Actor' is now '", StringComparison.Ordinal) && !read.Exists(e => e.Name == "Ann Winner"));
        Assert.Equal(gone, refusal.Length > 0);
        if (gone)
        {
            var missing = new[] { "Ann Winner", "Kim Lee" }.Count(name => !read.Exists(e => e.Name == name));
            Assert.StartsWith($"{(missing == 1 ? "1 person the show holds back is" : $"{missing} people the show holds back are")} not in it under the name the show has, ", refusal, StringComparison.Ordinal);
        }
        else
        {
            Assert.Equal(People.Select(e => (e.Name, e.Role, e.HoldBack)), read.Select(e => (e.Name, e.Role, e.HoldBack)));
            Assert.StartsWith($"no 'Hold back' column: {Held.Count()} ", Assert.Single(notes), StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// A winner's mark is on whoever they may be in the next sheet, on the desk and beside it: where the name had lost letters and is whole now, where the number is
    /// somebody else's, where they have a second row, and where it is added to the list. Each row says who has it, "" for nobody.
    /// </summary>
    [Theory]
    // the letters are back, with no ids and with ids numbered anew
    [InlineData(",J?rgen Winner,Best Actor*\n,Sam Patel,Guest", ",Sam Patel,Guest\n,Jörgen Winner,Best Actor", "Jörgen Winner")]
    [InlineData("1,J?rgen Winner,Best Actor*\n2,Sam Patel,Guest", "1,Sam Patel,Guest\n2,Jörgen Winner,Best Actor", "Jörgen Winner")]
    [InlineData("1,J?rgen Winner,Best Actor*\n2,Sam Patel,Guest", "1,Jörgen Winner,Best Actor\n2,Sam Patel,Guest", "Jörgen Winner")]
    // the number is somebody new's, and theirs is new
    [InlineData("1,J?rgen Winner,Best Actor*\n2,Sam Patel,Guest", "1,Bea New,Host\n2,Sam Patel,Guest\n3,Jörgen Winner,Best Actor", "Bea New, Jörgen Winner")]
    // it may be either of them, or them in another part
    [InlineData(",J?rgen Winner,*\n,Sam Patel,Guest", ",Jörgen Winner,Host\n,Jürgen Winner,Guest\n,Sam Patel,Guest", "Jörgen Winner, Jürgen Winner")]
    [InlineData("1,J?rgen Winner,Best Actor*\n2,Sam Patel,Guest", "5,Jörgen Winner,Host\n2,Sam Patel,Guest", "Jörgen Winner")]
    // a second row, of the same words or of others
    [InlineData("1,Ann Winner,Best Actor*\n2,Bob Guest,Guest", "1,Ann Winner,Best Actor\n2,Bob Guest,Guest\n9,Ann Winner,Best Actor", "Ann Winner, Ann Winner")]
    [InlineData("1,Ann Winner,Best Actor*\n2,Bob Guest,Guest", "1,Ann Winner,Best Actor\n2,Bob Guest,Guest\n9,Ann Winner,Best Song", "Ann Winner, Ann Winner")]
    [InlineData("1,J?rgen Winner,Best Actor*", "1,Jörgen Winner,Best Actor\n9,Jörgen Winner,Best Song", "Jörgen Winner, Jörgen Winner")]
    // a namesake who was known and not held back stays so, and one who is new does not
    [InlineData("1,Kim Lee,CEO*\n2,Kim Lee,CFO", "1,Kim Lee,CEO\n2,Kim Lee,CFO\n3,Kim Lee,Host", "Kim Lee, Kim Lee")]
    public void AWinnerStaysHeldBackWhateverTheNextSheetMakesOfThem(string show, string sheet, string held)
    {
        static LowerThirdEntry[] Rows(string csv) => LowerThirdLibrary.Import(CsvTable.Parse("Id,Name,Role\n" + csv + "\n")).Entries.ToArray();
        void Shown()
        {
            People.Clear();
            foreach (var e in Rows(show))
            {
                e.HoldBack = e.Role.EndsWith('*');
                e.Role = e.Role.TrimEnd('*');
                People.Add(e);
            }
        }
        Shown();
        var read = Rows(sheet);
        Assert.Equal("", LowerThirdLibrary.HoldAsIn(People.ToList(), read).Refusal);
        Assert.Equal(held, string.Join(", ", read.Where(e => e.HoldBack).Select(e => e.Name).Order(StringComparer.Ordinal)));
        Assert.Equal(Rows(sheet).Select(e => (e.SheetId, e.Name, e.Role)), read.Select(e => (e.SheetId, e.Name, e.Role)));
        Assert.Single(People, e => e.HoldBack);
        var words = Import("Id,Name,Role\n" + sheet + "\n").Words;
        Assert.Equal(held, string.Join(", ", Held.Order(StringComparer.Ordinal)));
        Assert.Contains($" — no 'Hold back' column: {Held.Count()} ", words, StringComparison.Ordinal);

        // added to the list rather than put in its place: whoever has the name is held back there too
        Shown();
        Import("Id,Name,Role\n" + sheet + "\n", append: true);
        foreach (var name in held.Split(", ").Where(n => n.EndsWith(" Winner", StringComparison.Ordinal))) Assert.All(People.Where(e => e.Name == name), e => Assert.True(e.HoldBack));
    }

    /// <summary>What is said of a second row, and of a sheet that lacks somebody: the desk says it, and beside a show nothing is made of it.</summary>
    [Fact]
    public void WhoCameUnderTheNameAndWhoIsMissingIsSaid()
    {
        Import("Id,Name,Role,Hold back\n1,Ann Winner,Best Actor,yes\n2,Bob Guest,Guest,\n");
        var words = Import("Id,Name,Role\n9,Ann Winner,Best Song\n", append: true).Words;
        Assert.True(words.Contains(" — no 'Hold back' column: 2 people stay held back, and now 'Ann Winner, Best Song', who came under the name", StringComparison.Ordinal), words);

        var path = Path.Combine(TempRun.Folder("patterns-hold-back-").Path, "people.csv");
        File.WriteAllText(path, "Id,Name,Role\n2,Bob Guest,Guest\n3,Annabel Winner,Best Actor\n", Encoding.UTF8);
        Assert.Null(LowerThirds.Export.ShowReader.People(path, out var notes, out var problem, People.ToList()));
        Assert.Empty(notes);
        Assert.Equal("'people.csv' is not read: 2 people the show holds back are not in it under the name the show has, and the contact sheet might show them under another. Give it a 'Hold back' column that says who is held back", problem);
        File.WriteAllText(path, "Id,Name,Role,Hold back\n2,Bob Guest,Guest,\n3,Annabel Winner,Best Actor,yes\n", Encoding.UTF8);
        Assert.Equal([false, true], LowerThirds.Export.ShowReader.People(path, out _, out _, People.ToList())!.Select(e => e.HoldBack));
        TempRun.Remove(Path.GetDirectoryName(path)!);
    }

    /// <summary>
    /// A row put in above a winner whose name was corrected gives their number to somebody else: whoever has it is not surely them, and nobody in the sheet has their name. A
    /// contact sheet made then would show who wins.
    /// </summary>
    [Theory]
    [InlineData("3,Zoe New,Host\n4,Anne Winner,Best Actor")]
    [InlineData("3,Zoe New,Best Actor\n4,Anne Winner,Best Actor")]
    [InlineData("3,Anne Winner,Best Actor")]
    public void ANumberThatIsSomebodyElsesNowIsNoSignOfWhoIsHeldBack(string rows)
    {
        Import("Id,Name,Role,Hold back\n1,Bob Guest,Guest,\n2,Lena Fox,Host,\n3,Ann Winner,Best Actor,yes\n");
        using var dir = TempRun.Folder("patterns-hold-back-");
        var path = Path.Combine(dir.Path, "people.csv");
        File.WriteAllText(path, "Id,Name,Role\n1,Bob Guest,Guest\n2,Lena Fox,Host\n" + rows + "\n", Encoding.UTF8);
        Assert.Null(LowerThirds.Export.ShowReader.People(path, out _, out var problem, People.ToList()));
        Assert.Equal("'people.csv' is not read: 1 person the show holds back is not in it under the name the show has, and the contact sheet might show them under another. Give it a 'Hold back' column that says who is held back", problem);
    }

    /// <summary>Where more are held back than the show holds, the note says so and why: read as the show's own number it would be taken for a mistake.</summary>
    [Fact]
    public void TheNoteOfASheetBesideAShowCountsBoth()
    {
        Import("Id,Name,Role,Hold back\n1,J?rgen Winner,,yes\n2,Sam Patel,Guest,\n");
        string Note(string rows) => Assert.Single(LowerThirdLibrary.HoldAsIn(People.ToList(), LowerThirdLibrary.Import(CsvTable.Parse("Id,Name,Role\n" + rows)).Entries).Notes);
        Assert.Equal("no 'Hold back' column: 1 person stays held back, as in the show", Note("1,Jörgen Winner,\n2,Sam Patel,Guest\n"));
        Assert.Equal("no 'Hold back' column: 2 people are held back, where the show holds back 1: each of them may be who is meant", Note("8,Jörgen Winner,Host\n9,Jürgen Winner,Guest\n2,Sam Patel,Guest\n"));
    }

    [Fact]
    public void ItGoesOutWithTheListAndComesBack()
    {
        Import("Id,Name,Hold back\n1,Jane Doe,yes\n2,Sam Patel,\n");
        var csv = LowerThirdLibrary.Export(People);
        Assert.Equal(new[] { "Name", "Role", "Company", "Photo", "Note", "Id", "Hold back" }, CsvTable.Parse(csv).Headers);
        var back = LowerThirdLibrary.Import(CsvTable.Parse(csv));
        Assert.Equal(People.Select(e => (e.Name, e.SheetId, e.HoldBack)), back.Entries.Select(e => (e.Name, e.SheetId, e.HoldBack)));

        // without ids the column stands by itself, and with nobody held back there is none
        foreach (var e in People) e.SheetId = null;
        Assert.Equal("\uFEFFName,Role,Company,Photo,Note,Hold back\r\nJane Doe,,,,,yes\r\nSam Patel,,,,,\r\n", LowerThirdLibrary.Export(People));
        People[0].HoldBack = false;
        Assert.Equal("\uFEFFName,Role,Company,Photo,Note\r\nJane Doe,,,,\r\nSam Patel,,,,\r\n", LowerThirdLibrary.Export(People));
    }

    /// <summary>A show where nobody is held back is the bytes it was; the mark reaches the published copy, the copy of a section and a standby's.</summary>
    [Fact]
    public void ItIsInTheShowOnlyWhenItIsOnAndInEveryCopyOfIt()
    {
        Import("Name\nJane Doe\nSam Patel\n");
        var without = JsonUtil.Serialize(_show);
        Assert.DoesNotContain("HoldBack", without, StringComparison.Ordinal);
        var changes = 0;
        _ = new ChangeTracker(_show, () => changes++, onRuntimeOnlyChanged: () => { });
        People[1].HoldBack = true;
        Assert.Equal(1, changes);
        Assert.Equal(1, JsonUtil.Serialize(_show).Split("\"HoldBack\"").Length - 1);

        bool[] Of(ShowState copy) => copy.LowerThirds.Entries.Select(e => e.HoldBack).ToArray();
        var published = SnapshotClone.Clone(_show);
        Assert.Equal([false, true], Of(published));
        Assert.Equal([false, true], Of(JsonUtil.Deserialize<ShowState>(JsonUtil.Serialize(published))!)); // as the twin sends it
        Assert.Equal([false, true], Of(JsonUtil.Clone(_show)));

        People[1].HoldBack = false;
        Assert.Equal(2, changes);
        Assert.Equal(without, JsonUtil.Serialize(_show));
    }
}
