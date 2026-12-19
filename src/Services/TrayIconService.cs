using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace Covenant.Services;

public sealed class TrayIconService : IDisposable
{
    private Forms.NotifyIcon? _notifyIcon;
    private Drawing.Icon? _icon;

    public event Action? ShowRequested;
    public event Action? QuickMenuRequested;
    public event Action? CheckUpdatesRequested;
    public event Action? ExitRequested;

    public void Initialize()
    {
        if (_notifyIcon != null) return;

        try
        {
            var res = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/covenant.ico"));
            if (res?.Stream != null)
            {
                using (res.Stream)
                {
                    _icon = new Drawing.Icon(res.Stream);
                }
            }
        }
        catch { }

        if (_icon == null)
        {
            try
            {
                var exePath = Environment.ProcessPath;
                if (!string.IsNullOrWhiteSpace(exePath))
                    _icon = Drawing.Icon.ExtractAssociatedIcon(exePath);
            }
            catch { }
        }

        var menu = new Forms.ContextMenuStrip
        {
            ShowImageMargin = false,
            BackColor = Drawing.Color.FromArgb(18, 18, 22),
            ForeColor = Drawing.Color.FromArgb(244, 244, 245),
            Renderer = new DarkMenuRenderer(),
            Font = new Drawing.Font("Segoe UI", 9.5f)
        };

        var openItem = new Forms.ToolStripMenuItem("Open Covenant");
        openItem.Font = new Drawing.Font(openItem.Font, Drawing.FontStyle.Bold);
        openItem.Click += (_, _) => ShowRequested?.Invoke();

        var quickItem = new Forms.ToolStripMenuItem("Quick Menu (Ctrl + Shift + K)");
        quickItem.Click += (_, _) => QuickMenuRequested?.Invoke();

        var updatesItem = new Forms.ToolStripMenuItem("Check updates");
        updatesItem.Click += (_, _) => CheckUpdatesRequested?.Invoke();

        var exitItem = new Forms.ToolStripMenuItem("Exit Covenant");
        exitItem.ForeColor = Drawing.Color.FromArgb(248, 113, 113);
        exitItem.Click += (_, _) => ExitRequested?.Invoke();

        menu.Items.Add(openItem);
        menu.Items.Add(quickItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(updatesItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(exitItem);

        _notifyIcon = new Forms.NotifyIcon
        {
            Icon = _icon ?? Drawing.SystemIcons.Application,
            Text = "Covenant — GTA 6 Radio",
            Visible = true,
            ContextMenuStrip = menu
        };

        _notifyIcon.DoubleClick += (_, _) => ShowRequested?.Invoke();
        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
                ShowRequested?.Invoke();
        };
    }

    public void ShowBalloon(string title, string message)
    {
        try
        {
            if (_notifyIcon == null || !_notifyIcon.Visible) return;
            _notifyIcon.BalloonTipTitle = title;
            _notifyIcon.BalloonTipText = message;
            _notifyIcon.BalloonTipIcon = Forms.ToolTipIcon.None;
            _notifyIcon.ShowBalloonTip(2500);
        }
        catch { }
    }

    public void Dispose()
    {
        try
        {
            if (_notifyIcon != null)
            {
                _notifyIcon.Visible = false;
                _notifyIcon.ContextMenuStrip?.Dispose();
                _notifyIcon.Dispose();
                _notifyIcon = null;
            }
            _icon?.Dispose();
            _icon = null;
        }
        catch { }
    }

    private sealed class DarkMenuRenderer : Forms.ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkColorTable()) { }

        protected override void OnRenderItemText(Forms.ToolStripItemTextRenderEventArgs e)
        {
            if (e.Item.Selected)
                e.TextColor = Drawing.Color.FromArgb(226, 190, 99);
            base.OnRenderItemText(e);
        }
    }

    private sealed class DarkColorTable : Forms.ProfessionalColorTable
    {
        public override Drawing.Color MenuBorder => Drawing.Color.FromArgb(44, 44, 53);
        public override Drawing.Color MenuItemBorder => Drawing.Color.Transparent;
        public override Drawing.Color MenuItemSelected => Drawing.Color.FromArgb(34, 34, 43);
        public override Drawing.Color ToolStripDropDownBackground => Drawing.Color.FromArgb(18, 18, 22);
        public override Drawing.Color ImageMarginGradientBegin => Drawing.Color.FromArgb(18, 18, 22);
        public override Drawing.Color ImageMarginGradientMiddle => Drawing.Color.FromArgb(18, 18, 22);
        public override Drawing.Color ImageMarginGradientEnd => Drawing.Color.FromArgb(18, 18, 22);
        public override Drawing.Color SeparatorDark => Drawing.Color.FromArgb(34, 34, 43);
        public override Drawing.Color SeparatorLight => Drawing.Color.Transparent;
    }
}
