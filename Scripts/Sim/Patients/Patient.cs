using System.Collections.Generic;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Sim.Patients;

public enum ArrivalSource { WalkIn, Ambulance, GpReferral, OutpatientAppointment, InpatientTransfer, SpecialistReferral }

public enum PatientOutcome { None, Recovered, Improved, FollowUpArranged, TransferredOut, LeftWithoutBeingSeen, Died }

public enum PatientState
{
    ToReception, QueueReception, ToDesk, CheckingIn,
    WaitingTriage, ToTriage, InTriage,
    AtAmbulanceBay, ToHandover, InHandover,
    WaitingTreatment, ToTreatmentSpace,
    // ---- on a treatment bed from here ...
    AwaitingAssessment, BeingAssessed,
    AwaitingDecision, Stabilising,
    ToBloodRoom, BloodDraw, ToImaging, Imaging, ReturningToBed, BedsideTest, AwaitingResults,
    AwaitingDiagnosis, AwaitingTreatment, BeingTreated, Observation,
    /// <summary>A&amp;E nurse booking an outpatient follow-up before the patient goes home.</summary>
    BookingFollowUp,
    /// <summary>Admitted, still on the A&amp;E bed until a ward bed is free.</summary>
    AwaitingBed,
    // ---- ... to here
    // ---- on the ward (InpatientSystem)
    ToWard, OnWard, WardTrip, ReturningToWardBed,
    // ---- surgery (SurgerySystem): emergency patients wait on their A&E bed, planned ones in Day Surgery
    AwaitingTheatre, ToAnaesthetic, Anaesthetic, ToTheatre, InTheatre, ToRecovery, InRecovery,
    ElectiveArriving, ElectiveWaiting, ElectiveCheck, ToProcedure, InProcedure, ToDischargeLounge, InDischargeLounge,
    // ---- outpatient appointments (OutpatientSystem)
    OpArriving, OpQueue, OpCheckingIn, OpToWaiting, OpWaiting, OpToClinic, OpConsulting, OpToTest, OpTest, OpToSleepStudy, OpSleepStudy,
    // ---- maternity (MaternitySystem): a woman in labour, then her baby
    MatArriving, MatAssessment, MatWaitingRoom, ToDeliveryRoom, InLabour, AfterBirth,
    BabyWithMum, BabyToNicu, BabyInNicu, BabyToMum,
    Leaving, Deceased, BeingRemoved
}

public sealed class HistoryEntry
{
    public long Time { get; set; }
    public string Text { get; set; } = "";
}

public sealed class TestResult
{
    public string TestId { get; set; } = "";
    /// <summary>The result as the doctor read it (which, rarely, is not what the test actually showed).</summary>
    public bool Positive { get; set; }
    public long Time { get; set; }
}

public sealed class DifferentialEntry
{
    public string IllnessId { get; set; } = "";
    /// <summary>0 to 1.</summary>
    public double Confidence { get; set; }
}

public sealed class Patient : Agent
{
    public int Age { get; set; }
    public string Gender { get; set; } = "";
    public ArrivalSource ArrivalSource { get; set; }
    public PatientState State { get; set; }
    public long StateSince { get; set; }
    public string DepartmentId { get; set; } = "ae";

    // ---- hidden truth: staff and the player never see these until the patient has left
    public string IllnessId { get; set; } = "";
    /// <summary>"mild", "moderate" or "severe".</summary>
    public string Severity { get; set; } = "mild";
    /// <summary>Every symptom and finding the patient really has.</summary>
    public List<string> TrueSymptoms { get; set; } = new();

    // ---- what the hospital knows
    /// <summary>0 (dead) to 100 (well). Falls while the illness is untreated.</summary>
    public double Condition { get; set; } = 80;
    public List<string> KnownSymptoms { get; set; } = new();
    /// <summary>Symptoms and findings that were checked for and found absent.</summary>
    public List<string> KnownAbsent { get; set; } = new();
    public bool ObsDone { get; set; }
    public bool Examined { get; set; }
    public List<TestResult> TestResults { get; set; } = new();
    public List<string> UnavailableTests { get; set; } = new();
    public List<DifferentialEntry> Differential { get; set; } = new();
    public string DiagnosisIllnessId { get; set; } = "";
    public double DiagnosisConfidence { get; set; }
    /// <summary>Diagnoses already tried whose treatment did not work.</summary>
    public List<string> FailedDiagnoses { get; set; } = new();
    public int ReassessCount { get; set; }

    public int TriageCategory { get; set; }
    public int AssignedDoctorId { get; set; }
    public int AssignedNurseId { get; set; }

    // ---- care in progress
    public string PendingTestId { get; set; } = "";
    public bool StabilisingTried { get; set; }
    public bool Stabilised { get; set; }
    public List<string> PendingTreatments { get; set; } = new();
    public List<string> CompletedTreatments { get; set; } = new();
    public List<string> FailedTreatments { get; set; } = new();
    public List<string> RetriedTreatments { get; set; } = new();
    /// <summary>True once the right treatment has worked: the illness stops getting worse.</summary>
    public bool Responding { get; set; }
    public long CareStartedAt { get; set; }
    public double ConditionAfterTreatment { get; set; }
    public long ObservationEndsAt { get; set; }
    public bool NeedsRestream { get; set; }
    /// <summary>Player override: commit to the leading diagnosis now.</summary>
    public bool ForceDiagnose { get; set; }
    /// <summary>Player override: order this test next.</summary>
    public string ForcedTestId { get; set; } = "";

    // ---- places and reservations
    public int RoomId { get; set; }
    /// <summary>Seat, desk position, trolley or chair currently reserved.</summary>
    public int FurnitureId { get; set; }
    /// <summary>Treatment bed, kept while the patient is away having tests.</summary>
    public int TreatmentFurnitureId { get; set; }
    public int TaskId { get; set; }
    public bool Standing { get; set; }
    /// <summary>Porter carrying this patient on a stretcher, or 0.</summary>
    public int CarriedById { get; set; }

    // ---- timings and results
    public long ArrivedAt { get; set; }
    public long RegisteredAt { get; set; }
    public long TriagedAt { get; set; }
    public long TreatmentStartedAt { get; set; }
    public long DiedAt { get; set; }
    /// <summary>When the patient left A&amp;E (the 4-hour clock stops); 0 while still there or never in A&amp;E.</summary>
    public long AeLeftAt { get; set; }
    public bool IsBounceBack { get; set; }
    public double Satisfaction { get; set; } = 75;
    /// <summary>Running adjustment to satisfaction from the visit itself: toilets, café, cleanliness, tired staff.</summary>
    public double SatisfactionAdjust { get; set; }

    // ---- errands while waiting (toilet, café, vending machine)
    /// <summary>"toilet", "cafe" or "vending" while away from their seat; empty otherwise.</summary>
    public string Errand { get; set; } = "";
    public int ErrandFurnitureId { get; set; }
    /// <summary>When the errand ends; 0 while still walking there.</summary>
    public long ErrandUntil { get; set; }
    public long NextErrandAt { get; set; }

    // ---- take-home prescription (outpatient pharmacy)
    public List<string> Prescription { get; set; } = new();
    /// <summary>0 none or done, 1 heading to the pharmacy, 2 waiting, 3 at the counter, 4 being served.</summary>
    public int PrescriptionStage { get; set; }
    public long PrescriptionSince { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public bool OnErrand => Errand != "";

    // ---- inpatient stay (InpatientSystem)
    /// <summary>True once the A&amp;E attendance has been paid for (at admission), so discharge does not pay it again.</summary>
    public bool AttendanceCharged { get; set; }
    /// <summary>Ward bed reserved while the patient waits in A&amp;E or is on the way up.</summary>
    public int WardBedId { get; set; }
    public long BedRequestedAt { get; set; }
    public bool BedWaitAlerted { get; set; }
    public long AdmittedAt { get; set; }
    /// <summary>0 to 100: ready for discharge at 100, confirmed on the next ward round.</summary>
    public double RecoveryProgress { get; set; }
    public double WardDaysNeeded { get; set; }
    public long LastObsAt { get; set; }
    public long LastDoseAt { get; set; }
    public int LastWardRoundDay { get; set; } = -1;
    public long LastWardRoundAt { get; set; }
    public int DosesGiven { get; set; }
    public int DosesMissed { get; set; }
    public bool NeedsReview { get; set; }
    public long NextBathroomAt { get; set; }
    public int WardTripFurnitureId { get; set; }
    public long WardTripUntil { get; set; }
    /// <summary>"ward", "hdu" or "icu" once admitted; RequestedLevel differs while waiting to move.</summary>
    public string CareLevel { get; set; } = "";
    public string RequestedLevel { get; set; } = "";
    public double IcuMinutes { get; set; }
    public double HduMinutes { get; set; }
    /// <summary>Minutes spent at the current care level (ICU, HDU or ward) since the last move.</summary>
    public double LevelMinutes { get; set; }
    /// <summary>Outpatient appointment this visit is for (0 for everyone else).</summary>
    public int AppointmentId { get; set; }
    /// <summary>Clinic an A&amp;E nurse is booking a follow-up with.</summary>
    public string BookingClinicId { get; set; } = "";
    /// <summary>Clinic test the patient is having (InvestigationDefinition id).</summary>
    public string InvestigationId { get; set; } = "";
    /// <summary>Clinic that ordered the test, for the results follow-up.</summary>
    public string InvestigationClinicId { get; set; } = "";
    public long SleepUntil { get; set; }
    /// <summary>Mortuary storage unit a covered stretcher is being taken to (0: off site).</summary>
    public int MortuaryFridgeId { get; set; }
    public int PhysioSessions { get; set; }
    public int LastPhysioDay { get; set; }

    // ---- maternity
    /// <summary>A baby's mother (0 for everyone else).</summary>
    public int MotherId { get; set; }
    /// <summary>A mother's baby, once born.</summary>
    public int BabyId { get; set; }
    public long LabourEndsAt { get; set; }
    public long LastLabourCheckAt { get; set; }
    /// <summary>A problem was found in labour: a caesarean is needed.</summary>
    public bool NeedsCaesarean { get; set; }
    public long BornAt { get; set; }
    public long NicuUntil { get; set; }
    public long LastNicuObsAt { get; set; }
    public int LastNicuReviewDay { get; set; } = -1;
    [System.Text.Json.Serialization.JsonIgnore] public bool IsBaby => MotherId != 0 || (Age == 0 && BornAt != 0);

    // ---- surgery (SurgerySystem)
    public string ProcedureId { get; set; } = "";
    public bool Elective { get; set; }
    public long TheatreRequestedAt { get; set; }
    /// <summary>The theatre or procedure room this patient's operation is in, once their turn has come.</summary>
    public int TheatreRoomId { get; set; }
    /// <summary>The recovery trolley, discharge recliner or seat they move to next.</summary>
    public int NextFurnitureId { get; set; }
    public long RecoveryUntil { get; set; }
    public long LastRecoveryObsAt { get; set; }
    public bool PreOpChecked { get; set; }
    public bool Operated { get; set; }
    /// <summary>Planned patients: when they are booked to arrive.</summary>
    public long BookedFor { get; set; }
    public PatientOutcome Outcome { get; set; }
    public List<HistoryEntry> History { get; set; } = new();
}

/// <summary>Summary kept after a patient has left. This is where the true illness is finally revealed.</summary>
public sealed class PatientRecord
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int Age { get; set; }
    public string Illness { get; set; } = "";
    public string Severity { get; set; } = "";
    public string Diagnosis { get; set; } = "";
    public bool DiagnosisCorrect { get; set; }
    public int TriageCategory { get; set; }
    public PatientOutcome Outcome { get; set; }
    public long ArrivedAt { get; set; }
    public long LeftAt { get; set; }
    public int WaitMinutes { get; set; }
    public double Satisfaction { get; set; }
    public List<HistoryEntry> History { get; set; } = new();
}

public enum LabOrderState { Queued, Processing, Done }

public sealed class LabOrder
{
    public int Id { get; set; }
    public int PatientId { get; set; }
    public string TestId { get; set; } = "";
    public LabOrderState State { get; set; }
    public long CreatedAt { get; set; }
    /// <summary>The scientist or radiologist who processed or reported it.</summary>
    public int ReaderId { get; set; }
}

/// <summary>A follow-up the doctor asked for. Stored now so the outpatient system (Phase 9) can book them.</summary>
public sealed class FollowUpRequest
{
    public string PatientName { get; set; } = "";
    public string IllnessId { get; set; } = "";
    public string ClinicId { get; set; } = "";
    public long RequestedAt { get; set; }
}

/// <summary>A patient discharged on a wrong diagnosis who will come back sicker.</summary>
public sealed class ScheduledReturn
{
    public long DueAt { get; set; }
    public string Name { get; set; } = "";
    public int Age { get; set; }
    public string Gender { get; set; } = "";
    public string IllnessId { get; set; } = "";
    public string Severity { get; set; } = "";
    public double Condition { get; set; }
    public string WrongDiagnosis { get; set; } = "";
}

/// <summary>The player's clinical policy for a department.</summary>
public sealed class MedicalPolicy
{
    /// <summary>How sure a doctor must be before committing to a diagnosis, 0 to 1.</summary>
    public double CertaintyThreshold { get; set; } = 0.8;
    public bool AllowTransfers { get; set; } = true;
    public List<string> DisallowedTests { get; set; } = new();
}
