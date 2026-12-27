using System.Text;
using Patterns.Core.LowerThirds;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Patterns.Tests;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>
/// Who a row of a people sheet is, by the id the sheet gives and else by name, held on what the cues find: replaced, added to,
/// and read by the export, which matches nobody. A sheet whose ids cannot stand changes nothing.
/// </summary>
public class PersonIdTests
{
    /// <summary>
    /// Was here (id:name), the row, whether the list is replaced, whether the row is that person, and the id they then have. In
    /// a list that is added to, whoever is not the row stays beside it.
    /// </summary>
    [Theory]
    // an id somebody has is them, whatever the name and its case
    [InlineData("7:Alex Morgan", "7:Alex Morgan-Hale", false, true, "7")]
    [InlineData("7:Alex Morgan", "7:Alex Morgan-Hale", true, true, "7")]
    [InlineData("a7:Alex Morgan", "A7:Sam Patel", false, true, "A7")]
    // an id nobody has goes by name to a person without one
    [InlineData(":Alex Morgan", "7:alex morgan ", false, true, "7")]
    [InlineData(":Alex Morgan", "7:Alex Morgan", true, true, "7")]
    [InlineData(":Alex Morgan", "7:Sam Patel", false, false, "7")]
    // a namesake with another id is somebody else in a list added to, and the same person in one numbered anew
    [InlineData("8:Alex Morgan", "7:Alex Morgan", false, false, "7")]
    [InlineData("8:Alex Morgan", "7:Alex Morgan", true, true, "7")]
    // no id goes by name; the id they had stays, but for an empty cell in a list that is replaced
    [InlineData("8:Alex Morgan", ":Alex Morgan", false, true, "8")]
    [InlineData("8:Alex Morgan", ":Alex Morgan", true, true, null)]
    [InlineData("8:Alex Morgan", "Alex Morgan", true, true, "8")]
    [InlineData("8:Alex Morgan", "Alex Morgan", false, true, "8")]
    [InlineData(":Alex Morgan", "Alex Morgan", true, true, null)]
    public void WhoARowIs(string was, string row, bool replaced, bool same, string? id)
    {
        var show = new Show(was);
        var guid = show.Entries[0].Id;
        show.Import(!replaced, row.Contains(':', StringComparison.Ordinal) ? "Id,Name\n" + row.Replace(':', ',') : "Name\n" + row);
        Assert.Equal(replaced || same ? 1 : 2, show.Entries.Count);
        var now = show.Entries[^1];
        Assert.Equal(same, now.Id == guid);
        Assert.Equal(id, now.SheetId);
        Assert.Equal(row[(row.IndexOf(':', StringComparison.Ordinal) + 1)..].Trim(), now.Name);
    }

    [Theory]
    [InlineData("Id,Name\n7,Alex Morgan\n8,Sam Patel\n7,Jo Bloggs", "Rows 2 and 4 have the same id '7'. Nothing was read: give each person their own, or take the Id column out.")]
    [InlineData("Id,Name\na7,Alex Morgan\nA7,Sam Patel", "Rows 2 and 3 have the same id 'A7'")]
    [InlineData("Id,Name\n7,Alex Morgan\n1.23E+11,Sam Patel", "Row 3 has the id '1.23E+11', and an id is 1 to 40 of the letters A to Z")]
    [InlineData("Id,Name\n-7,Alex Morgan", "Row 2 has the id '-7'")]
    [InlineData("Id,Name\n٧,Alex Morgan", "Row 2 has the id '")]
    [InlineData("Id,Name\n12345678901234567890123456789012345678901,Alex Morgan", "Row 2 has the id")]
    public void IdsThatCannotStandChangeNothing(string csv, string said)
    {
        foreach (var append in new[] { false, true })
        {
            var show = new Show("7:Alex Morgan", ":Sam Patel");
            show.Cue(show.Entries[0].Id);
            show.Cue("Sam Patel");
            var before = JsonUtil.Serialize(show.State);
            var import = show.Read(append, csv);
            Assert.False(import.Ok);
            Assert.False(import.Replaced);
            Assert.Empty(import.Names);
            Assert.StartsWith("Could not read people.csv: " + said, import.Words, StringComparison.Ordinal);
            Assert.Equal(before, JsonUtil.Serialize(show.State));
        }
    }

    /// <summary>A name changed under one id: a cue by the desk's id follows by itself, one by the name is given the id, and both names are said.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARenameUnderOneIdKeepsEveryCue(bool append)
    {
        var show = new Show("7:Alex Morgan", "8:Sam Patel", "9:Kim Lee");
        var (alex, sam) = (show.Entries[0].Id, show.Entries[1].Id);
        var byId = show.Cue(alex);
        var byName = show.Cue("Sam Patel");
        var words = show.Import(append, "Id,Name\n9,Kim Lee-Ross\n8,Sam Patel-Rao\n7,Alex Morgan-Hale");
        Assert.Equal(("Alex Morgan-Hale", alex), Shown(show, byId));
        Assert.Equal(("Sam Patel-Rao", sam), Shown(show, byName));
        Assert.Equal(sam, byName.Actions[0].Value);
        Assert.Equal(0, show.Broken());
        Assert.Equal(new[] { "'Alex Morgan' is now 'Alex Morgan-Hale' — cue 1", "'Sam Patel' is now 'Sam Patel-Rao' — cue 2" }, show.Names.Order(StringComparer.Ordinal));
        Assert.StartsWith("names in the cues: 2 changed — ", words, StringComparison.Ordinal);
        Assert.EndsWith(" — 1 more name changed, no cue names it — id-9 is now 'Kim Lee-Ross'" + (append ? "" : " — a line by number shows somebody else from place 1 on"), words, StringComparison.Ordinal);
    }

    /// <summary>Two people of one name are two rows, two people and two cues, and stay so when the sheet comes in again in another order.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TwoPeopleOfOneNameStayTwo(bool append)
    {
        var show = new Show();
        var words = show.Import(append, "Id,Name,Role\n7,Alex Morgan,Chair\n8,Alex Morgan,Guest");
        Assert.Equal(new[] { "7", "8" }, show.Entries.Select(e => e.SheetId));
        Assert.EndsWith(" — 2 people are called 'Alex Morgan': pick them in the cues, not by name", words, StringComparison.Ordinal);
        var (chair, guest) = (show.Entries[0].Id, show.Entries[1].Id);
        var cues = new[] { show.Cue(chair), show.Cue(guest) };
        words = show.Import(append, "Id,Name,Role\n8,Alex Morgan,Speaker\n7,Alex Morgan,Chair");
        Assert.Contains(append ? "0 added, 2 updated" : "2 added, 0 updated", words, StringComparison.Ordinal);
        Assert.Equal(2, show.Entries.Count);
        Assert.Equal("Chair", show.Entries.Single(e => e.Id == chair).Role);
        Assert.Equal("Speaker", show.Entries.Single(e => e.Id == guest).Role);
        Assert.Equal(new[] { chair, guest }, cues.Select(c => c.Actions[0].Value));
        // the one with another role may be the other of the two, so both are said
        Assert.Equal(new[] { "'Alex Morgan, Guest' is now 'Alex Morgan, Speaker' — cue 2" }, show.Names);

        // a sheet without ids folds two rows of one name into one person, and says so
        var plain = new Show();
        Assert.EndsWith("(people.csv) — several rows of one name with no id were read as one person: 'alex morgan, Guest'; an Id on each row keeps two people apart",
            plain.Import(append, "Name,Role\nAlex Morgan,Chair\nalex morgan,Guest"), StringComparison.Ordinal);
        Assert.Equal("Guest", Assert.Single(plain.Entries).Role);
    }

    /// <summary>Every row has a new number: whoever is alone under their name keeps the desk's id, and how many changed is said. Of two under one name nobody can tell which is which.</summary>
    [Fact]
    public void ASheetNumberedAnewKeepsEveryCue()
    {
        var show = new Show("1:Alex Morgan", "2:Sam Patel", "3:Jo Bloggs", "4:Jo Bloggs", "5:Kim Lee");
        var was = show.Entries.Select(e => e.Id).ToArray();
        var words = show.Import(append: false, "Id,Name\n5,Kim Lee\n11,Sam Patel\n12,Alex Morgan\n13,Jo Bloggs\n14,Jo Bloggs");
        Assert.Equal(new[] { was[4], was[1], was[0] }, show.Entries.Take(3).Select(e => e.Id));
        Assert.DoesNotContain(show.Entries.Skip(3), e => was.Contains(e.Id));
        Assert.Equal(new[] { "5", "11", "12", "13", "14" }, show.Entries.Select(e => e.SheetId));
        Assert.Contains(" — 2 ids changed", words, StringComparison.Ordinal);

        // two numbers changed hands and both names are there: whoever a cue names is who it shows
        var swapped = new Show("1:Alex Morgan", "2:Sam Patel");
        var (alex, sam) = (swapped.Entries[0].Id, swapped.Entries[1].Id);
        swapped.Import(append: false, "Id,Name\n2,Alex Morgan\n1,Sam Patel");
        Assert.Equal(new[] { (alex, "2", "Alex Morgan"), (sam, "1", "Sam Patel") }, swapped.Entries.Select(e => (e.Id, e.SheetId ?? "", e.Name)));
        Assert.Empty(swapped.Names);
    }

    /// <summary>
    /// A sheet whose Id column counts its rows gives a number to somebody else as soon as a row comes or goes. Whoever is in it
    /// under their own name keeps every cue, picked or typed, and takes the new number; whoever is not is to be picked again,
    /// and nobody else stands in their cue.
    /// </summary>
    [Theory]
    // somebody put in at the top, in the middle, and at the top as another leaves
    [InlineData("1:Ana Cole|2:Ben Shaw|3:Cy Young", "1:Abe New|2:Ana Cole|3:Ben Shaw|4:Cy Young", "Ana Cole|Ben Shaw|Cy Young")]
    [InlineData("1:Ana Cole|2:Ben Shaw|3:Cy Young", "1:Ana Cole|2:Abe New|3:Ben Shaw|4:Cy Young", "Ana Cole|Ben Shaw|Cy Young")]
    [InlineData("1:Ana Cole|2:Ben Shaw|3:Cy Young", "1:Abe New|2:Ana Cole|3:Ben Shaw", "Ana Cole|Ben Shaw|-")]
    // the first one gone, of three and of two
    [InlineData("1:Ana Cole|2:Ben Shaw|3:Cy Young", "1:Ben Shaw|2:Cy Young", "-|Ben Shaw|Cy Young")]
    [InlineData("1:Ana Cole|2:Ben Shaw", "1:Ben Shaw", "-|Ben Shaw")]
    // a new spelling cannot be told from a new person where the numbers moved, and a name there twice is nobody's
    [InlineData("1:Ana Cole|2:Ben Shaw|3:Cy Young", "1:Abe New|2:Ana Cole|3:Benjamin Shaw", "Ana Cole|-|-")]
    [InlineData("1:Ana Cole|2:Ben Shaw", "1:Abe New|2:Ana Cole|3:Ana Cole|4:Ben Shaw", "-|Ben Shaw")]
    // somebody whose row has no number now is still themselves
    [InlineData("1:Ana Cole|2:Ben Shaw", "1:Abe New|:Ana Cole|2:Ben Shaw", "Ana Cole|Ben Shaw")]
    // letters that were lost are found by the spelling, for the number is somebody else's
    [InlineData("1:Ana Cole|2:Ren\uFFFD Dubois", "1:Abe New|2:Ana Cole|3:Ren\u00E9 Dubois", "Ana Cole|Ren\u00E9 Dubois")]
    public void WhereTheNumbersMovedTheNamesHold(string was, string sheet, string shown)
    {
        foreach (var append in new[] { false, true })
        {
            var show = new Show(was.Split('|'));
            var (people, expected) = (show.Entries.ToList(), shown.Split('|'));
            var gone = Enumerable.Range(0, people.Count).Where(i => expected[i] == "-").ToList();
            var picked = people.Select(e => show.Cue(e.Id)).ToList();
            var typed = people.Select(e => show.Cue(e.Name)).ToList();
            var csv = "Id,Name\n" + sheet.Replace(':', ',').Replace('|', '\n');
            if (append && (gone.Count > 0 || sheet.Contains("|:", StringComparison.Ordinal)))
            {
                // somebody would stay in the list with a number that is another's now: nothing is read
                var before = JsonUtil.Serialize(show.State);
                var import = show.Read(append, csv);
                Assert.False(import.Ok);
                Assert.Contains("numbers its people anew", import.Words, StringComparison.Ordinal);
                Assert.Equal(before, JsonUtil.Serialize(show.State));
                continue;
            }
            var words = show.Import(append, csv);
            for (var i = 0; i < people.Count; i++)
            {
                foreach (var cue in new[] { picked[i], typed[i] })
                {
                    Assert.Equal(expected[i] == "-" ? null : expected[i], show.State.LowerThirds.FindEntry(cue.Actions[0].Value)?.Name);
                }
                if (expected[i] == "-") Assert.Contains(show.Names, n => n.StartsWith($"pick '{people[i].Name}' again", StringComparison.Ordinal));
                else Assert.Equal(people[i].Id, show.State.LowerThirds.FindEntry(expected[i])!.Id);
            }
            Assert.Equal(sheet.Split('|').Order(StringComparer.Ordinal), show.Entries.Select(e => $"{e.SheetId}:{e.Name}").Order(StringComparer.Ordinal));
            Assert.DoesNotContain(show.Names, n => n.Contains("Abe New", StringComparison.Ordinal));
            if (!sheet.Contains("|:", StringComparison.Ordinal)) Assert.Matches(" [0-9]+ ids? changed", words);
        }
    }

    /// <summary>
    /// Where the numbers moved, a namesake may stand under the very number the other one had: the role and the company say which
    /// is which, and where they do not, neither is taken for the other.
    /// </summary>
    [Theory]
    // somebody put in at the top, and the same as the last one leaves
    [InlineData("1,Abe New,\n2,Sam Patel,Chair\n3,Sam Patel,Host", "Chair|Host")]
    [InlineData("1,Abe New,\n2,Sam Patel,Chair", "Chair|-")]
    // one of them has another role in the same sheet
    [InlineData("1,Abe New,\n2,Sam Patel,Chair\n3,Sam Patel,Guest", "Chair|-")]
    [InlineData("1,Abe New,\n2,Sam Patel,Host\n3,Sam Patel,Host", "-|-")]
    public void WhereTheNumbersMovedANamesakeIsToldByTheOtherWords(string sheet, string shown)
    {
        foreach (var append in new[] { false, true })
        {
            var show = new Show("1:Sam Patel", "2:Sam Patel");
            (show.Entries[0].Role, show.Entries[1].Role) = ("Chair", "Host");
            var (people, cues) = (show.Entries.Select(e => e.Id).ToList(), show.Entries.Select(e => show.Cue(e.Id)).ToList());
            if (append && shown.Contains('-', StringComparison.Ordinal))
            {
                Assert.Contains("numbers its people anew", show.Read(append, "Id,Name,Role\n" + sheet).Words, StringComparison.Ordinal);
                Assert.Equal(new[] { "1", "2" }, show.Entries.Select(e => e.SheetId));
                continue;
            }
            show.Import(append, "Id,Name,Role\n" + sheet);
            foreach (var (cue, was, role) in cues.Zip(people, shown.Split('|')))
            {
                var person = show.State.LowerThirds.FindEntry(cue.Actions[0].Value);
                Assert.Equal(role == "-" ? null : role, person?.Role);
                if (person is not null) Assert.Equal(was, person.Id);
            }
        }
    }

    /// <summary>
    /// Where a name is several people's, here or in the sheet, it tells nobody: a row is the one whose role and company it has,
    /// or nobody. No cue then goes to the other one. In place of the list whoever is not surely there is to be picked again; a list that is added to
    /// takes no row that cannot say whose it is.
    /// </summary>
    [Theory]
    // a sheet with no ids over two who have them: both, one, in the other order, and one nobody can place
    [InlineData("7:Chair|8:Guest", "Name,Role\nAlex Morgan,Chair\nAlex Morgan,Guest", "Chair|Guest", "Chair|Guest")]
    [InlineData("7:Chair|8:Guest", "Name,Role\nAlex Morgan,Guest\nalex morgan,chair", "Chair|Guest", "Chair|Guest")]
    [InlineData("7:Chair|8:Guest", "Name,Role\nAlex Morgan,Guest", "Chair|Guest", "-|Guest")]
    [InlineData("7:Chair|8:Guest", "Name,Role\nAlex Morgan,Producer", "refused", "-|-")]
    [InlineData("7:Chair|8:Guest", "Name\nAlex Morgan", "refused", "-|-")]
    [InlineData(":Chair|:Guest", "Name,Role\nAlex Morgan,Guest", "Chair|Guest", "-|Guest")]
    // an empty cell in a sheet that has ids
    [InlineData("7:Chair|8:Guest", "Id,Name,Role\n8,Alex Morgan,Guest\n,Alex Morgan,Producer", "refused", "-|Guest")]
    [InlineData("7:Chair|8:Guest", "Id,Name,Role\n8,Alex Morgan,Guest\n,Alex Morgan,Chair", "Chair|Guest", "Chair|Guest")]
    // ids for the first time, with the namesake above
    [InlineData(":Guest", "Id,Name,Role\n1,Alex Morgan,Chair\n2,Alex Morgan,Guest", "Guest", "Guest")]
    [InlineData(":Guest|:Chair", "Id,Name,Role\n1,Alex Morgan,Chair\n2,Alex Morgan,Guest", "Guest|Chair", "Guest|Chair")]
    [InlineData(":Guest", "Id,Name,Role\n1,Alex Morgan,Chair\n2,Alex Morgan,Producer", "Guest", "-")]
    // every number new
    [InlineData("7:Chair|8:Guest", "Id,Name,Role\n11,Alex Morgan,Guest\n12,Alex Morgan,Chair", "Chair|Guest", "Chair|Guest")]
    public void OfOneNameTheOtherWordsSayWhoARowIs(string was, string sheet, string added, string replaced)
    {
        foreach (var append in new[] { true, false })
        {
            var show = new Show(was.Split('|').Select(p => p.Split(':')[0] + ":Alex Morgan").Append("90:Ben Shaw").ToArray());
            var (roles, expected) = (was.Split('|').Select(p => p.Split(':')[1]).ToArray(), (append ? added : replaced).Split('|'));
            for (var i = 0; i < roles.Length; i++) show.Entries[i].Role = roles[i];
            var people = show.Entries.Take(roles.Length).ToList();
            var cues = people.Select(e => (Cue: show.Cue(e.Id), Was: e.Id)).ToList();
            var typed = show.Cue("Alex Morgan");
            if (added == "refused" && append)
            {
                var before = JsonUtil.Serialize(show.State);
                var import = show.Read(append, sheet);
                Assert.False(import.Ok);
                Assert.Contains("2 people are called 'Alex Morgan' here", import.Words, StringComparison.Ordinal);
                Assert.Equal(before, JsonUtil.Serialize(show.State));
                continue;
            }
            show.Import(append, sheet);
            for (var i = 0; i < roles.Length; i++)
            {
                foreach (var cue in roles.Length == 1 ? new[] { cues[i].Cue, typed } : new[] { cues[i].Cue })
                {
                    var person = show.State.LowerThirds.FindEntry(cue.Actions[0].Value);
                    Assert.Equal(expected[i] == "-" ? null : expected[i], person?.Role, ignoreCase: true);
                    if (person is not null) Assert.Equal(cues[i].Was, person.Id);
                }
            }
            // typed, the name of two is nobody's, and does not become the one who is left
            if (roles.Length > 1) Assert.Null(show.State.LowerThirds.FindEntry(typed.Actions[0].Value));
            Assert.Equal(expected.Count(e => e == "-"), show.Names.Count(n => n.StartsWith("pick 'Alex Morgan' again", StringComparison.Ordinal) && !n.EndsWith($"again — cue {typed.Number}", StringComparison.Ordinal)));
            // the same sheet once more finds everybody
            var count = show.Entries.Count;
            show.Import(append, sheet);
            Assert.Equal(count, show.Entries.Count);
            Assert.Empty(show.Names);
        }
    }

    /// <summary>What a refusal says to do does no harm: the sheet it was of without its Id column keeps two of one name apart.</summary>
    [Fact]
    public void TheIdColumnTakenOutKeepsTwoOfOneNameApart()
    {
        var show = new Show("1:Alex Morgan", "2:Alex Morgan", "3:Ben Shaw");
        (show.Entries[0].Role, show.Entries[1].Role) = ("Chair", "Guest");
        var cues = show.Entries.Select(e => (Cue: show.Cue(e.Id), e.Id)).ToList();
        Assert.Contains("or take its Id column out", show.Read(true, "Id,Name,Role\n1,Ann New,\n2,Alex Morgan,Chair\n3,Alex Morgan,Guest").Words, StringComparison.Ordinal);
        show.Import(append: true, "Name,Role\nAnn New,\nAlex Morgan,Chair\nAlex Morgan,Guest");
        Assert.Equal(4, show.Entries.Count);
        Assert.Equal(new[] { "Chair", "Guest", "" }, cues.Select(c => show.State.LowerThirds.FindEntry(c.Cue.Actions[0].Value)!.Role));
        Assert.Equal(cues.Select(c => c.Id), cues.Select(c => Shown(show, c.Cue).Id));
    }

    /// <summary>A word that names one person before an import names nobody else after it, whatever the sheet calls the others.</summary>
    [Fact]
    public void WhoACueMeansIsReadBeforeAnybodyIsRenamed()
    {
        var show = new Show("7:Alex Morgan", "8:Sam Patel");
        var (alex, cue) = (show.Entries[0].Id, show.Cue("id-7"));
        show.Import(append: false, "Id,Name\n7,Alex Morgan\n8,id-7");
        Assert.Equal(("Alex Morgan", alex), Shown(show, cue));

        // a namesake put in above: the name was one person's, and the cue stays theirs
        show = new Show("7:Alex Morgan", "8:Sam Patel");
        (alex, cue) = (show.Entries[0].Id, show.Cue("Alex Morgan"));
        show.Import(append: false, "Id,Name\n9,Alex Morgan\n7,Alex Morgan");
        Assert.Equal(alex, Shown(show, cue).Id);
    }

    /// <summary>A device's line that names a person names the same one after an import as before it, and nobody when they are not surely in the sheet; every other line stays as it was typed.</summary>
    [Fact]
    public void APadsLineStaysThePersonsItNames()
    {
        var show = new Show("1:Alex Morgan", "2:Alex Morgan", "3:Ben Shaw", "4:Zo? Hart");
        (show.Entries[0].Role, show.Entries[1].Role) = ("Chair", "Guest");
        var (guest, ben, zoe) = (show.Entries[1].Id, show.Entries[2].Id, show.Entries[3].Id);
        var pads = new DeviceConfig { Name = "APC40" };
        foreach (var line in new[] { "PERSON id-2", "LT Clean WITH id-3 ", "person Zo? Hart", "PERSON Ben Shaw", "PERSON 2", "PERSON *", "LOOK id-2", "PERSON Nobody", "" })
        {
            pads.Triggers.Add(new DeviceTriggerConfig { Match = $"NOTE 1 {pads.Triggers.Count} *", Command = line });
        }
        show.State.Interactive.Devices.Add(pads);
        show.Import(append: false, "Id,Name,Role\n1,Ann New,\n2,Alex Morgan,Chair\n3,Alex Morgan,Guest\n4,Ben Shaw,\n5,Zoë Hart,");
        Assert.Equal(new[] { "PERSON " + guest, "LT Clean WITH " + ben, "person " + zoe, "PERSON Ben Shaw", "PERSON 2", "PERSON *", "LOOK id-2", "PERSON Nobody", "" }, pads.Triggers.Select(t => t.Command));
        Assert.Equal(new[] { "'Zo? Hart' is now 'Zoë Hart' — device APC40 NOTE 1 2 *" }, show.Names);

        // the guest is not in the next one, and nobody else goes on under their pad
        show.Import(append: false, "Id,Name,Role\n2,Alex Morgan,Chair\n4,Ben Shaw,\n5,Zoë Hart,");
        Assert.Matches(@"^PERSON Alex Morgan \(pick again [0-9a-f]{6}\)$", pads.Triggers[0].Command);
        Assert.Null(show.State.LowerThirds.FindEntry(pads.Triggers[0].Command["PERSON ".Length..]));
        Assert.Equal(new[] { "pick 'Alex Morgan' again — device APC40 NOTE 1 0 *" }, show.Names);
    }

    /// <summary>A cue with a person's sheet id in it is that person's, so it goes with them when the number does.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACueByTheSheetsIdIsThePersonsWhenTheNumbersMove(bool append)
    {
        var show = new Show("1:Ana Cole", "2:Ben Shaw");
        var (ana, ben) = (show.Entries[0].Id, show.Entries[1].Id);
        var cues = new[] { show.Cue("id-1"), show.Cue(" ID-2 ") };
        Assert.Equal(0, show.Broken());
        show.Import(append, "Id,Name\n1,Abe New\n2,Ana Cole\n3,Ben Shaw");
        Assert.Equal(new[] { ("Ana Cole", ana), ("Ben Shaw", ben) }, cues.Select(c => Shown(show, c)));
    }

    /// <summary>Of two people of one name the cue sheet names the one that was picked, by the desk's own id, and brings the same one back, though the sheet's numbers have moved since.</summary>
    [Fact]
    public void ACueSheetBringsBackTheOneOfTwoWhoWasPicked()
    {
        // nobody has an id among the two called Jo, and the last one is called what another's id is written as
        var show = new Show("7:Alex Morgan", "8:Alex Morgan", ":Jo Bloggs", ":jo bloggs ", "9:Sam Patel", "5:Kim Lee", "6:kim lee", ":id-6");
        var cues = show.Entries.Select(e => show.Cue(e.Id)).ToList();
        var csv = CueSheet.Export(show.State, CueStacks.Caller(show.State));
        Assert.Equal(new[] { show.Entries[0].Id, show.Entries[1].Id, show.Entries[2].Id, show.Entries[3].Id, "Sam Patel", show.Entries[5].Id, show.Entries[6].Id, "id-6" },
            Enumerable.Range(0, 8).Select(r => CsvTable.Parse(csv).Get(r, "Value")));
        var back = CueSheet.Import(CsvTable.Parse(csv), show.State);
        Assert.Empty(back.Notes);
        Assert.Equal(cues.Select(c => c.Actions[0].Value), back.Cues.Select(c => show.State.LowerThirds.FindEntry(c.Actions[0].Value)!.Id));

        // a sheet's id somebody typed into the cue sheet is held as the person it is read as; a name stays a name
        back = CueSheet.Import(CsvTable.Parse(csv.Replace(show.Entries[1].Id, "id-8", StringComparison.Ordinal)), show.State);
        Assert.Equal((show.Entries[1].Id, "Sam Patel"), (back.Cues[1].Actions[0].Value, back.Cues[4].Actions[0].Value));

        // the two numbers are other people's now, and the sheet that was written before still means the two it meant
        var (chair, guest) = (show.Entries[0], show.Entries[1]);
        (chair.SheetId, guest.SheetId, show.Entries[4].SheetId) = ("8", "9", "7");
        back = CueSheet.Import(CsvTable.Parse(csv), show.State);
        Assert.Equal(new[] { chair.Id, guest.Id }, back.Cues.Take(2).Select(c => show.State.LowerThirds.FindEntry(c.Actions[0].Value)!.Id));
    }

    /// <summary>A name several people have is the first one's wherever it is typed, and the cue that holds it says so; a pick says nothing.</summary>
    [Fact]
    public void ACueThatTypesANameOfTwoSaysSo()
    {
        var show = new Show("7:Alex Morgan", "8:Alex Morgan", "9:Sam Patel");
        foreach (var value in new[] { "alex morgan", show.Entries[1].Id, "id-8", "Sam Patel", "3" }) show.Cue(value);
        var said = CueValidator.Validate(show.State, CueStacks.Caller(show.State), new CueValidationContext { FileExists = _ => true });
        Assert.Equal(0, said.BrokenCount);
        var told = said.Issues.Where(i => i.Text.Contains("people are called", StringComparison.Ordinal)).ToList();
        Assert.Contains("2 people are called 'Alex Morgan' and this shows the first — pick the one you mean", Assert.Single(told).Text, StringComparison.Ordinal);
    }

    /// <summary>Whoever a design carries is told by all the words it took from them where the name is several people's, and is nobody where those are the same too.</summary>
    [Fact]
    public void ADesignCarriesTheOneOfTwoWhoseWordsItHas()
    {
        var show = new Show("7:Alex Morgan", "8:Alex Morgan", "9:Sam Patel");
        var (chair, guest, sam) = (show.Entries[0], show.Entries[1], show.Entries[2]);
        (chair.Role, guest.Role, sam.Role) = ("Chair", "Guest", "Speaker");
        var design = show.State.LowerThirds.Designs[0];
        foreach (var person in new[] { guest, chair, sam })
        {
            LowerThirdsConfig.Fill(design, person);
            Assert.Same(person, LowerThirdsConfig.PersonOf(design, show.Entries));
        }
        // somebody alone under their name is them whatever was typed over the rest
        design.PersonRole = "Typed over";
        Assert.Same(sam, LowerThirdsConfig.PersonOf(design, show.Entries));
        LowerThirdsConfig.Fill(design, guest);
        design.PersonRole = "Typed over";
        Assert.Null(LowerThirdsConfig.PersonOf(design, show.Entries));
        guest.Role = chair.Role;
        LowerThirdsConfig.Fill(design, guest);
        Assert.Null(LowerThirdsConfig.PersonOf(design, show.Entries));
        guest.Company = "Acme";
        LowerThirdsConfig.Fill(design, guest);
        Assert.Same(guest, LowerThirdsConfig.PersonOf(design, show.Entries));
    }

    /// <summary>A name that had lost letters is mended by the id, which is certain, and the spelling is not asked: two people it would fit are no doubt.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATornNameWithAnIdIsMendedByTheId(bool append)
    {
        var show = new Show("7:Ren\uFFFD Dubois", ":Ren\uFFFD Dubois");
        var cue = show.Cue(show.Entries[0].Id);
        var other = show.Cue(show.Entries[1].Id);
        show.Import(append, "Id,Name\n8,Renè Dubois\n7,René Dubois");
        Assert.Equal("René Dubois", Shown(show, cue).Name);
        Assert.Equal("Renè Dubois", Shown(show, other).Name);
        Assert.Equal(2, show.Entries.Count);
    }

    /// <summary>The spelling fits, and the ids say somebody else: the cue is to be picked again, and shows nobody's name in the meantime.</summary>
    [Fact]
    public void ATornNameWhoseIdSaysOtherwiseIsADoubt()
    {
        var show = new Show("7:Ren\uFFFD Dubois");
        var cue = show.Cue(show.Entries[0].Id);
        show.Import(append: false, "Id,Name\n8,René Dubois\n9,René Dubois");
        Assert.Single(show.Names, n => n.StartsWith("pick ", StringComparison.Ordinal));
        Assert.Null(show.State.LowerThirds.FindEntry(cue.Actions[0].Value));
        Assert.Equal(1, show.Broken());
    }

    [Fact]
    public void WithNoIdsNothingIsWrittenThatWasNotAndWithOneTheColumnIsLast()
    {
        var show = new Show(":Alex Morgan", ":Sam Patel");
        Assert.Equal("\uFEFFName,Role,Company,Photo,Note\r\nAlex Morgan,,,,\r\nSam Patel,,,,\r\n", LowerThirdLibrary.Export(show.Entries));
        Assert.DoesNotContain("SheetId", JsonUtil.Serialize(show.State), StringComparison.Ordinal);

        show.Entries[1].SheetId = " a7 ";
        var csv = LowerThirdLibrary.Export(show.Entries);
        Assert.Equal(new[] { "Name", "Role", "Company", "Photo", "Note", "Id" }, CsvTable.Parse(csv).Headers);
        var back = LowerThirdLibrary.Import(CsvTable.Parse(csv));
        Assert.Equal(new[] { ("Alex Morgan", null), ("Sam Patel", (string?)"a7") }, back.Entries.Select(e => (e.Name, e.SheetId)));
        Assert.Equal("a7", JsonUtil.Deserialize<ShowState>(JsonUtil.Serialize(show.State))!.LowerThirds.Entries[1].SheetId);

        // a copy is somebody else until the operator says who
        Assert.Null(show.Entries[1].Clone(newId: true).SheetId);
        Assert.Equal("a7", show.Entries[1].Clone().SheetId);
        show.Entries[1].SheetId = "  ";
        Assert.Null(show.Entries[1].SheetId);
    }

    /// <summary>
    /// Somebody's name is written in full as a namesake comes in under the old one: the number and the words that are theirs alone
    /// say who they are, and the new one is somebody else.
    /// </summary>
    [Theory]
    [InlineData("1042,Alexandra Morgan,Chair\n1077,Alex Morgan,Guest\n1043,Ben Shaw,Host", "Alexandra Morgan")]
    [InlineData("1077,Alex Morgan,Guest\n1042,Dr Alex Morgan,Chair\n1043,Ben Shaw,Host", "Dr Alex Morgan")]
    public void ARenamedPersonKeepsTheirCuesThoughANamesakeHasTheOldName(string sheet, string name)
    {
        foreach (var append in new[] { false, true })
        {
            var show = Show.Of("Id,Name,Role\n1042,Alex Morgan,Chair\n1043,Ben Shaw,Host");
            var alex = show.Entries[0].Id;
            var cues = new[] { show.Cue(alex), show.Cue("id-1042"), show.Cue("Alex Morgan") };
            var words = show.Import(append, "Id,Name,Role\n" + sheet);
            Assert.All(cues, cue => Assert.Equal((name, alex), Shown(show, cue)));
            Assert.Equal(new[] { $"'Alex Morgan' is now '{name}' — cue 1, 2, 3" }, show.Names);
            Assert.Equal(new[] { "1042:Chair", "1043:Host", "1077:Guest" }, show.Entries.Select(e => $"{e.SheetId}:{e.Role}").Order(StringComparer.Ordinal));
            // a deck has the old name, and no import reaches it
            Assert.Contains(" — the name alone finds somebody else now, 'Alex Morgan, Guest': record a deck's line with it again", words, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Whoever an import takes for the person of a cue, and who may be a namesake of theirs, is said by the words of both, first
    /// on the status line and in the list: nobody can tell a sorted sheet of two namesakes from two new roles.
    /// </summary>
    [Theory]
    // two of one name change places under a column that counts the rows, and one is put in above the last
    [InlineData("1,Ann New,Speaker\n2,Alex Morgan,Guest\n3,Alex Morgan,Chair\n4,Ben Shaw,Host", "1,Ann New,Speaker\n2,Alex Morgan,Chair\n3,Alex Morgan,Guest\n4,Ben Shaw,Host",
        "'Alex Morgan, Guest' is now 'Alex Morgan, Chair' — cue 2|'Alex Morgan, Chair' is now 'Alex Morgan, Guest' — cue 3")]
    [InlineData("1,Ann New,Speaker\n3,Alex Morgan,Guest", "1,Ann New,Speaker\n3,Alex Morgan,Chair\n4,Alex Morgan,Guest", "'Alex Morgan, Guest' is now 'Alex Morgan, Chair' — cue 2")]
    // the name found somebody while another name has their number: with words of its own, and with theirs
    [InlineData("1042,Alex Morgan,Chair\n1043,Ben Shaw,Host", "1042,Alexandra Morgan,President\n1077,Alex Morgan,Guest\n1043,Ben Shaw,Host", "'Alex Morgan, Chair' is now 'Alex Morgan, Guest' — cue 1")]
    [InlineData("1,Alex Morgan,Chair\n2,Ben Shaw,Host", "1,Alexandra Morgan,Chair\n2,Alex Morgan,Guest\n3,Ben Shaw,Host", "'Alex Morgan, Chair' is now 'Alex Morgan, Guest' — cue 1")]
    // rows of one name with no id
    [InlineData(",Alex Morgan,Chair\n,Ben Shaw,Host", ",Alex Morgan,Chair\n,Ben Shaw,Host\n,Alex Morgan,Guest", "'Alex Morgan, Chair' is now 'Alex Morgan, Guest' — cue 1")]
    public void WhoMayBeANamesakeIsSaidByTheWordsOfBoth(string was, string sheet, string said)
    {
        foreach (var append in new[] { false, true })
        {
            var show = Show.Of("Id,Name,Role\n" + was);
            foreach (var e in show.Entries.ToList()) show.Cue(e.Id);
            var words = show.Import(append, "Id,Name,Role\n" + sheet);
            Assert.Equal(said.Split('|'), show.Names);
            Assert.StartsWith(show.Names.Count > 1 ? "names in the cues: 2 changed — 'Alex Morgan, Guest' is now 'Alex Morgan, Chair', 'Alex Morgan, Chair' is now 'Alex Morgan, Guest' — "
                : show.Names[0].Split(" — ")[0] + " in the cues — ", words, StringComparison.Ordinal);
            // read again, the sheet moves nobody
            show.Import(append, "Id,Name,Role\n" + sheet);
            Assert.Empty(show.Names);

            // with no cue they are named all the same: behind the counts, or first where a deck's key goes by the desk's id because the name was several people's
            show = Show.Of("Id,Name,Role\n" + was);
            var several = show.State.LowerThirds.PeopleCalled("Alex Morgan") > 1;
            var pairs = said.Split('|').Select(s => s.Split(" — ")[0]).ToList();
            words = show.Import(append, "Id,Name,Role\n" + sheet);
            Assert.Equal(several ? pairs.Select(s => s + " — on a deck's key") : [], show.Names);
            if (several) Assert.StartsWith(pairs.Count > 1 ? $"names on a deck's keys: {pairs.Count} changed — {string.Join(", ", pairs)} — " : $"{pairs[0]} on a deck's key — ", words, StringComparison.Ordinal);
            Assert.Equal(!several, words.Contains($" — {string.Join(", ", pairs)}, and no cue names them", StringComparison.Ordinal));
        }
    }

    /// <summary>Five of one name, whose rows moved on by one: a deck's key of any of them goes by the desk's id and shows another now, and each is on the list to look at.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryKeyOfANamesakeWhoIsAnotherNowIsOnTheList(bool append)
    {
        static string Of(params int[] roles) => "Id,Name,Role\n" + string.Concat(roles.Select((r, i) => $"{i + 1},Ann Lee,R{r}\n"));
        var show = Show.Of(Of(1, 2, 3, 4, 5));
        var keys = show.State.LowerThirds.Words();
        var words = show.Import(append, Of(5, 1, 2, 3, 4));
        Assert.Equal("R5", show.State.LowerThirds.FindEntry(keys[0])!.Role);
        Assert.Equal(new[] { 5, 1, 2, 3, 4 }.Select((now, i) => $"'Ann Lee, R{i + 1}' is now 'Ann Lee, R{now}' — on a deck's key"), show.Names);
        Assert.StartsWith("names on a deck's keys: 5 changed — 'Ann Lee, R1' is now 'Ann Lee, R5', ", words, StringComparison.Ordinal);
        Assert.DoesNotContain("no cue names", words, StringComparison.Ordinal);
    }

    /// <summary>A namesake with another number in the place of one who left is taken for them in a sheet that replaces the list, and said; by a sheet that is added they are two.</summary>
    [Fact]
    public void ANewNumberWithAnotherRoleIsSaidWhereTheOtherNumbersStayed()
    {
        const string Was = "Id,Name,Role\n1042,Alex Morgan,Chair\n1043,Ben Shaw,Host", Now = "Id,Name,Role\n1043,Ben Shaw,Host\n1077,Alex Morgan,Guest";
        var show = Show.Of(Was);
        var cue = show.Cue(show.Entries[0].Id);
        Assert.StartsWith("'Alex Morgan, Chair' is now 'Alex Morgan, Guest' in the cues — ", show.Import(append: false, Now), StringComparison.Ordinal);
        Assert.Equal("Alex Morgan", Shown(show, cue).Name);

        show = Show.Of(Was);
        cue = show.Cue(show.Entries[0].Id);
        show.Import(append: true, Now);
        Assert.Empty(show.Names);
        Assert.Equal("Chair", show.State.LowerThirds.FindEntry(cue.Actions[0].Value)!.Role);
        Assert.Equal(3, show.Entries.Count);
    }

    /// <summary>Two of one name with the same words are told apart by the picture alone, so another picture is said; a folder that moved is not.</summary>
    [Fact]
    public void AnotherPictureOfANamesakeIsSaid()
    {
        var show = Show.Of("Id,Name,Photo\n1,Alex Morgan,a/anna.jpg\n2,Alex Morgan,a/bo.jpg\n3,Ben Shaw,a/ben.jpg");
        foreach (var e in show.Entries.ToList()) show.Cue(e.Id);
        show.Import(append: false, "Id,Name,Photo\n1,Alex Morgan,a/bo.jpg\n2,Alex Morgan,a/anna.jpg\n3,Ben Shaw,a/new.jpg");
        Assert.Equal(new[] { "'Alex Morgan, anna.jpg' is now 'Alex Morgan, bo.jpg' — cue 1", "'Alex Morgan, bo.jpg' is now 'Alex Morgan, anna.jpg' — cue 2" }, show.Names);
    }

    /// <summary>Where nobody shares a name, a new role is hardly somebody else: it is told behind the counts, and is nothing to be read in the cues, whatever happened to the numbers.</summary>
    [Theory]
    [InlineData("Id,Name,Role\n1,Ana Cole,Speaker\n2,Ben Shaw,Guest\n3,Cy Young,Chair\n4,Di Wu,Chair")]
    [InlineData("Id,Name,Role\n1,Ana Cole,Chair\n2,Abe New,Host\n3,Ben Shaw,Guest\n4,Cy Young,Speaker\n5,Di Wu,Chair")]
    [InlineData("Id,Name,Role\n91,Ana Cole,Guest\n92,Ben Shaw,Guest\n93,Cy Young,Guest\n94,Di Wu,Guest")]
    [InlineData("Name,Role\nDi Wu,Guest\nCy Young,Guest\nBen Shaw,Guest\nAna Cole,Guest\nAna Cole,")]
    public void ANewRoleOfSomebodyAloneUnderTheirNameIsNotAnAlarm(string sheet)
    {
        foreach (var append in new[] { false, true })
        {
            if (append && sheet.Contains("91", StringComparison.Ordinal)) continue;            // added, a new number is a namesake
            var show = Show.Of("Id,Name,Role\n1,Ana Cole,Chair\n2,Ben Shaw,Host\n3,Cy Young,Speaker\n4,Di Wu,Chair");
            var cues = show.Entries.ToList().ConvertAll(e => (Cue: show.Cue(e.Id), e.Id));
            var words = show.Import(append, sheet);
            Assert.Empty(show.Names);
            Assert.Matches(@"^[0-9] entries from [0-9] rows: [0-9] added, [0-9] updated \(people\.csv\)( — [0-9] ids? changed)?( — id-[0-9] is now '[A-Z][a-z]+ [A-Z][a-z]+, [A-Z][a-z]+')? — another role or company now: '[A-Z][a-z]+ [A-Z][a-z]+, [A-Z][a-z]+'[^—]*( — a line by number shows somebody else from place [0-9] on)?$", words);
            Assert.All(cues, c => Assert.Equal(c.Id, Shown(show, c.Cue).Id));
        }
    }

    /// <summary>
    /// Whoever is not in the sheet that replaces the list is to be picked again under their name: the word their cue held may be
    /// the number, or the name, of somebody in the sheet after it.
    /// </summary>
    [Fact]
    public void WhoeverLeftTheListIsPickedAgainAndNobodyTakesTheirWord()
    {
        var show = Show.Of("Id,Name,Role\n1,Ann New,Speaker\n2,Ben Shaw,Host\n3,Alex Morgan,Guest");
        var pad = new DeviceConfig { Name = "APC40", Triggers = { new DeviceTriggerConfig { Match = "NOTE 1", Command = "PERSON id-3" } } };
        show.State.Interactive.Devices.Add(pad);
        var cues = new[] { show.Cue("id-3"), show.Cue(show.Entries[2].Id), show.Cue("Alex Morgan") };
        var ben = show.Cue("id-2");
        Assert.StartsWith("pick 'Alex Morgan' again in the cues and devices' lines: nobody in the sheet is surely them — ",
            show.Import(append: false, "Id,Name,Role\n1,Ann New,Speaker\n2,Ben Shaw,Host"), StringComparison.Ordinal);
        Assert.Equal(new[] { "pick 'Alex Morgan' again — cue 1, 2, 3 — device APC40 NOTE 1" }, show.Names);
        Assert.Matches(@"^Alex Morgan \(pick again [0-9a-f]{6}\)$", Assert.Single(cues.Select(cue => cue.Actions[0].Value).Distinct()));
        Assert.EndsWith("— 'Alex Morgan (pick again)' (not in the library)", CueSummary.DescribeAction(show.State, cues[1].Actions[0]), StringComparison.Ordinal);
        Assert.Equal((3, "id-2"), (show.Broken(), ben.Actions[0].Value));

        show.Import(append: false, "Id,Name,Role\n1,Ann New,Speaker\n2,Ben Shaw,Host\n3,Carl Dean,CEO\n4,Alex Morgan,Chair");
        Assert.All(cues.Select(c => c.Actions[0].Value).Append(ControlProtocol.Parse(pad.Triggers[0].Command).Action.Value), word => Assert.Null(show.State.LowerThirds.FindEntry(word)));

        // a corrected spelling in a sheet with no ids is a new name: who the cue is of can still be read
        show = Show.Of("Name,Role\nAlex Morgan,Chair\nBen Shaw,Host");
        show.Cue(show.Entries[1].Id);
        show.Import(append: false, "Name,Role\nAlex Morgan,Chair\nBen Shore,Host");
        Assert.Equal(new[] { "pick 'Ben Shaw' again — cue 1" }, show.Names);
    }

    /// <summary>
    /// A line recorded while one person had the name does not go to a namesake put in above: the name is nobody's until one of
    /// them is meant, and the refusal says why.
    /// </summary>
    [Fact]
    public void ANameOfSeveralIsNobodysOnTheWire()
    {
        var show = Show.Of("Id,Name,Role\n1,Zoe Hart,Producer\n2,Kim Lee,Speaker");
        var people = show.State.LowerThirds;
        var recorded = "PERSON " + people.WordFor(show.Entries[1]);
        Assert.Equal("PERSON Kim Lee", recorded);
        var (kim, picked) = (show.Entries[1].Id, show.Cue(show.Entries[1].Id));
        show.Import(append: false, "Id,Name,Role\n1,Kim Lee,Guest\n2,Zoe Hart,Producer\n3,Kim Lee,Speaker");
        Assert.Null(people.FindEntry(ControlProtocol.Parse(recorded).Action.Value));
        Assert.Equal("2 people are called 'Kim Lee', and the name does not say which: pick the one you mean, or record the line again", people.WhyNobody("Kim Lee"));
        Assert.Equal("'Kim Li' is not in the lower-thirds library", people.WhyNobody("Kim Li"));
        Assert.Equal(kim, Shown(show, picked).Id);
        Assert.EndsWith("— Kim Lee, Speaker", CueSummary.DescribeAction(show.State, picked.Actions[0]), StringComparison.Ordinal);

        // a cue that types the name is marked, and held back
        var typed = show.Cue("kim lee");
        Assert.Contains("2 people are called 'kim lee'", Assert.Single(CueValidator.Validate(show.State, CueStacks.Caller(show.State), new CueValidationContext { FileExists = _ => true }).Issues, i => i.Severity == IssueSeverity.Hard).Text, StringComparison.Ordinal);
        Assert.EndsWith("— 'kim lee' (several have the name: pick one)", CueSummary.DescribeAction(show.State, typed.Actions[0]), StringComparison.Ordinal);

        // one of them leaves: whoever is left was not the one it named, for it named nobody
        var words = show.Import(append: false, "Id,Name,Role\n1,Kim Lee,Guest\n2,Zoe Hart,Producer");
        Assert.Equal("kim lee (pick again)", typed.Actions[0].Value);
        Assert.Contains("pick 'kim lee' again — cue 2", show.Names);
        Assert.Contains("the name alone finds somebody else now, 'Kim Lee, Guest'", words, StringComparison.Ordinal);
    }

    /// <summary>The Id column was half empty and is filled in as rows move: the name of somebody who had no id yet says whose row it is.</summary>
    [Fact]
    public void AColumnFilledInForTheFirstTimeGoesByTheNames()
    {
        var show = Show.Of("Id,Name\n,Zoe Hart\n,Tom Baker\n3,Una Reid\n,Jo Bloggs");
        var cues = show.Entries.ToList().ConvertAll(e => (Cue: show.Cue(e.Id), e.Id));
        show.Import(append: false, "Id,Name\n1,Zoe Hart\n2,Tom Baker\n3,Jo Bloggs");
        foreach (var i in new[] { 0, 1, 3 }) Assert.Equal(cues[i].Id, Shown(show, cues[i].Cue).Id);
        Assert.Equal(new[] { "pick 'Una Reid' again — cue 3" }, show.Names);
    }

    /// <summary>
    /// The wrong sheet is read in the right one's place, and then the right one: every cue and every device's line is its person's
    /// again, and the import says so. Nobody is given to a line on the way.
    /// </summary>
    [Fact]
    public void TheRightSheetAfterAWrongOneBringsEveryLineBack()
    {
        var right = "Id,Name,Role\n" + string.Join('\n', Enumerable.Range(1, 40).Select(n => $"{n},Guest {(char)('A' + n % 26)}{n},Speaker {n}"));
        var show = Show.Of(right);
        var pads = new DeviceConfig { Name = "APC40" };
        show.State.Interactive.Devices.Add(pads);
        var was = show.Entries.Select(e => e.InFull).ToArray();
        var cues = show.Entries.Select(e => e.Id).ToList().ConvertAll(show.Cue);
        foreach (var e in show.Entries) pads.Triggers.Add(new DeviceTriggerConfig { Match = "NOTE " + e.SheetId, Command = "LT Clean WITH " + e.Name });
        string[] Shows() => cues.Select(c => c.Actions[0].Value).Concat(pads.Triggers.Select(t => ControlProtocol.Parse(t.Command).Action.Value))
            .Select(w => show.State.LowerThirds.FindEntry(w)?.InFull ?? "nobody").ToArray();
        Assert.Equal(was.Concat(was), Shows());

        // under the first number stands somebody else, who is said beside the name they took; the others are nobody
        show.Import(append: false, "Id,Name,Role\n1,Zoe Hart,Producer\n77,Tom Baker,Host");
        Assert.Equal(new[] { "Zoe Hart, Producer", "nobody" }, Shows().Distinct());
        Assert.Equal(40, show.Names.Count);
        Assert.Single(show.Names, n => n.StartsWith($"'{was[0].Split(',')[0]}' is now 'Zoe Hart'", StringComparison.Ordinal));

        var words = show.Import(append: false, right);
        Assert.Equal(was.Concat(was), Shows());
        Assert.StartsWith("names in the cues and devices' lines: 1 changed, 39 back — 'Zoe Hart' is now ", words, StringComparison.Ordinal);
        Assert.Single(show.Names);
        Assert.Equal(0, show.Broken());

        // and from here on they are anybody's cues: read again, nothing is back and nothing is said
        Assert.StartsWith("40 entries", show.Import(append: false, right), StringComparison.Ordinal);
        Assert.Equal(was.Concat(was), Shows());
    }

    /// <summary>Whoever the later sheet does not surely have stays to be picked, and is counted beside those who are back: another role is another person, and so is a second one of the same words.</summary>
    [Fact]
    public void WhoeverIsNotSurelyThemStaysToBePicked()
    {
        const string head = "Id,Name,Role\n", wrong = "8,Ann New,Host";
        var show = Show.Of(head + "1,Zoe Hart,Producer\n2,Kim Lee,Speaker\n3,Sam Patel,Host\n4,Kim Lee,Guest");
        var (cues, was) = (show.Entries.Select(e => e.Id).ToList().ConvertAll(show.Cue), show.Entries.Select(e => e.InFull).ToArray());
        show.Import(append: false, head + wrong);
        Assert.Equal(4, cues.Select(c => c.Actions[0].Value).Distinct().Count());
        string?[] Shows() => cues.Select(c => show.State.LowerThirds.FindEntry(c.Actions[0].Value)?.InFull).ToArray();

        // two of the four are there, one is another's role, one is not there at all
        var words = show.Import(append: true, head + "11,Kim Lee,Guest\n12,Zoe Hart,Producer\n13,Sam Patel,Chair");
        Assert.StartsWith("names in the cues: 2 back, 2 still to be picked — ", words, StringComparison.Ordinal);
        Assert.Equal(new[] { was[0], null, null, was[3] }, Shows());

        // two have Sam's words now, and then the hand takes one of them out
        words = show.Import(append: true, head + "14,Sam Patel,Host\n15,Sam Patel,Host");
        Assert.StartsWith("names in the cues: 2 still to be picked — ", words, StringComparison.Ordinal);
        Assert.Equal(new[] { was[0], null, null, was[3] }, Shows());
        show.Entries.RemoveAt(show.Entries.Count - 1);
        Assert.Equal(new[] { was[0], null, was[2], was[3] }, Shows());

        // two who were alike in every word are told by the picture and the number, and never by the words alone
        const string pictured = "Id,Name,Photo\n";
        show = Show.Of(pictured + "1,Jo Bloggs,a.jpg\n2,Jo Bloggs,b.jpg");
        cues = show.Entries.Select(e => e.Id).ToList().ConvertAll(show.Cue);
        show.Import(append: false, head + wrong);
        foreach (var one in new[] { "7,Jo Bloggs,b.jpg", "2,Jo Bloggs,", "2,Jo Bloggs,b.jpg\n3,Jo Bloggs,b.jpg" })
        {
            show.Import(append: false, pictured + one);
            Assert.Equal(new string?[] { null, null }, Shows());
        }
        show.Import(append: false, pictured + "2,Jo Bloggs,b.jpg\n1,Jo Bloggs,a.jpg");
        Assert.Equal(new[] { "1", "2" }, cues.Select(c => show.State.LowerThirds.FindEntry(c.Actions[0].Value)!.SheetId));
    }

    /// <summary>Who a line was of is in the show, and goes with it to the disk and back, and the cue sheet's word for them does too. A show that has nobody to be picked again does not hold the list at all, and one from before it opens.</summary>
    [Fact]
    public void WhoALineWasOfGoesWithTheShowAndTheCueSheet()
    {
        const string right = "Id,Name,Role\n1,Zoe Hart,Producer\n2,Kim Lee,Speaker";
        var show = Show.Of(right);
        var cue = show.Cue(show.Entries[1].Id);
        var plain = JsonUtil.Serialize(show.State);
        Assert.DoesNotContain("\"Lost\"", plain, StringComparison.Ordinal);
        Assert.Null(JsonUtil.Deserialize<ShowState>(plain)!.LowerThirds.Lost);

        show.Import(append: false, "Id,Name\n9,Ann New");
        var csv = CueSheet.Export(show.State, CueStacks.Caller(show.State));
        var sheet = CueSheet.Import(CsvTable.Parse(csv), show.State);
        Assert.Equal(cue.Actions[0].Value, Assert.Single(sheet.Cues).Actions[0].Value);

        var opened = JsonUtil.Deserialize<ShowState>(JsonUtil.Serialize(show.State))!;
        var word = CueStacks.Caller(opened).Cues[0].Actions[0].Value;
        Assert.Null(opened.LowerThirds.FindEntry(word));
        Assert.Equal("'Kim Lee' is not surely in the list any more: pick them again, or read a sheet that has them", opened.LowerThirds.WhyNobody(word));
        opened.LowerThirds.Entries.Add(new LowerThirdEntry { Name = "kim lee", Role = "Speaker" });
        Assert.Same(opened.LowerThirds.Entries[^1], opened.LowerThirds.FindEntry(word));

        // a word written before anybody was kept beside it is nobody's, whoever comes
        cue.Actions[0].Value = "Kim Lee (pick again)";
        Assert.StartsWith("names in the cues: 1 still to be picked — 2 entries", show.Import(append: false, right), StringComparison.Ordinal);
    }

    /// <summary>The words of a whole list are each person's own word.</summary>
    [Fact]
    public void TheWordsOfAListAreEachPersonsWord()
    {
        var people = new Show(":Zoe Hart", "1:Kim Lee", "2:kim lee ", ":", ":", ":3", ":id-1", ":Sam Patel").State.LowerThirds;
        people.Entries.Add(new LowerThirdEntry { Name = people.Entries[0].Id });
        Assert.Equal(people.Entries.Select(people.WordFor), people.Words());
        Assert.All(people.Entries.Zip(people.Words()), p => Assert.Same(p.First, people.FindEntry(p.Second)));
    }

    /// <summary>Where a number stands in a line, whoever is in that place shows, and people who were here are in other places now: said once, with the first place. A list that only grew says nothing.</summary>
    [Fact]
    public void PlacesThatMovedAreSaidOnce()
    {
        const string said = " — a line by number shows somebody else from place 2 on";
        const string list = "Name\nZoe Hart\nKim Lee\nSam Patel";
        Assert.EndsWith(said, Show.Of(list).Import(append: false, "Name\nZoe Hart\nNew Guy\nKim Lee\nSam Patel"), StringComparison.Ordinal);
        Assert.EndsWith(said, Show.Of(list).Import(append: false, "Name\nZoe Hart\nSam Patel"), StringComparison.Ordinal);
        foreach (var (append, sheet) in new[] { (false, list), (false, list + "\nNew Guy"), (true, "Name\nNew Guy\nKim Lee"), (false, "Name\nZoe Hart\nKim Lee\nNew Guy"), (false, "Name\nAnn New\nBen Shaw") })
        {
            Assert.DoesNotContain("by number", Show.Of(list).Import(append, sheet), StringComparison.Ordinal);
        }
    }

    /// <summary>Two of one name told apart by a picture that one of them has not: where the numbers changed hands, both are said.</summary>
    [Fact]
    public void APictureOnOneOfTwoNamesakesAloneIsSaidWhenItMoves()
    {
        var show = Show.Of("Id,Name,Photo\n1,Alex Morgan,a/anna.jpg\n2,Alex Morgan,\n3,Ben Shaw,");
        foreach (var e in show.Entries.ToList()) show.Cue(e.Id);
        show.Import(append: false, "Id,Name,Photo\n1,Alex Morgan,\n2,Alex Morgan,a/anna.jpg\n3,Ben Shaw,a/new.jpg");
        Assert.Equal(new[] { "'Alex Morgan, anna.jpg' is now 'Alex Morgan, no photo' — cue 1", "'Alex Morgan, no photo' is now 'Alex Morgan, anna.jpg' — cue 2" }, show.Names);
    }

    /// <summary>The first number that is somebody else's is named with whoever has it now, for a deck's line may go by it; one that is the same person's is not.</summary>
    [Theory]
    [InlineData("1,Ben Lee,Guest\n2,Sam Patel,Host", " — id-1 is now 'Ben Lee, Guest'")]
    [InlineData("1,Zoe Hart,Producer\n2,New Guy,\n3,Sam Patel,Host", " — id-2 is now 'New Guy'")]
    [InlineData("1,Zoe Hart,Chair\n2,Sam Patel,Host", null)]
    public void TheFirstNumberThatIsSomebodyElsesIsNamed(string sheet, string? said)
    {
        var words = Show.Of("Id,Name,Role\n1,Zoe Hart,Producer\n2,Sam Patel,Host").Import(append: false, "Id,Name,Role\n" + sheet);
        if (said is null) Assert.DoesNotContain("id-", words, StringComparison.Ordinal);
        else Assert.Contains(said, words, StringComparison.Ordinal);
    }

    /// <summary>
    /// A line a deck holds of one of two of a name carries the desk's id, and the next event's sheet gives the same numbers to other
    /// people: everybody such a line would put somebody else on the air for is said, the first on the status line, all on the page.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WhoADecksKeyShowsNowIsSaid(bool append)
    {
        const string was = "Id,Name,Role\n1,Zoe Hart,\n2,Ana Cole,Chair\n3,Ana Cole,Guest\n4,Kim Lee,CEO\n5,Kim Lee,Host", now = "Id,Name,Role\n1,Tom Baker,\n2,Ivy Reid,\n3,Raj Patel,\n4,Una Shaw,\n5,Ben Morgan,";
        // an empty cell of a sheet that is added to keeps what the person had
        string Of(string name, string role) => $"'{name}{(append ? ", " + role : "")}'";
        var all = new[] { $"'Ana Cole, Chair' is now {Of("Ivy Reid", "Chair")}", $"'Ana Cole, Guest' is now {Of("Raj Patel", "Guest")}", $"'Kim Lee, CEO' is now {Of("Una Shaw", "CEO")}", $"'Kim Lee, Host' is now {Of("Ben Morgan", "Host")}" };
        var show = Show.Of(was);
        var keys = show.State.LowerThirds.Words();
        Assert.Equal(("Zoe Hart", show.Entries[1].Id), (keys[0], keys[1]));
        var words = show.Import(append, now);
        Assert.StartsWith($"names on a deck's keys: 4 changed — {string.Join(", ", all.Take(3))} and 1 more — 5 entries from 5 rows: ", words, StringComparison.Ordinal);
        Assert.Contains(" — 5 names changed, no cue names them — id-1 is now 'Tom Baker'", words, StringComparison.Ordinal);
        Assert.Equal(all.Select(s => s + " — on a deck's key"), show.Names);
        Assert.Equal("Ivy Reid", show.State.LowerThirds.FindEntry(keys[1])!.Name);

        // read again it moves nobody, and says nothing
        Assert.StartsWith("5 entries", show.Import(append, now), StringComparison.Ordinal);
        Assert.Empty(show.Names);

        // whoever a cue shows is said with the cue and not twice; the one left is said behind them
        show = Show.Of(was);
        foreach (var i in new[] { 1, 2, 3 }) show.Cue(show.Entries[i].Id);
        words = show.Import(append, now);
        Assert.StartsWith("names in the cues: 3 changed — 'Ana Cole' is now 'Ivy Reid', 'Ana Cole' is now 'Raj Patel', 'Kim Lee' is now 'Una Shaw' — " + all[3] + " on a deck's key — 5 entries", words, StringComparison.Ordinal);
        Assert.Equal(4, show.Names.Count);

        // the same people under the same numbers, in another order and with a new role for one: nobody has another name
        show = Show.Of(was);
        Assert.DoesNotContain("deck's key", show.Import(append, "Id,Name,Role\n5,Kim Lee,Host\n4,kim lee ,CEO\n3,Ana Cole,Guest\n2,Ana Cole,Chair\n1,Zoe Hart,Producer"), StringComparison.Ordinal);
    }

    /// <summary>
    /// Whoever stood in the list beside somebody who left it is not them, though a later sheet gives them the name, the role and the
    /// company of the one who left: the cue goes on waiting, and the right sheet still brings it back.
    /// </summary>
    [Fact]
    public void WhoStoodBesideThemIsNotThemLater()
    {
        const string head = "Id,Name,Role,Photo\n", both = head + "1,Kim Lee,CEO,a.jpg\n2,Kim Lee,Chair,b.jpg";
        var show = Show.Of(both);
        var (ceo, chair) = (show.Cue(show.Entries[0].Id), show.Cue(show.Entries[1].Id));
        show.Import(append: false, head + "2,Kim Lee,Chair,b.jpg");
        var words = show.Import(append: false, head + "2,Kim Lee,CEO,b.jpg");
        Assert.StartsWith("names in the cues: 1 still to be picked — ", words, StringComparison.Ordinal);
        Assert.Null(show.State.LowerThirds.FindEntry(ceo.Actions[0].Value));
        Assert.Equal(1, show.Broken());

        // the same after the show was saved and opened, and after another sheet that loses somebody else
        var opened = JsonUtil.Deserialize<ShowState>(JsonUtil.Serialize(show.State))!;
        Assert.Null(opened.LowerThirds.FindEntry(ceo.Actions[0].Value));
        show.Import(append: false, head + "2,Kim Lee,CEO,b.jpg\n7,Ann New,Host,");
        show.Import(append: false, head + "2,Kim Lee,CEO,b.jpg");
        Assert.Null(show.State.LowerThirds.FindEntry(ceo.Actions[0].Value));

        // the one who stayed has her own role again, and is one of two of the name again: she is said, and the other is back
        Assert.StartsWith("names in the cues: 1 changed, 1 back — 'Kim Lee, CEO' is now 'Kim Lee, Chair' — ", show.Import(append: false, both), StringComparison.Ordinal);
        Assert.Equal(new[] { "a.jpg", "b.jpg" }, new[] { ceo, chair }.Select(c => show.State.LowerThirds.FindEntry(c.Actions[0].Value)!.Photo));
        Assert.Equal(["'Kim Lee, CEO' is now 'Kim Lee, Chair' — cue 2"], show.Names);
    }

    /// <summary>
    /// A namesake who left the list too and comes back under their own number with the other's role is still that namesake: her number stood beside
    /// the lost one's. With and without a sheet between that has her alone, and with a cue of hers.
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ANamesakeWhoComesBackUnderHerNumberIsNotThem(bool stays, bool hers)
    {
        const string head = "Id,Name,Role\n", all = head + "1,Kim Lee,CEO\n2,Kim Lee,Chair\n3,Zoe Hart,Host";
        var show = Show.Of(all);
        var cues = show.Entries.Take(hers ? 2 : 1).Select(e => show.Cue(e.Id)).ToList();
        if (stays) show.Import(append: false, head + "2,Kim Lee,Chair\n3,Zoe Hart,Host");
        show.Import(append: false, head + "3,Zoe Hart,Host");
        var words = show.Import(append: false, head + "2,Kim Lee,CEO\n3,Zoe Hart,Host");
        Assert.StartsWith($"names in the cues: {cues.Count} still to be picked — ", words, StringComparison.Ordinal);
        Assert.All(cues, c => Assert.Null(show.State.LowerThirds.FindEntry(c.Actions[0].Value)));

        // the show saved and opened knows it too, and the right sheet brings each back
        var opened = JsonUtil.Deserialize<ShowState>(JsonUtil.Serialize(show.State))!;
        Assert.Null(opened.LowerThirds.FindEntry(cues[0].Actions[0].Value));
        show.Import(append: false, all);
        Assert.Equal(cues.Select((_, i) => i == 0 ? "1" : "2"), cues.Select(c => show.State.LowerThirds.FindEntry(c.Actions[0].Value)!.SheetId));
    }

    /// <summary>While the number somebody had in the sheet is another's, whoever comes with their words may be a namesake: the cue goes on waiting.</summary>
    [Fact]
    public void WhoseNumberIsAnothersNowStaysToBePicked()
    {
        const string head = "Id,Name,Role\n";
        var show = Show.Of(head + "1,Kim Lee,CEO\n2,Ben Shaw,Host");
        var cue = show.Cue(show.Entries[0].Id);
        show.Import(append: false, head + "9,Ann New,Host");
        Assert.StartsWith("names in the cues: 1 still to be picked — ", show.Import(append: false, head + "1,Zoe Hart,Producer\n5,Kim Lee,CEO"), StringComparison.Ordinal);
        Assert.Null(show.State.LowerThirds.FindEntry(cue.Actions[0].Value));

        // the number is nobody's again: another number for them alone is no doubt
        Assert.StartsWith("names in the cues: 1 back — ", show.Import(append: false, head + "5,Kim Lee,CEO"), StringComparison.Ordinal);
        Assert.Equal("5", show.State.LowerThirds.FindEntry(cue.Actions[0].Value)!.SheetId);
    }

    /// <summary>Whoever comes back with another picture may be a namesake with the same words: both pictures are said. The same picture in another folder is the same.</summary>
    [Fact]
    public void WhoComesBackWithAnotherPictureIsSaid()
    {
        const string head = "Id,Name,Role,Photo\n", wrong = head + "9,Ann New,Host,";
        foreach (var (photo, said) in new[] { ("a/kim.jpg", ""), ("b/KIM.jpg", ""), ("a/other.jpg", "other.jpg"), ("", "no photo") })
        {
            var show = Show.Of(head + "1,Kim Lee,CEO,a/kim.jpg");
            var cue = show.Cue(show.Entries[0].Id);
            show.Import(append: false, wrong);
            var words = show.Import(append: false, head + "1,Kim Lee,CEO," + photo);
            Assert.Equal(photo, show.State.LowerThirds.FindEntry(cue.Actions[0].Value)!.Photo);
            var line = $"'Kim Lee, CEO, kim.jpg' is now 'Kim Lee, CEO, {said}'";
            Assert.StartsWith(said.Length == 0 ? "names in the cues: 1 back — 1 entry" : $"names in the cues: 1 changed, 1 back — {line} — 1 entry", words, StringComparison.Ordinal);
            Assert.Equal(said.Length == 0 ? [] : [line + " — cue 1"], show.Names);
        }
    }

    private static (string Name, string Id) Shown(Show show, RunCueConfig cue)
    {
        var person = show.State.LowerThirds.FindEntry(cue.Actions[0].Value);
        Assert.NotNull(person);
        return (person.Name, person.Id);
    }

    private sealed class Show
    {
        private readonly LowerThirdDesigner _designer;
        private readonly LowerThirdDesign _design;

        /// <param name="people">Each "id:name", nothing before the colon for nobody's.</param>
        public Show(params string[] people)
        {
            State = SettingsStore.Fresh();
            _designer = new LowerThirdDesigner(State.LowerThirds);
            _design = _designer.New("Clean");
            foreach (var p in people) Entries.Add(new LowerThirdEntry { SheetId = p.Split(':')[0], Name = p.Split(':')[1] });
        }

        /// <summary>A show whose people are this sheet's.</summary>
        public static Show Of(string csv)
        {
            var show = new Show();
            show.Import(append: false, csv);
            return show;
        }

        public ShowState State { get; }

        public IList<LowerThirdEntry> Entries => State.LowerThirds.Entries;

        public IReadOnlyList<string> Names { get; private set; } = [];

        public LowerThirdDesigner.PeopleImport Read(bool append, string csv)
        {
            using var dir = TempRun.Folder("patterns-person-id-");
            var path = Path.Combine(dir.Path, "people.csv");
            File.WriteAllText(path, csv, Encoding.UTF8);
            return _designer.ImportPeople(path, append, State.Stacks, State.Interactive.Devices);
        }

        public string Import(bool append, string csv)
        {
            var import = Read(append, csv);
            Assert.True(import.Ok, import.Words);
            Names = import.Names;
            return import.Words;
        }

        public RunCueConfig Cue(string person)
        {
            var cue = new RunCueConfig { Name = "On", Number = (CueStacks.Caller(State).Cues.Count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) };
            cue.Actions.Add(new CueActionConfig { Kind = ShowActionKind.LowerThirdShow, Target = _design.Id, Value = person });
            CueStacks.Caller(State).Cues.Add(cue);
            return cue;
        }

        public int Broken() => CueValidator.Validate(State, CueStacks.Caller(State), new CueValidationContext { FileExists = _ => true }).BrokenCount;
    }
}
