using System;
using System.Runtime.CompilerServices;
using System.Threading;
using ABB.Robotics.RobotStudio;

namespace RobotStudio_PauseResume
{
    /// <summary>
    /// Thread helpers and Output-window logging.
    /// Rule used throughout the add-in: RobotStudio objects (station, graphics, simulator, logger)
    /// are touched only on the GUI thread; controller (PC SDK) calls are made only on background
    /// threads. The GUI thread is never blocked waiting for the controller.
    /// </summary>
    internal static class AddinUtil
    {
        private const string LogCategory = "Robot Pause/Resume";

        public static bool IsMainThread
        {
            get { return Thread.CurrentThread == RobotStudioAPI.MainThread; }
        }

        /// <summary>Runs the action on the GUI thread (immediately if already on it). Errors are logged.</summary>
        public static void RunOnMain(Action action)
        {
            Action safe = () =>
            {
                try { action(); }
                catch (Exception ex) { WriteLog("Internal error: " + ex.Message, LogMessageSeverity.Error); }
            };

            if (IsMainThread) safe();
            else RobotStudioAPI.RunOnMainThread(safe);
        }

        /// <summary>
        /// <c>await AddinUtil.SwitchToMain();</c> continues the async method on the GUI thread,
        /// whatever thread the previous await resumed on.
        /// </summary>
        public static MainThreadAwaitable SwitchToMain()
        {
            return new MainThreadAwaitable();
        }

        /// <summary>Writes to the RobotStudio Output window, from any thread.</summary>
        public static void Log(string message, LogMessageSeverity severity = LogMessageSeverity.Information)
        {
            if (IsMainThread) WriteLog(message, severity);
            else RobotStudioAPI.RunOnMainThread(() => WriteLog(message, severity));
        }

        private static void WriteLog(string message, LogMessageSeverity severity)
        {
            try { Logger.AddMessage(new LogMessage(message, LogCategory, severity)); }
            catch { /* logging must never take RobotStudio down */ }
        }

        public struct MainThreadAwaitable : INotifyCompletion
        {
            public MainThreadAwaitable GetAwaiter() { return this; }
            public bool IsCompleted { get { return IsMainThread; } }
            public void OnCompleted(Action continuation) { RobotStudioAPI.RunOnMainThread(continuation); }
            public void GetResult() { }
        }
    }
}
