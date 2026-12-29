using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Patterns.App.Services;
using Patterns.App.ViewModels;
using Patterns.App.Views.Sections;
using Patterns.Core.LowerThirds;
using Patterns.Rendering.LowerThirds;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Xunit;

namespace Patterns.App.Tests;

/// <summary>The lower-thirds library on the desk: the page, USE and SHOW, the remote and the panel, a list imported, a cue naming a person.</summary>
public class LowerThirdLibraryAppTests
{
    [AvaloniaFact]
    public void ThePageKeepsPeopleAndPutsThemIntoADesign()
    {
        var b = TestApp.Boot();
        try
        {
            var vm = b.Vm;
            var services = b.Services;
            vm.IsSandboxActive = false;
            var headshot = vm.NewLowerThird("Headshot");
            var photo = LowerThirdsConfig.PhotoElement(headshot)!;

            // Entries by hand: named so they never collide, selected, edited in place, deleted with the selection moving on.
            var jane = vm.NewEntry("Jane Doe");
            Assert.Same(jane, vm.SelectedEntry);
            Assert.True(vm.HasEntry);
            jane.Role = "Chief Executive";
            jane.Company = "Acme Ltd";
            jane.Photo = Path.Combine(b.Dir, "jane.jpg");
            var sam = vm.NewEntry("Sam Patel");
            sam.Role = "Head of Product";
            Assert.Equal("New person", vm.NewEntry().Name);
            Assert.Equal("New person 2", vm.NewEntry().Name);
            vm.DeleteEntryCommand.Execute(vm.State.LowerThirds.Entries[3]);
            Assert.Same(vm.State.LowerThirds.Entries[2], vm.SelectedEntry);
            vm.DeleteEntryCommand.Execute(vm.State.LowerThirds.Entries[2]);
            Assert.Equal(2, vm.State.LowerThirds.Entries.Count);
            Assert.Same(sam, vm.SelectedEntry);

            // USE: the fields and the photo, nothing on air. SHOW: the same, and on air, the snapshot carrying the person.
            vm.SelectedLowerThird = headshot;
            Assert.Same(headshot, vm.UseEntry(jane));
            Assert.Equal(("Jane Doe", "Chief Executive", "Acme Ltd", jane.Photo), (headshot.PersonName, headshot.PersonRole, headshot.Company, photo.Path));
            Assert.False(vm.State.LowerThirds.IsShowing);
            Assert.True(vm.ShowEntry(sam, headshot).Ok);
            Assert.True(vm.State.LowerThirds.IsShowing);
            Assert.Equal(("Sam Patel", "Head of Product", ""), (headshot.PersonName, headshot.PersonRole, headshot.Company));
            Assert.Equal("", photo.Path); // Sam has no photo, and the design no picture of its own: Jane's goes
            Assert.Equal("Sam Patel", services.Bus.Current.State.LowerThirds.Active!.PersonName);

            // The remote: PERSON n into the design on air, LT … WITH …, a stranger refused, STATE carrying the library and the name on screen.
            var router = new CommandRouter(services);
            Assert.Equal("OK", TestApp.Pump(router.ExecuteAsync(ControlProtocol.Parse("PERSON 1"))));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Jane Doe", headshot.PersonName);
            var tag = vm.NewLowerThird("Tag");
            Assert.Equal("OK", TestApp.Pump(router.ExecuteAsync(ControlProtocol.Parse("LT Tag WITH sam patel"))));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(tag.Id, vm.State.LowerThirds.ActiveId);
            Assert.Equal("Sam Patel", tag.PersonName);
            Assert.StartsWith("ERR", TestApp.Pump(router.ExecuteAsync(ControlProtocol.Parse("PERSON nobody"))));
            Assert.Equal("Sam Patel", tag.PersonName);
            var state = router.StateJson();
            Assert.Contains("\"people\":[{\"n\":1,\"name\":\"Jane Doe\",\"role\":\"Chief Executive\",\"word\":\"Jane Doe\"},{\"n\":2,\"name\":\"Sam Patel\",\"role\":\"Head of Product\",\"word\":\"Sam Patel\"}]", state);
            Assert.Contains("\"lowerThirdPerson\":\"Sam Patel\"", state);

            // The page hosts the library with the selection; the Show panel has a chip per person that fills the design on air.
            var host = new Window { DataContext = vm, Width = 900, Height = 3200, Content = new ScrollViewer { Content = new LowerThirdsSection() } };
            host.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.Contains(host.GetVisualDescendants().OfType<ListBox>(), l => ReferenceEquals(l.SelectedItem, vm.SelectedEntry));
            host.Close();
            var panel = new Window { DataContext = vm, Width = 900, Height = 2400, Content = new ScrollViewer { Content = new ShowSection() } };
            panel.Show();
            Dispatcher.UIThread.RunJobs();
            var chips = panel.GetVisualDescendants().OfType<Button>().Where(x => x.DataContext is LowerThirdEntry).ToList();
            Assert.Equal(2, chips.Count);
            chips[0].Command!.Execute(chips[0].CommandParameter);
            Assert.Equal("Jane Doe", tag.PersonName); // the design on air took her
            Assert.Equal(tag.Id, vm.State.LowerThirds.ActiveId);
            panel.Close();
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>On the air, in the preview and by a cue that names nobody after another release came in: whoever has no photograph has the design's own picture.</summary>
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void NobodyIsShownBesideThePersonBeforesFace(bool editSafe)
    {
        var b = TestApp.Boot();
        try
        {
            var (vm, services) = (b.Vm, b.Services);
            vm.IsSandboxActive = false;
            LowerThirdDesign Title(string preset, int release, string? own)
            {
                var d = vm.NewLowerThird(preset);
                d.Origin = new TitleOrigin { Package = "Title", Release = release, Hash = "sha256:" + release };
                (d.InMs, d.OutMs) = (0, 0);
                if (own is not null) LowerThirdsConfig.PhotoElement(d)!.Path = own;
                return d;
            }
            var bare = Title("Clean", 1, null);
            var pictured = Title("Headshot", 2, Path.Combine(b.Dir, "crest.png"));
            var jane = vm.NewEntry("Jane Doe");
            jane.Photo = Path.Combine(b.Dir, "jane.jpg");
            var sam = vm.NewEntry("Sam Patel");
            vm.IsSandboxActive = editSafe;
            Dispatcher.UIThread.RunJobs();

            void Do(ShowAction action)
            {
                Assert.True(services.Actions.Execute(action, ActionOrigin.Desk).Ok);
                Dispatcher.UIThread.RunJobs();
            }
            (string, string) Shown(LowerThirdsConfig lowers) => (lowers.Active!.PersonName, Path.GetFileName(LowerThirdsConfig.PhotoElement(lowers.Active)!.Path));

            Do(new ShowAction(ShowActionKind.LowerThirdShow, pictured.Id, jane.Id));
            Assert.Equal(("Jane Doe", "jane.jpg"), Shown(services.Bus.Current.State.LowerThirds));
            Do(new ShowAction(ShowActionKind.LowerThirdShow, pictured.Id, sam.Id));
            Assert.Equal(("Sam Patel", "crest.png"), Shown(services.Bus.Current.State.LowerThirds));
            if (editSafe)
            {
                Do(new ShowAction(ShowActionKind.LowerThirdPreview, pictured.Id, jane.Id));
                Assert.Equal(("Jane Doe", "jane.jpg"), Shown(vm.State.LowerThirds));
                Do(new ShowAction(ShowActionKind.LowerThirdPreview, pictured.Id, sam.Id));
                Assert.Equal(("Sam Patel", "crest.png"), Shown(vm.State.LowerThirds));
                vm.ClearLowerThirdPreview();
            }
            Do(new ShowAction(ShowActionKind.LowerThirdHide));

            vm.SelectedLowerThird = bare;
            vm.UseEntry(sam);
            vm.SelectedLowerThird = pictured;
            vm.UseEntry(jane);                                                          // tried in the release that is to come
            Assert.StartsWith("'Clean' is release 2", services.Actions.Execute(ShowActionKind.LowerThirdSwap, ActionOrigin.Desk, bare.Id, pictured.Id).Message, StringComparison.Ordinal);
            var cue = new RunCueConfig { Number = "1", Name = "Title", Actions = { new CueActionConfig { Kind = ShowActionKind.LowerThirdShow, Target = "Clean" } } };
            CueStacks.Caller(vm.State).Cues.Add(cue);
            Do(new ShowAction(ShowActionKind.CueFire, cue.Id));
            Assert.Equal(("Sam Patel", "crest.png"), Shown(services.Bus.Current.State.LowerThirds));
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>A name that is typed on the page brings the picture of whoever it is and never leaves the last person's: a stranger has the design's own, and a file chosen by hand for one stays.</summary>
    [AvaloniaFact]
    public void ANameThatIsTypedBringsNobodyElsesFace()
    {
        var b = TestApp.Boot();
        try
        {
            var vm = b.Vm;
            vm.IsSandboxActive = false;
            var title = vm.NewLowerThird("Headshot");
            var picture = LowerThirdsConfig.PhotoElement(title)!;
            picture.Path = Path.Combine(b.Dir, "crest.png");
            foreach (var name in new[] { "Jane Doe", "Kim Lee" }) vm.NewEntry(name).Photo = Path.Combine(b.Dir, name[..3] + ".jpg");
            vm.NewEntry("Sam Patel");
            var page = new Window { DataContext = vm, Width = 900, Height = 3200, Content = new ScrollViewer { Content = new LowerThirdsSection() } };
            page.Show();
            Dispatcher.UIThread.RunJobs();
            var box = page.GetVisualDescendants().OfType<TextBox>().Single(t => ReferenceEquals(t.DataContext, title) && t.Text == title.PersonName);

            string OnAirAs(string name)
            {
                box.Text = name;
                Dispatcher.UIThread.RunJobs();
                vm.ShowLowerThird(title);
                Dispatcher.UIThread.RunJobs();
                var air = b.Services.Bus.Current.State.LowerThirds.Active!;
                Assert.Equal(name, air.PersonName);
                return Path.GetFileName(LowerThirdsConfig.PhotoElement(air)!.Path);
            }

            vm.UseEntry(vm.State.LowerThirds.Entries[0]);
            Assert.Equal("Jan.jpg", Path.GetFileName(picture.Path));
            Assert.Equal("crest.png", OnAirAs("Bob Stone"));
            Assert.Equal("Kim.jpg", OnAirAs("Kim Lee"));
            Assert.Equal("crest.png", OnAirAs("Sam Patel"));
            picture.Path = Path.Combine(b.Dir, "bob.png");
            Assert.Equal("bob.png", OnAirAs("Bob Stone"));
            page.Close();
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>Of two people with one name the role and the company say whose face it is, and they are typed after the name; words that leave the person who they were leave a file chosen by hand.</summary>
    [AvaloniaFact]
    public void OfTwoPeopleWithOneNameTheRoleThatIsTypedBringsTheFace()
    {
        var b = TestApp.Boot();
        try
        {
            var vm = b.Vm;
            vm.IsSandboxActive = false;
            var title = vm.NewLowerThird("Headshot");
            var picture = LowerThirdsConfig.PhotoElement(title)!;
            picture.Path = "/show/crest.png";
            foreach (var (role, company, photo) in new[] { ("CEO", "Acme", "/show/ceo.jpg"), ("CFO", "Beta", "/show/cfo.jpg"), ("Host", "", "") })
            {
                vm.State.LowerThirds.Entries.Add(new LowerThirdEntry { Name = "Kim Lee", Role = role, Company = company, Photo = photo });
            }
            vm.SelectedLowerThird = title;
            string Typed(string name, string role, string company)
            {
                title.PersonName = name;
                title.PersonRole = role;
                title.Company = company;
                return picture.Path;
            }

            vm.UseEntry(vm.State.LowerThirds.Entries[0]);
            Assert.Equal("/show/ceo.jpg", picture.Path);
            Assert.Equal("/show/cfo.jpg", Typed("Kim Lee", "CFO", "Beta"));
            Assert.Equal("/show/crest.png", Typed("Kim Lee", "Host", ""));                  // the third has no photograph
            Assert.Equal("/show/crest.png", Typed("Bob Stone", "Guest", "Beta"));
            Assert.Equal("/show/cfo.jpg", Typed("Kim Lee", "CFO", "Beta"));
            Assert.Equal("/show/crest.png", Typed("Kim Lee", "Driver", "Beta"));            // nobody of the list

            var bea = vm.NewEntry("Bea Fox");
            bea.Photo = "/show/bea.jpg";
            vm.SelectedLowerThird = title;
            vm.UseEntry(bea);
            picture.Path = "/show/bea-new.jpg";
            Assert.Equal("/show/bea-new.jpg", Typed("bea fox ", "Chair", "Acme"));
        }
        finally
        {
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void AListComesInAndACueNamesAPerson()
    {
        var b = TestApp.Boot();
        try
        {
            var vm = b.Vm;
            var services = b.Services;
            vm.IsSandboxActive = false;
            var neon = vm.NewLowerThird("Neon");

            // A list replaces the library; an appended list updates a name that is there; a file that is not there changes nothing; the export round-trips.
            var list = Path.Combine(b.Dir, "speakers.csv");
            File.WriteAllText(list, "Name,Role,Company\nJane Doe,CEO,Acme Ltd\nSam Patel,Head of Product,\n");
            Assert.StartsWith("2 entries from 2 rows: 2 added, 0 updated", vm.ImportPeopleFrom(list, append: false));
            Assert.Equal(new[] { "Jane Doe", "Sam Patel" }, vm.State.LowerThirds.Entries.Select(e => e.Name));
            Assert.Same(vm.State.LowerThirds.Entries[0], vm.SelectedEntry);
            var janeId = vm.State.LowerThirds.Entries[0].Id;
            var more = Path.Combine(b.Dir, "more.csv");
            File.WriteAllText(more, "Speaker,Job title\nJane Doe,Chair\nAlex Kim,Guest\n");
            Assert.StartsWith("2 entries from 2 rows: 1 added, 1 updated", vm.ImportPeopleFrom(more, append: true));
            Assert.Equal(3, vm.State.LowerThirds.Entries.Count);
            var jane = vm.State.LowerThirds.Entries[0];
            Assert.Equal((janeId, "Chair", "Acme Ltd"), (jane.Id, jane.Role, jane.Company));
            Assert.StartsWith("Could not read", vm.ImportPeopleFrom(Path.Combine(b.Dir, "missing.csv"), append: false));
            Assert.Equal(3, vm.State.LowerThirds.Entries.Count);
            var csv = vm.ExportPeopleCsv();
            Assert.Contains("Name,Role,Company,Photo,Note", csv);
            Assert.Contains("Alex Kim,Guest,,,", csv);

            // A cue: the person picker offers the library, the action carries the id, GO shows the design with the person.
            var stack = CueStacks.Caller(vm.State);
            vm.Cues.SelectedStack = stack;
            var cue = vm.Cues.AddCue();
            vm.Cues.SelectedCue = cue;
            vm.Cues.QuickActionCommand.Execute("LowerThirdShow");
            var row = Assert.Single(vm.Cues.ActionRows);
            Assert.True(row.HasPersonValue);
            Assert.False(row.HasTextValue);
            Assert.Equal(4, row.PersonChoices.Count); // as designed, then three people
            Assert.Same(row.PersonChoices[0], row.SelectedPerson);
            row.SelectedTarget = row.TargetChoices.First(t => t.Id == neon.Id);
            row.SelectedPerson = row.PersonChoices.First(p => p.Label.StartsWith("Alex Kim"));
            var alex = vm.State.LowerThirds.Entries[2];
            Assert.Equal(alex.Id, cue.Actions[0].Value);
            Assert.Equal("Lower third 'Neon' — Alex Kim", CueSummary.DescribeAction(vm.State, cue.Actions[0]));
            var fired = services.Actions.Execute(new ShowAction(ShowActionKind.CueFire, cue.Id), ActionOrigin.Desk);
            Assert.True(fired.Ok, fired.Message);
            Assert.True(vm.State.LowerThirds.IsShowing);
            Assert.Equal(("Alex Kim", "Guest"), (neon.PersonName, neon.PersonRole));

            // A person from a cue while the sandbox is open reaches the frozen program's copy, and the edited design too.
            vm.IsSandboxActive = true;
            row.SelectedPerson = row.PersonChoices.First(p => p.Label.StartsWith("Jane Doe"));
            Assert.True(services.Actions.Execute(new ShowAction(ShowActionKind.CueFire, cue.Id), ActionOrigin.Desk).Ok);
            Assert.Equal("Jane Doe", services.AirState.LowerThirds.Find(neon.Id)!.PersonName);
            Assert.Equal("Jane Doe", neon.PersonName);
            vm.IsSandboxActive = false;

            // A stranger: the checks say so before the show, and the cue is refused rather than a wrong name shown.
            cue.Actions[0].Value = "Nobody";
            var report = CueValidator.Validate(vm.State, stack, services.ValidationContext);
            Assert.Contains(report.Issues, p => p.CueId == cue.Id && p.Severity == IssueSeverity.Hard);
            Assert.False(services.Actions.Execute(new ShowAction(ShowActionKind.CueFire, cue.Id), ActionOrigin.Desk).Ok);
            Assert.Equal("Jane Doe", neon.PersonName);
            row.RefreshChoices();
            Assert.Equal("Nobody (not in the library)", row.SelectedPerson!.Label);
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>
    /// Of two people of one name the one who was put on air lights, and the line a deck records of that press puts the same one
    /// on again, as a pad whose line names them does: after a sheet whose numbers have moved as before it.
    /// </summary>
    [AvaloniaFact]
    public void OfTwoPeopleOfOneNameTheOneOnAirLightsAndARecordedPressNamesThem()
    {
        var b = TestApp.Boot();
        try
        {
            var (services, vm) = (b.Services, b.Vm);
            var clean = vm.NewLowerThird("Clean");
            var list = Path.Combine(b.Dir, "people.csv");
            File.WriteAllText(list, "Id,Name,Role\n7,Alex Morgan,Chair\n8,Alex Morgan,Guest\n9,Sam Patel,Host\n");
            vm.ImportPeopleFrom(list, append: false);
            var people = vm.State.LowerThirds.Entries;
            var router = new CommandRouter(services);
            var surface = new DeviceConfig { Name = "APC40", Link = DeviceLink.Midi, Enabled = false };
            foreach (var (pad, command) in new[] { ("NOTE 1 53 *", "LT Clean WITH id-8"), ("NOTE 1 54 *", "PERSON id-7") }) surface.Triggers.Add(new DeviceTriggerConfig { Match = pad, Command = command });
            vm.State.Interactive.Devices.Add(surface);
            var lines = new List<(string Line, string Id)>();
            string OnAirAfter(string wire)
            {
                Assert.Equal("OK", TestApp.Pump(router.ExecuteAsync(ControlProtocol.Parse(wire))));
                Dispatcher.UIThread.RunJobs();
                return services.AirState.LowerThirds.Active!.PersonRole;
            }
            foreach (var (person, word) in new[] { (people[1], people[1].Id), (people[0], people[0].Id), (people[2], "Sam Patel") })
            {
                var press = new ShowAction(ShowActionKind.LowerThirdShow, clean.Id, person.Id);
                Assert.True(services.Actions.Execute(press, ActionOrigin.Desk).Ok);
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(person.Role, services.AirState.LowerThirds.Active!.PersonRole);
                vm.RefreshTallies();
                Assert.Equal(people.Select(e => ReferenceEquals(e, person)), people.Select(e => e.IsOnAir));
                Assert.Equal(people.Select(e => ReferenceEquals(e, person)), people.Select(e => e.OnAirText.EndsWith(" · Clean", StringComparison.Ordinal)));

                var line = WireWriter.Line(services.Actions.Readable(press));
                Assert.Equal("LT Clean WITH " + word, line);
                lines.Add((line, person.Id));
                Assert.True(services.Actions.Execute(new ShowAction(ShowActionKind.LowerThirdShow, clean.Id, people[0].Id == person.Id ? people[1].Id : people[0].Id), ActionOrigin.Desk).Ok);
                Assert.Equal(person.Role, OnAirAfter(line));
            }

            // a row put in at the top of a sheet that counts them: 8 is the Chair's now, and 7 is Ann's
            File.WriteAllText(list, "Id,Name,Role\n7,Ann New,Director\n8,Alex Morgan,Chair\n9,Alex Morgan,Guest\n10,Sam Patel,Host\n");
            vm.ImportPeopleFrom(list, append: false);
            Assert.Equal(4, vm.State.LowerThirds.Entries.Count);
            foreach (var (line, id) in lines) Assert.Equal(vm.State.LowerThirds.Entries.Single(e => e.Id == id).Role, OnAirAfter(line));
            Assert.Equal(new[] { "Guest", "Chair" }, surface.Triggers.Select(t => OnAirAfter(t.Command)));
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>
    /// A line a deck recorded while one person had the name is refused once a sheet brings a namesake, whoever stands first: by
    /// the wire, on its way to the air and to the preview, and by a menu. The pick stays theirs, and says which of the two it is.
    /// </summary>
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALineRecordedBeforeANamesakeCameIsRefused(bool safe)
    {
        var b = TestApp.Boot();
        try
        {
            var (services, vm) = (b.Services, b.Vm);
            vm.IsSandboxActive = false;
            var clean = vm.NewLowerThird("Clean");
            var list = Path.Combine(b.Dir, "people.csv");
            File.WriteAllText(list, "Id,Name,Role\n1,Zoe Hart,Producer\n2,Kim Lee,Speaker\n");
            vm.ImportPeopleFrom(list, append: false);
            var kim = vm.State.LowerThirds.Entries[1].Id;
            var press = new ShowAction(ShowActionKind.LowerThirdShow, clean.Id, kim);
            var line = WireWriter.Line(services.Actions.Readable(press));
            Assert.Equal("LT Clean WITH Kim Lee", line);
            var router = new CommandRouter(services);
            string Send(string wire) => TestApp.Pump(router.ExecuteAsync(ControlProtocol.Parse(wire)));
            Assert.Equal("OK", Send("PERSON Zoe Hart"));

            // open, the air keeps a copy of the library in which the name is still one person's
            vm.IsSandboxActive = safe;
            File.WriteAllText(list, "Id,Name,Role\n1,Kim Lee,Guest\n2,Zoe Hart,Producer\n3,Kim Lee,Speaker\n");
            vm.ImportPeopleFrom(list, append: false);
            const string why = "2 people are called 'Kim Lee', and the name does not say which: pick the one you mean, or record the line again";
            foreach (var wire in new[] { line, "PERSON Kim Lee", "MENU PERSON Kim Lee" }) Assert.StartsWith("ERR " + why, Send(wire), StringComparison.Ordinal);
            if (safe) Assert.StartsWith("ERR " + why, Send("LT PREVIEW Clean WITH Kim Lee"), StringComparison.Ordinal);
            Assert.Equal("Producer", services.AirState.LowerThirds.Active!.PersonRole);

            var picked = services.Actions.Execute(press, ActionOrigin.Desk);
            Assert.True(picked.Ok, picked.Message);
            Assert.StartsWith("Lower third 'Clean' on — Kim Lee, Speaker.", picked.Message, StringComparison.Ordinal);
            Assert.Equal("Speaker", services.AirState.LowerThirds.Active!.PersonRole);
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>
    /// A key that prints a name sends the word STATE's row ends with, and it is that person's wherever they stand in the list: a
    /// sheet with somebody put in above moves the place and not the word. A key whose person is gone is refused with the reason.
    /// </summary>
    [AvaloniaFact]
    public void AKeysWordInStateStaysThePersonsWhenTheirPlaceMoves()
    {
        var b = TestApp.Boot();
        try
        {
            var (services, vm) = (b.Services, b.Vm);
            vm.IsSandboxActive = false;
            vm.NewLowerThird("Clean");
            var list = Path.Combine(b.Dir, "people.csv");
            File.WriteAllText(list, "Id,Name,Role\n1,Zoe Hart,Producer\n2,Kim Lee,Speaker\n3,Ana Cole,Chair\n4,Ana Cole,Guest\n");
            vm.ImportPeopleFrom(list, append: false);
            Dispatcher.UIThread.RunJobs();
            var router = new CommandRouter(services);
            string Send(string wire) => TestApp.Pump(router.ExecuteAsync(ControlProtocol.Parse(wire)));
            var keys = System.Text.Json.Nodes.JsonNode.Parse(router.StateJson())!["people"]!.AsArray().Select(p => (Word: (string?)p!["word"], Role: (string?)p["role"])).ToList();
            Assert.Equal(new[] { "Zoe Hart", "Kim Lee", vm.State.LowerThirds.Entries[2].Id, vm.State.LowerThirds.Entries[3].Id }, keys.Select(k => k.Word));

            File.WriteAllText(list, "Id,Name,Role\n1,Zoe Hart,Producer\n5,New Guy,\n2,Kim Lee,Speaker\n3,Ana Cole,Chair\n4,Ana Cole,Guest\n");
            Assert.EndsWith(" — a line by number shows somebody else from place 2 on", vm.ImportPeopleFrom(list, append: false).Split(" — 2 people are called")[0], StringComparison.Ordinal);
            foreach (var (word, role) in keys)
            {
                Assert.Equal("OK", Send("PERSON " + word));
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(role, services.AirState.LowerThirds.Active!.PersonRole);
            }

            File.WriteAllText(list, "Id,Name,Role\n1,Zoe Hart,Producer\n3,Ana Cole,Chair\n");
            vm.ImportPeopleFrom(list, append: false);
            Assert.StartsWith("ERR 'Kim Lee' is not in the lower-thirds library", Send("PERSON Kim Lee"), StringComparison.Ordinal);
            Assert.StartsWith("ERR 'Ana Cole' is not surely in the list any more", Send("PERSON " + keys[3].Word), StringComparison.Ordinal);
            Assert.Equal("Guest", services.AirState.LowerThirds.Active!.PersonRole);

            // and is theirs again when a sheet has them again
            File.WriteAllText(list, "Id,Name,Role\n4,Ana Cole,Guest\n3,Ana Cole,Chair\n");
            vm.ImportPeopleFrom(list, append: false);
            foreach (var (word, role) in keys.Skip(2))
            {
                Assert.Equal("OK", Send("PERSON " + word));
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(role, services.AirState.LowerThirds.Active!.PersonRole);
            }
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>
    /// A pad's line that names nobody is said where the cues are checked, before anybody presses it, and leaves the check with the
    /// person's return. What was to be picked again leaves the page's list with it.
    /// </summary>
    [AvaloniaFact]
    public void ADevicesLineThatNamesNobodyIsSaidWithTheCueCheck()
    {
        var b = TestApp.Boot();
        try
        {
            var vm = b.Vm;
            vm.NewLowerThird("Clean");
            var list = Path.Combine(b.Dir, "people.csv");
            File.WriteAllText(list, "Id,Name,Role\n1,Zoe Hart,Producer\n2,Kim Lee,Speaker\n3,Kim Lee,Guest\n");
            vm.ImportPeopleFrom(list, append: false);
            var pads = new DeviceConfig { Name = "APC40", Link = DeviceLink.Midi, Enabled = false };
            foreach (var (pad, line) in new[] { ("NOTE 1", "PERSON Kim Lee"), ("NOTE 2", "PERSON Zoe Hart"), ("NOTE 3", "PERSON *"), ("NOTE 4", "LOOK Nobody") }) pads.Triggers.Add(new DeviceTriggerConfig { Match = pad, Command = line });
            vm.State.Interactive.Devices.Add(pads);
            string Notes()
            {
                vm.Cues.Refresh();
                vm.Run.Refresh();
                return vm.Cues.StackNotesText;
            }

            Assert.Equal("Device APC40 NOTE 1: 2 people are called 'Kim Lee', and the name does not say which: pick the one you mean, or record the line again.", Notes());
            Assert.EndsWith(" · a device's line names nobody", vm.Run.ValidationSummary, StringComparison.Ordinal);

            pads.Triggers.RemoveAt(0);
            Assert.Equal("", Notes());
            File.WriteAllText(list, "Id,Name,Role\n9,Ann New,Host\n");
            vm.ImportPeopleFrom(list, append: false);
            Assert.StartsWith("Device APC40 NOTE 2: 'Zoe Hart' is not surely in the list any more", Notes(), StringComparison.Ordinal);
            Assert.Equal(new[] { "pick 'Zoe Hart' again — device APC40 NOTE 2" }, vm.ImportedNames);
            File.WriteAllText(list, "Id,Name,Role\n1,Zoe Hart,Producer\n");
            Assert.StartsWith("names in the devices' lines: 1 back — 1 entry", vm.ImportPeopleFrom(list, append: false), StringComparison.Ordinal);
            Assert.Equal("", Notes());
            Assert.Empty(vm.ImportedNames);
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>The menus a deck asks for carry each of two people of one name in their own line.</summary>
    [AvaloniaFact]
    public void AMenuOnTheWireNamesTheOneOfTwoItIsOf()
    {
        var b = TestApp.Boot();
        try
        {
            b.Vm.NewLowerThird("Clean");
            var alex = new[] { "7", "8" }.Select(id => new LowerThirdEntry { Name = "Alex Morgan", SheetId = id }).ToArray();
            foreach (var e in alex) b.Vm.State.LowerThirds.Entries.Add(e);
            Dispatcher.UIThread.RunJobs();
            var router = new CommandRouter(b.Services);
            string Menu(string line)
            {
                var reply = TestApp.Pump(router.ExecuteAsync(ControlProtocol.Parse(line)));
                Assert.StartsWith("OK {", reply, StringComparison.Ordinal);
                return reply;
            }

            var page = Menu("MENU PAGE Lower thirds");
            foreach (var e in alex) Assert.Contains($"\"wire\":\"PERSON {e.Id}\"", page, StringComparison.Ordinal);
            Assert.DoesNotContain("PERSON Alex Morgan", page, StringComparison.Ordinal);
            var person = Menu("MENU PERSON id-8");
            Assert.Contains($"\"wire\":\"PERSON {alex[1].Id}\"", person, StringComparison.Ordinal);
            Assert.DoesNotContain("PERSON Alex Morgan", person, StringComparison.Ordinal);
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>The box on the person's own form and the line of their menu are one mark: it reaches the published show and the file, and a show without one says nothing of it.</summary>
    [AvaloniaFact]
    public void WhoIsHeldBackIsMarkedOnThePageAndInTheMenu()
    {
        var b = TestApp.Boot();
        try
        {
            var vm = b.Vm;
            vm.IsSandboxActive = false;
            var jane = vm.NewEntry("Jane Doe");
            vm.EntryMoreExpanded = true;
            var host = new Window { DataContext = vm, Width = 900, Height = 900, Content = new LowerThirdsSection() };
            host.Show();
            Dispatcher.UIThread.RunJobs();
            host.UpdateLayout();
            var box = host.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Name == "EntryHoldBack");
            bool Published()
            {
                Dispatcher.UIThread.RunJobs();
                return b.Services.Bus.Current.State.LowerThirds.Entries[0].HoldBack;
            }
            string Saved()
            {
                b.Services.SaveNow();
                return File.ReadAllText(b.Services.Store.SettingsPath);
            }
            Assert.False(box.IsChecked);
            Assert.DoesNotContain("HoldBack", Saved(), StringComparison.Ordinal);
            Assert.DoesNotContain("held back", vm.EntryMoreHeader, StringComparison.Ordinal);

            box.IsChecked = true;
            Assert.True(Published());
            Assert.EndsWith(" · held back", vm.EntryMoreHeader, StringComparison.Ordinal);
            Assert.True(JsonUtil.Deserialize<ShowState>(Saved())!.LowerThirds.Entries[0].HoldBack);

            // whoever is held back is still called by everything that calls people
            using var state = System.Text.Json.JsonDocument.Parse(new CommandRouter(b.Services).StateJson());
            Assert.Contains("Jane Doe", state.RootElement.ToString(), StringComparison.Ordinal);

            string Choose(bool on)
            {
                var menu = vm.MenuFor("person", jane)!;
                var line = menu.Find(Patterns.Core.Menus.DeskMenus.HoldBackEdit)!;
                Assert.Equal(on, line.IsOn);
                line.ChooseCommand.Execute(null);
                return menu.LastWords;
            }
            Assert.Equal("'Jane Doe' is on the contact sheet with everybody.", Choose(on: true));
            Assert.False(box.IsChecked);
            Assert.False(Published());
            Assert.DoesNotContain("HoldBack", Saved(), StringComparison.Ordinal);
            Assert.Equal("'Jane Doe' is held back from the contact sheet.", Choose(on: false));
            Assert.True(Published());
            host.Close();
        }
        finally { b.Dispose(); }
    }

    /// <summary>An id typed on the page reaches the published show and the file, and so does one taken away; a wrong one is kept, said under its box and refused by the export.</summary>
    [AvaloniaFact]
    public void AnIdTypedOnThePageIsPublishedSavedAndSaidWhenItCannotStand()
    {
        var b = TestApp.Boot();
        try
        {
            var vm = b.Vm;
            vm.IsSandboxActive = false;
            var jane = vm.NewEntry("Jane Doe");
            jane.SheetId = "7";
            var sam = vm.NewEntry("Sam Patel");
            vm.EntryMoreExpanded = true;
            var host = new Window { DataContext = vm, Width = 900, Height = 900, Content = new LowerThirdsSection() };
            host.Show();
            Dispatcher.UIThread.RunJobs();
            host.UpdateLayout();
            var box = host.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "EntryId");
            var said = host.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "EntryIdTrouble");
            string? Published()
            {
                Dispatcher.UIThread.RunJobs();
                return b.Services.Bus.Current.State.LowerThirds.Entries[1].SheetId;
            }
            string? Saved()
            {
                b.Services.SaveNow();
                return JsonUtil.Deserialize<ShowState>(File.ReadAllText(b.Services.Store.SettingsPath))!.LowerThirds.Entries[1].SheetId;
            }
            Assert.Null(Published());
            Assert.DoesNotContain("id", vm.EntryMoreHeader, StringComparison.Ordinal);

            box.Text = "1042";
            Assert.Equal("1042", Published());
            Assert.Equal("1042", Saved());
            Assert.False(said.IsVisible);
            Assert.EndsWith(" · id 1042", vm.EntryMoreHeader, StringComparison.Ordinal);

            box.Text = "7";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("7", sam.SheetId);
            Assert.True(said.IsVisible);
            Assert.Equal("△ 'Jane Doe' has the same id", said.Text);
            box.Text = "10/42";
            Dispatcher.UIThread.RunJobs();
            Assert.StartsWith("△ an id is 1 to 40 of the letters", said.Text, StringComparison.Ordinal);

            // an import that takes the other one away takes the words away too
            box.Text = "7";
            jane.SheetId = null;
            var list = Path.Combine(b.Dir, "more.csv");
            File.WriteAllText(list, "Id,Name\n9,Jane Doe\n");
            vm.ImportPeopleFrom(list, append: true);
            Dispatcher.UIThread.RunJobs();
            Assert.False(said.IsVisible);

            box.Text = "";
            Assert.Null(Published());
            Assert.Null(Saved());

            // a sheet that is refused leaves the page as it is
            File.WriteAllText(list, "Id,Name\n9,Jane Doe\n9,Alex Kim\n");
            Assert.StartsWith("Could not read more.csv: Rows 2 and 3 have the same id '9'", vm.ImportPeopleFrom(list, append: false), StringComparison.Ordinal);
            Assert.Equal(2, vm.State.LowerThirds.Entries.Count);
            Assert.Same(sam, vm.SelectedEntry);
            host.Close();
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>Two right-to-left pairs in one status line, as the desk's own text control lays it out: each new name stands beside the old one it was, and not beside the next person's.</summary>
    [AvaloniaFact]
    public void APairOfRightToLeftNamesReadsInItsOrderOnTheDesk()
    {
        const string first = "سلمى", second = "ע?ית";
        double Left(string words, string name)
        {
            using var layout = new TextLayout(words, Typeface.Default, 14, Brushes.White);
            return layout.HitTestTextRange(words.IndexOf(name, StringComparison.Ordinal), name.Length).Min(r => r.X);
        }

        var bare = $"now '{first}', '{second}' is";
        Assert.True(Left(bare, first) > Left(bare, second));                           // what the marks are for
        var held = $"now {NameChecks.Quoted(first)}, {NameChecks.Quoted(second)} is";
        Assert.True(Left(held, first) < Left(held, second));
    }

    /// <summary>The status line ends before the buttons beside it, at the width the desk opens with and at its narrowest, and what an operator must read stands where it is not cut.</summary>
    [AvaloniaTheory]
    [InlineData(1420, "names in the cues: 1 changed, 1 to pick again — 'Michael M?ller' is now 'Michael Möller'")]
    [InlineData(1180, "names in the cues: 1 changed, 1 to pick again — ")]
    public void WhoChangedStandsWhereTheStatusLineIsNotCut(double width, string seen)
    {
        var b = TestApp.Boot();
        try
        {
            var vm = b.Vm;
            var list = Path.Combine(b.Dir, "Speakers of the spring conference, final, corrected.csv");
            File.WriteAllText(list, "Name\nMichael M?ller\nJ?n Dvo?ák\n");
            vm.ImportPeopleFrom(list, append: false);
            foreach (var person in vm.State.LowerThirds.Entries) CueOf(vm, person);
            b.Window.Width = width;
            Dispatcher.UIThread.RunJobs();
            var status = b.Window.GetVisualDescendants().OfType<TextBlock>().Single(x => x.Name == "StatusLine");
            var preview = b.Window.GetVisualDescendants().OfType<Control>().Single(x => x.Name == "PreviewCanvas");
            vm.StatusMessage = "";
            Dispatcher.UIThread.RunJobs();
            var before = preview.Bounds;

            File.WriteAllText(list, "Name\nMichael Möller\n");
            vm.StatusMessage = vm.ImportPeopleFrom(list, append: false);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(width, b.Window.Bounds.Width);
            Assert.True(status.IsEffectivelyVisible);
            var line = status.TextLayout.TextLines[0];
            var read = vm.StatusMessage[..line.TextRuns.Where(r => r is not TextEndOfLine).Sum(r => r.Length)];
            Assert.True(line.HasCollapsed);                                             // the counts and the file's name are what is cut
            Assert.StartsWith(seen, read, StringComparison.Ordinal);
            var save = b.Window.GetVisualDescendants().OfType<Button>().Single(x => x.Command == vm.SaveShowCommand && x.IsEffectivelyVisible && x.Classes.Contains("chip"));
            double Left(Visual v) => v.TranslatePoint(default, b.Window)!.Value.X;
            Assert.InRange(Left(status) + line.Width, 0, Left(save));
            Assert.Equal(before, preview.Bounds);                                       // words that come and go move nothing
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>The status line has room for a few. The page lists every name in the cues that an import changed or could not place, with its cues, until they have been read or the show is another.</summary>
    [AvaloniaFact]
    public void ThePageListsEveryNameTheImportChangedInTheCues()
    {
        var b = TestApp.Boot();
        try
        {
            var vm = b.Vm;
            var (torn, mended, empty) = (Path.Combine(b.Dir, "torn.csv"), Path.Combine(b.Dir, "mended.csv"), Path.Combine(b.Dir, "empty.csv"));
            File.WriteAllText(torn, "Name\nDvo?ák\nModri?\n?mit\nM?ller\nJ?n\nAnna\nSe?n\n");
            File.WriteAllText(mended, "Name\nDvořák\nModrić\nÜmit\nMöller\nAnna\nSeán\n");
            File.WriteAllText(empty, "Role\nChair\n");
            vm.ImportPeopleFrom(torn, append: false);
            var number = vm.State.LowerThirds.Entries.Where(e => e.Name != "Se?n").ToList().ConvertAll(person => CueOf(vm, person));

            var host = new Window { DataContext = vm, Width = 900, Height = 3200, Content = new LowerThirdsSection() };
            host.Show();
            Border Block()
            {
                Dispatcher.UIThread.RunJobs();
                return host.GetVisualDescendants().OfType<Border>().Single(x => x.Name == "ImportedNames");
            }
            string[] Listed() => Block().IsVisible ? Block().GetVisualDescendants().OfType<ItemsControl>().Single().GetVisualDescendants().OfType<TextBlock>().Select(x => x.Text ?? "").ToArray() : [];
            Assert.False(Block().IsVisible);
            string[] all =
            [
                $"'Dvo?ák' is now 'Dvořák' — cue {number[0]}", $"'Modri?' is now 'Modrić' — cue {number[1]}", $"'?mit' is now 'Ümit' — cue {number[2]}",
                $"'M?ller' is now 'Möller' — cue {number[3]}", $"pick 'J?n' again — cue {number[4]}",
            ];
            Assert.StartsWith("names in the cues: 4 changed, 1 to pick again — ", vm.ImportPeopleFrom(mended, append: false), StringComparison.Ordinal);
            Assert.Equal(all, Listed());
            vm.StatusMessage = "Something else";
            Assert.Equal(all, Listed());

            // Nobody has read them yet: a file that is not there, one with nobody in it and one that changes nobody leave them, and another import puts its own before them.
            foreach (var list in new[] { Path.Combine(b.Dir, "missing.csv"), empty, mended }) vm.ImportPeopleFrom(list, append: false);
            Assert.Equal(all, Listed());
            File.WriteAllText(torn, "Name\n" + string.Concat(Enumerable.Range(0, 60).Select(i => $"G?st {i}\n")));
            File.WriteAllText(mended, "Name\n" + string.Concat(Enumerable.Range(0, 60).Select(i => $"Gäst {i}\n")));
            vm.ImportPeopleFrom(torn, append: true);
            foreach (var person in vm.State.LowerThirds.Entries.Where(e => e.Name.Contains('?', StringComparison.Ordinal)).ToList()) CueOf(vm, person);
            vm.ImportPeopleFrom(mended, append: true);
            Assert.All(Listed()[..60], (line, i) => Assert.StartsWith($"'G?st {i}' is now 'Gäst {i}' — cue ", line, StringComparison.Ordinal));
            Assert.Equal(all, Listed()[60..]);
            Assert.InRange(Block().Bounds.Height, 100, 220);                              // the people are not pushed off the page
            var scroll = Block().GetVisualDescendants().OfType<ScrollViewer>().First();
            Assert.True(scroll.Focus());                                                // and the keyboard reaches what is below
            Assert.Equal("△ Names in the cues and on the deck after an import: read each one", Avalonia.Automation.AutomationProperties.GetName(scroll));

            Block().GetVisualDescendants().OfType<Button>().Single(x => x.Name == "ImportedNamesRead").Command!.Execute(null);
            Assert.False(Block().IsVisible);

            void Again()
            {
                CueStacks.Caller(vm.State).Cues.Clear();                                    // whoever they show leaves with the next list, and would be named
                File.WriteAllText(torn, "Name\nK?rt\n");
                File.WriteAllText(mended, "Name\nKürt\n");
                vm.ImportPeopleFrom(torn, append: false);
                var cue = CueOf(vm, vm.State.LowerThirds.Entries[0]);
                vm.ImportPeopleFrom(mended, append: false);
                Assert.Equal([$"'K?rt' is now 'Kürt' — cue {cue}"], Listed());
            }
            foreach (var section in new[] { nameof(ShowState.LowerThirds), nameof(ShowState.Stacks) })
            {
                Again();
                b.Services.NotifyShowMirrored([nameof(ShowState.Pattern)]);
                Assert.Single(Listed());
                b.Services.NotifyShowMirrored([section]);                                // a standby has the main's people and cues now
                Assert.False(Block().IsVisible);
            }
            Again();
            var show = Path.Combine(b.Dir, "other.patshow.json");
            File.WriteAllText(show, JsonUtil.Serialize(new ShowState()));
            TestApp.Pump(vm.LoadShowFromAsync(show));
            Assert.False(Block().IsVisible);                                             // another show's cues are not these
            host.Close();
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>A cue that shows this person; its number.</summary>
    private static string CueOf(MainViewModel vm, LowerThirdEntry person)
    {
        vm.Cues.SelectedStack = CueStacks.Caller(vm.State);
        var cue = vm.Cues.AddCue();
        cue.Actions.Add(new CueActionConfig { Kind = ShowActionKind.LowerThirdShow, Value = person.Id });
        return cue.Number;
    }

    /// <summary>The sheet saved as UTF-8 and imported again: whoever comes back spelt whole is the person who was selected, picked by the cue and known to the air.</summary>
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void AMendedNameIsTheSamePersonToThePageTheCueAndTheAir(bool append)
    {
        var b = TestApp.Boot();
        try
        {
            var (vm, services) = (b.Vm, b.Services);
            vm.IsSandboxActive = false;
            var clean = vm.NewLowerThird("Clean");
            var (torn, mended) = (Path.Combine(b.Dir, "torn.csv"), Path.Combine(b.Dir, "mended.csv"));
            File.WriteAllText(torn, "Name,Role\nAnna Berg,Chair\nDvo?ák,Composer\nJ?n,Guest\n");
            File.WriteAllText(mended, "Name,Role\nAnna Berg,Chair\nJán,Guest\nDvořák,Composer\nJōn,Guest\n");
            var entries = vm.State.LowerThirds.Entries;
            vm.ImportPeopleFrom(torn, append: false);
            var (id, jan) = (entries[1].Id, entries[2].Id);
            vm.SelectedEntry = entries[1];
            vm.Cues.SelectedStack = CueStacks.Caller(vm.State);
            RunCueConfig On(string person)
            {
                var cue = vm.Cues.AddCue();
                cue.Actions.Add(new CueActionConfig { Kind = ShowActionKind.LowerThirdShow, Target = clean.Id, Value = person });
                return cue;
            }
            var (byId, byName) = (On(id), On("Dvo?ák"));
            On(jan);

            vm.IsSandboxActive = true;                                                  // the air keeps its own copy of the library from here
            var words = vm.ImportPeopleFrom(mended, append);
            Assert.StartsWith("names in the cues: 1 changed, 1 to pick again — 'Dvo?ák' is now 'Dvořák' — pick 'J?n' again: ", words, StringComparison.Ordinal);
            Assert.Equal((id, "Dvořák"), (vm.SelectedEntry?.Id, vm.SelectedEntry?.Name));
            Assert.Contains(vm.SelectedEntry!, entries);

            foreach (var cue in new[] { byId, byName })
            {
                clean.PersonName = "";
                var fired = services.Actions.Execute(new ShowAction(ShowActionKind.CueFire, cue.Id), ActionOrigin.Desk);
                Assert.True(fired.Ok, fired.Message);
                Assert.Equal("Dvořák", services.AirState.LowerThirds.Find(clean.Id)!.PersonName);
            }

            // A deck's key still sends the old spelling, which only the air's copy knows: it is him, as the library has him now.
            clean.PersonName = "";
            Assert.True(services.Actions.Execute(new ShowAction(ShowActionKind.LowerThirdShow, "", "Dvo?ák"), ActionOrigin.Desk).Ok);
            Assert.Equal("Dvořák", services.AirState.LowerThirds.Find(clean.Id)!.PersonName);

            // Whoever left the list is selected no more.
            File.WriteAllText(torn, "Name\nBo Ek\n");
            vm.ImportPeopleFrom(torn, append: false);
            Assert.Same(Assert.Single(entries), vm.SelectedEntry);
        }
        finally
        {
            b.Dispose();
        }
    }
}
