using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json.Serialization;
using Patterns.Core.Model;
using Patterns.Core.Services;

namespace Patterns.Core.LowerThirds;

/// <summary>What an element of a lower third is.</summary>
public enum LowerThirdElementKind
{
    Text,
    /// <summary>A shape: a fill, a gradient, a border, a shadow, a glow, a chaser — the panel behind everything else.</summary>
    Bar,
    /// <summary>A picture from a file: a headshot, a flag, a badge.</summary>
    Image,
    /// <summary>The brand kit's logo.</summary>
    Logo,
    /// <summary>A clip (or a still) — silent b-roll behind the words, or a moving badge.</summary>
    Media,
    /// <summary>A particle scene inside the element's box, reacting to stings like the full-screen studio.</summary>
    Particles,
    /// <summary>A fractal inside the element's box.</summary>
    Fractal,
}

/// <summary>What a text element says: its own words, or one of the design's fields.</summary>
public enum LowerThirdTextKind
{
    Custom,
    Name,
    Role,
    Company,
    Date,
    Time,
    DateAndTime,
}

public enum LowerThirdAlign
{
    Left,
    Center,
    Right,
}

public enum LowerThirdFill
{
    None,
    Solid,
    Gradient,
}

public enum LowerThirdGradient
{
    LeftRight,
    TopBottom,
    Diagonal,
}

/// <summary>How a key is approached from the one before it.</summary>
public enum EaseKind
{
    Linear,
    EaseIn,
    EaseOut,
    EaseInOut,
    /// <summary>Overshoots a little and settles.</summary>
    Back,
    Bounce,
    Elastic,
}

/// <summary>A ready-made way in or out; the keys it writes can be edited afterwards.</summary>
public enum LowerThirdMotion
{
    None,
    Fade,
    SlideLeft,
    SlideRight,
    SlideUp,
    SlideDown,
    /// <summary>Scales up from small with a little overshoot.</summary>
    Pop,
    /// <summary>Revealed from the left edge.</summary>
    Wipe,
    /// <summary>Falls in from above and bounces.</summary>
    Drop,
    /// <summary>Rises from below.</summary>
    Rise,
    Spin,
}

public enum LowerThirdPhase
{
    Before,
    In,
    Hold,
    Out,
    Gone,
}

/// <summary>
/// One key of an element's way in or out: where the element is at <see cref="U"/> (0 = the
/// start of the phase, 1 = its end) as offsets from its resting place, and how it gets there.
/// </summary>
public sealed class LowerThirdKeyframe : Observable
{
    private double _u;
    private double _x;
    private double _y;
    private double _opacity = 1;
    private double _scale = 1;
    private double _rotate;
    private double _reveal = 1;
    private EaseKind _ease = EaseKind.EaseInOut;

    /// <summary>Where in the phase this key sits, 0–1.</summary>
    public double U { get => _u; set => Set(ref _u, Math.Clamp(value, 0, 1)); }

    /// <summary>Offset from the resting place, design pixels.</summary>
    public double X { get => _x; set => Set(ref _x, Math.Clamp(value, -8192, 8192)); }
    public double Y { get => _y; set => Set(ref _y, Math.Clamp(value, -8192, 8192)); }
    public double Opacity { get => _opacity; set => Set(ref _opacity, Math.Clamp(value, 0, 1)); }
    public double Scale { get => _scale; set => Set(ref _scale, Math.Clamp(value, 0, 10)); }
    /// <summary>Degrees, clockwise.</summary>
    public double Rotate { get => _rotate; set => Set(ref _rotate, Math.Clamp(value, -720, 720)); }
    /// <summary>How much of the element shows from its left edge, 0–1 (a wipe).</summary>
    public double Reveal { get => _reveal; set => Set(ref _reveal, Math.Clamp(value, 0, 1)); }
    /// <summary>The easing from the previous key to this one.</summary>
    public EaseKind Ease { get => _ease; set => Set(ref _ease, value); }

    public LowerThirdKeyframe Clone() => new() { U = U, X = X, Y = Y, Opacity = Opacity, Scale = Scale, Rotate = Rotate, Reveal = Reveal, Ease = Ease };
}

/// <summary>Somebody's photograph in a picture element, and the picture the design has there of its own; "" for none.</summary>
public sealed record CoveredPicture(string Photo, string Own);

/// <summary>One thing on a lower third: where it sits in the design box, what it is, how it looks, how it moves.</summary>
public sealed class LowerThirdElement : Observable, ILowerThirdPlace
{
    private string _id = Guid.NewGuid().ToString("N");
    private string _name = "";
    private LowerThirdElementKind _kind = LowerThirdElementKind.Text;
    private bool _enabled = true;
    private double _x;
    private double _y;
    private double _w = 400;
    private double _h = 80;
    private double _opacity = 1;
    private int _delayMs;

    // Text
    private LowerThirdTextKind _textKind = LowerThirdTextKind.Custom;
    private string _text = "";
    private double _fontSizePx = 48;
    private bool _bold = true;
    private bool _uppercase;
    private bool _shrink = true;
    private LowerThirdAlign _align = LowerThirdAlign.Left;
    private int _lineBreaks;
    private string _textColor = "#FFFFFF";
    private string _fontFamily = "";

    // Pictures and clips
    private string _path = "";
    private CoveredPicture? _covered;
    private FitMode _fit = FitMode.Fill;
    private bool _mediaMute = true;
    private double _mediaVolumePct = 100;

    // Style
    private LowerThirdFill _fill = LowerThirdFill.None;
    private string _fillColor = "#1B2130";
    private string _fillColor2 = "primary";
    private LowerThirdGradient _gradient = LowerThirdGradient.LeftRight;
    private double _cornerPx;
    private double _borderPx;
    private string _borderColor = "#FFFFFF";
    private double _shadowPx;
    private string _shadowColor = "#000000A0";
    private double _shadowDx;
    private double _shadowDy = 8;
    private double _glowPx;
    private string _glowColor = "primary";
    private bool _chaser;
    private string _chaserColor = "#FFFFFF";
    private double _chaserSpeed = 0.5;
    private double _chaserLengthPct = 15;

    /// <summary>Stable identity: the per-sink caches and the designer's list key on it.</summary>
    public string Id { get => _id; set => Set(ref _id, string.IsNullOrWhiteSpace(value) ? _id : value); }

    /// <summary>What the designer's list calls it ("Name", "Panel", "Headshot").</summary>
    public string Name { get => _name; set => Set(ref _name, value ?? ""); }
    public LowerThirdElementKind Kind { get => _kind; set => Set(ref _kind, value); }
    public bool Enabled { get => _enabled; set => Set(ref _enabled, value); }

    /// <summary>The element's box inside the design, design pixels (the design is drawn at 1080 lines and scaled).</summary>
    public double X { get => _x; set => Set(ref _x, Math.Clamp(value, -4096, 8192)); }
    public double Y { get => _y; set => Set(ref _y, Math.Clamp(value, -4096, 8192)); }
    public double W { get => _w; set => Set(ref _w, Math.Clamp(value, 1, 8192)); }
    public double H { get => _h; set => Set(ref _h, Math.Clamp(value, 1, 8192)); }
    public double Opacity { get => _opacity; set => Set(ref _opacity, Math.Clamp(value, 0, 1)); }

    /// <summary>Starts its way in this long after the design does (a stagger); it still lands with the rest.</summary>
    public int DelayMs { get => _delayMs; set => Set(ref _delayMs, Math.Clamp(value, 0, 10000)); }

    public LowerThirdTextKind TextKind { get => _textKind; set => Set(ref _textKind, value); }
    /// <summary>The words of a Custom text element.</summary>
    public string Text { get => _text; set => Set(ref _text, value ?? ""); }
    public double FontSizePx { get => _fontSizePx; set => Set(ref _fontSizePx, Math.Clamp(value, 6, 600)); }
    public bool Bold { get => _bold; set => Set(ref _bold, value); }
    public bool Uppercase { get => _uppercase; set => Set(ref _uppercase, value); }
    /// <summary>Shrink the text to fit the box rather than run out of it.</summary>
    public bool Shrink { get => _shrink; set => Set(ref _shrink, value); }
    public LowerThirdAlign Align { get => _align; set => Set(ref _align, value); }
    /// <summary>How often the words may break at a space, 0 to 2: at most that many lines and one. Left out of the show while it is 0, so a show without it keeps its bytes.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int LineBreaks { get => _lineBreaks; set => Set(ref _lineBreaks, Math.Clamp(value, 0, LowerThirdLayouts.MostLineBreaks)); }
    /// <summary>A hex colour, or a brand word: primary, secondary, accent, text, background.</summary>
    public string TextColor { get => _textColor; set => Set(ref _textColor, value ?? ""); }
    /// <summary>System font family; empty = the brand kit's font (or the built-in Inter).</summary>
    public string FontFamily { get => _fontFamily; set => Set(ref _fontFamily, value ?? ""); }

    /// <summary>The file of an Image or Media element.</summary>
    public string Path { get => _path; set => Set(ref _path, value ?? ""); }

    /// <summary>
    /// What a person's photograph covers here; null for none, and then not in the show at all. It counts while <see cref="Path"/> is that
    /// photograph: another file, whoever chose it, is the design's own.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CoveredPicture? Covered { get => _covered; set => Set(ref _covered, value); }

    /// <summary>The design's own file here, whoever's photograph is over it.</summary>
    public string OwnPicture() => Covered is { Own: { } own } covered && covered.Photo == Path ? own : Path;

    /// <summary>A photograph over the design's own picture, in the place of any that was there; "" shows the design's own again.</summary>
    public void Cover(string photo)
    {
        var own = OwnPicture();
        Covered = photo.Length > 0 ? new CoveredPicture(photo, own) : null;
        Path = photo.Length > 0 ? photo : own;
    }

    public FitMode Fit { get => _fit; set => Set(ref _fit, value); }
    /// <summary>A Media element's clip plays silent unless told otherwise — it is b-roll under the words.</summary>
    public bool MediaMute { get => _mediaMute; set => Set(ref _mediaMute, value); }
    public double MediaVolumePct { get => _mediaVolumePct; set => Set(ref _mediaVolumePct, Math.Clamp(value, 0, 125)); }

    public LowerThirdFill Fill { get => _fill; set => Set(ref _fill, value); }
    public string FillColor { get => _fillColor; set => Set(ref _fillColor, value ?? ""); }
    /// <summary>The gradient's second colour.</summary>
    public string FillColor2 { get => _fillColor2; set => Set(ref _fillColor2, value ?? ""); }
    public LowerThirdGradient Gradient { get => _gradient; set => Set(ref _gradient, value); }
    public double CornerPx { get => _cornerPx; set => Set(ref _cornerPx, Math.Clamp(value, 0, 1024)); }
    public double BorderPx { get => _borderPx; set => Set(ref _borderPx, Math.Clamp(value, 0, 64)); }
    public string BorderColor { get => _borderColor; set => Set(ref _borderColor, value ?? ""); }
    /// <summary>The shadow's softness; 0 with an offset is a hard shadow.</summary>
    public double ShadowPx { get => _shadowPx; set => Set(ref _shadowPx, Math.Clamp(value, 0, 128)); }
    public string ShadowColor { get => _shadowColor; set => Set(ref _shadowColor, value ?? ""); }
    public double ShadowDx { get => _shadowDx; set => Set(ref _shadowDx, Math.Clamp(value, -256, 256)); }
    public double ShadowDy { get => _shadowDy; set => Set(ref _shadowDy, Math.Clamp(value, -256, 256)); }
    /// <summary>A soft light around the box (or the letters of a plain text element); a sting's glow brightens it.</summary>
    public double GlowPx { get => _glowPx; set => Set(ref _glowPx, Math.Clamp(value, 0, 128)); }
    public string GlowColor { get => _glowColor; set => Set(ref _glowColor, value ?? ""); }
    /// <summary>A bright run travelling round the box's edge.</summary>
    public bool Chaser { get => _chaser; set => Set(ref _chaser, value); }
    public string ChaserColor { get => _chaserColor; set => Set(ref _chaserColor, value ?? ""); }
    /// <summary>Laps per second; negative runs the other way.</summary>
    public double ChaserSpeed { get => _chaserSpeed; set => Set(ref _chaserSpeed, Math.Clamp(value, -5, 5)); }
    /// <summary>The run's length as a share of the edge, 1–90 %.</summary>
    public double ChaserLengthPct { get => _chaserLengthPct; set => Set(ref _chaserLengthPct, Math.Clamp(value, 1, 90)); }

    /// <summary>A Particles element's scene.</summary>
    public ParticleOptions Particles { get; init; } = new();

    /// <summary>A Fractal element's picture.</summary>
    public FractalOptions Fractal { get; init; } = new();

    /// <summary>The way in, 0 = the start of the in phase, 1 = at rest. Empty = a plain fade.</summary>
    public ShowCollection<LowerThirdKeyframe> In { get; init; } = new();

    /// <summary>The way out, 0 = at rest, 1 = gone. Empty = a plain fade.</summary>
    public ShowCollection<LowerThirdKeyframe> Out { get; init; } = new();

    [JsonIgnore]
    public bool HasBox => Kind == LowerThirdElementKind.Bar || Fill != LowerThirdFill.None
        || (Kind != LowerThirdElementKind.Text && (BorderPx > 0 || GlowPx > 0 || ShadowPx > 0 || ShadowDx != 0 || ShadowDy != 0 || Chaser));

    public LowerThirdElement Clone(bool newId = false)
    {
        var copy = JsonUtil.Clone(this);
        if (newId) copy.Id = Guid.NewGuid().ToString("N");
        return copy;
    }
}

/// <summary>Which release of which package a design is, and what it was when it was taken in. It says nothing of how the title draws.</summary>
public sealed record TitleOrigin
{
    private readonly string _package = "";
    private readonly string _hash = "";
    private readonly string _taken = "";

    /// <summary>What the package is called: titles with one name are releases of one title.</summary>
    public string Package { get => _package; init => _package = value ?? ""; }

    public int Release { get; init; }

    /// <summary>The hash of the package, which is what it is known by.</summary>
    public string Hash { get => _hash; init => _hash = value ?? ""; }

    /// <summary>The design's own hash as it was taken in (<see cref="Export.ExportFingerprint.Edited"/>): another one now is a design that was changed here.</summary>
    public string Taken { get => _taken; init => _taken = value ?? ""; }

    /// <summary>Two releases of one title, by what their packages are called.</summary>
    public bool IsOfOnePackageWith(TitleOrigin other) => string.Equals(Package, other.Package, StringComparison.OrdinalIgnoreCase);

    /// <summary>"release 2 of 'Opening'".</summary>
    public string Words() => string.Create(CultureInfo.InvariantCulture, $"release {Release} of '{Package}'");

    /// <summary>
    /// What a swap calls a title by: its release, while it alone of <paramref name="titles"/>, which are the package's in the show, is that one; else its
    /// name, or its id where the name is not one title's alone, would read as a release, or would not come out of the line as it is.
    /// </summary>
    public static string SwapWord(string id, string name, int release, IReadOnlyCollection<(int Release, string Name)> titles)
        => titles.Count(t => t.Release == release) == 1 ? release.ToString(CultureInfo.InvariantCulture)
            : IsRelease(name, out _) || $" {name}".Contains(" WITH ", StringComparison.OrdinalIgnoreCase) || name.Length == 0 || name != name.Trim()
              || titles.Count(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)) != 1 ? id : name;

    /// <summary>A swap's word that is a release's number, and no title's name.</summary>
    public static bool IsRelease(string word, out int release) => int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out release);
}

/// <summary>
/// A lower third: a box of elements, anchored on the canvas, with a way in, a hold and a way
/// out, and the fields its text elements read (a name, a role, a company, a date, a time).
/// Its own numbers are its main layout, made at 1080 lines and scaled to the canvas; it may hold two more, for square
/// canvases and for tall ones (<see cref="Layouts"/>).
/// </summary>
public sealed class LowerThirdDesign : Observable, ILowerThirdBox
{
    private TitleOrigin? _origin;
    private string _id = Guid.NewGuid().ToString("N");
    private string _name = "Untitled";
    private string _preset = "";
    private double _width = 960;
    private double _height = 220;
    private Anchor9 _anchor = Anchor9.BottomLeft;
    private double _marginX = 60;
    private double _marginY = 60;
    private double _scalePct = 100;
    private int _inMs = 600;
    private int _holdMs = DefaultHoldMs;
    private bool _timed = true;
    private int _outMs = 500;
    private string _personName = "Jane Doe";
    private string _personRole = "Head of Something";
    private string _company = "";
    private string _dateText = "";
    private string _timeText = "";
    private ShowCollection<LowerThirdLayout>? _layouts;

    public string Id { get => _id; set => Set(ref _id, string.IsNullOrWhiteSpace(value) ? _id : value); }
    public string Name { get => _name; set => Set(ref _name, value ?? ""); }
    /// <summary>The preset it started from; a label.</summary>
    public string Preset { get => _preset; set => Set(ref _preset, value ?? ""); }

    /// <summary>The design box, design pixels.</summary>
    public double Width { get => _width; set => Set(ref _width, Math.Clamp(value, 40, 8192)); }
    public double Height { get => _height; set => Set(ref _height, Math.Clamp(value, 20, 4320)); }
    public Anchor9 Anchor { get => _anchor; set => Set(ref _anchor, value); }
    /// <summary>The box's distance from the anchored edges, design pixels.</summary>
    public double MarginX { get => _marginX; set => Set(ref _marginX, Math.Clamp(value, -2048, 4096)); }
    public double MarginY { get => _marginY; set => Set(ref _marginY, Math.Clamp(value, -2048, 4096)); }
    /// <summary>On top of the canvas scale: 100 = the design's own size at 1080 lines.</summary>
    public double ScalePct { get => _scalePct; set => Set(ref _scalePct, Math.Clamp(value, 10, 400)); }

    /// <summary>Round 73: the hold a new design opens with — five seconds on, then it leaves by itself.</summary>
    public const int DefaultHoldMs = 5000;

    /// <summary>The way in takes this long.</summary>
    public int InMs { get => _inMs; set => Set(ref _inMs, Math.Clamp(value, 0, 20000)); }

    /// <summary>
    /// The hold: how long the design stays before it leaves by itself, when <see cref="Timed"/>;
    /// 0 = until hidden whatever the switch says. Five seconds for a new design (round 73) — a
    /// name strap comes on, holds, and goes without a second press; a saved design keeps the hold
    /// it was saved with.
    /// </summary>
    public int HoldMs { get => _holdMs; set => Set(ref _holdMs, Math.Clamp(value, 0, 600000)); }

    /// <summary>
    /// Round 73: the design leaves by itself after its hold (on for a new design). Off, it stays
    /// until hidden and the hold is kept for when it is switched back on — the number is not lost
    /// by unticking. A run can override both: LT n FOR s, LT n STAY (<see cref="LowerThirdsConfig.RunHoldMs"/>).
    /// </summary>
    public bool Timed { get => _timed; set => Set(ref _timed, value); }

    /// <summary>The hold the clock uses: the design's own when it is timed, 0 (until hidden) otherwise.</summary>
    [JsonIgnore]
    public int EffectiveHoldMs => _timed && _holdMs > 0 ? _holdMs : 0;

    /// <summary>The hold in seconds, for the page's field (0.5 s steps; 0 = until hidden).</summary>
    [JsonIgnore]
    public double HoldSeconds
    {
        get => _holdMs / 1000.0;
        set
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return;
            HoldMs = (int)Math.Round(Math.Clamp(value, 0, 600) * 1000);
            Raise(nameof(HoldSeconds));
        }
    }

    public int OutMs { get => _outMs; set => Set(ref _outMs, Math.Clamp(value, 0, 20000)); }

    public string PersonName
    {
        get => _personName;
        set
        {
            if (Set(ref _personName, value ?? "")) Raise(nameof(ChipText));
        }
    }
    public string PersonRole { get => _personRole; set => Set(ref _personRole, value ?? ""); }
    /// <summary>Empty = the brand kit's company name.</summary>
    public string Company { get => _company; set => Set(ref _company, value ?? ""); }
    /// <summary>Empty = today's date, live.</summary>
    public string DateText { get => _dateText; set => Set(ref _dateText, value ?? ""); }
    /// <summary>Empty = the time of day, live.</summary>
    public string TimeText { get => _timeText; set => Set(ref _timeText, value ?? ""); }

    public ShowCollection<LowerThirdElement> Elements { get; init; } = new();

    /// <summary>
    /// The layouts beside the main one, asked for through <see cref="LowerThirdLayouts"/>; null when there is none, and then
    /// not in the show at all, so a design without any keeps its bytes. Set an empty list and add to it: what a list already
    /// holds when it is set here is not watched for edits.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ShowCollection<LowerThirdLayout>? Layouts { get => _layouts; set => Set(ref _layouts, value); }

    /// <summary>The package's release it was taken in from; null for a design that was drawn here, and then not in the show at all.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TitleOrigin? Origin { get => _origin; set => Set(ref _origin, value); }

    /// <summary>In, hold and out together, ms (the hold counts only when it ends by itself).</summary>
    [JsonIgnore]
    public int TotalMs => InMs + EffectiveHoldMs + OutMs;

    private bool _isOnAir;
    private string _onAirText = "";

    /// <summary>Runtime tally: this design is on screen right now (never saved).</summary>
    [JsonIgnore]
    public bool IsOnAir
    {
        get => _isOnAir;
        set
        {
            if (Set(ref _isOnAir, value)) Raise(nameof(ChipText));
        }
    }

    /// <summary>Runtime tally: "ON AIR", "ARRIVING", "LEAVING", or "" (never saved).</summary>
    [JsonIgnore]
    public string OnAirText
    {
        get => _onAirText;
        set
        {
            if (Set(ref _onAirText, value ?? "")) Raise(nameof(ChipText));
        }
    }

    private bool _isInPreview;
    private string _previewText = "";
    private bool _isDefault;

    /// <summary>Runtime tally: this design is in the preview — the PREVIEW pane, the multiview's Preview tile — for a sign-off (never saved).</summary>
    [JsonIgnore]
    public bool IsInPreview
    {
        get => _isInPreview;
        set
        {
            if (Set(ref _isInPreview, value)) Raise(nameof(ChipText));
        }
    }

    /// <summary>Runtime tally: "IN PREVIEW", "ARRIVING", "LEAVING", or "" (never saved).</summary>
    [JsonIgnore]
    public string PreviewText
    {
        get => _previewText;
        set
        {
            if (Set(ref _previewText, value ?? "")) Raise(nameof(ChipText));
        }
    }

    /// <summary>
    /// The Show panel chip's second line: the tally while the design is on air (first) or in the
    /// preview, else the name the design carries — who a press would put on screen.
    /// </summary>
    [JsonIgnore]
    public string ChipText => _isOnAir && _onAirText.Length > 0 ? _onAirText
        : _isInPreview && _previewText.Length > 0 ? _previewText
        : _personName;

    /// <summary>Runtime tally: this is the show's default design — the one a person goes into when no design is named (never saved; the config keeps the id).</summary>
    [JsonIgnore]
    public bool IsDefault { get => _isDefault; set => Set(ref _isDefault, value); }

    /// <summary>A copy with an id of its own is a title of its own, and of no release.</summary>
    public LowerThirdDesign Clone(bool newId = true)
    {
        var copy = JsonUtil.Clone(this);
        if (newId)
        {
            copy.Origin = null;
            copy.Id = Guid.NewGuid().ToString("N");
            foreach (var e in copy.Elements)
            {
                var was = e.Id;
                e.Id = Guid.NewGuid().ToString("N");
                foreach (var layout in copy.Layouts ?? Enumerable.Empty<LowerThirdLayout>())
                {
                    foreach (var place in layout?.Places ?? Enumerable.Empty<LowerThirdPlace>())
                    {
                        if (place?.ElementId == was) place.ElementId = e.Id;
                    }
                }
            }
        }
        return copy;
    }
}

/// <summary>
/// A person — or a line of information — the library keeps ready: recalled into any design it
/// fills the name, the role and the company the design's text elements read, and puts its
/// picture into the design's picture element. Never drawn on its own; a design is the look.
/// </summary>
public sealed class LowerThirdEntry : Observable
{
    private string _id = Guid.NewGuid().ToString("N");
    private string _name = "";
    private string _role = "";
    private string _company = "";
    private string _photo = "";
    private string _note = "";
    private string? _sheetId;
    private int? _hereAtLoss;
    private bool _holdBack;

    /// <summary>The desk's own id, which a cue holds.</summary>
    public string Id { get => _id; set => Set(ref _id, string.IsNullOrWhiteSpace(value) ? _id : value); }

    /// <summary>What the Name element shows: a person, or a headline ("Doors open 19:00").</summary>
    public string Name { get => _name; set => Set(ref _name, value ?? ""); }

    /// <summary>What the Role element shows: a job title, a second line.</summary>
    public string Role
    {
        get => _role;
        set
        {
            if (Set(ref _role, value ?? ""))
            {
                Raise(nameof(Summary));
                Raise(nameof(ChipText));
            }
        }
    }

    /// <summary>What the Company element shows; empty = the brand kit's company.</summary>
    public string Company
    {
        get => _company;
        set
        {
            if (Set(ref _company, value ?? "")) Raise(nameof(Summary));
        }
    }

    /// <summary>A headshot or a badge file for the design's picture element; empty shows the design's own.</summary>
    public string Photo { get => _photo; set => Set(ref _photo, value ?? ""); }

    /// <summary>For the operator: pronunciation, the session, anything — never drawn.</summary>
    public string Note { get => _note; set => Set(ref _note, value ?? ""); }

    /// <summary>
    /// Their id in the people sheet (<see cref="PersonIds"/>), as it was given; null for none, and then a saved show says
    /// nothing of it. It stays theirs when the list is sorted, and names their folder in an export.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SheetId { get => _sheetId; set => Set(ref _sheetId, string.IsNullOrWhiteSpace(value) ? null : value.Trim()); }

    /// <summary>
    /// They are on no contact sheet of a delivery package, which is shown around before the show: it says how many are held back, never
    /// who. The desk, STATE and the phone's page have them as anybody, because the operator must be able to call them. No is written to no show.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HoldBack { get => _holdBack; set => Set(ref _holdBack, value); }

    /// <summary>
    /// The first of the show's losses they were in the list for (<see cref="LostPerson.Loss"/>): whoever left then is not them. Null for
    /// whoever came after the last of them, and then a saved show says nothing of it.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? HereAtLoss { get => _hereAtLoss; set => Set(ref _hereAtLoss, value); }

    /// <summary>"Chief Executive · Acme Ltd" — the role and the company, whichever are there.</summary>
    [JsonIgnore]
    public string Summary
    {
        get
        {
            var parts = new List<string>(2);
            if (Role.Length > 0) parts.Add(Role);
            if (Company.Length > 0) parts.Add(Company);
            return string.Join(" · ", parts);
        }
    }

    /// <summary>"Alex Morgan, Chair, Acme Ltd" — what a line says of somebody whose name alone does not say who they are.</summary>
    [JsonIgnore]
    public string InFull => string.Join(", ", new[] { Name.Trim(), Role.Trim(), Company.Trim() }.Where(w => w.Length > 0));

    /// <summary>The same role and company, whatever their case.</summary>
    internal bool HasWordsOf(LowerThirdEntry other)
        => string.Equals(Role.Trim(), other.Role.Trim(), StringComparison.OrdinalIgnoreCase) && string.Equals(Company.Trim(), other.Company.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>Of two who have one name: nothing the screen shows tells them apart.</summary>
    internal bool LooksLike(LowerThirdEntry other) => HasWordsOf(other) && string.Equals(Photo.Trim(), other.Photo.Trim(), StringComparison.OrdinalIgnoreCase);

    private bool _isOnAir;
    private string _onAirText = "";
    private bool _isInPreview;
    private string _previewText = "";

    /// <summary>Runtime tally: the design on screen carries this person's name right now (never saved).</summary>
    [JsonIgnore]
    public bool IsOnAir
    {
        get => _isOnAir;
        set
        {
            if (Set(ref _isOnAir, value)) Raise(nameof(ChipText));
        }
    }

    /// <summary>Runtime tally: "ON AIR · Neon", "ARRIVING · Neon", "LEAVING · Neon" — the phase and the design — or "" (never saved).</summary>
    [JsonIgnore]
    public string OnAirText
    {
        get => _onAirText;
        set
        {
            if (Set(ref _onAirText, value ?? "")) Raise(nameof(ChipText));
        }
    }

    /// <summary>Runtime tally: the design in the preview carries this person's name (never saved).</summary>
    [JsonIgnore]
    public bool IsInPreview
    {
        get => _isInPreview;
        set
        {
            if (Set(ref _isInPreview, value)) Raise(nameof(ChipText));
        }
    }

    /// <summary>Runtime tally: "IN PREVIEW · Neon" and the phases, or "" (never saved).</summary>
    [JsonIgnore]
    public string PreviewText
    {
        get => _previewText;
        set
        {
            if (Set(ref _previewText, value ?? "")) Raise(nameof(ChipText));
        }
    }

    private string _nameTrouble = "";

    /// <summary>Runtime: what the last read of the names found wrong with this person on this machine, or "" (never saved, never published).</summary>
    [JsonIgnore]
    public string NameTrouble { get => _nameTrouble; set => Set(ref _nameTrouble, value ?? ""); }

    /// <summary>The Show panel chip's second line: the tally while on air (first) or in the preview, else the role.</summary>
    [JsonIgnore]
    public string ChipText => _isOnAir && _onAirText.Length > 0 ? _onAirText
        : _isInPreview && _previewText.Length > 0 ? _previewText
        : _role;

    /// <summary>A copy; with an id of its own it is somebody else, and has none of the sheet's.</summary>
    public LowerThirdEntry Clone(bool newId = false)
    {
        var copy = JsonUtil.Clone(this);
        if (!newId) return copy;
        copy.Id = Guid.NewGuid().ToString("N");
        copy.SheetId = null;
        return copy;
    }
}

/// <summary>The show's lower thirds: the designs, the library of people, which design is on air since when, and the show's default design.</summary>
public sealed class LowerThirdsConfig : Observable
{
    private string _activeId = "";
    private string _defaultDesignId = "";
    private DateTime? _shownAtUtc;
    private DateTime? _hiddenAtUtc;
    private int _runHoldMs;
    private ShowCollection<LostPerson>? _lost;

    public ShowCollection<LowerThirdDesign> Designs { get; init; } = new();

    /// <summary>
    /// Round 73: this run's hold, over the design's own — LT n FOR s sets it in milliseconds, LT n
    /// STAY sets −1 (until hidden this run), a plain show leaves it 0 (the design's own hold). Kept
    /// with the instants: a run is the design, the moment it was shown, and how long it was asked
    /// to stay.
    /// </summary>
    public int RunHoldMs { get => _runHoldMs; set => Set(ref _runHoldMs, Math.Clamp(value, -1, 600000)); }

    /// <summary>The library: people and lines ready to recall into any design, in the page's order (the remote's PERSON n).</summary>
    public ShowCollection<LowerThirdEntry> Entries { get; init; } = new();

    /// <summary>
    /// Whoever a cue or a device's line is to be picked again for, as they were; null when there is none, and then not in the
    /// show at all.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ShowCollection<LostPerson>? Lost { get => _lost; set => Set(ref _lost, value); }

    /// <summary>The most people <see cref="Lost"/> holds; past it the one lost first is let go, and their word is nobody's for good.</summary>
    public const int MostLost = 1000;

    /// <summary>The design on air (or last on air).</summary>
    public string ActiveId { get => _activeId; set => Set(ref _activeId, value ?? ""); }

    /// <summary>
    /// The show's default design (★): once a style is chosen it usually serves the whole show,
    /// so PERSON n, the PEOPLE chips and a cue that names a person but no design put the next
    /// name into this one when none is on air. Empty (or a deleted id) = the first design.
    /// </summary>
    public string DefaultDesignId { get => _defaultDesignId; set => Set(ref _defaultDesignId, value ?? ""); }

    /// <summary>The default design resolved: the ★ one, else the first; null when the show has none.</summary>
    [JsonIgnore]
    public LowerThirdDesign? DefaultDesign => (DefaultDesignId.Length > 0 ? Find(DefaultDesignId) : null) ?? Designs.FirstOrDefault();

    /// <summary>
    /// Puts a design into the list: the one with the same id is replaced in place (its row keeps
    /// its number, and an air copy keeps its instants because those live here, not on the design);
    /// a new id is appended. Returns the instance now in the list.
    /// </summary>
    public LowerThirdDesign Put(LowerThirdDesign design)
    {
        for (var i = 0; i < Designs.Count; i++)
        {
            if (Designs[i].Id != design.Id) continue;
            if (!ReferenceEquals(Designs[i], design)) Designs[i] = design;
            return design;
        }
        Designs.Add(design);
        return design;
    }

    /// <summary>Two designs that would draw the same thing: every saved field equal (the runtime tallies are not compared).</summary>
    public static bool SameDesign(LowerThirdDesign a, LowerThirdDesign b)
        => ReferenceEquals(a, b) || JsonUtil.Serialize(a) == JsonUtil.Serialize(b);

    /// <summary>
    /// The same run as another config's: the same design shown at the same instant. An edited
    /// state that was cloned from the program carries the program's run — that is a mirror, not a
    /// preview of its own; a preview is a run the program does not have.
    /// </summary>
    public bool IsSameRunAs(LowerThirdsConfig other)
        => ReferenceEquals(this, other) || (ActiveId == other.ActiveId && ShownAtUtc == other.ShownAtUtc);

    /// <summary>When the active design was shown (the master clock's wall time); null = never.</summary>
    public DateTime? ShownAtUtc { get => _shownAtUtc; set => Set(ref _shownAtUtc, value); }

    /// <summary>When it was told to leave; null while it stays.</summary>
    public DateTime? HiddenAtUtc { get => _hiddenAtUtc; set => Set(ref _hiddenAtUtc, value); }

    [JsonIgnore]
    public LowerThirdDesign? Active => Find(ActiveId);

    /// <summary>Shown and not told to leave (it may still be leaving by itself after its hold).</summary>
    [JsonIgnore]
    public bool IsShowing => Active is not null && ShownAtUtc is not null && HiddenAtUtc is null;

    /// <summary>The show's other titles of this one's package, each with the word a swap takes for it; none for one that was drawn here.</summary>
    public IReadOnlyList<(LowerThirdDesign Design, string Word)> OtherReleasesOf(LowerThirdDesign design)
    {
        if (design.Origin is not { } mine) return Array.Empty<(LowerThirdDesign, string)>();
        var titles = TitlesOf(mine);
        return Designs.Where(d => d != design && d.Origin?.IsOfOnePackageWith(mine) == true).Select(d => (d, TitleOrigin.SwapWord(d.Id, d.Name, d.Origin!.Release, titles))).ToList();
    }

    /// <summary>
    /// The word that brings the release that stands at <paramref name="title"/> now, for a swap that was done with the title whose id is <paramref name="other"/>: that place has
    /// the release that left. A word that is no such id, or names a title that is gone, stays as it is.
    /// </summary>
    public string SwapWordAfter(string title, string other)
        => Find(title)?.Origin is { } came && Designs.FirstOrDefault(d => d.Id == other) is { } place ? TitleOrigin.SwapWord(place.Id, place.Name, came.Release, TitlesOf(came)) : other;

    private List<(int Release, string Name)> TitlesOf(TitleOrigin package)
        => Designs.Where(d => d.Origin?.IsOfOnePackageWith(package) == true).Select(d => (d.Origin!.Release, d.Name)).ToList();

    /// <summary>A design by id, then by name (case-insensitive), then by 1-based number.</summary>
    public LowerThirdDesign? Find(string idOrName)
    {
        if (string.IsNullOrWhiteSpace(idOrName)) return null;
        foreach (var d in Designs)
        {
            if (d.Id == idOrName) return d;
        }
        foreach (var d in Designs)
        {
            if (string.Equals(d.Name, idOrName, StringComparison.OrdinalIgnoreCase)) return d;
        }
        if (int.TryParse(idOrName, out var n) && n >= 1 && n <= Designs.Count) return Designs[n - 1];
        return null;
    }

    /// <summary>
    /// A library entry by id, then by name (case-insensitive), then by the sheet's id behind its prefix ("id-1042"), then by 1-based
    /// number (page order). A name that is several people's whom the screen would tell apart is nobody (<see cref="IsSeverals"/>).
    /// The word of somebody who had left the list, or the id they had here, is theirs while the list holds them again (<see cref="LostPerson.In"/>).
    /// </summary>
    public LowerThirdEntry? FindEntry(string idOrName)
    {
        if (string.IsNullOrWhiteSpace(idOrName)) return null;
        var key = idOrName.Trim();
        foreach (var e in Entries)
        {
            if (e.Id == key) return e;
        }
        if (Entries.FirstOrDefault(e => HasName(e, key)) is { } called) return IsSeverals(key) ? null : called;
        if (PersonIds.IsWord(key))
        {
            foreach (var e in Entries)
            {
                if (PersonIds.Same(e.SheetId, key[PersonIds.Prefix.Length..])) return e;
            }
        }
        if (int.TryParse(key, out var n) && n >= 1 && n <= Entries.Count) return Entries[n - 1];
        return LostBy(key)?.In(Entries);
    }

    /// <summary>Whom a word stands for who had left the list: the word their lines hold, or the desk's id they had; null for nobody, and where it is two people's.</summary>
    public LostPerson? LostBy(string word)
    {
        var said = (Lost ?? Enumerable.Empty<LostPerson>()).Where(l => l.IsSaidBy(word.Trim())).Take(2).ToList();
        return said.Count == 1 ? said[0] : null;
    }

    /// <summary>
    /// Keeps who somebody was, for the lines that showed them; the word those lines hold from here on. A name with a mark in it is
    /// not kept, for the letters that were there may be anybody's: its word is nobody's for good.
    /// </summary>
    /// <param name="id">The desk's id they had.</param>
    /// <param name="namesakes">Whoever else had their name.</param>
    /// <param name="loss">Which loss it is (<see cref="NextLoss"/>); everybody who left together has one.</param>
    public string Lose(LowerThirdEntry person, string id, IEnumerable<LowerThirdEntry> namesakes, int loss)
    {
        if (NameFit.HoldsMarks(person.Name)) return LostPerson.Nobody(person.Name);
        var lost = LostPerson.Of(person, id, namesakes, loss);
        Lost ??= new ShowCollection<LostPerson>();
        for (var i = Lost.Count - 1; i >= 0; i--)
        {
            if (Lost[i].Id == id) Lost.RemoveAt(i);
        }
        while (Lost.Count >= MostLost) Lost.RemoveAt(0);
        Lost.Add(lost);
        return lost.Word;
    }

    /// <summary>The number of the next loss: past every one the show knows of.</summary>
    public int NextLoss() => 1 + Math.Max((Lost ?? Enumerable.Empty<LostPerson>()).Select(l => l.Loss).DefaultIfEmpty().Max(), Entries.Select(e => e.HereAtLoss ?? 0).DefaultIfEmpty().Max());

    /// <summary>
    /// The word that <see cref="FindEntry"/> takes for this person and for nobody else, as a cue sheet, a recorded line and a
    /// menu write it: the name while they alone have it, else the desk's own id. The sheet's id would read better and is not
    /// theirs for good: a sheet numbered anew gives it to somebody else, and a line that has left the desk would go with it.
    /// </summary>
    public string WordFor(LowerThirdEntry person)
        => !IsShared(person.Name) && ReferenceEquals(FindEntry(person.Name), person) ? person.Name : person.Id;

    /// <summary><see cref="WordFor"/> of everybody, in the page's order: the list is read once, however many there are.</summary>
    public IReadOnlyList<string> Words()
    {
        var ids = Entries.Select(e => e.Id).ToHashSet(StringComparer.Ordinal);
        var called = Entries.CountBy(e => e.Name.Trim(), StringComparer.OrdinalIgnoreCase).ToDictionary(StringComparer.OrdinalIgnoreCase);
        return Entries.Select(e => e.Name.Trim() is { Length: > 0 } name && called[name] == 1 && (!ids.Contains(name) || e.Id == name) ? e.Name : e.Id).ToList();
    }

    /// <summary>How many people of the library have this name, by the letters alone.</summary>
    public int PeopleCalled(string name)
        => Entries.Count(e => string.Equals(e.Name.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase));

    private bool IsShared(string name) => PeopleCalled(name) > 1;

    /// <summary>
    /// The word is a name that several people here have, and their role, company or picture differ: it does not say who goes on
    /// the air. Where all of that is the same, whichever it finds looks the same.
    /// </summary>
    public bool IsSeverals(string word)
    {
        var key = word.Trim();
        if (key.Length == 0 || Entries.Any(e => e.Id == key)) return false;
        var called = Entries.Where(e => HasName(e, key)).ToList();
        return called.Exists(e => !e.LooksLike(called[0]));
    }

    private static bool HasName(LowerThirdEntry e, string key) => string.Equals(e.Name.Trim(), key, StringComparison.OrdinalIgnoreCase);

    /// <summary>Why a word finds nobody, as a refusal, a cue's row and its check say it.</summary>
    public string WhyNobody(string word)
        => (LostPerson.NameIn(word) ?? LostBy(word)?.Name) is { } gone
            ? $"'{gone}' is not surely in the list any more: pick them again, or read a sheet that has them"
            : IsSeverals(word)
            ? $"{PeopleCalled(word)} people are called '{word.Trim()}', and the name does not say which: pick the one you mean, or record the line again"
            : $"'{word}' is not in the lower-thirds library";

    /// <summary>A person as a line that names them says it: the name, and the role and company beside it where somebody else has the name.</summary>
    public string Called(LowerThirdEntry person) => IsShared(person.Name) ? person.InFull : person.Name;

    /// <summary>
    /// The design carries this person: its name field reads the entry's name (any case, spaces
    /// trimmed) — what the screen shows, whichever way the person got there (a chip, a cue, the
    /// wire, a hand edit). A name typed over by hand is nobody's.
    /// </summary>
    public static bool Carries(LowerThirdDesign? design, LowerThirdEntry entry)
        => design is not null
           && entry.Name.Trim().Length > 0
           && string.Equals(design.PersonName.Trim(), entry.Name.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The library entry a design carries: the one whose name it reads. Of several of one name it is the one whose role and
    /// company it reads too, and nobody when that is none of them or more than one: a light on the wrong person is worse than none.
    /// Null as well for no design, no name, and a name that is nobody's.
    /// </summary>
    public static LowerThirdEntry? PersonOf(LowerThirdDesign? design, IEnumerable<LowerThirdEntry> entries)
    {
        if (design is null || design.PersonName.Trim().Length == 0) return null;
        LowerThirdEntry? called = null, whole = null;
        var (names, wholes) = (0, 0);
        foreach (var e in entries)
        {
            if (!Carries(design, e)) continue;
            called = e;
            names++;
            if (!string.Equals(design.PersonRole, e.Role, StringComparison.Ordinal) || !string.Equals(design.Company, e.Company, StringComparison.Ordinal)) continue;
            whole = e;
            wholes++;
        }
        return names == 1 ? called : wholes == 1 ? whole : null;
    }

    private static readonly string[] PhotoWords = { "photo", "headshot", "picture", "portrait", "face", "mug" };

    /// <summary>
    /// The element a person's picture goes into: the first Image element whose name says so
    /// (photo, headshot, picture, portrait), else the first Image element; null when the design has none.
    /// </summary>
    public static LowerThirdElement? PhotoElement(LowerThirdDesign design)
    {
        LowerThirdElement? first = null;
        foreach (var e in design.Elements)
        {
            if (e.Kind != LowerThirdElementKind.Image) continue;
            first ??= e;
            if (SaysPhoto(e.Name)) return e;
        }
        return first;
    }

    /// <summary>The name of an element says that a person's picture goes into it.</summary>
    internal static bool SaysPhoto(string name) => Array.Exists(PhotoWords, word => name.Contains(word, StringComparison.OrdinalIgnoreCase));

    /// <summary>The file is somebody's of the library, by its name: the folder it is in may be another machine's.</summary>
    internal bool IsAPhotograph(string path) => Path.GetFileName(path) is { Length: > 0 } name && Entries.Any(e => Path.GetFileName(e.Photo) == name);

    /// <summary>
    /// Puts an entry into a design: the name, the role and the company its text elements read
    /// (an empty company lets the brand kit's through), and the photo into the picture element,
    /// which shows the design's own picture when the entry has none. Returns the element that
    /// took the photo, or null (no photo, or no picture element to take it).
    /// </summary>
    public static LowerThirdElement? Fill(LowerThirdDesign design, LowerThirdEntry entry)
    {
        design.PersonName = entry.Name;
        design.PersonRole = entry.Role;
        design.Company = entry.Company;
        return PutFace(design, entry.Photo);
    }

    /// <summary>The picture of whoever a design's words name, as the list has them, else the design's own: for words that did not come from the list.</summary>
    public void FaceByWords(LowerThirdDesign design) => PutFace(design, PersonOf(design, Entries)?.Photo ?? "");

    /// <summary>A photograph into the picture element and out of every other: where it goes is told by names, which change. "" takes it out of them all.</summary>
    internal static LowerThirdElement? PutFace(LowerThirdDesign design, string photo)
    {
        var picture = PhotoElement(design);
        foreach (var e in design.Elements) e.Cover(e == picture ? photo : "");
        return photo.Length > 0 ? picture : null;
    }

    /// <summary>
    /// Puts a design on air now (showing it again restarts its way in). <paramref name="runHoldMs"/>
    /// is this run's hold over the design's own: 0 the design's, a number of milliseconds, −1 stay
    /// until hidden (round 73).
    /// </summary>
    public void Show(LowerThirdDesign design, DateTime utcNow, int runHoldMs = 0)
    {
        ActiveId = design.Id;
        HiddenAtUtc = null;
        RunHoldMs = runHoldMs;
        ShownAtUtc = utcNow;
    }

    /// <summary>Tells the design on air to leave now; nothing to do when nothing is on.</summary>
    public void Hide(DateTime utcNow)
    {
        if (ShownAtUtc is null || HiddenAtUtc is not null) return;
        HiddenAtUtc = utcNow;
    }
}
