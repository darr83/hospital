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
| 5 to 13 | Later departments and systems from the brief | Not started |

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

`Tests/` holds 17 automated tests, including day/night handover (the night nurse takes over the triage desk),
fatigue slowing work and breaks restoring it, pay-rise requests and resignations, migrating v2 saves to shifts, foundations (charged once, removable only when empty) and migrating old saves, plus: clock steps, data loading and validation, room validation reasons,
walls/doors/auto-furnish, furniture rules, pathfinding through doors, resize warning, the differential
(troponin separates heart attack from angina), save round trip with identical replay, rejection of
newer or broken saves, and a three-day run of a complete staffed A&E.

Latest three-day run (day team of 11, night team of 9): 263 arrivals, 242 completed care, 3 left
without being seen, 12 transferred out, 0 deaths, 246 of 253 diagnoses correct, average wait 71
minutes, nobody stuck. Waits build at night when the smaller night team gets busy.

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
