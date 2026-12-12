using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Patients;
using BlueprintHospital.Sim.Staff;
using BlueprintHospital.Sim.World;
using Godot;

namespace BlueprintHospital.Game.World;

/// <summary>Draws staff and patients as top-down people in uniform or everyday clothes, covered stretchers and the farewell effect.</summary>
public partial class AgentLayer : Node2D
{
    private const int T = GameRoot.Tile;
    public static readonly Color[] TriageColors =
    {
        new("#9aa3ad"), new("#e53935"), new("#fb8c00"), new("#fdd835"), new("#43a047"), new("#1e88e5")
    };

    private sealed class Farewell
    {
        public Vector2 Position;
        public float Age;
    }

    private const float FarewellSeconds = 5f;
    private readonly Simulation _sim;
    private readonly List<Farewell> _farewells = new();
    private Font _font = null!;
    private Painter _p = null!;
    private readonly Dictionary<Agent, (Vector2 Last, float Deg, float Phase)> _facing = new();

    /// <summary>Where someone was at the last two simulation steps, so they glide between them instead of hopping.</summary>
    private sealed class Track
    {
        public Vector2 From, To;
        public int Seen;
    }

    private readonly Dictionary<Agent, Track> _tracks = new();
    private long _lastStepTime = -1;
    private int _frame;
    private Rect2 _view;

    public int SelectedPatientId { get; set; }
    public int SelectedStaffId { get; set; }

    public AgentLayer(Simulation sim)
    {
        _sim = sim;
        ZIndex = 5;
    }

    public override void _Ready()
    {
        _font = ThemeDB.FallbackFont;
        _p = new Painter(this) { Font = _font, Fast = true };
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
        _sim.Events.Subscribe<BodyRemovedEvent>(e => AddFarewell(e.X, e.Y));
    }

    public void AddFarewell(float tileX, float tileY) =>
        _farewells.Add(new Farewell { Position = new Vector2(tileX, tileY) * T });

    public override void _Process(double delta)
    {
        for (int i = _farewells.Count - 1; i >= 0; i--)
        {
            _farewells[i].Age += (float)delta;
            if (_farewells[i].Age > FarewellSeconds) _farewells.RemoveAt(i);
        }
        UpdateTracks();
        QueueRedraw();
    }

    private void UpdateTracks()
    {
        _frame++;
        bool stepped = _sim.State.TimeSeconds != _lastStepTime;
        _lastStepTime = _sim.State.TimeSeconds;
        foreach (var p in _sim.State.Patients) Follow(p, stepped);
        foreach (var s in _sim.State.Staff) if (s.OnSite) Follow(s, stepped);
        if (_frame % 600 != 0) return;
        // Forget people who have left.
        foreach (var gone in _tracks.Where(t => t.Value.Seen < _frame - 300).Select(t => t.Key).ToList())
        {
            _tracks.Remove(gone);
            _facing.Remove(gone);
        }
    }

    private void Follow(Agent a, bool stepped)
    {
        var now = new Vector2(a.X, a.Y);
        if (!_tracks.TryGetValue(a, out var track))
        {
            track = new Track { From = now, To = now };
            _tracks[a] = track;
        }
        else if (stepped)
        {
            track.From = track.To;
            track.To = now;
            // Anyone moved a long way in one go (a transfer, a loaded game) appears there rather than sliding across.
            if (track.From.DistanceSquaredTo(now) > 4) track.From = now;
        }
        else if (track.To != now) track.From = track.To = now;
        track.Seen = _frame;
    }

    /// <summary>Where to draw someone, in tiles: part-way between their last two steps.</summary>
    private Vector2 At(Agent a) =>
        _tracks.TryGetValue(a, out var t) ? t.From.Lerp(t.To, _sim.StepFraction) : new Vector2(a.X, a.Y);

    private bool InView(Agent a) => _view.HasPoint(At(a) * T);

    public override void _Draw()
    {
        _p.Reset();
        // Only what is on screen (and a little around it) is drawn.
        var toWorld = GetCanvasTransform().AffineInverse();
        _view = new Rect2(toWorld * Vector2.Zero, GetViewportRect().Size * toWorld.X.X).Grow(3 * T);
        DrawDirt();
        foreach (var p in _sim.State.Patients)
            if (p.State is PatientState.Deceased or PatientState.BeingRemoved && InView(p)) DrawStretcher(p);
        foreach (var p in _sim.State.Patients)
            if (p.State is not (PatientState.Deceased or PatientState.BeingRemoved) && InView(p)) DrawPatient(p);
        foreach (var s in _sim.State.Staff) if (s.OnSite && InView(s)) DrawStaff(s);
        _p.Reset();
        foreach (var f in _farewells) DrawWings(f);
    }

    private Vector2 Pos(Agent a) => At(a) * T;

    /// <summary>Which way someone faces: the way they last walked, with a little step animation while moving.</summary>
    private (float Deg, float Walk) Facing(Agent a)
    {
        var pos = At(a);
        if (!_facing.TryGetValue(a, out var f)) f = (pos, 0, 0);
        var d = pos - f.Last;
        float walk = 0;
        if (d.LengthSquared() > 0.00002f)
        {
            f.Deg = Mathf.RadToDeg(Mathf.Atan2(d.Y, d.X)) - 90;
            f.Phase += d.Length() * 9;
            walk = Mathf.Sin(f.Phase);
        }
        else if (a.HasTarget) walk = Mathf.Sin(f.Phase);
        f.Last = pos;
        _facing[a] = f;
        return (f.Deg, walk);
    }

    private void DrawPatient(Patient p)
    {
        var pos = Pos(p);
        var color = TriageColors[Math.Clamp(p.TriageCategory, 0, 5)];
        if (p.Id == SelectedPatientId) _p.RingPx(pos, 16.5f, Colors.White);
        var (deg, walk) = Facing(p);
        var at = At(p);
        var skin = PersonArt.SkinFor(p.Id);
        var hair = PersonArt.HairFor(p.Id);
        if (p.IsBaby)
        {
            DrawBaby(p, skin);
            return;
        }
        if (p.CarriedById != 0 && p.State is PatientState.ToWard or PatientState.ToAnaesthetic or PatientState.ToTheatre or PatientState.ToRecovery)
        {
            // Wheeled on a bed or theatre trolley, just ahead of whoever is pushing.
            _p.At(at.X - 1.1f, at.Y, 90, () =>
            {
                FurnitureRenderer.Bed(_p, 1.94f, new Color("#5fa8d3"), new Color("#8494a4"));
                PersonArt.InBed(_p, 1.9f, skin, hair, new Color("#cfe0f0"));
            });
            _p.Reset();
            return;
        }
        var furniture = p.HasTarget ? null : _sim.FurnitureById(p.FurnitureId != 0 ? p.FurnitureId : p.TreatmentFurnitureId);
        var fdef = furniture == null ? null : _sim.Db.Furniture[furniture.DefId];
        bool onIt = furniture != null && fdef != null && FurnitureGeometry.Footprint(fdef, furniture.X, furniture.Y, furniture.Rotation).Contains(p.Tile);
        if (onIt && fdef!.Category is "Beds" or "Imaging")
        {
            var (fw, fh) = FurnitureGeometry.Size(fdef, furniture!.Rotation);
            _p.At(furniture.X + fw / 2f, furniture.Y + fh / 2f, 90 * (furniture.Rotation & 3), () =>
                PersonArt.InBed(_p, Math.Min(2.1f, fdef.Height - 0.04f), skin, hair, new Color("#cfe0f0")));
            if (p.TriageCategory > 0)
            {
                _p.Reset();
                _p.DotPx(pos + new Vector2(10, -10), 4.6f, new Color(0, 0, 0, 0.5f));
                _p.DotPx(pos + new Vector2(10, -10), 3.8f, color);
            }
        }
        else
        {
            bool sitting = onIt && fdef!.Category == "Seating";
            if (sitting) deg = 90 * (furniture!.Rotation & 3);
            // The triage colour shows as a ring on the floor around them.
            if (p.TriageCategory > 0) _p.RingPx(pos, 11.8f, new Color(color, 0.9f));
            PersonArt.Draw(_p, at.X, at.Y, deg, PersonArt.Civilian(p.Id), skin, hair, sitting, gown: p.TreatmentFurnitureId != 0, walk: sitting ? 0 : walk,
                scale: PersonArt.ScaleForAge(p.Age));
            _p.Reset();
        }
        // A thin condition bar appears once a patient is poorly.
        if (p.Condition < 60 && p.State != PatientState.Leaving)
        {
            var bar = new Rect2(pos.X - 10, pos.Y - 18, 20, 4);
            DrawRect(bar, new Color(0, 0, 0, 0.6f));
            var fill = p.Condition < 30 ? new Color("#e53935") : new Color("#fb8c00");
            DrawRect(new Rect2(bar.Position, new Vector2(20 * (float)Math.Clamp(p.Condition / 100.0, 0, 1), 4)), fill);
        }
    }

    /// <summary>A newborn: in a cot or incubator, in a nurse's arms, or with mum (in her arms or on her bed).</summary>
    private void DrawBaby(Patient p, Color skin)
    {
        bool girl = p.Gender == "Female";
        var cot = p.CarriedById == 0 ? _sim.FurnitureById(p.TreatmentFurnitureId) : null;
        if (cot != null)
        {
            var (fw, fh) = FurnitureGeometry.Size(_sim.Db.Furniture[cot.DefId], cot.Rotation);
            PersonArt.Baby(_p, cot.X + fw / 2f, cot.Y + fh / 2f + 0.02f, skin, girl);
        }
        else
        {
            var holder = p.CarriedById != 0 ? (Agent?)_sim.StaffById(p.CarriedById) : _sim.PatientById(p.MotherId);
            var here = At(p);
            float x = here.X, y = here.Y;
            if (holder != null && holder is Patient mum && !mum.HasTarget && mum.TreatmentFurnitureId != 0)
                y += 0.28f; // on mum's bed, on her tummy
            else if (holder != null)
            {
                // In someone's arms, just in front of them.
                var (deg, _) = Facing(holder);
                float a = Mathf.DegToRad(deg);
                var held = At(holder);
                x = held.X - Mathf.Sin(a) * 0.16f;
                y = held.Y + Mathf.Cos(a) * 0.16f;
            }
            PersonArt.Baby(_p, x, y, skin, girl);
        }
        _p.Reset();
        if (p.Id == SelectedPatientId) _p.RingPx(Pos(p), 10, Colors.White);
    }

    private void DrawStretcher(Patient p)
    {
        var pos = Pos(p);
        // While it is being wheeled, the stretcher sits just in front of the porter rather than underneath them.
        if (p.State == PatientState.BeingRemoved) pos += new Vector2(-24, 0);
        // A covered stretcher: wheels, frame and a white sheet over the patient.
        var frame = new Rect2(pos.X - 14, pos.Y - 7, 28, 14);
        DrawRect(frame.Grow(1), new Color("#3b4252"));
        DrawRect(frame.Grow(-1), new Color("#f4f6f8"));
        DrawLine(new Vector2(pos.X - 6, pos.Y - 6), new Vector2(pos.X - 6, pos.Y + 6), new Color(0, 0, 0, 0.12f), 1);
        DrawLine(new Vector2(pos.X + 4, pos.Y - 6), new Vector2(pos.X + 4, pos.Y + 6), new Color(0, 0, 0, 0.12f), 1);
        _p.DotPx(new Vector2(pos.X - 11, pos.Y + 8), 2.5f, new Color("#1f2430"));
        _p.DotPx(new Vector2(pos.X + 11, pos.Y + 8), 2.5f, new Color("#1f2430"));
    }

    private void DrawStaff(StaffMember s)
    {
        var pos = Pos(s);
        if (s.Id == SelectedStaffId) _p.RingPx(pos, 16.5f, Colors.White);
        var (deg, walk) = Facing(s);
        var at = At(s);
        bool sitting = !s.HasTarget && s.Duty == StaffDuty.OnBreak;
        PersonArt.Draw(_p, at.X, at.Y, deg, PersonArt.Staff(s.RoleId, s.GradeId), PersonArt.SkinFor(s.Id), PersonArt.HairFor(s.Id), sitting, walk: walk);
        _p.Reset();

        // On a break: a small cup of tea beside them. Very tired: a sleepy "z".
        if (s.Duty == StaffDuty.OnBreak)
        {
            var cup = new Rect2(pos.X + 8, pos.Y - 15, 8, 7);
            DrawRect(cup, Colors.White);
            DrawRect(cup, new Color("#5b6472"), false, 1.2f);
            DrawArc(new Vector2(pos.X + 17, pos.Y - 11.5f), 2.5f, -Mathf.Pi / 2, Mathf.Pi / 2, 8, new Color("#5b6472"), 1.2f);
            DrawLine(new Vector2(pos.X + 10.5f, pos.Y - 17), new Vector2(pos.X + 11.5f, pos.Y - 21), new Color(0.6f, 0.6f, 0.65f, 0.8f), 1);
            DrawLine(new Vector2(pos.X + 13.5f, pos.Y - 17), new Vector2(pos.X + 14.5f, pos.Y - 21), new Color(0.6f, 0.6f, 0.65f, 0.8f), 1);
        }
        else if (s.Fatigue >= 75)
            DrawString(_font, new Vector2(pos.X + 7, pos.Y - 9), "z", HorizontalAlignment.Left, -1, 13, new Color("#6a4fb3"));
        else if (s.Duty == StaffDuty.GoingHome)
            DrawRect(new Rect2(pos.X - 8, pos.Y + 9, 16, 2), new Color(0.3f, 0.3f, 0.35f, 0.5f));
        // A porter carrying a ward's medicines: a green-striped pharmacy box.
        if (_sim.Pharmacy.IsCarrying(s))
        {
            var box = new Rect2(pos.X + 6, pos.Y - 4, 11, 9);
            DrawRect(box, new Color("#f5f5f0"));
            DrawRect(new Rect2(box.Position + new Vector2(0, 3.5f), new Vector2(11, 2)), new Color("#0e8a6b"));
            DrawRect(box, new Color("#5b6472"), false, 1);
        }
    }

    /// <summary>A pair of white wings that rises from where the stretcher left and fades away.</summary>
    private void DrawWings(Farewell f)
    {
        float t = f.Age / FarewellSeconds;
        float alpha = t < 0.15f ? t / 0.15f : 1f - Mathf.Clamp((t - 0.55f) / 0.45f, 0, 1);
        var centre = f.Position + new Vector2(Mathf.Sin(f.Age * 2.2f) * 5, -t * 110);
        float flap = 0.75f + 0.25f * Mathf.Sin(f.Age * 7f);
        var white = new Color(1, 1, 1, alpha);
        var shade = new Color(0.75f, 0.85f, 1f, alpha * 0.9f);
        foreach (int side in new[] { -1, 1 })
        {
            var pts = new Vector2[]
            {
                centre + new Vector2(side * 2, 0),
                centre + new Vector2(side * 10, -12 * flap),
                centre + new Vector2(side * 24, -14 * flap),
                centre + new Vector2(side * 19, -5 * flap),
                centre + new Vector2(side * 21, 1),
                centre + new Vector2(side * 14, 3),
                centre + new Vector2(side * 15, 8),
                centre + new Vector2(side * 7, 7)
            };
            DrawColoredPolygon(pts, white);
            DrawPolyline(pts, shade, 1.5f);
        }
        DrawArc(centre + new Vector2(0, -13), 6, 0, Mathf.Tau, 16, new Color(1f, 0.9f, 0.4f, alpha), 2);
        DrawCircle(centre, 3.5f, white);
    }

    /// <summary>The person nearest to a world position, within about a tile.</summary>
    public Agent? Pick(Vector2 world)
    {
        Agent? best = null;
        float bestDist = 0.7f * T;
        foreach (var s in _sim.State.Staff) if (s.OnSite) Consider(s);
        foreach (var p in _sim.State.Patients) Consider(p);
        return best;

        void Consider(Agent a)
        {
            float d = Pos(a).DistanceTo(world);
            if (d < bestDist) { bestDist = d; best = a; }
        }
    }

    /// <summary>Scuffs and spills in rooms that need a clean: more of them the dirtier the room.</summary>
    private void DrawDirt()
    {
        foreach (var room in _sim.State.Rooms)
        {
            if (room.Cleanliness >= 70 || !_sim.Db.Rooms[room.DefId].TracksCleanliness) continue;
            if (!_view.Intersects(new Rect2(room.X * T, room.Y * T, room.W * T, room.H * T))) continue;
            int marks = (int)((70 - room.Cleanliness) / 70 * room.W * room.H * 0.6f) + 1;
            uint seed = (uint)room.Id * 2654435761u;
            for (int i = 0; i < marks; i++)
            {
                seed = seed * 1664525u + 1013904223u;
                float x = room.X + 0.2f + (seed % 1000) / 1000f * (room.W - 0.4f);
                seed = seed * 1664525u + 1013904223u;
                float y = room.Y + 0.2f + (seed % 1000) / 1000f * (room.H - 0.4f);
                float r = 0.08f + (seed >> 20) % 10 * 0.012f;
                var c = i % 3 == 0 ? new Color(0.45f, 0.36f, 0.22f, 0.35f) : new Color(0.3f, 0.28f, 0.25f, 0.22f);
                _p.E(x, y, r * 1.4f, r, c, false, false);
            }
        }
    }
}
