using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ABB.Robotics.RobotStudio;

namespace RobotStudio_PauseResume
{
    /// <summary>
    /// Per-user key=value settings in %APPDATA%\RobotControlAddin\settings.ini, shared by the Robot Control and
    /// Robot Pause/Resume add-ins: VR distances, status-ring colours, and the default status-ring placement per
    /// robot model. Hand-editable while RobotStudio is closed. GUI thread.
    /// </summary>
    internal static class SettingsFile
    {
        public static readonly string FilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RobotControlAddin", "settings.ini");

        private static Dictionary<string, string> _values;

        public static string Get(string key)
        {
            EnsureLoaded();
            string value;
            return _values.TryGetValue(key, out value) ? value : null;
        }

        /// <summary>Stores a value (null removes the key) and writes the file.</summary>
        public static void Set(string key, string value)
        {
            EnsureLoaded();
            if (value == null) _values.Remove(key);
            else _values[key] = value;
            Write();
        }

        private static void EnsureLoaded()
        {
            if (_values != null) return;

            _values = new Dictionary<string, string>(StringComparer.Ordinal);
            try
            {
                if (!File.Exists(FilePath)) return;
                foreach (string line in File.ReadAllLines(FilePath))
                {
                    if (line.TrimStart().StartsWith("#")) continue;
                    string[] pair = line.Split(new[] { '=' }, 2);
                    if (pair.Length == 2 && pair[0].Trim().Length > 0) _values[pair[0].Trim()] = pair[1].Trim();
                }
            }
            catch (Exception ex)
            {
                AddinUtil.Log("Could not read settings (" + ex.Message + "); using defaults.", LogMessageSeverity.Warning);
            }
        }

        private static void Write()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                var lines = new List<string>
                {
                    "# Robot Control add-in settings (shared by the Robot Control and Robot Pause/Resume add-ins).",
                    "# Distances in cm, colours as #RRGGBB. Edit only while RobotStudio is closed.",
                };
                lines.AddRange(_values.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "=" + p.Value));
                File.WriteAllLines(FilePath, lines);
            }
            catch (Exception ex)
            {
                AddinUtil.Log("Could not save settings: " + ex.Message, LogMessageSeverity.Warning);
            }
        }
    }
}
