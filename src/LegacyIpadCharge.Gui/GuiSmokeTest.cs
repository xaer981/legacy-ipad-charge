using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace LegacyIpadCharge.Gui;

// Exercise the packaged window without loading it, starting the timer or touching USB.
internal static class GuiSmokeTest
{
    internal static void Run()
    {
        var window = new MainWindow();
        Check(!window.EnableButton.IsEnabled && !window.RestoreButton.IsEnabled && window.AutomaticCheckbox.IsChecked != true, "initial state");
        var active = ParsePower("""
            <key>Voltage</key><integer>4001</integer>
            <key>CurrentCapacity</key><integer>3016</integer><key>MaxCapacity</key><integer>5200</integer>
            <key>InstantAmperage</key><integer>177</integer>
            <key>AdapterDetails</key><dict><key>AdapterVoltage</key><integer>5000</integer>
            <key>Amperage</key><integer>2000</integer></dict>
            """);
        Check(active is { LimitMa: 2000, SupplyMv: 5000, BatteryMa: 177, BatteryPercent: 58 }, "USB and battery fields");
        var target = new ChargeTarget(@"USB\VID_05AC&PID_12A2\TEST", "PORT", 1);
        var ready = new DeviceStatus(target, "iPad 2 GSM", WindowsFilterStatus.Running, "1.4.0.2", true, 2000);
        var requested = ready with { Request = new(target, 2000, false, DateTimeOffset.UtcNow) };
        var baseline = new UsbTelemetry(500, 5000);

        CheckChargingLimits(window, ready, target);
        window.SetStatus(requested);
        window.ShowTelemetry(AppleUsbTelemetry.MissingSupport);
        Check(window.AppleSetupHelp.Visibility == Visibility.Visible && window.LimitLabel.Text == "Last request" &&
            window.SummaryText.Text.Contains("unverified") && window.RestoreButton.IsEnabled, "missing Apple libraries");
        window.ShowTelemetry(active);
        Check(window.AppleSetupHelp.Visibility == Visibility.Collapsed && window.LimitLabel.Text == "Reported limit" &&
            window.ReportedLimit.Text == "2.0" && window.SupplyVoltage.Text == "5.0" &&
            !window.EnableButton.IsEnabled && window.RestoreButton.IsEnabled, "active");
        CheckBattery(window);
        window.ShowTelemetry(baseline);
        Check(window.SummaryText.Text == "Limit not confirmed" && window.Notice.Visibility == Visibility.Visible &&
            window.EnableButton.IsEnabled, "different live limit");
        CheckKey(window.EnableButton, "A", "Reapply 2.0 A");
        CheckKey(window.RestoreButton, "R", "Restore 0.5 A");
        var wpdTarget = target with { MicrosoftWpd = true };
        var wpd = ready with { Target = wpdTarget };
        var automatic = new AutomaticCharge(target.InstanceId, target.PortPath!, 2000, MicrosoftWpd: true);
        window.SetStatus(wpd with { Filter = WindowsFilterStatus.Missing, CanCharge = false });
        window.ShowTelemetry(active);
        Check(window.FilterSetupHelp.Visibility == Visibility.Visible && !window.EnableButton.IsEnabled &&
            window.ControlsCard.Visibility == Visibility.Collapsed && window.AppleSetupHelp.Visibility == Visibility.Visible &&
            window.ReportedLimit.Text == "—" && window.SupplyVoltage.Text == "—" &&
            window.BatteryCard.Visibility == Visibility.Collapsed, "WPD setup without stale readings");
        window.SetStatus(wpd with { PortLimit = null });
        window.Render();
        Check(window.ConfirmPortButton.IsEnabled && !window.EnableButton.IsEnabled && window.RestoreButton.IsEnabled &&
            !window.AutomaticCheckbox.IsEnabled, "WPD unconfirmed port");
        CheckKey(window.ConfirmPortButton, "C", "Confirm port…");
        window.SetStatus(wpd);
        window.Render();
        Check(window.SummaryText.Text == "Ready to apply a limit" && window.AutomaticCheckbox.IsEnabled &&
            window.EnableButton.IsEnabled && window.ControlsCard.Visibility == Visibility.Visible &&
            window.FilterSetupHelp.Visibility == Visibility.Collapsed && window.FilterSummary.Text == "Filter ready" &&
            window.ConnectionText.Text.Contains("Microsoft WPD") && window.TelemetryText.Text.Contains("Microsoft WPD"),
            "WPD charging controls without a telemetry callback");
        CheckKey(window.EnableButton, "A", "Apply 2.0 A");
        CheckKey(window.StartupCheckbox, "S", "Start with Windows");
        CheckKey(window.AutomaticCheckbox, "N", "Apply automatically");
        CheckKey(window.DetailsButton, "D", "Device details");
        window.DetailsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CheckKey(window.RefreshButton, "F", "Refresh");
        window.DetailsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(automatic.CanApply(wpd with { Target = wpdTarget with { Arrival = 2 } }) &&
            !automatic.CanApply(ready) && !automatic.CanApply(wpd with { PortLimit = 1500 }) &&
            !automatic.CanApply(wpd with { CanCharge = false }) &&
            !automatic.CanApply(wpd with { Target = wpdTarget with { PortPath = "OTHER" } }) &&
            !automatic.CanApply(wpd with { Target = wpdTarget with { Arrival = null } }) &&
            !automatic.CanApply(wpd with { Target = wpdTarget with { Arrival = 0 } }), "WPD automatic charging");
        var guest = wpd with { AutomaticAllowed = false };
        window.SetStatus(guest);
        window.Render();
        Check(!automatic.CanApply(guest) && !window.AutomaticCheckbox.IsEnabled &&
            window.AutomaticText.Text.Contains("virtual") && window.EnableButton.IsEnabled &&
            window.RestoreButton.IsEnabled, "manual controls in guests");
        Check(AutomaticCharge.IsPhysicalModel("ASUS", "Desktop", "AMI") &&
            AutomaticCharge.IsPhysicalModel("Microsoft Corporation", "Surface Laptop", "Microsoft") &&
            !AutomaticCharge.IsPhysicalModel("Microsoft Corporation", "Virtual Machine", null) &&
            !AutomaticCharge.IsPhysicalModel("QEMU", "Standard PC", "SeaBIOS") &&
            !AutomaticCharge.IsPhysicalModel("innotek GmbH", "VirtualBox", null) &&
            !AutomaticCharge.IsPhysicalModel("VMware, Inc.", "VMware7,1", null) &&
            !AutomaticCharge.IsPhysicalModel(null, null, null), "virtual machine detection");
        var trial = wpd with { Request = new(wpdTarget, 1000, true, DateTimeOffset.UtcNow), TrialActive = true };
        window.SetStatus(trial);
        window.Render();
        Check(!automatic.CanApply(trial) && window.SummaryText.Text == "Charging trial in progress" &&
            window.ReportedLimit.Text == "1.0" && window.ControlsCard.Visibility == Visibility.Visible &&
            !window.EnableButton.IsEnabled && !window.AutomaticCheckbox.IsEnabled &&
            !window.CurrentLimit.IsEnabled && window.FilterSetupHelp.Visibility == Visibility.Collapsed, "CLI trial");
        CheckKey(window.RestoreButton, "R", "Restore 0.5 A");
        window.SetStatus(trial with { TrialActive = false });
        window.Render();
        Check(window.SummaryText.Text.Contains("without a confirmed restore") &&
            window.RestoreButton.IsEnabled, "interrupted CLI trial");
        var wpdRequested = wpd with { Request = new(wpdTarget, 2000, false, DateTimeOffset.UtcNow) };
        window.SetStatus(wpdRequested);
        window.Render();
        Check(window.LimitLabel.Text == "Last request" && window.ReportedLimit.Text == "2.0" &&
            window.SummaryText.Text.Contains("unverified") && window.RestoreButton.IsEnabled &&
            window.SuccessIcon.Visibility == Visibility.Collapsed && window.SupplyVoltage.Text == "—", "WPD request");
        var restored = wpd with { Request = new(wpdTarget, 500, false, DateTimeOffset.UtcNow) };
        Check(!automatic.CanApply(restored) && !automatic.CanApply(wpdRequested), "existing requests take priority");
        Check(automatic.CanApply(wpd with { Target = wpdTarget with { Arrival = 3 } }),
            "automatic charging resumes on subsequent connections");
        window.SetStatus(restored);
        window.Render();
        Check(window.LimitLabel.Text == "Last request" && window.ReportedLimit.Text == "0.5" &&
            window.EnableButton.IsEnabled && window.ChangeRating.Visibility == Visibility.Visible, "WPD restore");
        window.SetStatus(requested with { Request = requested.Request! with { LimitMa = 1500 } });
        window.ShowTelemetry(active with { LimitMa = 1500 });
        Check(window.CurrentLimit.SelectedIndex == 1 && window.SuccessIcon.Visibility == Visibility.Visible &&
            !window.EnableButton.IsEnabled, "limit changed by another command");
        window.SetStatus(ready);
        window.ShowTelemetry(baseline);
        CheckKey(window.EnableButton, "A", "Apply 1.5 A");
        window.SetStatus(ready with { PortLimit = 1000 });
        window.ShowTelemetry(active);
        Check(window.SummaryText.Text == "Check the reported limit" && window.RestoreButton.IsEnabled &&
            window.CurrentLimit.SelectedIndex == 0, "live reading exceeds rating");

        window.SetStatus(ready with { PortLimit = null });
        window.ShowTelemetry(active);
        Check(!window.ConfirmPortButton.IsEnabled && !window.EnableButton.IsEnabled &&
            window.RestoreButton.IsEnabled, "restore before changing the rating");
        window.ShowTelemetry(baseline);
        Check(window.ConfirmPortButton.IsEnabled && !window.EnableButton.IsEnabled &&
            !window.AutomaticCheckbox.IsEnabled && window.RestoreButton.IsEnabled, "unconfirmed port");
        window.ConfirmPortButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(window.Confirmation.Visibility == Visibility.Visible && !window.EnableButton.IsEnabled, "confirm before applying");
        window.SetStatus(ready with { PortLimit = 1000, Target = target with { Arrival = 2 } });
        window.ShowTelemetry(baseline);
        Check(window.Confirmation.Visibility == Visibility.Collapsed && window.CurrentLimit.SelectedIndex == 0 &&
            !((ComboBoxItem)window.CurrentLimit.Items[2]).IsEnabled && window.EnableButton.IsEnabled, "lower port rating");
        CheckKey(window.EnableButton, "A", "Apply 1.0 A");

        window.SetStatus(ready with { CanCharge = false, Filter = WindowsFilterStatus.Missing, Version = null });
        window.ShowTelemetry(baseline);
        Check(window.FilterSetupHelp.Visibility == Visibility.Visible && !window.EnableButton.IsEnabled &&
            window.ReportedLimit.Text == "0.5", "telemetry without filter");
        window.SetStatus(ready with { CanCharge = false, Filter = WindowsFilterStatus.Incompatible, Version = "1.2.6.0" });
        window.ShowTelemetry(baseline);
        Check(window.DriverText.Text.Contains("1.2.6.0") && !window.RestoreButton.IsEnabled &&
            window.ControlsCard.Visibility == Visibility.Collapsed && window.ReportedLimit.Text == "0.5", "other filter");
        window.ShowTelemetry(active);
        window.SetStatus(new(null, "No iPad connected", WindowsFilterStatus.Missing));
        window.Render();
        Check(!window.RestoreButton.IsEnabled && window.ControlsCard.Visibility == Visibility.Collapsed &&
            window.ReportedLimit.Text == "—" && window.BatteryCard.Visibility == Visibility.Collapsed, "disconnected");
        window.Page.Measure(new Size(570, double.PositiveInfinity));
        Check(!window.IsLoaded && window.Icon is not null, "standalone resources");
        CheckSetup(window, wpd, wpdTarget);
        CheckSession();
        CheckCloseOptions(window);
    }

    private static void CheckChargingLimits(MainWindow window, DeviceStatus ready, ChargeTarget target)
    {
        var unknown = ready with { PortLimit = null };
        var rated = ready with { PortLimit = 2400 };
        var automatic = new AutomaticCharge(target.InstanceId, target.PortPath!, 2400);
        Check(automatic.CanApply(rated) && !automatic.CanApply(ready) && !automatic.CanApply(unknown),
            "automatic 2.4 A respects the port rating");

        window.SetStatus(rated);
        window.ShowTelemetry(new(500, 5000));
        CheckKey(window.EnableButton, "A", "Apply 2.0 A");
        var maximum = (ComboBoxItem)window.CurrentLimit.Items[3];
        Check(maximum.IsEnabled && maximum.Tag is "2400" && maximum.ToolTip is null, "2.4 A available above the default");
        window.CurrentLimit.SelectedIndex = 3;
        window.Render();
        CheckKey(window.EnableButton, "A", "Apply 2.4 A");
        Check(window.EnableButton.IsEnabled && window.AutomaticCheckbox.IsEnabled &&
            window.Confirmation.Visibility == Visibility.Collapsed && window.Notice.Visibility == Visibility.Collapsed,
            "same controls for a verified 2.4 A connection");
        window.SetStatus(rated with { Request = new(target, 2400, false, DateTimeOffset.UtcNow) });
        window.ShowTelemetry(new(2400, 5000));
        Check(window.ReportedLimit.Text == "2.4" && !window.EnableButton.IsEnabled && window.RestoreButton.IsEnabled &&
            window.Notice.Visibility == Visibility.Collapsed, "2.4 A active");

        window.SetStatus(ready);
        window.ShowTelemetry(new(2000, 5000));
        Check(!maximum.IsEnabled && ToolTipService.GetShowOnDisabled(maximum) && maximum.ToolTip is string raised &&
            raised.Contains("2.0 A") && raised.Contains("Restore 0.5 A") && raised.Contains("Device details → Change port rating…") &&
            AutomationProperties.GetHelpText(window.CurrentLimit) == raised &&
            ((ComboBoxItem)window.CurrentLimit.SelectedItem).ToolTip is null, "disabled limit explains restore and rating");
        window.ShowTelemetry(new(500, 5000));
        Check(!maximum.IsEnabled && window.CurrentLimit.SelectedIndex == 2 && maximum.ToolTip is string restored &&
            !restored.Contains("Restore") && restored.Contains("Change port rating") &&
            window.ChangeRating.Visibility == Visibility.Visible, "restored port goes straight to the rating");
        window.SetStatus(ready with { PortLimit = 500 });
        window.Render();
        Check(!window.CurrentLimit.IsEnabled && ToolTipService.GetShowOnDisabled(window.CurrentLimit) &&
            window.CurrentLimit.ToolTip is string standard && standard.Contains("0.5 A"), "entire limit selector disabled");
        window.SetStatus(unknown);
        window.CurrentLimit.SelectedIndex = 3;
        window.Render();
        Check(maximum.ToolTip is null && window.CurrentLimit.ToolTip is null &&
            AutomationProperties.GetHelpText(window.CurrentLimit) == "", "no stale hint on an unconfirmed port");
        window.ConfirmPortButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(window.Confirmation.Visibility == Visibility.Visible && !window.EnableButton.IsEnabled &&
            window.VerifiedLimit.SelectedItem is ComboBoxItem { Tag: "2400" }, "standard port confirmation for 2.4 A");
    }

    private static UsbTelemetry ParsePower(string properties)
    {
        using var xml = new MemoryStream(Encoding.UTF8.GetBytes($"""
            <plist><dict><key>Status</key><string>Success</string><key>Diagnostics</key><dict>
            <key>IORegistry</key><dict>{properties}</dict></dict></dict></plist>
            """));
        return AppleUsbTelemetry.Parse(xml);
    }

    private static void CheckBattery(MainWindow window)
    {
        Check(window.BatteryCard.Visibility == Visibility.Visible && window.BatteryLevel.Text == "58%" &&
            window.BatteryBar.Value == 58 && window.BatteryCurrent.Text == "+177 mA" &&
            window.BatteryStatus.Text == "Charging", "charging battery");
        window.ShowTelemetry(ParsePower("""
            <key>IsCharging</key><true/><key>Amperage</key><integer>2000</integer>
            <key>InstantAmperage</key><integer>18446744073709551451</integer>
            <key>AdapterDetails</key><dict><key>Current</key><integer>2000</integer></dict>
            """));
        Check(window.BatteryStatus.Text == "Discharging" && window.BatteryCurrent.Text == "−165 mA" &&
            window.BatteryLevel.Text == "—" && window.SummaryText.Text == "Higher USB limit active" &&
            window.SuccessIcon.Visibility == Visibility.Collapsed, "discharge despite confirmed limit and iOS flag");
        window.ShowTelemetry(ParsePower("""
            <key>InstantAmperage</key><integer>0</integer>
            <key>CurrentCapacity</key><integer>0</integer><key>MaxCapacity</key><integer>100</integer>
            """));
        Check(window.BatteryStatus.Text == "Idle" && window.BatteryCurrent.Text == "0 mA" &&
            window.BatteryLevel.Text == "0%", "zero readings");
        window.ShowTelemetry(ParsePower("""
            <key>CurrentCapacity</key><integer>100</integer><key>MaxCapacity</key><integer>100</integer>
            <key>IsCharging</key><true/><key>Amperage</key><integer>2000</integer>
            """));
        Check(window.BatteryLevel.Text == "100%" && window.BatteryStatus.Text == "Unavailable" &&
            window.BatteryCurrent.Text == "—", "missing battery current");
        window.ShowTelemetry(ParsePower("""
            <key>InstantAmperage</key><integer>18446744073709551616</integer>
            <key>CurrentCapacity</key><integer>8</integer><key>MaxCapacity</key><integer>0</integer>
            """));
        Check(window.BatteryCard.Visibility == Visibility.Collapsed && window.BatteryLevel.Text == "—",
            "invalid battery readings clear the card");
        Check(ParsePower("""
            <key>InstantAmperage</key><integer>-14</integer>
            <key>CurrentCapacity</key><integer>101</integer><key>MaxCapacity</key><integer>100</integer>
            """) is { BatteryMa: -14, BatteryPercent: null }, "signed discharge and invalid capacity");
    }

    private static void CheckCloseOptions(MainWindow window)
    {
        Check(DesktopSettings.CurrentCommand == $"\"{Environment.ProcessPath}\" --startup", "tray startup command");
        Check(window.ClosePreference.SelectedIndex == (int)CloseAction.Ask, "ask before closing");
        var dismissed = new ClosePrompt();
        Check(dismissed.Remember.IsChecked == false && dismissed.KeepButton.IsDefault, "default tray choice");
        // WPF can report Enter instead of Y for a default button. Test the mnemonic separately.
        dismissed.KeepButton.IsDefault = false;
        CheckKey(dismissed.KeepButton, "Y", "Yes, keep in tray");
        CheckKey(dismissed.ExitButton, "N", "No, exit");
        CheckKey(dismissed.Remember, "R", "Remember my choice");
        dismissed.Close();
        Check(dismissed.Choice == CloseAction.Ask, "dismissing the prompt keeps the window open");

        var folder = Directory.CreateTempSubdirectory("legacy-ipad-close-");
        try
        {
            var settings = new DesktopSettings(folder.FullName);
            Check(settings.LoadCloseAction() == CloseAction.Ask, "first close");
            foreach (var choice in new[] { CloseAction.Tray, CloseAction.Exit })
            {
                var dialog = new ClosePrompt();
                var button = choice == CloseAction.Tray ? dialog.KeepButton : dialog.ExitButton;
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(dialog.Choice == choice, "close prompt response");
                settings.SaveCloseAction(choice);
                Check(new DesktopSettings(folder.FullName).LoadCloseAction() == choice, "remember close choice");
            }
            settings.SaveCloseAction(CloseAction.Ask);
            Check(settings.LoadCloseAction() == CloseAction.Ask, "reset close preference");
            File.WriteAllText(Path.Combine(folder.FullName, "CloseAction.txt"), "invalid");
            Check(settings.LoadCloseAction() == CloseAction.Ask, "invalid preference falls back to asking");
        }
        finally
        {
            File.Delete(Path.Combine(folder.FullName, "CloseAction.txt"));
            folder.Delete();
        }
    }

    private static void CheckSession()
    {
        var nonce = Guid.NewGuid();
        var plan = new FilterPlan(FilterStep.Remove, new string('A', 64), "rollback.clixml");
        using var shared = FilterWorker.CreateSession(nonce, plan, null);
        Check(FilterWorker.ReadSession(nonce, plan) is null, "removal session");
        try
        {
            FilterWorker.ReadSession(nonce, plan with { Key = new string('B', 64) });
            throw new InvalidOperationException("Accepted a different device after elevation.");
        }
        catch (IOException error) when (error.Message.Contains("changed")) { }
        var install = new FilterPlan(FilterStep.Install, new string('C', 64), null);
        var id = Guid.NewGuid();
        using var damaged = FilterWorker.CreateSession(id, install, new byte[FilterPackage.Length]);
        try
        {
            FilterWorker.ReadSession(id, install);
            throw new InvalidOperationException("Accepted a corrupted driver package.");
        }
        catch (IOException error) when (error.Message.Contains("SHA-256")) { }
    }

    private static void CheckSetup(MainWindow window, DeviceStatus ready, ChargeTarget target)
    {
        var missing = ready with
        {
            Filter = WindowsFilterStatus.Missing, CanCharge = false, Plan = new(FilterStep.Install, "mock", null)
        };
        window.SetStatus(missing);
        window.Render();
        Check(window.SetupButton.Visibility == Visibility.Visible && window.SetupButton.IsEnabled &&
            window.SetupMessage.Text.Contains("SHA-256") && !window.EnableButton.IsEnabled, "offer filter setup");
        window.SetupCanceled(FilterStep.Install);
        window.Render();
        Check(window.SetupMessage.Text.Contains("Filter installation canceled.") && window.SetupButton.IsEnabled,
            "retry canceled installation");
        window.SetStatus(missing with { RuntimeReady = false });
        window.Render();
        Check(!window.SetupButton.IsEnabled && window.RuntimeHelp.Visibility == Visibility.Visible, "runtime required");
        window.WaitForReconnect(target, SetupResult.Installed);
        window.SetStatus(missing with { Filter = WindowsFilterStatus.Installed, Plan = null });
        window.Render();
        Check(window.SummaryText.Text == "Reconnect the iPad" && !window.SetupButton.IsEnabled, "wait for setup");
        window.SetStatus(new(null, "No iPad connected"));
        window.Render();
        Check(window.SummaryText.Text == "Waiting for iPad", "setup offline");
        var next = target with { Arrival = 2 };
        var installed = ready with { Target = next, Plan = new(FilterStep.Remove, "mock", "rollback.clixml") };
        window.SetStatus(installed);
        window.Render();
        Check(window.SetupMessage.Text.Contains("Filter ready") && window.RollbackPath.Text == "rollback.clixml" &&
            !window.RemoveFilterButton.IsEnabled, "restore first without telemetry");
        window.SetStatus(installed with { Request = new(next, 2000, false, DateTimeOffset.UtcNow) });
        window.Render();
        Check(!window.RemoveFilterButton.IsEnabled && window.RemovalHint.Text.Contains("Restore"), "active charging");
        window.SetStatus(installed with { Request = new(next, 500, false, DateTimeOffset.UtcNow) });
        window.Render();
        Check(window.RemoveFilterButton.IsEnabled, "remove after restore");
        window.SetupCanceled(FilterStep.Remove);
        window.Render();
        Check(window.SetupMessage.Text == "Filter removal canceled." && window.RemoveFilterButton.IsEnabled,
            "retry canceled removal");
        window.WaitForReconnect(next, SetupResult.Detached);
        var finishing = installed with { CanCharge = false, Plan = new(FilterStep.Finish, "mock", "rollback.clixml") };
        window.SetStatus(finishing);
        window.Render();
        Check(!window.SetupButton.IsEnabled && !window.RemoveFilterButton.IsEnabled, "do not remove a loaded filter");
        window.SetStatus(finishing with { Target = next with { Arrival = 3 } });
        window.Render();
        Check(window.SetupButton.IsEnabled && window.SetupButton.Content.ToString() == "Finish removal…",
            "finish removal after replug");
        window.SetupCanceled(FilterStep.Finish);
        window.Render();
        Check(window.SetupMessage.Text.Contains("Cleanup canceled. Select Finish removal") && window.SetupButton.IsEnabled,
            "resume canceled cleanup");
        var reconnected = next with { Arrival = 3 };
        window.CheckRemoval(reconnected, missing with { Target = reconnected });
        window.Render();
        Check(window.SummaryText.Text == "Filter removed" && !window.EnableButton.IsEnabled, "verified removal");
        window.SetStatus(missing with { Plan = null });
        window.Render();
        Check(!window.SetupButton.IsEnabled && !window.RemoveFilterButton.IsEnabled &&
            window.FilterDetails.Visibility == Visibility.Collapsed, "unmanaged installation");
    }

    private static void CheckKey(Control control, string key, string name)
    {
        control.Measure(new Size(570, double.PositiveInfinity));
        var peer = UIElementAutomationPeer.CreatePeerForElement(control);
        Check(control.IsEnabled && control.Visibility == Visibility.Visible &&
            peer?.GetAccessKey() == key && peer.GetName() == name, $"{name} Alt+{key}");
    }

    private static void Check(bool success, string state)
    {
        if (!success)
            throw new InvalidOperationException($"GUI smoke test failed: {state}.");
    }
}
