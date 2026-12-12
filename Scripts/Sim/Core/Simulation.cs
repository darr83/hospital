using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Construction;
using BlueprintHospital.Sim.Data;
using BlueprintHospital.Sim.Departments;
using BlueprintHospital.Sim.Finance;
using BlueprintHospital.Sim.Management;
using BlueprintHospital.Sim.Medical;
using BlueprintHospital.Sim.Patients;
using BlueprintHospital.Sim.Shared;
using BlueprintHospital.Sim.Inpatient;
using BlueprintHospital.Sim.Surgery;
using BlueprintHospital.Sim.Outpatients;
using BlueprintHospital.Sim.Pharmacy;
using BlueprintHospital.Sim.Staff;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Sim.Core;

/// <summary>
/// The composition root of the simulation. It owns the state and wires the systems together, but holds no
/// game rules itself: each system lives in its own class. Nothing here references Godot, so the whole
/// simulation runs headless in tests.
/// </summary>
public sealed class Simulation
{
    public static readonly int[] SpeedMultipliers = { 0, 1, 2, 4, 8 };

    public GameDatabase Db { get; }
    public HospitalState State { get; }
    public EventBus Events { get; } = new();
    public SimulationClock Clock { get; }
    public SimRandom Rng { get; }
    public HospitalGrid Grid { get; }
    public Pathfinder Paths { get; }

    public FinanceManager Finance { get; }
    public RoomValidationSystem Validation { get; }
    public ConstructionService Construction { get; }
    public FurniturePlacementService FurniturePlacement { get; }
    public RoomFurnishingSystem Furnishing { get; }
    public RoomOperationalSystem Operational { get; }
    public DepartmentSystem Departments { get; }
    public StaffRecruitmentManager Recruitment { get; }
    public StaffAssignmentManager Assignment { get; }
    public StaffBehaviourSystem StaffBehaviour { get; }
    public StaffShiftManager Shifts { get; }
    public StaffFatigueSystem Fatigue { get; }
    public StaffMoraleSystem Morale { get; }
    public TaskSystem Tasks { get; }
    public MovementSystem Movement { get; }
    public PatientArrivalSystem Arrivals { get; }
    public AEFlowSystem AEFlow { get; }
    public PatientTriageSystem Triage { get; }
    public ClinicalDecisionService Clinical { get; }
    public ConditionSystem Condition { get; }
    public TreatmentRunner Treatment { get; }
    public PatientOutcomeSystem Outcomes { get; }
    public HospitalReputationSystem Reputation { get; }
    public AmenitySystem Amenities { get; }
    public PharmacySystem Pharmacy { get; }
    public InpatientSystem Inpatient { get; }
    public SurgerySystem Surgery { get; }
    public OutpatientSystem Outpatients { get; }
    public Mortuary.MortuarySystem Mortuary { get; }
    public Maternity.MaternitySystem Maternity { get; }
    public Specialities.SpecialistDepartments Specialist { get; }
    public ManagementOffices Offices { get; }
    public FinanceAnalyst FinanceAnalysis { get; }
    public NhsContractSystem Contract { get; }
    public HrSystem Hr { get; }

    /// <summary>Index into SpeedMultipliers: 0 paused, 1 normal, 2 fast, 3 faster, 4 fastest.</summary>
    public int SpeedIndex { get; set; } = 1;
    public bool Paused => SpeedIndex == 0;

    private double _accumulatedGameSeconds;
    private readonly Dictionary<int, Room> _roomsById = new();
    private readonly Dictionary<int, FurnitureInstance> _furnitureById = new();
    private readonly Dictionary<int, List<FurnitureInstance>> _furnitureByRoom = new();
    private static readonly List<FurnitureInstance> NoFurniture = new();
    private bool[]? _reachable;
    private int _reachableVersion = -1;

    private Simulation(GameDatabase db, HospitalState state)
    {
        Db = db;
        State = state;
        Clock = new SimulationClock(state);
        Rng = new SimRandom(state);
        Grid = new HospitalGrid(db.Settings.MapWidth, db.Settings.MapHeight);
        Paths = new Pathfinder(Grid);

        Finance = new FinanceManager(this);
        Validation = new RoomValidationSystem(this);
        Construction = new ConstructionService(this);
        FurniturePlacement = new FurniturePlacementService(this);
        Furnishing = new RoomFurnishingSystem(this);
        Operational = new RoomOperationalSystem(this);
        Departments = new DepartmentSystem(this);
        Recruitment = new StaffRecruitmentManager(this);
        Assignment = new StaffAssignmentManager(this);
        StaffBehaviour = new StaffBehaviourSystem(this);
        Shifts = new StaffShiftManager(this);
        Fatigue = new StaffFatigueSystem(this);
        Morale = new StaffMoraleSystem(this);
        Tasks = new TaskSystem(this);
        Movement = new MovementSystem(this);
        Arrivals = new PatientArrivalSystem(this);
        AEFlow = new AEFlowSystem(this);
        Triage = new PatientTriageSystem(this);
        Clinical = new ClinicalDecisionService(this);
        Condition = new ConditionSystem(this);
        Treatment = new TreatmentRunner(this);
        Outcomes = new PatientOutcomeSystem(this);
        Reputation = new HospitalReputationSystem(this);
        Amenities = new AmenitySystem(this);
        Pharmacy = new PharmacySystem(this);
        Inpatient = new InpatientSystem(this);
        Surgery = new SurgerySystem(this);
        Outpatients = new OutpatientSystem(this);
        Mortuary = new Mortuary.MortuarySystem(this);
        Maternity = new Maternity.MaternitySystem(this);
        Specialist = new Specialities.SpecialistDepartments(this);
        Offices = new ManagementOffices(this);
        FinanceAnalysis = new FinanceAnalyst(this);
        Contract = new NhsContractSystem(this);
        Hr = new HrSystem(this);

        RebuildLayout(publish: false);
        Operational.UpdateAll();
        Departments.UpdateAll();
    }

    public static Simulation NewGame(GameDatabase db, ulong seed, string hospitalName = "Blueprint Hospital")
    {
        var state = new HospitalState
        {
            HospitalName = hospitalName,
            RngState = seed == 0 ? 1 : seed,
            TimeSeconds = db.Settings.StartHour * 3600L,
            Reputation = db.Settings.StartingReputation
        };
        state.Finance.Balance = db.Settings.StartingBudget;
        foreach (var d in db.Departments.Values)
            if (d.UnlockedAtStart) state.UnlockedDepartments.Add(d.Id);
        return new Simulation(db, state);
    }

    public static Simulation FromState(GameDatabase db, HospitalState state) => new(db, state);

    // ---------------------------------------------------------------- time

    /// <summary>Called every rendered frame with real elapsed seconds. Converts to whole simulation steps.</summary>
    public void Advance(double realSeconds)
    {
        if (Paused) return;
        // Normal speed: one real second is one game minute.
        _accumulatedGameSeconds += realSeconds * 60.0 * SpeedMultipliers[SpeedIndex];
        int steps = 0;
        while (_accumulatedGameSeconds >= SimulationClock.StepSeconds && steps < 400)
        {
            _accumulatedGameSeconds -= SimulationClock.StepSeconds;
            Step();
            steps++;
        }
        if (steps >= 400) _accumulatedGameSeconds = 0; // never spiral if a frame was very slow
    }

    /// <summary>Fraction of the way to the next step, for smooth drawing between steps.</summary>
    public float StepFraction => Paused ? 1f : (float)Math.Clamp(_accumulatedGameSeconds / SimulationClock.StepSeconds, 0, 1);

    public void Step()
    {
        Clock.AdvanceStep();
        Movement.Step();
        AEFlow.StepCarried();
        Maternity.StepBabies();
        Tasks.Step();

        if (!Clock.IsMinuteBoundary) return;
        Operational.UpdateAll();
        Departments.UpdateAll();
        Movement.RetryStuck();
        Shifts.UpdateMinute();
        Arrivals.UpdateMinute();
        Condition.UpdateMinute();
        AEFlow.UpdateMinute();
        Inpatient.UpdateMinute();
        Surgery.UpdateMinute();
        Outpatients.UpdateMinute();
        Mortuary.UpdateMinute();
        Maternity.UpdateMinute();
        Amenities.UpdateMinute();
        Pharmacy.UpdateMinute();
        Tasks.DispatchMinute();
        StaffBehaviour.UpdateMinute();
        Fatigue.UpdateMinute();
        if (State.TimeSeconds % 3600 == 0)
        {
            Contract.UpdateHour();
            Hr.UpdateHour();
        }

        if (Clock.IsDayBoundary)
        {
            int ended = Clock.Day - 1;
            Morale.EndOfDay();
            Amenities.EndOfDay();
            Hr.EndOfDay();
            Contract.EndOfDay(ended);
            Finance.EndOfDay(ended);
            Contract.AfterDayClosed(ended);
            State.Stats.ArrivalsToday = 0;
            State.Stats.TreatedToday = 0;
            Events.Publish(new DayRolledEvent(Clock.Day));
        }
    }

    public void RunMinutes(int minutes)
    {
        for (int i = 0; i < minutes * SimulationClock.StepsPerMinute; i++) Step();
    }

    // ---------------------------------------------------------------- layout and lookups

    /// <summary>Call after any change to rooms, doors or furniture.</summary>
    public void RebuildLayout(bool publish = true)
    {
        Grid.Rebuild(State, Db);
        _roomsById.Clear();
        foreach (var r in State.Rooms) _roomsById[r.Id] = r;
        _furnitureById.Clear();
        _furnitureByRoom.Clear();
        foreach (var f in State.Furniture)
        {
            _furnitureById[f.Id] = f;
            if (!_furnitureByRoom.TryGetValue(f.RoomId, out var list))
            {
                list = new List<FurnitureInstance>();
                _furnitureByRoom[f.RoomId] = list;
            }
            list.Add(f);
        }
        if (!publish) return;
        AEFlow.ValidateReferences();
        Movement.RepathAll();
        Operational.UpdateAll();
        Events.Publish(new GridChangedEvent());
    }

    public TilePos SiteEntrance => new(Db.Settings.MapWidth / 2, Db.Settings.MapHeight - 1);

    public bool[] ReachableFromEntrance
    {
        get
        {
            if (_reachable == null || _reachableVersion != Grid.Version)
            {
                _reachable = Paths.Reachable(SiteEntrance);
                _reachableVersion = Grid.Version;
            }
            return _reachable;
        }
    }

    public Room? RoomById(int id) => id != 0 && _roomsById.TryGetValue(id, out var r) ? r : null;
    public FurnitureInstance? FurnitureById(int id) => id != 0 && _furnitureById.TryGetValue(id, out var f) ? f : null;
    public List<FurnitureInstance> FurnitureIn(int roomId) => _furnitureByRoom.TryGetValue(roomId, out var l) ? l : NoFurniture;

    public StaffMember? StaffById(int id)
    {
        if (id == 0) return null;
        foreach (var s in State.Staff) if (s.Id == id) return s;
        return null;
    }

    public Patient? PatientById(int id)
    {
        if (id == 0) return null;
        foreach (var p in State.Patients) if (p.Id == id) return p;
        return null;
    }

    public IEnumerable<Room> RoomsWithFunction(string function, bool operationalOnly)
    {
        foreach (var r in State.Rooms)
        {
            if (Db.Rooms[r.DefId].Function != function) continue;
            if (operationalOnly && r.Status != RoomStatus.Operational) continue;
            yield return r;
        }
    }

    /// <summary>A free floor tile in the room to stand on, away from doorways and the spots needed to use furniture.</summary>
    public TilePos? FindStandingTile(Room room)
    {
        var taken = new Dictionary<TilePos, int>();
        void Count(Agent a)
        {
            var t = a.HasTarget ? a.Target : a.Tile;
            taken[t] = taken.GetValueOrDefault(t) + 1;
        }
        foreach (var s in State.Staff) Count(s);
        foreach (var p in State.Patients) Count(p);

        var reserved = new HashSet<TilePos>();
        foreach (var f in FurnitureIn(room.Id))
            foreach (var (tile, _) in FurnitureGeometry.AccessTiles(Db.Furniture[f.DefId], f.X, f.Y, f.Rotation))
                reserved.Add(tile);

        TilePos? best = null;
        int bestScore = int.MaxValue;
        int offset = Rng.Range(0, Math.Max(1, room.W * room.H));
        int n = room.W * room.H;
        for (int i = 0; i < n; i++)
        {
            int k = (i + offset) % n;
            var t = new TilePos(room.X + k % room.W, room.Y + k / room.W);
            int idx = Grid.Index(t.X, t.Y);
            if (Grid.Blocked[idx] || Grid.FurnitureAt[idx] != 0) continue;
            int score = taken.GetValueOrDefault(t) * 10 + (reserved.Contains(t) ? 5 : 0) + (Grid.IsDoorClearance(t.X, t.Y) ? 5 : 0);
            if (score < bestScore)
            {
                bestScore = score;
                best = t;
                if (score == 0) break;
            }
        }
        return best;
    }

    public string LocationName(Agent a)
    {
        var room = RoomById(Grid.RoomIdAt(a.Tile.X, a.Tile.Y));
        return room == null ? "Outside" : Db.Rooms[room.DefId].Name;
    }
}
