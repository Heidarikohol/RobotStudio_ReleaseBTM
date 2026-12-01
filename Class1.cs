
using System;
using System.Drawing;
using ABB.Robotics.RobotStudio;
using ABB.Robotics.RobotStudio.Environment;
using ABB.Robotics.RobotStudio.Stations;
using ABB.Robotics.Controllers;
using ABB.Robotics.Controllers.Discovery;
using ABB.Robotics.Controllers.RapidDomain;

namespace RobotStudio_ReleaseBTM
{
    public class Class1
    {
        private static bool isLocked = false;

        public static void AddinMain()
        {
            RibbonTab tab = new RibbonTab(
                "ReleaseBTM.Tab", "Robot Control");

            UIEnvironment.RibbonTabs.Add(tab);

            RibbonGroup group = new RibbonGroup(
                "ReleaseBTM.Group", "Motion Control");

            tab.Groups.Add(group);

            // Lock Robot button
            CommandBarButton lockButton = new CommandBarButton(
                "ReleaseBTM.Lock", "Lock Robot");

            lockButton.DefaultEnabled = true;

            group.Controls.Add(lockButton);

            group.SetControlLayout(
                lockButton, RibbonControlLayout.Large);

            lockButton.ExecuteCommand += LockRobot;

            // Release Robot button
            CommandBarButton releaseButton = new CommandBarButton(
                "ReleaseBTM.Button", "Release Robot");

            releaseButton.DefaultEnabled = true;

            group.Controls.Add(releaseButton);

            group.SetControlLayout(
                releaseButton, RibbonControlLayout.Large);

            releaseButton.ExecuteCommand += ReleaseRobot;

            Log("Robot Control Add-In Loaded");
        }

        // Find only the intended virtual controller
        private static Controller ConnectVirtualController()
        {
            NetworkScanner scanner = new NetworkScanner();

            scanner.Scan();

            ControllerInfo target = null;

            foreach (ControllerInfo info
                in scanner.GetControllers())
            {
                if (info.IsVirtual &&
                    info.SystemName == "Controller1")
                {
                    if (target != null)
                    {
                        throw new InvalidOperationException(
                            "Multiple matching controllers found.");
                    }

                    target = info;
                }
            }

            if (target == null)
            {
                throw new InvalidOperationException(
                    "Virtual Controller1 not found.");
            }

            return Controller.Connect(
                target,
                ConnectionType.RobotStudio,
                true);
        }

        // Lock Robot
        private static void LockRobot(
            object sender, ExecuteCommandEventArgs e)
        {
            try
            {
                using (Controller controller =
                    ConnectVirtualController())
                {
                    controller.Rapid.Stop(
                        StopMode.Immediate);
                }

                isLocked = true;

                SetRobotColor(true);

                Log("Virtual RAPID stop requested.");
            }
            catch (Exception ex)
            {
                Log("LOCK FAILED: " + ex.Message);
            }
        }

        // Release Robot
        private static void ReleaseRobot(
            object sender, ExecuteCommandEventArgs e)
        {
            try
            {
                if (!isLocked)
                {
                    Log("No active software lock.");
                    return;
                }

                isLocked = false;

                SetRobotColor(false);

                Log("Visual lock released.");
                Log("Start simulation separately.");
            }
            catch (Exception ex)
            {
                Log("RELEASE FAILED: " + ex.Message);
            }
        }

        // Change robot appearance
        private static void SetRobotColor(bool locked)
        {
            Station station = Station.ActiveStation;

            if (station == null)
            {
                Log("No active station found.");
                return;
            }

            foreach (GraphicComponent component
                in station.GraphicComponents)
            {
                if (component is Mechanism robot)
                {
                    robot.Highlight(locked, Color.Red);
                }
            }
        }

        // Output message helper
        private static void Log(string message)
        {
            Logger.AddMessage(
                new LogMessage(message));
        }
    }
}
