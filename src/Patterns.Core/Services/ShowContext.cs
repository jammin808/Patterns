using System.Text.Json;
using System.Text.Json.Serialization;

namespace Patterns.Core.Services;

/// <summary>Round 87: who a context is from — its kind on the show network, its id, its name.</summary>
public sealed record ShowContextNode
{
    [JsonPropertyName("t")] public string Kind { get; init; } = "";
    [JsonPropertyName("id")] public string Id { get; init; } = "";
    [JsonPropertyName("name")] public string Name { get; init; } = "";
}

/// <summary>One thing of a node, in the Eye's words: what it is, what it is called, its light and its state.</summary>
public sealed record ShowContextItem
{
    [JsonPropertyName("id")] public string Id { get; init; } = "";
    [JsonPropertyName("kind")] public string Kind { get; init; } = "";
    [JsonPropertyName("label")] public string Label { get; init; } = "";
    [JsonPropertyName("light")] public string Light { get; init; } = "grey";
    [JsonPropertyName("state")] public string State { get; init; } = "";
}

/// <summary>One link between two of a node's things, with the word between them and its light.</summary>
public sealed record ShowContextLink
{
    [JsonPropertyName("from")] public string From { get; init; } = "";
    [JsonPropertyName("to")] public string To { get; init; } = "";
    [JsonPropertyName("kind")] public string Kind { get; init; } = "";
    [JsonPropertyName("light")] public string Light { get; init; } = "grey";
}

/// <summary>A journal line in plain words, at a Unix millisecond.</summary>
public sealed record ShowContextLine
{
    [JsonPropertyName("at")] public long At { get; init; }
    [JsonPropertyName("text")] public string Text { get; init; } = "";
}

/// <summary>A verb a peer (or an assistant) may propose, with its risk — "high" is never pre-ticked by any assistant.</summary>
public sealed record ShowContextCommand
{
    [JsonPropertyName("verb")] public string Verb { get; init; } = "";

    /// <summary>"low", "review" or "high". A row read with no risk is unknown, and a reader reads unknown as high (<see cref="ShowContext.NormalRisk"/>).</summary>
    [JsonPropertyName("risk")] public string Risk { get; init; } = "";
    [JsonPropertyName("words")] public string Words { get; init; } = "";
}

/// <summary>A peer one hop away, as the node holding the context sees it: its light and headline, never its peers.</summary>
public sealed record ShowContextPeer
{
    [JsonPropertyName("t")] public string Kind { get; init; } = "";
    [JsonPropertyName("id")] public string Id { get; init; } = "";
    [JsonPropertyName("name")] public string Name { get; init; } = "";
    [JsonPropertyName("light")] public string Light { get; init; } = "grey";
    [JsonPropertyName("headline")] public string Headline { get; init; } = "";

    /// <summary>§6: <c>live</c>, <c>stale</c> or <c>gone</c> by its hello's age (§2); "" when no hello names it.</summary>
    [JsonPropertyName("heard")] public string Heard { get; init; } = "";

    /// <summary>§6: the carrier of a link LINK verified to or from that node (13.1, 13.16.4), or <c>ws</c> for a node link on this node's <c>/ws</c>; "" otherwise.</summary>
    [JsonPropertyName("link")] public string Link { get; init; } = "";

    /// <summary>§6: what proves the row's light and headline now — <c>key</c>, <c>operator</c> or <c>none</c> — or "" when only a hello named the node.</summary>
    [JsonPropertyName("verified")] public string Verified { get; init; } = "";
}

/// <summary>
/// Show Bus 1.3 §6 P2: one PeerLink this node holds as connector, as its context publishes it — the item's name after
/// <c>link:</c>, its label, its use K (<c>controls</c>, <c>follows</c> or <c>sends</c>) and the link's record (13.16.3).
/// </summary>
public sealed record ShowContextPeerLink(string Name, string Label, string Use, LinkRecord Record)
{
    /// <summary>The item's id: <c>link:</c> and the name.</summary>
    public string ItemId => "link:" + Name;

    /// <summary>
    /// The Stagewatch link as a context publishes it: item <c>link:stagewatch</c>, labelled by the Stagewatch its record names, its use
    /// <c>follows</c> (it reads the Stagewatch's state and context); null while the link is off, when there is nothing to publish.
    /// </summary>
    public static ShowContextPeerLink? Stagewatch(LinkRecord? record)
        => record is { IsOn: true } r
            ? new ShowContextPeerLink("stagewatch", r.PeerName == StageFollow.Unnamed ? "Stagewatch link" : "Stagewatch " + r.PeerName, "follows", r)
            : null;
}

/// <summary>
/// Round 87 (Show Bus 1.1, docs/SHOWBUS.md §6): what any app's assistant — or another app's Eye — needs to understand
/// a node: its light, its headline computed from the facts (no model), its things and their links in the Eye's
/// vocabulary, its last journal lines, the verbs a peer may propose with their risk, and the peers it hears one hop
/// away. The same shape from Stagewatch, Patterns and AGMessage; no secrets and no private content in any of them.
/// </summary>
public sealed record ShowContext
{
    public const int Version = 1;
    public const int MaxRecent = 20;
    public const int MaxItems = 200;

    /// <summary>The most of a peer's commands this reader keeps (Show Bus 1.3 §14 <c>context.commands</c>), in the order sent.</summary>
    public const int MaxCommands = 256;

    /// <summary>The longest verb this reader keeps (§14 <c>context.verb.chars</c>): a longer one is dropped whole, never cut.</summary>
    public const int MaxVerbChars = 512;

    /// <summary>The longest <c>words</c> this reader keeps (§14 <c>context.words.chars</c>): longer words are cut here.</summary>
    public const int MaxWordsChars = 512;

    [JsonPropertyName("v")] public int V { get; init; } = Version;
    [JsonPropertyName("node")] public ShowContextNode Node { get; init; } = new();
    [JsonPropertyName("at")] public long At { get; init; }
    [JsonPropertyName("light")] public string Light { get; init; } = "grey";
    [JsonPropertyName("headline")] public string Headline { get; init; } = "";
    [JsonPropertyName("items")] public IReadOnlyList<ShowContextItem> Items { get; init; } = Array.Empty<ShowContextItem>();
    [JsonPropertyName("links")] public IReadOnlyList<ShowContextLink> Links { get; init; } = Array.Empty<ShowContextLink>();
    [JsonPropertyName("recent")] public IReadOnlyList<ShowContextLine> Recent { get; init; } = Array.Empty<ShowContextLine>();
    [JsonPropertyName("commands")] public IReadOnlyList<ShowContextCommand> Commands { get; init; } = Array.Empty<ShowContextCommand>();
    [JsonPropertyName("peers")] public IReadOnlyList<ShowContextPeer> Peers { get; init; } = Array.Empty<ShowContextPeer>();

    /// <summary>
    /// How many of the sender's commands this reader did not keep (§6: a verb is kept whole or dropped, and counted): a
    /// verb that is empty or over <see cref="MaxVerbChars"/>, or one past the <see cref="MaxCommands"/>th kept. Never
    /// written: it is what this desk read, not what the sender said.
    /// </summary>
    [JsonIgnore] public int CommandsDropped { get; init; }

    /// <summary>
    /// How many of the sender's links this reader refused (§6): a link one of whose ends names another node and breaks the end's shape
    /// (<see cref="EyeNetwork.TryEnd"/>) — a reader never guesses which node a broken end meant. Never written.
    /// </summary>
    [JsonIgnore] public int LinksRefused { get; init; }

    /// <summary>Whether a link's ends are ones this reader reads: its own item ids, or a cross-node end of §6's shape.</summary>
    private static bool EndsRead(ShowContextLink l)
        => (l.From ?? "").Length > 0 && (l.To ?? "").Length > 0
           && (!EyeNetwork.IsEnd(l.From) || EyeNetwork.TryEnd(l.From, out _)) && (!EyeNetwork.IsEnd(l.To) || EyeNetwork.TryEnd(l.To, out _));

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = false };

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    /// <summary>A context another app sent, or null when it is not one. Bounded: a peer cannot hand the Eye ten thousand nodes.</summary>
    public static ShowContext? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > 512 * 1024) return null;
        try
        {
            var c = JsonSerializer.Deserialize<ShowContext>(json, Options);
            // A sender may write an explicit null where a word belongs: every word is read as "" from here on, so no reader of what
            // this returns meets a null (a context is read off another machine's wire, and a reader that throws on it fails open).
            if (c is null || c.Node is null || (c.Node.Kind ?? "").Length == 0) return null;
            var (commands, dropped) = KeptCommands(c.Commands);
            return c with
            {
                Node = c.Node with { Kind = c.Node.Kind ?? "", Id = c.Node.Id ?? "", Name = c.Node.Name ?? "" },
                Light = NormalLight(c.Light),
                Headline = c.Headline ?? "",
                Items = (c.Items ?? Array.Empty<ShowContextItem>()).Where(i => i is not null && (i.Id ?? "").Length > 0).Take(MaxItems)
                    .Select(i => i with { Kind = i.Kind ?? "", Label = i.Label ?? "", State = i.State ?? "", Light = NormalLight(i.Light) }).ToList(),
                Links = (c.Links ?? Array.Empty<ShowContextLink>()).Where(l => l is not null && EndsRead(l)).Take(MaxItems * 2).Select(l => l with { Kind = l.Kind ?? "", Light = NormalLight(l.Light) }).ToList(),
                LinksRefused = (c.Links ?? Array.Empty<ShowContextLink>()).Count(l => l is not null && !EndsRead(l)),
                Recent = (c.Recent ?? Array.Empty<ShowContextLine>()).Where(r => r is not null).TakeLast(MaxRecent).Select(r => r with { Text = r.Text ?? "" }).ToList(),
                Commands = commands,
                CommandsDropped = dropped,
                Peers = (c.Peers ?? Array.Empty<ShowContextPeer>()).Where(x => x is not null).Take(32)
                    .Select(x => x with { Kind = x.Kind ?? "", Id = x.Id ?? "", Name = x.Name ?? "", Headline = x.Headline ?? "", Heard = x.Heard ?? "", Link = x.Link ?? "", Verified = x.Verified ?? "", Light = NormalLight(x.Light) }).ToList(),
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// A peer's commands as this reader keeps them (§6): in the order sent, each verb whole or dropped — empty or over
    /// <see cref="MaxVerbChars"/> — and the first <see cref="MaxCommands"/> of what is left kept; words cut at
    /// <see cref="MaxWordsChars"/>; a risk that is not low, review or high — none at all included — read as high, as an
    /// unknown line is rated (§11).
    /// Returns what was kept and how many were not.
    /// </summary>
    public static (IReadOnlyList<ShowContextCommand> Kept, int Dropped) KeptCommands(IEnumerable<ShowContextCommand?>? sent)
    {
        var all = (sent ?? Array.Empty<ShowContextCommand>()).Where(x => x is not null).Select(x => x!).ToList();
        var kept = all.Where(x => (x.Verb ?? "").Length is > 0 and <= MaxVerbChars)
            .Take(MaxCommands)
            .Select(x => x with
            {
                Risk = NormalRisk(x.Risk),
                Words = (x.Words ?? "").Length > MaxWordsChars ? x.Words![..MaxWordsChars] : x.Words ?? "",
            })
            .ToList();
        return (kept, all.Count - kept.Count);
    }

    /// <summary>"low", "review" or "high" — anything else is unknown, and an unknown risk is high (never pre-ticked).</summary>
    public static string NormalRisk(string? risk) => (risk ?? "").Trim().ToLowerInvariant() switch
    {
        "low" => "low",
        "review" => "review",
        _ => "high",
    };

    /// <summary>"red", "amber", "green" or "grey" — anything else is unknown, and unknown is grey.</summary>
    public static string NormalLight(string? light) => (light ?? "").Trim().ToLowerInvariant() switch
    {
        "red" => "red",
        "amber" or "yellow" or "orange" => "amber",
        "green" => "green",
        _ => "grey",
    };

    public static string Word(CheckLight light) => light switch
    {
        CheckLight.Red => "red",
        CheckLight.Amber => "amber",
        CheckLight.Green => "green",
        _ => "grey",
    };

    public static CheckLight LightOf(string? word) => NormalLight(word) switch
    {
        "red" => CheckLight.Red,
        "amber" => CheckLight.Amber,
        "green" => CheckLight.Green,
        _ => CheckLight.Grey,
    };

    /// <summary>The worst of some lights: red over amber over green over grey (unknown says nothing bad or good).</summary>
    public static CheckLight Worst(IEnumerable<CheckLight> lights)
    {
        var worst = CheckLight.Grey;
        foreach (var l in lights)
        {
            if (l == CheckLight.Red) return CheckLight.Red;
            if (l == CheckLight.Amber) worst = CheckLight.Amber;
            else if (l == CheckLight.Green && worst == CheckLight.Grey) worst = CheckLight.Green;
        }
        return worst;
    }
}

/// <summary>
/// Round 87: this desk's context from the Eye — the same picture the operator sees, in Show Bus 1.1's shape. The
/// headline is the Eye's; the light the worst of the desk's own things; the items and links the Eye's nodes and
/// edges (another app's things drawn on this Eye are left out — they are that app's to say, and its peers row says
/// it). Pure: the graph, the journal rows and the peers are handed in.
/// </summary>
public static class ShowContextBuilder
{
    /// <summary>
    /// The longest verb this desk lists: Stagewatch's reader up to its whole-form matcher cuts a verb at 80 characters
    /// (Show Bus 1.3 §8.1's "today" line for <c>context.verb.chars</c>), and every row fits so that every reader takes it whole.
    /// </summary>
    public const int OwnVerbMostChars = 80;

    /// <summary>
    /// The verbs a peer or an assistant may propose to this desk, with their risk (docs/SHOWBUS.md §6), in §6's notation.
    /// Rows are only ever appended, so a reader that matches them as text keeps its matches. Each row is a form this
    /// desk's wire parses; the one that is not a wire verb, APPLY, is the approval desk's line for one of this desk's own
    /// proposals (<see cref="DeskProposals.Line"/>), run only for the proposal this desk made, under its own id
    /// (<see cref="DeskProposals.ApplyRefusal"/>). Not offered: WEB OPEN (an address can be a window's pass) and WEB TYPE
    /// (typed text can be a password), nor the admin verbs.
    ///
    /// Read by two rules, and no line rates lower under either than the air it changes. Show Bus 1.3's (§11): the most
    /// specific whole form a line matches. Stagewatch's up to its whole-form matcher: a row's leading literal words up to
    /// its first <c>&lt;</c>, the longest run winning and the first row a tie — so where rows share their leading literal
    /// words the riskiest comes first (<c>SCREEN &lt;n&gt; TAKE|CUT</c> before the staged <c>SCREEN &lt;n&gt; PVW …</c>,
    /// and every <c>SCREEN</c> line reads high there), and a staged verb reaches review only under 1.3's rule. A form
    /// that can name a brand kit (<c>LIBRARY</c>) is high: a brand kit's colours go on the show itself, on air at once
    /// while EDIT SAFE is closed (docs/OPEN.md L72).
    ///
    /// The <c>VIDEO … ON &lt;key&gt;</c> rows are written in the shape Stagewatch's playout link looks for before it names a
    /// clip by its key: a verb that starts <c>VIDEO </c>, holds <c>ON &lt;key&gt;</c> and names the word it sends. §6 reads a
    /// value whose whole name is <c>key</c> as a secret placeholder, so a 1.3 approval desk does not send or queue a line
    /// that fills it: the forms with a key reach this desk from a link that writes the line itself, and are not
    /// proposable across apps; the bare forms — the clip on air — are. A clip's key is no secret (STATE publishes it).
    /// </summary>
    public static readonly IReadOnlyList<ShowContextCommand> Commands = new[]
    {
        new ShowContextCommand { Verb = "STATUS", Risk = "low", Words = "read the desk's state" },
        new ShowContextCommand { Verb = "EYE", Risk = "low", Words = "read the God's Eye: every thing, its light and its links" },
        new ShowContextCommand { Verb = "EYE FOCUS <thing>", Risk = "low", Words = "move the operator's Eye to a thing (the desk's view only)" },
        new ShowContextCommand { Verb = "STAGE MESSAGE <words>", Risk = "review", Words = "words to the speaker's display (through a linked Stagewatch while the stage follows it and the link holds a node key), with a receipt" },
        new ShowContextCommand { Verb = "STAGE CREW <words>", Risk = "review", Words = "words to the crew's display, with a receipt" },
        new ShowContextCommand { Verb = "VIDEO END <seconds>", Risk = "high", Words = "jump the clip on air to that long before its end" },
        new ShowContextCommand { Verb = "VIDEO PLAY", Risk = "high", Words = "play the clip on air" },
        new ShowContextCommand { Verb = "VIDEO PAUSE", Risk = "high", Words = "hold the clip on air" },
        new ShowContextCommand { Verb = "VIDEO SEEK <m:ss>", Risk = "high", Words = "move the clip on air to a point" },
        new ShowContextCommand { Verb = "VIDEO RESTART", Risk = "high", Words = "the clip on air from the top" },
        new ShowContextCommand { Verb = "LOOK <name>", Risk = "high", Words = "put a saved look on air" },
        new ShowContextCommand { Verb = "CUE GO", Risk = "high", Words = "fire the standby cue" },
        new ShowContextCommand { Verb = "BLACKOUT ON", Risk = "high", Words = "every screen to black" },
        new ShowContextCommand { Verb = "BLACKOUT OFF", Risk = "high", Words = "the pictures back" },
        new ShowContextCommand { Verb = "APPLY <proposal>", Risk = "review", Words = "one of this desk's own assistant proposals, by its id — only the one this desk proposed (any other is refused); it lands in the preview, never on air" },
        new ShowContextCommand { Verb = "VIDEO STOP", Risk = "high", Words = "the clip on air back to its top and held" },
        new ShowContextCommand { Verb = "EYE NEXT|PREV|RESET", Risk = "low", Words = "move the operator's Eye (the desk's view only)" },
        new ShowContextCommand { Verb = "EYE LENS <name>", Risk = "low", Words = "change the Eye's lens (the desk's view only)" },
        new ShowContextCommand { Verb = "CUE STANDBY NEXT|PREV|<cue>", Risk = "review", Words = "put a cue on standby — nothing changes on air" },
        new ShowContextCommand { Verb = "PVW LOOK|PRESET|PATTERN <name>", Risk = "review", Words = "stage a picture in the preview — nothing reaches the air until a TAKE" },
        new ShowContextCommand { Verb = "PVW PROGRAM|RESET", Risk = "review", Words = "the preview from the air, or the look's own picture back" },
        new ShowContextCommand { Verb = "SCREEN <n> TAKE|CUT", Risk = "high", Words = "one screen's preview to its air" },
        new ShowContextCommand { Verb = "SCREEN <n> PVW LOOK|PRESET|PATTERN <name>", Risk = "review", Words = "stage a picture on one screen's preview — nothing reaches its air until its TAKE" },
        new ShowContextCommand { Verb = "SCREEN <n> PVW PROGRAM|RESET", Risk = "review", Words = "one screen's preview from its air, or back" },
        new ShowContextCommand { Verb = "LIBRARY <name>", Risk = "high", Words = "a Library tile onto the editing target's preview; a brand kit's tile puts its colours on the show itself, on air while EDIT SAFE is closed" },
        new ShowContextCommand { Verb = "PVW LIBRARY <name>", Risk = "high", Words = "a Library tile onto the programme's preview; a brand kit's tile puts its colours on the show itself, on air while EDIT SAFE is closed" },
        new ShowContextCommand { Verb = "SCREEN <n> PVW LIBRARY <name>", Risk = "high", Words = "a Library tile onto one screen's preview; a brand kit's tile puts its colours on the show itself, on air while EDIT SAFE is closed" },
        new ShowContextCommand { Verb = "WEB NEXT|PREV|FIRST|LAST|PRESENT|EXIT [ON <page>]", Risk = "high", Words = "a slide action on the web page on air" },
        new ShowContextCommand { Verb = "WEB PLAY|PAUSE|MUTE|RESTART|FORWARD|REWIND [ON <page>]", Risk = "high", Words = "a player action on the web page on air" },
        new ShowContextCommand { Verb = "WEB BLACK|WHITE|CAPTIONS|FULLSCREEN [ON <page>]", Risk = "high", Words = "the web page on air to black or white, its captions, or full screen" },
        new ShowContextCommand { Verb = "WEB KEY <key name> [ON <page>]", Risk = "high", Words = "a key to the web page on air" },
        new ShowContextCommand { Verb = "WEB CLICK <x> <y> [ON <page>]", Risk = "high", Words = "a click at a point of the page on air, x and y in percent of the page" },
        new ShowContextCommand { Verb = "WEB RELOAD [<page>]", Risk = "high", Words = "reload the page on air" },
        new ShowContextCommand { Verb = "VIDEO END <seconds> ON <key>", Risk = "high", Words = "jump a clip the programme holds, named by its key from STATE videos[], to that long before its end" },
        new ShowContextCommand { Verb = "VIDEO SEEK <m:ss> ON <key>", Risk = "high", Words = "move a clip the programme holds, named by its key from STATE videos[], to a point" },
        new ShowContextCommand { Verb = "VIDEO RESTART|PLAY|PAUSE|STOP ON <key>", Risk = "high", Words = "a clip the programme holds, named by its key from STATE videos[]: from the top, played on, held, or back to its top and held" },
        new ShowContextCommand { Verb = "LT SWAP <title> WITH <release>", Risk = "high", Words = "another release of its package in the place of a title, as STATE lowerThirds[].swaps lists them: cues, looks and keys that name the title bring that one from then on; refused while either is on air or in the preview" },
    };

    /// <summary>The Eye's kinds that are another app's things, drawn here from its own context.</summary>
    public static bool IsBorrowed(EyeKind kind) => kind is EyeKind.ShowApp or EyeKind.ShowAppItem;

    /// <summary>
    /// This desk's context (Show Bus 1.3 §6, the Eye design's D11): the Eye's own things, each by a short stable id
    /// (<see cref="EyeNetwork.ShortId"/>: never a path, an address or a page's pass), and their links; first, each PeerLink it holds as
    /// connector and each it accepted that LINK verified (§6 P1, P2, P7) — one item of kind <c>link</c> in its record's or its acceptor
    /// row's light and words, and its one row to the peer node; every link of this desk's own between one of its things and another
    /// app's, its far end written <c>@&lt;app&gt;/&lt;item&gt;</c>; the journal's last lines; the verbs a peer may propose; and the apps
    /// it hears. Never another app's thing, a told or relayed link, a mention, or words that carry a key, a window's address or a path.
    /// </summary>
    public static ShowContext FromEye(EyeGraph graph, string id, string name, DateTime utcNow, IEnumerable<ShowLogEntry> journal, IEnumerable<ShowContextPeer> peers, IReadOnlyList<ShowContextPeerLink>? links = null, IReadOnlyList<AppLinkRow>? accepted = null)
    {
        var held = (links ?? Array.Empty<ShowContextPeerLink>()).Where(l => l.Record.IsOn).Take(ShowContext.MaxItems).ToList();
        var took = (accepted ?? Array.Empty<AppLinkRow>()).Where(r => r.Open && r.Id.Length > 0).GroupBy(r => r.Id, StringComparer.Ordinal).Select(g => g.First())
            .Take(Math.Max(0, ShowContext.MaxItems - held.Count)).ToList();
        var linkItems = held.Select(LinkItem).Concat(took.Select(AcceptedItem)).Select(i => i with { Label = Clean(i.Label), State = Clean(i.State) }).ToList();
        var own = graph.Nodes.Where(n => !IsBorrowed(n.Kind)).Take(ShowContext.MaxItems - linkItems.Count).ToList();
        var ids = own.Select(n => n.Id).ToHashSet(StringComparer.Ordinal);
        var shortOf = own.ToDictionary(n => n.Id, n => EyeNetwork.ShortId(n.Id), StringComparer.Ordinal);
        // A link of this desk's own to another app's thing: its far end written as that app's id and the item that app gave it.
        string? Far(string eyeId)
            => graph.Find(eyeId) is { App.Length: > 0 } n && !n.App.StartsWith("node:", StringComparison.Ordinal) && n.Origin != EyeOrigin.Relayed
                ? EyeNetwork.End(n.App, n.Kind == EyeKind.ShowAppItem && n.Id.StartsWith(EyeNetwork.CardOf(n.App) + ":", StringComparison.Ordinal) ? n.Id[(EyeNetwork.CardOf(n.App).Length + 1)..] : "")
                : null;
        var crossRows = graph.Edges.Where(e => e.Origin == EyeOrigin.Own && (ids.Contains(e.From) ^ ids.Contains(e.To)))
            .Select(e => ids.Contains(e.From) ? (From: shortOf[e.From], To: Far(e.To), e) : (From: Far(e.From), To: shortOf[e.To], e))
            .Where(x => x.From is not null && x.To is not null && EyeNetwork.TryEnd(EyeNetwork.IsEnd(x.From) ? x.From : x.To, out _))
            .Select(x => new ShowContextLink { From = x.From!, To = x.To!, Kind = x.e.Verb, Light = ShowContext.Word(x.e.Light) });
        return new ShowContext
        {
            Node = new ShowContextNode { Kind = "patterns", Id = id, Name = name },
            At = ClockPing.Ms(utcNow),
            Light = ShowContext.Word(ShowContext.Worst(own.Select(n => n.Light).Concat(held.Select(l => l.Record.LightValue)).Concat(took.Select(r => r.Light)))),
            Headline = Clean(graph.Headline),
            Items = linkItems.Concat(own.Select(n => new ShowContextItem { Id = shortOf[n.Id], Kind = n.Kind.ToString().ToLowerInvariant(), Label = Clean(n.Label), Light = ShowContext.Word(n.Light), State = Clean(n.Sub) })).ToList(),
            Links = held.Select(LinkRow).OfType<ShowContextLink>().Concat(took.Select(AcceptedRow))
                .Concat(graph.Edges.Where(e => ids.Contains(e.From) && ids.Contains(e.To)).Select(e => new ShowContextLink { From = shortOf[e.From], To = shortOf[e.To], Kind = e.Verb, Light = ShowContext.Word(e.Light) }))
                .Concat(crossRows).ToList(),
            Recent = journal.TakeLast(ShowContext.MaxRecent).Select(Line).Select(l => l with { Text = Clean(l.Text) }).ToList(),
            Commands = Commands,
            Peers = peers.Take(32).Select(p => p with { Name = Clean(p.Name), Headline = Clean(p.Headline) }).ToList(),
        };
    }

    /// <summary>Words of this desk's that reach another app: whatever would carry a key, a window's address or a path is said as held.</summary>
    private static string Clean(string words) => EyeNetwork.Secretish(words) ? WindowAddresses.RedactText(words) is var r && !EyeNetwork.Secretish(r) ? r : "(held — not published)" : words;

    /// <summary>
    /// §6 P2's item for a link this desk's wire accepted that LINK verified (13.16.5's row): <c>link:&lt;peer id&gt;</c>, kind
    /// <c>link</c>, the row's light and words with its scope; never its key, its kid's secret or its address.
    /// </summary>
    public static ShowContextItem AcceptedItem(AppLinkRow r)
        => new() { Id = "link:" + r.Id, Kind = "link", Label = r.Name.Length > 0 ? $"{ShowBusPeers.KindWords(r.T)} {r.Name}" : ShowBusPeers.KindWords(r.T), Light = ShowContext.Word(r.Light), State = $"accepted by LINK · {r.ProofWords} · scope {r.Scope}" };

    /// <summary>§6 P2's one row for an accepted link: from the connector's node to this desk's item, of the connector's use K.</summary>
    public static ShowContextLink AcceptedRow(AppLinkRow r)
        => new() { From = EyeNetwork.End(r.Id), To = "link:" + r.Id, Kind = r.Drove ? "controls" : "follows", Light = ShowContext.Word(r.Light) };

    /// <summary>
    /// §6 P2's item for a PeerLink this desk holds as connector, from its record alone (13.16.4): kind <c>link</c>, the record's light,
    /// and its state's words with the key's scope among them; a link not yet proved — level 0's <c>legacy</c>, a <c>keyless</c> public
    /// view — says "not proved".
    /// </summary>
    public static ShowContextItem LinkItem(ShowContextPeerLink link)
    {
        var r = link.Record;
        var words = new List<string> { r.Words };
        if (!r.Words.Contains("scope ", StringComparison.Ordinal)) words.Add("scope " + r.Scope);
        if (r.Flags.Contains("legacy") || r.Flags.Contains("keyless")) words.Add("not proved");
        return new ShowContextItem { Id = link.ItemId, Kind = "link", Label = link.Label, Light = r.Light, State = string.Join(" · ", words) };
    }

    /// <summary>
    /// §6 P2's one row for a PeerLink this desk holds as connector: from its item to <c>@</c> the peer's id, of kind K, in the record's
    /// light. None while the record names no peer id (a typed address no hello or answer named), which no reader could place, and
    /// none while §2's mark holds the link off an id two machines say (refusal <c>conflict</c>): §6 gives that id no peers row, so a
    /// row to it would draw an edge to whichever of the two a reader shows under it. The item says the hold either way.
    /// </summary>
    public static ShowContextLink? LinkRow(ShowContextPeerLink link)
        => link.Record.PeerId is { Length: > 0 } peer && link.Record.Refusal != "conflict"
            ? new ShowContextLink { From = link.ItemId, To = "@" + peer, Kind = link.Use, Light = link.Record.Light }
            : null;

    /// <summary>
    /// A journal row as one line of words — who, what, the outcome; never a secret (the journal holds none since round 75,
    /// and a private page address in a row written before round 89 is said in public here).
    /// </summary>
    public static ShowContextLine Line(ShowLogEntry e)
    {
        var what = string.Join(" ", new[] { e.Kind, e.Target }.Where(w => !string.IsNullOrWhiteSpace(w)));
        var text = WindowAddresses.RedactText($"{what} — {e.Outcome}" + (string.IsNullOrWhiteSpace(e.Message) ? "" : ": " + e.Message) + (string.IsNullOrWhiteSpace(e.Origin) ? "" : $" ({e.Origin})"));
        return new ShowContextLine { At = ClockPing.Ms(e.AtUtc), Text = text.Length > 240 ? text[..240] : text };
    }
}
