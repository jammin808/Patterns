using System.Text;
using Patterns.Core.LowerThirds;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Patterns.Tests;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>A name that lost letters and the same name spelt whole: when the two are one person to an import and to the cues, and every doubt that makes them nobody.</summary>
public class NameFitTests
{
    [Theory]
    // One question mark for each letter lost; case as the match by name reads it; a real question mark's look is no matter.
    [InlineData("Dvo?ák", "Dvořák")]
    [InlineData("DVO?ÁK", "Dvořák")]
    [InlineData(" Dvo?ák ", "Dvořák")]
    [InlineData("?ukasz Go??biowski", "Łukasz Gołębiowski")]
    [InlineData("Luka Modri?", "Luka Modrić")]
    [InlineData("Nguy?n Th? Hà", "Nguyễn Thị Hà")]
    [InlineData("Se?n O?Brien", "Seán O’Brien")]
    // An accent apart from its letter leaves the letter and one mark; an accent of two may keep one.
    [InlineData("Dvor?a?k", "Dvořák")]
    [InlineData("Nguyê?n", "Nguyễn")]
    [InlineData("Dvo?ák", "Dvor\u030Ca\u0301k")]
    // The replacement character: once for each bad byte, or once for a run of them.
    [InlineData("M\uFFFDller", "Müller")]
    [InlineData("M\uFFFD\uFFFDller", "Müller")]
    [InlineData("Go\uFFFDbiowski", "Gołębiowski")]
    // Question marks by the byte of UTF-8, and two for a letter outside the first plane.
    [InlineData("Dvo??ák", "Dvořák")]
    [InlineData("Anna 野??", "Anna 野\U00020BB7")]
    // A Hangul syllable is one letter, however the sheet codes it; its parts, each lost, are as many marks.
    [InlineData("박지?", "박지훈")]
    [InlineData("박지?", "\u1107\u1161\u11A8\u110C\u1175\u1112\u116E\u11AB")]
    [InlineData("박지???", "박지훈")]
    // A word ends at a stop or a hyphen, and one that keeps a letter still speaks for itself.
    [InlineData("Dr.M?ller", "Dr.Müller")]
    [InlineData("Hans-J?rgen", "Hans-Jürgen")]
    public void ANameWithItsLettersBackFits(string was, string now) => Assert.True(Fits(was, now));

    [Theory]
    [InlineData("A?na", "Anna")]                                                       // a plain letter is lost by no code page
    [InlineData("Dvo?ák", "Dvorák")]
    [InlineData("Dvo?ák", "Dvořčík")]                                                  // what is left differs
    [InlineData("Dvo?ák", "Dvoák")]                                                    // a mark stands for a letter at least
    [InlineData("Dvo?ák", "Dvořák Petr")]
    [InlineData("Dvo?ák", "Dvo?ák")]                                                   // not mended
    [InlineData("Jan?Novák", "Jan Novák")]                                             // nor is a space a letter
    [InlineData("Jan?Novák", "Jan\u00A0Novák")]
    [InlineData("Go?biowski", "Gołębiowski")]                                          // one question mark is one letter
    [InlineData("M????????ller", "Müller")]
    [InlineData("Agent ??7", "Agent 007")]
    [InlineData("Why?", "Why…")]
    [InlineData("박지?", "박진")]                                                          // a Hangul syllable that is left is left whole
    [InlineData("박지\uFFFD", "박진")]
    public void ANameThatIsAnotherOneDoesNot(string was, string now) => Assert.False(Fits(was, now));

    [Fact]
    public void ALongTextIsNoNameAndIsMatchedToNobody()
    {
        Assert.True(Fits("?" + new string('a', NameFit.LongestName - 1), "ł" + new string('a', NameFit.LongestName - 1)));
        Assert.False(Fits("?" + new string('a', NameFit.LongestName), "ł" + new string('a', NameFit.LongestName)));
        Assert.False(Fits("", "č"));
        Assert.False(Fits("D\uD800k", "Dk"));                                          // half a surrogate pair is a mark, and does not throw
        Assert.False(Fits("Dvo?ák", "Dvo\uD800ák"));
        Assert.False(Fits("Dvo?ák", "Dvoř\uFFFEák"));                                     // nor does a number that is no character
        Assert.True(Fits("Dvo\uFFFEák", "Dvořák"));
        Assert.False(Fits("Dvo?ák", "Dvo\uFFFFák"));
        Assert.False(Fits("Dvo?ák", "Dvo\uFDD0ák"));
    }

    /// <summary>A word with nothing left of it proves nothing: the role or the company has to agree, and neither to disagree.</summary>
    [Theory]
    [InlineData("????? ????", "محمود علاء", "CEO", "Acme", "ceo", "Acme", true)]
    [InlineData("????? ????", "محمود علاء", "CEO", "", "CEO", "Acme", true)]
    [InlineData("??", "王明", "", "Acme", "Chair", "Acme", true)]
    [InlineData("Dr. ??", "Dr. 王明", "CEO", "", "CEO", "", true)]
    [InlineData("??", "王明", "", "", "", "", false)]
    [InlineData("??", "王明", "CEO", "", "Chair", "", false)]
    [InlineData("??", "王明", "CEO", "Acme", "CEO", "Globex", false)]
    [InlineData("??", "王明", "Chair", "Acme", "CEO", "Acme", false)]
    [InlineData("??", "王明", "Dire??o", "", "Dire??o", "", false)]                      // a role that lost letters itself says nothing
    [InlineData("Dr. ??", "Dr. 王明", "", "", "", "", false)]                             // a title is anybody's
    [InlineData("Dr.??", "Dr.王明", "", "", "", "", false)]                              // with a space behind it or without
    [InlineData("Dr.??", "Dr.王明", "CEO", "", "CEO", "", true)]
    [InlineData("Prof.??", "Prof.王明", "", "", "", "", false)]
    [InlineData("Al-????", "Al-محمد", "", "", "", "", false)]
    [InlineData("??(Acme)", "王明(Acme)", "", "", "", "", false)]
    [InlineData("??", "王小明", "CEO", "Acme", "CEO", "Acme", false)]                     // two marks are not three letters
    [InlineData("? ?", "王明", "CEO", "Acme", "CEO", "Acme", false)]
    public void ANameLostWholeNeedsSomethingElseThatAgrees(string was, string now, string wasRole, string wasCompany, string nowRole, string nowCompany, bool fits)
        => Assert.Equal(fits, NameFit.Fits(Person(was, wasRole, wasCompany), Person(now, nowRole, nowCompany)));

    [Fact]
    public void OnePersonIsMatchedToOneAndADoubtToNobody()
    {
        // Two in the sheet could be him; two here could be her; one is somebody else's already.
        Assert.Equal("- J?n", Between(new[] { "J?n" }, "Ján", "Jōn"));
        Assert.Equal("- Dvo?á?, Dvořá?", Between(new[] { "Dvo?á?", "Dvořá?" }, "Dvořáč", "Ek"));
        Assert.Equal("Nov?k > Novák", Between(new[] { "Nov?k" }, "Novák", "NOVÁK"));     // one name twice in the sheet is one person
        Assert.Equal("- J?n", Between(new[] { "J?n", "Ján" }, "Ján", "Jōn"));             // Ján may be whom the marks meant all along
        Assert.Equal("- J?n", Between(new[] { "J?n", "Ján" }, "Jōn"));
        Assert.Equal("- Go?biowski", Between(new[] { "Go?biowski" }, "Gołębiowski", "Gołbiowski"));  // a count that could be off is a doubt still
        // Whoever is in both by name is no question, marks and all.
        Assert.Equal("", Between(new[] { "Dvo?ák" }, "dvo?ák", "Dvořák"));
        Assert.Equal("Dvo?ák > Dvořák; Modri? > Modrić", Between(new[] { "Dvo?ák", "Anna", "Modri?" }, "Modrić", "Anna", "Dvořák"));
        // A question that left the sheet lost no letters and is not spoken of.
        Assert.Equal("- D?rer", Between(new[] { "Any questions?", "D?rer" }, "Anna"));

        // Names lost whole, told apart by the company each has; two at one company are not.
        var was = new[] { Person("??", "", "Acme"), Person("??", "", "Globex") };
        var now = new[] { Person("李明", "", "Globex"), Person("王芳", "", "Acme") };
        Assert.Equal(new[] { ("Acme", "王芳"), ("Globex", "李明") }, NameFit.Between(was, now).Mended.Select(m => (m.Was.Company, m.Now.Name)));
        Assert.DoesNotContain(NameFit.Between(was, now.Append(Person("张伟", "", "Acme")).ToList()).Mended, m => m.Was.Company == "Acme");
    }

    /// <summary>A code page loses more than letters. A name holding such a thing is not surely the one the marks stand for, and it is enough that nobody else surely is.</summary>
    [Theory]
    [InlineData("?????", "山田\u3000太郎", "長谷川健太")]
    [InlineData("???????", "ジョン\u30FBスミス", "ブリトニースピ")]
    [InlineData("??? ???", "ד\u05F4ר כהן", "דוד לוי")]
    [InlineData("?????", "\u200Fمحمد", "سليمى")]
    [InlineData("????", "王\u2011小明", "李小明华")]
    [InlineData("M?ller", "M\uFFFDller", "Möller")]                                       // the sheet torn once more, another way
    [InlineData("M?ller", "M??ller", "Möller")]
    public void ANameWhoseMarksMayBeMoreThanLettersIsNotSomebodyElses(string was, string himself, string another)
    {
        var old = Person(was, "Speaker");
        Assert.Equal(another, Assert.Single(NameFit.Between([old], [Person(another, "Speaker")]).Mended).Now.Name);
        foreach (var now in new[] { new[] { himself, another }, new[] { another, himself } })
        {
            var (mended, unplaced) = NameFit.Between([old], now.Select(n => Person(n, "Speaker")).ToList());
            Assert.Empty(mended);
            Assert.Same(old, Assert.Single(unplaced));
        }
    }

    /// <summary>A role the sheet leaves empty says nothing, and is no evidence that it is not him.</summary>
    [Fact]
    public void SomebodyWhoseRoleIsNotSaidIsADoubtStill()
    {
        var old = Person("??", "CEO");
        Assert.Empty(NameFit.Between([old], [Person("王明"), Person("李华", "CEO")]).Mended);
        Assert.Equal("李华", Assert.Single(NameFit.Between([old], [Person("王明", "Chair"), Person("李华", "CEO")]).Mended).Now.Name);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACueNeverTakesTheOneNameThatFitsWhenTheTrueOneIsInTheSheetToo(bool append)
    {
        var show = new Show();
        show.Import(false, "Name,Company\n?????,Sony\n");
        var id = show.Entries[0].Id;
        var cue = show.Cue(id);
        var words = show.Import(append, "Name,Company\n山田\u3000太郎,Sony\n長谷川健太,Sony\n");
        Assert.EndsWith(" — pick '?????' again in the cues: letters were lost and no one name in the sheet surely fits", words, StringComparison.Ordinal);
        Assert.DoesNotContain("mended", words, StringComparison.Ordinal);
        Assert.Equal(id, cue.Actions[0].Value);
        Assert.DoesNotContain(show.Entries, e => e.Id == id && e.Name != "?????");
    }

    /// <summary>The import runs on the desk's own thread: a sheet of a thousand lost names takes each name apart once, and reads a pair without taking anything apart again.</summary>
    [Fact]
    public void AThousandLostNamesAreReadAtOnce()
    {
        var whole = Enumerable.Range(0, 1000).Select(i => i % 2 == 0
            ? Person("王" + (char)(0x4E00 + i), "Speaker", "Acme")
            : Person($"Petr{i} Dvořák", "Speaker", "Acme")).ToList();
        var torn = whole.Select(e => Person(string.Concat(e.Name.Select(c => c is > '\u00FF' ? '?' : c)), e.Role, e.Company)).ToList();
        var mends = NameFit.Between(torn, whole);
        Assert.Equal((500, 500), (mends.Mended.Count, mends.Unplaced.Count));
        Assert.All(mends.Mended, m => Assert.Equal(m.Was.Name, m.Now.Name.Replace('ř', '?')));
        var bytes = ThreadBytes.Allocating(() => NameFit.Between(torn, whole));
        Assert.True(bytes < 8_000_000, $"{bytes:N0} bytes for 1,000 names against 1,000");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AMendedSheetKeepsTheCuesOfWhoeverItSpellsWhole(bool append)
    {
        var show = new Show();
        show.Import(false, "Name,Role,Company\nDvo?ák,Dire??o,Acme\nAnna Berg,Chair,\n");
        var (id, anna) = (show.Entries[0].Id, show.Entries[1].Id);
        var (byId, byName, annaOn) = (show.Cue(id), show.Cue(" dvo?ák "), show.Cue(anna));

        var words = show.Import(append, "Name,Role,Company\nAnna Berg,Chair,\nDvořák,Direção,Acme\n");
        Assert.Contains(" — 1 name mended, its cues kept", words, StringComparison.Ordinal);
        Assert.DoesNotContain("again", words, StringComparison.Ordinal);
        Assert.Equal(2, show.Entries.Count);
        var whole = Assert.Single(show.Entries, e => e.Id == id);
        Assert.Equal(("Dvořák", "Direção", "Acme"), (whole.Name, whole.Role, whole.Company));
        Assert.Equal((id, id, anna), (byId.Actions[0].Value, byName.Actions[0].Value, annaOn.Actions[0].Value));
        Assert.Equal(0, show.Broken());
        Assert.EndsWith("— Dvořák", CueSummary.DescribeAction(show.State, byName.Actions[0]), StringComparison.Ordinal);

        // The same sheet once more: nothing is left to mend, and nothing is said of it.
        Assert.DoesNotContain("mended", show.Import(append, "Name,Role,Company\nAnna Berg,Chair,\nDvořák,Direção,Acme\n"), StringComparison.Ordinal);
        Assert.Equal(id, Assert.Single(show.Entries, e => e.Name == "Dvořák").Id);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WhoeverACuePicksAndTheSheetDoesNotSurelyHaveIsToBePickedAgain(bool append)
    {
        var show = new Show();
        show.Import(false, "Name\nJ?n\nK?rt\nAnna\n");
        var jan = show.Entries[0].Id;
        var cue = show.Cue(jan);
        var words = show.Import(append, "Name\nJán\nJōn\nAnna\n");
        Assert.EndsWith(" — pick 'J?n' again in the cues: letters were lost and no one name in the sheet surely fits", words, StringComparison.Ordinal);   // no cue picks K?rt
        Assert.DoesNotContain("mended", words, StringComparison.Ordinal);
        Assert.DoesNotContain(show.Entries, e => e.Id == jan && e.Name != "J?n");
        Assert.Equal(jan, cue.Actions[0].Value);
        Assert.Equal(append ? 0 : 1, show.Broken());
    }

    [Fact]
    public void TheNamesToPickAgainAreCountedPastTheFirstAndAPlaceInTheListIsNobodys()
    {
        var show = new Show();
        show.Import(false, "Name\n?b\n?c\n?d\n?e\n?f\n?g\nDvo?ák\nModri?\n");
        foreach (var e in show.Entries.Take(5)) show.Cue(e.Id);
        var sixth = show.Cue("6");
        var words = show.Import(false, "Name\nDvořák\nModrić\n");
        Assert.EndsWith(" — 2 names mended, their cues kept — pick '?b', '?c', '?d' and 2 more again in the cues: letters were lost and no one name in the sheet surely fits", words, StringComparison.Ordinal);
        Assert.Equal("6", sixth.Actions[0].Value);

        // A file with nobody in it changes nothing and says nothing of anybody.
        Assert.DoesNotContain("again", show.Import(false, "Role\nChair\n"), StringComparison.Ordinal);
    }

    /// <summary>A design filled before the mend still reads the old name on the screen: the line says so, and what puts the mended person there.</summary>
    [Fact]
    public void ADesignFilledBeforeTheMendIsSaidToHoldTheOldName()
    {
        var show = new Show();
        show.Import(false, "Name,Role\nDvo?ák,Dire??o\n");
        LowerThirdsConfig.Fill(show.Design, show.Entries[0]);
        show.Import(false, "Name,Role\nDvořák,Direção\n");
        Assert.Equal("Dvo?ák", show.Design.PersonName);                                  // an import moves no picture
        const string held = " lost letters before it reached this desk. It is in 'Clean', not in the library: type it again there, or select it and USE Dvořák again";
        Assert.Equal(new[] { "Name 'Dvo?ák'" + held, "Role 'Dire??o'" + held }, show.Findings());
        LowerThirdsConfig.Fill(show.Design, show.Entries[0]);
        Assert.Empty(show.Findings());

        // Nobody in the library has the name: no sheet mends it.
        show.Design.PersonName = "K?rt";
        const string typed = " lost letters before it reached this desk. It is in 'Clean': type it again there";
        Assert.Equal("Name 'K?rt'" + typed, Assert.Single(show.Findings()));
        var name = show.Design.Elements.Single(e => e.TextKind == LowerThirdTextKind.Name);
        Assert.Equal("Name 'K?rt'" + typed, NameChecks.OfElement(show.Design, name, show.State.Brand, _ => Good, show.Entries));
        show.Design.PersonName = "Dvořák";
        show.Design.Company = "";
        show.State.Brand.CompanyName = "Dire??o Ltd";
        var company = show.Design.Elements.FirstOrDefault(e => e.TextKind == LowerThirdTextKind.Company);
        if (company is null)
        {
            company = new LowerThirdElement { Kind = LowerThirdElementKind.Text, TextKind = LowerThirdTextKind.Company };
            show.Design.Elements.Add(company);
        }
        const string brands = "Company 'Dire??o Ltd' lost letters before it reached this desk. It is the brand kit's company: type it again there";
        Assert.Equal(brands, Assert.Single(show.Findings()));
        Assert.Equal(brands, NameChecks.OfElement(show.Design, company, show.State.Brand, _ => Good, show.Entries));
    }

    private static readonly TextVerdict Good = new("", false, true, 0);

    private static bool Fits(string was, string now) => NameFit.Fits(Person(was), Person(now));

    private static LowerThirdEntry Person(string name, string role = "", string company = "") => new() { Name = name, Role = role, Company = company };

    private static string Between(string[] was, params string[] now)
    {
        var (mended, unplaced) = NameFit.Between(was.Select(n => Person(n)).ToList(), now.Select(n => Person(n)).ToList());
        var pairs = string.Join("; ", mended.Select(m => $"{m.Was.Name} > {m.Now.Name}"));
        return unplaced.Count == 0 ? pairs : $"{pairs}- {string.Join(", ", unplaced.Select(e => e.Name))}";
    }

    private sealed class Show
    {
        private readonly LowerThirdDesigner _designer;

        public Show()
        {
            State = SettingsStore.Fresh();
            _designer = new LowerThirdDesigner(State.LowerThirds);
            Design = _designer.New("Clean");
        }

        public ShowState State { get; }

        public LowerThirdDesign Design { get; }

        public IList<LowerThirdEntry> Entries => State.LowerThirds.Entries;

        public string Import(bool append, string csv)
        {
            using var dir = TempRun.Folder("patterns-namefit-");
            var path = Path.Combine(dir.Path, "people.csv");
            File.WriteAllText(path, csv, Encoding.UTF8);
            var import = _designer.ImportPeople(path, append, State.Stacks);
            Assert.True(import.Ok, import.Words);
            return import.Words;
        }

        public RunCueConfig Cue(string person)
        {
            var cue = new RunCueConfig { Name = "On" };
            cue.Actions.Add(new CueActionConfig { Kind = ShowActionKind.LowerThirdShow, Target = Design.Id, Value = person });
            CueStacks.Caller(State).Cues.Add(cue);
            return cue;
        }

        public int Broken() => CueValidator.Validate(State, CueStacks.Caller(State), new CueValidationContext { FileExists = _ => true }).BrokenCount;

        public string[] Findings()
            => NameChecks.Read(State, State, Design.Id, DateTime.UnixEpoch, _ => Good, () => false)!.Findings.Select(f => f.Words).ToArray();
    }
}
