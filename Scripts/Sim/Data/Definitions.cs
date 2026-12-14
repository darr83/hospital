using System.Collections.Generic;

namespace BlueprintHospital.Sim.Data;

// Every class here mirrors a JSON file under Data/. Adding content means adding data, not code.

public sealed class GameSettings
{
    public int MapWidth { get; set; } = 150;
    public int MapHeight { get; set; } = 150;
    public int BuildMargin { get; set; } = 1;
    /// <summary>Rows at the bottom of the plot kept clear as the access road.</summary>
    public int RoadRows { get; set; } = 2;
    public double StartingBudget { get; set; } = 750000;
    public int StartHour { get; set; } = 8;
    public double WalkSpeedTilesPerMinute { get; set; } = 10;
    public double DoorCost { get; set; } = 250;
    /// <summary>Cost of a concrete slab per square metre. Rooms on bare ground pay it as part of their build cost.</summary>
    public double FoundationCostPerTile { get; set; } = 90;
    public double RefundFraction { get; set; } = 0.5;
    public double ConstructionMinutesPerTile { get; set; } = 1.5;
    public int ConstructionMinMinutes { get; set; } = 20;
    public int ConstructionMaxMinutes { get; set; } = 180;
    public double BaseWalkInPerHour { get; set; } = 4;
    public double BaseAmbulancePerHour { get; set; } = 0.8;
    public List<double> HourCurve { get; set; } = new();
    /// <summary>Default certainty a doctor needs before committing to a diagnosis. The player can change it per department.</summary>
    public double DefaultCertaintyThreshold { get; set; } = 0.8;
    /// <summary>Emergency activity funding per patient, indexed by triage category 1 to 5.</summary>
    public List<double> TariffByCategory { get; set; } = new();
    /// <summary>Target minutes from arrival to treatment for triage categories 1 to 5.</summary>
    public List<int> WaitTargetMinutes { get; set; } = new();
    public double UtilityCostPerTilePerDay { get; set; } = 1.2;
    public int LeaveWithoutBeingSeenMinutes { get; set; } = 300;
    public int CandidatesPerSearch { get; set; } = 5;
    public double StartingReputation { get; set; } = 50;
}

public sealed class ShiftDefinition
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public int StartHour { get; set; }
    public int Hours { get; set; } = 12;
    public string Description { get; set; } = "";
}

/// <summary>Shift patterns and the welfare rules for fatigue, breaks, sickness and morale (Data/Settings/staffing.json).</summary>
public sealed class StaffingSettings
{
    public List<ShiftDefinition> Shifts { get; set; } = new();
    public int ArriveMinutesEarly { get; set; } = 15;
    public int OvertimeLimitMinutes { get; set; } = 60;
    public double FatiguePerMinuteWorking { get; set; } = 0.11;
    public double FatiguePerMinuteIdle { get; set; } = 0.035;
    public double NightFatigueMultiplier { get; set; } = 1.2;
    public double FatigueRecoveryPerMinuteBreak { get; set; } = 0.6;
    public double FatigueRecoveryPerMinuteBreakNoStaffRoom { get; set; } = 0.3;
    public double FatigueRecoveryPerMinuteOffDuty { get; set; } = 0.25;
    public int BreakMinutes { get; set; } = 30;
    public int BreaksPerShift { get; set; } = 2;
    public double HoursBeforeEachBreak { get; set; } = 4;
    public double UrgentBreakFatigue { get; set; } = 75;
    public double BaseSicknessChancePerShift { get; set; } = 0.004;
    public double FatigueSicknessChancePerShift { get; set; } = 0.05;
    public int SickDaysMin { get; set; } = 1;
    public int SickDaysMax { get; set; } = 3;
    public double BaseMorale { get; set; } = 62;
    public double MoraleDailyChange { get; set; } = 0.35;
    public double PayRiseMoraleThreshold { get; set; } = 45;
    public double PayRiseRequestChance { get; set; } = 0.35;
    public double PayRiseFraction { get; set; } = 0.06;
    public int PayRiseRequestDays { get; set; } = 3;
    public int PayRiseCooldownDays { get; set; } = 10;
    public double ResignMoraleThreshold { get; set; } = 25;
    public double ResignChancePerDay { get; set; } = 0.25;

    public ShiftDefinition ShiftOrDefault(string id) => Shifts.Find(s => s.Id == id) ?? Shifts[0];
}

public sealed class NameLists
{
    public List<string> FirstNames { get; set; } = new();
    public List<string> FemaleFirstNames { get; set; } = new();
    public List<string> MaleFirstNames { get; set; } = new();
    public List<string> LastNames { get; set; } = new();
}

public sealed class QualityLevelDefinition
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public double CostMultiplier { get; set; } = 1;
    public double MaintenanceMultiplier { get; set; } = 1;
    public double Reliability { get; set; } = 1;
    public double ComfortBonus { get; set; }
    public double EfficiencyBonus { get; set; }
}

public sealed class AccessOffset
{
    public int Dx { get; set; }
    public int Dy { get; set; }
    /// <summary>"staff" (where the member of staff stands) or "user" (where the patient stands or sits).</summary>
    public string Role { get; set; } = "staff";
}

public sealed class FurnitureDefinition
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Category { get; set; } = "General";
    public int Width { get; set; } = 1;
    public int Height { get; set; } = 1;
    public double Cost { get; set; }
    public double MaintenancePerDay { get; set; }
    public List<string> Tags { get; set; } = new();
    /// <summary>Blocking furniture cannot be walked through. Seats are not blocking: the patient sits on the tile.</summary>
    public bool Blocking { get; set; } = true;
    public List<AccessOffset> AccessOffsets { get; set; } = new();
    /// <summary>Room ids this item may be placed in. Empty means any indoor room.</summary>
    public List<string> AllowedRooms { get; set; } = new();
    public string Color { get; set; } = "#9aa0a6";
    public string Label { get; set; } = "";
    public double Comfort { get; set; }
}

public sealed class TagRequirement
{
    public string Tag { get; set; } = "";
    public int Count { get; set; } = 1;
    public string Label { get; set; } = "";
}

public sealed class FurnishTemplateItem
{
    public string FurnitureId { get; set; } = "";
    public int Count { get; set; }
    /// <summary>Adds one more item for every N tiles of floor area.</summary>
    public int PerTiles { get; set; }
    public int Max { get; set; } = 99;
    /// <summary>"wall", "door_far", "door_near", "center", "beside:tag", "bay" (curtained bed spaces with the bed head
    /// to the wall, filled from the far end of the room) or "rows" (seating in rows facing away from the door).</summary>
    public string Place { get; set; } = "wall";
    /// <summary>For "bay": items that go in every bed space with the bed.</summary>
    public List<BayCompanion> Companions { get; set; } = new();
}

/// <summary>An item placed in each bed space beside the bed. Slots are seen from the foot of the bed looking at the
/// wall: head_left / head_right are against the wall either side of the bed head, foot_left / foot_right are one tile
/// further into the room. head_right is kept clear because staff stand there to care for the patient.</summary>
public sealed class BayCompanion
{
    public string FurnitureId { get; set; } = "";
    public string Slot { get; set; } = "head_left";
    /// <summary>Quarter turns clockwise relative to the bed (a chair at the foot turned to face the bed uses 3).</summary>
    public int Turn { get; set; }
}

public sealed class StaffMatch
{
    public string RoleId { get; set; } = "";
    public string SpecialityId { get; set; } = "";
    public int MinGradeRank { get; set; } = 1;
}

public sealed class StaffRequirement
{
    public string Label { get; set; } = "";
    public List<StaffMatch> AnyOf { get; set; } = new();
    public int Count { get; set; } = 1;
    /// <summary>Furniture tag the stationed person works at.</summary>
    public string StationTag { get; set; } = "";
}

public sealed class RoomDefinition
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string DepartmentId { get; set; } = "";
    /// <summary>"room", "corridor" or "outdoor".</summary>
    public string Kind { get; set; } = "room";
    /// <summary>What the simulation uses the room for, e.g. "reception", "triage", "treatment".</summary>
    public string Function { get; set; } = "";
    public int MinWidth { get; set; } = 2;
    public int MinHeight { get; set; } = 2;
    public int MaxArea { get; set; }
    public double BaseCost { get; set; }
    public double CostPerTile { get; set; } = 300;
    public string Color { get; set; } = "#d9dde3";
    /// <summary>Floor finish for the map art: vinyl, wood, tile, carpet, lobby, corridor or tarmac.</summary>
    public string Floor { get; set; } = "vinyl";
    /// <summary>Base colour of the floor finish.</summary>
    public string FloorColor { get; set; } = "#dfe7ea";
    /// <summary>Department colour for the inner wall band, door frames and the corridor floor sign. Empty for none.</summary>
    public string Accent { get; set; } = "";
    /// <summary>Short name painted on the corridor floor outside the room. Empty uses Name.</summary>
    public string SignName { get; set; } = "";
    /// <summary>Shared rooms whose cleanliness is tracked and kept up by cleaners.</summary>
    public bool TracksCleanliness { get; set; }
    /// <summary>Wards only for one group of patients: "child", "maternity" or "mental_health". Empty: adults on general and specialist wards.</summary>
    public string PatientGroup { get; set; } = "";
    /// <summary>Shift ids that need cover in this room. Empty means every shift (24 hour service).</summary>
    public List<string> Shifts { get; set; } = new();
    public List<TagRequirement> RequiredFurniture { get; set; } = new();
    public List<FurnishTemplateItem> FurnishTemplate { get; set; } = new();
    /// <summary>Staff who must be assigned to this specific room.</summary>
    public List<StaffRequirement> StationedStaff { get; set; } = new();
    /// <summary>Staff the department must have on its floor team for this room to work.</summary>
    public List<StaffRequirement> PoolStaff { get; set; } = new();
    public List<string> Utilities { get; set; } = new();
    /// <summary>Furniture tag that counts as one patient space in this room.</summary>
    public string CapacityTag { get; set; } = "";
    /// <summary>Triage categories this room is meant for.</summary>
    public List<int> AcceptsCategories { get; set; } = new();
    /// <summary>Categories accepted only when the hospital has no room meant for them.</summary>
    public List<int> OverflowCategories { get; set; } = new();

    /// <summary>Patients here are too unwell to walk to the Blood Room: tests come to the bedside.</summary>
    public bool BedsideCare { get; set; }

    public bool IsCorridor => Kind == "corridor";
    public bool IsOutdoor => Kind == "outdoor";
    public bool HasWalls => Kind == "room" || Kind == "corridor";
}

public sealed class GradeDefinition
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public int Rank { get; set; } = 1;
    public double SalaryMin { get; set; }
    public double SalaryMax { get; set; }
    public double SkillMin { get; set; } = 0.4;
    public double SkillMax { get; set; } = 0.7;
    public int ExperienceMin { get; set; }
    public int ExperienceMax { get; set; } = 5;
    public List<string> Qualifications { get; set; } = new();
    public string Description { get; set; } = "";
}

public sealed class StaffRoleDefinition
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    /// <summary>"doctor", "nurse" or "other". Doctors and nurses are hired by grade then speciality.</summary>
    public string Kind { get; set; } = "other";
    public List<GradeDefinition> Grades { get; set; } = new();
    /// <summary>Departments that make this role hireable. "*" means always.</summary>
    public List<string> Departments { get; set; } = new();
    /// <summary>Works anywhere in the hospital, taking jobs as they come (porters, cleaners).</summary>
    public bool HospitalWide { get; set; }
    public string Color { get; set; } = "#3b82f6";
}

public sealed class SpecialityDefinition
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>"doctor" or "nurse".</summary>
    public string Kind { get; set; } = "doctor";
    public List<string> Departments { get; set; } = new();
}

public sealed class SymptomDefinition
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>"reported" (the patient says it), "obs" (known once triage observations are done) or "finding" (needs an examination).</summary>
    public string Kind { get; set; } = "reported";
    public string Icon { get; set; } = "";
    /// <summary>The triage category this symptom alone would justify, 1 (immediate) to 5 (non-urgent).</summary>
    public int Urgency { get; set; } = 5;
}

public sealed class TestStep
{
    /// <summary>"triage", "bedside", or a room function such as "blood", "lab", "xray".</summary>
    public string Room { get; set; } = "";
    public List<string> Staff { get; set; } = new();
    /// <summary>Furniture tags that must be present in the room.</summary>
    public List<string> Equipment { get; set; } = new();
    public int Minutes { get; set; } = 5;
    public bool PatientPresent { get; set; } = true;
}

public sealed class TestDefinition
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public List<TestStep> Steps { get; set; } = new();
    public double Cost { get; set; }
    /// <summary>Department that unlocks the test. Tests for departments that do not exist yet stay locked.</summary>
    public string Unlock { get; set; } = "";
    /// <summary>Chance of a positive result for an illness that does not list this test (false positive rate).</summary>
    public double DefaultPositive { get; set; } = 0.02;
}

public sealed class TreatmentStaff
{
    public string Role { get; set; } = "nurse";
    public string MinGrade { get; set; } = "";
}

public sealed class TreatmentDefinition
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public List<string> Room { get; set; } = new();
    public List<TreatmentStaff> Staff { get; set; } = new();
    public List<string> Equipment { get; set; } = new();
    public int Minutes { get; set; } = 10;
    public double Cost { get; set; }
    /// <summary>Drawn from the A&amp;E drug cupboard until Pharmacy exists.</summary>
    public List<string> Medicines { get; set; } = new();
    /// <summary>Stabilising care halves the patient's decline while they wait for a diagnosis.</summary>
    public bool Stabilising { get; set; }
    public double TargetCondition { get; set; } = 80;
}

public sealed class IllnessTreatment
{
    public string Id { get; set; } = "";
    /// <summary>Base success chance before skill, condition and equipment.</summary>
    public double Base { get; set; } = 0.9;
}

public sealed class IllnessComplication
{
    public string Illness { get; set; } = "";
    public double Chance { get; set; }
}

public sealed class IllnessDefinition
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Specialty { get; set; } = "";
    /// <summary>Relative frequency by arrival route: "walk_in" and "ambulance".</summary>
    public Dictionary<string, double> Prevalence { get; set; } = new();
    /// <summary>Multiplier by age band: "0-17", "18-39", "40-64", "65+".</summary>
    public Dictionary<string, double> AgeWeight { get; set; } = new();
    /// <summary>"mild", "moderate", "severe".</summary>
    public Dictionary<string, double> SeverityMix { get; set; } = new();
    /// <summary>Symptom id to the chance a patient with this illness has it.</summary>
    public Dictionary<string, double> Symptoms { get; set; } = new();
    /// <summary>Test id to the chance of a positive result with this illness.</summary>
    public Dictionary<string, double> Tests { get; set; } = new();
    /// <summary>Condition points lost per hour untreated, by severity.</summary>
    public Dictionary<string, double> DeclinePerHour { get; set; } = new();
    public List<IllnessTreatment> Treatments { get; set; } = new();
    public List<string> Stabilising { get; set; } = new();
    public int RecoveryDays { get; set; }
    /// <summary>Minutes kept under observation in A&amp;E after treatment.</summary>
    public int ObservationMinutes { get; set; }
    /// <summary>"discharge", "follow_up", "admit" or "surgery".</summary>
    public string Disposition { get; set; } = "discharge";
    public string FollowUpClinic { get; set; } = "";
    /// <summary>Medicines the patient takes home on discharge (collected from the outpatient pharmacy when there is one).</summary>
    public List<string> TakeHome { get; set; } = new();
    public List<IllnessComplication> Complications { get; set; } = new();
    public string Unlock { get; set; } = "";
    /// <summary>How an admitted patient is cared for on the ward. Null: one day, on the illness's own medicines.</summary>
    public WardStay? Ward { get; set; }
    /// <summary>The operation this illness needs, and where the patient goes afterwards.</summary>
    public SurgeryPlan? Surgery { get; set; }
    /// <summary>Planned surgery: patients come from GP referrals onto the waiting list, never to A&amp;E.</summary>
    public bool Elective { get; set; }
    public double ReferralsPerDay { get; set; }
    /// <summary>Where an admitted patient goes first: "ward", "hdu" or "icu".</summary>
    public string AdmitLevel { get; set; } = "ward";
    /// <summary>For illnesses normally sent home from A&amp;E: the chance the doctor still wants a clinic follow-up (FollowUpClinic).</summary>
    public double FollowUpChance { get; set; }
    /// <summary>Clinic that sees the patient after a ward stay, if any.</summary>
    public string WardFollowUpClinic { get; set; } = "";
    /// <summary>"Female" or "Male" when the illness affects only one sex (ectopic pregnancy); empty for anyone.</summary>
    public string Gender { get; set; } = "";
}

public sealed class SurgeryPlan
{
    public string Procedure { get; set; } = "";
    /// <summary>"home" (day case), "ward", "hdu" or "icu".</summary>
    public string PostOp { get; set; } = "ward";
}

/// <summary>An operation (Medical/procedures.json).</summary>
public sealed class ProcedureDefinition
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>"theatre" or "procedure_room".</summary>
    public string Room { get; set; } = "theatre";
    public int Minutes { get; set; } = 60;
    /// <summary>"general" or "local".</summary>
    public string Anaesthetic { get; set; } = "general";
    public double Tariff { get; set; }
    public double ComplicationRisk { get; set; }
    public List<string> Medicines { get; set; } = new();
    /// <summary>Who operates: general_surgery, orthopaedics, cardiology...</summary>
    public string SpecialityId { get; set; } = "general_surgery";
    /// <summary>Multiplies the expected ward stay afterwards (a stent shortens a heart attack stay).</summary>
    public double WardDaysFactor { get; set; } = 1;
    /// <summary>
    /// For emergency procedures in a dedicated room (cath lab, endoscopy): how long the patient can wait for it before
    /// being treated another way and admitted. 0 uses the cath lab setting.
    /// </summary>
    public int MaxWaitMinutes { get; set; }

    /// <summary>Done in a dedicated room the patient is taken straight to (no anaesthetic room or recovery).</summary>
    public bool IsDirect => Room is "cath_lab" or "endoscopy";
}

/// <summary>A test or treatment done in a specialist room during a clinic visit (Data/Specialities/investigations.json).</summary>
public sealed class InvestigationDefinition
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string RoomId { get; set; } = "";
    public int Minutes { get; set; } = 20;
    public double Tariff { get; set; }
    /// <summary>Results reviewed at a clinic follow-up afterwards.</summary>
    public bool FollowUp { get; set; } = true;
    /// <summary>Booked for a night in the room (sleep study) instead of done during the visit.</summary>
    public bool Overnight { get; set; }
    public string ResultText { get; set; } = "";
    /// <summary>Furniture tag the patient sits or lies on for the test (a chemo chair); empty to stand.</summary>
    public string PatientTag { get; set; } = "";
    /// <summary>Medicines used, from the test room's department stock (chemotherapy drugs).</summary>
    public List<string> Medicines { get; set; } = new();
}

/// <summary>A specialist outpatient clinic (Data/Outpatients/clinics.json).</summary>
public sealed class ClinicDefinition
{
    public string Id { get; set; } = "";
    /// <summary>"Female" or "Male" when only one sex is referred (Gynaecology); empty for anyone.</summary>
    public string Gender { get; set; } = "";
    /// <summary>Age range of the patients referred (the Children's Clinic sees 1 to 17); 0 for no limit.</summary>
    public int AgeMin { get; set; }
    public int AgeMax { get; set; }
    public string Name { get; set; } = "";
    /// <summary>The room type the clinic runs in.</summary>
    public string RoomId { get; set; } = "";
    public string SpecialityId { get; set; } = "";
    /// <summary>Who runs the clinic: doctor by default, or e.g. physiotherapist.</summary>
    public string RoleId { get; set; } = "doctor";
    /// <summary>Tests the clinician can send the patient for (outcome "investigate").</summary>
    public List<string> Investigations { get; set; } = new();
    public int NewMinutes { get; set; } = 30;
    public int FollowUpMinutes { get; set; } = 20;
    /// <summary>Typical gap before a follow-up appointment, in days.</summary>
    public int FollowUpDays { get; set; } = 14;
    public double GpReferralsPerDay { get; set; }
    public List<string> ReferralIllnesses { get; set; } = new();
    public List<string> Reasons { get; set; } = new();
    /// <summary>Outcome weights for a new patient: discharge, followUp, listForSurgery, refer.</summary>
    public Dictionary<string, double> Outcomes { get; set; } = new();
    public List<string> ReferTo { get; set; } = new();
}

/// <summary>Outpatient appointment tuning (Settings/outpatients.json).</summary>
public sealed class OutpatientSettings
{
    /// <summary>Clinic sessions as [startHour, startMinute, endHour, endMinute].</summary>
    public List<List<int>> Sessions { get; set; } = new() { new() { 9, 0, 12, 30 }, new() { 13, 30, 17, 0 } };
    public int HorizonDays { get; set; } = 21;
    public int ArriveEarlyMinutesMin { get; set; } = 10;
    public int ArriveEarlyMinutesMax { get; set; } = 30;
    public double DidNotAttendChance { get; set; } = 0.06;
    public double LateArrivalChance { get; set; } = 0.1;
    public int CheckInMinutes { get; set; } = 2;
    public double NewTariff { get; set; } = 160;
    public double FollowUpTariff { get; set; } = 95;
    public Dictionary<string, double> UrgencyMix { get; set; } = new() { ["routine"] = 0.7, ["urgent"] = 0.22, ["very_urgent"] = 0.08 };
    public Dictionary<string, double> TargetDays { get; set; } = new() { ["routine"] = 18, ["urgent"] = 7, ["very_urgent"] = 2 };
    public Dictionary<string, int> EarliestDays { get; set; } = new() { ["routine"] = 3, ["urgent"] = 1, ["very_urgent"] = 0 };
    public double FollowUpDischargeChance { get; set; } = 0.7;
    public int ClinicCloseHour { get; set; } = 17;
    public int ClinicCloseMinute { get; set; } = 45;
    public int LongWaitMinutes { get; set; } = 45;
    public int AeBookingMinutes { get; set; } = 4;
    public double WardFollowUpChance { get; set; } = 0.6;
}

/// <summary>Theatres, recovery, day surgery and critical care tuning (Settings/surgery.json).</summary>
public sealed class SurgerySettings
{
    /// <summary>How long a heart attack waits for the cath lab before getting clot-busting drugs instead.</summary>
    public int CathLabWaitMinutes { get; set; } = 90;
    public int AnaestheticMinutes { get; set; } = 12;
    public int TurnaroundMinutes { get; set; } = 20;
    public int RecoveryMinutesGeneral { get; set; } = 45;
    public int RecoveryMinutesLocal { get; set; } = 20;
    public int RecoveryObsEveryMinutes { get; set; } = 15;
    public int DischargeLoungeMinutes { get; set; } = 40;
    public int PreOpCheckMinutes { get; set; } = 8;
    public int ElectiveStartHour { get; set; } = 8;
    public int ElectiveLastStartHour { get; set; } = 16;
    public int CancelHour { get; set; } = 18;
    public int ArriveBeforeMinutes { get; set; } = 60;
    public double TheatreWaitTransferHours { get; set; } = 6;
    public double IcuBedDayTariff { get; set; } = 1800;
    public double HduBedDayTariff { get; set; } = 950;
    public double IcuObsEveryHours { get; set; } = 1;
    public double HduObsEveryHours { get; set; } = 2;
    public List<int> IcuReviewHours { get; set; } = new() { 9, 21 };
    public double StepDownFromIcuCondition { get; set; } = 60;
    public double StepDownFromHduCondition { get; set; } = 75;
    public double MinIcuHours { get; set; } = 18;
    public double MinHduHours { get; set; } = 10;
    public double EscalateToIcuBelowCondition { get; set; } = 25;
    public double IcuAdmitBelowCondition { get; set; } = 25;
    public double IcuConditionPerMinute { get; set; } = 0.06;
    public double HduConditionPerMinute { get; set; } = 0.045;
    public double WaitingListTargetDays { get; set; } = 18;
}

/// <summary>An illness's inpatient stay: typical length, the medicines given on the ward, and isolation.</summary>
public sealed class WardStay
{
    public double Days { get; set; } = 1;
    public List<string> Medicines { get; set; } = new();
    /// <summary>Infectious: goes in a side room when one is free.</summary>
    public bool Isolation { get; set; }
    /// <summary>Specialist ward department preferred for this illness (cardiology, orthopaedics); empty for general wards.</summary>
    public string Department { get; set; } = "";
    /// <summary>Daily physiotherapy on the ward speeds recovery.</summary>
    public bool Physio { get; set; }
    /// <summary>Another daily therapist instead of physio (a psychologist on the mental health ward): a role id.</summary>
    public string Therapy { get; set; } = "";
    /// <summary>The role that gives the daily therapy, or empty.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public string TherapyRole => Therapy != "" ? Therapy : Physio ? "physiotherapist" : "";
}

public sealed class DepartmentDefinition
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public int Stage { get; set; } = 1;
    public bool UnlockedAtStart { get; set; }
    public List<string> UnlockRequirements { get; set; } = new();
    /// <summary>Each inner list is satisfied by any one operational room from it.</summary>
    public List<List<string>> RequiredRooms { get; set; } = new();
    public List<string> OptionalRooms { get; set; } = new();
    public List<StaffRequirement> RequiredStaff { get; set; } = new();
    public List<string> Equipment { get; set; } = new();
    public double OperatingCostPerDay { get; set; }
    public List<string> PatientTypes { get; set; } = new();
    public List<string> Illnesses { get; set; } = new();
    public List<string> Treatments { get; set; } = new();
    public List<string> Dependencies { get; set; } = new();
    /// <summary>Configurable milestones; the department unlocks when all are met. Unlocking never builds anything.</summary>
    public List<UnlockMilestone> UnlockMilestones { get; set; } = new();
}

/// <summary>
/// One unlock condition. Types: departmentOperational (target), departmentUnlocked (target), patientsTreated,
/// arrivals, reputation, balance, staff, rooms, days (value).
/// </summary>
public sealed class UnlockMilestone
{
    public string Type { get; set; } = "";
    public string Target { get; set; } = "";
    public double Value { get; set; }
}

/// <summary>Tuning for shared facilities, cleanliness and the HR office (Settings/shared_facilities.json).</summary>
public sealed class SharedFacilitySettings
{
    public double StaffRoomRecoveryMultiplier { get; set; } = 1.3;
    public double StaffRoomMorale { get; set; } = 8.0;
    public double MakeshiftStaffRoomMorale { get; set; } = 4.0;
    public double NoStaffRoomMorale { get; set; } = -10.0;
    public double HrMoraleBonus { get; set; } = 5.0;
    public double HrPayRiseFraction { get; set; } = 0.67;
    public double HrResignChanceMultiplier { get; set; } = 0.5;
    public double HrSicknessMultiplier { get; set; } = 0.75;
    public double HrMissedBreakMultiplier { get; set; } = 0.5;
    public double HrFatigueMultiplier { get; set; } = 0.92;
    public double HrAtRiskMorale { get; set; } = 35.0;
    public int HrExtraCandidates { get; set; } = 2;
    public double HrCandidateSkillBonus { get; set; } = 0.05;
    public int FirstErrandMinutesMin { get; set; } = 30;
    public int FirstErrandMinutesMax { get; set; } = 110;
    public int NextErrandMinutesMin { get; set; } = 70;
    public int NextErrandMinutesMax { get; set; } = 160;
    public double ToiletShare { get; set; } = 0.55;
    public int ToiletMinutes { get; set; } = 4;
    public int CafeMinutes { get; set; } = 5;
    public int VendingMinutes { get; set; } = 1;
    public double CafeSpend { get; set; } = 4.5;
    public double VendingSpend { get; set; } = 2.0;
    public double ToiletSatisfaction { get; set; } = 1.0;
    public double NoToiletPenalty { get; set; } = 5.0;
    public double CafeSatisfaction { get; set; } = 3.0;
    public double VendingSatisfaction { get; set; } = 1.0;
    public double NoRefreshmentPenalty { get; set; } = 1.0;
    public double CleanlinessDecayPerMinute { get; set; } = 0.004;
    public double CleanlinessPerOccupantPerMinute { get; set; } = 0.012;
    public double ToiletUseDirt { get; set; } = 4.0;
    public double CafeUseDirt { get; set; } = 1.2;
    public double CleanBelow { get; set; } = 70.0;
    public int CleanMinutes { get; set; } = 10;
    public double UnusableBelow { get; set; } = 15.0;
    public double DirtyBelow { get; set; } = 50.0;
    public double DirtyPenaltyPerMinute { get; set; } = 0.03;
    public double CleanlinessReputationPerDay { get; set; } = 0.02;
}

/// <summary>A medicine the pharmacy stocks. One unit is one dose or one take-home pack.</summary>
public sealed class MedicineDefinition
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public double UnitCost { get; set; }
    /// <summary>Share of the usual stock levels kept (expensive, rarely used medicines keep fewer).</summary>
    public double StockFactor { get; set; } = 1;
}

/// <summary>Ward care and inpatient money (Settings/inpatient.json).</summary>
/// <summary>Data/Settings/mortuary.json.</summary>
/// <summary>Maternity tuning (Settings/maternity.json).</summary>
public sealed class MaternitySettings
{
    /// <summary>Women arriving in labour per day at reputation 50.</summary>
    public double BirthsPerDay { get; set; } = 4;
    public int AssessMinutes { get; set; } = 20;
    /// <summary>Chance the midwife finds labour has not really started yet: sent home to come back later.</summary>
    public double NotInLabourChance { get; set; } = 0.15;
    public double LabourHoursMin { get; set; } = 3;
    public double LabourHoursMax { get; set; } = 8;
    public int LabourCheckEveryMinutes { get; set; } = 60;
    public int LabourCheckMinutes { get; set; } = 10;
    public int DeliveryMinutes { get; set; } = 40;
    /// <summary>Chance per labour of a problem needing a caesarean (baby distressed, labour not progressing).</summary>
    public double CaesareanChance { get; set; } = 0.12;
    /// <summary>Time on the delivery bed after the birth before going up to the postnatal ward.</summary>
    public int AfterBirthMinutes { get; set; } = 60;
    /// <summary>Hours a woman can wait for a delivery room before she is transferred to another unit.</summary>
    public double DeliveryRoomWaitHours { get; set; } = 4;
    public double UnwellBabyChance { get; set; } = 0.08;
    public double UnwellBabyChanceCaesarean { get; set; } = 0.2;
    public double NicuDaysMin { get; set; } = 1;
    public double NicuDaysMax { get; set; } = 2.5;
    public double NicuObsEveryHours { get; set; } = 3;
    public int NicuObsMinutes { get; set; } = 10;
    public int NicuReviewMinutes { get; set; } = 15;
    public double BirthTariff { get; set; } = 2600;
    public double CaesareanBirthTariff { get; set; } = 1200;
    public double NicuDayTariff { get; set; } = 1800;
    /// <summary>Share of A&amp;E patients who are children once Paediatrics is open.</summary>
    public double ChildShare { get; set; } = 0.2;
}

public sealed class MortuarySettings
{
    public int PaperworkMinutes { get; set; } = 25;
    public int ReleaseMinutes { get; set; } = 15;
    public double ReleaseAfterHours { get; set; } = 18;
    public int CollectFromHour { get; set; } = 10;
    public int CollectToHour { get; set; } = 16;
    /// <summary>Paid to the hospital per release (bereavement services and certification).</summary>
    public double ReleaseFee { get; set; } = 180;
}

public sealed class InpatientSettings
{
    /// <summary>A bedside physiotherapy session, and how much it moves recovery on.</summary>
    public int PhysioMinutes { get; set; } = 30;
    public double PhysioRecoveryBoost { get; set; } = 10;
    public double ObsEveryHours { get; set; } = 4;
    public int ObsMinutes { get; set; } = 6;
    public double DoseEveryHours { get; set; } = 6;
    public int DoseMinutes { get; set; } = 4;
    public int WardRoundStartHour { get; set; } = 9;
    public int WardRoundEndHour { get; set; } = 13;
    public int WardRoundMinutes { get; set; } = 8;
    public int ReviewMinutes { get; set; } = 15;
    /// <summary>Below this condition the nurse calls a doctor to review the patient.</summary>
    public double EscalateBelowCondition { get; set; } = 35;
    public Dictionary<string, double> SeverityDays { get; set; } = new() { ["mild"] = 0.7, ["moderate"] = 1, ["severe"] = 1.4 };
    public double AdmissionTariff { get; set; } = 900;
    public double BedDayTariff { get; set; } = 420;
    public double BedWaitAlertHours { get; set; } = 4;
    public double BedWaitTransferHours { get; set; } = 12;
    public double BathroomEveryHoursMin { get; set; } = 4;
    public double BathroomEveryHoursMax { get; set; } = 8;
    public int ToiletMinutes { get; set; } = 6;
    public int ShowerMinutes { get; set; } = 14;
    public double NoBathroomSatisfactionPenalty { get; set; } = 2;
    /// <summary>Cost multiplier for a ward dose taken from the emergency cupboard before the Pharmacy opens.</summary>
    public double CupboardMarkup { get; set; } = 3;
}

/// <summary>Pharmacy stock and dispensing tuning (Settings/pharmacy.json).</summary>
public sealed class PharmacySettings
{
    /// <summary>Doses of each medicine A&amp;E keeps on the ward once the Pharmacy supplies it.</summary>
    public int WardTarget { get; set; } = 12;
    public int WardReorderLevel { get; set; } = 5;
    /// <summary>Units of each medicine the dispensary keeps, topped up by the wholesaler.</summary>
    public int StoreTarget { get; set; } = 80;
    public int WholesaleEveryHours { get; set; } = 6;
    /// <summary>Share of a treatment's cost that is consumables when its medicines come from pharmacy stock.</summary>
    public double TreatmentConsumablesShare { get; set; } = 0.4;
    public int DispenseMinutes { get; set; } = 12;
    public int PrescriptionMinutes { get; set; } = 4;
    public int PrescriptionGiveUpMinutes { get; set; } = 60;
    public double PrescriptionChargeChance { get; set; } = 0.1;
    public double PrescriptionCharge { get; set; } = 9.9;
    /// <summary>Cost multiplier for a take-home pack handed out by A&amp;E instead of the pharmacy.</summary>
    public double TakeHomePackMarkup { get; set; } = 2.0;
}
