using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Patterns.App.Services;
using Patterns.App.ViewModels;
using Patterns.App.Views.Sections;
using Patterns.Rendering;
using Xunit;

namespace Patterns.App.Tests;

/// <summary>The licences of what the app carries travel inside it and are read on the Machine page; no font is carried without its row.</summary>
public class ThirdPartyNoticesTests
{
    private static void Settle()
    {
        for (var i = 0; i < 6; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    [AvaloniaFact]
    public void TheMachinePagesButtonOpensTheLicencesAndClosesThem()
    {
        var b = TestApp.Boot();
        try
        {
            b.Window.Width = 1420;
            b.Window.Height = 900;
            b.Vm.SelectPage(Shell.IndexOf("Machine"));
            Settle();
            var page = b.Window.GetVisualDescendants().OfType<AdminSection>().First();
            var box = page.FindControl<TextBox>("NoticesBox")!;
            var button = page.GetVisualDescendants().OfType<Button>().Single(x => x.Content is "Third-party notices");
            Assert.False(box.IsVisible);
            Assert.Equal("", b.Vm.NoticesText);

            Press(button);
            Assert.True(b.Vm.NoticesOpen);
            Assert.True(box.IsVisible);
            Assert.True(box.IsReadOnly);
            Assert.Equal(ThirdPartyNotices.Read(), box.Text);
            Assert.Contains("SIL OPEN FONT LICENSE", box.Text, StringComparison.Ordinal);
            Assert.InRange(box.Bounds.Height, 100, box.MaxHeight);
            var scroll = box.GetVisualDescendants().OfType<ScrollViewer>().First();
            Assert.True(scroll.Extent.Height > scroll.Viewport.Height, "the licences do not scroll");

            Press(button);
            Assert.False(b.Vm.NoticesOpen);
            Assert.False(box.IsVisible);
        }
        finally
        {
            b.Dispose();
        }

        void Press(Button x)
        {
            x.BringIntoView();
            Settle();
            x.Focus();
            b.Window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            b.Window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            Settle();
        }
    }

    [Fact]
    public void EveryCarriedFontHasItsRowAndItsCopyrightLine()
    {
        var notices = ThirdPartyNotices.Read();
        var fonts = typeof(PatternEngine).Assembly.GetManifestResourceNames().Where(n => n.EndsWith(".ttf", StringComparison.Ordinal))
            .Select(n => string.Join('.', n.Split('.')[^2..])).ToList();
        Assert.Contains("Inter-Regular.ttf", fonts);
        Assert.Contains("NotoSansArabic-Regular.ttf", fonts);
        var rows = notices.Split('\n').Where(l => l.StartsWith('|') && l.Contains("SIL Open Font License 1.1", StringComparison.Ordinal)).ToList();
        foreach (var font in fonts)
        {
            var row = Assert.Single(rows, r => r.Contains($"`{font}`", StringComparison.Ordinal));
            var name = row.Split('[')[1].Split(']')[0].Replace(" typeface", "", StringComparison.Ordinal);
            Assert.Contains($"- {name}: Copyright ", notices, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("SIL OPEN FONT LICENSE Version 1.1 - 26 February 2007")]
    [InlineData("HarfBuzz is licensed under the so-called \"Old MIT\" license.")]
    [InlineData("Copyright (c) 2017-2018 Microsoft Corporation.")]
    public void EachLicenceIsThereOnce(string words)
    {
        var notices = ThirdPartyNotices.Read();
        Assert.Equal(2, notices.Split(words).Length);
    }
}
