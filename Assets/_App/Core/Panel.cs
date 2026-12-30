using System.Globalization;
using UnityEngine;

namespace PhysioVR.Core
{
    abstract class Panel
    {
        public Station Station;
        public RectTransform Root;
        public abstract string Title { get; }

        protected Clinic Clinic => Station.Clinic;
        protected bool Locked => Station.Session.InSession;

        public abstract void Build();
        /// <summary>Choices or the session state changed.</summary>
        public virtual void Redraw() { }
        /// <summary>A few times a second.</summary>
        public virtual void Tick() { }

        protected static string Number(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
    }
}
