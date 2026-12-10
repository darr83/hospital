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
| 4 to 13 | Later departments and systems from the brief | Not started |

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

`Tests/` holds 13 automated tests, including foundations (charged once, removable only when empty) and migrating old saves, plus: clock steps, data loading and validation, room validation reasons,
walls/doors/auto-furnish, furniture rules, pathfinding through doors, resize warning, the differential
(troponin separates heart attack from angina), save round trip with identical replay, rejection of
newer or broken saves, and a three-day run of a complete staffed A&E.

Latest three-day run: 285 arrivals, 274 completed care, 2 left without being seen, 14 transferred out,
0 deaths, 278 of 284 diagnoses correct, average wait 55 minutes, nobody stuck.

See `KNOWN_ISSUES.md` for what is incomplete.

## Interface

NHS Blue style (white panels, NHS-blue header), chosen from four styles (`UiPalette`, `--theme=N`).
A floating bar along the bottom switches between Build mode (Foundations & corridors, one button per
unlocked department, Locked departments, Furniture, Doors, Demolish, with a catalogue tray above) and
Play mode (Staff, Patients, Departments, Finance). Later departments (stages 2 to 13) are listed as
locked from `Data/Departments/future.json`; they have no rooms yet.
