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
        Assert.EndsWith(" — 1 more name changed, no cue names it", words, StringComparison.Ordinal);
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
        Assert.Empty(show.Names);

        // a sheet without ids folds two rows of one name into one person, as it always did, and says nothing of it
        var plain = new Show();
        Assert.EndsWith("(people.csv)", plain.Import(append, "Name,Role\nAlex Morgan,Chair\nalex morgan,Guest"), StringComparison.Ordinal);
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
                foreach (var cue in i == 0 ? new[] { cues[i].Cue, typed } : new[] { cues[i].Cue })
                {
                    var person = show.State.LowerThirds.FindEntry(cue.Actions[0].Value);
                    Assert.Equal(expected[i] == "-" ? null : expected[i], person?.Role, ignoreCase: true);
                    if (person is not null) Assert.Equal(cues[i].Was, person.Id);
                }
            }
            Assert.Equal(expected.Count(e => e == "-"), show.Names.Count(n => n.StartsWith("pick 'Alex Morgan' again", StringComparison.Ordinal)));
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
        Assert.Equal("PERSON Alex Morgan (pick again)", pads.Triggers[0].Command);
        Assert.Null(show.State.LowerThirds.FindEntry("Alex Morgan (pick again)"));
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
