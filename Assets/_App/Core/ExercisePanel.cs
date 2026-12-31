using System.Collections.Generic;
using PhysioVR.Contracts;
using UnityEngine.UI;

namespace PhysioVR.Core
{
    sealed class ExercisePanel : Panel
    {
        const int Rows = 14, PerRow = 3;

        public override string Title => "Exercise";

        readonly List<Button> modules = new List<Button>();
        readonly Text[] labels = new Text[Rows], ranges = new Text[Rows];
        readonly InputField[] fields = new InputField[Rows];
        readonly ParameterSpec[] specs = new ParameterSpec[Rows];
        Text heading, note;

        public override void Build()
        {
            var list = Station.Modules.Modules;
            for (int i = 0; i < list.Count; i++)
            {
                var module = list[i];
                modules.Add(Ui.Button(Root, i % PerRow * 248, i / PerRow * 48, 240, 42, module.title, Ui.Grey, () =>
                {
                    if (Station.Session.CanChooseModule) Station.Modules.Select(module);
                }));
            }
            float top = (list.Count + PerRow - 1) / PerRow * 48 + 8;
            heading = Ui.Label(Root, 0, top, 740, 26, "", 16);
            for (int i = 0; i < Rows; i++)
            {
                int row = i;
                float y = top + 30 + i * 30;
                labels[i] = Ui.Label(Root, 0, y + 4, 405, 26, "", 16);
                fields[i] = Ui.Field(Root, 410, y, 100, 28, InputField.ContentType.Standard, 8);
                fields[i].onEndEdit.AddListener(text => Edit(row, text));
                ranges[i] = Ui.Label(Root, 520, y + 4, 220, 26, "", 15);
            }
            note = Ui.Label(Root, 0, 572, 740, 40, "", 15);
        }

        void Edit(int row, string text)
        {
            var spec = specs[row];
            if (spec == null || Locked) return;
            if (Clinic.Patient != null && Clinic.TryNumber(text, out double value)) Clinic.SetParameter(spec, value);
            fields[row].text = Number(Clinic.Value(spec));
        }

        public override void Redraw()
        {
            var list = Station.Modules.Modules;
            for (int i = 0; i < modules.Count; i++)
            {
                modules[i].image.color = Station.Modules.Selected == list[i] ? Ui.Blue : Ui.Grey;
                modules[i].interactable = Station.Session.CanChooseModule;
            }

            note.text = Station.Modules.Selected != null ? Station.Modules.Selected.therapistNote : "";

            var all = new List<ParameterSpec>(Clinic.CoreSpecs);
            all.AddRange(Clinic.ModuleSpecs);
            heading.text = Clinic.Patient == null
                ? "Choose a patient to change settings. All values are placeholders: NEEDS CLINICIAN REVIEW"
                : "Settings for this patient. All values are placeholders: NEEDS CLINICIAN REVIEW";
            for (int i = 0; i < Rows; i++)
            {
                specs[i] = i < all.Count ? all[i] : null;
                bool used = specs[i] != null;
                labels[i].gameObject.SetActive(used);
                fields[i].gameObject.SetActive(used);
                ranges[i].gameObject.SetActive(used);
                if (!used) continue;
                labels[i].text = specs[i].Label;
                fields[i].text = Number(Clinic.Value(specs[i]));
                fields[i].interactable = Clinic.Patient != null && !Locked;
                ranges[i].text = $"{specs[i].Unit}  ({Number(specs[i].Min)} to {Number(specs[i].Max)})";
            }
        }
    }
}
