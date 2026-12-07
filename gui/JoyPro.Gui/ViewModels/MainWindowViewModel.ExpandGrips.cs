using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.DeviceReference;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;

namespace JoyPro.Gui.Models
{
    // (2.7.7) "Which grip do you fly the F/A-18C with?" in the Expand window: a connected base that takes several grips and
    // the ticked aircraft (one question for all of them when many are ticked).
    public sealed partial class ExpandGripQuestion : ObservableObject
    {
        public ExpandGripQuestion(string device, string deviceName, IReadOnlyList<string> aircraft, string aircraftText, IReadOnlyList<RefDevice> grips, string? gripId)
        {
            Device = device;
            DeviceName = deviceName;
            Aircraft = aircraft;
            AircraftText = aircraftText;
            Grips = grips;
            selectedGrip = grips.FirstOrDefault(g => string.Equals(g.Id, gripId, StringComparison.OrdinalIgnoreCase)) ?? grips.FirstOrDefault();
        }

        public string Device { get; }

        public string DeviceName { get; }

        public IReadOnlyList<string> Aircraft { get; }

        public string AircraftText { get; }

        public IReadOnlyList<RefDevice> Grips { get; }

        public string Question => Aircraft.Count > 1 ? T("Which grip do you fly the ticked aircraft with?") : T("Which grip do you fly the {0} with?", AircraftText);

        public string DeviceText => T("On the {0}", DeviceName);

        [ObservableProperty]
        private RefDevice? selectedGrip;

        public Action? Changed { get; set; }

        partial void OnSelectedGripChanged(RefDevice? value) => Changed?.Invoke();
    }
}

namespace JoyPro.Gui.ViewModels
{
    public partial class MainWindowViewModel
    {
        // More aircraft than this ticked: one question per base for all of them.
        private const int ExpandGripQuestionsPerAircraft = 4;

        public ObservableCollection<ExpandGripQuestion> ExpandGripQuestions { get; } = [];

        public bool HasExpandGripQuestions => ExpandGripQuestions.Count > 0;

        // The grips a connected base takes (its grip picked, else the model found), none for a device without a choice.
        private List<RefDevice> GripChoicesOf(string device)
        {
            try
            {
                string? id = BaseGripOf(device) ?? lastHudDevices.FirstOrDefault(h => SameDevice(h.Device, device))?.ModelId;
                RefDevice? model = string.IsNullOrEmpty(id) ? null : DeviceReferenceService.Catalog.Find(id);
                string baseId = model == null ? string.Empty : model.IsGrip ? model.Base : model.Id;
                return baseId.Length == 0 ? [] : DeviceReferenceService.Catalog.GripsOf(baseId);
            }
            catch (Exception)
            {
                return [];
            }
        }

        // The questions for the ticked targets: only bases whose owner swaps grips ("I swap grips on this base between
        // aircraft"); bases with "Always this grip" are not asked.
        private void RebuildExpandGripQuestions()
        {
            Dictionary<string, string> answered = ExpandGripQuestions.Where(q => q.SelectedGrip != null)
                .SelectMany(q => q.Aircraft.Select(a => (Key: q.Device + "@" + a, q.SelectedGrip!.Id)))
                .GroupBy(p => p.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);
            foreach (ExpandGripQuestion old in ExpandGripQuestions)
                old.Changed = null;
            ExpandGripQuestions.Clear();
            List<string> aircraft = ExpandTargetTokens().Select(NormalizeAircraft).Where(a => a.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (aircraft.Count > 0)
            {
                foreach (string device in ConnectedDevices.Where(d => d.Contains('{') && !IsPseudoDevice(d)))
                {
                    List<RefDevice> grips = GripChoicesOf(device);
                    if (grips.Count < 2 || !SwapsGrips(device) || aircraftGrips.Any(g => SameGripDevice(g.Device, device) && g.Aircraft == AlwaysAircraft))
                        continue;
                    IEnumerable<IReadOnlyList<string>> groups = aircraft.Count > ExpandGripQuestionsPerAircraft
                        ? [aircraft]
                        : aircraft.Select(a => (IReadOnlyList<string>)[a]);
                    foreach (IReadOnlyList<string> group in groups)
                    {
                        string first = group[0];
                        string? grip = answered.TryGetValue(device + "@" + first, out string? kept) ? kept : GripForAircraft(device, first);
                        string text = group.Count == 1 ? AircraftTitle(first) : string.Join(", ", group.Select(AircraftTitle));
                        ExpandGripQuestion question = new(device, DeviceDisplayName(device), group, text, grips, grip) { Changed = OnExpandGripChanged };
                        ExpandGripQuestions.Add(question);
                    }
                }
            }
            OnPropertyChanged(nameof(HasExpandGripQuestions));
        }

        // The aircraft's name as the target tree shows it.
        private string AircraftTitle(string aircraft) =>
            ExpandTargetTree.AllNodes().FirstOrDefault(n => string.Equals(n.Key, aircraft, StringComparison.OrdinalIgnoreCase))?.Title is { Length: > 0 } title ? title : aircraft;

        // Another grip: the plan made for the old one goes.
        private void OnExpandGripChanged()
        {
            if (HasExpandPlan && !ExpandApplied)
                ResetExpandPlan();
        }

        // "Always this grip": this grip on that base for every aircraft (kept in the profile, not asked again).
        [RelayCommand]
        private async Task AlwaysThisExpandGripAsync(ExpandGripQuestion? question)
        {
            if (question?.SelectedGrip == null)
                return;
            try
            {
                DeviceReferenceService.SetGrip(question.Device, question.SelectedGrip.Id);
            }
            catch (Exception)
            {
                // An unwritable grips file: the profile keeps the answer.
            }
            if (await SetAircraftGripAsync(question.Device, AlwaysAircraft, question.SelectedGrip.Id))
                ExpandStatus = T("{0}: this grip for every aircraft.", question.DeviceName);
            RebuildExpandGripQuestions();
            OnExpandGripChanged();
        }

        // The plan's --grip options: the grip each ticked aircraft is flown with (kept in the profile at Apply).
        private void AddExpandGripArguments(List<string> args)
        {
            foreach (ExpandGripQuestion question in ExpandGripQuestions.Where(q => q.SelectedGrip != null))
            {
                foreach (string aircraft in question.Aircraft)
                    args.AddRange(["--grip", question.Device + "@" + aircraft + "=" + question.SelectedGrip!.Id]);
            }
        }
    }
}
