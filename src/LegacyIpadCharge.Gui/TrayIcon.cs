using System.Windows;
using Forms = System.Windows.Forms;
using Icon = System.Drawing.Icon;

namespace LegacyIpadCharge.Gui;

internal sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon icon;
    private readonly Icon image;
    private readonly Forms.ContextMenuStrip menu = new();
    private readonly Forms.ToolStripMenuItem status = new() { Enabled = false };
    private readonly Forms.ToolStripMenuItem reading = new() { Enabled = false };
    private readonly Forms.ToolStripMenuItem restore = new("Restore 0.5 A") { Enabled = false };
    private readonly Forms.ToolStripMenuItem exit = new("Exit");
    private ChargeTarget? target;
    private ChargeTarget? menuTarget;

    internal TrayIcon(Action open, Func<ChargeTarget, Task> reset, Action close)
    {
        using var resource = Application.GetResourceStream(new Uri("pack://application:,,,/legacy-ipad-charge-gui;component/Charge.ico")).Stream;
        image = new Icon(resource, Forms.SystemInformation.SmallIconSize);
        menu.Items.Add(status);
        menu.Items.Add(reading);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Open window", null, (_, _) => open());
        menu.Items.Add(restore);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(exit);
        menu.Opening += (_, _) =>
        {
            menuTarget = target;
            restore.Enabled = menuTarget is not null;
        };
        restore.Click += async (_, _) =>
        {
            if (menuTarget is not null && menuTarget == target)
                await reset(menuTarget);
        };
        exit.Click += (_, _) => close();
        icon = new Forms.NotifyIcon
        {
            Icon = image, Text = "Legacy iPad USB Charging", ContextMenuStrip = menu, Visible = true
        };
        icon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
                open();
        };
    }

    internal void Update(string title, string detail, ChargeTarget? connected, bool busy)
    {
        target = connected;
        if (menuTarget != target)
            restore.Enabled = false;
        exit.Enabled = !busy;
        status.Text = title;
        reading.Text = detail;
        var text = $"{title} · {detail}";
        if (icon.Text != text)
            icon.Text = text;
    }

    public void Dispose()
    {
        icon.Dispose();
        menu.Dispose();
        image.Dispose();
    }
}
