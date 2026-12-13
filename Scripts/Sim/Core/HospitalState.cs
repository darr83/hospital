using System.Collections.Generic;
using BlueprintHospital.Sim.Finance;
using BlueprintHospital.Sim.Patients;
using BlueprintHospital.Sim.Staff;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Sim.Core;

/// <summary>
/// Everything that changes during play. This object is the save file: anything not reachable from here
/// is either static data (GameDatabase) or derived and rebuilt on load (grid, indexes).
/// </summary>
public sealed class HospitalState
{
    public int SaveVersion { get; set; } = Save.SaveManager.CurrentVersion;
    public string HospitalName { get; set; } = "Blueprint Hospital";
    public long TimeSeconds { get; set; }
    public ulong RngState { get; set; }
    public int NextId { get; set; } = 1;

    /// <summary>Concrete slabs. Rooms stand on them; a slab can be laid ahead of the rooms.</summary>
    public List<Foundation> Foundations { get; set; } = new();
    public List<Room> Rooms { get; set; } = new();
    public List<Door> Doors { get; set; } = new();
    public List<FurnitureInstance> Furniture { get; set; } = new();
    public List<StaffMember> Staff { get; set; } = new();
    public List<StaffCandidate> Candidates { get; set; } = new();
    public List<Patient> Patients { get; set; } = new();
    public List<PatientRecord> PatientRecords { get; set; } = new();
    public List<WorkTask> Tasks { get; set; } = new();
    public List<LabOrder> LabOrders { get; set; } = new();
    public List<FollowUpRequest> FollowUps { get; set; } = new();
    public List<ScheduledReturn> ScheduledReturns { get; set; } = new();
    public Dictionary<string, MedicalPolicy> Policies { get; set; } = new();
    public List<string> UnlockedDepartments { get; set; } = new();
    public FinanceState Finance { get; set; } = new();
    public Pharmacy.PharmacyState Pharmacy { get; set; } = new();
    public BlueprintHospital.Sim.Surgery.SurgeryState Surgery { get; set; } = new();
    public BlueprintHospital.Sim.Outpatients.OutpatientState Outpatients { get; set; } = new();
    public BlueprintHospital.Sim.Mortuary.MortuaryState Mortuary { get; set; } = new();
    public double Reputation { get; set; } = 50;
    public BlueprintHospital.Sim.Management.ContractState Contract { get; set; } = new();
    public BlueprintHospital.Sim.Staff.HrState Hr { get; set; } = new();
    public HospitalStats Stats { get; set; } = new();

    public int AllocateId() => NextId++;
}

public sealed class HospitalStats
{
    public int AgencyShifts { get; set; }
    public int Leavers { get; set; }
    public int Arrivals { get; set; }
    public int Treated { get; set; }
    public int LeftWithoutBeingSeen { get; set; }
    public int TransferredOut { get; set; }
    public int FollowUpsRequested { get; set; }
    public int Deaths { get; set; }
    public int BounceBacks { get; set; }
    public int Complaints { get; set; }
    public int Reassessments { get; set; }
    public int DiagnosesMade { get; set; }
    public int DiagnosesCorrect { get; set; }
    public long TotalWaitMinutes { get; set; }
    public int WaitSamples { get; set; }
    public int ArrivalsToday { get; set; }
    public int TreatedToday { get; set; }
    public int SickDays { get; set; }
    public int Scans { get; set; }
    public int ScansUnreported { get; set; }
    public int Prescriptions { get; set; }
    public int MedicineShortages { get; set; }
    public int Admissions { get; set; }
    public int InpatientDischarges { get; set; }
    public double BedDays { get; set; }
    public int BedWaitBreaches { get; set; }
    public int TransfersNoBed { get; set; }
    public double LongestBedWaitMinutes { get; set; }
    public int DosesGiven { get; set; }
    public int DosesMissed { get; set; }
    public int WardRounds { get; set; }
    public int WardRediagnoses { get; set; }
    public int WardDeaths { get; set; }
    public int TheatreRequests { get; set; }
    public int TheatreTransfers { get; set; }
    public int Operations { get; set; }
    public int ElectiveOperations { get; set; }
    public int EmergencyOperations { get; set; }
    public int Complications { get; set; }
    public int NegativeOperations { get; set; }
    public int DayCases { get; set; }
    public int Referrals { get; set; }
    public int Cancellations { get; set; }
    public int OpReferrals { get; set; }
    public int OpBooked { get; set; }
    public int OpAttended { get; set; }
    public int OpDidNotAttend { get; set; }
    public int OpNewSeen { get; set; }
    public int OpFollowUpsSeen { get; set; }
    public int OpDischarged { get; set; }
    public int OpFollowUpsBooked { get; set; }
    public int OpListedForSurgery { get; set; }
    public int OpOnwardReferrals { get; set; }
    public int OpCancelledByHospital { get; set; }
    public int OpAeBookings { get; set; }
    public int OpWardBookings { get; set; }
    public int OpTests { get; set; }
    public int PciProcedures { get; set; }
    public int PciMissed { get; set; }
    public int EmergencyEndoscopies { get; set; }
    public int EndoscopyMissed { get; set; }
    public int PhysioSessions { get; set; }
    public int TherapySessions { get; set; }
    // ---- maternity, NICU and children
    public int LabourArrivals { get; set; }
    public int NotInLabour { get; set; }
    public int Births { get; set; }
    public int Caesareans { get; set; }
    public int LabourTransfers { get; set; }
    public int NicuAdmissions { get; set; }
    public int NicuDischarges { get; set; }
    public int NicuTransfers { get; set; }
    public int ChildAttendances { get; set; }
    public int MortuaryAdmissions { get; set; }
    public int MortuaryReleases { get; set; }
    public int MortuaryFullDiversions { get; set; }
    public long OpClinicWaitMinutes { get; set; }
    public int OpClinicWaitSamples { get; set; }
    public double OpReferralWaitDays { get; set; }
    public int OpReferralWaitSamples { get; set; }

    public double AverageWaitMinutes => WaitSamples == 0 ? 0 : (double)TotalWaitMinutes / WaitSamples;
}
