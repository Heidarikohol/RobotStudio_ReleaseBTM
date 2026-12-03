using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using ABB.Robotics.RobotStudio;

namespace RobotStudio_PauseResume
{
    /// <summary>
    /// Adjustable VR thresholds: how close the controller tip (touch) or the laser hit point (laser) must be
    /// to a robot button for GRIP / TRIGGER to press it.
    ///
    /// Changed from the ribbon ("VR" group) and saved per Windows user in
    ///   %APPDATA%\RobotControlAddin\settings.ini
    /// (shared by the v1 and v2 add-ins). The file can also be edited by hand while RobotStudio is closed, e.g.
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

        private static readonly string FilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RobotControlAddin", "settings.ini");

        private static volatile Distances _current = new Distances(DefaultTouchCm, DefaultLaserCm);

        /// <summary>Touch threshold in metres (RobotStudio API units).</summary>
        public static double TouchRadius { get { return _current.TouchCm / 100.0; } }

        /// <summary>Laser threshold in metres (RobotStudio API units).</summary>
        public static double LaserRadius { get { return _current.LaserCm / 100.0; } }

        public static double TouchCm { get { return _current.TouchCm; } }
        public static double LaserCm { get { return _current.LaserCm; } }

        /// <summary>Reads the settings file (defaults if missing or unreadable).</summary>
        public static void Load()
        {
            double touch = DefaultTouchCm;
            double laser = DefaultLaserCm;
            try
            {
                if (File.Exists(FilePath))
                {
                    foreach (string line in File.ReadAllLines(FilePath))
                    {
                        string[] pair = line.Split(new[] { '=' }, 2);
                        double value;
                        if (pair.Length != 2 ||
                            !double.TryParse(pair[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                            continue;

                        if (pair[0].Trim() == TouchKey) touch = Clamp(value);
                        else if (pair[0].Trim() == LaserKey) laser = Clamp(value);
                    }
                }
            }
            catch (Exception ex)
            {
                AddinUtil.Log("Could not read VR settings (" + ex.Message + "); using defaults.", LogMessageSeverity.Warning);
            }

            _current = new Distances(touch, laser);
        }

        public static void SetTouchCm(double cm)
        {
            _current = new Distances(Clamp(cm), _current.LaserCm);
            Save();
            AddinUtil.Log("VR touch distance set to " + Format(_current.TouchCm) + " cm.");
        }

        public static void SetLaserCm(double cm)
        {
            _current = new Distances(_current.TouchCm, Clamp(cm));
            Save();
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

        private static double Clamp(double cm)
        {
            if (double.IsNaN(cm)) return DefaultTouchCm;
            return Math.Max(MinCm, Math.Min(MaxCm, cm));
        }

        private static void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllLines(FilePath, new[]
                {
                    "# Robot Control add-in settings (distances in centimetres, " + Format(MinCm) + " to " + Format(MaxCm) + ")",
                    TouchKey + "=" + Format(_current.TouchCm),
                    LaserKey + "=" + Format(_current.LaserCm),
                });
            }
            catch (Exception ex)
            {
                AddinUtil.Log("Could not save VR settings: " + ex.Message, LogMessageSeverity.Warning);
            }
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
