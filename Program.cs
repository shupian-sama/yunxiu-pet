using System;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;
using Image = System.Windows.Controls.Image;
using Point = System.Windows.Point;
using Application = System.Windows.Application;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;

namespace YunxiuPet;

internal static class Program
{
    [STAThread]
    public static void Main()
    {
        var application = new Application();
        application.Run(new PetWindow());
    }
}

internal sealed class PetWindow : Window
{
    private const double Size = 148;
    private const double CrawlSpeed = 36;
    private const double CrawlFramesPerSecond = 12;
    private const double StruggleFramesPerSecond = 10;
    private const double DragonFramesPerSecond = 10;
    private bool dragonMode;
    private Point DragPivot => dragonMode ? new Point(.58, .18) : new Point(.64, .18);
    private enum Motion { Crawl, Drag, Fall, Land }
    private readonly Image sprite = new() { Stretch = Stretch.Uniform };
    private readonly Grid pose = new() { HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center };
    private readonly RotateTransform rotation = new();
    private readonly ScaleTransform flip = new();
    private readonly BitmapSource[] frames;
    private readonly BitmapSource[] crawlFrames;
    private readonly BitmapSource[] struggleFrames;
    private readonly BitmapSource[] dragonCrawlFrames, dragonActions;
    private readonly double dragonScale, dragonWidth, dragonHeight;
    private double ActiveCrawlHeight => dragonMode ? dragonHeight : crawlHeight;
    private readonly double crawlScale, crawlWidth, crawlHeight;
    private readonly double struggleScale, struggleWidth, struggleHeight;
    private readonly PetAudio audio = new();
    private double humCountdown = Random.Shared.Next(30, 76);
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private Motion motion;
    private double lastTime, stateTime, animationTime, along, vx, vy;
    private Point anchor, lastMouse, grabOffset;
    private double lastMouseTime;
    private int edge, direction = 1;
    private IntPtr handle, attachedWindow;
    private Rect track;
    private bool windowTrack;
    private WindowOutline? outline;
    private Rect[] outlineRectangles = Array.Empty<Rect>();
    private double outlineDistance, lastOutlineRefresh;
    private Point? enclosedReleasePoint;
    private readonly Forms.NotifyIcon tray;
    private readonly System.Drawing.Icon trayIcon;
    private bool paused;

    public PetWindow()
    {
        Width = Height = Size;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Title = "云岫桌宠";
        var iconUri = new Uri("pack://application:,,,/Assets/pet.ico");
        Icon = BitmapFrame.Create(iconUri);
        using var iconStream = Application.GetResourceStream(iconUri).Stream;
        trayIcon = new System.Drawing.Icon(iconStream, 32, 32);

        var transforms = new TransformGroup();
        transforms.Children.Add(flip);
        transforms.Children.Add(rotation);
        pose.RenderTransform = transforms;
        pose.RenderTransformOrigin = new Point(.5, .5);
        sprite.Width = 144;
        sprite.Height = 105;
        sprite.HorizontalAlignment = System.Windows.HorizontalAlignment.Right;
        sprite.VerticalAlignment = VerticalAlignment.Bottom;
        pose.Children.Add(sprite);
        var grid = new Grid();
        grid.Children.Add(pose);
        Content = grid;

        frames = LoadSprites("Assets/sprites.png", 3, 2);
        crawlFrames = LoadSprites("Assets/crawl-v2.png", 3, 4);
        crawlScale = Math.Min(144.0 / crawlFrames.Max(frame => frame.PixelWidth),
            105.0 / crawlFrames.Max(frame => frame.PixelHeight));
        crawlWidth = crawlFrames.Max(frame => frame.PixelWidth) * crawlScale;
        crawlHeight = crawlFrames.Max(frame => frame.PixelHeight) * crawlScale;
        struggleFrames = LoadSprites("Assets/struggle.png", 3, 2);
        struggleScale = Math.Min(144.0 / struggleFrames.Max(frame => frame.PixelWidth),
            105.0 / struggleFrames.Max(frame => frame.PixelHeight));
        struggleWidth = struggleFrames.Max(frame => frame.PixelWidth) * struggleScale;
        struggleHeight = struggleFrames.Max(frame => frame.PixelHeight) * struggleScale;
        dragonCrawlFrames = LoadSprites("Assets/dragon-crawl.png", 3, 4);
        dragonActions = LoadSprites("Assets/dragon-actions.png", 3, 1);
        dragonScale = Math.Min(135.0 / dragonCrawlFrames.Max(frame => frame.PixelWidth),
            83.0 / dragonCrawlFrames.Max(frame => frame.PixelHeight));
        dragonWidth = dragonCrawlFrames.Max(frame => frame.PixelWidth) * dragonScale;
        dragonHeight = dragonCrawlFrames.Max(frame => frame.PixelHeight) * dragonScale;
        ShowCrawlFrame(0);
        sprite.MouseLeftButtonDown += BeginDrag;
        sprite.MouseMove += Drag;
        sprite.MouseLeftButtonUp += Release;
        sprite.LostMouseCapture += (_, _) => { if (motion == Motion.Drag) StartFall(); };
        var menu = new System.Windows.Controls.ContextMenu();
        AddMenu(menu, "暂停 / 继续", TogglePause);
        AddMenu(menu, "切换角色（云岫 / 小龙）", ToggleCharacter);
        AddMenu(menu, "声音开关", audio.ToggleMute);
        AddMenu(menu, "调头", () => direction *= -1);
        AddMenu(menu, "回到屏幕边缘", () => AttachScreen(CurrentMouse()));
        AddMenu(menu, "贴住当前窗口", () => SnapWindow());
        AddMenu(menu, "退出", Close);
        sprite.ContextMenu = menu;
        tray = new Forms.NotifyIcon
        {
            Icon = trayIcon,
            Text = "云岫桌宠",
            Visible = true,
            ContextMenuStrip = new Forms.ContextMenuStrip()
        };
        tray.ContextMenuStrip.Items.Add("暂停 / 继续", null, (_, _) => TogglePause());
        tray.ContextMenuStrip.Items.Add("切换角色（云岫 / 小龙）", null, (_, _) => ToggleCharacter());
        tray.ContextMenuStrip.Items.Add("声音开关", null, (_, _) => audio.ToggleMute());
        tray.ContextMenuStrip.Items.Add("调头", null, (_, _) => direction *= -1);
        tray.ContextMenuStrip.Items.Add("回到屏幕边缘", null, (_, _) => AttachScreen(CurrentMouse()));
        tray.ContextMenuStrip.Items.Add("贴住当前窗口", null, (_, _) => SnapWindow());
        tray.ContextMenuStrip.Items.Add("退出", null, (_, _) => Close());
        SourceInitialized += (_, _) =>
        {
            handle = new WindowInteropHelper(this).Handle;
            AttachScreen(CurrentMouse());
            lastTime = clock.Elapsed.TotalSeconds;
            CompositionTarget.Rendering += Tick;
        };
        Closed += (_, _) => { CompositionTarget.Rendering -= Tick; tray.Dispose(); trayIcon.Dispose(); audio.Dispose(); };
    }

    private static void AddMenu(System.Windows.Controls.ContextMenu menu, string title, Action action)
    {
        var item = new System.Windows.Controls.MenuItem { Header = title };
        item.Click += (_, _) => action();
        menu.Items.Add(item);
    }

    private static BitmapSource[] LoadSprites(string resource, int columns, int rows)
    {
        var sheet = new BitmapImage(new Uri("pack://application:,,,/" + resource));
        var pixels = new FormatConvertedBitmap(sheet, PixelFormats.Bgra32, null, 0);
        int width = sheet.PixelWidth, height = sheet.PixelHeight;
        var bytes = new byte[width * height * 4];
        pixels.CopyPixels(bytes, width * 4, 0);
        var horizontal = new int[width];
        var vertical = new int[height];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                if (bytes[(y * width + x) * 4 + 3] > 32)
                {
                    horizontal[x]++;
                    vertical[y]++;
                }
        int[] xs = FindCuts(horizontal, columns);
        int[] ys = FindCuts(vertical, rows);
        var result = new BitmapSource[columns * rows];
        for (int i = 0; i < result.Length; i++)
        {
            int column = i % columns, row = i / columns;
            int left = xs[column + 1], right = xs[column];
            int top = ys[row + 1], bottom = ys[row];
            for (int y = ys[row]; y < ys[row + 1]; y++)
                for (int x = xs[column]; x < xs[column + 1]; x++)
                    if (bytes[(y * width + x) * 4 + 3] > 32)
                    {
                        left = Math.Min(left, x);
                        right = Math.Max(right, x);
                        top = Math.Min(top, y);
                        bottom = Math.Max(bottom, y);
                    }
            if (left > right || top > bottom)
                throw new InvalidOperationException($"Missing animation frame {i + 1} in {resource}.");
            result[i] = new CroppedBitmap(pixels, new Int32Rect(left, top, right - left + 1, bottom - top + 1));
        }
        return result;
    }

    private static int[] FindCuts(int[] occupancy, int count)
    {
        var cuts = new int[count + 1];
        cuts[count] = occupancy.Length;
        int step = occupancy.Length / count;
        for (int i = 1; i < count; i++)
        {
            int expected = i * step;
            int radius = step / 4;
            cuts[i] = Enumerable.Range(expected - radius, radius * 2 + 1)
                .MinBy(position => (occupancy[position], Math.Abs(position - expected)));
        }
        return cuts;
    }

    private void ShowCrawlFrame(int index)
    {
        sprite.VerticalAlignment = VerticalAlignment.Bottom;
        pose.Width = dragonMode ? dragonWidth : crawlWidth;
        pose.Height = ActiveCrawlHeight;
        ShowBitmap(dragonMode ? dragonCrawlFrames[index] : crawlFrames[index], dragonMode ? dragonScale : crawlScale);
    }

    private void ShowStruggleFrame(int index)
    {
        sprite.VerticalAlignment = VerticalAlignment.Top;
        if (dragonMode)
        {
            ShowActionFrame(dragonActions[0], 100, 105);
            return;
        }
        pose.Width = struggleWidth;
        pose.Height = struggleHeight;
        ShowBitmap(struggleFrames[index], struggleScale);
    }

    private void ToggleCharacter()
    {
        dragonMode = !dragonMode;
        audio.Stop();
        ScheduleHum();
        animationTime = 0;
        switch (motion)
        {
            case Motion.Crawl:
                ShowCrawlFrame(0);
                if (windowTrack)
                {
                    RefreshWindowOutline(true);
                    UpdateOutlineCrawl();
                }
                else UpdateCrawl();
                break;
            case Motion.Drag:
                ShowStruggleFrame(0);
                pose.RenderTransformOrigin = DragPivot;
                UpdateGrabOffset();
                var mouse = CurrentMouse();
                anchor = new Point(mouse.X + grabOffset.X, mouse.Y + grabOffset.Y);
                PositionWindow();
                break;
            case Motion.Fall:
                ShowFrame(4);
                break;
            case Motion.Land:
                ShowFrame(5);
                UpdateLandingPosition();
                break;
        }
    }

    private void PlaySound(SoundCue cue)
    {
        if (!dragonMode) audio.Play(cue);
    }

    private void TogglePause()
    {
        paused = !paused;
        if (paused) audio.StopHum();
    }

    private void ScheduleHum()
    {
        humCountdown = Random.Shared.Next(30, 76);
    }
    private void ShowFrame(int index)
    {
        sprite.VerticalAlignment = VerticalAlignment.Bottom;
        if (dragonMode && index == 5)
        {
            ShowActionFrame(dragonActions[2], 100, 65);
            return;
        }
        ShowActionFrame(dragonMode ? dragonActions[index - 3] : frames[index],
            dragonMode ? 135 : 144, dragonMode ? 85 : 105);
    }

    private void ShowActionFrame(BitmapSource frame, double maxWidth, double maxHeight)
    {
        double scale = Math.Min(maxWidth / frame.PixelWidth, maxHeight / frame.PixelHeight);
        pose.Width = frame.PixelWidth * scale;
        pose.Height = frame.PixelHeight * scale;
        ShowBitmap(frame, scale);
    }

    private void ShowBitmap(BitmapSource frame, double scale)
    {
        if (sprite.Source == frame) return;
        sprite.Width = frame.PixelWidth * scale;
        sprite.Height = frame.PixelHeight * scale;
        sprite.Source = frame;
    }
    private Point CurrentMouse()
    {
        GetCursorPos(out var p);
        return new Point(p.X, p.Y);
    }

    private static Rect ScreenBounds(Point p)
    {
        var r = Forms.Screen.FromPoint(new System.Drawing.Point((int)p.X, (int)p.Y)).WorkingArea;
        return new Rect(r.X, r.Y, r.Width, r.Height);
    }

    private void AttachScreen(Point point)
    {
        attachedWindow = IntPtr.Zero;
        windowTrack = false;
        outline = null;
        enclosedReleasePoint = null;
        track = ScreenBounds(point);
        AttachNearest(point);
    }

    private void SnapWindow()
    {
        var foreground = GetForegroundWindow();
        if (foreground == handle || !TryWindowRect(foreground, out var r)) return;
        attachedWindow = foreground;
        windowTrack = true;
        track = r;
        motion = Motion.Crawl;
        pose.RenderTransformOrigin = new Point(.5, .5);
        ScheduleHum();
        ShowCrawlFrame(0);
        RefreshWindowOutline(true);
        UpdateOutlineCrawl();
    }

    private void AttachNearest(Point p)
    {
        var candidates = new[]
        {
            new Point(Math.Clamp(p.X, track.Left, track.Right), track.Bottom),
            new Point(track.Right, Math.Clamp(p.Y, track.Top, track.Bottom)),
            new Point(Math.Clamp(p.X, track.Left, track.Right), track.Top),
            new Point(track.Left, Math.Clamp(p.Y, track.Top, track.Bottom))
        };
        edge = Enumerable.Range(0, 4).MinBy(i => (candidates[i] - p).LengthSquared);
        along = edge switch { 0 => candidates[0].X - track.Left, 1 => track.Bottom - candidates[1].Y,
            2 => track.Right - candidates[2].X, _ => candidates[3].Y - track.Top };
        motion = Motion.Crawl;
        pose.RenderTransformOrigin = new Point(.5, .5);
        ScheduleHum();
        UpdateCrawl();
    }

    private bool TryWindowRect(IntPtr hwnd, out Rect r)
    {
        r = Rect.Empty;
        if (hwnd == IntPtr.Zero || hwnd == handle || hwnd == GetDesktopWindow() || hwnd == GetShellWindow() ||
            !IsWindowVisible(hwnd) || IsIconic(hwnd) ||
            (GetWindowLong(hwnd, -20) & 0x80) != 0 ||
            (DwmGetWindowAttribute(hwnd, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0) ||
            DwmGetWindowAttribute(hwnd, 9, out NativeRect bounds, Marshal.SizeOf<NativeRect>()) != 0) return false;
        var className = new StringBuilder(256);
        GetClassName(hwnd, className, className.Capacity);
        string name = className.ToString();
        if (name is "WorkerW" or "Progman" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" ||
            name.StartsWith("HwndWrapper[YunxiuPet;", StringComparison.Ordinal)) return false;
        if (bounds.Right - bounds.Left < 120 || bounds.Bottom - bounds.Top < 120) return false;
        r = new Rect(bounds.Left, bounds.Top, bounds.Right - bounds.Left, bounds.Bottom - bounds.Top);
        return true;
    }

    // Windows are enumerated in Z order so covered title bars cannot catch the pet.
    private bool TryWindowLanding(Point from, Point to, out IntPtr target, out Rect bounds, out double contactX)
    {
        target = IntPtr.Zero;
        bounds = Rect.Empty;
        contactX = 0;
        if (to.Y <= from.Y) return false;

        var windows = VisibleWindows();

        double firstContact = double.PositiveInfinity;
        for (int i = 0; i < windows.Count; i++)
        {
            var candidate = windows[i];
            double top = candidate.Bounds.Top;
            if (top < from.Y || top > to.Y || top >= firstContact) continue;
            double fraction = (top - from.Y) / (to.Y - from.Y);
            double x = from.X + (to.X - from.X) * fraction;
            if (x < candidate.Bounds.Left || x > candidate.Bounds.Right) continue;
            var contact = new Point(x, top + 1);
            if (windows.Take(i).Any(window => window.Bounds.Contains(contact))) continue;
            var screen = ScreenBounds(contact);
            if (top < screen.Top || top >= screen.Bottom) continue;
            target = candidate.Handle;
            bounds = candidate.Bounds;
            contactX = x;
            firstContact = top;
        }
        return target != IntPtr.Zero;
    }

    private List<(IntPtr Handle, Rect Bounds)> VisibleWindows()
    {
        var windows = new List<(IntPtr Handle, Rect Bounds)>();
        EnumWindows((hwnd, _) =>
        {
            if (TryWindowRect(hwnd, out var rect)) windows.Add((hwnd, rect));
            return true;
        }, IntPtr.Zero);
        return windows;
    }

    private static bool IsOrdinaryWindow((IntPtr Handle, Rect Bounds) window)
    {
        return !IsZoomed(window.Handle) && !window.Bounds.Contains(ScreenBounds(window.Bounds.TopLeft));
    }

    private void SelectReleaseGap()
    {
        var rectangles = VisibleWindows().Where(IsOrdinaryWindow).Select(window => window.Bounds).ToArray();
        double radius = ActiveCrawlHeight / 2 * VisualTreeHelper.GetDpi(this).DpiScaleX;
        var gap = WindowOutline.EnclosingBoundary(rectangles, radius, anchor);
        if (gap == null)
        {
            var mouse = CurrentMouse();
            gap = WindowOutline.EnclosingBoundary(rectangles, radius, mouse);
            if (gap == null) return;
            anchor = mouse;
        }

        enclosedReleasePoint = anchor;
        vx = 0;
        vy = Math.Max(0, vy);
    }
    private Rect[] ConnectedWindows()
    {
        var component = new List<Rect> { track };
        if (IsZoomed(attachedWindow)) return component.ToArray();

        var candidates = VisibleWindows()
            .Where(window => window.Handle != attachedWindow && IsOrdinaryWindow(window))
            .Select(window => window.Bounds)
            .ToList();

        for (int i = 0; i < component.Count; i++)
            for (int j = candidates.Count - 1; j >= 0; j--)
                if (WindowOutline.Connected(component[i], candidates[j]))
                {
                    component.Add(candidates[j]);
                    candidates.RemoveAt(j);
                }

        return component.Distinct().OrderBy(r => r.Left).ThenBy(r => r.Top)
            .ThenBy(r => r.Right).ThenBy(r => r.Bottom).ToArray();
    }

    private void RefreshWindowOutline(bool force = false)
    {
        if (!force && clock.Elapsed.TotalSeconds - lastOutlineRefresh < .15) return;
        lastOutlineRefresh = clock.Elapsed.TotalSeconds;
        var rectangles = ConnectedWindows();
        if (!force && outline != null && rectangles.SequenceEqual(outlineRectangles)) return;

        Point reference = anchor;
        if (!force && rectangles.Length == 1 && outlineRectangles.Length == 1)
            reference += rectangles[0].TopLeft - outlineRectangles[0].TopLeft;
        double radius = ActiveCrawlHeight / 2 * VisualTreeHelper.GetDpi(this).DpiScaleX;
        outline = WindowOutline.NearestBoundary(rectangles, radius, enclosedReleasePoint ?? reference, outline);
        outlineRectangles = rectangles;
        outlineDistance = outline.Nearest(reference);
        enclosedReleasePoint = null;
    }

    private void UpdateOutlineCrawl()
    {
        if (outline == null) return;
        var sample = outline.Sample(outlineDistance);
        anchor = sample.Position;
        rotation.Angle = sample.Angle;
        flip.ScaleX = -direction;
        PositionWindow();
    }
    private void LandOn(IntPtr target, Rect bounds, double x)
    {
        attachedWindow = target;
        windowTrack = target != IntPtr.Zero;
        if (!windowTrack) enclosedReleasePoint = null;
        outline = null;
        track = bounds;
        edge = windowTrack ? 2 : 0;
        along = windowTrack ? bounds.Right - x : x - bounds.Left;
        direction = windowTrack ? (vx >= 0 ? -1 : 1) : (vx >= 0 ? 1 : -1);
        motion = Motion.Land;
        stateTime = 0;
        PlaySound(SoundCue.Land);
        ShowFrame(5);
        UpdateLandingPosition();
    }

    private void UpdateLandingPosition()
    {
        double x = windowTrack ? track.Right - along : track.Left + along;
        double y = windowTrack ? track.Top : track.Bottom;
        anchor = new Point(Math.Clamp(x, track.Left, track.Right),
            y - pose.Height / 2 * VisualTreeHelper.GetDpi(this).DpiScaleY);
        PositionWindow();
    }

    private double EdgeLength(int index) => index % 2 == 0 ? track.Width : track.Height;
    private void UpdateCrawl()
    {
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        double inset = pose.Height / 2 * scale;
        along = Math.Clamp(along, 0, EdgeLength(edge));
        double straight = along;
        Point contact = edge switch
        {
            0 => new Point(track.Left + straight, track.Bottom),
            1 => new Point(track.Right, track.Bottom - straight),
            2 => new Point(track.Right - straight, track.Top),
            _ => new Point(track.Left, track.Top + straight)
        };
        double angle = -90 * edge;
        rotation.Angle = angle;
        flip.ScaleX = direction;
        double radians = angle * Math.PI / 180;
        anchor = new Point(contact.X + Math.Sin(radians) * inset, contact.Y - Math.Cos(radians) * inset);
        anchor.X = Math.Clamp(anchor.X, track.Left + inset, track.Right - inset);
        anchor.Y = Math.Clamp(anchor.Y, track.Top + inset, track.Bottom - inset);
        PositionWindow();
    }

    private void PositionWindow()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        int w = (int)Math.Round(Size * dpi.DpiScaleX), h = (int)Math.Round(Size * dpi.DpiScaleY);
        SetWindowPos(handle, IntPtr.Zero, (int)Math.Round(anchor.X - w / 2.0),
            (int)Math.Round(anchor.Y - h / 2.0), 0, 0, 0x0001 | 0x0004 | 0x0010);
    }

    private void Tick(object? sender, EventArgs args)
    {
        double now = clock.Elapsed.TotalSeconds;
        double dt = Math.Min(.05, now - lastTime);
        lastTime = now;
        if (paused && motion == Motion.Crawl) return;
        stateTime += dt;
        switch (motion)
        {
            case Motion.Crawl:
                if (!dragonMode)
                {
                    humCountdown -= dt;
                    if (humCountdown <= 0)
                    {
                        PlaySound(SoundCue.Hum);
                        ScheduleHum();
                    }
                }
                if (attachedWindow != IntPtr.Zero && !TryWindowRect(attachedWindow, out track))
                {
                    StartFall();
                    break;
                }
                double previousAnimationTime = animationTime;
                animationTime += dt;
                double fps = dragonMode ? DragonFramesPerSecond : CrawlFramesPerSecond;
                int count = dragonMode ? dragonCrawlFrames.Length : crawlFrames.Length;
                ShowCrawlFrame((int)(animationTime * fps) % count);
                double travel = dt;
                if (dragonMode)
                {
                    double omega = 2 * Math.PI * fps / count;
                    travel -= .78 * (Math.Sin(omega * animationTime) - Math.Sin(omega * previousAnimationTime)) / omega;
                }
                double distance = direction * CrawlSpeed * travel * VisualTreeHelper.GetDpi(this).DpiScaleX;
                if (windowTrack)
                {
                    RefreshWindowOutline();
                    outlineDistance += distance;
                    UpdateOutlineCrawl();
                }
                else
                {
                    along += distance;
                    if (along > EdgeLength(edge)) { along -= EdgeLength(edge); edge = (edge + 1) % 4; }
                    else if (along < 0) { edge = (edge + 3) % 4; along += EdgeLength(edge); }
                    UpdateCrawl();
                }
                break;
            case Motion.Drag:
                ShowStruggleFrame((int)(stateTime * StruggleFramesPerSecond) % struggleFrames.Length);
                double lean = Math.Clamp(-vx * .012, -10, 10) * Math.Exp(-7 * (now - lastMouseTime));
                rotation.Angle = Math.Sin(stateTime * 2 * Math.PI * 1.8) * 10 + lean;
                break;
            case Motion.Fall:
                var floor = ScreenBounds(anchor);
                double radius = pose.Height / 2 * VisualTreeHelper.GetDpi(this).DpiScaleY;
                double catchMargin = stateTime <= dt + .001
                    ? enclosedReleasePoint.HasValue ? radius : Math.Min(12, radius / 2)
                    : 0;
                var previousFoot = new Point(anchor.X, anchor.Y + radius - catchMargin);
                vy += 1250 * dt;
                anchor.X += vx * dt;
                anchor.Y += vy * dt;
                if (anchor.X < floor.Left + radius || anchor.X > floor.Right - radius)
                {
                    anchor.X = Math.Clamp(anchor.X, floor.Left + radius, floor.Right - radius);
                    vx *= -.65;
                }
                if (anchor.Y < floor.Top + radius) { anchor.Y = floor.Top + radius; vy = Math.Abs(vy); }
                var currentFoot = new Point(anchor.X, anchor.Y + radius);
                if (vy >= 0 && TryWindowLanding(previousFoot, currentFoot, out var target, out var bounds, out double x))
                {
                    LandOn(target, bounds, x);
                }
                else if (anchor.Y >= floor.Bottom - radius)
                {
                    LandOn(IntPtr.Zero, floor, anchor.X);
                }
                else
                {
                    PositionWindow();
                }
                break;
            case Motion.Land:
                if (attachedWindow != IntPtr.Zero && !TryWindowRect(attachedWindow, out track))
                {
                    StartFall();
                    break;
                }
                UpdateLandingPosition();
                if (stateTime > .45)
                {
                    motion = Motion.Crawl;
                    ScheduleHum();
                    ShowCrawlFrame(0);
                    if (windowTrack)
                    {
                        RefreshWindowOutline(true);
                        UpdateOutlineCrawl();
                    }
                    else UpdateCrawl();
                }
                break;
        }
    }

    private void BeginDrag(object sender, MouseButtonEventArgs e)
    {
        if (motion == Motion.Drag) return;
        motion = Motion.Drag;
        stateTime = 0;
        attachedWindow = IntPtr.Zero;
        enclosedReleasePoint = null;
        lastMouse = CurrentMouse();
        lastMouseTime = clock.Elapsed.TotalSeconds;
        vx = vy = 0;
        ShowStruggleFrame(0);
        rotation.Angle = 0;
        flip.ScaleX = 1;
        pose.RenderTransformOrigin = DragPivot;
        UpdateGrabOffset();
        anchor = new Point(lastMouse.X + grabOffset.X, lastMouse.Y + grabOffset.Y);
        PositionWindow();
        PlaySound(SoundCue.Pickup);
        sprite.CaptureMouse();
        e.Handled = true;
    }

    private void UpdateGrabOffset()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        grabOffset = new Point((.5 - DragPivot.X) * pose.Width * dpi.DpiScaleX,
            (.5 - DragPivot.Y) * pose.Height * dpi.DpiScaleY);
    }

    private void Drag(object sender, MouseEventArgs e)
    {
        if (motion != Motion.Drag) return;
        var mouse = CurrentMouse();
        double now = clock.Elapsed.TotalSeconds;
        double elapsed = now - lastMouseTime;
        if (elapsed > .005)
        {
            vx = Math.Clamp((mouse.X - lastMouse.X) / elapsed, -1500, 1500);
            vy = Math.Clamp((mouse.Y - lastMouse.Y) / elapsed, -1500, 1500);
            lastMouse = mouse;
            lastMouseTime = now;
        }
        anchor = new Point(mouse.X + grabOffset.X, mouse.Y + grabOffset.Y);
        PositionWindow();
    }

    private void Release(object sender, MouseButtonEventArgs e)
    {
        if (motion != Motion.Drag) return;
        if (clock.Elapsed.TotalSeconds - lastMouseTime > .10) vx = vy = 0;
        StartFall();
        sprite.ReleaseMouseCapture();
        e.Handled = true;
    }

    private void StartFall()
    {
        if (motion == Motion.Drag) SelectReleaseGap();
        else
        {
            vx = vy = 0;
            enclosedReleasePoint = null;
        }
        attachedWindow = IntPtr.Zero;
        motion = Motion.Fall;
        PlaySound(SoundCue.Fall);
        pose.RenderTransformOrigin = new Point(.5, .5);
        rotation.Angle = 0;
        flip.ScaleX = 1;
        ShowFrame(4);
        stateTime = 0;
    }

    private delegate bool WindowEnumerator(IntPtr hwnd, IntPtr parameter);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowEnumerator callback, IntPtr parameter);
    [DllImport("user32.dll")] private static extern IntPtr GetDesktopWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
    [StructLayout(LayoutKind.Sequential)] private struct NativePoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out NativePoint p);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr h, int attr, out NativeRect r, int size);
}
