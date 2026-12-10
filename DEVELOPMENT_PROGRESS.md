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
| 7 to 13 | Later departments and systems from the brief | Not started |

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

`Tests/` holds 26 automated tests, including radiology unlocking new illnesses, patients going for scans and coming back, the pharmacy stocking A&E and dispensing prescriptions, ward stock being cheaper than the drug cupboard, department unlocks and dependencies, shared facility errands,
cleaning and café income, HR effects, department accounts that add up, day-only offices needing no night cover, day/night handover (the night nurse takes over the triage desk),
fatigue slowing work and breaks restoring it, pay-rise requests and resignations, migrating v2 saves to shifts, foundations (charged once, removable only when empty) and migrating old saves, plus: clock steps, data loading and validation, room validation reasons,
walls/doors/auto-furnish, furniture rules, pathfinding through doors, resize warning, the differential
(troponin separates heart attack from angina), save round trip with identical replay, rejection of
newer or broken saves, and a three-day run of a complete staffed A&E.

Latest three-day run (day team of 12, night team of 10, now with a cleaner on each): 255 arrivals,
237 completed care, 6 left without being seen, 17 transferred out, 1 death, 241 of 246 diagnoses
correct, average wait 78 minutes, nobody stuck. Waits build at night when the smaller night team gets busy.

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

## Map art

"Realistic Detailed" (Darren's choice B): textured floors generated at start-up (speckled vinyl, wood,
tiles, carpet, paving, grass, tarmac; `Scripts/Game/World/Art.cs`), lighting pools, shadowed walls
with windows, department colours on floors, inner wall bands and door frames (`floor`, `floorColor`,
`accent` and `signName` in the room data), room names painted on the corridor floor outside each door
with the top of the text towards the room, furniture ported from the mockup code (`FurnitureArt.cs`)
and top-down people in NHS uniform colours (`PersonArt.cs`).

## Interface

NHS Blue style (white panels, NHS-blue header), chosen from four styles (`UiPalette`, `--theme=N`).
A floating bar along the bottom switches between Build mode (Foundations & corridors, one button per
unlocked department, Locked departments, Furniture, Doors, Demolish, with a catalogue tray above) and
Play mode (Staff, Patients, Departments, Finance). Later departments (stages 2 to 13) are listed as
locked from `Data/Departments/future.json`; they have no rooms yet.
