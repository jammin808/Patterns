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
    [InlineData("??", "王明", "Directora Generala", "", "Directoră  Generală", "", true)]     // the same role, though an accent of it was lost
    [InlineData("Dr. ??", "Dr. 王明", "CEO", "", "CEO", "", true)]
    [InlineData("??", "王明", "", "", "", "", false)]
    [InlineData("??", "王明", "Member of the advisory board of the international federation for information processing and of the national academy and its institutes, treasurer", "",
        "Member of the advisory board of the international federation for information processing and of the national academy and its institutes, president", "", false)]      // the same as far as it is read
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

    /// <summary>A name that speaks for itself is still not his when the role or the company says it is somebody else, whatever the other says; one that is empty or torn says nothing.</summary>
    [Theory]
    [InlineData("Engineer", "", "Engineer", "", true)]
    [InlineData("Engineer", "Acme", " engineer ", "ACME", true)]
    [InlineData("", "", "Engineer", "Acme", true)]
    [InlineData("Engineer", "Acme", "", "", true)]
    [InlineData("Engineer", "", "", "Acme", true)]
    [InlineData("Dire??o", "Acme", "Direção", "Acme", true)]
    [InlineData("Direção", "", "Dire\uFFFDo", "", true)]
    [InlineData("Engineer", "", "Director", "", false)]
    [InlineData("", "Acme", "", "Globex", false)]
    [InlineData("Engineer", "Acme", "Director", "Globex", false)]
    [InlineData("Engineer", "Acme", "Director", "", false)]
    [InlineData("Engineer", "Acme", "Director", "Acme", false)]                          // a colleague of nearly his name, or he was promoted: the operator knows
    [InlineData("Speaker", "Acme", "Speaker", "Globex", false)]                          // half the sheet is "Speaker"
    [InlineData("Dire??o", "Acme", "Direção", "Globex", false)]
    [InlineData("Pr?sident", "", "Director", "", false)]                                 // the letters left of a torn one are evidence too
    [InlineData("Director", "", "Pr\uFFFDsident", "", false)]
    [InlineData("", "Universit?t Z?rich", "", "Acme", false)]
    [InlineData("", "Universit?t Z?rich", "", "Universität Münster", false)]
    [InlineData("Pr?sident", "", "President", "", true)]                                 // typed without its accent, or with a word more
    [InlineData("Pr?sident", "", "Präsident, CEO", "", true)]
    [InlineData("Direc?ao", "", "Direção", "", true)]                                    // the nearest letter where the page had one
    [InlineData("??", "", "Director", "", false)]
    [InlineData("Directoare Generala", "Acme", "Directoare Generală", "Acme", true)]     // a role may lose an accent and hold no mark
    [InlineData("Director - Sales", "", "Director – Sales", "", true)]
    [InlineData("Directoare Generala", "", "Director General", "", false)]
    [InlineData("Pr?sident du directoire et directeur scientifique de l'institut national de recherche en informatique et en automatique de la r?gion", "", "Director", "", false)]
    [InlineData("Pr?sident du directoire et directeur scientifique de l'institut national de recherche en informatique et en automatique de la r?gion", "",
        "Président du directoire et directeur scientifique de l'institut national de recherche en informatique et en automatique de la région", "", true)]
    [InlineData("\uFFFD du directoire et directeur scientifique de l'institut national de recherche en informatique et en automatique de la region", "",
        "ØÅÆ du directoire et directeur scientifique de l'institut national de recherche en informatique et en automatique de la region", "", true)]    // three letters to a mark: the whole one ends first
    public void ARoleOrACompanyThatSaysOtherwiseIsAnotherPersons(string wasRole, string wasCompany, string nowRole, string nowCompany, bool fits)
    {
        var (was, now) = (Person("M?ller", wasRole, wasCompany), Person("Möller", nowRole, nowCompany));
        Assert.Equal(fits, NameFit.Fits(was, now));
        Assert.Equal(fits ? now : null, NameFit.OneOf(was, [now]));
        var mends = NameFit.Between([was], [now]);
        Assert.Equal(fits ? (1, 0) : (0, 1), (mends.Mended.Count, mends.Unplaced.Count));
    }

    /// <summary>Whoever is refused for the role may be the one after all, so nobody else surely is: neither another in the sheet, nor another here.</summary>
    [Fact]
    public void AFitTheRoleRefusesIsADoubtAboutEverybodyElsesStill()
    {
        var old = Person("M?ller", "Engineer");
        LowerThirdEntry[] sheet = [Person("Müller", "Director"), Person("Möller", "Engineer")];      // Müller, promoted, and a newcomer in his old post
        foreach (var now in new[] { sheet, sheet.Reverse().ToArray() })
        {
            var mends = NameFit.Between([old], now);
            Assert.Empty(mends.Mended);
            Assert.Same(old, Assert.Single(mends.Unplaced));
            Assert.Null(NameFit.OneOf(old, now));
        }

        // Nor does it take a letter left: 김서연, a moderator now, and 이서연, who has her old post.
        LowerThirdEntry[] whole = [Person("김서연", "Moderator", "Acme"), Person("이서연", "Speaker", "Acme")];
        Assert.Empty(NameFit.Between([Person("???", "Speaker", "Acme")], whole).Mended);
        Assert.Equal("이서연", Assert.Single(NameFit.Between([Person("???", "Speaker", "Acme")], whole[1..]).Mended).Now.Name);

        LowerThirdEntry[] two = [old, Person("M??ller", "Director")];
        Assert.Empty(NameFit.Between(two, [Person("Möller", "Engineer")]).Mended);
        Assert.Equal(2, NameFit.Between(two, [Person("Möller", "Engineer")]).Unplaced.Count);
        Assert.Same(old, Assert.Single(NameFit.Between([old], [Person("Möller", "Engineer")]).Mended).Was);
    }

    /// <summary>One name on two rows is one person in the library, with what the last row says: no row of theirs may say otherwise, in whichever order they stand.</summary>
    [Theory]
    [InlineData("M?ller", "Möller")]
    [InlineData("??", "王明")]
    public void EveryRowOfANameIsHeard(string was, string now)
    {
        LowerThirdEntry[] rows = [Person(now, "Engineer"), Person(now, "Director"), Person("Anna")];
        Assert.Empty(NameFit.Between([Person(was, "Engineer")], rows).Mended);
        Assert.Empty(NameFit.Between([Person(was, "Engineer")], rows.Reverse().ToArray()).Mended);
        rows[1].Role = "";                                                               // and any row may be the one that agrees
        Assert.Single(NameFit.Between([Person(was, "Engineer")], rows).Mended);
        Assert.Single(NameFit.Between([Person(was, "Engineer")], rows.Reverse().ToArray()).Mended);

        LowerThirdEntry[] torn = [Person("M?ller", "Engineer"), Person("M?ller", "Director")];      // two people are as likely as one with two roles
        Assert.Single(NameFit.Between([Person("M?ller", "Engineer")], torn).Unplaced);
        Assert.Single(NameFit.Between([Person("M?ller", "Engineer")], torn.Reverse().ToArray()).Unplaced);
    }

    /// <summary>Müller has left the sheet and Möller has joined it: the one name that fits is another person's, and no cue takes them for him.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACueNeverTakesANewcomerWhoseRoleSaysOtherwise(bool append)
    {
        var show = new Show();
        show.Import(false, "Name,Role,Company\nM?ller,Engineer,Acme\nAnna,Chair,\n");
        var id = show.Entries[0].Id;
        var (byId, byName) = (show.Cue(id), show.Cue("M?ller"));
        var words = show.Import(append, "Name,Role,Company\nAnna,Chair,\nMöller,Director,Acme\n");
        Assert.StartsWith("pick 'M?ller' again in the cues: nobody in the sheet is surely them — 2 entries", words, StringComparison.Ordinal);
        Assert.DoesNotContain("is now", words, StringComparison.Ordinal);
        var nobody = append ? (id, "M?ller") : ("M?ller (pick again)", "M?ller (pick again)");
        Assert.Equal(nobody, (byId.Actions[0].Value, byName.Actions[0].Value));
        Assert.NotEqual(id, Assert.Single(show.Entries, e => e.Name == "Möller").Id);
        Assert.Equal(append ? 0 : 2, show.Broken());
    }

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

        // Names lost whole are not told apart by the company each has: people change theirs.
        var was = new[] { Person("??", "", "Acme"), Person("??", "", "Globex") };
        var now = new[] { Person("李明", "", "Globex"), Person("王芳", "", "Acme") };
        Assert.Empty(NameFit.Between(was, now).Mended);
        Assert.Equal(2, NameFit.Between(was, now).Unplaced.Count);
        Assert.Equal("王芳", Assert.Single(NameFit.Between(was[..1], now[1..]).Mended).Now.Name);
    }

    /// <summary>The true person is in the sheet, and the fit by the marks alone is somebody else: whatever way his name may have been torn, or be written now, he is a doubt, first in the sheet or last.</summary>
    [Theory]
    // Windows writes the nearest letter where a page has one, so a letter that is left may have lost its accent.
    [InlineData("Ionu? Patra?cu", "Ionuț Pătrașcu", "Ionuț Patrașcu")]
    [InlineData("Ana Patra?cu", "Ana Pătrașcu", "Ana Patrașcu")]
    [InlineData("Ayse ?en", "Ayşe Çen", "Ayse Çen")]
    [InlineData("Tom\uFFFD Capek", "Tomáš Čapek", "Tomáš Capek")]
    [InlineData("Lukasz Go??b", "Łukasz Gołąb", "Lukasz Gołąb")]
    [InlineData("?en Kaya", "Şen Kayă", "Çen Kaya")]
    // Written without the accent now, in one letter or in two.
    [InlineData("M?ller", "Muller", "Möller")]
    [InlineData("M?ller", "Mueller", "Möller")]
    [InlineData("Bj?rn Hansen", "Bjorn Hansen", "Björn Hansen")]
    // With a title or another word now, or without the one he had.
    [InlineData("M?ller", "Dr. Müller", "Möller")]
    [InlineData("M?ller", "Müller, MA", "Möller")]
    [InlineData("M?ller", "Müller-Lüdenscheidt", "Möller")]
    [InlineData("Dr. M?ller", "Müller", "Dr. Möller")]
    [InlineData("M?ller, MA", "Müller", "Möller, MA")]
    // A code page loses more than letters, and the sheet may be torn once more, another way.
    [InlineData("?????", "山田\u3000太郎", "長谷川健太")]
    [InlineData("???????", "ジョン\u30FBスミス", "ブリトニースピ")]
    [InlineData("??? ???", "ד\u05F4ר כהן", "דוד לוי")]
    [InlineData("?????", "\u200Fمحمد", "سليمى")]
    [InlineData("????", "王\u2011小明", "李小明华")]
    [InlineData("M?ller", "M\uFFFDller", "Möller")]                                       // the sheet torn once more, another way
    [InlineData("M?ller", "M??ller", "Möller")]
    [InlineData("M?ller", "Mu?ller", "Möller")]
    // Another space, hyphen or apostrophe than the old list had, or one more, or none.
    [InlineData("Hans M?ller", "Hans\u00A0Müller", "Hans Möller")]
    [InlineData("Hans M?ller", "Hans  Müller", "Hans Möller")]
    [InlineData("Hans\u00A0M?ller", "Hans Müller", "Hans\u00A0Möller")]
    [InlineData("Dr.M?ller", "Dr. Müller", "Dr.Möller")]
    [InlineData("Jean Ren? Dupont", "Jean-René Dupont", "Jean Renè Dupont")]
    [InlineData("Hans-J?rgen", "Hans\u2011Jürgen", "Hans-Jörgen")]
    [InlineData("Hans-J?rgen", "Hansjürgen", "Hans-Jörgen")]
    [InlineData("O'D?laigh", "O\u2019Dálaigh", "O'Dólaigh")]
    [InlineData("O?D?laigh", "O'Dálaigh", "O\u2019Dólaigh")]
    [InlineData("????", "山田 太郎", "鈴木一郎")]
    [InlineData("??", "王 明", "李华")]
    [InlineData("?? ??", "山田太郎", "鈴木 一郎")]
    [InlineData("????? ????", "محمود\u00A0علاء", "يوسفي كمال")]
    [InlineData("????? ????", "محمود  علاء", "يوسفي كمال")]
    // Typed plain, every letter is: also those that had kept their accent, and one of two that were lost.
    [InlineData("René M?ller", "Rene Muller", "René Möller")]
    [InlineData("Bj?rn Österberg", "Bjorn Osterberg", "Bjørn Österberg")]
    [InlineData("Zoë D?browska", "Zoe Dabrowska", "Zoë Dębrowska")]
    [InlineData("Jörg M?ller", "Joerg Mueller", "Jörg Möller")]
    [InlineData("Joerg M?ller", "Jörg Müller", "Joerg Möller")]
    [InlineData("J?n Weiß", "Jan Weiss", "Jōn Weiß")]
    [InlineData("Łukasz W?jcik", "Lukasz Wojcik", "Łukasz Wøjcik")]
    [InlineData("Go??b", "Golęb", "Gołąb")]
    // The nearest letter of a ligature.
    [InlineData("Agir ?en", "Ægir Çen", "Agir Şen")]
    // More letters than a name has: the piece of it that is read is his.
    [InlineData("Dr. Hans M?ller", "Dr. Hans Müller, professor emeritus of the university and of the academy, honorary president of the society and of its foundation, Zürich", "Dr. Hans Möller")]
    public void WhoeverTheNameCouldAlsoBeIsADoubt(string was, string himself, string another)
    {
        var old = Person(was, "Speaker");
        Assert.Equal(another, Assert.Single(NameFit.Between([old], [Person(another, "Speaker")]).Mended).Now.Name);
        foreach (var now in new[] { new[] { himself, another }, new[] { another, himself } })
        {
            var mends = NameFit.Between([old], now.Select(n => Person(n, "Speaker")).ToList());
            Assert.Empty(mends.Mended);
            Assert.Same(old, Assert.Single(mends.Unplaced));
        }
    }

    /// <summary>A doubt is not cast by whoever only shares a word that lost nothing.</summary>
    [Theory]
    [InlineData("Hans M?ller", "Hans Schmidt")]
    [InlineData("Hans M?ller", "Hans")]
    [InlineData("M?ller Hans", "Hans")]
    [InlineData("Dr. M?ller", "Dr. Köhler")]
    [InlineData("M?ller", "Mütherich")]
    [InlineData("M?ller", "Müllerová")]
    [InlineData("Hans M?ller", "Peter Müller")]
    public void WhoeverSharesAWordOnlyIsNone(string was, string another)
        => Assert.Equal(was.Replace('?', 'ö'), Assert.Single(NameFit.Between([Person(was)], [Person(was.Replace('?', 'ö')), Person(another)]).Mended).Now.Name);

    /// <summary>
    /// The same torn text in both lists is only what is left of two names. With another role or company beside it the cue picks
    /// nobody and the line says so, whether it picked by id or by name; with nothing that says otherwise it stands.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATornNameThatStayedTornIsNotTheSamePersonWhenTheRoleSaysOtherwise(bool append)
    {
        var show = new Show();
        show.Import(false, "Name,Role,Company\nM?ller,Engineer,Acme\nK?rt,Guest,\nAny questions?,Q and A,\n");
        var ids = show.Entries.Select(e => e.Id).ToArray();
        var cues = new[] { show.Cue(ids[0]), show.Cue("M?ller"), show.Cue(ids[1]), show.Cue(ids[2]) };
        var words = show.Import(append, "Name,Role,Company\nM?ller,Director,Acme\nK?rt,Guest,Globex\nAny questions?,The panel,\n");
        Assert.StartsWith("pick 'M?ller' again in the cues: nobody in the sheet is surely them — 3 entries", words, StringComparison.Ordinal);
        Assert.Equal(2, show.Broken());
        Assert.Equal(new[] { "M?ller (pick again)", "M?ller (pick again)", ids[1], ids[2] }, cues.Select(c => c.Actions[0].Value));
        Assert.EndsWith("— 'M?ller (pick again)' (not in the library)", CueSummary.DescribeAction(show.State, cues[0].Actions[0]), StringComparison.Ordinal);
        Assert.Equal(("M?ller", "Director"), (show.Entries[0].Name, show.Entries[0].Role));
        Assert.NotEqual(ids[0], show.Entries[0].Id);
        Assert.Equal(ids[1..], show.Entries.Skip(1).Select(e => e.Id));                              // a question lost no letters, and may have another line under it
    }

    /// <summary>A cue that has to be picked again stays so: whoever comes later under the same torn text is not taken for the person it was for, however the cue picked them.</summary>
    [Fact]
    public void ALaterImportNeverFillsACueThatWasToBePickedAgain()
    {
        var show = new Show();
        show.Import(false, "Name,Role,Company\nM?ller,Engineer,Acme\nAna Negru?,,\n");
        CueActionConfig[] cues = [show.Cue(show.Entries[0].Id).Actions[0], show.Cue("M?ller").Actions[0], show.Cue("ana negru?").Actions[0]];
        show.Import(false, "Name,Role,Company\nMöller,Director,Acme\n");
        Assert.Equal(new[] { "M?ller (pick again)", "M?ller (pick again)", "Ana Negru? (pick again)" }, cues.Select(a => a.Value));
        show.Import(false, "Name,Role,Company\nM?ller,Director,Acme\nAna Negru?,Director,Acme\n");
        Assert.All(cues, a => Assert.Null(show.State.LowerThirds.FindEntry(a.Value)));
        Assert.Equal(3, show.Broken());
    }

    /// <summary>A name with one mark at its end may be a question. In a list that replaces it the cue breaks all the same and the line says so; one added to keeps it.</summary>
    [Fact]
    public void WhoeverHoldsAMarkAndIsGoneIsSaidWhenTheCueBreaks()
    {
        foreach (var append in new[] { false, true })
        {
            var show = new Show();
            show.Import(false, "Name\nAna Negru?\n");
            show.Cue(show.Entries[0].Id);
            var words = show.Import(append, "Name\nAnna\n");
            Assert.Equal(append ? 0 : 1, show.Broken());
            Assert.Equal(!append, words.StartsWith("pick 'Ana Negru?' again in the cues: nobody in the sheet is surely them — ", StringComparison.Ordinal));
        }
    }

    /// <summary>A role the sheet leaves empty, or has changed, is no evidence that it is not him.</summary>
    [Fact]
    public void SomebodyWhoseRoleIsNotTheSameIsADoubtStill()
    {
        var old = Person("??", "CEO");
        Assert.Empty(NameFit.Between([old], [Person("王明"), Person("李华", "CEO")]).Mended);
        Assert.Empty(NameFit.Between([old], [Person("王明", "Chair"), Person("李华", "CEO")]).Mended);

        // Nothing is left of the name, so a short word, or one word of a longer name, says nothing: every sheet has some.
        Assert.Equal("李华", Assert.Single(NameFit.Between([old], [Person("Ana", "Chair"), Person("Ana 王明", "Chair"), Person("李华", "CEO")]).Mended).Now.Name);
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
        Assert.StartsWith("pick '?????' again in the cues: nobody in the sheet is surely them — 2 entries", words, StringComparison.Ordinal);
        Assert.DoesNotContain("mended", words, StringComparison.Ordinal);
        Assert.Equal(append ? id : "????? (pick again)", cue.Actions[0].Value);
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
        Assert.InRange(mends.Steps, 1, NameFit.MostSteps / 10);
    }

    /// <summary>A damaged file cannot hold the desk: the search stops at its bound and whoever was not read by then is in doubt, though he would have fitted.</summary>
    [Fact]
    public void AHostileListEndsAtTheBoundAndMendsNobodyMore()
    {
        var torn = Enumerable.Range(0, 300).Select(i => Person(string.Concat(Enumerable.Repeat("?ł", 56)) + "x" + (char)('a' + i % 26) + (char)('a' + i / 26))).Append(Person("Dvo?ák")).ToList();
        var whole = Enumerable.Range(0, 300).Select(i => Person(new string('ł', 112) + "y" + (char)('a' + i % 26) + (char)('a' + i / 26))).Append(Person("Dvořák")).ToList();
        var mends = NameFit.Between(torn, whole);
        Assert.InRange(mends.Steps, NameFit.MostSteps, NameFit.MostSteps + 100_000);
        Assert.Empty(mends.Mended);
        Assert.Equal(torn.Count, mends.Unplaced.Count);
        Assert.Equal("Dvořák", Assert.Single(NameFit.Between(torn[^1..], whole[^1..]).Mended).Now.Name);
    }

    /// <summary>Nor does a role that was not read by then pass for one that agrees: neither under the same torn name, nor on a row of the name that fits.</summary>
    [Fact]
    public void ARoleThatWasNotReadIsNoEvidenceForAnybody()
    {
        static string Role(int i, bool torn) => (torn ? string.Concat(Enumerable.Repeat("?ł", 56)) + "x" : new string('ł', 112) + "y") + (char)('a' + i % 26) + (char)('a' + i / 26);
        foreach (var rows in new[] { 10, 300 })
        {
            var was = Enumerable.Range(0, rows).Select(i => Person($"N?{i}n", Role(i, torn: true))).Append(Person("M?ller", "Pr?sident")).ToList();
            var now = Enumerable.Range(0, rows).Select(i => Person($"N?{i}n", Role(i, torn: false))).Append(Person("M?ller", "Director")).ToList();
            Assert.Contains(was[^1], NameFit.Between(was, now).Unplaced);
        }

        var old = Person("M?ller", string.Concat(Enumerable.Repeat("?ł", 28)) + "xa");
        var same = Person("Möller", new string('ł', 56) + "yb " + new string('ł', 56) + "xa");      // the same role, found late
        Assert.Single(NameFit.Between([old], [same]).Mended);
        var mends = NameFit.Between([old], [.. Enumerable.Repeat(same, 60_000), Person("Möller", "Director")]);
        Assert.InRange(mends.Steps, NameFit.MostSteps, NameFit.MostSteps + 100_000);
        Assert.Empty(mends.Mended);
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
        Assert.StartsWith("'Dvo?ák' is now 'Dvořák' in the cues — 2 entries", words, StringComparison.Ordinal);       // once, though two cues pick him
        Assert.Equal(2, show.Entries.Count);
        var whole = Assert.Single(show.Entries, e => e.Id == id);
        Assert.Equal(("Dvořák", "Direção", "Acme"), (whole.Name, whole.Role, whole.Company));
        Assert.Equal((id, id, anna), (byId.Actions[0].Value, byName.Actions[0].Value, annaOn.Actions[0].Value));
        Assert.Equal(0, show.Broken());
        Assert.EndsWith("— Dvořák", CueSummary.DescribeAction(show.State, byName.Actions[0]), StringComparison.Ordinal);

        // The same sheet once more: nothing is left to mend, and nothing is said of it.
        Assert.EndsWith("updated (people.csv)", show.Import(append, "Name,Role,Company\nAnna Berg,Chair,\nDvořák,Direção,Acme\n"), StringComparison.Ordinal);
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
        Assert.StartsWith("pick 'J?n' again in the cues: nobody in the sheet is surely them — 3 entries", words, StringComparison.Ordinal);   // no cue picks K?rt
        Assert.DoesNotContain("mended", words, StringComparison.Ordinal);
        Assert.DoesNotContain(show.Entries, e => e.Id == jan && e.Name != "J?n");
        Assert.Equal(append ? jan : "J?n (pick again)", cue.Actions[0].Value);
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
        Assert.StartsWith("names in the cues: 5 to pick again — pick '?b', '?c', '?d' and 2 more again: nobody in the sheet is surely them — 2 entries", words, StringComparison.Ordinal);
        Assert.EndsWith("(people.csv) — 2 names mended, no cue names them — a line by number shows somebody else from place 1 on", words, StringComparison.Ordinal);
        Assert.Equal("6", sixth.Actions[0].Value);

        // A file with nobody in it changes nothing and says nothing of anybody.
        Assert.DoesNotContain("again", show.Import(false, "Role\nChair\n"), StringComparison.Ordinal);
    }

    /// <summary>Only the operator can see that a name put into the cues is somebody else's, so each is said beside the one it had: three, then the number; whoever no cue names is a number.</summary>
    [Fact]
    public void TheNamesTheCuesNowShowAreSaidBesideTheOnesTheyHad()
    {
        const string Torn = "Name\n?mit\n?ukasz\nDvo?ák\nModri?\nM?ller\nSe?n\n", Whole = "Name\nÜmit\nŁukasz\nDvořák\nModrić\nMöller\nSeán\n";
        string After(params int[] picked)
        {
            var show = new Show();
            show.Import(false, Torn);
            foreach (var i in picked) show.Cue(show.Entries[i].Id);
            var words = show.Import(false, Whole);
            return words.Replace("6 entries from 6 rows: 6 added, 0 updated (people.csv)", "…", StringComparison.Ordinal);
        }

        Assert.Equal("… — 6 names mended, no cue names them", After());
        Assert.Equal("'M?ller' is now 'Möller' in the cues — … — 5 more names mended, no cue names them", After(4));
        Assert.Equal("names in the cues: 3 changed — '?mit' is now 'Ümit', '?ukasz' is now 'Łukasz', 'Modri?' is now 'Modrić' — … — 3 more names mended, no cue names them", After(3, 1, 0, 1));
        Assert.Equal("names in the cues: 5 changed — '?mit' is now 'Ümit', '?ukasz' is now 'Łukasz', 'Dvo?ák' is now 'Dvořák' and 2 more — … — 1 more name mended, no cue names it", After(0, 1, 2, 3, 4));
        Assert.Equal("names in the cues: 6 changed — '?mit' is now 'Ümit', '?ukasz' is now 'Łukasz', 'Dvo?ák' is now 'Dvořák' and 3 more — …", After(0, 1, 2, 3, 4, 5));

        var both = new Show();
        both.Import(false, "Name\nM?ller\nJ?n\n");
        foreach (var e in both.Entries) both.Cue(e.Id);
        Assert.StartsWith("names in the cues: 1 changed, 1 to pick again — 'M?ller' is now 'Möller' — pick 'J?n' again: nobody in the sheet is surely them — 1 entry", both.Import(false, "Name\nMöller\n"), StringComparison.Ordinal);

        // The line has room for three; every one of them is in the list the page keeps.
        both = new Show();
        both.Import(false, Torn + "J?n\n");
        foreach (var (e, i) in both.Entries.Select((e, i) => (e, i)).ToList()) both.Cue(e.Id).Number = $"{i + 1}";
        both.Cue("Dvo?ák").Number = "12.5";
        both.Import(false, Whole);
        Assert.Equal(new[]
        {
            "'?mit' is now 'Ümit' — cue 1", "'?ukasz' is now 'Łukasz' — cue 2", "'Dvo?ák' is now 'Dvořák' — cue 3, 12.5", "'Modri?' is now 'Modrić' — cue 4",
            "'M?ller' is now 'Möller' — cue 5", "'Se?n' is now 'Seán' — cue 6", "pick 'J?n' again — cue 7",
        }, both.Names);
        both.Import(false, Whole);
        Assert.Empty(both.Names);
    }

    /// <summary>Two right-to-left names side by side in one line change places, and a pair would then name the wrong two: each stands between marks of the line's own direction, and so does one to be picked again.</summary>
    [Fact]
    public void ARightToLeftNameIsHeldApartInTheLine()
    {
        var show = new Show();
        show.Import(false, "Name\nسل?ى\nע?ית\nمر?م\nد?ود\n");
        foreach (var e in show.Entries) show.Cue(e.Id);
        var words = show.Import(false, "Name\nسلمى\nעדית\n");
        Assert.StartsWith("names in the cues: 2 changed, 2 to pick again — '\u200Eسل?ى\u200E' is now '\u200Eسلمى\u200E', '\u200Eע?ית\u200E' is now '\u200Eעדית\u200E'"
            + " — pick '\u200Eمر?م\u200E', '\u200Eد?ود\u200E' again: nobody in the sheet is surely them — 2 entries", words, StringComparison.Ordinal);
        Assert.Equal(new[] { "سلمى", "עדית" }, show.Entries.Select(e => e.Name));                    // the codes are the line's, never the name's
    }

    [Theory]
    [InlineData("Dvo?ák", "'Dvo?ák'")]
    [InlineData("王明", "'王明'")]
    [InlineData("????", "'????'")]
    [InlineData("Dr. محمد", "'\u200EDr. محمد\u200E'")]
    [InlineData("محمد\u2069 \u2068Anna", "'\u200Eمحمد Anna\u200E'")]
    [InlineData("\u2067Anna", "'Anna'")]
    [InlineData("\u202EAnna", "'Anna'")]                                                       // a code of theirs would turn the line round them
    [InlineData("", "''")]
    public void ANameIsQuotedSoThatTheLineRoundItStands(string name, string quoted) => Assert.Equal(quoted, NameChecks.Quoted(name));

    [Fact]
    public void ALongNameIsQuotedCutAndStillHeldApart()
    {
        Assert.Equal($"'{new string('a', NameChecks.QuotedLength)}…'", NameChecks.Quoted(new string('a', NameChecks.QuotedLength + 1)));
        Assert.Equal($"'\u200E{new string('م', NameChecks.QuotedLength)}…\u200E'", NameChecks.Quoted(new string('م', NameChecks.QuotedLength + 1)));
    }

    /// <summary>The letters that came back are what the two names are told apart by, so a name too long for the line is cut where they are still read.</summary>
    [Fact]
    public void ALongPairIsCutSoThatTheLettersThatCameBackAreRead()
    {
        const string titles = "Univ.-Prof. Dr. med. Dr. h.c. mult. ";
        var show = new Show();
        show.Import(false, $"Name\n{titles}Hans M?ller\n{titles}Hans K?hler\n{new string('a', 60)}?\n");
        foreach (var e in show.Entries) show.Cue(e.Id);
        Assert.StartsWith("names in the cues: 1 changed, 2 to pick again — '…h.c. mult. Hans M?ller' is now '…h.c. mult. Hans Möller' — pick '…h.c. mult. Hans K?hler', '…" + new string('a', 20) + "?' again",
            show.Import(false, $"Name\n{titles}Hans Möller\n"), StringComparison.Ordinal);
        Assert.Equal("'Hans M?ller'", NameChecks.Quoted("Hans M?ller", NameChecks.FirstLost("Hans M?ller")));
        Assert.Equal(0, NameChecks.FirstLost("Anna"));
        Assert.Equal("'Anna'", NameChecks.Quoted("Anna", 90));
    }

    /// <summary>One name takes one line and a bounded piece of it, whatever is in the file.</summary>
    [Fact]
    public void AQuotedNameIsBoundedAndOnOneLine()
    {
        var zalgo = NameChecks.Quoted("M?ller" + new string('\u0301', 100_000));
        Assert.StartsWith("'M?lle", zalgo, StringComparison.Ordinal);
        Assert.InRange(zalgo.Length, 9, 45);
        Assert.InRange(NameChecks.Quoted(string.Concat(Enumerable.Repeat("a" + new string('\u0301', 1000), 1000))).Length, 1000, 1300);
        Assert.Equal("'a b c d e'", NameChecks.Quoted("a\u2028b\u2029c\nd\r\ne"));
        const string family = "\U0001F469\u200D\U0001F469\u200D\U0001F467\u200D\U0001F466";
        Assert.Equal($"'{family}'", NameChecks.Quoted(family));
        Assert.True(NameChecks.Quoted("a" + string.Concat(Enumerable.Repeat("\U0001D167", 40))).EnumerateRunes().All(r => r != Rune.ReplacementChar));   // no half of a pair is left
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
        var (mended, unplaced, _, _) = NameFit.Between(was.Select(n => Person(n)).ToList(), now.Select(n => Person(n)).ToList());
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

        public IReadOnlyList<string> Names { get; private set; } = [];

        public string Import(bool append, string csv)
        {
            using var dir = TempRun.Folder("patterns-namefit-");
            var path = Path.Combine(dir.Path, "people.csv");
            File.WriteAllText(path, csv, Encoding.UTF8);
            var import = _designer.ImportPeople(path, append, State.Stacks);
            Assert.True(import.Ok, import.Words);
            Names = import.Names;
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
