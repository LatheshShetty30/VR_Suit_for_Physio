using System;

namespace PhysioVR.Modules.Balance
{
    /// <summary>
    /// Horizontal head sway over one unbroken recording, in centimetres. Samples are weighted by their
    /// frame time, so uneven frames do not bias the result. Head movement only, not centre of pressure.
    /// </summary>
    public sealed class SwayStats
    {
        const double ChiSquare95 = 5.991; // 95 % point of chi-square with two degrees of freedom

        double weight, sumX, sumZ, sumXX, sumZZ, sumXZ, lastX, lastZ;
        bool hasLast;

        public double PathCm { get; private set; }
        public double MeanX => weight > 0 ? sumX / weight : 0;
        public double MeanZ => weight > 0 ? sumZ / weight : 0;
        public double RmsMlCm => Math.Sqrt(VarianceX);
        public double RmsApCm => Math.Sqrt(VarianceZ);

        /// <summary>Area of the ellipse expected to hold 95 % of the positions if they are normally distributed.</summary>
        public double AreaCm2
        {
            get
            {
                if (weight <= 0) return 0;
                double covariance = sumXZ / weight - MeanX * MeanZ;
                return Math.PI * ChiSquare95 * Math.Sqrt(Math.Max(0, VarianceX * VarianceZ - covariance * covariance));
            }
        }

        double VarianceX => weight > 0 ? Math.Max(0, sumXX / weight - MeanX * MeanX) : 0;
        double VarianceZ => weight > 0 ? Math.Max(0, sumZZ / weight - MeanZ * MeanZ) : 0;

        public void Add(double xCm, double zCm, double deltaSeconds)
        {
            if (hasLast) PathCm += Math.Sqrt((xCm - lastX) * (xCm - lastX) + (zCm - lastZ) * (zCm - lastZ));
            lastX = xCm;
            lastZ = zCm;
            hasLast = true;

            double w = Math.Max(0, deltaSeconds);
            weight += w;
            sumX += w * xCm;
            sumZ += w * zCm;
            sumXX += w * xCm * xCm;
            sumZZ += w * zCm * zCm;
            sumXZ += w * xCm * zCm;
        }

        public void Reset()
        {
            weight = sumX = sumZ = sumXX = sumZZ = sumXZ = PathCm = 0;
            hasLast = false;
        }
    }
}
