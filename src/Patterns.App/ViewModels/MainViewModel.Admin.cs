using Patterns.Devices;
using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Patterns.App.Services;
using Patterns.Rendering.Effects;
using Patterns.Core.Model;
using Patterns.Ndi;
using Patterns.Rendering.Particles;
using Patterns.Core.Media;
using Patterns.Rendering.Media;
using Patterns.Rendering;
using Patterns.Core.Services;
using SkiaSharp;
using Patterns.Core.LowerThirds;
using Patterns.Rendering.LowerThirds;
using Patterns.Platform.Windows;

namespace Patterns.App.ViewModels;

public sealed partial class MainViewModel
{
    // ---- the Interactive area: devices over serial and IP -----------------------

    private string _serialPortsText = "";

    /// <summary>"COM3, COM7" — the serial ports this machine has, refreshed every few seconds while the page is open.</summary>
    public string SerialPortsText { get => _serialPortsText; private set => Set(ref _serialPortsText, value); }

    private string _interactiveStatus = "";

    /// <summary>"Interactive on · 2 devices, 1 open" — the page's status line.</summary>
    public string InteractiveStatus { get => _interactiveStatus; private set => Set(ref _interactiveStatus, value); }

    private RelayCommand<string>? _addEndpoint;

    /// <summary>The page's chips for the boxes a show talks to: a projector, Disguise, Pixera, an OSC box, an HTTP endpoint — each added as the profile's preset.</summary>
    public RelayCommand<string> AddEndpointCommand => _addEndpoint ??= new RelayCommand<string>(AddEndpoint);

    private void AddEndpoint(string? profileName)
    {
        if (!Enum.TryParse<DeviceProfile>(profileName ?? "", ignoreCase: true, out var profile)) return;
        var device = Core.Services.DeviceProfiles.Preset(profile, State.Interactive.Devices.Count + 1);
        // A Companion heard announcing itself on the network is the one meant: its address goes in, and the words say so.
        var companions = _services.Kernel.Mdns.Companions;
        var heard = profile == DeviceProfile.Companion && companions.Count > 0 ? companions[0] : null;
        if (heard?.Address is not null) device.Port = heard.Address.ToString();
        State.Interactive.Devices.Add(device);
        StatusMessage = heard is not null
            ? $"{device.Name} added with {heard.Instance}'s address ({heard.Address}) — type the surface id from its Surfaces page for PAGE; its words: {device.Words}"
            : $"{device.Name} added — type its address; its words: {device.Words}";
    }

    /// <summary>
    /// Round 97: a heard PlayMap added as a Show Bus node device — the Nodes card's and the Eye card's <i>Add as a device…</i>. Its
    /// address is the one its hello came from and its port the wire port the hello names (9941 when it names none); never what a
    /// hello says of its own host. Its Secret box waits for the node's pairing token: nothing is sent to it but HELLO until then.
    /// </summary>
    internal string AddShowBusDevice(string appId)
    {
        var heard = _services.Beacon.ShowBus.Snapshot(DateTime.UtcNow).FirstOrDefault(p => p.Id == appId && p.Kind == "playmap");
        if (heard is null) return "That PlayMap is not heard on the show network now — add a Show Bus node device on the Interactive page and type its address.";
        var taken = State.Interactive.Devices.FirstOrDefault(d => d.Profile == DeviceProfile.ShowBusNode && DeviceAddress.TryParseHost(d.Port, d.NetPort, out var h, out var p)
            && heard.HeardAt(h) && p == (heard.Ports.Wire > 0 ? heard.Ports.Wire : ShowBusNodeSession.WirePort));
        if (taken is not null) return $"{taken.Name} already drives that PlayMap — its card is on the Interactive page.";
        var device = Core.Services.DeviceProfiles.Preset(DeviceProfile.ShowBusNode, State.Interactive.Devices.Count + 1);
        // One word, so a DEVICE line on the wire, a cue and the assistant name it as the page does.
        var word = new string(heard.Name.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '-').ToArray()).Trim('-');
        device.Name = word.Length > 0 ? "PlayMap-" + word : device.Name;
        device.Port = heard.Address;
        device.NetPort = heard.Ports.Wire > 0 ? heard.Ports.Wire : ShowBusNodeSession.WirePort;
        BulkEdit(() => State.Interactive.Devices.Add(device));
        return $"{device.Name} added as a Show Bus node device at {device.Port}:{device.NetPort.ToString(System.Globalization.CultureInfo.InvariantCulture)} — type the node's pairing token in its Secret box (PlayMap: its Network drawer); it pairs by proof before anything is taken from it.";
    }

    private void AddDevice(DeviceLink link)
    {
        var n = State.Interactive.Devices.Count + 1;
        var device = new DeviceConfig
        {
            Name = link switch
            {
                DeviceLink.Serial => n == 1 ? "Arduino" : $"Arduino {n}",
                DeviceLink.Midi => n == 1 ? "Surface" : $"Surface {n}",
                _ => n == 1 ? "Pi" : $"Device {n}",
            },
            Link = link,
        };

        if (link == DeviceLink.Midi)
        {
            // A surface speaks no protocol of its own and hears no words: it is pads and faders
            // in, lamps out. Starting it any other way would have the desk answering "ERR no
            // trigger for NOTE 1 53 127" into a port with nowhere to put the sentence.
            device.SpeaksProtocol = false;
            device.EchoReplies = false;
            var inputs = MidiSurfaceLink.Inputs();
            device.Port = inputs.Count > 0 ? inputs[0] : "";
            var starter = Core.Services.MidiSurfaces.For(device.Port);
            if (starter is not null) Core.Services.MidiSurfaces.Seed(device, starter);
            BulkEdit(() => State.Interactive.Devices.Add(device));
            StatusMessage = device.Port.Length == 0
                ? "Surface added — plug a controller in, pick its port, then switch the Interactive area on."
                : starter is not null
                    ? $"{device.Name} added on {device.Port}, with the {starter.Name} starter rows — press a pad and LEARN any that do not fire."
                    : $"{device.Name} added on {device.Port} — press LEARN, then press a pad on the surface.";
            return;
        }

        device.Triggers.Add(new DeviceTriggerConfig { Match = "BTN1", Command = "CUE GO" });
        device.Triggers.Add(new DeviceTriggerConfig { Match = "BTN2", Command = "NEXT" });
        BulkEdit(() => State.Interactive.Devices.Add(device));
        StatusMessage = link == DeviceLink.Serial
            ? $"{device.Name} added — type its port (COM3, or /dev/ttyUSB0), then switch the Interactive area on."
            : $"{device.Name} added — type its address (192.168.1.50, or host:7000), then switch the Interactive area on.";
    }

    /// <summary>Every MIDI input this machine has — the surface picker's list, refreshed with the page.</summary>
    public ObservableCollection<string> MidiInputs { get; } = new();

    /// <summary>The starter sets by name, for the page's picker.</summary>
    public EnumItem[] MidiSurfaceNames => Lists.MidiSurfaces;

    private string _midiLearnFor = "";

    /// <summary>"Press a control on Surface…" while a row is waiting to be learned — the page's own LEARN, or the desk's learn from a right-click (round 73) — else empty.</summary>
    public string MidiLearnText => _services.MidiLearn.Armed ? _services.MidiLearn.Words
        : _midiLearnFor.Length == 0 ? ""
        : $"Press a control on {_midiLearnFor} — the next thing it sends fills the row in.";

    /// <summary>Round 73: a learn waits for a control — the page's banner shows, with CANCEL.</summary>
    public bool IsMidiLearning => _services.MidiLearn.Armed || _midiLearnFor.Length > 0;

    /// <summary>Round 73: every control bound on every surface — the Interactive page's MAPPED CONTROLS, each with a FORGET.</summary>
    public IReadOnlyList<MidiBinding> MidiBindingRows => _services.MidiLearn.Bindings;

    public bool HasMidiBindings => _services.MidiLearn.Bindings.Count > 0;

    /// <summary>Round 73: the last thing learn bound, for the page ("⌁ NOTE 1 53 on APC40 → LOOK Walk-in").</summary>
    public string MidiLastLearned => _services.MidiLearn.LastLearned;

    private void RefreshMidi()
    {
        Raise(nameof(MidiLearnText));
        Raise(nameof(IsMidiLearning));
        Raise(nameof(MidiBindingRows));
        Raise(nameof(HasMidiBindings));
        Raise(nameof(MidiLastLearned));
    }

    /// <summary>The banner's CANCEL: the desk's learn and the page's alike, nothing bound.</summary>
    private void CancelMidiLearn()
    {
        _midiLearnFor = "";
        StatusMessage = _services.MidiLearn.Cancel().Message;
        _services.Devices.CancelLearn();
        RefreshMidi();
    }

    /// <summary>The ✕ beside a mapped control: that one row forgotten.</summary>
    private void ForgetMidiBinding(MidiBinding? binding)
    {
        if (binding is null) return;
        StatusMessage = _services.MidiLearn.ForgetRow(binding);
        RefreshMidi();
    }

    /// <summary>
    /// LEARN: the next line this surface sends becomes a row. Nobody can state a controller's note
    /// numbers with confidence without the hardware in front of them — not the vendor's sheet, not
    /// this desk — so the desk asks the operator to press the thing instead, and that turns a whole
    /// class of at-the-venue bug into a thirty-second gesture.
    /// </summary>
    private void LearnMidi(DeviceConfig? device)
    {
        if (device is null) return;
        _midiLearnFor = device.Name;
        RefreshMidi();
        _services.Devices.Learn(device.Name, line =>
        {
            _midiLearnFor = "";
            if (line.Length == 0)
            {
                RefreshMidi();
                return;
            }
            // Round 73: the row in its trigger form — the pad at any velocity, the fader anywhere in
            // its travel — not the one line at the one velocity it was pressed at.
            var match = MidiLines.TriggerOf(line);
            BulkEdit(() => device.Triggers.Add(new DeviceTriggerConfig { Match = match, Command = "" }));
            StatusMessage = $"Learned {match} — now choose what it does.";
            RefreshMidi();
        });
        StatusMessage = MidiLearnText;
    }

    /// <summary>Puts a starter set into this surface's own table, where it can be read and edited.</summary>
    private void SeedMidi(DeviceConfig? device)
    {
        if (device is null) return;
        var surface = Core.Services.MidiSurfaces.All.FirstOrDefault(s => s.Name == device.StarterSet)
                      ?? Core.Services.MidiSurfaces.For(device.Port);
        if (surface is null)
        {
            StatusMessage = "Choose a surface first — the starter rows are that controller's published numbers, as a starting point.";
            return;
        }
        var added = 0;
        BulkEdit(() => added = Core.Services.MidiSurfaces.Seed(device, surface));
        StatusMessage = added == 0
            ? $"{surface.Name}: every starter row is already here."
            : $"{added} {surface.Name} rows added. {surface.Note}";
    }

    /// <summary>How the machine's MIDI inputs are read; a test hands in a reader of its own.</summary>
    public Func<IReadOnlyList<string>> MidiInputReader { get; set; } = MidiSurfaceLink.Inputs;

    private int _readingMidiInputs;

    /// <summary>
    /// Refreshes the MIDI input list — on the page's own beat, never on every tick. The driver is asked on a worker, one ask at a
    /// time, and the list lands when it answers: the first ask of a process can hold its caller for seconds, and that is never this thread.
    /// </summary>
    public void RefreshMidiInputs()
    {
        if (Interlocked.Exchange(ref _readingMidiInputs, 1) != 0) return;
        var read = MidiInputReader;
        _ = Task.Run(() =>
        {
            try
            {
                var wanted = read();
                UiThread.Post(() => ShowMidiInputs(wanted));
            }
            catch (Exception ex)
            {
                Log.Warn("Listing MIDI inputs failed.", ex);
            }
            finally
            {
                Volatile.Write(ref _readingMidiInputs, 0);
            }
        });
    }

    private void ShowMidiInputs(IReadOnlyList<string> wanted)
    {
        if (MidiInputs.Count == wanted.Count && MidiInputs.SequenceEqual(wanted)) return;
        MidiInputs.Clear();
        foreach (var input in wanted) MidiInputs.Add(input);
    }

    private void RemoveDevice(DeviceConfig? device)
    {
        if (device is null) return;
        BulkEdit(() => State.Interactive.Devices.Remove(device));
        StatusMessage = $"{device.Name} removed.";
    }

    private void TestDevice(DeviceConfig? device)
    {
        if (device is null) return;
        Report(_services.Devices.Send(device.Name, device.TestText));
    }

    private void AddTrigger(DeviceConfig? device)
    {
        if (device is null) return;
        var n = device.Triggers.Count + 1;
        BulkEdit(() => device.Triggers.Add(new DeviceTriggerConfig { Match = $"BTN{n}", Command = n == 1 ? "CUE GO" : "" }));
    }

    private void RemoveTrigger(DeviceTriggerConfig? trigger)
    {
        if (trigger is null) return;
        var owner = State.Interactive.Devices.FirstOrDefault(d => d.Triggers.Contains(trigger));
        if (owner is null) return;
        BulkEdit(() => owner.Triggers.Remove(trigger));
    }

    /// <summary>The 1 s poll: links reconciled and their status words fresh; the serial port list every few seconds.</summary>
    private void PollDevices()
    {
        _services.Devices.Poll();
        var config = State.Interactive;
        var open = _services.Devices.OpenCount;
        InteractiveStatus = !config.Enabled
            ? config.Devices.Count == 0 ? "Interactive area off — add a device below." : $"Interactive area off — {config.Devices.Count} device{(config.Devices.Count == 1 ? "" : "s")} waiting."
            : $"Interactive on · {config.Devices.Count} device{(config.Devices.Count == 1 ? "" : "s")}, {open} open.";
        // Both lists cost a trip to the operating system, so they are read on the page's own beat
        // and only while somebody is looking at it — a desk that enumerated every port every second
        // would stutter on a machine with a lot of them, for a list nobody is reading.
        if (_statusTicks % 5 == 0 && SelectedPageIndex == Shell.IndexOf("Interactive"))
        {
            SerialPortsText = "Serial ports on this machine: " + DeviceService.SerialPortsText();
            RefreshMidiInputs();
        }
    }

    // ---- the Install page: a permanent install's clock, remote administration, updates ------------

    private string _installStatus = "";
    private string _installLastEvent = "";
    private string _installProblems = "";
    private string _adminUrlText = "";
    private string _updateStatus = "";
    private string _updateLastNote = "";
    private string _managementStatus = "";
    private string _supportBundleText = "";
    private string _installSignature = "";
    private List<string> _installLookChoices = new();
    private List<string> _installSoundChoices = new();

    /// <summary>"Schedule on · programme 'Daytime' until 17:00 · next: advert Lunch offer at 12:30." — the page's line.</summary>
    public string InstallStatus { get => _installStatus; private set => Set(ref _installStatus, value); }

    /// <summary>The last thing the clock did, with its time.</summary>
    public string InstallLastEvent { get => _installLastEvent; private set => Set(ref _installLastEvent, value); }

    /// <summary>Every row that cannot do what it says, one line each; "" when all is well.</summary>
    public string InstallProblems { get => _installProblems; private set => Set(ref _installProblems, value); }

    /// <summary>Where the ADMIN page is, or why there is none.</summary>
    public string AdminUrlText { get => _adminUrlText; private set => Set(ref _adminUrlText, value); }

    public string UpdateStatus { get => _updateStatus; private set => Set(ref _updateStatus, value); }

    public string UpdateLastNote { get => _updateLastNote; private set => Set(ref _updateLastNote, value); }

    public string ManagementStatus { get => _managementStatus; private set => Set(ref _managementStatus, value); }

    public string SupportBundleText { get => _supportBundleText; private set => Set(ref _supportBundleText, value); }

    /// <summary>The day's rows: programme windows and firings in time order, with NOW and done.</summary>
    public ObservableCollection<InstallRow> InstallTimeline { get; } = new();

    /// <summary>The show's look names, for the rows' pickers.</summary>
    public List<string> InstallLookChoices { get => _installLookChoices; private set => Set(ref _installLookChoices, value); }

    /// <summary>The VOGs of the Audio page's library, by name, for an announcement's sound.</summary>
    public List<string> InstallSoundChoices { get => _installSoundChoices; private set => Set(ref _installSoundChoices, value); }

    private void AddSlot(SlotKind kind)
    {
        var count = State.Install.Slots.Count(s => s.Kind == kind) + 1;
        var slot = new ScheduleSlotConfig
        {
            Kind = kind,
            Name = kind switch
            {
                SlotKind.Programme => count == 1 ? "Daytime" : $"Programme {count}",
                SlotKind.Advert => count == 1 ? "Offer" : $"Advert {count}",
                _ => count == 1 ? "Closing time" : $"Announcement {count}",
            },
            Start = kind == SlotKind.Programme ? "09:00" : "12:00",
            End = kind == SlotKind.Programme ? "17:00" : "18:00",
            EveryMinutes = kind == SlotKind.Programme ? 0 : 60,
            DurationSeconds = kind == SlotKind.Announcement ? 20 : 30,
            Text = kind == SlotKind.Announcement ? "The store closes in 15 minutes" : "",
            Look = kind == SlotKind.Announcement ? "" : State.LooksAndCues.Looks.FirstOrDefault()?.Name ?? "",
        };
        BulkEdit(() => State.Install.Slots.Add(slot));
        StatusMessage = kind switch
        {
            SlotKind.Programme => $"{slot.Name} added — pick its look, its days and its hours; switch the schedule on when the rota is right.",
            SlotKind.Advert => $"{slot.Name} added — pick its look, when it fires and for how long; name screens to keep the others as they are.",
            _ => $"{slot.Name} added — its words, a VOG, when it fires; ANNOUNCE {slot.Name} fires it by hand.",
        };
        RefreshInstallTimeline(force: true);
    }

    private void RemoveSlot(ScheduleSlotConfig? slot)
    {
        if (slot is null) return;
        BulkEdit(() => State.Install.Slots.Remove(slot));
        StatusMessage = $"{slot.Name} removed.";
        RefreshInstallTimeline(force: true);
    }

    private void PlaySlot(ScheduleSlotConfig? slot)
    {
        if (slot is null) return;
        Report(slot.Kind == SlotKind.Advert
            ? _services.Actions.Execute(new ShowAction(ShowActionKind.AdvertPlay, slot.Name), ActionOrigin.Desk)
            : _services.Actions.Execute(new ShowAction(ShowActionKind.Announce, slot.Name), ActionOrigin.Desk));
    }

    private void EndInstallOverride()
    {
        var on = _services.Install.Runtime.Override;
        if (on is null)
        {
            StatusMessage = "Nothing is on over the programme.";
            return;
        }
        Report(_services.Actions.Execute(on.Kind == SlotKind.Advert ? ShowActionKind.AdvertOff : ShowActionKind.AnnounceOff, ActionOrigin.Desk));
    }

    private void BuildSupportBundle()
    {
        try
        {
            var dir = _services.Store.BaseDirectory;
            var path = System.IO.Path.Combine(dir, SupportBundle.FileNameFor(DateTime.Now));
            var info = string.Join(Environment.NewLine,
                $"Patterns support bundle — {DateTime.Now:yyyy-MM-dd HH:mm}",
                $"Site: {(State.Install.SiteName.Length > 0 ? State.Install.SiteName : "(unnamed)")} · machine {Environment.MachineName}",
                $"Build: {UpdateService.RunningVersion} · .NET {Environment.Version} · {Environment.OSVersion}",
                $"Show: {State.Name} · folder {dir}",
                $"Health: {HealthMonitor.Summary(DateTime.UtcNow)}",
                $"Install: {_services.Install.Status}",
                $"Update: {_services.Updates.Status}",
                $"Management: {_services.Management.Status}");
            var entries = SupportBundle.Build(dir, path, info, _services.Kernel.SecretValues());   // round 89: the kept addresses join the show's secret values
            SupportBundleText = $"Written: {path} ({entries.Count} entries — {string.Join(", ", entries)}).";
            StatusMessage = $"Support bundle written beside the settings: {System.IO.Path.GetFileName(path)}.";
            Log.Info($"Support bundle written: {path}");
        }
        catch (Exception ex)
        {
            SupportBundleText = $"Could not write the bundle: {ex.Message}";
            Log.Warn("Support bundle failed.", ex);
        }
    }

    private void ApplyUpdate()
    {
        // The desk's own button needs no passcode: whoever sits at the machine owns it.
        Report(_services.Updates.Apply("", ActionOrigin.Desk, byPolicy: true));
    }

    /// <summary>The 1 s poll: the clock ticks, the folders and the check-in follow, the page's words refresh.</summary>
    /// <summary>The install schedule's clock: a programme or an advert going up on time is the install's GO, so it ticks in the critical lane.</summary>
    private void PollInstallSchedule() => _services.Install.Tick();

    /// <summary>The Install page's own second — the update folder scanned, the update window, the management check-in, the lines and the day's rows — in the housekeeping lane.</summary>
    private void PollInstall()
    {
        if (_statusTicks % 5 == 0) _services.Updates.Scan();
        _services.Updates.TickWindow(DateTime.Now);
        _services.Management.Tick(DateTime.UtcNow);
        InstallStatus = _services.Install.Status;
        InstallLastEvent = _services.Install.LastEvent;
        UpdateStatus = _services.Updates.Status;
        UpdateLastNote = _services.Updates.LastNote;
        ManagementStatus = _services.Management.Status;
        var passcode = State.Install.AdminPasscode;
        AdminUrlText = passcode.Length == 0
            ? "No passcode: the web remote has no ADMIN page and RESTART / UPDATE APPLY on the wire are refused."
            : State.Control.Enabled
                ? $"ADMIN page: {(_services.Control.RemoteUrls().Skip(1).FirstOrDefault() ?? _services.Control.RemoteUrls()[0])}admin"
                : "ADMIN page: switch remote control on (Remote page) to reach it.";
        RefreshInstallTimeline(force: false);
    }

    /// <summary>The day's rows and the pickers, rebuilt when the rows or the lists change (a cheap signature) and every few seconds for NOW / done.</summary>
    private void RefreshInstallTimeline(bool force)
    {
        var cfg = State.Install;
        var sb = new System.Text.StringBuilder();
        foreach (var s in cfg.Slots) sb.Append(s.Id).Append(s.Name).Append(s.Kind).Append(s.Enabled).Append(s.Days).Append(s.From).Append(s.Until).Append(s.Start).Append(s.End).Append(s.EveryMinutes).Append(s.DurationSeconds).Append(s.Look).Append(s.Text).Append(s.Sound).Append(s.Screens).Append('|');
        sb.Append(cfg.IdleLook).Append('|');
        foreach (var l in State.LooksAndCues.Looks) sb.Append(l.Name).Append(',');
        sb.Append('|');
        foreach (var i in State.Stingers.Items) sb.Append(i.DisplayName).Append(i.Kind).Append(',');
        var signature = sb.ToString();
        var changed = signature != _installSignature;
        if (!force && !changed && _statusTicks % 10 != 0) return;
        _installSignature = signature;
        var now = DateTime.Now;
        InstallTimeline.Clear();
        foreach (var row in Schedule.Timeline(cfg, DateOnly.FromDateTime(now)))
        {
            InstallTimeline.Add(new InstallRow(row.TimeText, row.KindText, row.Name, row.Detail, row.StateAt(now)));
        }
        Raise(nameof(InstallTimeline));
        var problems = Schedule.Problems(cfg, State);
        InstallProblems = problems.Count == 0 ? "" : string.Join(Environment.NewLine, problems.Select(p => "⚠ " + p));
        if (changed || force)
        {
            InstallLookChoices = State.LooksAndCues.Looks.Select(l => l.Name).ToList();
            InstallSoundChoices = State.Stingers.Items.Where(i => i.Kind == StingerKind.Vog).Select(i => i.DisplayName).ToList();
        }
    }

    // ---- admin ---------------------------------------------------------------

    private const double SparkW = 300;
    private const double SparkH = 56;

    private string _adminCpuText = "—";
    private string _adminMemText = "—";
    private string _adminGpuText = "—";
    private string _adminRenderText = "—";
    private string _adminExtrasText = "—";
    private string _gpuActiveText = "";
    private string _graphicsApplyStatus = "";
    private string _machineOverview = "";
    private Avalonia.Points _adminCpuSpark = new();
    private Avalonia.Points _adminRamSpark = new();
    private Avalonia.Points _adminFpsSpark = new();
    private Avalonia.Points _adminGpuSpark = new();
    private Avalonia.Points _adminVramSpark = new();
    private string _adminVramText = "—";
    private string _suggestionsKey = "";
    private string? _cpuNameCache;
    private int _statusTicks;

    public string AdminCpuText { get => _adminCpuText; private set => Set(ref _adminCpuText, value); }
    public string AdminMemText { get => _adminMemText; private set => Set(ref _adminMemText, value); }
    public string AdminGpuText { get => _adminGpuText; private set => Set(ref _adminGpuText, value); }
    public string AdminRenderText { get => _adminRenderText; private set => Set(ref _adminRenderText, value); }
    public string AdminExtrasText { get => _adminExtrasText; private set => Set(ref _adminExtrasText, value); }
    public string GpuActiveText { get => _gpuActiveText; private set => Set(ref _gpuActiveText, value); }
    public string GraphicsApplyStatus { get => _graphicsApplyStatus; private set => Set(ref _graphicsApplyStatus, value); }
    public string MachineOverview { get => _machineOverview; private set => Set(ref _machineOverview, value); }
    public Avalonia.Points AdminCpuSpark { get => _adminCpuSpark; private set => Set(ref _adminCpuSpark, value); }
    public Avalonia.Points AdminRamSpark { get => _adminRamSpark; private set => Set(ref _adminRamSpark, value); }
    public Avalonia.Points AdminFpsSpark { get => _adminFpsSpark; private set => Set(ref _adminFpsSpark, value); }

    /// <summary>The card's busy share and its memory in use over the last three minutes — lines like CPU and memory (round 15), with the words beside them.</summary>
    public Avalonia.Points AdminGpuSpark { get => _adminGpuSpark; private set => Set(ref _adminGpuSpark, value); }
    public Avalonia.Points AdminVramSpark { get => _adminVramSpark; private set => Set(ref _adminVramSpark, value); }
    public string AdminVramText { get => _adminVramText; private set => Set(ref _adminVramText, value); }

    // ---- the dashboard: HEALTH AT A GLANCE ---------------------------------------------

    private CheckFacts? _dashboardFacts;
    private string _dashboardHeadline = "Reading the machine…";
    private string _dashboardDetail = "the first numbers arrive within a second.";
    private string _dashboardUptime = "";
    private Avalonia.Media.IBrush _dashboardDot = LightBrushes.For(CheckLight.Grey);
    private Avalonia.Points _adminCpuDaySpark = new();
    private Avalonia.Points _adminRamDaySpark = new();
    private Avalonia.Points _adminFpsDaySpark = new();
    private Avalonia.Points _adminGpuDaySpark = new();
    private Avalonia.Points _adminVramDaySpark = new();
    private string _adminDayText = "the day's lines appear after the first minute";

    /// <summary>The twelve tiles — outputs, render, CPU, memory, GPU, NDI, stream, audio, remote, watchdog, power, disk — updated in place.</summary>
    public ObservableCollection<DashboardTileView> DashboardTiles { get; } = new();

    /// <summary>"All clear" / "Ready, with cautions — NDI" / "Attention needed — CPU, POWER".</summary>
    public string DashboardHeadline { get => _dashboardHeadline; private set => Set(ref _dashboardHeadline, value); }
    public string DashboardDetail { get => _dashboardDetail; private set => Set(ref _dashboardDetail, value); }
    public string DashboardUptime { get => _dashboardUptime; private set => Set(ref _dashboardUptime, value); }
    public Avalonia.Media.IBrush DashboardDot { get => _dashboardDot; private set => Set(ref _dashboardDot, value); }

    /// <summary>The day so far: the 30-second aggregates as lines beside the last three minutes.</summary>
    public Avalonia.Points AdminCpuDaySpark { get => _adminCpuDaySpark; private set => Set(ref _adminCpuDaySpark, value); }
    public Avalonia.Points AdminRamDaySpark { get => _adminRamDaySpark; private set => Set(ref _adminRamDaySpark, value); }
    public Avalonia.Points AdminFpsDaySpark { get => _adminFpsDaySpark; private set => Set(ref _adminFpsDaySpark, value); }
    public Avalonia.Points AdminGpuDaySpark { get => _adminGpuDaySpark; private set => Set(ref _adminGpuDaySpark, value); }
    public Avalonia.Points AdminVramDaySpark { get => _adminVramDaySpark; private set => Set(ref _adminVramDaySpark, value); }
    public string AdminDayText { get => _adminDayText; private set => Set(ref _adminDayText, value); }

    public ObservableCollection<SuggestionRow> AdminSuggestions { get; } = new();
    public ObservableCollection<GpuRow> GpuRows { get; } = new();
    public ObservableCollection<string> GpuAdapterNames { get; } = new();

    public bool GpuSpecificVisible => State.Admin.Graphics.Preference == GpuPreferenceKind.Specific;

    /// <summary>Where clips decode this run, and why — the safe run after a native fault says so here.</summary>
    public string VideoDecodingText => _services.VideoDecodingWords + " A change reaches the next clip that is mounted.";

    /// <summary>What the last run ended in, when the watchdog brought this one up after a crash; "" on a clean start.</summary>
    public string LastCrashText => _services.LastCrash?.Sentence ?? "";

    public bool LastCrashVisible => _services.LastCrash is not null;

    private string _screensOwnedText = "";

    /// <summary>
    /// Who has this show folder's screens, in a line: this desk while its outputs are live, or —
    /// after a crash or a hang — what this start found still playing and what it did about it.
    /// </summary>
    public string ScreensOwnedText { get => _screensOwnedText; private set => Set(ref _screensOwnedText, value); }

    /// <summary>The Copy support info payload (also used by tests to sanity-check content).</summary>
    public string BuildSupportInfo() => _services.Metrics.SupportInfo();

    // ---- the super-check ----------------------------------------------------------------------

    private RelayCommand? _runSuperCheck;
    private string _superCheckHeadline = "";
    private string _superCheckLevelText = "";
    private string _superCheckSavedText = "";
    private string _superCheckText = "";
    private Avalonia.Media.IBrush _superCheckDot = Avalonia.Media.Brushes.Gray;

    public RelayCommand RunSuperCheckCommand => _runSuperCheck ??= new RelayCommand(RunSuperCheck);

    private RelayCommand? _newPairingToken;

    /// <summary>Round 65: a fresh pairing token — the show's, saved with it; every remote paired with the old one is cut off until the new one is typed into it.</summary>
    public RelayCommand NewPairingTokenCommand => _newPairingToken ??= new RelayCommand(() => _services.BulkEdit(() => State.Control.Token = PairingToken.New()));

    private string? _tokenTyped;
    private string _tokenEntryWords = "";

    /// <summary>
    /// The Remote page's pairing token box. The box hands its text here when it is left (its binding updates on lost focus), so
    /// a token half typed is never the one in use and never cuts a paired remote off. What it hands reaches the show's token
    /// only when this desk takes it — empty (open), or a token whose Show Bus 1.3 §13.5.1 canonical form is letters and digits
    /// and is the key the legacy proof compares (<see cref="PairingToken.EntryRefusal"/>); a token it refuses stays in the box,
    /// with the contract's words below it (<see cref="TokenEntryWords"/>), and the token in use is unchanged. NEW TOKEN's
    /// tokens are always taken.
    /// </summary>
    public string PairingTokenEntry
    {
        get => _tokenTyped ?? State.Control.Token;
        set
        {
            var typed = value ?? "";
            if (PairingToken.EntryRefusal(typed.Trim()) is { } why)
            {
                _tokenTyped = typed;
                TokenEntryWords = why + " — not taken: the pairing token stays as it was";
                return;
            }
            _tokenTyped = null;
            TokenEntryWords = "";
            State.Control.Token = typed;
        }
    }

    /// <summary>Why the token typed in the box was not taken; "" when it was.</summary>
    public string TokenEntryWords { get => _tokenEntryWords; private set => Set(ref _tokenEntryWords, value); }

    /// <summary>
    /// A token the show already holds that this desk would not take now (saved by an older build) is kept — the legacy proof and
    /// the web header still take it — and the Remote page says so beside it, in Show Bus 1.3 §13.5.1's or §13.6.8's words; ""
    /// otherwise.
    /// </summary>
    public string PairingTokenShapeWords => PairingToken.LinkWords(State.Control.Token);

    /// <summary>The show's token changed — typed, NEW TOKEN, a show loaded: the box shows it, and a refused entry's words go.</summary>
    private void PairingTokenChanged()
    {
        _tokenTyped = null;
        TokenEntryWords = "";
        Raise(nameof(PairingTokenEntry));
        Raise(nameof(PairingTokenShapeWords));
    }

    public ObservableCollection<CheckRowView> SuperCheckRows { get; } = new();

    public string SuperCheckHeadline { get => _superCheckHeadline; private set => Set(ref _superCheckHeadline, value); }
    public string SuperCheckLevelText { get => _superCheckLevelText; private set => Set(ref _superCheckLevelText, value); }
    public string SuperCheckSavedText { get => _superCheckSavedText; private set => Set(ref _superCheckSavedText, value); }

    /// <summary>The report as plain text (the Copy button's payload).</summary>
    public string SuperCheckText { get => _superCheckText; private set => Set(ref _superCheckText, value); }

    public Avalonia.Media.IBrush SuperCheckDot { get => _superCheckDot; private set => Set(ref _superCheckDot, value); }

    public bool HasSuperCheck => SuperCheckRows.Count > 0;

    /// <summary>One press: every fact, every light, the level — on the page and in a file beside the exe.</summary>
    public void RunSuperCheck()
    {
        var report = _services.Metrics.RunSuperCheck();
        SuperCheckRows.Clear();
        foreach (var row in report.Rows)
        {
            SuperCheckRows.Add(new CheckRowView(row.Section, row.Item, row.Value, row.Note, LightBrush(row.Light)));
        }
        SuperCheckHeadline = report.Headline;
        SuperCheckDot = LightBrush(report.Overall);
        SuperCheckLevelText = report.Level.Reasons.Count > 0
            ? $"Level: {report.Level.Name} (score {report.Level.Score}) — {string.Join("; ", report.Level.Reasons)}"
            : $"Level: {report.Level.Name} (score {report.Level.Score})";
        SuperCheckText = SuperCheck.ToText(report);
        var path = _services.Metrics.LastReportPath;
        SuperCheckSavedText = path.Length > 0 ? $"Saved: {path}" : "The report could not be written beside the exe — copy it instead.";
        Raise(nameof(HasSuperCheck));
        StatusMessage = $"Super-check: {report.Headline}";
    }

    private static Avalonia.Media.IBrush LightBrush(CheckLight light) => light switch
    {
        CheckLight.Green => Avalonia.Media.Brush.Parse("#2EE68A"),
        CheckLight.Amber => Avalonia.Media.Brush.Parse("#FFC24D"),
        CheckLight.Red => Avalonia.Media.Brush.Parse("#E0342E"),
        _ => Avalonia.Media.Brush.Parse("#4A505E"),
    };

    /// <summary>The Admin pages (the machine, help) take the room: the screens reduce to a strip while one is selected.</summary>
    public bool PageWantsRoom => !_isRunLayout && Shell.Pages[_page].Group == ShellGroup.Admin;

    private void OnGraphicsChoiceChanged()
    {
        GpuService.RecordAppliedPath(State);
        var registry = GpuService.ApplyWindowsPreference(State.Admin.Graphics);
        GraphicsApplyStatus = (registry.Length > 0 ? registry + " " : "") +
                              "Takes effect at the next start — use Restart app below.";
        RebuildGpuRows();
        Raise(nameof(GpuSpecificVisible));
    }

    private void RebuildGpuRows()
    {
        GpuRows.Clear();
        GpuAdapterNames.Clear();
        var adapters = GpuService.Adapters;
        var best = GpuSelector.ChooseBest(adapters);
        for (var i = 0; i < adapters.Count; i++)
        {
            var gpu = adapters[i];
            var badges = new List<string>();
            if (gpu.DedicatedVideoMemoryMB > 0) badges.Add($"{gpu.DedicatedVideoMemoryMB / 1024.0:0.#} GB");
            badges.Add(gpu.VendorName);
            if (i == best) badges.Add("best");
            if (gpu.IsSoftware) badges.Add("software fallback");
            if (string.Equals(gpu.Name, GpuService.ActiveAdapterName, StringComparison.OrdinalIgnoreCase) ||
                (GpuService.ActiveAdapterName.Length == 0 && i == GpuService.RequestedIndex))
            {
                badges.Add("selected");
            }
            GpuRows.Add(new GpuRow(gpu.Name, string.Join(" · ", badges)));
            if (!gpu.IsSoftware) GpuAdapterNames.Add(gpu.Name);
        }
        if (adapters.Count == 0)
        {
            GpuRows.Add(new GpuRow("No adapters detected", "GPU detection runs on Windows."));
        }
        if (GpuAdapterNames.Count == 0) GpuAdapterNames.Add("");
        GpuActiveText = GpuService.ActiveAdapterName.Length > 0
            ? $"Rendering on: {GpuService.ActiveAdapterName}"
            : GpuService.RequestedName.Length > 0
                ? $"Will render on: {GpuService.RequestedName}"
                : "Adapter choice: Windows default";
    }

    private void RestartApp()
    {
        if (!LaunchOptions.IsChild)
        {
            StatusMessage = "Restart in place needs the watchdog (see Stability below) — with it off, close and reopen Patterns instead.";
            return;
        }
        // Round 76: with the outputs live the restart is a handover — the replacement boots beside this
        // desk and takes the screens once its own picture is over them; nothing goes dark.
        var handover = _services.TryHandoverRestart();
        if (handover.Length > 0)
        {
            StatusMessage = handover;
            Log.Info("Handover restart requested from the Machine page.");
            return;
        }
        var code = _services.PrepareRestart();
        StatusMessage = "Restarting — the show comes straight back…";
        Log.Info("Restart requested from the Machine page.");
        (Avalonia.Application.Current?.ApplicationLifetime
            as Avalonia.Controls.ApplicationLifetimes.IControlledApplicationLifetime)?.Shutdown(code);
    }

    private void OpenAppFolder()
    {
        var dir = _services.Store.BaseDirectory;
        StatusMessage = $"App folder: {dir}";
        InExplorer(dir);
    }

    /// <summary>A set's folder in Explorer. The status line reaches the wire, and a set can be named after a person: it says no path.</summary>
    internal void OpenFolder(string dir)
    {
        if (dir.Length == 0) return;
        StatusMessage = OperatingSystem.IsWindows() ? "The folder opens in Explorer." : "A folder opens from here on Windows; the page says where it is.";
        InExplorer(dir);
    }

    private static void InExplorer(string dir)
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), $"\"{dir}\"")
            {
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            Log.Warn("Could not open a folder in Explorer.", ex);
        }
    }

    private void PollAdmin()
    {
        var metrics = _services.Metrics;
        RefreshDashboard(metrics.Current);
        if (metrics.Current is not { } s) return;

        AdminCpuText = $"this app {Pct(s.CpuAppPct)} · whole computer {Pct(s.CpuSystemPct)}";
        AdminMemText = $"this app {Mb(s.RamAppMB)}" +
                       (s.PrivateMB >= 0 ? $" (private {Mb(s.PrivateMB)}, managed heap {Mb(s.ManagedMB)})" : "") +
                       $" · computer {Pct(s.RamSystemPct)}" +
                       (s.RamTotalMB > 0 ? $" of {s.RamTotalMB / 1024.0:0.0} GB" : "");
        AdminGpuText = s.GpuBusyPct >= 0 ? $"busy {Pct(s.GpuBusyPct)} — the card's share of its time" : "busy n/a — no reading from this card";
        AdminVramText = (s.VramTotalMB > 0
            ? $"in use {Mb(s.VramUsedMB)} of {Mb(s.VramTotalMB)}{(s.VramUsedMB >= 0 ? $" ({s.VramUsedMB / s.VramTotalMB * 100:0}%)" : "")}"
            : "in use n/a — no reading from this card") + " · " + Patterns.App.Rendering.GpuCacheGovernor.Words;   // round 69: the GPU cache as governed
        AdminRenderText = s.OutputWindows > 0
            ? $"outputs {s.OutputFps:0} fps × {s.OutputWindows} window{(s.OutputWindows == 1 ? "" : "s")} · " +
              $"preview {s.PreviewFps:0} fps · worst frame {s.WorstFrameMs:0.0} ms" +
              (s.SlowFrames > 0 ? $" · {s.SlowFrames} slow" : "")
            : $"preview {s.PreviewFps:0} fps — outputs closed";
        AdminExtrasText = $"threads {s.Threads} · handles {s.Handles}" +
                          (s.GcPausePct >= 0 ? $" · GC pause {s.GcPausePct:0.0}%" : "") +
                          (s.LohMB >= 0 ? $" · gen 2 × {s.GcGen2} · large objects {Mb(s.LohMB)} · last pause {s.GcLastPauseMs:0.0} ms" : "") +   // round 69: the collector's facts
                          (s.DiskFreeGB >= 0 ? $" · disk free {s.DiskFreeGB:0.0} GB" : "") +
                          $" · {(s.OnBattery ? $"ON BATTERY{(s.BatteryPct >= 0 ? $" {s.BatteryPct}%" : "")}" : "mains power")}";

        AdminCpuSpark = Spark(metrics.History.Tail(180, x => x.CpuSystemPct), 100);
        AdminRamSpark = Spark(metrics.History.Tail(180, x => x.RamAppMB), null);
        AdminFpsSpark = Spark(metrics.History.Tail(180, x => x.OutputWindows > 0 ? x.OutputFps : x.PreviewFps), 66);
        // The card's lines: its busy share against 100, its memory in use against the card's total (a card
        // with no reading draws a flat line along the bottom rather than nothing).
        AdminGpuSpark = Spark(metrics.History.Tail(180, x => Math.Max(0, x.GpuBusyPct)), 100);
        AdminVramSpark = Spark(metrics.History.Tail(180, x => Math.Max(0, x.VramUsedMB)), s.VramTotalMB > 0 ? s.VramTotalMB : null);

        // The list is rebuilt when a suggestion comes, goes or changes its light; a reading that moves within one light (the
        // count, the percentage, the free space) replaces its own row in place, so the person reads it live and the list never churns.
        var key = string.Join("|", metrics.Suggestions.Select(x => x.Id + (int)x.Severity));
        if (key != _suggestionsKey)
        {
            _suggestionsKey = key;
            AdminSuggestions.Clear();
            foreach (var advice in metrics.Suggestions)
            {
                AdminSuggestions.Add(new SuggestionRow(advice.Said, advice.Detail, SeverityBrush(advice)));
            }
        }
        else
        {
            for (var i = 0; i < metrics.Suggestions.Count && i < AdminSuggestions.Count; i++)
            {
                var advice = metrics.Suggestions[i];
                var shown = AdminSuggestions[i];
                if (shown.Title != advice.Said || shown.Detail != advice.Detail)
                    AdminSuggestions[i] = shown with { Title = advice.Said, Detail = advice.Detail };
            }
        }

        // The overview every half minute — and as soon as the probe's first reading lands, so the desk's
        // own lines give way to Windows' words within a tick of them arriving (round 65.9), never a minute later.
        if (MachineOverview.Length == 0 || _statusTicks % 30 == 0 || (!_machineOverviewFromProbe && !MachineProbe.Read().IsEmpty))
        {
            MachineOverview = BuildMachineOverview(s);
            RefreshRig();
        }

        static string Pct(double v) => v < 0 ? "n/a" : $"{v:0}%";
        static string Mb(double v) => v < 0 ? "n/a" : v >= 1024 ? $"{v / 1024.0:0.0} GB" : $"{v:0} MB";
    }

    /// <summary>
    /// HEALTH AT A GLANCE: the facts every five seconds (a probe or two), the live sample every
    /// second, the tiles updated in place, the verdict over them and the advice, and the day's lines.
    /// </summary>
    private void RefreshDashboard(MetricSample? now)
    {
        if (_dashboardFacts is null || _statusTicks % 5 == 0) _dashboardFacts = _services.Metrics.GatherFacts();
        var facts = _dashboardFacts;
        var tiles = HealthDashboard.Tiles(facts, now);
        if (DashboardTiles.Count != tiles.Count)
        {
            DashboardTiles.Clear();
            foreach (var tile in tiles) DashboardTiles.Add(new DashboardTileView(tile));
        }
        else
        {
            for (var i = 0; i < tiles.Count; i++) DashboardTiles[i].Update(tiles[i]);
        }
        var verdict = HealthDashboard.Verdict(tiles, _services.Metrics.Suggestions);
        DashboardHeadline = verdict.Headline;
        DashboardDetail = verdict.Detail;
        DashboardDot = LightBrushes.For(verdict.Light);
        DashboardUptime = HealthDashboard.Uptime(facts.UptimeSeconds);

        var day = _services.Metrics.History.LongTerm;
        if (day.Count >= 2)
        {
            AdminCpuDaySpark = Spark(SparklinePath.Downsample(day.Select(x => Math.Max(0, x.CpuSystemPct)).ToList(), 180), 100);
            AdminRamDaySpark = Spark(SparklinePath.Downsample(day.Select(x => Math.Max(0, x.RamAppMB)).ToList(), 180), null);
            AdminFpsDaySpark = Spark(SparklinePath.Downsample(day.Select(x => x.OutputWindows > 0 ? x.OutputFps : x.PreviewFps).ToList(), 180), 66);
            AdminGpuDaySpark = Spark(SparklinePath.Downsample(day.Select(x => Math.Max(0, x.GpuBusyPct)).ToList(), 180), 100);
            AdminVramDaySpark = Spark(SparklinePath.Downsample(day.Select(x => Math.Max(0, x.VramUsedMB)).ToList(), 180), now is { VramTotalMB: > 0 } ? now.VramTotalMB : null);
            var minutes = day.Count * MetricsHistory.AggregateEvery / 60;
            AdminDayText = minutes >= 60 ? $"the day so far: {minutes / 60} h {minutes % 60:00} min of 30-second averages" : $"the day so far: {minutes} min of 30-second averages";
        }
    }

    private static Avalonia.Media.IBrush SeverityBrush(HealthSuggestion s) => s switch
    {
        { Severity: HealthSeverity.Warning } => Avalonia.Media.Brush.Parse("#FF5C7A"),
        { Severity: HealthSeverity.Advice } => Avalonia.Media.Brush.Parse("#FFC24D"),
        { Id: "all-clear" } => Avalonia.Media.Brush.Parse("#2EE68A"),
        _ => Avalonia.Media.Brush.Parse("#9AA7B8"),
    };

    private static Avalonia.Points Spark(IReadOnlyList<double> values, double? fixedMax)
    {
        var points = new Avalonia.Points();
        foreach (var (x, y) in SparklinePath.Points(values, SparkW, SparkH, fixedMax))
        {
            points.Add(new Avalonia.Point(x, y));
        }
        return points;
    }

    // ---- the known-good rig (round 65.9) ---------------------------------------------------

    private string _rigText = "";
    private bool _machineOverviewFromProbe;
    private RelayCommand? _saveKnownGood, _forgetKnownGood;

    /// <summary>KNOWN GOOD RIG: not saved, or the drift's headline with every line that moved.</summary>
    public string RigText { get => _rigText; private set => Set(ref _rigText, value); }

    private string _commissioningText = "";

    /// <summary>COMMISSIONING (round 65.10): the seven stages with their marks and the next step, from the flow's evidence.</summary>
    public string CommissioningText { get => _commissioningText; private set => Set(ref _commissioningText, value); }

    /// <summary>The rig of the moment saved as the commissioned one — the executor's words on the status line.</summary>
    public RelayCommand SaveKnownGoodCommand => _saveKnownGood ??= new RelayCommand(() =>
    {
        var result = _services.Actions.Execute(new ShowAction(ShowActionKind.RigSaveKnownGood), ActionOrigin.Desk);
        StatusMessage = result.Message;
        RefreshRig();
    });

    /// <summary>Drops the commissioned rig; the comparison stops until the next save.</summary>
    public RelayCommand ForgetKnownGoodCommand => _forgetKnownGood ??= new RelayCommand(() =>
    {
        _services.Kernel.KnownGood.Forget();
        StatusMessage = "The known-good rig was forgotten — SAVE KNOWN GOOD once the rig is right again.";
        RefreshRig();
    });

    /// <summary>The block's words from the kernel's known-good rig and the comparison of the moment.</summary>
    public void RefreshRig()
    {
        try
        {
            var flow = _services.Actions.CommissioningReport();
            CommissioningText = string.Join(Environment.NewLine, new[] { char.ToUpperInvariant(flow.Headline[0]) + flow.Headline[1..] }.Concat(flow.Words));
        }
        catch (Exception ex)
        {
            Log.Warn("The commissioning block could not be read.", ex);
        }
        try
        {
            var known = _services.Kernel.KnownGood;
            if (known.Known is null)
            {
                RigText = "Not saved. Once the rig is right — every display on its contract, the driver you commissioned, the audio devices in place — press SAVE KNOWN GOOD; every boot then compares the machine against it and says what moved.";
                return;
            }
            var drift = _services.Actions.RigDriftNow();
            var saved = $"Saved {known.Known.TakenUtc.ToLocalTime():yyyy-MM-dd HH:mm}{(known.Known.Note.Length > 0 ? $" ({known.Known.Note})" : "")}";
            if (drift is null)
            {
                RigText = saved + " — the machine is still being read.";
                return;
            }
            var lines = new List<string> { (drift.Same ? "✓ " : "! ") + char.ToUpperInvariant(drift.Headline[0]) + drift.Headline[1..] };
            lines.AddRange(drift.Lines.Where(l => !l.Same).Select(l => (l.Severe ? "!! " : "! ") + l.Words));
            RigText = string.Join(Environment.NewLine, lines);
        }
        catch (Exception ex)
        {
            Log.Warn("The known-good block could not be read.", ex);
        }
    }

    private RelayCommand? _showNotices;
    private bool _noticesOpen;

    /// <summary>The Machine page's <i>Third-party notices</i>: opens the licences' box under the button, and closes it.</summary>
    public RelayCommand ShowNoticesCommand => _showNotices ??= new RelayCommand(() =>
    {
        if (!_noticesOpen && NoticesText.Length == 0)
        {
            NoticesText = ThirdPartyNotices.Read();
            Raise(nameof(NoticesText));
        }
        NoticesOpen = !NoticesOpen;
    });

    /// <summary>Whether the licences' box is open.</summary>
    public bool NoticesOpen { get => _noticesOpen; private set => Set(ref _noticesOpen, value); }

    /// <summary>What the box shows: read from the exe at the first press, empty before it.</summary>
    public string NoticesText { get; private set; } = "";

    private string BuildMachineOverview(MetricSample s)
    {
        try
        {
            // Round 65.9: the machine as Windows describes it — build, Windows, CPU, every GPU with its
            // driver, every display with its mode and EDID, every audio endpoint, power, GPU scheduling.
            var facts = MachineProbe.Read();
            _machineOverviewFromProbe = !facts.IsEmpty;
            if (!facts.IsEmpty)
            {
                var full = new List<string>(facts.Lines) { $"Folder: {_services.Store.BaseDirectory}" };
                return string.Join(Environment.NewLine, full);
            }
            _cpuNameCache ??= WinRegistry.ReadCpuName();
            var parts = new List<string>
            {
                $"{Environment.MachineName} · {System.Runtime.InteropServices.RuntimeInformation.OSDescription}",
                $"CPU: {(_cpuNameCache.Length > 0 ? _cpuNameCache : "unknown")} · {Environment.ProcessorCount} threads",
            };
            if (s.RamTotalMB > 0) parts.Add($"RAM: {s.RamTotalMB / 1024.0:0.0} GB");
            var screens = _services.Screens.All;
            if (screens.Count > 0)
            {
                parts.Add("Screens: " + string.Join(", ",
                    screens.Select(sc => $"{sc.Bounds.Width}×{sc.Bounds.Height}{(sc.IsPrimary ? "★" : "")}")));
            }
            parts.Add($"App: Patterns · .NET {Environment.Version} · folder {_services.Store.BaseDirectory}");
            return string.Join(Environment.NewLine, parts);
        }
        catch (Exception ex)
        {
            Log.Warn("Machine overview failed.", ex);
            return "";
        }
    }
}
