using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Data;
using BlueprintHospital.Sim.Finance;
using BlueprintHospital.Sim.Patients;
using BlueprintHospital.Sim.Staff;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Sim.Maternity;

/// <summary>
/// Maternity and the neonatal unit. Women in labour come straight to the Maternity Assessment Unit, where a midwife
/// checks them; most are in established labour and move to a delivery room (a few are sent home to come back later).
/// A midwife checks on them every hour and delivers the baby; if a problem shows up the obstetricians do a caesarean
/// in theatre. Afterwards mum goes up to the postnatal ward, where her baby sleeps in a cot beside her bed. A baby who
/// is unwell at birth is carried by a neonatal nurse to an incubator in the NICU and brought back to mum when well.
/// </summary>
public sealed class MaternitySystem
{
    public const string Dept = "maternity";
    public const string CaesareanId = "caesarean_section";
    private readonly Simulation _sim;

    public MaternitySystem(Simulation sim) => _sim = sim;

    private MaternitySettings Cfg => _sim.Db.Maternity;
    private long Now => _sim.State.TimeSeconds;
    private AEFlowSystem AE => _sim.AEFlow;

    public static bool IsMaternityState(PatientState s) => s >= PatientState.MatArriving && s <= PatientState.BabyToMum;

    public static bool IsBabyState(PatientState s) => s >= PatientState.BabyWithMum && s <= PatientState.BabyToMum;

    public static bool IsMaternityTask(TaskType t) => t is TaskType.MaternityAssess or TaskType.LabourCheck or TaskType.Delivery
        or TaskType.CollectBaby or TaskType.CarryBaby or TaskType.NicuObs or TaskType.NicuReview;

    public bool Open => _sim.Departments.IsOperational(Dept);

    private IEnumerable<Room> Rooms(string function) => _sim.RoomsWithFunction(function, operationalOnly: true);

    public bool NicuOpen => Open && Rooms("nicu").Any();

    // ---------------------------------------------------------------- arrivals

    /// <summary>A woman in labour arrives at the main entrance and makes her way to Maternity.</summary>
    public Patient SpawnLabour()
    {
        var p = _sim.Arrivals.Generate(ArrivalSource.WalkIn, "labour", "mild");
        // Mums are of childbearing age whatever age the arrivals generator first picked.
        if (p.Age < 18 || p.Age > 44) p.Age = 18 + (int)(_sim.Rng.Range(0.0, 1.0) * 26.99);
        p.DepartmentId = Dept;
        p.DiagnosisIllnessId = "labour";
        p.DiagnosisConfidence = 1;
        p.TriageCategory = 3;
        p.Condition = 85 + _sim.Rng.Range(-4.0, 4.0);
        p.AttendanceCharged = true; // paid for by the birth tariff, not A&E
        _sim.Arrivals.PlaceAtEntrance(p);
        p.State = PatientState.MatArriving;
        _sim.Arrivals.Admit(p, "Arrived in labour");
        _sim.State.Stats.LabourArrivals++;
        return p;
    }

    // ---------------------------------------------------------------- minute update

    public void UpdateMinute()
    {
        if (Open && _sim.Rng.Chance(Cfg.BirthsPerDay * _sim.Arrivals.DemandMultiplier / 1440.0)) SpawnLabour();
        bool any = false;
        foreach (var p in _sim.State.Patients)
            if (IsMaternityState(p.State)) { any = true; break; }
        if (!any) return;
        foreach (var p in _sim.State.Patients.ToList())
        {
            if (!_sim.State.Patients.Contains(p)) continue;
            switch (p.State)
            {
                case PatientState.MatArriving: UpdateArriving(p); break;
                case PatientState.MatAssessment:
                    if (_sim.Tasks.ById(p.TaskId) == null) CreateAssess(p);
                    break;
                case PatientState.MatWaitingRoom: UpdateWaitingRoom(p); break;
                case PatientState.ToDeliveryRoom: UpdateToDeliveryRoom(p); break;
                case PatientState.InLabour: UpdateLabour(p); break;
                case PatientState.AfterBirth: UpdateAfterBirth(p); break;
                case PatientState.BabyWithMum: UpdateBabyWithMum(p); break;
                case PatientState.BabyToNicu: UpdateBabyToNicu(p); break;
                case PatientState.BabyInNicu: UpdateNicu(p); break;
                case PatientState.BabyToMum:
                    if (_sim.Tasks.ById(p.TaskId) == null && p.CarriedById == 0) ReturnToMum(p);
                    break;
            }
        }
    }

    // ---------------------------------------------------------------- assessment

    private void UpdateArriving(Patient p)
    {
        if (p.HasTarget && !p.Stuck) return;
        var room = Rooms("maternity_assessment").OrderBy(r => r.Id).FirstOrDefault();
        if (room == null)
        {
            // No assessment unit: straight to a delivery room.
            p.LabourEndsAt = Now + (long)(LabourMinutes(p) * 60);
            p.TreatmentStartedAt = Now;
            AE.SetState(p, PatientState.MatWaitingRoom);
            return;
        }
        if (p.FurnitureId == 0)
        {
            var seat = _sim.FurnitureIn(room.Id).FirstOrDefault(f => f.OccupantId == 0 && _sim.Db.Furniture[f.DefId].Tags.Contains("seat"));
            if (seat != null)
            {
                seat.OccupantId = p.Id;
                p.FurnitureId = seat.Id;
                p.RoomId = room.Id;
                AE.Walk(p, new TilePos(seat.X, seat.Y));
                return;
            }
            if (_sim.Grid.RoomIdAt(p.Tile.X, p.Tile.Y) != room.Id)
            {
                var stand = _sim.FindStandingTile(room);
                if (stand.HasValue && !p.Stuck) { AE.Walk(p, stand.Value); return; }
            }
        }
        p.RoomId = room.Id;
        AE.SetState(p, PatientState.MatAssessment);
        CreateAssess(p);
    }

    private void CreateAssess(Patient p)
    {
        var task = _sim.Tasks.Create(TaskType.MaternityAssess, p.Id, Cfg.AssessMinutes, 2, StandBeside(p), departmentId: Dept, staffKind: "nurse");
        p.TaskId = task.Id;
    }

    /// <summary>Somewhere next to the patient for the midwife to stand.</summary>
    private TilePos StandBeside(Patient p)
    {
        var bed = _sim.FurnitureById(p.TreatmentFurnitureId);
        if (bed != null) return AE.BedsideTile(bed);
        foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
        {
            int x = p.Tile.X + dx, y = p.Tile.Y + dy;
            if (_sim.Grid.InBounds(x, y) && !_sim.Grid.Blocked[_sim.Grid.Index(x, y)] && _sim.Grid.RoomIdAt(x, y) == _sim.Grid.RoomIdAt(p.Tile.X, p.Tile.Y))
                return new TilePos(x, y);
        }
        return p.Tile;
    }

    private double LabourMinutes(Patient p) => _sim.Rng.Range(Cfg.LabourHoursMin, Cfg.LabourHoursMax) * 60;

    private void Assessed(Patient p, StaffMember midwife)
    {
        if (_sim.Rng.Chance(Cfg.NotInLabourChance))
        {
            _sim.State.Stats.NotInLabour++;
            AE.Log(p, $"Checked by {midwife.Name}: not in established labour yet. Sent home to come back when contractions are closer");
            AE.Finish(p, PatientOutcome.Improved, paid: true);
            return;
        }
        p.LabourEndsAt = Now + (long)(LabourMinutes(p) * 60);
        p.TreatmentStartedAt = Now;
        // A problem (the baby's heart rate dropping, labour stalling) may show up part way through.
        if (_sim.Rng.Chance(Cfg.CaesareanChance))
        {
            p.NeedsCaesarean = true;
            p.LabourEndsAt = Now + (long)((p.LabourEndsAt - Now) * _sim.Rng.Range(0.3, 0.8));
        }
        AE.Log(p, $"Checked by {midwife.Name}: in established labour. Waiting for a delivery room");
        AE.SetState(p, PatientState.MatWaitingRoom);
    }

    // ---------------------------------------------------------------- delivery room

    private FurnitureInstance? FreeDeliveryBed(Patient p) => Rooms("delivery")
        .SelectMany(r => _sim.FurnitureIn(r.Id))
        .Where(f => f.OccupantId == 0 && _sim.Db.Furniture[f.DefId].Tags.Contains("delivery_bed"))
        .OrderBy(f => Math.Abs(f.X - p.Tile.X) + Math.Abs(f.Y - p.Tile.Y)).FirstOrDefault();

    private void UpdateWaitingRoom(Patient p)
    {
        var bed = FreeDeliveryBed(p);
        if (bed != null)
        {
            AE.ReleaseSpot(p);
            bed.OccupantId = p.Id;
            p.TreatmentFurnitureId = bed.Id;
            p.RoomId = bed.RoomId;
            AE.SetState(p, PatientState.ToDeliveryRoom);
            AE.Walk(p, AE.BedsideTile(bed));
            AE.Log(p, $"Taken through to the {_sim.Db.Rooms[_sim.RoomById(bed.RoomId)!.DefId].Name}");
            return;
        }
        double waited = (Now - p.StateSince) / 3600.0;
        if (waited >= Cfg.DeliveryRoomWaitHours || Now >= p.LabourEndsAt)
            TransferOut(p, "No delivery room free: transferred to another maternity unit");
    }

    private void TransferOut(Patient p, string why)
    {
        _sim.State.Stats.LabourTransfers++;
        _sim.State.Stats.TransferredOut++;
        _sim.State.Reputation = Math.Max(0, _sim.State.Reputation - 1);
        AE.Log(p, why);
        _sim.Events.Publish(new AlertEvent($"{p.Name} was transferred to another maternity unit: {(why.Contains("delivery room") ? "no delivery room free" : "no theatre for a caesarean")}", AlertLevel.Problem));
        AE.Finish(p, PatientOutcome.TransferredOut, paid: false);
    }

    private void UpdateToDeliveryRoom(Patient p)
    {
        var bed = _sim.FurnitureById(p.TreatmentFurnitureId);
        if (bed == null) { p.TreatmentFurnitureId = 0; AE.SetState(p, PatientState.MatWaitingRoom); return; }
        if (p.HasTarget && !p.Stuck) return;
        AE.HopOnto(p, bed);
        p.LastLabourCheckAt = 0;
        AE.SetState(p, PatientState.InLabour);
    }

    private void UpdateLabour(Patient p)
    {
        var bed = _sim.FurnitureById(p.TreatmentFurnitureId);
        if (bed == null)
        {
            _sim.Tasks.CancelForPatient(p.Id);
            p.TaskId = 0;
            p.TreatmentFurnitureId = 0;
            AE.SetState(p, PatientState.MatWaitingRoom);
            return;
        }
        if (_sim.Tasks.ById(p.TaskId) != null) return;
        p.TaskId = 0;
        var tile = AE.BedsideTile(bed);
        WorkTask task;
        if (Now >= p.LabourEndsAt && !p.NeedsCaesarean)
            task = _sim.Tasks.Create(TaskType.Delivery, p.Id, Cfg.DeliveryMinutes, 1, tile, departmentId: Dept, staffKind: "nurse");
        else if (p.LastLabourCheckAt == 0 || Now - p.LastLabourCheckAt >= Cfg.LabourCheckEveryMinutes * 60L || (p.NeedsCaesarean && Now >= p.LabourEndsAt))
            task = _sim.Tasks.Create(TaskType.LabourCheck, p.Id, Cfg.LabourCheckMinutes, p.NeedsCaesarean && Now >= p.LabourEndsAt ? 1 : 3, tile, departmentId: Dept, staffKind: "nurse");
        else return;
        p.TaskId = task.Id;
    }

    private void LabourChecked(Patient p, StaffMember midwife)
    {
        bool first = p.LastLabourCheckAt == 0;
        p.LastLabourCheckAt = Now;
        if (first)
        {
            _sim.Pharmacy.UseWardDose(Dept, "entonox");
            AE.Log(p, $"{midwife.Name} is looking after her in labour; gas and air for the pain");
        }
        if (!p.NeedsCaesarean || Now < p.LabourEndsAt) return;
        // The problem has shown itself on the monitor.
        AE.Log(p, $"{midwife.Name} saw the baby's heart rate dropping on the CTG: an emergency caesarean is needed");
        p.TriageCategory = 2;
        if (_sim.Surgery.CanOperate && _sim.Surgery.CanDo(CaesareanId))
        {
            _sim.Surgery.RequestTheatre(p);
            return;
        }
        TransferOut(p, "No theatre team for a caesarean: transferred to another maternity unit");
    }

    /// <summary>The baby is born: by the midwife in the delivery room, or by the obstetrician in theatre.</summary>
    private Patient Birth(Patient mum, StaffMember staff, bool caesarean)
    {
        var rng = _sim.Rng;
        bool unwell = rng.Chance(caesarean ? Cfg.UnwellBabyChanceCaesarean : Cfg.UnwellBabyChance);
        bool girl = rng.Chance(0.5);
        var baby = new Patient
        {
            Id = _sim.State.AllocateId(),
            Name = $"Baby {mum.Name.Split(' ').Last()}",
            Age = 0,
            Gender = girl ? "Female" : "Male",
            ArrivalSource = ArrivalSource.InpatientTransfer,
            DepartmentId = Dept,
            MotherId = mum.Id,
            BornAt = Now,
            IllnessId = unwell ? "newborn_unwell" : "newborn",
            Severity = unwell ? "moderate" : "mild",
            Condition = unwell ? 55 + rng.Range(-5.0, 5.0) : 92,
            TriageCategory = unwell ? 2 : 4,
            AttendanceCharged = true,
            Responding = true
        };
        baby.DiagnosisIllnessId = baby.IllnessId;
        baby.DiagnosisConfidence = 1;
        mum.BabyId = baby.Id;
        _sim.Movement.Place(baby, mum.Tile);
        baby.X = mum.X;
        baby.Y = mum.Y;
        baby.ArrivedAt = Now;
        baby.StateSince = Now;
        baby.State = PatientState.BabyWithMum;
        baby.History.Add(new HistoryEntry { Time = Now, Text = $"Born {(caesarean ? "by caesarean section" : "in the delivery room")}: a {(girl ? "girl" : "boy")}, delivered by {staff.Name}" });
        _sim.State.Patients.Add(baby);
        _sim.Events.Publish(new PatientArrivedEvent(baby.Id));

        var st = _sim.State.Stats;
        st.Births++;
        if (caesarean) st.Caesareans++;
        _sim.Finance.Earn(FinanceCategory.MaternityActivity, Cfg.BirthTariff + (caesarean ? Cfg.CaesareanBirthTariff : 0), Dept);
        AE.Log(mum, $"Gave birth to a baby {(girl ? "girl" : "boy")}{(caesarean ? " by caesarean section" : $", delivered by {staff.Name}")}");
        _sim.Events.Publish(new AlertEvent($"{mum.Name} has had a baby {(girl ? "girl" : "boy")}", AlertLevel.Info));
        if (unwell)
        {
            AE.Log(baby, "Not breathing well and slow to feed: needs the neonatal unit");
            RequestNicu(baby);
        }
        return baby;
    }

    private void Delivered(Patient mum, StaffMember midwife)
    {
        Birth(mum, midwife, caesarean: false);
        _sim.Pharmacy.UseWardDose(Dept, "oxytocin");
        mum.Responding = true;
        mum.RecoveryUntil = Now + Cfg.AfterBirthMinutes * 60L;
        AE.SetState(mum, PatientState.AfterBirth);
    }

    /// <summary>Called by Surgery when a caesarean section is done: the baby is born in theatre.</summary>
    public void OnCaesarean(Patient mum, StaffMember surgeon) => Birth(mum, surgeon, caesarean: true);

    private void UpdateAfterBirth(Patient p)
    {
        if (Now < p.RecoveryUntil) return;
        bool postnatal = Rooms("ward").Any(r => _sim.Db.Rooms[r.DefId].PatientGroup == Dept);
        if (postnatal)
        {
            _sim.Inpatient.RequestBed(p, "ward", chargeAttendance: false);
            return;
        }
        AE.Log(p, "Mum and baby are well: home from the delivery room");
        AE.Finish(p, PatientOutcome.Recovered, paid: true);
    }

    // ---------------------------------------------------------------- babies

    /// <summary>Where a mum is, so her baby can be with her (on her bed or in her arms).</summary>
    private void UpdateBabyWithMum(Patient baby)
    {
        var mum = _sim.PatientById(baby.MotherId);
        if (mum == null || mum.State == PatientState.Leaving && baby.TreatmentFurnitureId == 0 && mum.Tile == _sim.SiteEntrance)
        {
            // Gone home together.
            baby.Outcome = PatientOutcome.Recovered;
            AE.Log(baby, "Went home with mum");
            ReleaseCot(baby);
            AE.Archive(baby);
            return;
        }
        if (mum.State is PatientState.Deceased or PatientState.BeingRemoved)
        {
            baby.MotherId = 0;
            if (NicuOpen) { RequestNicu(baby); return; }
            baby.Outcome = PatientOutcome.Recovered;
            AE.Log(baby, "Looked after by family");
            ReleaseCot(baby);
            AE.Archive(baby);
            return;
        }
        bool settled = mum.State is PatientState.OnWard or PatientState.WardTrip or PatientState.ReturningToWardBed;
        var cot = _sim.FurnitureById(baby.TreatmentFurnitureId);
        if (!settled)
        {
            if (cot != null) ReleaseCot(baby);
            return;
        }
        if (cot != null) return;
        var mumBed = _sim.FurnitureById(mum.TreatmentFurnitureId);
        if (mumBed == null) return;
        var free = _sim.FurnitureIn(mumBed.RoomId)
            .Where(f => f.OccupantId == 0 && _sim.Db.Furniture[f.DefId].Tags.Contains("baby_cot"))
            .OrderBy(f => Math.Abs(f.X - mumBed.X) + Math.Abs(f.Y - mumBed.Y)).ThenBy(f => f.Id).FirstOrDefault();
        if (free == null) return; // no cot: the baby stays in mum's bed
        free.OccupantId = baby.Id;
        baby.TreatmentFurnitureId = free.Id;
        baby.RoomId = free.RoomId;
        AE.HopOnto(baby, free);
        AE.Log(baby, "Asleep in a cot beside mum's bed");
    }

    private void ReleaseCot(Patient baby)
    {
        var f = _sim.FurnitureById(baby.TreatmentFurnitureId);
        if (f != null && f.OccupantId == baby.Id) f.OccupantId = 0;
        baby.TreatmentFurnitureId = 0;
    }

    private FurnitureInstance? FreeIncubator(Patient baby) => Rooms("nicu").SelectMany(r => _sim.FurnitureIn(r.Id))
        .Where(f => f.OccupantId == 0 && _sim.Db.Furniture[f.DefId].Tags.Contains("incubator"))
        .OrderBy(f => Math.Abs(f.X - baby.Tile.X) + Math.Abs(f.Y - baby.Tile.Y)).ThenBy(f => f.Id).FirstOrDefault();

    /// <summary>An unwell baby needs an incubator: a neonatal nurse comes to carry them to the NICU.</summary>
    private void RequestNicu(Patient baby)
    {
        AE.SetState(baby, PatientState.BabyToNicu);
        baby.NextFurnitureId = 0;
        if (!NicuOpen)
        {
            NicuTransfer(baby);
            return;
        }
        TryReserveIncubator(baby);
    }

    private void TryReserveIncubator(Patient baby)
    {
        var inc = FreeIncubator(baby);
        if (inc == null) return;
        inc.OccupantId = baby.Id;
        baby.NextFurnitureId = inc.Id;
        var task = _sim.Tasks.Create(TaskType.CollectBaby, baby.Id, 2, 1, BabyPickupTile(baby), staffKind: "nurse");
        task.StationFunction = "nicu";
        baby.TaskId = task.Id;
    }

    private TilePos BabyPickupTile(Patient baby)
    {
        var cot = _sim.FurnitureById(baby.TreatmentFurnitureId);
        if (cot != null) return AE.BedsideTile(cot);
        var mum = _sim.PatientById(baby.MotherId);
        var bed = mum == null ? null : _sim.FurnitureById(mum.TreatmentFurnitureId);
        return bed != null ? AE.BedsideTile(bed) : baby.Tile;
    }

    private void NicuTransfer(Patient baby)
    {
        _sim.State.Stats.NicuTransfers++;
        _sim.State.Stats.TransferredOut++;
        _sim.State.Reputation = Math.Max(0, _sim.State.Reputation - 1);
        AE.Log(baby, "No neonatal cot here: transferred by the neonatal transport team to another hospital's NICU");
        _sim.Events.Publish(new AlertEvent($"{baby.Name} was transferred to another hospital's neonatal unit. Build a NICU with incubators.", AlertLevel.Problem));
        baby.Outcome = PatientOutcome.TransferredOut;
        ReleaseCot(baby);
        AE.Archive(baby);
    }

    private void UpdateBabyToNicu(Patient baby)
    {
        if (baby.CarriedById != 0 || _sim.Tasks.ById(baby.TaskId) != null) return;
        baby.TaskId = 0;
        if (baby.NextFurnitureId != 0 && _sim.FurnitureById(baby.NextFurnitureId) == null) baby.NextFurnitureId = 0;
        if (baby.NextFurnitureId == 0)
        {
            if (!NicuOpen || Now - baby.StateSince > 2 * 3600) { NicuTransfer(baby); return; }
            TryReserveIncubator(baby);
            return;
        }
        var t = _sim.Tasks.Create(TaskType.CollectBaby, baby.Id, 2, 1, BabyPickupTile(baby), staffKind: "nurse");
        t.StationFunction = "nicu";
        baby.TaskId = t.Id;
    }

    private void UpdateNicu(Patient baby)
    {
        var inc = _sim.FurnitureById(baby.TreatmentFurnitureId);
        if (inc == null)
        {
            // The incubator was removed: find another.
            baby.TreatmentFurnitureId = 0;
            RequestNicu(baby);
            return;
        }
        bool obsLate = Now - Math.Max(baby.LastNicuObsAt, baby.StateSince) > (Cfg.NicuObsEveryHours + 2) * 3600;
        baby.Condition = Math.Min(98, baby.Condition + (obsLate ? 0.01 : 0.04));
        if (_sim.Tasks.ById(baby.TaskId) != null) return;
        baby.TaskId = 0;
        var tile = AE.BedsideTile(inc);
        WorkTask? task = null;
        bool ready = Now >= baby.NicuUntil && baby.Condition >= 75;
        int hour = _sim.Clock.Hour;
        if (baby.LastNicuObsAt == 0 || Now - baby.LastNicuObsAt >= Cfg.NicuObsEveryHours * 3600)
            task = _sim.Tasks.Create(TaskType.NicuObs, baby.Id, Cfg.NicuObsMinutes, 2, tile, staffKind: "nurse");
        else if ((baby.LastNicuReviewDay != _sim.Clock.Day && hour >= 9 && hour < 12) || (ready && hour >= 8 && hour < 20 && baby.LastNicuReviewDay != -2))
            task = _sim.Tasks.Create(TaskType.NicuReview, baby.Id, Cfg.NicuReviewMinutes, 3, tile, staffKind: "doctor");
        if (task == null) return;
        task.StationFunction = "nicu";
        baby.TaskId = task.Id;
    }

    private void NicuReviewed(Patient baby, StaffMember doctor)
    {
        baby.LastNicuReviewDay = _sim.Clock.Day;
        if (Now < baby.NicuUntil || baby.Condition < 75)
        {
            AE.Log(baby, $"Reviewed in the NICU by {doctor.Name}: {(baby.Condition < 60 ? "still needs help with breathing" : "feeding better")}");
            return;
        }
        double days = (Now - baby.StateSince) / 86400.0;
        _sim.Finance.Earn(FinanceCategory.MaternityActivity, Cfg.NicuDayTariff * Math.Max(1, Math.Ceiling(days)), Dept);
        _sim.State.Stats.NicuDischarges++;
        var inc = _sim.FurnitureById(baby.TreatmentFurnitureId);
        var mum = _sim.PatientById(baby.MotherId);
        if (mum != null && mum.State is PatientState.OnWard or PatientState.WardTrip or PatientState.ReturningToWardBed or PatientState.AwaitingBed or PatientState.ToWard)
        {
            AE.Log(baby, $"Well enough to leave the NICU ({doctor.Name}): going back to mum on the postnatal ward");
            AE.SetState(baby, PatientState.BabyToMum);
            var t = _sim.Tasks.Create(TaskType.CollectBaby, baby.Id, 2, 3, inc != null ? AE.BedsideTile(inc) : baby.Tile, staffKind: "nurse", param: "mum");
            t.StationFunction = "nicu";
            baby.TaskId = t.Id;
            return;
        }
        AE.Log(baby, $"Well enough to go home ({doctor.Name}): collected from the NICU by the family");
        baby.Outcome = PatientOutcome.Recovered;
        AE.Archive(baby);
    }

    private void ReturnToMum(Patient baby)
    {
        var mum = _sim.PatientById(baby.MotherId);
        var bed = mum == null ? null : _sim.FurnitureById(mum.TreatmentFurnitureId);
        if (mum == null || bed == null)
        {
            baby.Outcome = PatientOutcome.Recovered;
            AE.Log(baby, "Collected by the family");
            AE.Archive(baby);
            return;
        }
        var t = _sim.Tasks.Create(TaskType.CollectBaby, baby.Id, 2, 3, BabyPickupTile(baby), staffKind: "nurse", param: "mum");
        t.StationFunction = "nicu";
        baby.TaskId = t.Id;
    }

    // ---------------------------------------------------------------- tasks

    public void OnTaskCompleted(WorkTask task, StaffMember staff)
    {
        var p = _sim.PatientById(task.PatientId);
        if (p == null) return;
        if (p.TaskId == task.Id) p.TaskId = 0;
        string kind = _sim.Db.Roles[staff.RoleId].Kind;
        if (kind == "nurse" && p.MotherId == 0) p.AssignedNurseId = staff.Id;
        switch (task.Type)
        {
            case TaskType.MaternityAssess:
                if (p.State == PatientState.MatAssessment) Assessed(p, staff);
                break;
            case TaskType.LabourCheck:
                if (p.State == PatientState.InLabour) LabourChecked(p, staff);
                break;
            case TaskType.Delivery:
                if (p.State == PatientState.InLabour) Delivered(p, staff);
                break;
            case TaskType.CollectBaby:
                PickUpBaby(p, staff, task.Param == "mum");
                break;
            case TaskType.CarryBaby:
                PutDownBaby(p, task.Param == "mum");
                break;
            case TaskType.NicuObs:
                p.LastNicuObsAt = Now;
                break;
            case TaskType.NicuReview:
                NicuReviewed(p, staff);
                break;
        }
    }

    private void PickUpBaby(Patient baby, StaffMember nurse, bool toMum)
    {
        FurnitureInstance? to;
        if (toMum)
        {
            var mum = _sim.PatientById(baby.MotherId);
            to = mum == null ? null : _sim.FurnitureById(mum.TreatmentFurnitureId);
            if (to == null) { ReturnToMum(baby); return; }
        }
        else
        {
            to = _sim.FurnitureById(baby.NextFurnitureId);
            if (to == null) { baby.NextFurnitureId = 0; return; }
        }
        ReleaseCot(baby);
        _sim.Movement.Stop(baby);
        baby.CarriedById = nurse.Id;
        var target = AE.BedsideTile(to);
        var carry = _sim.Tasks.Create(TaskType.CarryBaby, baby.Id, 1, 1, target, param: toMum ? "mum" : "");
        carry.StaffId = nurse.Id;
        carry.State = TaskState.StaffTravelling;
        nurse.TaskId = carry.Id;
        baby.TaskId = carry.Id;
        _sim.Movement.MoveTo(nurse, target);
        AE.Log(baby, toMum ? $"Carried back to mum by {nurse.Name}" : $"Carried to the neonatal unit by {nurse.Name}");
    }

    private void PutDownBaby(Patient baby, bool toMum)
    {
        baby.CarriedById = 0;
        if (toMum)
        {
            AE.SetState(baby, PatientState.BabyWithMum);
            var mum = _sim.PatientById(baby.MotherId);
            if (mum != null) { baby.X = mum.X; baby.Y = mum.Y; }
            return;
        }
        var inc = _sim.FurnitureById(baby.NextFurnitureId);
        if (inc == null) { baby.NextFurnitureId = 0; return; }
        baby.NextFurnitureId = 0;
        baby.TreatmentFurnitureId = inc.Id;
        baby.RoomId = inc.RoomId;
        AE.HopOnto(baby, inc);
        baby.NicuUntil = Now + (long)(_sim.Rng.Range(Cfg.NicuDaysMin, Cfg.NicuDaysMax) * 86400);
        baby.LastNicuObsAt = 0;
        _sim.State.Stats.NicuAdmissions++;
        AE.SetState(baby, PatientState.BabyInNicu);
        AE.Log(baby, "In an incubator on the NICU");
    }

    /// <summary>The nurse carrying a baby was called away: the move completes anyway (a baby is never left in a corridor).</summary>
    public void FinishCarryNow(WorkTask task)
    {
        var p = _sim.PatientById(task.PatientId);
        _sim.State.Tasks.Remove(task);
        if (p == null) return;
        if (p.TaskId == task.Id) p.TaskId = 0;
        var to = task.Param == "mum" ? null : _sim.FurnitureById(p.NextFurnitureId);
        if (to != null) _sim.Movement.Place(p, AE.BedsideTile(to));
        PutDownBaby(p, task.Param == "mum");
    }

    /// <summary>Keeps a baby with mum (in her arms or on her bed) while they are not in a cot or being carried.</summary>
    public void StepBabies()
    {
        foreach (var b in _sim.State.Patients)
        {
            if (b.MotherId == 0 || b.State != PatientState.BabyWithMum || b.TreatmentFurnitureId != 0 || b.CarriedById != 0) continue;
            var mum = _sim.PatientById(b.MotherId);
            if (mum == null) continue;
            b.X = mum.X;
            b.Y = mum.Y;
        }
    }

    // ---------------------------------------------------------------- reporting

    public List<string> Summary()
    {
        var st = _sim.State.Stats;
        var ps = _sim.State.Patients;
        int labouring = ps.Count(p => p.State is PatientState.InLabour or PatientState.ToDeliveryRoom || (p.State == PatientState.AwaitingTheatre && p.IllnessId == "labour"));
        int waiting = ps.Count(p => p.State is PatientState.MatArriving or PatientState.MatAssessment or PatientState.MatWaitingRoom);
        int postnatal = ps.Count(p => p.IllnessId == "labour" && Inpatient.InpatientSystem.IsWardState(p.State));
        int nicu = ps.Count(p => p.State == PatientState.BabyInNicu);
        int incubators = Rooms("nicu").SelectMany(r => _sim.FurnitureIn(r.Id)).Count(f => _sim.Db.Furniture[f.DefId].Tags.Contains("incubator"));
        int cots = Rooms("ward").Where(r => _sim.Db.Rooms[r.DefId].PatientGroup == Dept).SelectMany(r => _sim.FurnitureIn(r.Id)).Count(f => _sim.Db.Furniture[f.DefId].Tags.Contains("baby_cot"));
        return new List<string>
        {
            $"In labour now: {labouring}    Being assessed or waiting for a delivery room: {waiting}    Mums on the postnatal ward: {postnatal} ({cots} cots)",
            $"Births: {st.Births} ({st.Caesareans} by caesarean)    Sent home not yet in labour: {st.NotInLabour}    Transferred to other units: {st.LabourTransfers}",
            $"NICU: {nicu} of {incubators} incubators in use    Admitted {st.NicuAdmissions}, back to mum or home {st.NicuDischarges}, transferred out for lack of a cot {st.NicuTransfers}"
        };
    }

    public List<string> PatientLines(Patient p)
    {
        var lines = new List<string>();
        switch (p.State)
        {
            case PatientState.InLabour:
                lines.Add(Now >= p.LabourEndsAt ? "Labour: ready to push" : $"Labour: about {Math.Max(1, (p.LabourEndsAt - Now) / 3600.0):0} h to go");
                lines.Add($"Last midwife check {(p.LastLabourCheckAt == 0 ? "not yet" : $"{(Now - p.LastLabourCheckAt) / 60} min ago")}");
                break;
            case PatientState.MatWaitingRoom:
                lines.Add($"Waiting {(Now - p.StateSince) / 60} min for a delivery room");
                break;
            case PatientState.BabyInNicu:
                lines.Add($"In an incubator for {(Now - p.StateSince) / 3600} h; obs {(p.LastNicuObsAt == 0 ? "due" : $"{(Now - p.LastNicuObsAt) / 60} min ago")}");
                break;
        }
        if (p.MotherId != 0 && _sim.PatientById(p.MotherId) is { } mum) lines.Add($"Mum: {mum.Name}");
        if (p.BabyId != 0 && _sim.PatientById(p.BabyId) is { } baby) lines.Add($"Baby: {baby.Name} ({AEFlowSystem.StateText(baby.State)})");
        return lines;
    }
}
