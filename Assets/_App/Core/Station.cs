using PhysioVR.Contracts;

namespace PhysioVR.Core
{
    /// <summary>The parts of the running app that the therapist screen works with.</summary>
    sealed class Station
    {
        public SessionControl Session;
        public Clinic Clinic;
        public ModuleHost Modules;
        public SessionRunner Runner;
        public FrameInput Frame;
        public readonly NeckRangeCapture Neck = new NeckRangeCapture();
        public System.Action<Cue> Sound = cue => { };
    }
}
