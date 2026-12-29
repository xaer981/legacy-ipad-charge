using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security;
using System.Security.Principal;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Navigation;
using System.Windows.Threading;

namespace LegacyIpadCharge.Gui;

public partial class MainWindow : Window
{
    private readonly DesktopSettings settings;
    private readonly WindowsIpadSystem hardware;
    private readonly ChargingPaths paths;
    private readonly ChargeCommands charge;
    private readonly WindowsChargeCoordination coordination;
    private bool automaticAllowed;
    private readonly ChargeRequestState requests;
    private readonly StringWriter chargeErrors = new();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly SemaphoreSlim operations = new(1, 1);
    private AutomaticCharge? automatic;
    private ChargeTarget? lastAutoAttempt;
    private ChargeTarget? confirmationTarget;
    private DeviceStatus status = new(null, "Checking USB…");
    private UsbTelemetry? telemetry;
    private long nextTelemetryRead;
    private int telemetryGeneration;
    private bool readingTelemetry;
    private bool changingCharge;
    private string? actionError;
    private string? settingsError;
    private TrayIcon? tray;
    private CloseAction closeAction;
    private bool closePending;
    private bool exiting;
    private bool monitoring;

    public MainWindow()
    {
        InitializeComponent();
        foreach (ComboBoxItem item in CurrentLimit.Items)
        {
            ToolTipService.SetShowOnDisabled(item, true);
            ToolTipService.SetInitialShowDelay(item, 100);
        }
        SourceInitialized += (_, _) => FitToScreen();
        LocationChanged += (_, _) => FitToScreen(reposition: false);
        SizeChanged += (_, e) =>
        {
            if (e.NewSize.Height > e.PreviousSize.Height)
                FitToScreen();
        };
        paths = new ChargingPaths(Environment.SystemDirectory,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LegacyIpadCharge"),
            Path.GetTempPath());
        settings = new DesktopSettings(paths.UserData);
        requests = new ChargeRequestState(paths.UserData);
        hardware = new WindowsIpadSystem(paths);
        using var identity = WindowsIdentity.GetCurrent();
        coordination = new WindowsChargeCoordination(paths.ChargeLock, @"Local\LegacyIpadCharge-restore-" + identity.User!.Value);
        charge = new ChargeCommands(hardware, paths.UserData, coordination, "libusb0", TextWriter.Null, chargeErrors, requests);
        timer.Tick += async (_, _) => await RefreshAsync();
        Closed += (_, _) =>
        {
            monitoring = false;
            timer.Stop();
            tray?.Dispose();
            tray = null;
        };
    }

    // SizeToContent expands downwards when a notice or Device details opens.
    private void FitToScreen(bool reposition = true)
    {
        if (WindowState != WindowState.Normal || PresentationSource.FromVisual(this) is not HwndSource source)
            return;
        var area = System.Windows.Forms.Screen.FromHandle(source.Handle).WorkingArea;
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleY;
        MaxHeight = area.Height / scale;
        if (reposition && Top + ActualHeight > area.Bottom / scale)
            Top = Math.Max(area.Top / scale, area.Bottom / scale - ActualHeight);
    }

    private static int MilliAmps(ComboBoxItem item) => int.Parse((string)item.Tag, CultureInfo.InvariantCulture);

    private int Limit => MilliAmps((ComboBoxItem)CurrentLimit.SelectedItem);
    private bool Raised => status.Request is { LimitMa: > 500 } || telemetry?.LimitMa > 500;

    internal async void StartMonitoring(bool startInTray)
    {
        automaticAllowed = AutomaticCharge.PhysicalHost();
        try
        {
            var startup = DesktopSettings.StartupCommand();
            StartupCheckbox.IsChecked = startup is not null;
            if (startup is not null && !string.Equals(startup, DesktopSettings.CurrentCommand, StringComparison.OrdinalIgnoreCase))
                settingsError = "Turn Start with Windows off and back on to start this version in the tray.";
            automatic = settings.LoadAutomaticCharge();
            var theme = settings.LoadTheme();
            Appearance.SelectedIndex = theme switch { "Light" => 1, "Dark" => 2, _ => 0 };
            ApplyTheme(theme);
        }
        catch (Exception error) when (ExpectedFailure(error)) { settingsError = error.Message; }
        Appearance.SelectionChanged += AppearanceChanged;
        try { closeAction = settings.LoadCloseAction(); }
        catch (Exception error) when (ExpectedFailure(error)) { settingsError = error.Message; }
        ClosePreference.SelectedIndex = (int)closeAction;
        ClosePreference.SelectionChanged += ClosePreferenceChanged;
        try
        {
            tray = new TrayIcon(OpenWindow, RestoreAsync, ExitApp);
        }
        catch (Exception error) when (ExpectedFailure(error))
        {
            settingsError = $"Tray unavailable. Minimize will use the taskbar. {error.Message}";
            ClosePreference.IsEnabled = false;
        }
        monitoring = true;
        if (!startInTray || tray is null)
            Show();
        await RefreshAsync();
        if (monitoring)
            timer.Start();
    }

    internal void OpenWindow()
    {
        if (!IsVisible)
            Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (WindowState == WindowState.Minimized && tray is not null)
            Hide();
    }

    private async Task RefreshAsync(Action<ChargeTarget>? action = null, ChargeTarget? expected = null)
    {
        var manual = action is not null;
        if (manual)
        {
            if (changingCharge || expected is null || expected != status.Target)
                return;
            changingCharge = true;
            Render();
            await operations.WaitAsync();
        }
        else if (!operations.Wait(0))
            return;

        var automaticStarted = false;
        try
        {
            if (action is not null && expected is { } target)
                await ExecuteAsync(target, action);

            SetStatus(await Task.Run(ReadStatus));
            if (!changingCharge && pendingSetup is null && status.Target is { } attached &&
                automatic is { } saved && saved.CanApply(status) &&
                lastAutoAttempt != attached && monitoring)
            {
                automaticStarted = true;
                changingCharge = true;
                Render();
                await ExecuteAsync(attached, target => charge.Enable(saved.LimitMa, target, automatic: true));
                SetStatus(await Task.Run(ReadStatus));
            }
        }
        catch (Exception error) when (ExpectedFailure(error))
        {
            SetStatus(new(null, "USB status unavailable", Problem: error.Message));
        }
        finally
        {
            if (manual || automaticStarted)
                changingCharge = false;
            operations.Release();
            Render();
        }
        await RefreshTelemetryAsync();
    }

    private async Task ExecuteAsync(ChargeTarget target, Action<ChargeTarget> action)
    {
        setupFeedback = null;
        lastAutoAttempt = target;
        chargeErrors.GetStringBuilder().Clear();
        actionError = null;
        try
        {
            await Task.Run(() => action(target));
            if (chargeErrors.GetStringBuilder().Length > 0)
                settingsError = chargeErrors.ToString().Trim();
        }
        catch (Exception error) when (ExpectedFailure(error))
        {
            var warning = chargeErrors.ToString().Trim();
            actionError = warning.Length == 0 ? error.Message : $"{error.Message}\n{warning}";
            Page.ScrollToTop();
            if (!IsVisible)
                OpenWindow();
        }
        InvalidateReadings();
    }

    private DeviceStatus ReadStatus()
    {
        var devices = hardware.Devices();
        var (filter, version) = hardware.InspectFilter();
        if (devices is not [var ipad])
            return devices.Length == 0
                ? new(null, "No iPad connected", filter, version)
                : new(null, $"{devices.Length} iPads connected", filter, version, Problem: "Connect one iPad at a time.");

        var name = UsbIdentity.Parse(ipad.InstanceId) is { Product: 0x12A2 } ? "iPad 2 GSM" : "Supported iPad";
        if (!ipad.Ready)
            return new(null, name, filter, version, Problem: "Unlock or reconnect the iPad and check Windows Device Manager.");

        var target = charge.Target(ipad);
        var canCharge = false;
        var trialActive = false;
        string? problem = null;
        if (filter == WindowsFilterStatus.Running)
        {
            try
            {
                charge.Check(target);
                canCharge = true;
            }
            catch (IOException error) when (coordination.TrialHoldsLock(error))
            {
                trialActive = true;
            }
            catch (Exception error) when (ExpectedFailure(error)) { problem = error.Message; }
        }

        int? rating = null;
        if (target.PortPath is null)
            problem ??= "Windows could not identify a single USB port path.";
        else
        {
            try { rating = charge.PortLimit(ipad); }
            catch (Exception error) when (ExpectedFailure(error)) { problem ??= error.Message; }
        }
        var request = filter == WindowsFilterStatus.Running ? requests.Read(target) : null;
        if (trialActive && request is not { Trial: true })
        {
            trialActive = false;
            problem = "A charging operation is finishing. Checking again shortly.";
        }
        FilterPlan? plan = null;
        string? setupProblem = null;
        var runtime = true;
        try
        {
            plan = FilterWorker.Inspect(ipad, paths.Journal, filter);
            if (plan?.Step is FilterStep.Install or FilterStep.Remove)
                runtime = hardware.HasFilterRuntime();
            if (plan is null && !canCharge && !trialActive && filter == WindowsFilterStatus.Missing)
                setupProblem = "Check the current USB driver and any existing installation before installing the filter.";
        }
        catch (Exception error) when (ExpectedFailure(error) || error is System.Xml.XmlException or ArgumentException)
        {
            setupProblem = $"Cannot read filter setup information. {error.Message}";
        }
        return new(target, name, filter, version, canCharge || trialActive, rating,
            request, problem, trialActive, automaticAllowed, plan, runtime, setupProblem);
    }

    internal void SetStatus(DeviceStatus next)
    {
        var changed = status.Target != next.Target;
        var newRequest = status.Request != next.Request;
        if (changed || newRequest)
        {
            InvalidateReadings();
            confirmationTarget = null;
            if (changed || (!changingCharge && next.Request is not null))
                actionError = null;
            if (changed)
            {
                removalVerified = null;
                if (pendingSetup is null)
                    setupFeedback = null;
                AppleSetupHelp.IsExpanded = false;
                Page.ScrollToTop();
            }
        }
        var ratingChanged = status.PortLimit != next.PortLimit;
        if (!next.CanCharge || next.TrialActive || ratingChanged)
            confirmationTarget = null;
        status = next;
        UpdateSetup(next);
        var requested = newRequest && next.Request is { LimitMa: > 500 } request ? request.LimitMa : (int?)null;
        if (changed || ratingChanged || requested.HasValue)
        {
            var preferred = requested ?? (changed ? 2000 : Limit);
            var choices = CurrentLimit.Items.Cast<ComboBoxItem>().ToArray();
            foreach (var item in choices)
                item.IsEnabled = next.PortLimit is null || MilliAmps(item) <= next.PortLimit;
            CurrentLimit.SelectedItem = choices.LastOrDefault(item => item.IsEnabled && MilliAmps(item) <= preferred)
                ?? choices.LastOrDefault(item => item.IsEnabled) ?? choices[0];
        }
    }

    private void InvalidateReadings()
    {
        // Ignore an in-flight reply started before a request or a different USB arrival.
        telemetryGeneration++;
        telemetry = null;
        nextTelemetryRead = 0;
    }

    private async Task RefreshTelemetryAsync()
    {
        if (!monitoring || changingCharge || readingTelemetry || status.MicrosoftWpd || status.Target is not { } target ||
            Environment.TickCount64 < nextTelemetryRead)
            return;

        readingTelemetry = true;
        var generation = telemetryGeneration;
        nextTelemetryRead = Environment.TickCount64 + 5000;
        try
        {
            var sample = await AppleUsbTelemetry.ReadAsync(target.InstanceId);
            if (monitoring && !changingCharge && generation == telemetryGeneration)
                ShowTelemetry(sample);
        }
        finally { readingTelemetry = false; }
    }

    internal void ShowTelemetry(UsbTelemetry sample)
    {
        telemetry = status.MicrosoftWpd ? null : sample;
        if (telemetry?.LimitMa > 500)
            confirmationTarget = null;
        Render();
    }

    private async void RefreshClicked(object sender, RoutedEventArgs e)
    {
        nextTelemetryRead = 0;
        await RefreshAsync();
    }

    private void LimitChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded)
            Render();
    }

    private void ConfirmPortClicked(object sender, RoutedEventArgs e)
    {
        confirmationTarget = status.Target;
        VerifiedLimit.SelectedIndex = CurrentLimit.SelectedIndex;
        Render();
        Confirmation.BringIntoView();
        CancelRating.Focus();
    }

    private void CancelRatingClicked(object sender, RoutedEventArgs e)
    {
        confirmationTarget = null;
        Render();
    }

    private async void SaveRatingClicked(object sender, RoutedEventArgs e)
    {
        var expected = confirmationTarget;
        confirmationTarget = null;
        var max = MilliAmps((ComboBoxItem)VerifiedLimit.SelectedItem);
        await RefreshAsync(target => charge.ConfirmPort(max, target), expected);
    }

    private async void EnableClicked(object sender, RoutedEventArgs e)
    {
        var limit = Limit;
        await RefreshAsync(target => charge.Enable(limit, target), status.Target);
    }

    private async void RestoreClicked(object sender, RoutedEventArgs e)
    {
        if (status.Target is { } target)
            await RestoreAsync(target);
    }

    private Task RestoreAsync(ChargeTarget target) =>
        RefreshAsync(current => charge.Restore(CancellationToken.None, current), target);

    private void StartupClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            DesktopSettings.SetStartup(StartupCheckbox.IsChecked == true);
            settingsError = null;
        }
        catch (Exception error) when (ExpectedFailure(error))
        {
            StartupCheckbox.IsChecked = StartupCheckbox.IsChecked != true;
            settingsError = error.Message;
        }
        Render();
    }

    private void AutomaticClicked(object sender, RoutedEventArgs e)
    {
        if (AutomaticCheckbox.IsChecked != true)
            SaveAutomatic(null);
        else if (status is { CanCharge: true, AutomaticAllowed: true, TrialActive: false,
            Target: { PortPath: { } port, Arrival: > 0 } target } && status.PortLimit >= Limit)
            SaveAutomatic(new(target.InstanceId, port, Limit, target.MicrosoftWpd));
    }

    private void ClearAutomaticClicked(object sender, RoutedEventArgs e) => SaveAutomatic(null);

    private void SaveAutomatic(AutomaticCharge? option)
    {
        try
        {
            settings.SaveAutomaticCharge(option);
            automatic = option;
            lastAutoAttempt = status.Target;
            settingsError = null;
        }
        catch (Exception error) when (ExpectedFailure(error)) { settingsError = error.Message; }
        Render();
    }

    private void DetailsClicked(object sender, RoutedEventArgs e)
    {
        var expand = Details.Visibility != Visibility.Visible;
        Details.Visibility = VisibleIf(expand);
        DetailsArrow.Text = expand ? "\uE70E" : "\uE70D";
        Render();
        if (expand)
            Details.BringIntoView();
    }

    private void AppearanceChanged(object sender, SelectionChangedEventArgs e)
    {
        var theme = (string)((ComboBoxItem)Appearance.SelectedItem).Content;
        ApplyTheme(theme);
        try { settings.SaveTheme(theme); settingsError = null; }
        catch (Exception error) when (ExpectedFailure(error)) { settingsError = error.Message; }
        Render();
    }

    private static void ApplyTheme(string theme)
    {
#pragma warning disable WPF0001 // Only the programmatic WPF theme switch is marked experimental.
        Application.Current.ThemeMode = theme switch
        {
            "Light" => ThemeMode.Light,
            "Dark" => ThemeMode.Dark,
            _ => ThemeMode.System
        };
#pragma warning restore WPF0001
    }

    private void OpenHelpLink(object sender, RequestNavigateEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true })?.Dispose();
            e.Handled = true;
        }
        catch (Exception error) when (ExpectedFailure(error)) { settingsError = error.Message; Render(); }
    }

    private void ClosePreferenceChanged(object sender, SelectionChangedEventArgs e)
    {
        var choice = (CloseAction)ClosePreference.SelectedIndex;
        if (choice == closeAction)
            return;
        try
        {
            settings.SaveCloseAction(choice);
            closeAction = choice;
            settingsError = null;
        }
        catch (Exception error) when (ExpectedFailure(error))
        {
            ClosePreference.SelectedIndex = (int)closeAction;
            settingsError = $"Could not save your close preference. {error.Message}";
            Page.ScrollToTop();
        }
        Render();
    }

    internal void EndSession() => exiting = true;

    private void ExitApp()
    {
        if (changingCharge)
            return;
        exiting = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel || exiting)
            return;
        if (changingCharge || closePending)
        {
            e.Cancel = true;
            return;
        }
        if (tray is null || closeAction == CloseAction.Exit)
            return;

        // WPF cannot hide a window during its Closing event.
        e.Cancel = true;
        closePending = true;
        Dispatcher.InvokeAsync(ResolveClose);
    }

    private void ResolveClose()
    {
        try
        {
            if (exiting || !IsVisible || tray is null)
                return;
            var choice = closeAction;
            if (choice == CloseAction.Ask)
            {
                var prompt = new ClosePrompt { Owner = this };
                prompt.ShowDialog();
                choice = prompt.Choice;
                if (exiting || choice == CloseAction.Ask)
                    return;
                if (prompt.Remember.IsChecked == true)
                {
                    ClosePreference.SelectedIndex = (int)choice;
                    if (choice != closeAction)
                        return;
                }
            }
            if (choice == CloseAction.Tray)
                Hide();
            else
                ExitApp();
        }
        finally { closePending = false; }
    }

    private static bool ExpectedFailure(Exception error) => error is IOException or Win32Exception or UnauthorizedAccessException or
        SecurityException or JsonException or TimeoutException;
}
