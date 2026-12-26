using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Patterns.App.Services;
using Patterns.Core.LowerThirds;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Xunit;

namespace Patterns.App.Tests;

/// <summary>A design's layouts at the desk: what is published and saved, and how they are made and edited.</summary>
public class LowerThirdLayoutAppTests
{
    [AvaloniaTheory]
    [InlineData("\"Layouts\": [null]")]
    [InlineData("\"Layouts\": [{ \"Shape\": \"Tall\", \"Width\": 800, \"Places\": null }]")]
    [InlineData("\"Layouts\": [{ \"Shape\": \"Tall\", \"Width\": 800, \"Places\": [null] }]")]
    public void AShowWithAHoleInItsLayoutsGoesOnAirAndEveryReaderReadsIt(string layouts)
    {
        var b = TestApp.Boot();
        try
        {
            var vm = b.Vm;
            vm.IsSandboxActive = false;
            var made = vm.NewLowerThird("Clean");
            made.Layouts = new ShowCollection<LowerThirdLayout>();
            var file = Path.Combine(b.Dir, "holes.patshow.json");
            var whole = JsonUtil.Serialize(vm.State);
            Assert.Contains("\"Layouts\": []", whole, StringComparison.Ordinal);
            File.WriteAllText(file, whole.Replace("\"Layouts\": []", layouts, StringComparison.Ordinal));
            Assert.Equal("Show loaded: holes.patshow.json", TestApp.Pump(vm.LoadShowFromAsync(file)));
            Dispatcher.UIThread.RunJobs();

            var d = vm.State.LowerThirds.Find(made.Id)!;
            vm.SelectedLowerThird = d;
            var said = b.Services.Actions.Execute(new ShowAction(ShowActionKind.LowerThirdShow, d.Id, ""), ActionOrigin.Desk);
            Dispatcher.UIThread.RunJobs();
            Assert.True(said.Ok, said.Message);
            Assert.StartsWith("Lower third 'Clean' on", said.Message, StringComparison.Ordinal);
            Assert.Contains("\"lowerThird\":\"Clean\"", new CommandRouter(b.Services).StateJson(), StringComparison.Ordinal);
            Assert.NotEmpty(b.Services.AttentionRows());
            Assert.Equal("Clean", b.Services.GatherFacts().LowerThirdOnAir);
            vm.LayoutShape = LowerThirdShape.Tall;
            var before = vm.State.LowerThirds.Designs.Count;
            vm.DuplicateLowerThirdCommand.Execute(d);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(before + 1, vm.State.LowerThirds.Designs.Count);
        }
        finally
        {
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void TheDesksOwnPublishAndItsSavedShowCarryEveryEditOfALayout()
    {
        var b = TestApp.Boot();
        try
        {
            var vm = b.Vm;
            var services = b.Services;
            vm.IsSandboxActive = false;
            var d = vm.NewLowerThird("Corporate");
            LowerThirdDesign Published()
            {
                Dispatcher.UIThread.RunJobs();
                return services.Bus.Current.State.LowerThirds.Find(d.Id)!;
            }
            LowerThirdDesign Saved()
            {
                services.SaveNow();
                return JsonUtil.Deserialize<ShowState>(File.ReadAllText(services.Store.SettingsPath))!.LowerThirds.Find(d.Id)!;
            }

            Assert.Null(Published().Layouts);
            Assert.Null(Saved().Layouts);

            var tall = LowerThirdDesigner.AddLayout(d, LowerThirdShape.Tall)!;
            Assert.Equal(93, Assert.Single(Published().Layouts!).ScalePct);
            Assert.Equal(93, Assert.Single(Saved().Layouts!).ScalePct);

            tall.Places[0].X = 21;
            tall.Places[0].LineBreaks = 1;
            d.Elements[0].LineBreaks = 2;
            foreach (var seen in new[] { Published(), Saved() })
            {
                Assert.Equal((21.0, 1), (seen.Layouts![0].Places[0].X, seen.Layouts[0].Places[0].LineBreaks));
                Assert.Equal(2, seen.Elements[0].LineBreaks);
            }

            d.Elements[0].LineBreaks = 0;                       // from here it is not in the file at all, and that is news too
            Assert.True(LowerThirdDesigner.RemoveLayout(d, LowerThirdShape.Tall));
            foreach (var seen in new[] { Published(), Saved() })
            {
                Assert.Null(seen.Layouts);
                Assert.Equal(0, seen.Elements[0].LineBreaks);
            }

            d.Layouts = new ShowCollection<LowerThirdLayout>();
            Assert.Empty(Published().Layouts!);
            Assert.Empty(Saved().Layouts!);
            d.Layouts = null;
            Assert.Null(Published().Layouts);
            Assert.Null(Saved().Layouts);
        }
        finally
        {
            b.Dispose();
        }
    }
}
