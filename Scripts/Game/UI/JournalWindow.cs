using System.Linq;
using System.Text;
using BlueprintHospital.Sim.Core;
using Godot;

namespace BlueprintHospital.Game.UI;

/// <summary>The Journal: everything announced on the ticker this session, and the records of patients who have left.</summary>
public partial class JournalWindow : GameWindow
{
    private readonly Simulation _sim;
    private readonly Button _eventsTab, _recordsTab;
    private readonly RichTextLabel _text = Ui.Rich(480);
    private bool _records;
    private int _shown = -1;

    public JournalWindow(Simulation sim, bool records = false) : base("Journal", new Vector2(980, 600))
    {
        _sim = sim;
        var row = Ui.HBox(4);
        _eventsTab = Ui.Tab("Events", () => Show(false));
        _recordsTab = Ui.Tab("Patient records", () => Show(true));
        row.AddChild(_eventsTab);
        row.AddChild(_recordsTab);
        var track = Ui.TabTrack(row);
        track.CustomMinimumSize = new Vector2(360, 0);
        track.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        Body.AddChild(track);
        Body.AddChild(_text);
        Show(records);
    }

    public void Show(bool records)
    {
        _records = records;
        _shown = -1;
        _eventsTab.SetPressedNoSignal(!records);
        _recordsTab.SetPressedNoSignal(records);
        Refresh();
    }

    public override void Refresh()
    {
        if (_records)
        {
            string text = PatientsWindow.RecordsText(_sim);
            if (_text.Text != text) _text.Text = text;
            return;
        }
        var journal = GameRoot.I.Hud!.Journal;
        if (journal.Count == _shown) return;
        _shown = journal.Count;
        var sb = new StringBuilder();
        if (journal.Count == 0) sb.Append($"[color={Ui.Hex(Ui.Muted)}]Nothing has happened yet.[/color]");
        foreach (var (time, text, level) in Enumerable.Reverse(journal))
        {
            var colour = level switch { AlertLevel.Problem => Ui.RedText, AlertLevel.Warning => Ui.AmberText, _ => Ui.Text };
            sb.Append($"[color={Ui.Hex(Ui.Muted)}]{SimulationClock.FormatTime(time)}[/color]   [color={Ui.Hex(colour)}]{text}[/color]\n");
        }
        _text.Text = sb.ToString();
    }
}
