# Blueprint Hospital: development progress

Engine: Godot 4.8 RC3 (.NET build), C# only, .NET 10 SDK. Windows PC, top-down 2D.

## How to run

1. Install Godot 4.8 RC3 **.NET** and the **.NET 10 SDK**.
2. Open `project.godot` in Godot and press Play (F5). The first run builds the C# project.

Automated tests (no Godot needed): `cd Tests && dotnet run`.

Screenshot run (development aid): `godot --path . -- --shots=Screenshots` plays through every feature
with the same commands the player uses and saves a picture of each stage.

## Architecture

- `Scripts/Sim/**`: the simulation. Plain C# with no Godot references (the test project compiles it on
  its own to prove that). Fixed step of 6 game seconds; per-minute systems run on minute boundaries.
  `Simulation` is only a composition root: each area has its own system (construction, furnishing,
  room status, departments, recruitment, assignment, tasks, movement, arrivals, A&E flow, triage,
  clinical decisions, condition, treatment, outcomes, reputation, finance, save).
- `Scripts/Game/**`: Godot presentation. Map and agent drawing, camera, construction tools, HUD,
  windows and menus. It asks the simulation for every rule and never decides one itself.
- `Data/**`: JSON definitions for settings, quality levels, rooms, furniture, staff roles, specialities,
  departments, symptoms, tests, treatments and illnesses. Loaded and cross-checked at start-up.
- Saves: versioned JSON in `user://saves` (`SaveManager.CurrentVersion = 2`; version 1 saves gain foundations under their rooms on load).
  Autosave at midnight, quick save on F5.

## Phase status

| Phase | Scope | Status |
|---|---|---|
| 1 | Project, 150 × 150 m plot, grid, camera, clock, pause and 1×/2×/4×/8×, main UI, menus | Done |
| 2 | Foundations (lay slabs ahead, or rooms lay their own on bare ground), drag-to-size rooms with live size/cost/validation and confirm, Basic/Standard/Advanced quality, auto and manual furnishing, doors, resize with furniture warning, demolish, room checklists and statuses | Done |
| 3 | A&E: 13 room types, recruitment (grade, speciality pop-up, candidates), assignment, patients, triage, diagnosis, tests, treatment, outcomes, finance, reputation | Done (see known issues) |
| 4 | Staff: day and night shifts (12 hours, `Data/Settings/staffing.json`), cover per shift for every post, fatigue and breaks in the staff rooms, morale with reasons, pay-rise requests, sickness, resignations; shift cover screen | Done |
| 5 | Department system: unlock milestones and dependencies from data, Departments screen with progress, Shared Facilities (staff room, toilets, café, waiting area, vending machines, cleanliness and cleaners), HR office, Finance office with department profit and loss, breakdowns, forecast and advice | Done |
| 6 | Diagnostics: Radiology (X-ray, CT, MRI, ultrasound, radiologist reporting room), imaging tests in the differential, 5 new illnesses (fractured ankle and wrist, pneumonia, stroke, kidney stone), Pharmacy (wholesale stock, A&E ward stock topped up by porter deliveries, take-home prescriptions at the outpatient counter) | Done |
| 7 | Inpatient care: General Ward, Side Room, Ward Toilet and Shower; bed allocation (A&E holds admitted patients until a bed is free, 4-hour alert, 12-hour transfer), porters wheel patients up, nurse observations and drug rounds from ward stock, daily doctor ward rounds (which can correct a wrong diagnosis), urgent reviews, recovery and length of stay, discharge with take-home medicines, inpatient funding | Done |
| 8 | Surgery and Critical Care: Operating Theatre, Anaesthetic Room, Recovery Room, ICU, HDU and side rooms; emergency surgery from A&E (porter, anaesthetic, theatre team, recovery, post-op to ward/HDU/ICU/home), theatre transfer after 6 hours without a team; ICU/HDU care levels with step-up and step-down; Day Surgery (GP referrals, waiting list, daily booking, pre-op checks, procedure room under local, discharge lounge, on-the-day cancellations); 6 procedures, 7 new illnesses | Done |
| 9 | Outpatients (unlocks at stage 7, after Inpatient Wards, by agreement): Outpatients Reception and Waiting Room, five clinics (General Medical, Cardiac, Fracture, General Surgery, Emergency Follow-Up); GP referrals (routine, urgent, very urgent) fill waiting lists; a scheduler books clinic calendars inside session hours with no double-booked rooms or doctors and skips sick doctors; patients arrive, check in, wait, see the doctor, and are discharged, followed up, listed for surgery or referred on; A&E nurses book follow-ups; wards book post-discharge follow-ups; did-not-attends, on-the-day reschedules; Outpatients screen (overview, day/week calendar with filters, referrals, performance) | Done |
| 10 part 1 | Cardiology (ECG Room, Catheter Lab for emergency stents day and night, Heart Ward), Neurology (clinic, EEG, nerve conduction), Respiratory (clinic, lung function lab, overnight sleep study, nebuliser room), Orthopaedics (Orthopaedic Ward, Plaster Room, Physiotherapy area, hip operations by orthopaedic surgeons, daily ward physiotherapy), Mortuary (storage units, technician paperwork, funeral director collection, full-mortuary diversions); clinics order tests in specialist rooms; specialist wards take their own patients first; 4 new illnesses (seizure, atrial fibrillation, COPD flare-up, hip fracture) | Done |
| 10 part 2 | ENT (clinic, audiology booth, tonsillectomy, nosebleeds and tonsillitis), Gynaecology (clinic, colposcopy, Gynaecology Ward, hysterectomy, emergency surgery for ectopic pregnancy), Gastroenterology (clinic, Endoscopy Room for clinic scopes and day-and-night emergency endoscopy for bleeding ulcers), Oncology (clinic, Chemotherapy Day Unit with repeat cycles, neutropenic sepsis); illnesses and clinics can be for one sex only; a pregnancy test | Done |
| 10 part 3 | Maternity (Maternity Assessment Unit, delivery rooms, midwife checks in labour, births, emergency caesareans in theatre, Postnatal Ward with a cot beside every mum's bed, NICU incubators for unwell babies carried there by neonatal nurses, antenatal clinic with pregnancy scans), Paediatrics (Children's Ward, Children's Clinic, children at A&E drawn smaller, croup, bronchiolitis, febrile convulsion), Mental Health (Mental Health Ward with daily psychologist therapy, clinic, psychosis, depression, panic attacks); wards for one patient group only; clinics for an age range | Done |
| 11 part 1 | NHS contract (monthly block payment per operational department paid daily, quality payments for the A&E 4-hour standard, referral to treatment, Friends and Family Test, cleanliness and mortality, fines for 12-hour A&E stays), 28-day contract months, department budgets with warnings and suggestions, cashflow, overdraft interest, NHS England loans repaid monthly, financial special measures, monthly board reports with a CQC-style rating in five domains, reputation driven by nine factors | Done |
| 11 part 2 | HR window: agency and locum cover booked hourly for empty posts on the current shift (policy, monthly cap, premium pay, slightly less skilled), recruitment campaigns, reputation changes the number of applicants, stay interviews, retention bonuses, counter-offers when someone resigns, a staff wellbeing programme, leavers log with reasons, turnover rate (counts against Well-led) | Done |
| 12 | Save and load: save format 4 (gzip-compressed JSON), checked before it replaces an older save, previous save kept as a backup, summary and thumbnail beside each save, three rotating daily autosaves, quicksave and quickload (F5, F9), load menu with details, thumbnails, backup and delete, overwrite and save-before-quitting prompts, migration of older saves, clear refusal of damaged, newer or mismatched saves | Done |
| 13 | Polish | Part 1 done: graphics pass. Part 2 done: smooth scrolling, zooming, walking and building (map drawn from cached pictures). Animations, sound and balancing still to do |

Brought forward by agreement: versioned save/load (from phase 12) and basic recruitment (into phase 3).

## Medical model (agreed design)

Each patient has a hidden true illness. Staff only see evidence: reported symptoms at triage, findings
from observations and examination, and test results. From that the doctor holds a list of suspected
illnesses with a confidence for each (Bayes update), orders the test that best separates the leading
suspects, and commits once the leader passes the department's certainty threshold (default 80%, 20
points lower when the patient's condition is below 40). Treatment follows the diagnosis, right or wrong.
A wrong diagnosis means failed treatment, reassessment, return visits that are not paid twice,
complaints and lost reputation. The condition meter (0 to 100) falls while patients wait; at 0 the
patient dies, a porter wheels the covered stretcher away and the farewell effect plays.

The player sets policy (certainty threshold, whether transfers out are allowed, which tests doctors may
order) and can override per patient ("Order test", "Accept diagnosis now").

Starter illnesses: sprained ankle, minor head injury, cut needing stitches, chest infection, heart
attack, angina, appendicitis, gastroenteritis, migraine, asthma attack.

## Tests

`Tests/` holds 79 automated tests, including every system surviving save and load and playing on identically, older saves migrating, damaged, newer and mismatched saves being refused, the load-menu summary, agency cover for one shift and the agency cap, counter-offers and the leavers log, stay interviews, retention bonuses and wellbeing, recruitment campaigns and reputation, saving and loading HR, the NHS block payment and a monthly board report, the 4-hour clock and 12-hour fines, borrowing and monthly repayment, overdraft leading to special measures, budget warnings, reputation drifting towards its factors, saving and loading the contract, births with the baby in a cot beside mum, unwell babies carried to a NICU incubator and back, emergency caesareans in theatre, children admitted only to the Children's Ward, mental health admissions with psychologist therapy, saving and loading part 3, the part 3 rooms opening with staff, the part 2 rooms opening with staff, bleeding ulcers getting emergency endoscopy, ectopic pregnancies operated on by gynaecologists and nursed on the Gynaecology Ward, hearing tests, colposcopy, scopes, chemotherapy and ENT or gynaecology planned operations, saving and loading part 2, the specialist rooms opening with staff, heart attacks getting a stent in the cath lab and a Heart Ward bed, hip fractures operated on by orthopaedic surgeons with ward physiotherapy, clinic tests and an overnight sleep study, the Mortuary storing and releasing patients, a full Mortuary diverting when nobody does the paperwork, saving and loading the specialities, clinics opening with staff, GP referrals booked and seen without double-booking, A&E nurses booking the Fracture Clinic, surgical clinics listing patients for surgery, a sick clinic doctor's list being moved, saving and loading the clinic calendar, theatres and critical care opening with their teams, emergency appendicectomies, theatres waiting without a team, HDU admission and step-down, day surgery referrals booked and done the same day, saving and loading mid-operation, wards becoming operational, admission through to discharge over five days, full wards backing up into A&E, ward patients only leaving once discharged, saving and loading ward patients, radiology unlocking new illnesses, patients going for scans and coming back, the pharmacy stocking A&E and dispensing prescriptions, ward stock being cheaper than the drug cupboard, department unlocks and dependencies, shared facility errands,
cleaning and café income, HR effects, department accounts that add up, day-only offices needing no night cover, day/night handover (the night nurse takes over the triage desk),
fatigue slowing work and breaks restoring it, pay-rise requests and resignations, migrating v2 saves to shifts, foundations (charged once, removable only when empty) and migrating old saves, plus: clock steps, data loading and validation, room validation reasons,
walls/doors/auto-furnish, furniture rules, pathfinding through doors, resize warning, the differential
(troponin separates heart attack from angina), save round trip with identical replay, rejection of
newer or broken saves, and a three-day run of a complete staffed A&E.

Latest three-day run (day team of 12, night team of 10, now with a cleaner on each): 255 arrivals,
237 completed care, 6 left without being seen, 17 transferred out, 1 death, 241 of 246 diagnoses
correct, average wait 78 minutes, nobody stuck. Waits build at night when the smaller night team gets busy.

## Save and load (phase 12)

- `Scripts/Sim/Save/SaveManager.cs` (format, migration, checks, `SaveSummary`) and `Scripts/Game/SaveFiles.cs`
  (files). The whole `HospitalState` is the save; grids and indexes are rebuilt on load.
- Format 4: gzip-compressed JSON (`name.sav`, about 140 KB for a large hospital). Plain `.json` saves from
  earlier builds still load and are migrated one version at a time (4 adds the NHS contract month start and
  staff start dates). A save from a newer build, a damaged file, or one that mentions rooms, furniture,
  roles, specialities, illnesses or departments this build does not have is refused with a clear message.
- Writing: serialise, check the bytes load, write `name.sav.tmp`, move the old save to `name.sav.bak`,
  then swap in. `name.meta.json` (summary for the menu) and `name.png` (thumbnail of the last frame
  without a menu) sit beside it.
- Autosave at every game midnight into `Autosave 1` to `Autosave 3` (rotating). F5 quicksaves, F9
  quickloads. Quitting with over an hour of unsaved game time asks to save first.
- Saves live in Godot's user folder: `%APPDATA%\Godot\app_userdata\Blueprint Hospital\saves` on Windows.

## HR, retention, recruitment and agency staff (phase 11 part 2)

- `Scripts/Sim/Staff/HrSystem.cs`, tuned in `Data/Settings/hr.json`. State is `HospitalState.Hr`; new staff
  fields `Agency`, `HiredDay`, `LastStayInterviewDay`, `RetentionBonusUntilDay`, `CounterOfferMade`,
  `LeavingReason`.
- Agency cover: every hour (not in a shift's last 2 hours) each post short of people on the current shift
  (vacant, sick or working notice) gets an agency worker if the policy covers the role (off, doctors and
  nurses, all). They are `StaffMember`s with `Agency = true`, paid per shift at a multiple of a day's pay
  (doctor 3x, nurse 2x, other 1.6x), a little less skilled and slower, never on the payroll, morale or
  rota counts, and removed when their shift ends. A monthly cap stops bookings.
- Recruitment: reputation of 70 or more adds an applicant to every search, under 30 removes one;
  campaigns (HR office) add two stronger applicants per search for 14 days.
- Retention: stay interviews (HR office, +8 morale, factor for 14 days), retention bonuses (5% of salary,
  +12 morale, factor for 56 days), counter-offers to staff working their notice (8% rise; 50% accepted, 80%
  with an HR office), a wellbeing programme (cost per head per day, +4 morale).
- Leavers are logged with the worst morale factor at resignation (or "Dismissed"); turnover over 4 weeks
  above 3% and agency spend above 5% of costs lower the Well-led domain. Board reports show both.
- UI: HR button on the bottom bar with Workforce, Retention, Recruitment and Agency cover tabs; agency
  staff are tagged in the Staff roster.

## NHS contract, budgets and reputation (phase 11 part 1)

- `Scripts/Sim/Management/NhsContractSystem.cs`, tuned in `Data/Settings/contract.json`. State is
  `HospitalState.Contract`.
- Contract months are 28 game days (`daysPerMonth`). The commissioner pays a monthly block for A&E plus a
  smaller block for every other operational department, in daily instalments booked to each department.
  This replaces the old flat daily grant. Activity tariffs are unchanged.
- Standards (each worth a share of the month's NHS income as a quality payment at month end; judged once 10 or more patients count): A&E 4-hour
  (82%, the 2026/27 national target), referral to treatment within the target wait (first clinic
  appointment or planned operation), Friends and Family Test (satisfaction 60+ counts as positive),
  cleanliness of shared rooms, mortality per 100 patients. The 4-hour clock stops when a patient leaves
  the A&E states (`Patient.AeLeftAt`); stays over 12 hours are fined.
- Budgets: a monthly running-cost budget per department, set by the player in Finance or by the finance
  team from last month's spend. Warnings at 90% and 100%.
- Cashflow: overdraft interest charged daily; loans of 250k, 500k or 1M from NHS England, repaid over 12
  months with interest (loans are capital, not income). Overdrawn for 14 days puts the hospital into
  financial special measures (reputation hit, dearer loans) until it is in credit for 7 days.
- Board report at the end of each month: income, costs, budgets, standards, quality payment, fines and
  a rating (Outstanding, Good, Requires improvement, Inadequate) in the five CQC domains.
- Reputation now drifts each hour towards the weighted average of nine factors (satisfaction, waits,
  outcomes, cleanliness, morale, departments open, finances, capacity, outpatient waiting lists).
  Deaths, complaints and transfers still knock it down at once.
- UI: Finance gains NHS contract, Cashflow and loans, and Budgets tabs (budgets need a Finance Office); a
  new Performance window on the bottom bar shows this month's standards, the reputation breakdown and
  past board reports.

## Maternity, Paediatrics and Mental Health (phase 10 part 3)

- `MaternitySystem` (Scripts/Sim/Maternity) runs labour and newborns; tuning in `Data/Settings/maternity.json`.
  Women in labour arrive at the main entrance (births per day scale with reputation), a midwife checks them in the
  Maternity Assessment Unit (some are not yet in labour and go home), then they wait for a delivery room. Midwives
  check hourly and deliver the baby. About 12% develop a problem and need a caesarean: Surgery's normal theatre
  pathway with an obstetrician, and the baby is born in theatre. After the birth mum goes to the Postnatal Ward.
- A baby is a patient with `MotherId`. It stays with mum (in her arms or on her bed) and sleeps in the nearest free
  cot beside her bed on the Postnatal Ward. The furnish place `beside:ward_bed` puts a cot by each bed. Babies go
  home with mum. An unwell baby (8%, 20% after a caesarean) is collected by a NICU nurse and carried to an
  incubator; the NICU team does obs and a daily review, and when well the baby goes back to mum or home. With no
  NICU, or no incubator free within 2 hours, the baby is transferred to another hospital.
- Room `patientGroup` ("child", "maternity", "mental_health") reserves a ward for that group: children under 18
  only go to the Children's Ward, mums to the Postnatal Ward and mental health patients to the Mental Health Ward;
  nobody else goes there. ICU and HDU take anyone.
- Once Paediatrics is open, 20% of A&E patients are children (1 to 17), who only get illnesses their age allows.
- `ward.therapy` on an illness names the daily therapist (a psychologist for psychosis and depression), working
  like ward physiotherapy. Clinics can have `ageMin` and `ageMax` (Children's Clinic 1 to 17, antenatal 18 to 44).

## ENT, Gynaecology, Gastroenterology and Oncology (phase 10 part 2)

- Same building blocks as part 1, all in data: rooms and furniture in the `specialities.json` files, clinics in
  `clinics.json`, tests in `investigations.json` (now with `patientTag`, the furniture the patient sits or lies on,
  and `medicines`, drawn from the test room's department stock, used for chemotherapy).
- Endoscopy works like the cath lab: procedures whose `room` is `cath_lab` or `endoscopy` are "direct" (porter
  straight to the table, no anaesthetic room or recovery). `maxWaitMinutes` sets how long the patient can wait
  (6 hours for a bleeding ulcer) before being treated another way and admitted.
- Specialist theatre operations (tonsillectomy, hysterectomy, salpingectomy) use any floor-team surgeon of that
  speciality. GP referrals for planned operations go through any open clinic that can list for surgery.
- `gender` on an illness or clinic limits it to one sex (ectopic pregnancy, fibroids, Gynaecology Clinic). A patient
  spawned with an illness their age rules out gets an age that fits.
- Departments unlock at stage 11 (after Cardiology, reputation 75, £1.5 million in the bank).

## Specialities and Mortuary (phase 10 part 1)

- Rooms in `Data/Rooms/specialities.json`, furniture in `Data/Furniture/specialities.json`, clinic tests in
  `Data/Specialities/investigations.json`, Mortuary tuning in `Data/Settings/mortuary.json`. Department unlocks in
  `Data/Departments/future.json` (stage 10, Mortuary stage 13).
- Clinics have an "investigate" outcome: the patient walks to the test room (ECG, EEG, nerve conduction, lung
  function, nebuliser, cast change), the stationed physiologist, technician or nurse does it, the tariff goes to
  that department, and results come back as a clinic follow-up. Sleep studies are booked for a night: the patient
  arrives at 21:00, the night respiratory physiologist wires them up, and they go home at 06:30.
- Cath lab (`SurgerySystem`): a heart attack goes straight from A&E to the cath table (porter), the stationed
  cardiologist does primary PCI, and the patient waits on the table for a ward bed (the lab is blocked meanwhile).
  If the lab is not free within 90 minutes they get clot-busting treatment and are admitted instead. A stent
  shortens the ward stay (`wardDaysFactor`).
- Theatre procedures with another speciality (hip hemiarthroplasty) bring a floor-team surgeon of that speciality
  to theatre; without one employed the general surgeon does it.
- Wards: `InpatientSystem.WardDept` uses the ward room's own department for its floor team, drug stock and income.
  Bed allocation prefers the illness's specialist ward, then a general ward, then any (outliers). Illnesses with
  `ward.physio` get a daily physiotherapy session (floor physio, or a stationed one from the physio area); without
  it recovery is slower.
- Mortuary (`Scripts/Sim/Mortuary/MortuarySystem.cs`): 3 places per storage unit; porters bring the covered
  stretcher to a unit and the wings play there; the technician does the paperwork; the funeral director collects
  18 hours later between 10:00 and 16:00. Full, or none built: off site, with a reputation hit and an alert.
- Build bar: with more than 7 departments unlocked, department buttons go into two slim rows so the bar fits.
- Auto-assign now puts spare doctors and nurses into the floor team that is short of them first (so a
  cardiologist joins the Heart Ward rather than Outpatients).

## Outpatients (phase 9)

- Rooms in `Data/Rooms/outpatients.json`, clinics in `Data/Outpatients/clinics.json` (room type, speciality,
  appointment lengths, follow-up gap, GP referral rate, outcome weights, onward referral targets), tuning in
  `Data/Settings/outpatients.json` (sessions 09:00 to 12:30 and 13:30 to 17:00, booking horizon, waiting time
  targets, how soon each urgency may be booked, tariffs, did-not-attend rate).
- `Scripts/Sim/Outpatients/OutpatientSystem.cs`: referrals (GP, A&E, ward, clinic follow-up, specialist) wait on
  a list until `TrySchedule` finds the earliest free slot in a clinic room with a day doctor. Each morning at 06:00
  it checks today's lists (a sick or missing doctor moves them), adds GP referrals (scaled by clinic rooms and
  reputation), books the waiting list and penalises reputation for referrals past their target.
- Visit: arrive 10 to 30 minutes early, queue at Outpatients Reception, check in with the receptionist, sit in
  the Outpatients Waiting Room (standing costs satisfaction), get called when the doctor is free, consultation
  task at the clinic desk, outcome, tariff to Outpatients, home. Unseen patients at 17:45 are rebooked.
- A&E: illnesses with a `followUpClinic` (fractures, angina, and a share of lacerations, head injuries and
  sprains via `followUpChance`) wait on their bed while an A&E nurse books the appointment. Wards book a follow-up
  for illnesses with `wardFollowUpClinic`. Once the General Surgery Clinic runs, GP surgical referrals go through
  it and the surgeon lists patients for Day Surgery.

## Surgery and critical care (phase 8)

- Rooms in `Data/Rooms/surgery.json` and `day_surgery.json`, furniture in `Data/Furniture/surgery.json`,
  procedures in `Data/Medical/procedures.json`, tuning in `Data/Settings/surgery.json`. Illnesses gain a
  `surgery` block (procedure, post-op level), `elective`, `referralsPerDay` and `admitLevel`.
- `Scripts/Sim/Surgery/SurgerySystem.cs`: A&E calls `RequestTheatre` for surgical diagnoses. A theatre is
  only scheduled when its whole stationed team (surgeon, anaesthetist, scrub, ODP) is on duty and free.
  Emergencies go first; planned cases run 08:00 to 16:00. Porter wheels the patient to the anaesthetic
  room, the ODP anaesthetises, then wheels them into theatre; the surgeon operates (tariff to Surgery,
  complications and finding a different diagnosis are possible); theatre staff take them to recovery,
  where nurses do obs until they wake; then home, ward, HDU or ICU.
- ICU and HDU are care levels inside the inpatient bed system (`InpatientSystem`): beds tagged icu_bed /
  hdu_bed, hourly / 2-hourly obs, ICU reviews at 09:00 and 21:00, step-down once stable and past a minimum
  stay (18 h ICU, 10 h HDU), escalation when deteriorating. Critical-care bed days pay Surgery.
- Day Surgery: GP referrals join a waiting list every morning, are booked into theatre and procedure-room
  time, arrive an hour early, get pre-op checks at the unit desk, have their operation, then go home from
  the discharge lounge (or to a ward if needed). Anyone not started by 18:00 is cancelled and rebooked.

## Inpatient wards (phase 7)

- Rooms in `Data/Rooms/inpatient.json`, furniture in `Data/Furniture/inpatient.json`, tuning in
  `Data/Settings/inpatient.json`. Each illness may have a `ward` block: typical stay in days (scaled by
  severity), the medicines given on drug rounds, and whether it needs isolation (side room first).
- `Scripts/Sim/Inpatient/InpatientSystem.cs`: A&E calls `RequestBed` for patients whose diagnosis says
  admit, or whose condition is below 50. The patient stays on their A&E bed (state AwaitingBed) until a
  ward bed is free, so a full hospital blocks A&E. A porter wheels them up (CollectForWard, WheelToWard).
- On the ward: nurse observations every 4 hours (hourly when unwell), drug rounds every 6 hours from the
  ward's pharmacy stock, a doctor's ward round each morning (09:00 to 13:00) plus a discharge check later in
  the day, and an urgent doctor review when observations are worrying. Recovery runs at 100% over the
  expected stay, slowed by missed doses, missed checks and a dirty ward; side rooms are 10% faster. A wrong
  diagnosis means no recovery and a slow decline until a ward round spots it.
- Discharge pays an admission tariff plus a bed-day rate to the Inpatient department, then the patient
  collects take-home medicines from the outpatient pharmacy.

## Diagnostics (phase 6)

- Radiology rooms are in `Data/Rooms/radiology.json`; scanner furniture in `Data/Furniture/diagnostics.json`.
  Imaging tests have two steps in `tests.json`: the scan (patient present, radiographer at the machine)
  and the report (radiologist at a reporting workstation, no patient). With no radiologist on, the A&E
  doctor reads the images with a higher misread chance. Ultrasound is read by the sonographer.
- Patients walk to the imaging room (state ToImaging), lie on the machine (Imaging), then return to their
  space and wait for the result. A doctor gives up on a scan after 60 minutes if no machine is free.
- Pharmacy (`Scripts/Sim/Pharmacy/PharmacySystem.cs`, settings in `Data/Settings/pharmacy.json`,
  medicines in `Data/Medical/medicines.json`): the wholesaler fills the dispensary every 6 hours; A&E
  keeps ward stock that the dispensary tops up (technician dispenses, porter delivers); treatments using
  ward stock cost only their consumables share. Expensive clot-busters keep smaller stocks (`stockFactor`).
  Discharged patients with take-home medicines collect them at the outpatient counter, some paying a
  prescription charge.

## Departments (phase 5)

- Each department's `unlockMilestones` (in `Data/Departments/*.json`) lists conditions: another
  department operational or unlocked, patients treated, arrivals, reputation, bank balance, staff
  employed, operational rooms, or days run. All must be met. Checked every ten game minutes. Unlocking
  only makes rooms and roles available; it never builds anything.
- `dependencies` must be operational for a department to be operational (Shared depends on A&E, Radiology
  and Pharmacy on A&E, Inpatient on both, and so on up the brief's stages).
- Departments with no rooms in this build show "Coming in a later update" with their milestones, and
  never unlock early.
- Shared Facilities and Management unlocks at A&E operational, 25 patients treated and reputation 45.
  Operational with a Staff Room and at least one toilet. Rooms: `Data/Rooms/shared.json`, furniture
  `Data/Furniture/shared.json`, tuning `Data/Settings/shared_facilities.json`.
- Waiting patients (not triage 1 or 2) pop out to a toilet, the café (day only, needs the catering
  assistant at the counter) or a vending machine, then return to their seat. No toilets costs
  satisfaction; café and vending earn money. Tracked rooms (shared rooms and the A&E waiting room) get
  dirty with use; cleaners (hospital-wide, always hireable) clean below 70%. Below 15% a toilet or café
  is out of use. Dirty waiting rooms lower satisfaction and average cleanliness nudges reputation daily.
- A Staff Room becomes everyone's break room: faster recovery and a bigger morale lift.
- HR office (operational): morale +5, missed-break penalty halved, fatigue on shift -8%, sickness -25%,
  pay rise asks a third smaller, resignations halved, 2 extra and better candidates per search, daily
  at-risk warning and the HR report tab on the Staff screen.
- Finance office (operational): Finance screen tabs for department profit and loss, revenue and costs,
  staff costs, 7-day cash forecast and advice. Income and running costs are recorded per department
  (salaries by the person's department, utilities and upkeep by room); building and equipment are
  investments, kept out of profit and loss.
- Rooms can be limited to shifts (`shifts` in room data): HR, Finance and the café are day-only, so they
  need no night cover and office staff are hired onto days.

## Staff welfare (phase 4)

- Shifts: Day 08:00 to 20:00 and Night 20:00 to 08:00. Staff arrive 15 minutes early, finish the
  patient in front of them (up to an hour of overtime), then walk off site. New starters join the
  thinner shift for their role. Every room post and floor-team requirement is counted per shift; a
  room opens with one shift covered and shows the other shift's gap in red.
- Fatigue (0 to 100) rises faster when busy and on nights, falls on breaks and at home. Above 50 it
  slows work (to 65% when exhausted); above 60 it lowers effective skill (triage and diagnosis
  mistakes). Exhausted staff also lower patient satisfaction. Two 30 minute breaks per shift, taken
  in the doctors' office or nurses' room when a colleague can cover.
- Morale (0 to 100) moves a third of the way to a target each day. The target adds pay for the grade,
  workload, staff room, missed breaks, department room quality, short staffing, reputation and recent
  pay rises or refusals. Morale under 50 slows work. Under 45, staff may ask for a 6% pay rise
  (unanswered for three days counts as refused). Under 25 they may resign and leave after their next
  shift. Sickness is rolled at the start of each shift, higher when tired.
- Average staff morale nudges hospital reputation daily.

See `KNOWN_ISSUES.md` for what is incomplete.

## Room auto layouts

Darren picked the "classic bay" ward layout from mockups (project files, layout-mockups/).
- Template items with `"place": "bay"` are laid out as bed spaces 3 tiles wide and 2 deep: bed head to the wall,
  `companions` in slots beside it (head_left, foot_left, ...), and head_right left clear for staff (the bed's access tile).
  The strip along the door's wall (3 deep in rooms 10+ deep, else 2) stays an entrance area for the nurses' station,
  sink and trolleys. In long rooms only the long walls get beds, so a 9 x 12 ward gets 6 beds facing each other.
  Rooms too small for proper spaces still get their minimum bed count the old way.
- Majors and Resus are single cubicles (Darren, 2026-12-12), like the Minors Cubicle: "Majors Cubicle" (min 3 x 3,
  max 20 tiles) with a trolley and monitor, "Resus Cubicle" (min 4 x 4, max 25) with bed, monitor, defib, oxygen,
  ECG and drugs. Ids stay ae_majors / ae_resus so saves and treatment rules keep working; old big rooms still load.
  A bay item with max 1 uses PlanBay's single mode: no entrance strip, only the door tile and the tile inside it
  kept clear, and the bed goes on the wall facing the door.
- Bays: all wards and side rooms (locker + chair), postnatal (cot), ICU (ventilator + monitor),
  HDU and Recovery (monitor). Waiting rooms use `"rows"` (back row + back-to-back islands). Theatre kit is placed
  beside the table, chemo pumps beside each chair.
- Art (MapRenderer.DrawBedSpaces / FurnitureArt.DrawBedSpace): curtain rails round each space (front pulled back),
  bed-head services panel (oxygen, air, suction, sockets, call button) and a wall monitor, drawn for beds against a wall.
- The demo/test hospital has a 9 x 12 general ward and a 9 x 10 heart ward to keep enough beds now that rooms hold
  fewer, and 7 Majors and 2 Resus cubicles off two short corridors north of the A&E corridor (x86 and x93).

## Map art

"Realistic Detailed" (Darren's choice B), redrawn in detail in the phase 13 graphics pass. Everything is
drawn in code; there are no image files.

- `Scripts/Game/World/Art.cs` (`Painter`): draws in metres at twice the world's pixel density so edges
  and lettering stay crisp when zoomed in. Rounded rectangles, shaded (gradient) rectangles for metal,
  cushions and glass, arcs, tubes, soft shadows that always fall towards the bottom right whichever way
  an item is turned.
- `Surfaces.cs`: floor and ground textures generated at start-up at 64 pixels per metre: speckled
  vinyl, oak planks with grain and knots, bevelled ceramic tiles, quarter-turned carpet tiles, a mown
  lawn with mowing stripes and daisies, staggered paving slabs, tarmac and bare concrete.
- `MapRenderer.cs` + `MapRenderer.Polish.cs`: the grass, road and one-metre grid are drawn straight
  to the screen. Everything built (foundations, floors, lighting, furniture, walls, windows, door
  frames, floor signs) is painted off screen into one picture per 16 x 16 tile block of the plot
  (`Baker.cs`, `BakedChunk.cs`, 64 pixels per tile) and the pictures are what is shown. After any
  change a fingerprint of each block is worked out and only blocks whose fingerprint changed are
  painted again, nearest the camera first, so placing an item repaints one to four blocks. This took
  the full demo hospital from about 45,000 draw commands a frame to about 500. Trees are stamped from
  16 painted tree pictures. Floors
  have shading where they meet the walls, coved skirting, the department colour band and daylight
  falling in from outside windows. Outside walls have a brick outer leaf that turns corners; windows
  have stone sills, white frames and glazing; doorways have frame posts in the department colour and a
  metal threshold, with entrance matting outside. Rooms being built show bare concrete, hazard
  stripes and builders' materials. Outdoors: road with kerbs, double yellow lines and a far pavement,
  a dropped kerb with tactile paving at the way in, the hospital's name on an NHS-blue board, and
  trees and shrubs on open grass (they stand clear of anything built, so laying foundations clears them).
- `DoorLayer.cs`: door leaves. Inside doors are timber with a vision panel and swing into the room when
  someone walks up, then close; outside doors are glass sliders that part.
- `FurnitureRenderer*.cs`: all 86 furniture and equipment items redrawn (beds and trolleys, clinical
  equipment, imaging, desks and counters, seating, storage, washrooms, catering). The earlier
  `FurnitureArt.cs` is kept as the fallback for any item without a new drawing.
- `PersonArt.cs`: top-down people in NHS uniform colours. People are redrawn every frame, so their
  painter runs in `Fast` mode: shapes are cut from one shared texture (`Stamps.cs`) and reach the
  graphics card in a handful of batches. `AgentLayer.cs` draws only the people on screen and glides
  each one between simulation steps (ten a second at normal speed) so walking is smooth.
- `CameraController.cs`: keyboard panning eases in and out, the wheel glides to the new zoom keeping
  the point under the mouse still, and middle-mouse dragging follows the hand exactly.
- Development aid: `-- --art=FOLDER` builds the whole demo hospital and saves a close-up of every
  department with the interface hidden, plus a catalogue sheet of every furniture item.
  `-- --perf=FOLDER` builds the same hospital and prints frame times and draw-command counts while
  still, panning, zoomed out and after layout changes.

## Interface

Restyled on 2026-12-12 to look and work like Darren's Blueprint Hospital 3D project ("Clinical Light",
`UiPalette` index 0; the older styles are still selectable with `--theme=N`). Inter is the typeface
(`Assets/Fonts`, SIL Open Font Licence). Check it with `godot ... -- --uishots=DIR` (about 2 min).
- Slim white top bar of separate pills (`Hud.TopBar.cs`): hospital and day, clock with pause/1x/2x/4x/8x,
  Play/Build switch, pressure level 1 to 4 (`Boards.Pressure`, click for the A&E board), reputation, a
  ticker of the latest event (hover for the last eight, click for the Journal) and the balance. The
  ticker replaces the old pop-up alerts; everything announced is kept in the Journal.
- Full-height left rail (`HudToolbar.cs`), the same in both modes: Hospital, Build, Patients, Staff,
  Clinics, Hire, HR, Departments, Finances, Stats, Journal. Build mode keeps the department bar along the
  bottom, now with Furniture, Doors and Demolish at its left end.
- Hospital opens the overview boards (`BoardPanel.cs`, data in `Sim/Management/Boards.cs`): A&E (red,
  amber and green tiles with waits, Resus/Majors/Minors cubicles in use, ward beds free, ambulances,
  4-hour, wait and diagnosis figures), Inpatients (admitted patients by NEWS2 band, each ward's beds and
  average stay, waiting for a bed, going home today, stays, for theatre) and Clinics (waiting, in clinic,
  seen, each clinic's progress, did not attend, waits, on time, income).
- Patients and Staff open a list beside the rail (`PeoplePanel.cs`) with a colour stripe per row.
- Clicking a patient opens the patient card on the right (`PatientCard.cs`): avatar, chips, a journey
  stepper, vital sign tiles coloured by NEWS2 part score, a NEWS2 banner, and Overview, Obs, Tests,
  Treatment and History tabs, with Find on map. Ordering a test and accepting the diagnosis are on the
  Tests and Treatment tabs. Vital signs are worked out from the patient's condition and recorded
  findings (`Sim/Medical/Vitals.cs`), as the sim does not model each one.
- Windows (Finance, Stats and so on) open in the middle as white rounded cards with a square close button.
- Icons are Lucide line icons (ISC licence, `Assets/Icons/LICENSE-lucide.txt`) kept as SVG path data in
  `Icons.Data.cs` and drawn at twice their size at runtime (`Icons.cs`), which also maps every
  department and room to its icon and colour. Lungs and stomach are drawn in the same style by hand.
