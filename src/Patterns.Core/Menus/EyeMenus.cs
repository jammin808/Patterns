using Patterns.Core.Model;
using Patterns.Core.Services;

namespace Patterns.Core.Menus;

/// <summary>
/// The Eye's own right-click menu (round 66), for a thing the desk has no menu of its own for —
/// a display, a source, a device, a deck, a node, an audio output: FOCUS and the whole picture,
/// the things it is linked to (each a FOCUS of its own), the page of the rail that shows it, and
/// ASK with the thing's facts in the question. A screen opens the wall tile's menu instead, and
/// the cue stack its standby cue's — the Eye never keeps a copy of a menu the desk already has.
/// </summary>
public static class EyeMenus
{
    private const string NeedKey = "Save an Anthropic API key on the Assistant page first.";

    /// <summary>How the Eye labels a Stagewatch's card: its kind's words, then its name.</summary>
    private const string StagewatchLabel = "Stagewatch ";

    /// <summary>The menu for one thing; <paramref name="placement"/> — the picture as it is drawn — adds an app card's cluster entry.</summary>
    public static DeskMenu For(DeskFacts d, EyeGraph g, EyeNode n, EyePlacement? placement = null)
    {
        var tone = n.Light switch
        {
            CheckLight.Red => MenuTone.Warn,
            CheckLight.Amber => MenuTone.Preview,
            _ => MenuTone.Tile,
        };
        var eye = new List<MenuEntry>
        {
            new("eye.focus", "Focus the eye here", MenuScope.Live, MenuTone.Tile)
            {
                Detail = "The camera on this and what it links to; the rest dims",
                Wire = "EYE FOCUS " + n.Id,
                Action = new ShowAction(ShowActionKind.EyeFocus, "", n.Id),
            },
            new("eye.reset", "The whole picture", MenuScope.Live, MenuTone.Tile)
            {
                Detail = "Every band, nothing dimmed, the view you had before the focus",
                Wire = "EYE RESET",
                Action = new ShowAction(ShowActionKind.EyeReset),
            },
        };
        // Another app's card opens or folds its cluster on the NETWORK band — the desk's view, the side card's button, no wire word.
        if (placement is not null && n.Kind == EyeKind.ShowApp && g.NamedBy(n.Id) > 0)
        {
            var open = placement.IsExpanded(n.Id);
            eye.Add(new MenuEntry("eye.cluster", open ? "Fold its cluster" : "Open its cluster", MenuScope.Live, MenuTone.Tile)
            {
                Detail = open ? "Its card alone in the NETWORK band's strip; its cell stays a gap and no other cluster moves" : $"Its things drawn round its card — {g.NamedBy(n.Id)} named",
                Edit = open ? EyeMenuEdits.Fold : EyeMenuEdits.Open,
                IsOn = open,
            });
        }
        if (g.Problems.Count > 0)
        {
            eye.Add(new MenuEntry("eye.next", "Next problem", MenuScope.Live, MenuTone.Warn)
            {
                Detail = g.Problems.Count == 1 ? "The one red or amber thing in the picture" : $"The next of {g.Problems.Count} red and amber things",
                Wire = "EYE NEXT",
                Action = new ShowAction(ShowActionKind.EyeNext),
            });
        }

        // One entry per link, never per neighbour: two things joined twice (a context's feeds and hears) are two entries, each with
        // its own verb and mark, and each its own id — the first link to a thing keeps the thing's id, the next ones a count after it.
        var linked = new List<MenuEntry>();
        foreach (var id in g.Neighbours(n.Id))
        {
            var c = g.Find(id);
            if (c is null) continue;
            var edges = g.EdgesBetween(n.Id, id);
            for (var k = 0; k < edges.Count; k++)
            {
                var edge = edges[k];
                var verb = $"{EyeMarks.Glyph(edge.Mark)} " + (edge.From == n.Id ? $"{verbWord(edge)} it" : $"{verbWord(edge)} this");
                linked.Add(new MenuEntry(ContactId(c.Id, k), c.Label, MenuScope.Live, ToneOf(c.Light))
                {
                    Detail = string.Join(" · ", new[] { verb, EyeMarks.Unmarked(edge.Words, edge.Mark), EyeMarks.SourceWords(edge), c.Sub }.Where(w => w.Length > 0)),
                    Wire = "EYE FOCUS " + c.Id,
                    Action = new ShowAction(ShowActionKind.EyeFocus, "", c.Id),
                });
            }
        }

        var go = new List<MenuEntry>();
        if (n.Route is { } route)
        {
            go.Add(new MenuEntry("eye.open", $"Open {route.Page}", MenuScope.Go, MenuTone.Go)
            {
                Detail = route.Item.Length > 0 ? "The page, with this selected" : "The page of the rail that shows it",
                Route = route,
            });
        }

        var facts = string.Join("; ", n.AskedWords);                                                   // the question leaves this machine
        var linkedWords = string.Join(", ", g.Neighbours(n.Id).Select(id => g.Find(id)).Where(c => c is not null).Select(c => $"{c!.Label} ({EyeGraph.Light(c.Light)})"));
        var ask = new List<MenuEntry>
        {
            new("eye.ask", "What is this?", MenuScope.Ask, MenuTone.Ask)
            {
                Detail = "The thing, its facts and what it links to, in the question",
                Question = $"On the God's Eye, '{n.Label}' ({n.Kind}, {EyeGraph.Light(n.Light)}) reads: {n.Sub}. Its facts: {(facts.Length > 0 ? facts : "none recorded")}. It is linked to: {(linkedWords.Length > 0 ? linkedWords : "nothing")}. What is it and what does it need from me now?",
                Because = d.AssistantReady ? "" : NeedKey,
            },
        };
        if (n.IsProblem)
        {
            ask.Add(new MenuEntry("eye.why", $"Why is it {EyeGraph.Light(n.Light)}?", MenuScope.Ask, MenuTone.Ask)
            {
                Detail = "The fault in words, and the first thing to try",
                Question = $"On the God's Eye, '{n.Label}' ({n.Kind}) is {EyeGraph.Light(n.Light)}: {n.Sub}. Facts: {(facts.Length > 0 ? facts : "none recorded")}. Linked to: {(linkedWords.Length > 0 ? linkedWords : "nothing")}. Why, and what is the first thing to check — answer from these facts, and say unknown where they are silent.",
                Because = d.AssistantReady ? "" : NeedKey,
            });
        }

        var groups = new List<MenuGroup>
        {
            new("EYE", MenuTone.Tile, eye) { Note = "Moves what the desk is looking at, never the show." },
        };
        // Show Bus 1.3 §13.16.6: an app's card carries the show network's verbs for it — the Nodes card's own groups, one builder.
        if (AppOf(n) is { } appId) groups.AddRange(Network(d, n, appId));
        if (linked.Count > 0) groups.Add(new MenuGroup("LINKED TO", MenuTone.Tile, linked) { Note = "Each is a focus of its own." });
        if (go.Count > 0) groups.Add(new MenuGroup("GO TO", MenuTone.Go, go));
        groups.Add(new MenuGroup("ASK", MenuTone.Ask, ask) { Note = "The assistant answers from the facts; the desk runs nothing." });
        return DeskMenus.WithMidi(d, new DeskMenu("eye", n.Id, n.Label, n.Sub, tone, groups));

        static string verbWord(EyeEdge e) => e.Kind switch
        {
            EyeEdgeKind.Feeds => "feeds",
            EyeEdgeKind.Shows => "shows",
            EyeEdgeKind.Drives => "drives",
            EyeEdgeKind.Carries => "carries to",
            EyeEdgeKind.Controls => "controls",
            EyeEdgeKind.Mirrors => "mirrors",
            EyeEdgeKind.Follows => "follows",
            EyeEdgeKind.Hears => "is heard by",
            EyeEdgeKind.Routes => "routes to",
            EyeEdgeKind.Serves => "serves",
            _ => "sends to",
        };
    }

    /// <summary>The show network id of an app's card on the Eye (<c>app:&lt;id&gt;</c>), or null for any other thing.</summary>
    public static string? AppOf(EyeNode n)
        => n.Kind == EyeKind.ShowApp && n.Id.StartsWith("app:", StringComparison.Ordinal) && n.Id.Length > 4 ? n.Id[4..] : null;

    /// <summary>The show network's verbs for the app a card stands for (<see cref="NetworkMenus.Groups(DeskFacts, string, string, string)"/>).</summary>
    private static IReadOnlyList<MenuGroup> Network(DeskFacts d, EyeNode card, string appId)
    {
        var name = card.Label.StartsWith(StagewatchLabel, StringComparison.Ordinal) ? card.Label[StagewatchLabel.Length..] : card.Label;
        var kind = card.Label.StartsWith(StagewatchLabel, StringComparison.Ordinal) ? "Stagewatch" : "";
        return NetworkMenus.Groups(d, appId, kind, name);
    }

    /// <summary>The desk menu's subject for a link: its two ends, its verb and its lane among the links of that pair.</summary>
    public static string EdgeSubject(EyeGraph g, EyeEdge e)
    {
        var k = g.EdgesBetween(e.From, e.To).Where(x => x.From == e.From && x.Kind == e.Kind).ToList().IndexOf(e);
        return $"{e.From}>{e.Verb}>{e.To}" + (k > 0 ? "#" + (k + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) : "");
    }

    /// <summary>
    /// The menu of one link of the Eye (the Eye design's D13: an edge hit on click and right-click): FOCUS on either end and the whole
    /// picture; a link between this desk and an app's card carries that app's show network verbs — the card's own groups, the same
    /// actions — and a claim (one app's words about another node) carries none, since a claim drives nothing; ASK with the link's facts.
    /// </summary>
    public static DeskMenu ForEdge(DeskFacts d, EyeGraph g, EyeEdge e)
    {
        var from = g.Find(e.From);
        var to = g.Find(e.To);
        var fromLabel = from?.Label ?? e.From;
        var toLabel = to?.Label ?? e.To;
        var source = EyeMarks.SourceWords(e);
        var words = EyeMarks.Unmarked(e.Words, e.Mark);
        var eye = new List<MenuEntry>
        {
            new("eye.edge.from", "Focus on " + fromLabel, MenuScope.Live, MenuTone.Tile)
            {
                Detail = "The camera on the end it leaves from and what that links to",
                Wire = "EYE FOCUS " + e.From,
                Action = new ShowAction(ShowActionKind.EyeFocus, "", e.From),
            },
            new("eye.edge.to", "Focus on " + toLabel, MenuScope.Live, MenuTone.Tile)
            {
                Detail = "The camera on the end it lands on and what that links to",
                Wire = "EYE FOCUS " + e.To,
                Action = new ShowAction(ShowActionKind.EyeFocus, "", e.To),
            },
            new("eye.reset", "The whole picture", MenuScope.Live, MenuTone.Tile)
            {
                Detail = "Every band, nothing dimmed, the view you had before the focus",
                Wire = "EYE RESET",
                Action = new ShowAction(ShowActionKind.EyeReset),
            },
        };
        var groups = new List<MenuGroup>
        {
            new("EYE", MenuTone.Tile, eye)
            {
                Note = EyeMarks.IsClaim(e)
                    ? $"A claim of {(e.Claim.Length > 0 ? e.Claim : "another app")}'s: it drives nothing and lights neither end. The view moves, never the show."
                    : "Moves what the desk is looking at, never the show.",
            },
        };
        // The app at the far end of a link this desk holds, accepts or hears: its card's own verbs. A claim carries none.
        if (!EyeMarks.IsClaim(e))
        {
            var card = e.From == EyeGraph.DeskId ? to : e.To == EyeGraph.DeskId ? from : null;
            if (card is not null && AppOf(card) is { } appId) groups.AddRange(Network(d, card, appId));
        }
        var question = $"On the God's Eye, the link '{fromLabel}' {e.Verb} '{toLabel}' ({EyeGraph.Light(e.Light)}) reads: {(words.Length > 0 ? words : "no words")}."
                       + (source.Length > 0 ? $" Its source: {source}." : "")
                       + " What does it mean, and what does it need from me now? Answer from these facts, and say unknown where they are silent.";
        groups.Add(new MenuGroup("ASK", MenuTone.Ask, new[]
        {
            new MenuEntry("eye.edge.ask", "What is this link?", MenuScope.Ask, MenuTone.Ask)
            {
                Detail = "The link, its words and where it comes from, in the question",
                Question = question,
                Because = d.AssistantReady ? "" : NeedKey,
            },
        })
        { Note = "The assistant answers from the facts; the desk runs nothing." });
        var subtitle = string.Join(" · ", new[] { $"{EyeMarks.Glyph(e.Mark)} {e.Verb}", words, source }.Where(w => w.Length > 0));
        return DeskMenus.WithMidi(d, new DeskMenu("eyeedge", EdgeSubject(g, e), $"{fromLabel} → {toLabel}", subtitle, ToneOf(e.Light), groups));
    }

    /// <summary>The LINKED TO entry for the <paramref name="index"/>-th link (0-based) between the menu's thing and <paramref name="contact"/>: one id per link.</summary>
    public static string ContactId(string contact, int index) => index == 0 ? "eye.contact:" + contact : $"eye.contact:{contact}#{(index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)}";

    private static MenuTone ToneOf(CheckLight light) => light switch
    {
        CheckLight.Red => MenuTone.Warn,
        CheckLight.Amber => MenuTone.Preview,
        _ => MenuTone.Tile,
    };
}

/// <summary>The Eye menu's desk edits — the NETWORK band's view, which no wire word moves.</summary>
public static class EyeMenuEdits
{
    public const string Open = "eye.cluster.open";
    public const string Fold = "eye.cluster.fold";
}
