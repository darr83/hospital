using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Data;
using BlueprintHospital.Sim.Finance;
using BlueprintHospital.Sim.Patients;
using BlueprintHospital.Sim.Staff;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Sim.Pharmacy;

public enum MedicineOrderState { Waiting, Preparing, Ready, InTransit }

/// <summary>A ward top-up the dispensary prepares and a porter delivers.</summary>
public sealed class MedicineOrder
{
    public int Id { get; set; }
    public string DepartmentId { get; set; } = "";
    public Dictionary<string, int> Items { get; set; } = new();
    public MedicineOrderState State { get; set; }
    public long CreatedAt { get; set; }
}

public sealed class PharmacyState
{
    /// <summary>The dispensary's stock, topped up by the wholesaler.</summary>
    public Dictionary<string, int> Store { get; set; } = new();
    /// <summary>Doses held on each department's ward, by department then medicine.</summary>
    public Dictionary<string, Dictionary<string, int>> Ward { get; set; } = new();
    public List<MedicineOrder> Orders { get; set; } = new();
    public long LastWholesaleAt { get; set; } = -1;
}

/// <summary>
/// The Pharmacy. Before it opens, A&amp;E draws everything from its emergency drug cupboard at full price. Once the
/// dispensary is running, medicines are bought wholesale, A&amp;E keeps a ward stock that the dispensary tops up
/// (a porter carries each order over), and treatments cost less. The outpatient counter hands patients their
/// take-home prescriptions on the way out.
/// </summary>
public sealed class PharmacySystem
{
    private readonly Simulation _sim;
    private int _lastShortageAlertHour = -1;

    public PharmacySystem(Simulation sim) => _sim = sim;

    private PharmacySettings Cfg => _sim.Db.Pharmacy;
    private PharmacyState St => _sim.State.Pharmacy;
    private long Now => _sim.State.TimeSeconds;

    public bool Active => _sim.RoomsWithFunction("pharmacy", operationalOnly: true).Any();

    public Dictionary<string, int> WardStock(string departmentId)
    {
        if (!St.Ward.TryGetValue(departmentId, out var stock))
        {
            stock = new Dictionary<string, int>();
            St.Ward[departmentId] = stock;
        }
        return stock;
    }

    /// <summary>Medicines used by the department's treatments, which its ward stock should hold.</summary>
    public IEnumerable<string> WardMedicines(string departmentId)
    {
        var dept = _sim.Db.Departments[departmentId];
        var treatments = dept.Treatments.Where(_sim.Db.Treatments.ContainsKey).ToList();
        // A&E treats everything the hospital can diagnose.
        if (departmentId == "ae")
            treatments.AddRange(_sim.Clinical.UnlockedIllnesses().SelectMany(i => i.Treatments.Select(t => t.Id)).Where(_sim.Db.Treatments.ContainsKey));
        var meds = treatments.SelectMany(t => _sim.Db.Treatments[t].Medicines).ToList();
        // The wards hold what admitted patients are given on their drug rounds.
        var allIllnesses = _sim.Clinical.UnlockedIllnesses().Concat(_sim.Clinical.UnlockedElectives()).ToList();
        if (departmentId == "inpatient")
            meds.AddRange(allIllnesses.SelectMany(i => _sim.Inpatient.WardMedicines(i)));
        // Theatres hold anaesthetic and procedure drugs; ICU and HDU (run by Surgery) hold the ward drugs and vasopressors too.
        if (departmentId == "surgery")
        {
            meds.AddRange(_sim.Db.Procedures.Values.SelectMany(pr => pr.Medicines));
            meds.AddRange(allIllnesses.SelectMany(i => _sim.Inpatient.WardMedicines(i)));
            meds.Add("noradrenaline");
        }
        // Specialist wards (Cardiology, Orthopaedics) hold the ward drugs, since any admission can be placed there,
        // and the medicines for their own procedures (the cath lab's PCI drugs).
        if (departmentId is not ("ae" or "inpatient" or "surgery") && _sim.Db.Rooms.Values.Any(r => r.DepartmentId == departmentId && r.Function == "ward"))
            meds.AddRange(allIllnesses.SelectMany(i => _sim.Inpatient.WardMedicines(i)));
        meds.AddRange(_sim.Db.Procedures.Values.Where(pr => pr.SpecialityId == departmentId && pr.IsDirect).SelectMany(pr => pr.Medicines));
        // The labour ward's gas and air, and the injection given to every mum after the birth.
        if (departmentId == "maternity") meds.AddRange(new[] { "entonox", "oxytocin" });
        // Clinic treatments given in the department's rooms (chemotherapy).
        meds.AddRange(_sim.Db.Investigations.Values.Where(i => _sim.Db.Rooms.TryGetValue(i.RoomId, out var r) && r.DepartmentId == departmentId).SelectMany(i => i.Medicines));
        return meds.Distinct().OrderBy(m => m);
    }

    /// <summary>
    /// One dose for a patient on a ward drug round. Before the Pharmacy opens it comes from the emergency cupboard
    /// at a premium; afterwards from ward stock, or not at all when the ward has run out (a missed dose).
    /// </summary>
    public bool UseWardDose(string departmentId, string medicineId)
    {
        var med = _sim.Db.Medicines[medicineId];
        if (!Active)
        {
            _sim.Finance.Spend(FinanceCategory.Supplies, med.UnitCost * _sim.Db.Inpatient.CupboardMarkup, departmentId);
            return true;
        }
        var ward = WardStock(departmentId);
        if (ward.GetValueOrDefault(medicineId) <= 0)
        {
            _sim.State.Stats.MedicineShortages++;
            int hour = (int)(Now / 3600);
            if (_lastShortageAlertHour != hour)
            {
                _lastShortageAlertHour = hour;
                _sim.Events.Publish(new AlertEvent($"{_sim.Db.Departments[departmentId].Name} ran out of {med.Name}: a dose was missed", AlertLevel.Warning));
            }
            return false;
        }
        ward[medicineId]--;
        _sim.Finance.Recharge(med.UnitCost, "pharmacy", departmentId);
        return true;
    }

    /// <summary>A stock level for one medicine: expensive, rarely used ones (clot-busters) are kept in small numbers.</summary>
    public int Scaled(int level, string medicineId)
    {
        double f = _sim.Db.Medicines.TryGetValue(medicineId, out var m) ? m.StockFactor : 1;
        return Math.Max(1, (int)Math.Round(level * f));
    }

    // ---------------------------------------------------------------- charging treatments

    /// <summary>Pays for a treatment: from ward stock at a discount when the Pharmacy supplies it, else the emergency cupboard.</summary>
    public void ChargeTreatment(TreatmentDefinition treatment, string departmentId, Patient? p)
    {
        if (!Active || treatment.Medicines.Count == 0)
        {
            double cost = Active ? treatment.Cost * Cfg.TreatmentConsumablesShare : treatment.Cost;
            _sim.Finance.Spend(FinanceCategory.Supplies, cost, departmentId);
            return;
        }
        var ward = WardStock(departmentId);
        if (treatment.Medicines.All(m => ward.GetValueOrDefault(m) > 0))
        {
            foreach (var m in treatment.Medicines)
            {
                ward[m]--;
                // The Pharmacy bought it; the department that used it carries the cost in its accounts.
                _sim.Finance.Recharge(_sim.Db.Medicines[m].UnitCost, "pharmacy", departmentId);
            }
            _sim.Finance.Spend(FinanceCategory.Supplies, treatment.Cost * Cfg.TreatmentConsumablesShare, departmentId);
            return;
        }
        // Ran out on the ward: the emergency cupboard, at full price.
        _sim.Finance.Spend(FinanceCategory.Supplies, treatment.Cost, departmentId);
        _sim.State.Stats.MedicineShortages++;
        int hour = (int)(Now / 3600);
        if (_lastShortageAlertHour != hour)
        {
            _lastShortageAlertHour = hour;
            var missing = treatment.Medicines.Where(m => ward.GetValueOrDefault(m) <= 0).Select(m => _sim.Db.Medicines[m].Name);
            _sim.Events.Publish(new AlertEvent($"{_sim.Db.Departments[departmentId].Name} ran out of {string.Join(", ", missing)}: used the emergency cupboard at full price", AlertLevel.Warning));
        }
    }

    // ---------------------------------------------------------------- minute update

    public void UpdateMinute()
    {
        if (Active)
        {
            Wholesale();
            if (Now % 600 == 0) PlaceWardOrders();
            StartDispensing();
        }
        foreach (var p in _sim.State.Patients.Where(x => x.PrescriptionStage != 0).ToList()) UpdatePrescription(p);
    }

    /// <summary>The wholesaler tops the dispensary up every few hours, and straight away when it first opens.</summary>
    private void Wholesale()
    {
        bool due = St.LastWholesaleAt < 0 || Now - St.LastWholesaleAt >= Cfg.WholesaleEveryHours * 3600L;
        if (!due) return;
        St.LastWholesaleAt = Now;
        double spent = 0;
        foreach (var m in _sim.Db.Medicines.Values)
        {
            int target = Scaled(Cfg.StoreTarget, m.Id);
            int have = St.Store.GetValueOrDefault(m.Id);
            if (have >= target) continue;
            int buy = target - have;
            St.Store[m.Id] = target;
            spent += buy * m.UnitCost;
        }
        _sim.Finance.Spend(FinanceCategory.Medicines, spent, "pharmacy");
    }

    private void PlaceWardOrders()
    {
        foreach (var dept in _sim.State.UnlockedDepartments)
        {
            if (dept is "pharmacy" or "shared" || !_sim.Departments.IsOperational(dept)) continue;
            if (St.Orders.Any(o => o.DepartmentId == dept)) continue;
            var ward = WardStock(dept);
            var meds = WardMedicines(dept).ToList();
            if (!meds.Any(m => ward.GetValueOrDefault(m) <= Scaled(Cfg.WardReorderLevel, m))) continue;
            var items = meds.Where(m => ward.GetValueOrDefault(m) < Scaled(Cfg.WardTarget, m))
                .ToDictionary(m => m, m => Scaled(Cfg.WardTarget, m) - ward.GetValueOrDefault(m));
            St.Orders.Add(new MedicineOrder { Id = _sim.State.AllocateId(), DepartmentId = dept, Items = items, CreatedAt = Now });
        }
    }

    private void StartDispensing()
    {
        foreach (var order in St.Orders.Where(o => o.State == MedicineOrderState.Waiting).OrderBy(o => o.CreatedAt).ToList())
        {
            var room = _sim.RoomsWithFunction("pharmacy", operationalOnly: true)
                .FirstOrDefault(r => _sim.State.Staff.Count(s => s.RoomId == r.Id && s.Available)
                                     > _sim.State.Tasks.Count(t => t.Type == TaskType.Dispense && t.StationRoomId == r.Id));
            if (room == null) return;
            _sim.Tasks.Create(TaskType.Dispense, 0, Cfg.DispenseMinutes, 3, new TilePos(room.X, room.Y), stationRoomId: room.Id, param: order.Id.ToString());
            order.State = MedicineOrderState.Preparing;
        }
        // A preparation lost with its pharmacist (shift change) goes back in the queue.
        foreach (var order in St.Orders.Where(o => o.State == MedicineOrderState.Preparing))
            if (!_sim.State.Tasks.Any(t => t.Type == TaskType.Dispense && t.Param == order.Id.ToString()))
                order.State = MedicineOrderState.Waiting;
        foreach (var order in St.Orders.Where(o => o.State is MedicineOrderState.Ready or MedicineOrderState.InTransit))
            if (!_sim.State.Tasks.Any(t => t.Type is TaskType.CollectMedicines or TaskType.DeliverMedicines && t.Param == order.Id.ToString()))
                CreateCollection(order);
    }

    private void CreateCollection(MedicineOrder order)
    {
        var room = _sim.RoomsWithFunction("pharmacy", operationalOnly: false).FirstOrDefault();
        var spot = room == null ? null : _sim.FindStandingTile(room);
        if (!spot.HasValue) return;
        order.State = MedicineOrderState.Ready;
        _sim.Tasks.Create(TaskType.CollectMedicines, 0, 1, 3, spot.Value, param: order.Id.ToString(), roleId: "porter");
    }

    /// <summary>Where a porter drops a ward's medicines: beside its medicine cabinet, or in the nurses' room.</summary>
    private TilePos? DeliveryTile(string departmentId)
    {
        var rooms = _sim.State.Rooms.Where(r => _sim.Db.Rooms[r.DefId].DepartmentId == departmentId && r.Status != RoomStatus.UnderConstruction).ToList();
        var withCabinet = rooms.FirstOrDefault(r => _sim.FurnitureIn(r.Id).Any(f => _sim.Db.Furniture[f.DefId].Tags.Contains("medicines")));
        var target = withCabinet ?? rooms.FirstOrDefault(r => _sim.Db.Rooms[r.DefId].Function == "nurse_base") ?? rooms.FirstOrDefault();
        return target == null ? null : _sim.FindStandingTile(target);
    }

    public void OnTaskCompleted(WorkTask task, StaffMember staff)
    {
        if (task.Type == TaskType.DispensePrescription)
        {
            var p = _sim.PatientById(task.PatientId);
            if (p != null) Dispensed(p, staff);
            return;
        }
        var order = St.Orders.FirstOrDefault(o => o.Id.ToString() == task.Param);
        if (order == null) return;
        switch (task.Type)
        {
            case TaskType.Dispense:
                // Pack what the dispensary has; anything it is out of waits for the next order.
                foreach (var m in order.Items.Keys.ToList())
                {
                    int give = Math.Min(order.Items[m], St.Store.GetValueOrDefault(m));
                    St.Store[m] = St.Store.GetValueOrDefault(m) - give;
                    order.Items[m] = give;
                }
                CreateCollection(order);
                break;
            case TaskType.CollectMedicines:
                var drop = DeliveryTile(order.DepartmentId);
                if (!drop.HasValue) { St.Orders.Remove(order); break; }
                order.State = MedicineOrderState.InTransit;
                // The same porter carries the box straight to the ward.
                var deliver = _sim.Tasks.Create(TaskType.DeliverMedicines, 0, 1, 3, drop.Value, param: order.Id.ToString(), roleId: "porter");
                deliver.StaffId = staff.Id;
                deliver.State = TaskState.StaffTravelling;
                staff.TaskId = deliver.Id;
                _sim.Movement.MoveTo(staff, drop.Value);
                break;
            case TaskType.DeliverMedicines:
                var ward = WardStock(order.DepartmentId);
                foreach (var (m, n) in order.Items) ward[m] = ward.GetValueOrDefault(m) + n;
                St.Orders.Remove(order);
                break;
        }
    }

    /// <summary>True while this porter is carrying a medicine box (for drawing).</summary>
    public bool IsCarrying(StaffMember s) => _sim.Tasks.ById(s.TaskId) is { Type: TaskType.DeliverMedicines };

    // ---------------------------------------------------------------- take-home prescriptions

    private Room? OpenCounterRoom() => _sim.RoomsWithFunction("pharmacy_counter", operationalOnly: true)
        .FirstOrDefault(r => _sim.State.Staff.Any(s => s.RoomId == r.Id && s.Available));

    /// <summary>Called as a patient is discharged. Sends them to the counter, or hands over a pack from A&amp;E.</summary>
    public void OnDischarged(Patient p, List<string> medicines)
    {
        if (medicines.Count == 0) return;
        var counterRoom = OpenCounterRoom();
        if (counterRoom == null)
        {
            // No outpatient pharmacy open: A&E makes up a pack, which costs more and keeps a nurse busy.
            double cost = medicines.Sum(m => _sim.Db.Medicines[m].UnitCost) * Cfg.TakeHomePackMarkup + 3;
            _sim.Finance.Spend(FinanceCategory.Supplies, cost, p.DepartmentId == "" ? "ae" : p.DepartmentId);
            p.History.Add(new HistoryEntry { Time = Now, Text = "Given a take-home pack of " + MedicineList(medicines) + " by A&E" });
            return;
        }
        p.Prescription = new List<string>(medicines);
        p.PrescriptionStage = 1;
        p.PrescriptionSince = Now;
        p.RoomId = counterRoom.Id;
        var spot = _sim.FindStandingTile(counterRoom);
        if (spot.HasValue) _sim.Movement.MoveTo(p, spot.Value);
        p.History.Add(new HistoryEntry { Time = Now, Text = "Sent to the outpatient pharmacy to collect " + MedicineList(medicines) });
    }

    private string MedicineList(List<string> medicines) => string.Join(", ", medicines.Select(m => _sim.Db.Medicines[m].Name.ToLowerInvariant()));

    private void UpdatePrescription(Patient p)
    {
        var room = _sim.RoomById(p.RoomId);
        bool timedOut = Now - p.PrescriptionSince > Cfg.PrescriptionGiveUpMinutes * 60L && p.PrescriptionStage <= 2;
        if (room == null || room.Status != RoomStatus.Operational || timedOut || p.State != PatientState.Leaving)
        {
            if (p.State == PatientState.Leaving)
                p.History.Add(new HistoryEntry { Time = Now, Text = "Left without collecting the prescription" });
            Finish(p);
            return;
        }
        switch (p.PrescriptionStage)
        {
            case 1:
                if (p.HasTarget) return;
                p.PrescriptionStage = 2;
                var seat = _sim.FurnitureIn(room.Id).FirstOrDefault(f => f.OccupantId == 0 && _sim.Db.Furniture[f.DefId].Tags.Contains("seat"));
                if (seat != null)
                {
                    seat.OccupantId = p.Id;
                    p.FurnitureId = seat.Id;
                    _sim.Movement.MoveTo(p, new TilePos(seat.X, seat.Y));
                }
                break;
            case 2:
                var counter = FreeCounter(room);
                // First come, first served.
                var first = _sim.State.Patients.Where(x => x.PrescriptionStage == 2 && x.RoomId == room.Id).OrderBy(x => x.PrescriptionSince).First();
                if (counter == null || first.Id != p.Id) return;
                ReleaseSeat(p);
                counter.OccupantId = p.Id;
                p.FurnitureId = counter.Id;
                p.PrescriptionStage = 3;
                var tile = FurnitureGeometry.AccessTile(_sim.Db.Furniture[counter.DefId], counter, "user") ?? new TilePos(counter.X, counter.Y);
                _sim.Movement.MoveTo(p, tile);
                break;
            case 3:
                if (p.HasTarget) return;
                var desk = _sim.FurnitureById(p.FurnitureId);
                if (desk == null) { p.PrescriptionStage = 2; return; }
                var task = _sim.Tasks.Create(TaskType.DispensePrescription, p.Id, Cfg.PrescriptionMinutes, 4, p.Tile,
                    stationRoomId: room.Id, stationFurnitureId: desk.Id);
                p.TaskId = task.Id;
                p.PrescriptionStage = 4;
                break;
            case 4:
                if (_sim.Tasks.ById(p.TaskId) == null) { ReleaseSeat(p); p.PrescriptionStage = 2; }
                break;
        }
    }

    private FurnitureInstance? FreeCounter(Room room) => _sim.FurnitureIn(room.Id).FirstOrDefault(f =>
        f.OccupantId == 0 && _sim.Db.Furniture[f.DefId].Tags.Contains("collection_counter")
        && _sim.State.Staff.Any(s => s.StationFurnitureId == f.Id && _sim.StaffBehaviour.IsAtPost(s)));

    private void ReleaseSeat(Patient p)
    {
        var f = _sim.FurnitureById(p.FurnitureId);
        if (f != null && f.OccupantId == p.Id) f.OccupantId = 0;
        p.FurnitureId = 0;
    }

    private void Dispensed(Patient p, StaffMember staff)
    {
        p.TaskId = 0;
        foreach (var m in p.Prescription)
        {
            if (St.Store.GetValueOrDefault(m) > 0) St.Store[m]--;
            else _sim.Finance.Spend(FinanceCategory.Medicines, _sim.Db.Medicines[m].UnitCost * Cfg.TakeHomePackMarkup, "pharmacy");
        }
        // Most prescriptions in England are free (children, over-60s, exemptions); some patients pay the charge.
        if (p.Age >= 18 && p.Age < 60 && _sim.Rng.Chance(Cfg.PrescriptionChargeChance * 4))
            _sim.Finance.Earn(FinanceCategory.PrescriptionCharges, Cfg.PrescriptionCharge, "pharmacy");
        _sim.State.Stats.Prescriptions++;
        p.History.Add(new HistoryEntry { Time = Now, Text = $"Collected {MedicineList(p.Prescription)} from {staff.Name} at the pharmacy" });
        Finish(p);
    }

    private void Finish(Patient p)
    {
        if (p.TaskId != 0) _sim.Tasks.Cancel(p.TaskId);
        p.TaskId = 0;
        ReleaseSeat(p);
        p.PrescriptionStage = 0;
        p.Prescription.Clear();
        _sim.Movement.MoveTo(p, _sim.SiteEntrance);
    }

    /// <summary>Lines for the Departments screen.</summary>
    public List<string> Summary()
    {
        var lines = new List<string>();
        lines.Add(Active ? "Dispensary open: A&E draws from ward stock at a discount; porters deliver top-ups." : "Dispensary not open: A&E uses its emergency drug cupboard at full price.");
        lines.Add($"Orders in progress: {St.Orders.Count}    Prescriptions collected: {_sim.State.Stats.Prescriptions}    Ward shortages: {_sim.State.Stats.MedicineShortages}");
        return lines;
    }
}
