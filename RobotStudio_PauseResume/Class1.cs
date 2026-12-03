using System;
using ABB.Robotics.RobotStudio;
using ABB.Robotics.RobotStudio.Environment;

namespace RobotStudio_PauseResume
{
    /// <summary>
    /// Add-in entry point for v2 (Pause/Resume): builds the "Robot Pause/Resume" ribbon tab.
    /// All command IDs use the "PauseResume." prefix so they never clash with the v1 add-in.
    /// </summary>
    public class Class1
    {
        private static MotionLock _motionLock;
        private static RobotButtons _robotButtons;
        private static StatusRing _statusRing;

        public static void AddinMain()
        {
            try
            {
                _motionLock = new MotionLock();
                _statusRing = new StatusRing();
                _robotButtons = new RobotButtons(_motionLock, _statusRing);
                // The status ring shows the lock state (the arm itself is never coloured).
                _motionLock.StateChanged += _statusRing.ShowState;
                _statusRing.Changed += _motionLock.RefreshIndicator;

                VrSettings.Load(); // before the ribbon, so the VR dropdowns show the saved distances
                CreateRibbon();
                _motionLock.Initialize();
                _statusRing.Initialize();
                _robotButtons.Initialize();
                StartVrSupport();
            }
            catch (Exception ex)
            {
                AddinUtil.Log("Robot Pause/Resume add-in failed to start: " + ex.Message, LogMessageSeverity.Error);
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
            RibbonTab tab = new RibbonTab("PauseResume.Tab", "Robot Pause/Resume");
            UIEnvironment.RibbonTabs.Add(tab);

            RibbonGroup group = new RibbonGroup("PauseResume.Group", "Motion Control");
            tab.Groups.Add(group);

            // Lock (Pause): hold the robot where it is and remember the position.
            CommandBarButton lockButton = new CommandBarButton("PauseResume.Lock", "Lock (Pause)");
            lockButton.DefaultEnabled = true;
            group.Controls.Add(lockButton);
            group.SetControlLayout(lockButton, RibbonControlLayout.Large);
            lockButton.ExecuteCommand += (sender, e) => _motionLock.RequestLock();
            lockButton.UpdateCommandUI += (sender, e) => e.Enabled = !_motionLock.IsBusy;

            // Release (Continue): allow motion and continue the rest of the program.
            CommandBarButton releaseButton = new CommandBarButton("PauseResume.Release", "Release (Continue)");
            releaseButton.DefaultEnabled = true;
            group.Controls.Add(releaseButton);
            group.SetControlLayout(releaseButton, RibbonControlLayout.Large);
            releaseButton.ExecuteCommand += (sender, e) => _motionLock.RequestRelease();
            releaseButton.UpdateCommandUI += (sender, e) =>
                e.Enabled = _motionLock.HasStation && !_motionLock.IsBusy && _motionLock.State != LockState.Released;

            // Robot Buttons: clickable Lock / Release domes on the robot (shared positions with v1).
            RibbonGroup robotGroup = new RibbonGroup("PauseResume.RobotButtons", "Robot Buttons");
            tab.Groups.Add(robotGroup);

            AddPlacementButton(robotGroup, "PauseResume.SetLockSpot", "Set Lock Button", RobotButtonKind.Lock);
            AddPlacementButton(robotGroup, "PauseResume.SetReleaseSpot", "Set Release Button", RobotButtonKind.Release);

            CommandBarButton removeButton = new CommandBarButton("PauseResume.RemoveSpots", "Remove Buttons");
            removeButton.DefaultEnabled = true;
            robotGroup.Controls.Add(removeButton);
            robotGroup.SetControlLayout(removeButton, RibbonControlLayout.Small);
            removeButton.ExecuteCommand += (sender, e) => _robotButtons.RemoveAll();
            removeButton.UpdateCommandUI += (sender, e) => e.Enabled = _robotButtons.HasButtons;

            // Status Ring: a red / green ring on the robot instead of colouring the whole arm.
            RibbonGroup ringGroup = new RibbonGroup("PauseResume.StatusRing", "Status Ring");
            tab.Groups.Add(ringGroup);

            CommandBarButton placeRing = AddRingButton(ringGroup, "PauseResume.PlaceRing", "Place Ring",
                RibbonControlLayout.Large, () => _robotButtons.BeginRingPlacement(), () => _robotButtons.HasStation);
            placeRing.UpdateCommandUI += (sender, e) => e.Checked = _robotButtons.PlacingRing; // pressed while waiting

            AddRingButton(ringGroup, "PauseResume.RingBigger", "Bigger", RibbonControlLayout.Small, _statusRing.Bigger, () => _statusRing.HasRing);
            AddRingButton(ringGroup, "PauseResume.RingSmaller", "Smaller", RibbonControlLayout.Small, _statusRing.Smaller, () => _statusRing.HasRing);
            AddRingButton(ringGroup, "PauseResume.RingTurn", "Turn", RibbonControlLayout.Small, _statusRing.Turn, () => _statusRing.HasRing);
            AddRingButton(ringGroup, "PauseResume.RingThicker", "Thicker", RibbonControlLayout.Small, _statusRing.Thicker, () => _statusRing.HasRing);
            AddRingButton(ringGroup, "PauseResume.RingThinner", "Thinner", RibbonControlLayout.Small, _statusRing.Thinner, () => _statusRing.HasRing);
            AddRingButton(ringGroup, "PauseResume.RingRemove", "Remove Ring", RibbonControlLayout.Small, _statusRing.Remove, () => _statusRing.HasRing);
            AddRingButton(ringGroup, "PauseResume.RingUp", "Move Up", RibbonControlLayout.Small, _statusRing.MoveUp, () => _statusRing.HasRing);
            AddRingButton(ringGroup, "PauseResume.RingDown", "Move Down", RibbonControlLayout.Small, _statusRing.MoveDown, () => _statusRing.HasRing);
            AddRingButton(ringGroup, "PauseResume.RingLeft", "Left", RibbonControlLayout.Small, _statusRing.MoveLeft, () => _statusRing.HasRing);
            AddRingButton(ringGroup, "PauseResume.RingRight", "Right", RibbonControlLayout.Small, _statusRing.MoveRight, () => _statusRing.HasRing);
            AddRingButton(ringGroup, "PauseResume.RingForward", "Forward", RibbonControlLayout.Small, _statusRing.MoveForward, () => _statusRing.HasRing);
            AddRingButton(ringGroup, "PauseResume.RingBack", "Back", RibbonControlLayout.Small, _statusRing.MoveBack, () => _statusRing.HasRing);

            // Ring Colors: pick the locked / released colours from the Windows colour palette (saved per user).
            RibbonGroup colorGroup = new RibbonGroup("PauseResume.RingColors", "Ring Colors");
            tab.Groups.Add(colorGroup);
            AddRingButton(colorGroup, "PauseResume.LockedColor", "Locked Color...", RibbonControlLayout.Large, _statusRing.ChooseLockedColor, () => true);
            AddRingButton(colorGroup, "PauseResume.ReleasedColor", "Released Color...", RibbonControlLayout.Large, _statusRing.ChooseReleasedColor, () => true);
            AddRingButton(colorGroup, "PauseResume.ResetColors", "Reset Colors", RibbonControlLayout.Small, _statusRing.ResetColors, () => true);

            // VR: how close the controller (touch) or its laser dot must be to a robot button.
            RibbonGroup vrGroup = new RibbonGroup("PauseResume.VR", "VR");
            tab.Groups.Add(vrGroup);
            AddDistanceCombo(vrGroup, "PauseResume.VrTouchDistance", "Touch distance",
                new[] { 1.0, 2.0, 3.0, 4.0, 5.0, 6.0, 8.0, 10.0, 15.0, 20.0 }, VrSettings.TouchCm, VrSettings.SetTouchCm);
            AddDistanceCombo(vrGroup, "PauseResume.VrLaserDistance", "Laser distance",
                new[] { 1.0, 2.0, 3.0, 3.5, 5.0, 8.0, 10.0, 15.0 }, VrSettings.LaserCm, VrSettings.SetLaserCm);
        }

        /// <summary>A dropdown of distances in cm; the current (saved) value is always one of the choices.</summary>
        private static void AddDistanceCombo(RibbonGroup group, string id, string caption, double[] standard,
                                             double current, Action<double> apply)
        {
            double[] values = VrSettings.Choices(standard, current);
            CommandBarComboBox combo = new CommandBarComboBox(id);
            combo.Caption = caption;
            foreach (double value in values)
                combo.Items.Add(new CommandBarComboBoxItem(VrSettings.Format(value) + " cm"));
            combo.SelectedIndex = Array.IndexOf(values, current);
            group.Controls.Add(combo);

            combo.SelectionChanged += (sender, e) =>
            {
                int index = combo.SelectedIndex;
                if (index >= 0 && index < values.Length) apply(values[index]);
            };
        }

        private static CommandBarButton AddRingButton(RibbonGroup group, string id, string caption, RibbonControlLayout layout,
                                                      Action execute, Func<bool> enabled)
        {
            CommandBarButton button = new CommandBarButton(id, caption);
            button.DefaultEnabled = true;
            group.Controls.Add(button);
            group.SetControlLayout(button, layout);
            button.ExecuteCommand += (sender, e) => execute();
            button.UpdateCommandUI += (sender, e) => e.Enabled = enabled();
            return button;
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
