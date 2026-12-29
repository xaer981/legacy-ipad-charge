using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Shapes;

namespace LegacyIpadCharge.Gui;

internal sealed record DeviceStatus(ChargeTarget? Target, string Device, WindowsFilterStatus? Filter = null,
    string? Version = null, bool CanCharge = false, int? PortLimit = null, ChargeRequest? Request = null,
    string? Problem = null, bool TrialActive = false, bool AutomaticAllowed = true,
    FilterPlan? Plan = null, bool RuntimeReady = true, string? SetupProblem = null)
{
    internal bool MicrosoftWpd => Target?.MicrosoftWpd == true;

    internal string FilterSummary => Filter switch
    {
        WindowsFilterStatus.Missing => "Filter missing",
        WindowsFilterStatus.Incompatible => "Unverified filter",
        WindowsFilterStatus.Installed => "Filter installed",
        WindowsFilterStatus.Running when CanCharge => "Filter ready",
        WindowsFilterStatus.Running when Target is null => "Filter loaded",
        WindowsFilterStatus.Running => "Check filter",
        _ => "Checking…"
    };

    internal string Driver => Version is null ? FilterSummary : $"libusb-win32 {Version} · {FilterSummary}";
}

public partial class MainWindow
{
    private enum Tone { Neutral, Information, Good, Warning, Critical }

    private static string Number(int milli) => (milli / 1000m).ToString("0.0##", CultureInfo.InvariantCulture);
    private static string Amps(int milli) => Number(milli) + " A";
    private static Visibility VisibleIf(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    private (string Title, Tone Tone, string? Hint) Describe()
    {
        if (setupProgress is not null) return (setupProgress, Tone.Information, null);
        if (changingCharge) return ("Updating settings…", Tone.Information, null);
        if (actionError is not null) return ("Request failed", Tone.Critical, actionError);
        if (pendingSetup is not null && status.Target is null)
            return ("Waiting for iPad", Tone.Information, "Reconnect the same iPad to the same USB port.");
        if (status.Target is null)
        {
            if (status.Problem is not null) return ("Check USB connection", Tone.Warning, status.Problem);
            return ("Waiting for iPad", Tone.Neutral, "Connect one supported iPad with a USB data cable.");
        }
        if (status.TrialActive)
            return ("Charging trial in progress", Tone.Information,
                "The CLI will restore 0.5 A when the trial ends. Choose Restore to stop it now.");
        if (pendingSetup is not null)
            return ("Reconnect the iPad", Tone.Information, "Unplug the cable and reconnect it to the same USB port. The app will check again.");
        if (removalVerified == status.Target && status.Plan?.Step == FilterStep.Install)
            return ("Filter removed", Tone.Good, "Check that USB data still works with the original driver.");
        if (status.Plan?.Step == FilterStep.Finish)
            return ("Finish filter removal", Tone.Information, "The filter is no longer attached. Finish removing the recorded driver package.");
        if (!status.CanCharge)
            return status.Filter switch
            {
                WindowsFilterStatus.Missing when status.Plan?.Step == FilterStep.Install =>
                    ("Charging filter missing", Tone.Warning, "Setup keeps your current USB driver."),
                WindowsFilterStatus.Missing => ("Charging filter missing", Tone.Warning,
                    "Install the libusb-win32 filter for this iPad to change its charging limit. Keep the current USB driver."),
                WindowsFilterStatus.Installed => ("Reconnect the iPad", Tone.Warning,
                    "Unplug the cable and reconnect it to the same USB port to load the filter."),
                WindowsFilterStatus.Incompatible => ("Unverified charging filter", Tone.Warning,
                    "Charging requires the tested libusb-win32 1.4.0.2 x64 filter. Check the installed version in Device details."),
                _ => ("Check charging filter", Tone.Warning, status.Problem)
            };
        if (status.Request is { Trial: true })
            return ("Trial ended without a confirmed restore", Tone.Warning, "Restore 0.5 A or reconnect the iPad.");
        if (status.Problem is not null) return ("Check USB port", Tone.Warning, status.Problem);
        if (status.PortLimit is null && Raised)
            return ("Port rating unknown", Tone.Warning, "Restore 0.5 A before confirming this USB connection.");
        if (status.PortLimit is null)
            return ("Confirm the USB port", Tone.Warning, "Choose a limit supported by the port, cable and adapter, then confirm the rating.");
        if (status.PortLimit < 1000)
            return ("Standard limit only", Tone.Warning, "No higher setting fits the confirmed port rating.");
        if (status.MicrosoftWpd || telemetry?.NeedsAppleSetup == true)
            return (status.Request is null ? "Ready to apply a limit" : "Request sent · unverified",
                Tone.Information, "Live readings are unavailable. You can still change the limit and check charging on the iPad.");
        if (telemetry is null) return ("Reading the iPad…", Tone.Neutral, null);
        if (telemetry.LimitMa is not { } actual)
            return (status.Request is null ? "Live limit unavailable" : "Request sent · unverified",
                Tone.Information, telemetry.Message ?? "The iPad did not report its input limit.");
        if (actual > status.PortLimit)
            return ("Check the reported limit", Tone.Warning, "The iPad reports a limit above the confirmed rating. Restore 0.5 A and check your connection.");
        if (status.Request is { } sent && actual != sent.LimitMa)
            return ("Limit not confirmed", Tone.Warning, $"Requested {Amps(sent.LimitMa)}. The iPad reports {Amps(actual)}.");
        return actual > 500
            ? ("Higher USB limit active", telemetry.BatteryMa is > 0 ? Tone.Good : Tone.Information, null)
            : ("Standard USB limit", Tone.Information, null);
    }

    private void RenderBattery()
    {
        var current = telemetry?.BatteryMa;
        var percent = telemetry?.BatteryPercent;
        BatteryCard.Visibility = VisibleIf(current.HasValue || percent.HasValue);
        BatteryLevel.Text = percent.HasValue ? $"{percent}%" : "—";
        BatteryBar.Visibility = VisibleIf(percent.HasValue);
        BatteryBar.Value = percent ?? 0;
        BatteryCurrent.Text = current is int ma
            ? ma.ToString("+0;−0;0", CultureInfo.InvariantCulture) + " mA" : "—";
        var (label, brush) = current switch
        {
            > 0 => ("Charging", "SystemFillColorSuccessBrush"),
            < 0 => ("Discharging", "SystemFillColorCautionBrush"),
            0 => ("Idle", "TextFillColorSecondaryBrush"),
            null => ("Unavailable", "TextFillColorSecondaryBrush")
        };
        BatteryStatus.Text = label;
        BatteryDot.SetResourceReference(Shape.FillProperty, brush);
        BatteryBar.SetResourceReference(Control.ForegroundProperty, brush);
    }

    private void RenderLimitHint(bool busy)
    {
        string? hint = null;
        if (!busy && status.CanCharge && status.PortLimit is { } rating &&
            CurrentLimit.Items.Cast<ComboBoxItem>().Any(item => !item.IsEnabled))
        {
            hint = $"Saved port rating · {Amps(rating)}\n" +
                (Raised ? "Select Restore 0.5 A first.\n" : "") +
                "Open Device details → Change port rating…\n" +
                "Confirm the lowest verified rating.";
        }

        foreach (ComboBoxItem item in CurrentLimit.Items)
            item.ToolTip = item.IsEnabled ? null : hint;
        CurrentLimit.ToolTip = CurrentLimit.IsEnabled ? null : hint;
        AutomationProperties.SetHelpText(CurrentLimit, hint ?? "");
    }

    internal void Render()
    {
        var connected = status.Target is not null;
        DeviceText.Text = status.Device;
        DeviceImage.IsEnabled = connected;
        DeviceImage.Opacity = connected ? 1 : .45;
        ConnectionText.Text = status.MicrosoftWpd ? "Connected · Microsoft WPD" : connected ? "Connected" : "Offline";
        ConnectionDot.SetResourceReference(Shape.FillProperty, connected ? "SystemFillColorSuccessBrush" : "TextFillColorSecondaryBrush");
        var (title, tone, hint) = Describe();
        SummaryText.Text = title;
        var (glyph, brush, background) = tone switch
        {
            Tone.Good => ("", "SystemFillColorSuccessBrush", "SystemFillColorSuccessBackgroundBrush"),
            Tone.Warning => ("\uE7BA", "SystemFillColorCautionBrush", "SystemFillColorCautionBackgroundBrush"),
            Tone.Critical => ("\uEA39", "SystemFillColorCriticalBrush", "SystemFillColorCriticalBackgroundBrush"),
            Tone.Information => ("\uE946", "AccentTextFillColorPrimaryBrush", "SystemFillColorNeutralBackgroundBrush"),
            _ => ("\uE88E", "TextFillColorSecondaryBrush", "SystemFillColorNeutralBackgroundBrush")
        };
        SuccessIcon.Visibility = VisibleIf(tone == Tone.Good);
        StatusIcon.Visibility = VisibleIf(tone != Tone.Good);
        StatusIcon.Text = glyph;
        StatusIcon.SetResourceReference(TextBlock.ForegroundProperty, brush);
        SummaryText.SetResourceReference(TextBlock.ForegroundProperty, brush);

        // A successful host request is never evidence of the iPad's live limit.
        var reading = telemetry?.LimitMa;
        var fallback = reading is null && status.Request is not null;
        var displayed = reading ?? status.Request?.LimitMa;
        LimitLabel.Text = fallback ? "Last request" : "Reported limit";
        ReportedLimit.Text = displayed is { } limit ? Number(limit) : "—";
        LimitUnit.Visibility = VisibleIf(displayed.HasValue);
        SupplyVoltage.Text = telemetry?.SupplyMv is { } mv ? Number(mv) : "—";
        VoltageUnit.Visibility = VisibleIf(telemetry?.SupplyMv is not null);
        RenderBattery();

        var help = connected && (status.MicrosoftWpd || telemetry?.NeedsAppleSetup == true);
        AppleSetupHelp.Visibility = VisibleIf(help);
        FilterSetupHelp.Visibility = VisibleIf(connected && !status.CanCharge);
        if (settingsError is not null) background = "SystemFillColorCriticalBackgroundBrush";
        Notice.SetResourceReference(Border.BackgroundProperty, background);
        var message = string.Join(Environment.NewLine, new[] { settingsError, hint }.OfType<string>());
        MessageText.Text = message;
        MessageText.Visibility = VisibleIf(message.Length != 0);
        var setupVisible = RenderFilterSetup();
        Notice.Visibility = VisibleIf(setupVisible || help || message.Length != 0 || FilterSetupHelp.Visibility == Visibility.Visible);

        PortText.Text = status.PortLimit is { } max ? $"Port rated for {Amps(max)}" : "Port unconfirmed";
        ControlsCard.Visibility = VisibleIf(status.CanCharge);
        var editing = confirmationTarget is not null;
        var busy = changingCharge || editing || status.TrialActive || pendingSetup is not null;
        var rated = status.PortLimit >= Limit;
        var canConfirm = status.CanCharge && status.Target?.PortPath is not null && !Raised;
        Confirmation.Visibility = VisibleIf(editing);
        ChangeRating.Visibility = VisibleIf(!busy && canConfirm && status.PortLimit is not null);
        ConfirmPortButton.Visibility = VisibleIf(!editing && canConfirm && status.PortLimit is null);
        ConfirmPortButton.IsEnabled = canConfirm && !busy;
        CurrentLimit.IsEnabled = !busy && status.CanCharge && status.PortLimit is not < 1000;
        RenderLimitHint(busy);
        var retry = status.Request?.LimitMa == Limit && reading.HasValue && reading != Limit;
        EnableLabel.Text = (retry ? "Re_apply " : "_Apply ") + Amps(Limit);
        AutomationProperties.SetName(EnableButton, EnableLabel.Text.Replace("_", ""));
        EnableButton.Visibility = VisibleIf(!editing && !status.TrialActive && rated && (displayed != Limit || retry || actionError is not null));
        EnableButton.IsEnabled = !busy && status.CanCharge && rated && EnableButton.Visibility == Visibility.Visible;
        RestoreButton.Visibility = VisibleIf(!editing && (Raised || reading is null || actionError is not null || !rated && !canConfirm));
        RestoreButton.IsEnabled = !changingCharge && status.CanCharge;

        var savedHere = automatic?.Matches(status.Target) == true;
        var canSet = status.CanCharge && status.AutomaticAllowed && status.Target is { Arrival: > 0, PortPath: not null } && rated;
        AutomaticCheckbox.IsChecked = savedHere;
        AutomaticCheckbox.IsEnabled = !busy && (savedHere || automatic is null && canSet);
        ClearAutomatic.Visibility = VisibleIf(automatic is not null && !savedHere);
        ClearAutomatic.IsEnabled = !busy;
        AutomaticText.Text = automatic switch
        {
            _ when !status.AutomaticAllowed => "Unavailable on virtual or unidentified PCs.",
            null => "",
            { } saved when !connected => $"{Amps(saved.LimitMa)} saved for a specific iPad and port.",
            { } saved when !savedHere => $"{Amps(saved.LimitMa)} saved for another connection.",
            { } saved when status.Request is { } request && (request.Trial || request.LimitMa != saved.LimitMa)
                => $"{Amps(saved.LimitMa)} saved · Paused until you reconnect.",
            { } saved when status.Request is null && !saved.CanApply(status)
                => $"{Amps(saved.LimitMa)} · Paused until the filter and port are ready.",
            { } saved => $"{Amps(saved.LimitMa)} saved for this iPad and port."
        };
        AutomaticText.Visibility = VisibleIf(AutomaticText.Text.Length != 0);
        FilterSummary.Text = status.FilterSummary;
        DriverText.Text = status.Driver;
        UsbIdText.Text = status.Target is { } target && UsbIdentity.Parse(target.InstanceId) is { } id
            ? $"{id.Vendor:X4}:{id.Product:X4}" : "—";
        TelemetryText.Text = status.MicrosoftWpd ? "Unavailable with Microsoft WPD" :
            telemetry?.Message ?? (!connected ? "Waiting for iPad" : telemetry is null ? "Checking…" : "Available");
        ModeText.Text = status.Request is { } command
            ? $"{Amps(command.LimitMa)} at {command.SentAt.ToLocalTime():T}" + (command.Trial ? " · Trial" : "") : "None for this connection";
        RefreshButton.IsEnabled = !busy;
        var detail = displayed is { } value ? $"{LimitLabel.Text} · {Amps(value)}" : status.Device;
        if (telemetry?.BatteryPercent is not null)
            detail += $" · {BatteryLevel.Text}";
        if (telemetry?.BatteryMa is not null)
            detail += $" · {BatteryStatus.Text} {BatteryCurrent.Text}";
        tray?.Update(title, detail,
            RestoreButton.IsEnabled ? status.Target : null, changingCharge);
    }
}
