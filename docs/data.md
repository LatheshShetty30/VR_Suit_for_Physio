# Data storage

Everything stays on the clinic PC. The app's own code makes no network connections, and Unity's analytics and hardware statistics are switched off. This is a prototype, not a medical device, and nobody outside the project has reviewed its security.

## Where
- Installed for all users: `%ProgramData%\PhysioVR\Data`. Installed for one user: `%LocalAppData%\PhysioVR\Data`.
- Another folder: put its absolute path on the first line of `datapath.txt`, next to the app. A relative path is ignored and the default is used.

```
identity/patients.bin          names, dates of birth, consent (encrypted)
identity/patients.bin.bak      the version before the last change (encrypted, same passphrase)
sessions/<patient ID>/<yyyyMMdd-HHmmss>/
    session.json               settings, ratings, results, notes
    motion.csv                 headset and controller movement
    events.csv                 what happened during the exercise
settings/<name>.json           saved numbers, e.g. a patient's calibration and exercise settings
Exports/                       reports and CSV files made in the app (not encrypted)
Backups/                       zip files made in the app
```

- A patient ID is `P-` and 8 random characters. It is not derived from the person.
- If two sessions of a patient start in the same second, the later folder is named one second later.
- `*.tmp` is an unfinished write and can be deleted while the app is closed.

## Files

**session.json** (UTF-8): module and version, age in years, height, weight, affected side, parameters, calibration, pain and dizziness before and after (0 to 10), active seconds, stop reason, metrics, notes. `StartedLocal` is the clock time of the PC, without a time zone. There is no field for a name or date of birth.

**motion.csv**: one row per recorded frame. Times are seconds of running exercise, without pauses. Positions are in metres and rotations are quaternions, in Unity world space (x right, y up, z forward, left-handed).
- `time_s`, `delta_s`
- `head_x_m`, `head_y_m`, `head_z_m`, `head_qx`, `head_qy`, `head_qz`, `head_qw`
- for `left` and `right`: `_tracked` (1 or 0), the same seven pose columns (empty while not tracked), `_trigger`, `_grip` (0 to 1)

**events.csv**: `time_s`, `event`, `value`. The same clock as `motion.csv`; anything during the countdown is at 0, and `exercise_started` carries the countdown length. The other events depend on the module.

Movement is handed to Windows about once a second and events at once, so a crash of the app loses about a second of them. A power cut can lose more. The results in `session.json` are saved every 10 seconds during the exercise; a session that did not end normally keeps the stop reason "Interrupted".

A `session.json` that cannot be read, or that sits in the wrong folder, is left out of lists and exports without a message.

## Encryption of patients.bin
| Bytes | Content |
|---|---|
| 0 to 3 | `PVRP` |
| 4 | format version, 1 |
| 5 to 8 | PBKDF2 iterations, 32-bit little endian (600000) |
| 9 to 24 | random salt |
| 25 to 40 | random IV, new for every save |
| 41 to end - 32 | AES-256-CBC (PKCS#7) of UTF-8 JSON |
| last 32 | HMAC-SHA256 of all bytes before it |

- PBKDF2-HMAC-SHA256 turns the passphrase (UTF-8) into 64 bytes: the first 32 are the AES key, the last 32 the HMAC key.
- The HMAC is checked before anything is decrypted. A wrong passphrase and a changed file therefore look the same.
- A save writes a new file, then swaps it in. If another program changed the file in the meantime, the save is refused.
- The JSON also holds the random research salt.

If `patients.bin` is missing, the app opens `patients.bin.bak` and shows a warning. If it is damaged, close the app, keep a copy of both files, then rename the `.bak` file to `patients.bin`. The last change is lost.

## Exports
Exports are plain files. Where they go and who can read them is up to the clinic. In all of them, numbers use a decimal point, and text that a spreadsheet might run as a formula gets a leading `'`. A `;` in text becomes `,`.

**Clinical CSV**: one row per result, and one row for a session without results. Uses the patient ID, not the name, but includes the notes.

`patient_id, session_id, started, module_id, module_version, age_years, height_cm, weight_kg, affected_side, active_seconds, stop_reason, pain_before, pain_after, dizziness_before, dizziness_after, metric_key, metric_label, value, unit, notes`

**Research CSV**: only patients whose research consent is on at the time of the export. Withdrawn consent removes all their sessions from later exports, but not from files already made.

`research_id, age_years, height_cm, weight_kg, affected_side, session_number, days_since_first_session, module_id, module_version, active_seconds, pain_before, pain_after, dizziness_before, dizziness_after, interrupted, metric_key, value, unit`

- `research_id`: `R-` and the first 10 hex characters of HMAC-SHA256(research salt, patient ID). It stays the same between exports. Anyone with the salt and the patient IDs can link them again, and so can anyone who has both this file and the clinical data, by matching values.
- `active_seconds` is in whole seconds and results have two decimals. `interrupted` is 1 for a session that did not end normally.
- `age_years`: the age at the patient's first session, on every row; `90+` from 90.
- `session_number` and `days_since_first_session` count all modules, from the patient's first session.
- Parameters are extra rows with `metric_key` = `param:<key>`.
- Left out: name, date of birth, calendar dates, patient ID, stop reason, notes.

**Report**: one HTML file for printing on A4, without links to other files. The name appears only if the therapist includes it; such a file stays readable in `Exports` until someone deletes it. Very long notes continue on a second page.

**Backup**: a zip of `identity`, `sessions` and `settings`, without `Exports` and older backups. Copy it to another disk: on the same one it does not help if the disk fails. The patient file stays encrypted in it; the sessions are readable. To restore, close the app and unpack the zip into an empty data folder.

## Limits
- **A lost passphrase cannot be recovered.** The names, dates of birth, consent and research salt are then gone. Sessions remain, but nobody can tell whose they are.
- **A guessable passphrase is weak protection.** The app only checks for 8 characters.
- **Session and settings files are pseudonymous, not encrypted.** They carry the patient ID. By default, other Windows accounts on the PC can usually read `%ProgramData%`. Use disk encryption and separate Windows accounts.
- **Notes are stored as typed.** A name written there ends up unencrypted in the session, clinical CSV, report and backup.
- **The research CSV is not anonymous.** Height, weight and age together may identify someone in a small clinic, and so may an unusual visit pattern. Movement data, which is not exported, can be personal too.
- **Session files have no protection against changes.** Only `patients.bin` does. Putting back an older copy of it is not detected.
- **While the app is unlocked**, names are in the PC's memory, and Windows may write memory to its page or hibernation file.
- **The app does not delete patients or sessions.** Deleting files by hand does not remove them from backups.
- Consent in the app is a yes or no. It replaces neither written consent nor ethics approval nor local data law.
