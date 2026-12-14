using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace BlueprintHospital.Sim.Data;

/// <summary>Where definition files come from. Godot reads res://Data, tests read the folder on disk.</summary>
public interface IDataSource
{
    /// <summary>Returns (file name, JSON text) for every .json file in a folder under Data/.</summary>
    IEnumerable<(string Name, string Text)> ReadJsonFiles(string folder);
}

public sealed class DataValidationException : Exception
{
    public IReadOnlyList<string> Problems { get; }
    public DataValidationException(IReadOnlyList<string> problems)
        : base("Game data is invalid:\n - " + string.Join("\n - ", problems)) => Problems = problems;
}

/// <summary>All static game content, loaded once and cross-checked so a typo in a data file fails loudly at startup.</summary>
public sealed class GameDatabase
{
    public GameSettings Settings { get; private set; } = new();
    public NameLists Names { get; private set; } = new();
    public StaffingSettings Staffing { get; private set; } = new();
    public SharedFacilitySettings SharedFacilities { get; private set; } = new();
    public PharmacySettings Pharmacy { get; private set; } = new();
    public InpatientSettings Inpatient { get; private set; } = new();
    public SurgerySettings Surgery { get; private set; } = new();
    public Dictionary<string, ProcedureDefinition> Procedures { get; } = new();
    public OutpatientSettings Outpatients { get; private set; } = new();
    public MortuarySettings Mortuary { get; private set; } = new();
    public MaternitySettings Maternity { get; private set; } = new();
    public Management.ContractSettings Contract { get; private set; } = new();
    public Staff.HrSettings Hr { get; private set; } = new();
    public Dictionary<string, ClinicDefinition> Clinics { get; } = new();
    public Dictionary<string, InvestigationDefinition> Investigations { get; } = new();
    public Dictionary<string, QualityLevelDefinition> Quality { get; } = new();
    public List<QualityLevelDefinition> QualityOrdered { get; } = new();
    public Dictionary<string, FurnitureDefinition> Furniture { get; } = new();
    public Dictionary<string, RoomDefinition> Rooms { get; } = new();
    public Dictionary<string, StaffRoleDefinition> Roles { get; } = new();
    public Dictionary<string, SpecialityDefinition> Specialities { get; } = new();
    public Dictionary<string, SymptomDefinition> Symptoms { get; } = new();
    public Dictionary<string, TestDefinition> Tests { get; } = new();
    public Dictionary<string, TreatmentDefinition> Treatments { get; } = new();
    public Dictionary<string, IllnessDefinition> Illnesses { get; } = new();
    public Dictionary<string, DepartmentDefinition> Departments { get; } = new();
    public Dictionary<string, MedicineDefinition> Medicines { get; } = new();

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static GameDatabase Load(IDataSource source)
    {
        var db = new GameDatabase();
        var problems = new List<string>();

        db.Settings = LoadSingle<GameSettings>(source, "Settings", "game_settings.json", problems) ?? new GameSettings();
        db.Names = LoadSingle<NameLists>(source, "Settings", "names.json", problems) ?? new NameLists();
        db.Staffing = LoadSingle<StaffingSettings>(source, "Settings", "staffing.json", problems) ?? new StaffingSettings();
        db.Pharmacy = LoadSingle<PharmacySettings>(source, "Settings", "pharmacy.json", problems) ?? new PharmacySettings();
        db.Inpatient = LoadSingle<InpatientSettings>(source, "Settings", "inpatient.json", problems) ?? new InpatientSettings();
        db.Surgery = LoadSingle<SurgerySettings>(source, "Settings", "surgery.json", problems) ?? new SurgerySettings();
        db.Outpatients = LoadSingle<OutpatientSettings>(source, "Settings", "outpatients.json", problems) ?? new OutpatientSettings();
        db.Mortuary = LoadSingle<MortuarySettings>(source, "Settings", "mortuary.json", problems) ?? new MortuarySettings();
        db.Contract = LoadSingle<Management.ContractSettings>(source, "Settings", "contract.json", problems) ?? new Management.ContractSettings();
        db.Hr = LoadSingle<Staff.HrSettings>(source, "Settings", "hr.json", problems) ?? new Staff.HrSettings();
        db.Maternity = LoadSingle<MaternitySettings>(source, "Settings", "maternity.json", problems) ?? new MaternitySettings();
        db.SharedFacilities = LoadSingle<SharedFacilitySettings>(source, "Settings", "shared_facilities.json", problems) ?? new SharedFacilitySettings();
        foreach (var q in LoadSingle<List<QualityLevelDefinition>>(source, "Settings", "quality_levels.json", problems) ?? new())
        {
            db.Quality[q.Id] = q;
            db.QualityOrdered.Add(q);
        }

        LoadFolder(source, "Furniture", db.Furniture, d => d.Id, problems);
        LoadFolder(source, "Rooms", db.Rooms, d => d.Id, problems);
        LoadFile(source, "Medical", "symptoms.json", db.Symptoms, d => d.Id, problems);
        LoadFile(source, "Medical", "tests.json", db.Tests, d => d.Id, problems);
        LoadFile(source, "Medical", "treatments.json", db.Treatments, d => d.Id, problems);
        LoadFile(source, "Medical", "illnesses.json", db.Illnesses, d => d.Id, problems);
        LoadFile(source, "Medical", "medicines.json", db.Medicines, d => d.Id, problems);
        LoadFile(source, "Medical", "procedures.json", db.Procedures, d => d.Id, problems);
        LoadFolder(source, "Departments", db.Departments, d => d.Id, problems);
        LoadFolder(source, "Outpatients", db.Clinics, d => d.Id, problems);
        LoadFolder(source, "Specialities", db.Investigations, d => d.Id, problems);

        foreach (var (name, text) in source.ReadJsonFiles("Staff"))
        {
            try
            {
                if (name.StartsWith("special", StringComparison.OrdinalIgnoreCase))
                    foreach (var s in JsonSerializer.Deserialize<List<SpecialityDefinition>>(text, JsonOptions) ?? new()) db.Specialities[s.Id] = s;
                else
                    foreach (var r in JsonSerializer.Deserialize<List<StaffRoleDefinition>>(text, JsonOptions) ?? new()) db.Roles[r.Id] = r;
            }
            catch (JsonException e) { problems.Add($"Staff/{name}: {e.Message}"); }
        }

        db.Validate(problems);
        if (problems.Count > 0) throw new DataValidationException(problems);
        return db;
    }

    private static T? LoadSingle<T>(IDataSource source, string folder, string file, List<string> problems) where T : class
    {
        foreach (var (name, text) in source.ReadJsonFiles(folder))
        {
            if (!string.Equals(name, file, StringComparison.OrdinalIgnoreCase)) continue;
            try { return JsonSerializer.Deserialize<T>(text, JsonOptions); }
            catch (JsonException e) { problems.Add($"{folder}/{file}: {e.Message}"); return null; }
        }
        problems.Add($"Missing data file {folder}/{file}");
        return null;
    }

    private static void LoadFile<T>(IDataSource source, string folder, string file, Dictionary<string, T> target, Func<T, string> id, List<string> problems)
    {
        var list = LoadSingle<List<T>>(source, folder, file, problems);
        if (list == null) return;
        foreach (var def in list)
        {
            string key = id(def);
            if (string.IsNullOrWhiteSpace(key)) { problems.Add($"{folder}/{file}: entry with no id"); continue; }
            if (!target.TryAdd(key, def)) problems.Add($"{folder}/{file}: duplicate id '{key}'");
        }
    }

    private static void LoadFolder<T>(IDataSource source, string folder, Dictionary<string, T> target, Func<T, string> id, List<string> problems)
    {
        foreach (var (name, text) in source.ReadJsonFiles(folder))
        {
            try
            {
                foreach (var def in JsonSerializer.Deserialize<List<T>>(text, JsonOptions) ?? new())
                {
                    string key = id(def);
                    if (string.IsNullOrWhiteSpace(key)) { problems.Add($"{folder}/{name}: entry with no id"); continue; }
                    if (!target.TryAdd(key, def)) problems.Add($"{folder}/{name}: duplicate id '{key}'");
                }
            }
            catch (JsonException e) { problems.Add($"{folder}/{name}: {e.Message}"); }
        }
    }

    private void Validate(List<string> problems)
    {
        if (QualityOrdered.Count == 0) problems.Add("No quality levels defined");
        if (Settings.HourCurve.Count != 24) problems.Add("game_settings.hourCurve must have 24 entries");
        if (Settings.TariffByCategory.Count != 5) problems.Add("game_settings.tariffByCategory must have 5 entries");
        if (Settings.WaitTargetMinutes.Count != 5) problems.Add("game_settings.waitTargetMinutes must have 5 entries");
        if (Staffing.Shifts.Count == 0) problems.Add("staffing.json needs at least one shift");
        foreach (var sh in Staffing.Shifts)
            if (sh.Hours <= 0 || sh.Hours > 24 || sh.StartHour < 0 || sh.StartHour > 23) problems.Add($"shift {sh.Id}: bad start or length");
        if (Names.FirstNames.Count == 0 || Names.LastNames.Count == 0) problems.Add("names.json needs first and last names");

        var allTags = new HashSet<string>(Furniture.Values.SelectMany(f => f.Tags));
        foreach (var f in Furniture.Values)
        {
            if (f.Width < 1 || f.Height < 1) problems.Add($"Furniture '{f.Id}': footprint must be at least 1x1");
            foreach (var r in f.AllowedRooms)
                if (!Rooms.ContainsKey(r)) problems.Add($"Furniture '{f.Id}': unknown room '{r}'");
        }

        foreach (var r in Rooms.Values)
        {
            if (r.Kind != "room" && r.Kind != "corridor" && r.Kind != "outdoor") problems.Add($"Room '{r.Id}': unknown kind '{r.Kind}'");
            if (r.DepartmentId != "" && !Departments.ContainsKey(r.DepartmentId)) problems.Add($"Room '{r.Id}': unknown department '{r.DepartmentId}'");
            foreach (var req in r.RequiredFurniture)
                if (!allTags.Contains(req.Tag)) problems.Add($"Room '{r.Id}': no furniture provides tag '{req.Tag}'");
            foreach (var t in r.FurnishTemplate)
            {
                if (!Furniture.ContainsKey(t.FurnitureId)) problems.Add($"Room '{r.Id}': template uses unknown furniture '{t.FurnitureId}'");
                foreach (var c in t.Companions)
                {
                    if (!Furniture.ContainsKey(c.FurnitureId)) problems.Add($"Room '{r.Id}': bay companion uses unknown furniture '{c.FurnitureId}'");
                    if (c.Slot is not ("head_left" or "head_right" or "foot_left" or "foot_right")) problems.Add($"Room '{r.Id}': unknown bay slot '{c.Slot}'");
                }
            }
            if (r.CapacityTag != "" && !allTags.Contains(r.CapacityTag)) problems.Add($"Room '{r.Id}': no furniture provides capacity tag '{r.CapacityTag}'");
            foreach (var req in r.StationedStaff.Concat(r.PoolStaff)) ValidateStaffRequirement($"Room '{r.Id}'", req, problems);
        }

        foreach (var role in Roles.Values)
        {
            if (role.Grades.Count == 0) problems.Add($"Role '{role.Id}': needs at least one grade");
            foreach (var d in role.Departments)
                if (d != "*" && !Departments.ContainsKey(d)) problems.Add($"Role '{role.Id}': unknown department '{d}'");
        }
        foreach (var s in Specialities.Values)
            foreach (var d in s.Departments)
                if (!Departments.ContainsKey(d)) problems.Add($"Speciality '{s.Id}': unknown department '{d}'");

        ValidateMedical(allTags, problems);

        foreach (var d in Departments.Values)
        {
            foreach (var group in d.RequiredRooms)
                foreach (var r in group)
                    if (!Rooms.ContainsKey(r)) problems.Add($"Department '{d.Id}': unknown required room '{r}'");
            foreach (var r in d.OptionalRooms)
                if (!Rooms.ContainsKey(r)) problems.Add($"Department '{d.Id}': unknown optional room '{r}'");
            foreach (var i in d.Illnesses)
                if (!Illnesses.ContainsKey(i)) problems.Add($"Department '{d.Id}': unknown illness '{i}'");
            foreach (var req in d.RequiredStaff) ValidateStaffRequirement($"Department '{d.Id}'", req, problems);
        }
    }

    private static readonly string[] Severities = { "mild", "moderate", "severe" };

    private void ValidateMedical(HashSet<string> furnitureTags, List<string> problems)
    {
        const string file = "Medical/";
        var roomFunctions = new HashSet<string>(Rooms.Values.Select(r => r.Function)) { "bedside", "triage" };

        foreach (var s in Symptoms.Values)
            if (s.Kind != "reported" && s.Kind != "obs" && s.Kind != "finding")
                problems.Add($"{file}symptoms.json '{s.Id}': kind must be reported, obs or finding");

        foreach (var t in Tests.Values)
        {
            if (t.Steps.Count == 0) problems.Add($"{file}tests.json '{t.Id}': needs at least one step");
            if (t.DefaultPositive < 0 || t.DefaultPositive > 1) problems.Add($"{file}tests.json '{t.Id}': defaultPositive must be 0 to 1");
            // A test for a department that does not exist yet is future content: its rooms and kit are not checked.
            if (!Departments.ContainsKey(t.Unlock) || !Rooms.Values.Any(r => r.DepartmentId == t.Unlock)) continue;
            foreach (var step in t.Steps)
            {
                if (!roomFunctions.Contains(step.Room)) problems.Add($"{file}tests.json '{t.Id}': unknown room '{step.Room}'");
                foreach (var role in step.Staff)
                    if (!Roles.ContainsKey(role)) problems.Add($"{file}tests.json '{t.Id}': unknown staff role '{role}'");
                foreach (var e in step.Equipment)
                    if (!furnitureTags.Contains(e)) problems.Add($"{file}tests.json '{t.Id}': unknown equipment '{e}'");
            }
        }

        foreach (var t in Treatments.Values)
        {
            if (t.Staff.Count == 0) problems.Add($"{file}treatments.json '{t.Id}': needs at least one member of staff");
            foreach (var st in t.Staff)
            {
                if (!Roles.TryGetValue(st.Role, out var role)) problems.Add($"{file}treatments.json '{t.Id}': unknown staff role '{st.Role}'");
                else if (st.MinGrade != "" && !role.Grades.Any(g => g.Id == st.MinGrade))
                    problems.Add($"{file}treatments.json '{t.Id}': role '{st.Role}' has no grade '{st.MinGrade}'");
            }
            foreach (var e in t.Equipment)
                if (!furnitureTags.Contains(e)) problems.Add($"{file}treatments.json '{t.Id}': unknown equipment '{e}'");
            foreach (var m in t.Medicines)
                if (!Medicines.ContainsKey(m)) problems.Add($"{file}treatments.json '{t.Id}': unknown medicine '{m}'");
            if (t.TargetCondition < 0 || t.TargetCondition > 100) problems.Add($"{file}treatments.json '{t.Id}': targetCondition must be 0 to 100");
        }

        foreach (var pr in Procedures.Values)
        {
            if (pr.Room is not ("theatre" or "procedure_room" or "cath_lab" or "endoscopy")) problems.Add($"{file}procedures.json '{pr.Id}': unknown room '{pr.Room}'");
            foreach (var m in pr.Medicines)
                if (!Medicines.ContainsKey(m)) problems.Add($"{file}procedures.json '{pr.Id}': unknown medicine '{m}'");
        }

        foreach (var inv in Investigations.Values)
        {
            if (!Rooms.ContainsKey(inv.RoomId)) problems.Add($"Specialities/investigations.json '{inv.Id}': unknown room '{inv.RoomId}'");
            foreach (var m in inv.Medicines)
                if (!Medicines.ContainsKey(m)) problems.Add($"Specialities/investigations.json '{inv.Id}': unknown medicine '{m}'");
        }
        foreach (var c in Clinics.Values)
        {
            string where = $"Outpatients/clinics.json '{c.Id}'";
            if (!Rooms.ContainsKey(c.RoomId)) problems.Add($"{where}: unknown room '{c.RoomId}'");
            if (c.SpecialityId != "" && !Specialities.ContainsKey(c.SpecialityId)) problems.Add($"{where}: unknown speciality '{c.SpecialityId}'");
            foreach (var ill in c.ReferralIllnesses)
                if (!Illnesses.ContainsKey(ill)) problems.Add($"{where}: unknown illness '{ill}'");
            foreach (var r in c.ReferTo)
                if (!Clinics.ContainsKey(r)) problems.Add($"{where}: unknown clinic '{r}'");
            foreach (var o in c.Outcomes.Keys)
                if (o is not ("discharge" or "followUp" or "listForSurgery" or "refer" or "investigate")) problems.Add($"{where}: unknown outcome '{o}'");
            foreach (var inv in c.Investigations)
                if (!Investigations.ContainsKey(inv)) problems.Add($"{where}: unknown investigation '{inv}'");
            if (!Roles.ContainsKey(c.RoleId)) problems.Add($"{where}: unknown role '{c.RoleId}'");
            if (c.ReferralIllnesses.Count == 0 && c.GpReferralsPerDay > 0) problems.Add($"{where}: GP referrals need referralIllnesses");
        }

        foreach (var i in Illnesses.Values)
        {
            string where = $"{file}illnesses.json '{i.Id}'";
            if (i.FollowUpClinic != "" && !Clinics.ContainsKey(i.FollowUpClinic)) problems.Add($"{where}: unknown followUpClinic '{i.FollowUpClinic}'");
            if (i.WardFollowUpClinic != "" && !Clinics.ContainsKey(i.WardFollowUpClinic)) problems.Add($"{where}: unknown wardFollowUpClinic '{i.WardFollowUpClinic}'");
            bool triageVisible = false;
            foreach (var (sym, chance) in i.Symptoms)
            {
                if (!Symptoms.TryGetValue(sym, out var sdef)) { problems.Add($"{where}: unknown symptom '{sym}'"); continue; }
                if (chance < 0 || chance > 1) problems.Add($"{where}: symptom chance for '{sym}' must be 0 to 1");
                if (sdef.Kind != "finding" && chance > 0) triageVisible = true;
            }
            if (!triageVisible) problems.Add($"{where}: needs at least one reported or obs symptom so triage has something to see");
            foreach (var (test, chance) in i.Tests)
            {
                if (!Tests.ContainsKey(test)) problems.Add($"{where}: unknown test '{test}'");
                if (chance < 0 || chance > 1) problems.Add($"{where}: test chance for '{test}' must be 0 to 1");
            }
            if (i.Treatments.Count == 0) problems.Add($"{where}: needs at least one treatment");
            foreach (var t in i.Treatments)
            {
                if (!Treatments.ContainsKey(t.Id)) problems.Add($"{where}: unknown treatment '{t.Id}'");
                if (t.Base < 0 || t.Base > 1) problems.Add($"{where}: treatment base chance for '{t.Id}' must be 0 to 1");
            }
            foreach (var t in i.Stabilising)
                if (!Treatments.ContainsKey(t)) problems.Add($"{where}: unknown stabilising treatment '{t}'");
            if (i.Prevalence.Values.Sum() <= 0) problems.Add($"{where}: prevalence must sum to more than 0");
            if (i.AgeWeight.Values.Sum() <= 0) problems.Add($"{where}: ageWeight must sum to more than 0");
            if (i.SeverityMix.Values.Sum() <= 0) problems.Add($"{where}: severityMix must sum to more than 0");
            foreach (var sev in Severities)
                if (!i.DeclinePerHour.ContainsKey(sev)) problems.Add($"{where}: declinePerHour is missing '{sev}'");
            if (i.Disposition is not ("discharge" or "follow_up" or "admit" or "surgery"))
                problems.Add($"{where}: unknown disposition '{i.Disposition}'");
            if (!Departments.ContainsKey(i.Unlock)) problems.Add($"{where}: unknown unlock department '{i.Unlock}'");
            foreach (var m in i.TakeHome)
                if (!Medicines.ContainsKey(m)) problems.Add($"{where}: unknown take-home medicine '{m}'");
            foreach (var m in i.Ward?.Medicines ?? new List<string>())
                if (!Medicines.ContainsKey(m)) problems.Add($"{where}: unknown ward medicine '{m}'");
            if (i.Surgery != null)
            {
                if (!Procedures.ContainsKey(i.Surgery.Procedure)) problems.Add($"{where}: unknown procedure '{i.Surgery.Procedure}'");
                if (i.Surgery.PostOp is not ("home" or "ward" or "hdu" or "icu")) problems.Add($"{where}: unknown postOp '{i.Surgery.PostOp}'");
            }
            if (i.Disposition == "surgery" && i.Surgery == null) problems.Add($"{where}: surgery disposition needs a surgery plan");
            if (i.AdmitLevel is not ("ward" or "hdu" or "icu")) problems.Add($"{where}: unknown admitLevel '{i.AdmitLevel}'");
        }
    }

    private void ValidateStaffRequirement(string owner, StaffRequirement req, List<string> problems)
    {
        if (req.AnyOf.Count == 0) problems.Add($"{owner}: staff requirement '{req.Label}' lists no roles");
        foreach (var m in req.AnyOf)
        {
            if (!Roles.ContainsKey(m.RoleId)) problems.Add($"{owner}: unknown role '{m.RoleId}'");
            if (m.SpecialityId != "" && !Specialities.ContainsKey(m.SpecialityId)) problems.Add($"{owner}: unknown speciality '{m.SpecialityId}'");
        }
    }

    public QualityLevelDefinition QualityOrDefault(string id) =>
        Quality.TryGetValue(id, out var q) ? q : QualityOrdered[Math.Min(1, QualityOrdered.Count - 1)];
}
