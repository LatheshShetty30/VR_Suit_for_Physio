using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PhysioVR.Contracts;

namespace PhysioVR.Storage
{
    public class WrongPassphraseException : Exception
    {
        public WrongPassphraseException() : base("Wrong passphrase, or the patient file was changed or damaged.") { }
    }

    /// <summary>
    /// Names, dates of birth and consent, in one encrypted file. Patients handed out are copies:
    /// a change counts only after Update. Create and Open take a moment (key derivation) and may run on another thread.
    /// </summary>
    public sealed class PatientRegistry
    {
        // 32 characters without 0/O and 1/I, so one random byte maps to each of them equally often.
        internal const string IdAlphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";

        sealed class Content
        {
            public string ResearchSalt;
            public List<Patient> Patients = new List<Patient>();
        }

        readonly string dataRoot;
        Vault vault;
        Content content;
        byte[] onDisk; // the file as this object last read or wrote it

        PatientRegistry(string dataRoot) => this.dataRoot = dataRoot;

        static string PathIn(string dataRoot) => Path.Combine(dataRoot, "identity", "patients.bin");
        static string PreviousIn(string dataRoot) => PathIn(dataRoot) + ".bak";

        // The .bak counts too: otherwise losing the main file would invite a new, empty registry over the old one.
        public static bool Exists(string dataRoot) => File.Exists(PathIn(dataRoot)) || File.Exists(PreviousIn(dataRoot));

        public static PatientRegistry Create(string dataRoot, string passphrase)
        {
            if (Exists(dataRoot)) throw new InvalidOperationException("A patient file already exists.");
            if (passphrase == null || passphrase.Length < 8) throw new ArgumentException("The passphrase needs at least 8 characters.");
            var registry = new PatientRegistry(dataRoot) { vault = Vault.Create(passphrase) };
            registry.Save(new Content { ResearchSalt = Convert.ToBase64String(Vault.Random(32)) });
            return registry;
        }

        public static PatientRegistry Open(string dataRoot, string passphrase)
        {
            string path = File.Exists(PathIn(dataRoot)) ? PathIn(dataRoot) : PreviousIn(dataRoot);
            var registry = new PatientRegistry(dataRoot) { onDisk = File.ReadAllBytes(path) };
            registry.OpenedFromPreviousCopy = path == PreviousIn(dataRoot);
            registry.vault = Vault.Open(registry.onDisk, passphrase, out byte[] plain);
            registry.content = Files.FromJson<Content>(Files.Utf8.GetString(plain));
            Array.Clear(plain, 0, plain.Length);
            return registry;
        }

        public string ResearchSalt => content.ResearchSalt;
        /// <summary>The patient file was missing, so the copy from before the last change was opened.</summary>
        public bool OpenedFromPreviousCopy { get; private set; }

        public IReadOnlyList<Patient> All => Copies(content.Patients);

        public IReadOnlyList<Patient> Search(string nameFragment)
        {
            string wanted = OneSpaced(nameFragment);
            return Copies(content.Patients.Where(p => p.Name.IndexOf(wanted, StringComparison.OrdinalIgnoreCase) >= 0));
        }

        public IReadOnlyList<Patient> Match(string name, DateTime dateOfBirth)
        {
            string wanted = OneSpaced(name);
            return Copies(content.Patients.Where(p =>
                p.DateOfBirth.Date == dateOfBirth.Date && p.Name.Equals(wanted, StringComparison.OrdinalIgnoreCase)));
        }

        public Patient Add(string name, DateTime dateOfBirth, double heightCm, double weightKg, bool researchConsent, Side affectedSide)
        {
            Patient patient = Checked(new Patient
            {
                Id = NewId(),
                Name = name,
                DateOfBirth = dateOfBirth,
                HeightCm = heightCm,
                WeightKg = weightKg,
                ResearchConsent = researchConsent,
                AffectedSide = affectedSide,
                CreatedUtc = DateTime.UtcNow
            });
            Save(With(content.Patients.Append(patient)));
            return Copy(patient);
        }

        public void Update(Patient patient)
        {
            if (patient == null) throw new ArgumentNullException(nameof(patient));
            Patient old = content.Patients.Find(p => p.Id == patient.Id) ?? throw new ArgumentException("Unknown patient.");
            Patient changed = Checked(patient);
            changed.CreatedUtc = old.CreatedUtc;
            Save(With(content.Patients.Select(p => p == old ? changed : p)));
        }

        Content With(IEnumerable<Patient> patients) =>
            new Content { ResearchSalt = content.ResearchSalt, Patients = patients.ToList() };

        // Memory changes only after the file did, so a failed save leaves both as they were.
        void Save(Content next)
        {
            string path = PathIn(dataRoot);
            if (File.Exists(path) && (onDisk == null || !File.ReadAllBytes(path).SequenceEqual(onDisk)))
                throw new IOException("The patient file was changed by another program. Close other copies of the app and open it again.");
            next.Patients.Sort((a, b) =>
            {
                int byName = StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
                return byName != 0 ? byName : string.CompareOrdinal(a.Id, b.Id);
            });
            byte[] plain = Files.Utf8.GetBytes(Files.ToJson(next));
            byte[] file = vault.Seal(plain);
            Array.Clear(plain, 0, plain.Length);
            Files.WriteAtomic(path, file, PreviousIn(dataRoot));
            onDisk = file;
            content = next;
        }

        // Also avoids the folder of a patient who is no longer in the registry, e.g. after restoring an old copy.
        string NewId()
        {
            while (true)
            {
                string id = "P-" + new string(Vault.Random(8).Select(b => IdAlphabet[b % IdAlphabet.Length]).ToArray());
                if (content.Patients.All(p => p.Id != id) && !Directory.Exists(Path.Combine(dataRoot, "sessions", id))) return id;
            }
        }

        /// <summary>A tidied copy, or an ArgumentException. The messages never repeat what was typed.</summary>
        static Patient Checked(Patient patient)
        {
            Patient p = Copy(patient);
            p.Name = OneSpaced(p.Name);
            // Without a time zone, or the date could move by a day on a PC with another one.
            p.DateOfBirth = DateTime.SpecifyKind(p.DateOfBirth.Date, DateTimeKind.Unspecified);
            if (p.Name.Length == 0) throw new ArgumentException("The name is empty.");
            if (p.DateOfBirth.Year < 1900 || p.DateOfBirth > DateTime.Today) throw new ArgumentException("The date of birth is not possible.");
            if (!(p.HeightCm >= 0 && p.HeightCm < 300)) throw new ArgumentException("The height is not possible.");
            if (!(p.WeightKg >= 0 && p.WeightKg < 1000)) throw new ArgumentException("The weight is not possible.");
            return p;
        }

        static string OneSpaced(string text) =>
            string.Join(" ", (text ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries));

        static IReadOnlyList<Patient> Copies(IEnumerable<Patient> patients) => patients.Select(Copy).ToList();

        static Patient Copy(Patient p) => new Patient
        {
            Id = p.Id,
            Name = p.Name,
            DateOfBirth = p.DateOfBirth,
            HeightCm = p.HeightCm,
            WeightKg = p.WeightKg,
            ResearchConsent = p.ResearchConsent,
            AffectedSide = p.AffectedSide,
            CreatedUtc = p.CreatedUtc
        };
    }
}
