using System;
using System.Collections.Generic;
using System.Globalization;

namespace RobotStudio_PauseResume
{
    /// <summary>
    /// Adjustable VR thresholds: how close the controller tip (touch) or the laser hit point (laser) must be
    /// to a robot button for GRIP / TRIGGER to press it.
    ///
    /// Changed from the ribbon ("VR" group) and saved per Windows user in settings.ini (see <see cref="SettingsFile"/>):
    ///   VrTouchDistanceCm=5
    ///   VrLaserDistanceCm=3.5
    ///
    /// Thread-safe: the VR handler reads the values every frame from RobotStudio's VR loop.
    /// No dependency on the VR API, so the ribbon works even where VR is not available.
    /// </summary>
    internal static class VrSettings
    {
        public const double DefaultTouchCm = 5.0;
        public const double DefaultLaserCm = 3.5;
        public const double MinCm = 0.5;
        public const double MaxCm = 50.0;

        private const string TouchKey = "VrTouchDistanceCm";
        private const string LaserKey = "VrLaserDistanceCm";

        private static volatile Distances _current = new Distances(DefaultTouchCm, DefaultLaserCm);

        /// <summary>Touch threshold in metres (RobotStudio API units).</summary>
        public static double TouchRadius { get { return _current.TouchCm / 100.0; } }

        /// <summary>Laser threshold in metres (RobotStudio API units).</summary>
        public static double LaserRadius { get { return _current.LaserCm / 100.0; } }

        public static double TouchCm { get { return _current.TouchCm; } }
        public static double LaserCm { get { return _current.LaserCm; } }

        /// <summary>Reads the saved distances (defaults if missing or unreadable). GUI thread.</summary>
        public static void Load()
        {
            _current = new Distances(Read(TouchKey, DefaultTouchCm), Read(LaserKey, DefaultLaserCm));
        }

        public static void SetTouchCm(double cm)
        {
            _current = new Distances(Clamp(cm), _current.LaserCm);
            SettingsFile.Set(TouchKey, Format(_current.TouchCm));
            AddinUtil.Log("VR touch distance set to " + Format(_current.TouchCm) + " cm.");
        }

        public static void SetLaserCm(double cm)
        {
            _current = new Distances(_current.TouchCm, Clamp(cm));
            SettingsFile.Set(LaserKey, Format(_current.LaserCm));
            AddinUtil.Log("VR laser distance set to " + Format(_current.LaserCm) + " cm.");
        }

        /// <summary>Choices offered in the ribbon, always including the current value.</summary>
        public static double[] Choices(double[] standard, double current)
        {
            var values = new List<double>(standard);
            if (!values.Contains(current)) values.Add(current);
            values.Sort();
            return values.ToArray();
        }

        public static string Format(double cm)
        {
            return cm.ToString("0.##", CultureInfo.InvariantCulture);
        }

        private static double Read(string key, double fallback)
        {
            double value;
            string raw = SettingsFile.Get(key);
            return raw != null && double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
                   !double.IsNaN(value)
                ? Clamp(value)
                : fallback;
        }

        private static double Clamp(double cm)
        {
            return Math.Max(MinCm, Math.Min(MaxCm, cm));
        }

        private sealed class Distances
        {
            public Distances(double touchCm, double laserCm)
            {
                TouchCm = touchCm;
                LaserCm = laserCm;
            }

            public double TouchCm { get; private set; }
            public double LaserCm { get; private set; }
        }
    }
}
