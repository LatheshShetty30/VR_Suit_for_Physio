namespace PhysioVR.Core
{
    /// <summary>Fires once when a button has been held for the given time; releasing re-arms it.</summary>
    public sealed class HoldToConfirm
    {
        readonly double seconds;
        double held;
        bool fired;

        public HoldToConfirm(double seconds) => this.seconds = seconds;

        public bool Update(bool pressed, double deltaSeconds)
        {
            if (!pressed)
            {
                held = 0;
                fired = false;
                return false;
            }
            held += deltaSeconds;
            if (fired || held < seconds) return false;
            fired = true;
            return true;
        }
    }
}
