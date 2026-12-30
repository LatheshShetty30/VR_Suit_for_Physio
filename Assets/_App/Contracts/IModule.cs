namespace PhysioVR.Contracts
{
    /// <summary>
    /// What the core asks of a therapy module. A module scene has one IModule on a root object.
    /// Results and live metrics join this interface when the first module measures something.
    /// </summary>
    public interface IModule
    {
        void Begin(UnityEngine.Pose eyes);
        void Pause();
        void Resume();
        void Stop();
    }
}
