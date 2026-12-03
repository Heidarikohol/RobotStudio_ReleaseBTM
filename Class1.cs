using System;
using ABB.Robotics.RobotStudio;
using ABB.Robotics.RobotStudio.Environment;

namespace RobotStudio_ReleaseBTM
{
    /// <summary>
    /// Add-in entry point: builds the "Robot Control" ribbon tab and wires it to <see cref="MotionLock"/>.
    /// Ribbon IDs and captions are unchanged from the original version.
    /// </summary>
    public class Class1
    {
        private static MotionLock _motionLock;
        private static RobotButtons _robotButtons;

        public static void AddinMain()
        {
            try
            {
                _motionLock = new MotionLock();
                _robotButtons = new RobotButtons(_motionLock);
                CreateRibbon();
                _motionLock.Initialize();
                _robotButtons.Initialize();
                StartVrSupport();
            }
            catch (Exception ex)
            {
                AddinUtil.Log("Robot Control add-in failed to start: " + ex.Message, LogMessageSeverity.Error);
            }
        }

        /// <summary>
        /// VR uses RobotStudio's undocumented VR API. If this RobotStudio version lacks it, loading VrButtons
        /// throws here and only the VR buttons are disabled.
        /// </summary>
        private static void StartVrSupport()
        {
            try
            {
                VrButtons.Initialize(_robotButtons);
            }
            catch (Exception ex)
            {
                AddinUtil.Log("VR robot buttons are not available in this RobotStudio version (" + ex.GetType().Name +
                              "). Everything else works normally.", LogMessageSeverity.Warning);
            }
        }

        private static void CreateRibbon()
        {
            RibbonTab tab = new RibbonTab("ReleaseBTM.Tab", "Robot Control");
            UIEnvironment.RibbonTabs.Add(tab);

            RibbonGroup group = new RibbonGroup("ReleaseBTM.Group", "Motion Control");
            tab.Groups.Add(group);

            // Lock Robot: always available unless an operation is in progress (locking is fail-safe).
            CommandBarButton lockButton = new CommandBarButton("ReleaseBTM.Lock", "Lock Robot");
            lockButton.DefaultEnabled = true;
            group.Controls.Add(lockButton);
            group.SetControlLayout(lockButton, RibbonControlLayout.Large);
            lockButton.ExecuteCommand += (sender, e) => _motionLock.RequestLock();
            lockButton.UpdateCommandUI += (sender, e) => e.Enabled = !_motionLock.IsBusy;

            // Release Robot: only when a station is open, the robot is locked, and nothing is in progress.
            CommandBarButton releaseButton = new CommandBarButton("ReleaseBTM.Button", "Release Robot");
            releaseButton.DefaultEnabled = true;
            group.Controls.Add(releaseButton);
            group.SetControlLayout(releaseButton, RibbonControlLayout.Large);
            releaseButton.ExecuteCommand += (sender, e) => _motionLock.RequestRelease();
            releaseButton.UpdateCommandUI += (sender, e) =>
                e.Enabled = _motionLock.HasStation && !_motionLock.IsBusy && _motionLock.State != LockState.Released;

            // Robot Buttons: clickable Lock / Release spots on the robot itself in the 3D view.
            RibbonGroup robotGroup = new RibbonGroup("ReleaseBTM.RobotButtons", "Robot Buttons");
            tab.Groups.Add(robotGroup);

            AddPlacementButton(robotGroup, "ReleaseBTM.SetLockSpot", "Set Lock Button", RobotButtonKind.Lock);
            AddPlacementButton(robotGroup, "ReleaseBTM.SetReleaseSpot", "Set Release Button", RobotButtonKind.Release);

            CommandBarButton removeButton = new CommandBarButton("ReleaseBTM.RemoveSpots", "Remove Buttons");
            removeButton.DefaultEnabled = true;
            robotGroup.Controls.Add(removeButton);
            robotGroup.SetControlLayout(removeButton, RibbonControlLayout.Small);
            removeButton.ExecuteCommand += (sender, e) => _robotButtons.RemoveAll();
            removeButton.UpdateCommandUI += (sender, e) => e.Enabled = _robotButtons.HasButtons;
        }

        private static void AddPlacementButton(RibbonGroup group, string id, string caption, RobotButtonKind kind)
        {
            CommandBarButton button = new CommandBarButton(id, caption);
            button.DefaultEnabled = true;
            group.Controls.Add(button);
            group.SetControlLayout(button, RibbonControlLayout.Large);
            button.ExecuteCommand += (sender, e) => _robotButtons.BeginPlacement(kind);
            button.UpdateCommandUI += (sender, e) =>
            {
                e.Enabled = _robotButtons.HasStation;
                e.Checked = _robotButtons.Placing == kind; // shown pressed while waiting for the click
            };
        }
    }
}
