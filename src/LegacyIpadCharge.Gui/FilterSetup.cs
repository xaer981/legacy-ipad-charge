using System.IO;
using System.Net.Http;
using System.Windows;

namespace LegacyIpadCharge.Gui;

public partial class MainWindow
{
    private (ChargeTarget Target, SetupResult Result)? pendingSetup;
    private bool sawDisconnect;
    private string? setupProgress;
    private string? setupFeedback;
    private ChargeTarget? removalVerified;

    private string? SetupBlock()
    {
        if (status.TrialActive)
            return "End the charging trial before changing the filter.";
        if (automatic is not null && automatic.InstanceId == status.Target?.InstanceId)
            return "Turn off Apply automatically or clear the saved setting first.";
        if (status.Plan?.Step == FilterStep.Remove &&
            (Raised || status.CanCharge && telemetry?.LimitMa is null && status.Request?.LimitMa != 500))
            return "Restore 0.5 A before removing the filter.";
        return null;
    }

    private bool RenderFilterSetup()
    {
        var plan = status.Plan;
        var waiting = pendingSetup is not null;
        var busy = changingCharge || waiting || confirmationTarget is not null;
        var block = SetupBlock();
        var showSetup = !waiting && plan?.Step is (FilterStep.Install or FilterStep.Finish);
        var remove = !waiting && plan?.Step == FilterStep.Remove;
        var runtime = !status.RuntimeReady && (showSetup || remove && Details.Visibility == Visibility.Visible);
        SetupProgress.Visibility = VisibleIf(setupProgress is not null);
        SetupButton.Visibility = VisibleIf(showSetup);
        SetupButton.Content = plan?.Step == FilterStep.Finish ? "Finish removal…" : "Install charging filter…";
        SetupButton.IsEnabled = showSetup && !busy && status.RuntimeReady && block is null;
        RuntimeHelp.Visibility = VisibleIf(runtime);
        FilterDetails.Visibility = VisibleIf(plan?.RollbackFile is not null);
        RollbackPath.Text = plan?.RollbackFile ?? "";
        RemoveFilterButton.Visibility = VisibleIf(remove);
        RemoveFilterButton.IsEnabled = remove && !busy && status.RuntimeReady && block is null;
        RemovalHint.Text = block ?? "Keep this file for recovery. Removal requires administrator approval.";
        var message = setupProgress is not null ? null : setupFeedback ?? status.SetupProblem;
        if (showSetup && !changingCharge)
        {
            var hint = block ?? (plan?.Step == FilterStep.Install && status.RuntimeReady && removalVerified != status.Target
                ? "The app downloads libusb-win32 1.4.0.2 from GitHub, checks its SHA-256 and asks for administrator approval."
                : null);
            message = string.Join(Environment.NewLine, new[] { message, hint }.OfType<string>());
        }
        SetupMessage.Text = message ?? "";
        SetupMessage.Visibility = VisibleIf(SetupMessage.Text.Length > 0);
        return showSetup || runtime || setupProgress is not null || SetupMessage.Text.Length > 0;
    }

    internal void SetupCanceled(FilterStep step)
    {
        setupFeedback = step switch
        {
            FilterStep.Install => "Filter installation canceled.",
            FilterStep.Remove => "Filter removal canceled.",
            FilterStep.Finish => "Cleanup canceled. Select Finish removal to try again.",
            _ => throw new ArgumentOutOfRangeException(nameof(step))
        };
    }

    internal void WaitForReconnect(ChargeTarget target, SetupResult result)
    {
        pendingSetup = (target, result);
        sawDisconnect = false;
        setupFeedback = result == SetupResult.Installed
            ? "Setup saved a rollback file. Find its location in Device details."
            : "After reconnecting, select Finish removal.";
    }

    internal void CheckRemoval(ChargeTarget original, DeviceStatus next)
    {
        SetStatus(next);
        if (next.Target != original || next.Filter != WindowsFilterStatus.Missing || next.Plan?.Step != FilterStep.Install)
            throw new IOException("Removal finished, but the original USB connection could not be verified. Reconnect the iPad.");
        removalVerified = original;
    }

    private void UpdateSetup(DeviceStatus next)
    {
        if (pendingSetup is not { } pending)
            return;
        if (next.Target is null)
        {
            sawDisconnect = true;
            return;
        }
        if (next.Target.InstanceId != pending.Target.InstanceId)
        {
            setupFeedback = "Reconnect the original iPad to check the filter.";
            return;
        }
        if (!sawDisconnect && next.Target.Arrival == pending.Target.Arrival)
            return;
        pendingSetup = null;
        lastAutoAttempt = next.Target;
        setupFeedback = pending.Result switch
        {
            SetupResult.Installed when next.CanCharge => "Filter ready. Check the port rating before applying a limit.",
            SetupResult.Installed => null,
            _ when next.Plan?.Step == FilterStep.Finish => null,
            _ => "Check the filter binding before continuing removal."
        };
    }

    private async void ManageFilterClicked(object sender, RoutedEventArgs e)
    {
        if (changingCharge || pendingSetup is not null || confirmationTarget is not null ||
            status.Plan is not { } plan || status.Target is not { } target || !status.RuntimeReady || SetupBlock() is not null)
            return;
        changingCharge = true;
        removalVerified = null;
        setupFeedback = actionError = null;
        setupProgress = "Checking the iPad…";
        Page.ScrollToTop();
        Render();
        await operations.WaitAsync();
        try
        {
            byte[]? archive = null;
            if (plan.Step == FilterStep.Install)
            {
                setupProgress = "Downloading and verifying the filter…";
                Render();
                using var client = new HttpClient
                {
                    Timeout = TimeSpan.FromSeconds(45), MaxResponseContentBufferSize = FilterPackage.Length
                };
                archive = await FilterPackage.DownloadAsync(client, CancellationToken.None);
            }
            SetStatus(await Task.Run(ReadStatus));
            if (status.Plan != plan || status.Target != target || !status.RuntimeReady || SetupBlock() is not null)
                throw new IOException("Setup conditions changed. Check the iPad and try again.");
            setupProgress = "Waiting for filter setup…";
            Render();
            var result = await FilterWorker.StartAsync(plan, archive);
            switch (result)
            {
                case SetupResult.Installed or SetupResult.Detached:
                    WaitForReconnect(target, result);
                    break;
                case SetupResult.Removed:
                    CheckRemoval(target, await Task.Run(ReadStatus));
                    break;
                case SetupResult.Canceled:
                    SetupCanceled(plan.Step);
                    break;
                default:
                    throw new IOException("Filter setup did not finish. Check Device details and the recovery guide.");
            }
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException)
        {
            actionError = "Could not download the filter. Check your connection or use the manual setup guide.";
        }
        catch (Exception error) when (ExpectedFailure(error) || error is InvalidOperationException or ArgumentException)
        {
            actionError = error.Message;
        }
        finally
        {
            setupProgress = null;
            changingCharge = false;
            operations.Release();
            Render();
        }
        await RefreshAsync();
    }
}
