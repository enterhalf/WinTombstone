using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
namespace WinTombstone;

internal static class Checks
{
    private static readonly string Temp = Directory.CreateTempSubdirectory("WinTombstone-Checks-").FullName;
    private static readonly ProcessTarget A = new(new(101, 1), @"C:\test\a.exe");
    private static readonly ProcessTarget B = new(new(102, 2), @"C:\test\b.exe");
    private static readonly ProcessTarget C = new(new(103, 3), @"C:\test\shared.exe");
    private static TargetApp App(ProcessTarget target) => new() { ExePath = target.Path, AppName = Path.GetFileNameWithoutExtension(target.Path) };
    private static void Check(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException(name);
        Console.WriteLine($"PASS {name}");
    }

    [STAThread]
    public static int Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.SystemAware);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if (args is ["--probe", var heartbeat])
        {
            using var probe = new Probe(heartbeat);
            Application.Run(probe);
            return 0;
        }
        Console.WriteLine(Temp);
        int exit = 1;
        using var host = new Control();
        host.CreateControl();
        host.BeginInvoke(async () =>
        {
            try
            {

                if (args.Contains("--bench")) { await Bench(); exit = 0; return; }
                TestRegistry();
                TestCatalog();
                TestSettings();
                TestPreview();
                TestObservation();
                Trace.Listeners.Add(new TextWriterTraceListener(Console.Error)); Trace.AutoFlush = true;
                await TestHost();
                if (args.Contains("--render")) await Render();
                if (args.Contains("--shell")) await ShellLifecycle();
                if (args.Contains("--native")) await NativeCycle(args.Contains("--shell"));
                exit = 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); }
            finally { Application.ExitThread(); }
        });
        Application.Run();
        return exit;
    }

    private static void TestRegistry()
    {
        var a = App(A); var b = App(B);
        var jobs = new Dictionary<ProcessKey, FakeJob>();
        using var ledger = new FreezeRegistry(target => jobs[target.Key] = new());
        ledger.Reserve(a, [A, C]);
        var window = new FakeCover();
        ledger.Attach(A.Key, window);
        jobs[C.Key].FailFreeze = true;
        try { ledger.Commit(a, false); } catch (IOException) { }
        Check(!a.IsFrozen && !ledger.Contains(a) && !window.Hidden && !jobs[A.Key].Frozen, "partial failure rolls back job and window");
        jobs[C.Key].FailFreeze = false;
        ledger.Reserve(a, [A, C]);
        var shared = new FakeCover();
        ledger.Attach(C.Key, shared);
        ledger.Commit(a, true);
        Check(ledger.Reserve(b, [B, C]).SequenceEqual([B]), "already frozen windows are not recaptured");
        ledger.Commit(b, false);
        Check(a.IsAutoFrozen && !b.IsAutoFrozen, "manual and automatic state are independent");
        Check(ledger.AutomaticOwners(C.Key.Pid).SequenceEqual([a]), "foreground linked process only releases automatic owner");
        ledger.Release(a);
        Check(shared.Hidden && shared.Owner == b, "overlay transferred to remaining owner");
        Check(jobs[C.Key].Frozen && jobs[C.Key].Freezes == 1 && !a.IsFrozen, "shared process kept until last release");
        jobs[C.Key].FailResume = true;
        Check(!ledger.Release(b) && b.IsFrozen && b.NeedsRetry && ledger.Held(C.Key), "thaw failure retains ownership");
        Check(shared.Hidden, "failed thaw preserves cover");
        jobs[C.Key].FailResume = false;
        Check(ledger.ReleaseAll() && !b.NeedsRetry && !jobs[C.Key].Frozen, "retry restores remaining jobs");
        ledger.Reserve(a, [A, C]);
        ledger.Commit(a, false);
        jobs[A.Key].Exited = true;
        ledger.Reap();
        Check(!jobs[C.Key].Frozen && jobs[A.Key].Disposed && !a.IsFrozen, "exited root releases surviving descendants");
        var reused = new ProcessTarget(new(101, 50), A.Path);
        ledger.Reserve(a, [reused]);
        var bad = new FakeCover { FailHide = true };
        try { ledger.Attach(reused.Key, bad); } catch (IOException) { ledger.Release(a); }
        Check(!bad.Hidden && !ledger.Contains(a) && jobs[reused.Key].Disposed, "hide failure restores window and releases unused process handle");
        ledger.Reserve(a, [reused]);
        ledger.Attach(reused.Key, window);
        ledger.Commit(a, false);
        window.FailRestore = true;
        Check(!ledger.Release(a) && a.NeedsRetry && window.Hidden, "failed window restoration is retryable");
        window.FailRestore = false;
        Check(ledger.ReleaseAll() && !window.Hidden && jobs[reused.Key].Freezes == 1, "PID reuse gets fresh job");
        ledger.Reserve(a, [reused, C]);
        jobs[reused.Key].FailResume = true;
        jobs[C.Key].FailFreeze = true;
        try { ledger.Commit(a, false); } catch (IOException) { }
        Check(a.NeedsRetry && ledger.Held(reused.Key) && !ledger.Held(C.Key), "failed rollback retains only unrecovered job");
        jobs[reused.Key].Exited = true;
        ledger.Reap();
        Check(!ledger.Contains(a) && !a.NeedsRetry, "exited failed job no longer blocks cleanup");
        using var denied = new FreezeRegistry(t => t == C ? throw new UnauthorizedAccessException() : new FakeJob());
        try { denied.Reserve(a, [A, C]); } catch (UnauthorizedAccessException) { }
        Check(!denied.Contains(a) && !denied.Held(A.Key), "open failure unwinds all reservations");
    }

    private static void TestCatalog()
    {
        var targets = new[] { A, B, C, new(new(104, 4), @"C:\Windows\explorer.exe"), new(new(105, 0), @"C:\old.exe"),
            new(new(Environment.ProcessId, 10), @"C:\renamed.exe") }.ToDictionary(t => t.Key.Pid);
        var rows = targets.Values.Select(t => new ProcessRow(t.Key.Pid, t == A || t == C ? 0 : A.Key.Pid, Path.GetFileName(t.Path))).ToArray();
        var catalog = new ProcessCatalog(rows, pid => targets[pid]);
        var prefs = new AppSettings { Blacklist = ["B.EXE"] };
        Check(catalog.Resolve(A.Path, prefs).SequenceEqual([A]), "exclude system, user, self and stale children");
        prefs.Blacklist.Clear();
        Check(catalog.Resolve(A.Path, prefs).SequenceEqual([A, B]), "include allowed child");
        prefs.FreezeChildProcesses = false;
        prefs.LinkedApps["A.exe"] = ["shared.exe"];
        Check(catalog.Resolve(A.Path, prefs).SequenceEqual([A, C]), "child option independent from explicit links");
        var a = App(A);
        var jobs = new List<FakeJob>();
        using var ledger = new FreezeRegistry(_ => { var job = new FakeJob(); jobs.Add(job); return job; });
        ledger.Reserve(a, catalog.Resolve(A.Path, prefs)); ledger.Commit(a, false);
        prefs.LinkedApps.Clear(); ledger.Release(a);
        Check(jobs.Count == 2 && jobs.All(j => !j.Frozen), "link edit cannot strand an active job");
    }

    private static void TestObservation()
    {
        var idle = new BackgroundObservation();
        Check(!idle.Observe([], 42, 1000, 10) && !idle.Observe([A.Key], 42, 30000, 10), "late startup gets a full timeout");
        Check(!idle.Observe([A.Key], 42, 39999, 10) && idle.Observe([A.Key], 42, 40000, 10), "timeout uses elapsed milliseconds");
        Check(!idle.Observe([A.Key], A.Key.Pid, 41000, 10) && !idle.Observe([A.Key], 42, 46000, 10), "foreground resets idle time");
        Check(!idle.Observe([A.Key, B.Key], 42, 56000, 10) && idle.Observe([B.Key, A.Key], 42, 66000, 10), "new instance resets timeout, enumeration order does not");
        Check(!idle.Matches([A.Key]) && !idle.Observe([new(A.Key.Pid, 999)], 42, 90000, 10), "changed process group or PID reuse invalidates old decision");
        Check(!idle.Observe([A.Key], 0, 100000, 10), "unknown foreground never triggers automatic freeze");
    }

    private static void TestSettings()
    {
        var path = Path.Combine(Temp, "settings.json");
        File.WriteAllText(path, """{"Whitelist":[{"ExePath":"C:\\demo.exe","TimeoutSeconds":-5,"FreezeType":1},null],"Blacklist":null,"LinkedApps":null,"Language":"??"}""");
        using (var store = new SettingsStore(path))
        {
            var s = store.Settings;
            Check(s.Whitelist.Count == 1 && s.Whitelist[0].TimeoutSeconds == 30 && s.Language == "CN", "legacy preferences normalized");
            Check(!s.BlurScreenshots && s.EnableAnimations && !s.AlwaysAnimate && s.Theme == "System", "old settings default to a sharp preview and system motion");
            var probe = new Preferences();
            var policy = new ShellSnapshot(probe, [], [], false, true);
            Check(!policy.Motion && (policy with { SystemMotion = true }).Motion, "system motion preference is followed by default");
            probe.AlwaysAnimate = true;
            Check(policy.Motion && FormStyle.AllowMotion(probe), "per-app motion opt-in works independently of Windows");
            probe.EnableAnimations = false;
            Check(!policy.Motion && !FormStyle.AllowMotion(probe), "explicit motion off takes precedence");
            var draft = s.CopyPreferences(); draft.Blacklist.Add("ignored.exe");
            draft.BlurScreenshots = true;
            draft.EnableAnimations = false;
            Check(s.Blacklist.Count == 0 && !s.BlurScreenshots && s.EnableAnimations, "cancelled draft isolated");
            s.ApplyPreferences(draft);
            Check(!FormStyle.AllowMotion(s) && s.BlurScreenshots, "motion off does not disable the static blur");
            for (int i = 1; i <= 15; i++) { s.Whitelist[0].TimeoutSeconds = i; _ = store.QueueWrite(); }
            s.Whitelist[0].TimeoutSeconds = 91;
            store.Schedule(); store.Flush();
        }
        using (var loaded = new SettingsStore(path))
        {
            Check(loaded.Settings.Whitelist[0].TimeoutSeconds == 91 && !File.ReadAllText(path).Contains("IsFrozen"), "exit flush wins queued writes");
            var draft = loaded.Settings.CopyPreferences();
            Check(draft.BlurScreenshots && !draft.EnableAnimations, "appearance settings survive saving and reopening");
        }
        using (var blocked = new SettingsStore(path))
        {
            blocked.Settings.Whitelist[0].TimeoutSeconds = 333;
            bool refused = false;
            using (var readLock = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                try { blocked.Flush(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { refused = true; }
            }
            using var old = new SettingsStore(path);
            Check(refused && old.Settings.Whitelist[0].TimeoutSeconds == 91 && Directory.GetFiles(Temp, "settings.json.*.tmp").Length == 0,
                "failed replacement preserves old file and cleans staging file");
            blocked.Flush();
            using var retry = new SettingsStore(path);
            Check(retry.Settings.Whitelist[0].TimeoutSeconds == 333, "save retry after releasing file lock");
        }
        using (var last = new SettingsStore(path))
        {
            last.Settings.Whitelist[0].TimeoutSeconds = 444;
            last.Schedule();
        }
        using (var reopened = new SettingsStore(path))
            Check(reopened.Settings.Whitelist[0].TimeoutSeconds == 444, "disposal flushes pending debounced save");
        File.WriteAllText(path, "{");
        using var invalid = new SettingsStore(path);
        Check(invalid.LoadWarning != null && File.ReadAllText(invalid.LoadWarning) == "{", "bad configuration backed up");
    }

    private static void TestPreview()
    {
        using var source = new Bitmap(128, 64, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        using (var g = Graphics.FromImage(source))
        {
            g.Clear(Color.Black);
            g.FillRectangle(Brushes.White, 64, 0, 64, 64);
        }
        using var blurred = PreviewImage.CreateBlurred(source);
        Check(blurred.Size == new Size(32, 16), "blurred preview retains one sixteenth of the pixels");
        Check(blurred.GetPixel(15, 8).R is > 0 and < 128 && blurred.GetPixel(16, 8).R is > 127 and < 255,
            "blur smooths a high-contrast edge on the reduced bitmap");
        using var rendered = new Bitmap(source.Width, source.Height);
        using (var g = Graphics.FromImage(rendered)) PreviewImage.Draw(g, source, new(Point.Empty, source.Size));
        Check(rendered.GetPixel(63, 32).R == 0 && rendered.GetPixel(64, 32).R == 255, "clear preview keeps a pixel-sharp edge");
        using (var g = Graphics.FromImage(rendered)) PreviewImage.Draw(g, blurred, new(Point.Empty, source.Size));
        Check(rendered.GetPixel(0, 0).A == 255 && rendered.GetPixel(127, 63).R == 255 && rendered.GetPixel(63, 32).R > 0,
            "blurred preview fills the original bounds without transparent seams");
        using var narrow = new Bitmap(1, 9);
        using var small = PreviewImage.CreateBlurred(narrow);
        Check(small.Size == new Size(1, 3), "narrow and odd dimensions round up");

        // 同一条黑白边缘旋转 90 度，比较实际放大后的整条亮度曲线，而非仅检查中心点。
        static int[] Edge(bool vertical)
        {
            using var image = new Bitmap(vertical ? 257 : 149, vertical ? 149 : 257);
            using (var g = Graphics.FromImage(image))
            {
                g.Clear(Color.Black);
                g.FillRectangle(Brushes.White, vertical ? 128 : 0, vertical ? 0 : 128, image.Width, image.Height);
            }
            using var preview = PreviewImage.CreateBlurred(image);
            using (var g = Graphics.FromImage(image)) PreviewImage.Draw(g, preview, new(Point.Empty, image.Size));
            return Enumerable.Range(0, 257).Select(i => (int)image.GetPixel(vertical ? i : 74, vertical ? 74 : i).R).ToArray();
        }
        var x = Edge(true);
        var y = Edge(false);
        int error = x.Zip(y, (a, b) => Math.Abs(a - b)).Max();
        int spread = x.Count(c => c is >= 26 and <= 229);
        Check(error <= 2, $"horizontal/vertical edge profiles agree on odd sizes (max channel delta {error})");
        Check(spread is >= 28 and <= 34, $"frost softens the 10-90% luminance edge across {spread} pixels");
        using var solid = new Bitmap(75, 47);
        using (var g = Graphics.FromImage(solid)) g.Clear(Color.FromArgb(47, 105, 219));
        using var uniform = PreviewImage.CreateBlurred(solid);
        Check(uniform.GetPixel(0, 0).ToArgb() == Color.FromArgb(47, 105, 219).ToArgb() &&
            uniform.GetPixel(18, 11) == uniform.GetPixel(0, 0), "Gaussian edges preserve opaque constant RGB");
    }

    private sealed class TestOverlay(TargetApp app, Action resume) : OverlayForm(app, null, resume)
    {
        public void Down(Point p, int clicks = 1) => OnMouseDown(new(MouseButtons.Left, clicks, p.X, p.Y, 0));
        public void MoveTo(Point p) => OnMouseMove(new(MouseButtons.Left, 0, p.X, p.Y, 0));
        public void Up(Point p) => OnMouseUp(new(MouseButtons.Left, 1, p.X, p.Y, 0));
        public void Cancel() => OnMouseCaptureChanged(EventArgs.Empty);
        public void ClickThroughWndProc(Point p)
        {
            // 仅将鼠标消息交给当前测试窗体，不向系统发送全局输入。
            nint location = (p.Y << 16) | p.X;
            var down = Message.Create(Handle, 0x0201, 1, location);
            var up = Message.Create(Handle, 0x0202, 0, location);
            WndProc(ref down);
            WndProc(ref up);
        }
    }

    private static async Task TestOverlayInput(TrayHost host, TargetApp app, string settingsPath)
    {
        int resumes = 0;
        using var overlay = new TestOverlay(app, () => resumes++)
        {
            ShowInTaskbar = false, Bounds = new(-10000, -10000, 800, 450), MotionEnabled = true
        };
        overlay.Show();
        overlay.Refresh();
        var rect = overlay.ToggleBounds;
        var label = new Point(rect.Left + 40, rect.Top + rect.Height / 2);
        var flake = new Point(rect.Right - rect.Height / 2, label.Y);
        var body = new Point(60, 60);
        Check(rect.Width > rect.Height && rect.Contains(flake), "snowflake and text share a hit target");
        var savedAt = File.GetLastWriteTimeUtc(settingsPath);
        overlay.ClickThroughWndProc(flake); overlay.Refresh();
        Check(app.AutoFreeze && host.Snapshot().Apps.Single().Automatic && host.Monitoring && overlay.ToggleBounds == rect && resumes == 0,
            "single snowflake click updates tray and shell without resuming or moving the hit target");
        await WaitUntil(() => File.GetLastWriteTimeUtc(settingsPath) > savedAt &&
            JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(settingsPath))!.Whitelist.Single().AutoFreeze,
            "a single overlay click persists via the tray debounce without any additional save command");
        overlay.Down(flake, 2); overlay.Up(flake);
        Check(app.AutoFreeze && resumes == 0, "second half of a double click cannot undo the switch");
        overlay.Down(label); overlay.Up(label);
        Check(!app.AutoFreeze && !host.Monitoring && resumes == 0, "one click on the label also toggles");
        overlay.Down(label); overlay.MoveTo(body); overlay.Up(label);
        overlay.Down(flake); overlay.Up(body);
        overlay.Down(body); overlay.Up(label);
        overlay.Down(body); overlay.Cancel(); overlay.Up(body);
        Check(!app.AutoFreeze && resumes == 0, "leaving a toggle, crossing regions or losing capture cancels the gesture");
        var before = overlay.Location;
        overlay.Down(body); overlay.MoveTo(new(90, 80)); overlay.Up(body);
        Check(overlay.Location == new Point(before.X + 30, before.Y + 20) && resumes == 0, "dragging only moves the overlay");
        overlay.Down(body); overlay.Up(body);
        Check(resumes == 1, "one click on the body resumes exactly once");

        var identity = overlay.IdentityBounds;
        Check(!identity.IsEmpty && identity.Right == rect.Left && overlay.TopIdentityBounds.IsEmpty,
            "placeholder keeps app identity separate from the auto-freeze switch");
        var name = new Point(identity.Left + identity.Width / 2, label.Y);
        overlay.Down(name); overlay.Up(name);
        Check(resumes == 2 && !app.AutoFreeze, "clicking the app identity resumes instead of toggling auto-freeze");
        overlay.SetMaximizedFrame(Rectangle.Inflate(overlay.Bounds, -12, -12));
        using var bitmap = new Bitmap(overlay.Width, overlay.Height);
        overlay.DrawToBitmap(bitmap, new(Point.Empty, bitmap.Size));
        int stroke = overlay.LogicalToDeviceUnits(2);
        var border = bitmap.GetPixel(12, 90);
        Check(stroke >= 2 && border.B > 210 && border == bitmap.GetPixel(11 + stroke, 90) &&
            border != bitmap.GetPixel(12 + stroke, 90) && overlay.ToggleBounds.Right == rect.Right - 12,
            $"maximized overlay draws a {stroke}px border and toggle inside the visible area");
        using var still = new Bitmap(bitmap);
        using (var g = Graphics.FromImage(bitmap)) overlay.PaintOverlay(g, .65f);
        int inset = 12 + stroke + 1;
        Check(bitmap.GetPixel(400, inset).B > still.GetPixel(400, inset).B + 60 &&
            bitmap.GetPixel(400, 449 - inset).B > still.GetPixel(400, 449 - inset).B + 60 &&
            bitmap.GetPixel(inset, 225).B > still.GetPixel(inset, 225).B + 60 &&
            bitmap.GetPixel(799 - inset, 225).B > still.GetPixel(799 - inset, 225).B + 60,
            "light meets at all four edge midpoints inside the maximized work area");
        Check(bitmap.GetPixel(0, 225) == still.GetPixel(0, 225) && bitmap.GetPixel(400, 225) == still.GetPixel(400, 225),
            "no tint outside the work area or over the center of a frozen window");
        TestRim();
        TestBadges();
        app.State = FreezeState.Manual;
        Check(overlay.IsAnimating, "committed cover lights up its own border");
        FormStyle.RefreshMotion(new AppSettings { EnableAnimations = false });
        Check(!overlay.IsAnimating && !overlay.IsDisposed && !overlay.MotionEnabled, "disabling motion leaves a static cover");
        app.State = FreezeState.Running;
        using var cancelled = new TestOverlay(app, () => resumes++)
        {
            ShowInTaskbar = false, Bounds = new(-10000, -10000, 240, 180), MotionEnabled = true
        };
        cancelled.Show();
        cancelled.FadeOrDispose(overlay.Handle, Environment.ProcessId);
        Check(cancelled.IsDisposed && !cancelled.IsAnimating, "uncommitted rollback cannot start a resume transition");
    }

    private static void TestBadges()
    {
        var app = new TargetApp { ExePath = Path.Combine(Environment.SystemDirectory, "notepad.exe"), AppName = "Notes & Drafts" };
        using var cover = new OverlayForm(app, new Bitmap(200, 112), () => { }, blurred: true) { ClientSize = new(800, 448) };
        var top = cover.TopIdentityBounds;
        var bottom = cover.IdentityBounds;
        Check(!top.IsEmpty && !bottom.IsEmpty && top.Left < bottom.Left && top.Bottom < bottom.Top &&
            bottom.Right == cover.ToggleBounds.Left, "blurred preview has two readable identities and a distinct toggle");
        var next = new TargetApp { ExePath = Path.Combine(Temp, "missing.exe") };
        cover.ChangeOwner(next);
        Check(cover.Text == "missing" && cover.Icon?.Handle == SystemIcons.Application.Handle && cover.TopIdentityBounds.Width < top.Width,
            $"owner transfer refreshes both badges and uses icon and name fallbacks ({cover.Text}, {top.Width} -> {cover.TopIdentityBounds.Width})");
        cover.ChangeOwner(new TargetApp { AppName = new string('W', 200) });
        cover.ClientSize = new(cover.LogicalToDeviceUnits(198), cover.LogicalToDeviceUnits(96));
        using var bitmap = new Bitmap(cover.Width, cover.Height);
        using (var g = Graphics.FromImage(bitmap)) cover.PaintOverlay(g, 1);
        Check(cover.ClientRectangle.Contains(cover.TopIdentityBounds) && cover.IdentityBounds.Width > cover.IdentityBounds.Height &&
            !cover.TopIdentityBounds.IntersectsWith(cover.IdentityBounds) && cover.ToggleBounds.Width == cover.ToggleBounds.Height,
            "narrow previews truncate long names and keep an independent snowflake button");
        cover.ClientSize = new(9, 5);
        Check(cover.IdentityBounds.IsEmpty && cover.TopIdentityBounds.IsEmpty && cover.ToggleBounds.IsEmpty,
            "a tiny window never retains an invisible toggle target");
    }

    private static void TestRim()
    {
        using var background = new Bitmap(801, 451);
        using (var g = Graphics.FromImage(background)) g.Clear(Color.FromArgb(17, 28, 55));
        using var cover = new OverlayForm(App(A), new Bitmap(background), () => { }) { ClientSize = background.Size };
        using var image = new Bitmap(801, 451);
        void Paint(float time)
        {
            using var g = Graphics.FromImage(image);
            cover.PaintOverlay(g, time);
        }
        Paint(1);
        using var still = new Bitmap(image);
        var bounds = cover.ClientRectangle;
        int depth = FrostRim.Depth(bounds, cover.DeviceDpi);
        int offset = cover.LogicalToDeviceUnits(2) + 1;
        var center = Rectangle.Inflate(bounds, -depth, -depth);
        foreach (float time in new[] { 0f, .12f, .32f, .62f, .92f, 1f })
        {
            Paint(time);
            if (time == .12f)
                Check(image.GetPixel(100, offset).B > image.GetPixel(400, offset).B + 50,
                    "corner light leads the middle at the start of the transition");
            if (time == .62f)
                Check(image.GetPixel(400, offset).B > image.GetPixel(100, offset).B + 50,
                    "edge highlights converge and fade rather than looping");
            for (int y = center.Top; y < center.Bottom; y += 7)
                for (int x = center.Left; x < center.Right; x += 7)
                    if (image.GetPixel(x, y) != still.GetPixel(x, y)) throw new Exception($"Unexpected interior tint: {time} at {x}, {y}");
        }
        Check(image.GetPixel(400, offset) == still.GetPixel(400, offset), "frames preserve the interior and return to the static outline");
        using var tiny = new Bitmap(9, 5);
        using var surface = Graphics.FromImage(tiny);
        FrostRim.Draw(surface, new(0, 0, 9, 5), 192, .5f, false);
        Check(tiny.GetPixel(3, 0).B > 200, "very small windows use the plain outline without overlapping effects");
    }

    private static string ShellExe => Environment.GetEnvironmentVariable("WINTOMBSTONE_TEST_SHELL") ??
        Path.GetFullPath(Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "ShellExecutable").Value!);

    private static async Task TestHost()
    {
        string path = Path.Combine(Temp, "tray.json");
        using var core = new CoreManager(path);
        core.Settings.HotkeyKey = (int)Keys.F21;
        using var host = new TrayHost(core, open: false);
        Check(!host.Visible && !host.Monitoring && host.ShellPid == null, "idle tray needs neither a window nor a polling timer");
        var a = App(A);
        var b = App(B);
        core.Settings.Whitelist.Add(a);
        core.Settings.Whitelist.Add(b);
        await host.HandleCommand(new(ShellAction.Automatic, B.Path, 1));
        await host.HandleCommand(new(ShellAction.Timeout, B.Path, 500));
        var snapshot = host.Snapshot();
        Check(host.Monitoring && snapshot.Apps[1] is { Automatic: true, Seconds: 500 }, "auto monitoring and immutable row snapshot");
        await host.HandleCommand(new(ShellAction.Move, B.Path, Destination: A.Path));
        await host.HandleCommand(new(ShellAction.Automatic, B.Path));
        Check(!host.Monitoring && core.Settings.Whitelist[0] == b && snapshot.Apps[1].Automatic, "reorder retains identity and last auto switch stops monitoring");
        await host.HandleCommand(new(ShellAction.Remove, A.Path));
        await host.HandleCommand(new(ShellAction.Timeout, A.Path, 9));
        Check(core.Settings.Whitelist.Count == 1 && b.TimeoutSeconds == 500, "stale command cannot edit another row");
        core.Flush();
        await TestOverlayInput(host, b, path);
        var settings = snapshot.Options;
        settings.BlurScreenshots = true;
        settings.EnableAnimations = false;
        settings.Theme = "Dark";
        settings.LinkedApps["editor.exe"] = ["renderer.exe"];
        Check(!core.Settings.BlurScreenshots && core.Settings.LinkedApps.Count == 0, "snapshot draft isolated");
        await host.HandleCommand(new(ShellAction.Save, Options: settings));
        core.Flush();
        using var saved = new SettingsStore(path);
        Check(saved.Settings is { BlurScreenshots: true, EnableAnimations: false, Theme: "Dark" } &&
            saved.Settings.LinkedApps.ContainsKey("EDITOR.EXE") && saved.Settings.Whitelist.Single().ExePath == B.Path,
            "preferences commit preserves live list and case-insensitive rules");
        Check(core.IsBlacklisted(ShellExe), "settings UI cannot freeze itself");
    }

    private static async Task WaitUntil(Func<bool> ready, string reason)
    {
        for (int i = 0; i < 240 && !ready(); i++) await Task.Delay(50);
        Check(ready(), reason);
    }

    private static async Task<Process> OpenShell(TrayHost host)
    {
        host.Open(executable: ShellExe, hidden: true);
        await WaitUntil(() => host.ShellReady, "WinUI render acknowledgment via anonymous pipes");
        var child = Process.GetProcessById(host.ShellPid!.Value);
        _ = child.Handle;
        await WaitUntil(() => { child.Refresh(); return child.MainWindowHandle != 0; }, "offscreen shell owns its window");
        return child;
    }

    private static async Task CloseShell(TrayHost host, Process child)
    {
        Check(child.CloseMainWindow(), "normal WinUI close requested");
        await WaitUntil(() => host.ShellPid == null && child.HasExited, "closing releases UI process and leaves tray alive");
        Check(child.ExitCode == 0, "shell exited cleanly");
    }

    private static async Task ShellLifecycle()
    {
        using var core = new CoreManager(Path.Combine(Temp, "lifecycle.json"));
        core.Settings.HotkeyKey = (int)Keys.F21;
        using var tray = new TrayHost(core, false);
        using (var child = await OpenShell(tray))
        {
            tray.Open(ShellPage.Settings, ShellExe, hidden: true);
            Check(tray.ShellPid == child.Id, "a second open reuses the live UI");
            core.Settings.Whitelist.Add(App(A));
            await Task.Delay(350);
            await CloseShell(tray, child);
        }
        using (var child = await OpenShell(tray))
        {
            NativeHelper.ShowWindowAsync(child.MainWindowHandle, 7); // SW_SHOWMINNOACTIVE
            await WaitUntil(() => child.HasExited && tray.ShellPid == null, "minimizing unloads the WinUI process");
        }
        using (var child = await OpenShell(tray))
        {
            tray.Dispose();
            await WaitUntil(() => child.HasExited, "EOF closes UI when tray is disposed");
        }
    }

    private static async Task Bench()
    {
        using var core = new CoreManager(Path.Combine(Temp, "bench.json"));
        core.Settings.HotkeyKey = (int)Keys.F21;
        using var tray = new TrayHost(core, false);
        using var child = await OpenShell(tray);
        await Task.Delay(800);
        child.Refresh();
        Console.WriteLine($"Open Shell Private={child.PrivateMemorySize64/1048576d:F1} MiB, WS={child.WorkingSet64/1048576d:F1} MiB");
        await CloseShell(tray, child);
        await Task.Delay(2500);
        using var p = Process.GetCurrentProcess();
        var time = p.TotalProcessorTime;
        await Task.Delay(10000); p.Refresh();
        Console.WriteLine($"Idle 10s Private={p.PrivateMemorySize64/1048576d:F1} MiB, WS={p.WorkingSet64/1048576d:F1} MiB, CPU={(p.TotalProcessorTime-time).TotalMilliseconds:F1} ms, Handles={p.HandleCount}");
    }

    private static async Task Render()
    {
        static void Save(Form form, string name)
        {
            if (!form.Visible)
            {
                form.StartPosition = FormStartPosition.Manual;
                form.Location = new Point(-12000, -12000);
                form.ShowInTaskbar = false;
                form.Opacity = 0;
                form.Show();
            }
            Application.DoEvents();
            form.Refresh();
            using var bmp = new Bitmap(form.Width, form.Height);
            form.DrawToBitmap(bmp, new Rectangle(Point.Empty, form.Size));
            bmp.Save(Path.Combine(Temp, name + ".png"));
        }
        var apps = new AppRow[]
        {
            new(Path.Combine(Environment.SystemDirectory, "notepad.exe"), "Notepad", FreezeState.Automatic, true, 60),
            new(Path.Combine(Environment.SystemDirectory, "mspaint.exe"), "Paint", FreezeState.Running, false, 30),
            new(Path.Combine(Environment.SystemDirectory, "calc.exe"), "Calculator", FreezeState.Manual, true, 120)
        };
        async Task Capture(string name, string theme, string lang = "CN", int category = -1, bool empty = false)
        {
            var prefs = new Preferences { Theme = theme, Language = lang };
            var state = new ShellSnapshot(prefs, empty ? [] : apps, CoreManager.SystemBlacklist.ToArray(), FormStyle.SystemMotion, true,
                category >= 0 ? ShellPage.Settings : ShellPage.Home);
            string output = Path.Combine(Temp, name + ".png");
            using var child = Process.Start(new ProcessStartInfo(ShellExe)
            {
                WorkingDirectory = Path.GetDirectoryName(ShellExe)!, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                ArgumentList = { "--offscreen", "--render", output, "--category", category.ToString() }
            })!;
            var error = child.StandardError.ReadToEndAsync();
            await child.StandardInput.WriteLineAsync(JsonSerializer.Serialize(state));
            await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20));
            if (child.ExitCode != 0 || !File.Exists(output)) throw new Exception($"{name} {child.ExitCode}: {await error}");
            using var image = new Bitmap(output);
            Check(image.Width > 600 && image.Height > 400, $"WinUI rendered {name} at {image.Size}");
        }
        await Capture("main", "Light");
        await Capture("dark", "Dark");
        await Capture("empty", "Light", empty: true);
        await Capture("main-en", "Dark", "EN");
        await Capture("settings", "Light", category: 0);
        await Capture("appearance", "Dark", category: 1);
        await Capture("appearance-en", "Light", "EN", 1);
        await Capture("blocked", "Light", category: 2);
        await Capture("linked", "Dark", category: 3);
        var demo = new TargetApp { ExePath = Path.Combine(AppContext.BaseDirectory, "WinTombstone.exe"), AppName = "WinTombstone" };
        using var original = new Bitmap(Path.Combine(Temp, "main.png"));
        foreach (bool blur in new[] { false, true })
        {
            using var overlay = new OverlayForm(demo, blur ? PreviewImage.CreateBlurred(original) : new Bitmap(original), () => { }, blur);
            overlay.ClientSize = original.Size;
            Save(overlay, blur ? "blurred" : "clear");
            using var frame = new Bitmap(overlay.Width, overlay.Height);
            using (var g = Graphics.FromImage(frame)) overlay.PaintOverlay(g, .5f);
            frame.Save(Path.Combine(Temp, blur ? "rim-blurred.png" : "rim.png"));
        }
        using var full = new Bitmap(3840, 2160, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        var runtime = Stopwatch.StartNew();
        long before = GC.GetAllocatedBytesForCurrentThread();
        using var reduced = PreviewImage.CreateBlurred(full);
        long managed = GC.GetAllocatedBytesForCurrentThread() - before;
        runtime.Stop();
        Check(managed < 256 * 1024, $"4K blur uses a bounded row cache ({managed / 1024} KiB managed allocations)");
        Console.WriteLine($"4K downscale + Gaussian blur: {runtime.Elapsed.TotalMilliseconds:F1} ms");
        Check(reduced.Size == new Size(960, 540) && Image.GetPixelFormatSize(reduced.PixelFormat) == 32,
            "4K preview reduces to a 960 x 540 bitmap at 32 bits per pixel");
    }

    // 唯一的可执行路径，绝不按名称操作用户的其他应用。
    private static async Task NativeCycle(bool withShell)
    {
        string exe = Path.Combine(Temp, "Probe.exe");
        foreach (var file in Directory.GetFiles(AppContext.BaseDirectory, "WinTombstone*"))
            File.Copy(file, Path.Combine(Temp, Path.GetFileName(file)), true);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "WinTombstone.Checks.exe"), exe);
        string beat = Path.Combine(Temp, "heartbeat.txt");
        using var child = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, ArgumentList = { "--probe", beat } })!;
        try
        {
            long time = 0;
            int foreground = Environment.ProcessId;
            using var core = new CoreManager(Path.Combine(Temp, "probe-settings.json"), () => foreground, () => time);
            var messages = new List<string>();
            core.Error += messages.Add;
            core.Settings.FreezeChildProcesses = false;
            var app = new TargetApp { AppName = "Probe", ExePath = exe };
            core.Settings.Whitelist.Add(app);
            for (int i = 0; i < 100 && !File.Exists(beat); i++) await Task.Delay(50);
            var target = NativeHelper.Inspect(child.Id) ?? throw new Exception("Probe unavailable");
            Check(File.Exists(beat) && target.Path == exe && NativeHelper.Snapshot().Roots(exe).Single() == target, "probe identity confirmed");
            var hwnd = child.MainWindowHandle;
            Check(hwnd != 0 && NativeHelper.IsWindowVisible(hwnd), "probe has a window");
            Console.WriteLine($"Windows animations: {NativeHelper.ClientAnimationsEnabled()}, remote session: {SystemInformation.TerminalServerSession}");
            var pending = core.FreezeAsync(app, expected: target.Key);
            core.RestoreAll();
            Check(!await pending && !app.IsFrozen, "restore all supersedes pending freeze");
            Check(!await core.FreezeAsync(app, expected: new(target.Key.Pid, 0)) && !app.IsFrozen && NativeHelper.IsWindowVisible(hwnd), "outdated shortcut target ignored");
            app.AutoFreeze = true;
            time = 4000;
            await core.TickAsync();
            time += 29000;
            await core.TickAsync();
            Check(!app.IsFrozen, "newly discovered process has not timed out");
            time += 1000;
            await core.TickAsync();
            Check(app.IsAutoFrozen && !NativeHelper.IsWindowVisible(hwnd), "automatic freeze after measured timeout");
            foreground = child.Id;
            await core.TickAsync();
            await Task.Delay(100);
            Check(!app.IsFrozen && NativeHelper.IsWindowVisible(hwnd), "automatic foreground resume");
            foreground = Environment.ProcessId;
            time += 3000;
            await core.TickAsync();
            time += 31000;
            var tick = core.TickAsync();
            foreground = child.Id;
            await tick;
            Check(!app.IsFrozen && NativeHelper.IsWindowVisible(hwnd), "foreground change during observation prevents freeze");
            foreground = Environment.ProcessId;
            for (int i = 0; i < 3; i++)
            {
                core.Settings.BlurScreenshots = i == 1;
                core.Settings.EnableAnimations = i == 0;
                core.Settings.AlwaysAnimate = i == 0;
                FormStyle.RefreshMotion(core.Settings);
                Check(await core.FreezeAsync(app, expected: target.Key) && !NativeHelper.IsWindowVisible(hwnd), "native freeze and hide");
                var overlay = Application.OpenForms.OfType<OverlayForm>().Single();
                Check(overlay.Committed && overlay.MotionEnabled == FormStyle.AllowMotion(core.Settings), "overlay follows commit and system animation policy");
                Check(overlay.IsAnimating == (i == 0), $"real freeze respects motion setting ({overlay.MotionEnabled}, DPI {overlay.DeviceDpi})");
                var size = overlay.ClientSize;
                var expectedSize = i == 1 ? new Size((size.Width + 3) / 4, (size.Height + 3) / 4) : size;
                Check(overlay.PreviewSize == expectedSize, $"live overlay retains expected bitmap dimensions: {expectedSize}");
                Check(!overlay.IdentityBounds.IsEmpty && overlay.TopIdentityBounds.IsEmpty == (i != 1),
                    "live cover identifies the app at bottom right and only repeats it on blurred previews");
                foreground = child.Id;
                time += 3000;
                await core.TickAsync();
                Check(app.State == FreezeState.Manual, "foreground does not undo manual freeze");
                foreground = Environment.ProcessId;
                await Task.Delay(100);
                var stamp = File.GetLastWriteTimeUtc(beat);
                await Task.Delay(240);
                Check(stamp == File.GetLastWriteTimeUtc(beat), "probe heartbeat suspended");
                if (i == 1)
                {
                    Application.OpenForms.OfType<OverlayForm>().Single().Close();
                    await Task.Delay(100);
                    Check(!app.IsFrozen, "closing a cover requests resume");
                }
                else
                {
                    if (i == 0) await WaitUntil(() => !overlay.IsAnimating, "rim light releases its timer while the job stays frozen");
                    nint handle = overlay.Handle;
                    Check(core.Unfreeze(app), "native resume");
                    if (i == 0)
                    {
                        Check(!app.IsFrozen && overlay.IsFading && overlay.IsAnimating && overlay.Handle == handle &&
                            (NativeHelper.GetWindowLong(handle, NativeHelper.GWL_EXSTYLE) & 0x08080020) == 0x08080020,
                            "resume immediately releases job and fades the same click-through nonactivating HWND");
                        await WaitUntil(() => File.GetLastWriteTimeUtc(beat) > stamp && NativeHelper.IsWindowVisible(hwnd),
                            "probe resumes during the exit transition");
                        Check(!overlay.IsDisposed, "animation does not gate probe recovery");
                    }
                }
                if (i != 0) Check(overlay.IsDisposed, "motion off disposes the cover immediately");
                await WaitUntil(() => overlay.IsDisposed && !overlay.IsAnimating, "restored window retains no animation timer or cover");
                await WaitUntil(() => File.GetLastWriteTimeUtc(beat) > stamp && NativeHelper.IsWindowVisible(hwnd), "heartbeat and window restored");
            }
            core.Settings.EnableAnimations = core.Settings.AlwaysAnimate = true;
            Check(await core.FreezeAsync(app, expected: target.Key), "start fast transition reversal");
            var first = Application.OpenForms.OfType<OverlayForm>().Single();
            Check(first.IsAnimating && core.Unfreeze(app) && first.IsFading, "resume can interrupt the edge animation");
            await WaitUntil(() => NativeHelper.IsWindowVisible(hwnd), "probe visible before quick refreeze");
            Check(await core.FreezeAsync(app, expected: target.Key) && first.IsDisposed &&
                Application.OpenForms.OfType<OverlayForm>().Count() == 1, "refreeze retires the previous fading surface");
            var second = Application.OpenForms.OfType<OverlayForm>().Single();
            Check(core.RestoreAll() && second.IsFading, "restore-all resumes without waiting for animation");
            core.Settings.EnableAnimations = false;
            FormStyle.RefreshMotion(core.Settings);
            Check(second.IsDisposed && !second.IsAnimating, "disabling motion releases a fading cover immediately");
            await WaitUntil(() => NativeHelper.IsWindowVisible(hwnd), "probe ready for stress cycles");
            app.AutoFreeze = false;
            Check(core.MonitorInterval == 15000, "cached jobs only require low-frequency cleanup");
            using var runner = Process.GetCurrentProcess();
            static int CountHandles(Process process)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                process.Refresh();
                return process.HandleCount;
            }
            int baseline = CountHandles(runner);
            // 多轮实体冻结，确保不会为同一进程不断嵌套 Job 或遗留墓碑窗口。
            for (int cycle = 0; cycle < 40; cycle++)
            {
                core.Settings.BlurScreenshots = cycle % 2 == 0;
                core.Settings.EnableAnimations = cycle % 4 < 2;
                if (!await core.FreezeAsync(app, expected: target.Key) || !core.RestoreAll())
                    throw new InvalidOperationException($"Repeated freeze {cycle}: {string.Join("; ", messages)}");
                for (int wait = 0; wait < 80 && (!NativeHelper.IsWindowVisible(hwnd) || Application.OpenForms.OfType<OverlayForm>().Any()); wait++)
                    await Task.Delay(10);
                if (!NativeHelper.IsWindowVisible(hwnd) || Application.OpenForms.OfType<OverlayForm>().Any())
                    throw new InvalidOperationException($"Window not restored: {cycle}");
            }
            Check(!app.IsFrozen && !core.Busy, "40 native cycles across both motion and preview modes restore the window and leave no overlays");
            int after = CountHandles(runner);
            Check(after - baseline < 16, $"handle count bounded after 40 cycles ({baseline} -> {after})");
            Check(messages.Count == 1 && messages[0] == Localization.Get("NotRunning"), "only stale shortcut reports a failure");
            if (withShell)
            {
                core.Settings.HotkeyKey = (int)Keys.F21;
                using var tray = new TrayHost(core, false);
                using (var ui = await OpenShell(tray))
                {
                    await tray.HandleCommand(new(ShellAction.Freeze, app.ExePath));
                    Check(tray.Snapshot().Apps.Single().Frozen && !NativeHelper.IsWindowVisible(hwnd), "tray command freezes only its tracked probe");
                    await CloseShell(tray, ui);
                    Check(app.IsFrozen && Application.OpenForms.OfType<OverlayForm>().Single().Visible, "closing WinUI cannot drop the job or its cover");
                }
                using (var ui = await OpenShell(tray))
                {
                    await tray.HandleCommand(new(ShellAction.Resume, app.ExePath));
                    await WaitUntil(() => !app.IsFrozen && NativeHelper.IsWindowVisible(hwnd), "reopened UI session resumes original window");
                    await CloseShell(tray, ui);
                }
            }
            core.Settings.EnableAnimations = core.Settings.AlwaysAnimate = true;
            Check(await core.FreezeAsync(app, expected: target.Key), "native freeze before shutdown");
            core.Dispose();
            Check(!Application.OpenForms.OfType<OverlayForm>().Any(), "shutdown discards pending animated covers synchronously");
            await Task.Delay(200);
            Check(!app.IsFrozen && NativeHelper.IsWindowVisible(hwnd), "dispose restores owned window and releases session");
        }
        finally { if (!child.HasExited) { child.Kill(); await child.WaitForExitAsync(); } }
    }

    private sealed class Probe : Form
    {
        protected override bool ShowWithoutActivation => true;
        private readonly System.Windows.Forms.Timer _timer = new() { Interval = 40 };
        public Probe(string beat)
        {
            Text = "WinTombstone Test Probe";
            StartPosition = FormStartPosition.Manual;
            Bounds = new(-8000, -8000, 300, 180);
            _timer.Tick += (_, _) => File.WriteAllText(beat, Environment.TickCount64.ToString());
            _timer.Start();
        }
    }

    private sealed class FakeJob : IProcessJob
    {
        public bool Exited { get; set; }
        public bool Assigned { get; private set; }
        public bool Frozen, FailFreeze, FailResume, Disposed;
        public int Freezes;
        public void SetFrozen(bool frozen)
        {
            if (frozen) Assigned = true;
            if (frozen ? FailFreeze : FailResume) throw new IOException();
            Frozen = frozen;
            if (frozen) Freezes++;
        }
        public void Dispose() => Disposed = true;
    }
    private sealed class FakeCover : IWindowCover
    {
        public bool FailHide, FailRestore;
        public bool Hidden { get; private set; }
        public TargetApp? Owner;
        public void ChangeOwner(TargetApp owner) => Owner = owner;
        public void HideOriginal() { Hidden = true; if (FailHide) throw new IOException(); }
        public void Restore(bool activate) { if (FailRestore) throw new IOException(); Hidden = false; }
    }
}
