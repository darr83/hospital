# Known bugs and incomplete features

## Incomplete by design (later phases of the brief)

- Only the A&E department exists. All other departments, wards, theatres, imaging, pharmacy and
  outpatient clinics are later phases. Staff roles for them are in the data but cannot be hired yet.
- No Mortuary room yet: the porter wheels a covered stretcher to the site exit and the farewell effect
  plays there. It will go to the Mortuary once that room exists.
- No wards: patients who would be admitted are transferred out (income lost) or discharged.
- Imaging (X-ray, CT) is locked, so the missing-test rule applies: the doctor treats on lower certainty
  or transfers the patient out, depending on policy.
- No Pharmacy: treatments draw from the A&E drug cupboard at a cost per treatment.
- Follow-up clinic requests are recorded but nothing acts on them until outpatient clinics exist.
- Utilities (electricity, water, gases) are treated as connected to every room; the utility network is
  a later phase. Rooms still list them on the checklist as "site supply".
- Staff shifts, fatigue and morale are stored but do not change yet (staff work all day).
- No internal partition walls or windows; walls are derived from room edges.
- All art is placeholder (coloured shapes and labels). No sound.

## Balance (first pass, not tuned)

- Diagnosis is about 95 to 98% accurate at the default 80% threshold, so return visits and complaints
  are rare unless the threshold is lowered.
- Reputation climbs to 100 quickly with a well staffed A&E.
- The demo A&E roughly breaks even; building costs take over half of the starting budget.

## Deviations to be aware of

- The differential also counts symptoms that were asked about and found absent as evidence, which the
  written spec did not spell out. It makes doctors more decisive.
- A treatment's `room` field in `treatments.json` is informational; treatment happens at the patient's
  bed or cubicle.

## Technical

- The whole map is redrawn when the layout changes. Fine at this size; will need chunking if it becomes
  slow with a very large hospital.
- When exporting the game, add `Data/*` to the export preset's non-resource include filter so the JSON
  files ship with it.
- Patients are adults only until Paediatrics exists.
- Ambulances are not drawn as vehicles; ambulance patients appear in the Ambulance Bays.
