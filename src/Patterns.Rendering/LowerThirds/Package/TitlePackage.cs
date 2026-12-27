using Patterns.Core.LowerThirds.Export;
using Patterns.Core.LowerThirds.Package;
using Patterns.Core.Services;
using Patterns.Rendering.LowerThirds.Export;
using Patterns.Rendering.Media;

namespace Patterns.Rendering.LowerThirds.Package;

/// <summary>Delivery packages: what the desk and the tool both call. As with an export, <see cref="Plan"/> decides everything that can be known before a file is copied, and <see cref="Run"/> has no rule of its own.</summary>
public static class TitlePackage
{
    /// <summary>The plan of a request. No frame is drawn; the pictures of the title are opened for their sizes and read for what is in them.</summary>
    /// <param name="request">The set and the show.</param>
    /// <param name="sizes">Remembers the pictures a plan before this one opened.</param>
    /// <param name="step">Called before each text, picture and edge; gives the plan up by throwing from then on.</param>
    /// <param name="look">Takes a picture it has read before for the same by its length and its time; the plan of a run reads every one.</param>
    public static PackagePlan Plan(PackageRequest request, ExportPictureSizes? sizes = null, Action? step = null, bool look = false)
    {
        using var paints = new PaintCache();
        var faces = new ExportFaces(paints);
        sizes ??= new ExportPictureSizes();
        return PackagePlan.Of(request, new PackageProbes(asked => LowerThirdExport.Decided(asked, paints, faces, sizes, step, look), sizes.Of, faces.Named));
    }

    /// <summary>Those of a package's faces that this machine has not got, each by what is in its file: another of the same name is another face, and a title would be drawn in it without a word.</summary>
    public static IReadOnlyList<PackageFont> NotHere(IReadOnlyList<PackageFont> fonts) => ExportFaces.NotHere(fonts);

    /// <summary>The pictures of a package's titles in a show's media folder, each opened first as the air opens it; <see cref="TitlePictures.Copy"/>. No title of it opens more than this machine's air keeps.</summary>
    public static TitlePictures Pictures(string package, PackageTitlesFile titles, string media, Action? before = null)
    {
        var most = Math.Min(ExportLimits.PicturePixels, MemoryBudget.TitlePixels(ImageCache.BudgetBytes));
        return TitlePictures.Copy(package, titles, media, file => ExportPictures.SizeOf(file, most), before, most: most);
    }

    /// <summary>
    /// The plan's package, checked whole and in its place, or not there at all. It never throws for what a disk, a picture or a stop can do.
    /// <paramref name="before"/> is called before each file that is copied, drawn from or read back, and may hold it there: that is how a
    /// package waits for the show.
    /// </summary>
    public static PackageResult Run(PackagePlan plan, Action<PackageStep>? progress, Action<CancellationToken>? before, CancellationToken stop)
        => PackageFolder.Make(plan, path => PackagePictures.Png(path, plan.Title!.Pictures),
            (file, into, each) => ContactSheet.Write(plan.Media!, plan.HeldBack, plan.SetName, plan.Release, file, into, each),
            before: () =>
            {
                before?.Invoke(stop);
                stop.ThrowIfCancellationRequested();
            }, progress: progress);
}
