# Known bugs and incomplete features

## Incomplete by design (later phases of the brief)

- A&E, Shared Facilities, Radiology, Pharmacy, Inpatient Wards, Surgery and Critical Care, Day Surgery,
  Outpatients, Cardiology, Neurology, Respiratory, Orthopaedics, ENT, Gynaecology, Gastroenterology, Oncology,
  Maternity (with NICU), Paediatrics, Mental Health and the Mortuary exist. All other departments and their clinics are later phases: the Departments screen shows their unlock milestones, but they
  stay "Coming in a later update". Staff roles for them are in the data but cannot be hired yet.
- Births are simplified: no induction, epidurals, instrumental deliveries or stillbirths, and mums never die in
  labour. Pregnancy scans happen through the antenatal clinic only. A baby's NICU stay is 1 to 2.5 days.
- A mum waiting for a postnatal bed stays on her delivery bed, which blocks that delivery room.
- A child, mum or mental health patient waits for a bed on their own ward even if other wards have room.
- Children have no parents drawn with them, and paediatric ICU is the adult ICU.
- Visitors are not simulated yet, so the café and toilets serve waiting patients only. Staff use the
  Staff Room but not the toilets or café.
- Comfort (seat quality) is not yet part of satisfaction.
- Before a Mortuary is built (or when it is full) the porter wheels the covered stretcher to the site exit.
  The funeral director is not drawn; collection happens at the storage unit.
- A hip fracture first missed in A&E and corrected on a ward round is not sent to theatre from the ward; the
  patient recovers slowly on the ward instead. Only A&E sends patients to theatre.
- After PCI the patient waits on the cath table for a ward bed, which blocks the lab when the wards are full.
- When the general wards are full, other patients fill the specialist wards (outliers), as in real hospitals;
  specialist patients then wait or go to a general ward.
- Clinic tests other than the sleep study are done the same day, straight after the consultation.
- Chemotherapy is one treatment for every cancer, given in cycles through clinic follow-ups; there is no
  radiotherapy or cancer surgery pathway yet. Cancer patients only come through GP referrals.
- The Endoscopy Room is staffed day and night so bleeding ulcers can be scoped at once; there is no on-call rota.
- Until the Inpatient Wards are open, patients who would be admitted are transferred out. Until Surgery
  is operational, surgical patients are transferred out too.
- Theatre staff are stationed per room, so each theatre needs its own full team on both shifts; there is
  no theatre rota or on-call team yet. Only general surgery procedures exist so far.
- The anaesthetic is given by the ODP in the anaesthetic room; the anaesthetist waits in theatre.
- ICU patients are not ventilated as a separate step; the ventilator is a room requirement only.
- Ward patients have no visitors yet, and the visitor chairs are decoration.
- One general ward nurse team covers every ward and side room; nurses are not tied to a particular bay.
- Until Radiology is built, imaging is missing, so the missing-test rule applies: the doctor treats on
  lower certainty or transfers the patient out, depending on policy.
- Until the Pharmacy dispensary runs, treatments draw from the A&E drug cupboard at full cost.
- Very sick patients walk to the scanners themselves; they are not yet wheeled on a trolley.
- MRI, ultrasound, reporting and the Pharmacy work days only. At night, scans are read by the A&E
  doctor (more misreads) and patients go home without their take-home medicines.
- Pharmacy only recharges A&E for the medicines it uses; its own wholesale stock and staff still show
  as a loss on its accounts. Wards will also order from it once they exist.
- Before Outpatients opens, A&E follow-up requests are only recorded. Once it opens they are booked.
- Outpatients was moved to unlock after Inpatient Wards (stage 7) instead of last, so it is playable now.
- A clinic room has one doctor (its stationed day doctor); clinics run days only, Monday to Sunday. Clinic hours
  are set in data, not per clinic in the game yet.
- Clinic consultations can order specialist tests, but do not yet prescribe or admit.
- Appointment history older than 14 days is dropped from the calendar to keep saves small.
- Utilities (electricity, water, gases) are treated as connected to every room; the utility network is
  a later phase. Rooms still list them on the checklist as "site supply".
- Staff work their shift every day (no days off or rotas yet), so a post needs exactly one day and one
  night person. Annual leave and rotas could come with HR.
- HR effects are hospital-wide switches while the office is operational; they do not scale with the
  HR staff's skill yet.
- No internal partition walls or windows; walls are derived from room edges.
- Map art is the approved "Realistic Detailed" style, drawn in code (no image assets yet). Corridor
  wayfinding lines, trees, ambulances and the waiting-room extras from the mockup are not in yet. No sound.

- Vital signs and NEWS2 on the patient card and Inpatients board are worked out from the patient's condition
  and recorded findings each half hour; they are not simulated one by one and do not drive care. NEWS2
  uses adult ranges for everyone, including children and babies. Mums on the maternity pathway have no obs.
- The 3D project's Doctor (play as a doctor), Surgery and Routes screens and weather have no 2D equivalent.

## Balance (first pass, not tuned)

- Diagnosis is about 95 to 98% accurate at the default 80% threshold, so return visits and complaints
  are rare unless the threshold is lowered.
- Reputation climbs to 100 quickly with a well staffed A&E.
- Fatigue and morale rates are a first pass: a well staffed demo A&E stays content; a thin night team
  gets exhausted on busy nights.
- The demo A&E roughly breaks even; building costs take over half of the starting budget.

## Deviations to be aware of

- Contract months are 28 game days, not calendar months, to keep the board reports coming at a playable pace.
- There is no NHS staff bank (own staff picking up extra shifts); gaps are covered by agency staff only.
- Rotas and days off are still not modelled: everyone works their shift every day.

- The differential also counts symptoms that were asked about and found absent as evidence, which the
  written spec did not spell out. It makes doctors more decisive.
- A treatment's `room` field in `treatments.json` is informational; treatment happens at the patient's
  bed or cubicle.

## Technical

- Building is instant (Darren's choice): the construction times in `Data/Settings/game_settings.json`
  are 0. The under-construction look and countdown still exist and come back if those are raised.
- Corridors are plain floor (Darren's choice): no walls, windows or doors where a corridor meets the
  outside (`HospitalGrid.HasWall`), so people can step on and off a corridor anywhere. The wall and
  door between a corridor and a room belong to the room.
- Three wall, window and door looks are in the code
  (`MapRenderer.Walls.cs`, `-- --walls=1|2|3`, close-ups with `-- --wallshots=FOLDER`). The game still
  now uses 3, "Light modern", which Darren chose.

- The built map is shown from pictures painted off screen, one per 16 x 16 tile block. For a moment
  after loading a game the blocks appear one after another (nearest the camera first), and a change
  shows a frame or two after it is made. The pictures are 64 pixels per tile, so at the closest zoom
  the map is very slightly softer than the people walking on it. Each built block uses about 5 MB of
  graphics memory (about 500 MB if the whole plot were built on).
- Phase 13 so far is the graphics pass and the smoothness pass. Still to do: more animation (staff
  working, equipment in use), sound effects and balancing.
- The room layouts branch (PR 2) draws bed curtains and bed-head fittings from `MapRenderer`. Its
  `DrawBedSpaces` should stay gated on the walls layer and `Owns(x, y)`; `Owns` now means "this
  block's picture includes the item at (x, y)" (two tiles before it to six after), and a room is tested
  with `OwnsRoom(room, margin)`.
- When exporting the game, add `Data/*` to the export preset's non-resource include filter so the JSON
  files ship with it.
- An ambulance is always parked in each Ambulance Bay; it does not drive in and out yet.
