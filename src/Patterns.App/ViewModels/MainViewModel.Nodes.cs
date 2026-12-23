using Patterns.App.Services;
using Patterns.Core.Model;
using Patterns.Core.Services;

namespace Patterns.App.ViewModels;

/// <summary>The NODES foot of the rail and the Nodes page: every other Patterns heard, what is linked, and this process's own identity.</summary>
public sealed partial class MainViewModel
{
    private string _nodesSeen = "";

    /// <summary>"Patterns — show test pattern suite" on the desk; "Patterns — Caller node" and the like on a node.</summary>
    public string WindowTitle => _services.IsDesk ? "Patterns — show test pattern suite" : $"Patterns — {NodeKinds.Label(_services.Profile)} node";

    public bool IsDesk => _services.IsDesk;

    /// <summary>Every other Patterns heard on the beacon, as cards.</summary>
    public System.Collections.ObjectModel.ObservableCollection<NodeCard> Nodes => _services.Nodes.Nodes;

    /// <summary>The plans callers have offered this desk.</summary>
    public System.Collections.ObjectModel.ObservableCollection<TwinService.PlanOffer> Plans => _services.Twin.Plans;

    public bool IsCallerNode => _services.Profile == NodeKind.Caller;

    public string NodesWord => _services.Nodes.RailWord;

    public string NodesLine => _services.Nodes.RailLine;

    public string NodesHue => _services.Nodes.Hue;

    public string NodesIdentity => _services.Nodes.Identity;

    /// <summary>Round 87: the other show apps heard on the show network.</summary>
    public System.Collections.ObjectModel.ObservableCollection<ShowAppCard> ShowApps => _services.Nodes.ShowApps;

    /// <summary>Round 87: the show network's line and the Stagewatch link's words.</summary>
    public string ShowBusLine => _services.Nodes.ShowBusLine;

    public string NodesLinkWords => _services.Twin.Status;

    /// <summary>
    /// Round 96 (Show Bus 1.3 §12): the windows the linked Stagewatch grants this desk, each with where it is shown (the air's word) and
    /// whether it is ready, or why no address came ("" when none is granted) — never an address.
    /// </summary>
    public string StagewatchWindowsWords => _services.StagewatchWindows.Words() is { Length: > 0 } words ? "Stagewatch windows granted to this desk: " + words : "";

    /// <summary>Round 88: the Stagewatch's certificate changed and waits for ACCEPT.</summary>
    public bool HasPendingCertificate => _services.Kernel.Stagewatch.PendingFingerprint.Length > 0;

    /// <summary>Round 89: the pairing token was seen in clear from another machine (the Nodes and Remote pages, amber); "" when it was not.</summary>
    public string TokenClearWords => _services.Kernel.TokenClearWords;

    private AppKeysPanel? _appKeys;

    /// <summary>Show Bus 1.3 §13.5: the App keys box — the kept keys, each a row, and KEY MAKE, KEY BIND and KEY REVOKE from the desk.</summary>
    public AppKeysPanel AppKeys => _appKeys ??= new AppKeysPanel(_services.Kernel.AppKeys, () => State.Control.Token,
        a =>
        {
            var result = Report(_services.Actions.Execute(a, ActionOrigin.Desk));
            StatusMessage = result.Message;
            return result;
        });

    private AppLinksPanel? _appLinks;

    /// <summary>Show Bus 1.3 §13.16.5: the App links table — the links this desk's wire accepted by LINK, and CLOSE and REVOKE KEY from the desk.</summary>
    public AppLinksPanel AppLinks => _appLinks ??= new AppLinksPanel(() => _services.Control.AppLinkList, () => _services.Control.LinkRefusals,
        a =>
        {
            var result = Report(_services.Actions.Execute(a, ActionOrigin.Desk));
            StatusMessage = result.Message;
            return result;
        }, () => _services.Control.LinkRefusalsUncounted, acts: _services.IsDesk);

    private RelayCommand? _askWindow;
    private string _askWindowName = "";

    /// <summary>The window's name typed beside ASK: never pre-filled, emptied once the ask is sent.</summary>
    public string AskWindowName { get => _askWindowName; set => Set(ref _askWindowName, value ?? ""); }

    /// <summary>NODES ASK WINDOW with the name typed: the one show action (Requested, journalled); the Stagewatch card's menu entry opens this page for it.</summary>
    public RelayCommand AskWindowCommand => _askWindow ??= new RelayCommand(() =>
    {
        var result = Report(_services.Actions.Execute(new ShowAction(ShowActionKind.NodesAskWindow, "", AskWindowName.Trim()), ActionOrigin.Desk));
        StatusMessage = result.Message;
        if (result.Status == ActionStatus.Requested) AskWindowName = "";
        PollNodes();
    });

    private RelayCommand? _acceptCertificate;
    private string _acceptHex = "";

    /// <summary>The hex typed beside ACCEPT: never pre-filled, emptied once a certificate is accepted.</summary>
    public string AcceptHex { get => _acceptHex; set => Set(ref _acceptHex, value ?? ""); }

    /// <summary>CERTIFICATE CHANGED in words, beside the box ACCEPT reads.</summary>
    public string AcceptWords => StagewatchLinkActions.AcceptWords(_services.Kernel.Stagewatch.PendingName, _services.Kernel.Stagewatch.PendingFingerprint);

    /// <summary>ACCEPT with the hex typed beside the changed certificate: the one show action, journalled; a menu entry opens this page for it.</summary>
    public RelayCommand AcceptCertificateCommand => _acceptCertificate ??= new RelayCommand(() =>
    {
        var result = Report(_services.Actions.Execute(StagewatchLinkActions.AcceptAction(AcceptHex), ActionOrigin.Desk));
        StatusMessage = result.Message;
        if (result.Ok) AcceptHex = "";
        PollNodes();
    });

    private StagewatchBoxes? _linkBoxes;

    /// <summary>G34: the Nodes page's Stagewatch boxes, each a press of the link's show action from the desk.</summary>
    public StagewatchBoxes LinkBoxes => _linkBoxes ??= new StagewatchBoxes(State.Control.Stagewatch, _services.Kernel.Stagewatch,
        a => Report(_services.Actions.Execute(a, ActionOrigin.Desk)));

    private RelayCommand? _linkAgain;

    /// <summary>LINK AGAIN on the Nodes page: the menu's entry and the wire's STAGEWATCH LINK AGAIN, one action.</summary>
    public RelayCommand LinkAgainCommand => _linkAgain ??= new RelayCommand(() =>
    {
        StatusMessage = Report(_services.Actions.Execute(new ShowAction(ShowActionKind.StagewatchLinkAgain), ActionOrigin.Desk)).Message;
        PollNodes();
    });

    /// <summary>G34: the Stagewatch the key is held back from by its binding, as the last poll drew it — the one BIND KEY sends it to.</summary>
    private string _bindShown = "";
    private string _bindShownName = "";

    public bool HasKeyBind => _bindShown.Length > 0;

    public string KeyBindWords => _bindShown.Length > 0 ? $"△ This desk's key is bound to another Stagewatch — {_bindShownName} reads without it. BIND KEY sends it there from the next dial; type that Stagewatch's own key instead if it has one." : "";

    private RelayCommand? _bindKey;

    /// <summary>BIND KEY beside the Stagewatch the key is held back from: the menu entry's action too, a person's, journalled.</summary>
    public RelayCommand BindKeyCommand => _bindKey ??= new RelayCommand(() =>
    {
        StatusMessage = Report(_services.Actions.Execute(StagewatchLinkActions.BindAction(_bindShown), ActionOrigin.Desk)).Message;
        PollNodes();
    });

    /// <summary>
    /// Show Bus 1.3 §13.6.8: the certificate the Nodes card shows beside TRUST, as the last poll drew it ("" when none waits). The
    /// press carries this one, so it trusts what the person compared, never a certificate that came after the words were drawn.
    /// </summary>
    private string _trustShown = "";
    private string _trustShownName = "";

    /// <summary>Show Bus 1.3 §13.6.8: the Stagewatch's certificate waits for a person's Trust.</summary>
    public bool HasTrust => _trustShown.Length > 0;

    /// <summary>The certificate's fingerprint as the card draws it beside TRUST ("" when none waits): the one a press trusts.</summary>
    public string TrustShown => _trustShown;

    public string TrustWords => StagewatchLinkActions.Words(_trustShownName, _trustShown);

    private RelayCommand? _trustCertificate;

    /// <summary>TRUST beside the short fingerprint: the one action the card's right-click entry runs too, journalled through the action layer.</summary>
    public RelayCommand TrustCertificateCommand => _trustCertificate ??= new RelayCommand(() => TrustCertificate());

    /// <summary>
    /// The TRUST press for <see cref="TrustShown"/>: the show action from the desk, journalled through the action layer, its words on
    /// the status line and the card drawn again at once. The button, the card's right-click entry and the bench's trust line press it.
    /// </summary>
    public ActionResult TrustCertificate()
    {
        var result = Report(_services.Actions.Execute(StagewatchLinkActions.TrustAction(_trustShown), ActionOrigin.Desk));
        StatusMessage = result.Message;
        PollNodes();
        return result;
    }

    /// <summary>On the desk's tick: the beacons onto the cards, the rail's word when it moved.</summary>
    private void PollNodes()
    {
        _services.Nodes.Poll();
        _services.Stage.Follow();                                                  // a message a Stagewatch accepted and no frame names reads unconfirmed on the clock (13.12.4)
        LinkBoxes.Look();
        AppKeys.Look();                                                            // a key enrolled, used, revoked or seen in clear since the last tick
        AppLinks.Look();                                                           // a link that stood, ended or was refused since the last tick
        SayNodesLines();
    }

    /// <summary>The Nodes page's lines, raised together when a word of them moved: on the tick, and as a switch that turns them moves.</summary>
    private void SayNodesLines()
    {
        var link = _services.Kernel.Stagewatch;
        var (trust, trustName) = (link.TrustFingerprint, link.TrustName);
        var (bind, bindName) = (link.KeyBindTarget, link.KeyBindName);
        var now = $"{NodesWord}|{NodesHue}|{NodesLine}|{NodesIdentity}|{NodesLinkWords}|{ShowBusLine}|{HasPendingCertificate}|{link.PendingFingerprint}|{TokenClearWords}|{trust}|{trustName}|{bind}|{bindName}|{StagewatchWindowsWords}";
        if (now == _nodesSeen) return;
        _nodesSeen = now;
        (_trustShown, _trustShownName) = (trust, trustName);
        (_bindShown, _bindShownName) = (bind, bindName);
        Raise(nameof(AcceptWords));
        Raise(nameof(HasKeyBind));
        Raise(nameof(KeyBindWords));
        Raise(nameof(TokenClearWords));
        Raise(nameof(ShowBusLine));
        Raise(nameof(HasPendingCertificate));
        Raise(nameof(HasTrust));
        Raise(nameof(TrustWords));
        Raise(nameof(NodesWord));
        Raise(nameof(NodesLine));
        Raise(nameof(NodesHue));
        Raise(nameof(NodesIdentity));
        Raise(nameof(NodesLinkWords));
        Raise(nameof(StagewatchWindowsWords));
    }

    private RelayCommand<NodeCard>? _openNodePages;

    /// <summary>OPEN PAGES: the node's own pages in the browser.</summary>
    public RelayCommand<NodeCard> OpenNodePagesCommand => _openNodePages ??= new RelayCommand<NodeCard>(card =>
    {
        if (card is null || card.PagesUrl.Length == 0) return;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(card.PagesUrl) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            StatusMessage = $"The browser could not be opened: {ex.Message}";
        }
    });

    private RelayCommand<ShowAppCard>? _addAsDevice;

    /// <summary>Round 97: a heard PlayMap as a Show Bus node device — the card's button and its right-click entry are one press.</summary>
    public RelayCommand<ShowAppCard> AddAsDeviceCommand => _addAsDevice ??= new RelayCommand<ShowAppCard>(card =>
    {
        if (card is null) return;
        StatusMessage = AddShowBusDevice(card.Id);
    });

    private RelayCommand<NodeCard>? _linkNode;

    /// <summary>LINK: this caller node follows that desk — its address and link port onto the twin settings, and the link dials.</summary>
    public RelayCommand<NodeCard> LinkNodeCommand => _linkNode ??= new RelayCommand<NodeCard>(card =>
    {
        if (card is null) return;
        StatusMessage = _services.Twin.LinkTo(card);
        PollNodes();
    });

    /// <summary>The caller's own cues as they stand here: "12 cues in 1 stack".</summary>
    public string PlanWords => Patterns.Core.Services.CuePlan.Count(State.Stacks);

    private RelayCommand? _offerPlan;

    /// <summary>OFFER PLAN on a caller: the cues here to the desk's Nodes page.</summary>
    public RelayCommand OfferPlanCommand => _offerPlan ??= new RelayCommand(() => StatusMessage = _services.Twin.OfferPlan().Message);

    private RelayCommand<TwinService.PlanOffer>? _applyPlan;

    /// <summary>APPLY on the desk: the caller's plan onto this show, a version kept first.</summary>
    public RelayCommand<TwinService.PlanOffer> ApplyPlanCommand => _applyPlan ??= new RelayCommand<TwinService.PlanOffer>(offer =>
    {
        if (offer is null) return;
        StatusMessage = _services.Twin.ApplyPlan(offer).Message;
        Cues.Refresh();
    });

    private RelayCommand<TwinService.PlanOffer>? _dismissPlan;

    public RelayCommand<TwinService.PlanOffer> DismissPlanCommand => _dismissPlan ??= new RelayCommand<TwinService.PlanOffer>(offer =>
    {
        if (offer is null) return;
        _services.Twin.DismissPlan(offer);
        StatusMessage = $"The caller {offer.Caller}'s plan was set aside.";
    });

    private RelayCommand? _unlinkNode;

    public RelayCommand UnlinkNodeCommand => _unlinkNode ??= new RelayCommand(() =>
    {
        StatusMessage = _services.Twin.Unlink();
        PollNodes();
    });
}
