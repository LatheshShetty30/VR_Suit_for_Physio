using System.Collections.Generic;

namespace PhysioVR.Contracts
{
    /// <summary>
    /// What the core asks of a therapy module. A module scene has one IModule on a root object.
    /// Begin can be called again after Stop, so it must reset everything.
    /// </summary>
    public interface IModule
    {
        IReadOnlyList<ParameterSpec> Parameters { get; }
        bool IsComplete { get; }       // true once the planned exercise is done
        string PatientPrompt { get; }  // short instruction shown to the patient

        void Begin(ModuleContext context);
        void Tick(in FrameInput world); // only while running
        void Pause();
        void Resume();
        void Stop();                   // removes the content; results stay readable

        IReadOnlyList<Metric> Metrics();
    }
}
