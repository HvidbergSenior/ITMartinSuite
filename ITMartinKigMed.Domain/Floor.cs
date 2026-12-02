namespace ITMartinKigMed.Domain;

public sealed record Hand(string Viewer, string Name, DateTime At);

/// <summary>A viewer who has the floor. Slot 1..MaxSpeakers = their own video path "gaest{Slot}" on MediaMTX.</summary>
public sealed record Stage(string Viewer, string Name, string Token, DateTime Since, int Slot)
{
    public string Path => $"gaest{Slot}";
}

// "Ræk hånden op": viewers ask to speak, Martin gives them the floor ("scenen").
// Up to MaxSpeakers at once (user 2026-12-02: "more than one" - a whole R6 team talking through a plan).
// Each guest publishes with a one-time token to their own slot; nobody else can publish there.
public sealed class Floor
{
    public const int MaxSpeakers = 4;

    private readonly List<Hand> _hands = [];
    private readonly List<Stage> _speakers = [];

    public IReadOnlyList<Hand> Hands => _hands;
    public IReadOnlyList<Stage> Speakers => _speakers;
    public bool Full => _speakers.Count >= MaxSpeakers;
    public Stage? SpeakerOf(string viewer) => _speakers.FirstOrDefault(s => s.Viewer == viewer);

    // "Fri tale": Martin has said yes in advance - a raised hand gets the floor at once while there is room,
    // and the next waiting hand gets it when someone leaves. Off again when the session ends.
    public bool FreeTalk { get; private set; }

    public void SetFreeTalk(bool on, DateTime now) { FreeTalk = on; if (on) Fill(now); }

    public bool Raise(string viewer, string name, DateTime now)
    {
        if (SpeakerOf(viewer) is not null || _hands.Any(h => h.Viewer == viewer)) return false;
        _hands.Add(new Hand(viewer, Texts.NameOf(name), now));
        if (FreeTalk) Fill(now);
        return true;
    }

    private void Fill(DateTime now) { while (!Full && _hands.Count > 0) Give(_hands[0].Viewer, now); }

    public void Lower(string viewer) => _hands.RemoveAll(h => h.Viewer == viewer);

    // Only someone who has raised a hand can get the floor. When all slots are taken, the one who has talked longest goes off.
    public bool Give(string viewer, DateTime now)
    {
        var hand = _hands.FirstOrDefault(h => h.Viewer == viewer);
        if (hand is null) return false;
        _hands.Remove(hand);
        if (Full) _speakers.Remove(_speakers.MinBy(s => s.Since)!);
        var slot = Enumerable.Range(1, MaxSpeakers).First(n => _speakers.All(s => s.Slot != n));
        _speakers.Add(new Stage(viewer, hand.Name, Guid.NewGuid().ToString("N"), now, slot));
        return true;
    }

    // Martin takes the floor back from one guest - or the guest leaves by themselves.
    public void End(string viewer, DateTime? now = null)
    {
        if (_speakers.RemoveAll(s => s.Viewer == viewer) == 0) return;
        if (FreeTalk && now is { } t) Fill(t);
    }

    public void Clear() { _hands.Clear(); _speakers.Clear(); FreeTalk = false; }

    public bool TokenOk(int slot, string? token) => token is not null && _speakers.Any(s => s.Slot == slot && s.Token == token);
}
