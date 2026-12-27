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
    private static readonly string[] Styles = [AnimationStyles.LightRealm, AnimationStyles.Frost];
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
                TestEdgeSamples();
                TestObservation();
                TestFreezeMouse();
                Trace.Listeners.Add(new TextWriterTraceListener(Console.Error)); Trace.AutoFlush = true;
                await TestHost();
                await TestDelayedFade();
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
        Check(!window.Hidden && !jobs[A.Key].Frozen, "registration alone must leave the original and job running");
        window.HideOriginal();
        jobs[C.Key].FailFreeze = true;
        try { ledger.Commit(a, false); } catch (IOException) { }
        Check(!a.IsFrozen && !ledger.Contains(a) && !window.Hidden && !jobs[A.Key].Frozen, "partial failure rolls back job and window");
        jobs[C.Key].FailFreeze = false;
        ledger.Reserve(a, [A, C]);
        var shared = new FakeCover();
        ledger.Attach(C.Key, shared);
        shared.HideOriginal();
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
        try { ledger.Attach(reused.Key, bad); bad.HideOriginal(); } catch (IOException) { ledger.Release(a); }
        Check(!bad.Hidden && !ledger.Contains(a) && jobs[reused.Key].Disposed, "hide failure restores window and releases unused process handle");
        ledger.Reserve(a, [reused]);
        ledger.Attach(reused.Key, window);
        window.HideOriginal();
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

    private static void TestFreezeMouse()
    {
        // 只模拟前台 HWND 和鼠标状态，不抢占真实桌面的焦点、捕获或全局剪裁。
        const int original = 101, cover = 102, other = 103;
        Check(FreezeMouse.Begin(true, original, original, cover) == null &&
            FreezeMouse.Begin(false, other, original, cover) == null && FreezeMouse.Begin(false, 0, original, cover) == null,
            "automatic and background freezes never take ownership of the mouse");
        static FreezeMouse Start() => FreezeMouse.Begin(false, original, original, cover)!;
        var mouse = Start();
        Check(mouse.Check(original, false, false) == default && mouse.AfterHideRequested(original, cover, true) &&
            !mouse.AfterHideRequested(original, cover, true) && mouse.Check(original, true, false) == (true, false),
            "a free cursor waits for the hide request, then a denied handoff cannot be retried by a re-lock");
        mouse = Start();
        Check(!mouse.AfterHideRequested(original, cover, false) && !mouse.AfterHideRequested(original, cover, true) &&
            mouse.Check(original, false, true) == default && mouse.Check(original, true, false) == (true, false),
            "an already hidden original or unavailable cover skips handoff permanently but still allows unclipping");
        mouse = Start();
        Check(mouse.Check(other, false, false) == default && !mouse.AfterHideRequested(original, cover, true) &&
            !Start().AfterHideRequested(other, cover, true) && !Start().AfterHideRequested(0, cover, true) &&
            !Start().AfterHideRequested(original, other, true),
            "switching away, losing foreground or replacing the cover disarms the handoff");
        mouse = Start();
        Check(mouse.Check(cover, false, false) == default && !mouse.AfterHideRequested(original, cover, true) &&
            !Start().AfterHideRequested(cover, cover, true),
            "a preview that already received focus never requests it again");
        mouse = Start();
        Check(mouse.Check(original, true, false) == (true, true) && mouse.Check(original, true, false) == (true, false) &&
            !mouse.AfterHideRequested(original, cover, true),
            "release the first clip and re-locks without repeating a denied focus request");
        Check(mouse.Check(cover, false, false) == (false, false) && mouse.Check(cover, true, false) == (true, false),
            "an active preview only clears the target's renewed mouse constraint");
        Check(mouse.Check(other, true, true) == default && mouse.Check(cover, true, false, final: true) == default,
            "switching away permanently disarms the release, including the final check");
        mouse = Start();
        Check(mouse.Check(original, false, true) == (false, true) && mouse.Check(original, false, true) == default,
            "a hidden or captured cursor gets one focus handoff without changing the cursor counter");
        Check(mouse.Check(cover, true, false, final: true) == (true, false) && mouse.Check(cover, true, false) == default &&
            Start().Check(original, true, true, final: true) == (true, false),
            "commit clears a last target clip once and never asks for focus");

        var desktop = new Rectangle(-1920, 0, 4480, 1440);
        var game = new Rectangle(-1920, 0, 1920, 1080);
        Check(NativeHelper.IsTargetClip(game, game, desktop) && NativeHelper.IsTargetClip(new(-1000, 400, 1, 1), game, desktop) &&
            !NativeHelper.IsTargetClip(desktop, desktop, desktop) && !NativeHelper.IsTargetClip(new(20, 20, 40, 40), game, desktop),
            "only a real clip inside the target counts, including a game on a negative-coordinate monitor");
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
            Check(s.AnimationStyle == AnimationStyles.LightRealm && probe.AnimationStyle == AnimationStyles.LightRealm,
                "legacy settings without a style and new preferences both use LightRealm");
            var policy = new ShellSnapshot(probe, [], [], false, true);
            Check(!policy.Motion && (policy with { SystemMotion = true }).Motion, "system motion preference is followed by default");
            probe.AlwaysAnimate = true;
            Check(policy.Motion && FormStyle.AllowMotion(probe), "per-app motion opt-in works independently of Windows");
            probe.EnableAnimations = false;
            Check(!policy.Motion && !FormStyle.AllowMotion(probe), "explicit motion off takes precedence");
            var draft = s.CopyPreferences(); draft.Blacklist.Add("ignored.exe");
            draft.BlurScreenshots = true;
            draft.AnimationStyle = AnimationStyles.Frost;
            draft.AlwaysAnimate = true;
            draft.EnableAnimations = false;
            Check(s.Blacklist.Count == 0 && !s.BlurScreenshots && s.EnableAnimations && s.AnimationStyle == AnimationStyles.LightRealm,
                "editing a preference copy leaves the original intact");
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
            Check(draft.BlurScreenshots && !draft.EnableAnimations && draft.AlwaysAnimate && draft.AnimationStyle == AnimationStyles.Frost,
                "turning motion off preserves the style and system override across a save and reopen");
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
        foreach (string oldStyle in new[] { "Aurora", "unknown" })
        {
            File.WriteAllText(path, $$"""{"AnimationStyle":"{{oldStyle}}","EnableAnimations":false,"Theme":"Dark"}""");
            using var old = new SettingsStore(path);
            Check(old.Settings is { AnimationStyle: AnimationStyles.LightRealm, EnableAnimations: false, Theme: "Dark" },
                $"{oldStyle} falls back to LightRealm without resetting other preferences");
        }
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

    private static void TestEdgeSamples()
    {
        // 红绿通道编码客户区坐标。最大化可见区四侧裁切不对称，不能把整张预览缩放进 frame。
        var client = new Rectangle(0, 0, 256, 192);
        var frame = new Rectangle(24, 20, 200, 140);
        const int depth = 24;
        using var source = new Bitmap(client.Width, client.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        for (int y = 0; y < source.Height; y++)
            for (int x = 0; x < source.Width; x++) source.SetPixel(x, y, Color.FromArgb(x, y, 9));
        using var blurred = PreviewImage.CreateBlurred(source);
        foreach (var image in new[] { source, blurred })
        {
            var samples = new EdgeSamples(image, client, frame, depth);
            bool Correct(int inset)
            {
                bool At(int edge, int x, int y)
                {
                    var c = Color.FromArgb(samples.Sample(edge, .25f, (float)inset / depth));
                    return Math.Abs(c.R - x) <= 3 && Math.Abs(c.G - y) <= 3 && c.B == 9;
                }
                // 顺时针走每条边的四分之一，再沿各自的法线向内采样。
                return At(0, 74, 20 + inset) && At(1, 223 - inset, 55) &&
                    At(2, 173, 159 - inset) && At(3, 24 + inset, 124);
            }
            Check(Correct(0) && Correct(depth) && Correct(depth * 3 / 2) &&
                samples.Matches(image, client, frame, depth) && !samples.Matches(image, client, client, depth),
                $"{image.Size} edge samples follow the cropped frame clockwise at the rim and 1.5 depths inward");
        }
    }

    private sealed class TestOverlay(TargetApp app, Action resume) : OverlayForm(app, null, resume)
    {
        internal bool CoverReadyAtHide { get; private set; }

        protected override void WndProc(ref Message m)
        {
            // 两窗同一 UI 线程，在原窗收到隐藏通知时取样，不给延后的 WM_PAINT 补画机会。
            const int WM_SHOWWINDOW = 0x0018;
            if (m.Msg == WM_SHOWWINDOW && m.WParam == 0)
            {
                nint above = NativeHelper.GetWindow(m.HWnd, NativeHelper.GW_HWNDPREV);
                CoverReadyAtHide = FromHandle(above) is OverlayForm { Committed: false, IsAnimating: false } cover &&
                    cover.Bounds == Bounds && cover.Visible && !NativeHelper.GetUpdateRect(above, out _, false);
            }
            base.WndProc(ref m);
        }

        public void Recreate() => RecreateHandle();
        public void Down(Point p, int clicks = 1) => OnMouseDown(new(MouseButtons.Left, clicks, p.X, p.Y, 0));
        public void MoveTo(Point p) => OnMouseMove(new(MouseButtons.Left, 0, p.X, p.Y, 0));
        public void Up(Point p) => OnMouseUp(new(MouseButtons.Left, 1, p.X, p.Y, 0));
        public void Cancel() => OnMouseCaptureChanged(EventArgs.Empty);
        // 仅调用自建覆盖窗的鼠标处理函数，不移动光标、抢捕获或发送全局输入。
        private static void Mouse(OverlayForm cover, string method, Point p) =>
            typeof(OverlayForm).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(cover, [new MouseEventArgs(MouseButtons.Left, 1, p.X, p.Y, 0)]);
        public static void ClickBody(OverlayForm cover)
        {
            Mouse(cover, nameof(OnMouseDown), new(40, 40));
            Mouse(cover, nameof(OnMouseUp), new(40, 40));
        }
        public static Point Drag(OverlayForm cover)
        {
            var start = new Point(40, 40);
            var delta = new Size(47, 29);
            var target = cover.Location + delta;
            Mouse(cover, nameof(OnMouseDown), start);
            Mouse(cover, nameof(OnMouseMove), start + delta);
            Mouse(cover, nameof(OnMouseUp), start);
            Check(cover.Location == target && !SystemInformation.VirtualScreen.IntersectsWith(cover.Bounds),
                "the real cover follows a drag outside the virtual desktop");
            return target;
        }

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

    // 读取 HWND 的实际 alpha，同时检查预览可操作、淡出穿透且不接收激活。
    private static int CoverAlpha(nint handle, bool fading = false)
    {
        const int mask = NativeHelper.WS_EX_LAYERED | NativeHelper.OverlayFadeStyles;
        int expected = fading ? mask : NativeHelper.WS_EX_LAYERED;
        return (NativeHelper.GetWindowLong(handle, NativeHelper.GWL_EXSTYLE) & mask) == expected &&
            NativeHelper.GetLayeredWindowAttributes(handle, out _, out byte alpha, out uint flags) && flags == 2 ? alpha : -1;
    }

    private static bool OpaqueCover(nint handle) => CoverAlpha(handle) == 255;

    private static bool CoversWindow(nint original, nint cover)
    {
        // HWND_TOP 只保证调用线程当时的插入意图；验证实际全局窗口链，含隐藏 IME 窗口。
        for (int i = 0; i < 32 && original != 0; i++)
        {
            original = NativeHelper.GetWindow(original, NativeHelper.GW_HWNDPREV);
            if (original == cover) return true;
        }
        return false;
    }

    private static async Task TestOverlayInput(TrayHost host, TargetApp app, string settingsPath)
    {
        int resumes = 0;
        using var overlay = new TestOverlay(app, () => resumes++)
        {
            ShowInTaskbar = false, Bounds = new(-10000, -10000, 800, 450), MotionEnabled = true,
            AnimationStyle = AnimationStyles.Frost
        };
        Check(OpaqueCover(overlay.Handle), "cover is layered, opaque and interactive before the first show");
        overlay.Recreate();
        Check(OpaqueCover(overlay.Handle), "a recreated handle starts with the same opaque surface");
        overlay.Show();
        overlay.Refresh();
        var rect = overlay.ToggleBounds;
        var label = new Point(rect.Left + 40, rect.Top + rect.Height / 2);
        var flake = new Point(rect.Right - rect.Height / 2, label.Y);
        var body = new Point(60, 60);
        Check(rect.Width > rect.Height && rect.Contains(flake), "snowflake and text share a hit target");
        overlay.ClickThroughWndProc(flake); overlay.Refresh();
        Check(app.AutoFreeze && host.Snapshot().Apps.Single().Automatic && host.Monitoring && overlay.ToggleBounds == rect && resumes == 0,
            "single snowflake click updates tray and shell without resuming or moving the hit target");
        await WaitUntil(() => ReadSaved(settingsPath).Whitelist.Single().AutoFreeze,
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
        TestAnimationStyles();
        TestBadges();
        // 模拟系统禁动但选择始终播放。首帧已经覆盖，尚未启动入场，不能先露出一圈实色边框。
        overlay.ApplyMotion(new Preferences { AlwaysAnimate = true }, systemMotion: false);
        overlay.DrawToBitmap(bitmap, overlay.ClientRectangle);
        var backdrop = bitmap.GetPixel(0, 90);
        Check(overlay.MotionEnabled && bitmap.GetPixel(12, 90) == backdrop && bitmap.GetPixel(11 + stroke, 90) == backdrop &&
            bitmap.GetPixel(400, 12) == backdrop && bitmap.GetPixel(bitmap.Width - 13, 225) == backdrop && bitmap.GetPixel(400, bitmap.Height - 13) == backdrop,
            "Always play starts LightRealm on the clean preview, including all four maximized edges");
        app.State = FreezeState.Preparing;
        overlay.StartRim();
        overlay.DrawToBitmap(bitmap, overlay.ClientRectangle);
        Check(!overlay.Committed && overlay.IsAnimating && overlay.HasRenderCache, "the live preview animates before commit");
        FormStyle.RefreshMotion(new AppSettings { EnableAnimations = false });
        Check(!overlay.IsAnimating && !overlay.IsDisposed && !overlay.MotionEnabled && !overlay.HasRenderCache,
            "disabling motion releases the active timer and buffers");
        app.State = FreezeState.Running;
        overlay.ApplyMotion(new Preferences(), systemMotion: false);
        app.State = FreezeState.Manual;
        overlay.DrawToBitmap(bitmap, overlay.ClientRectangle);
        Check(!overlay.IsAnimating && !overlay.HasRenderCache && bitmap.GetPixel(12, 90) != border &&
            bitmap.GetPixel(400, inset) != still.GetPixel(400, inset),
            "a system-suppressed freeze paints the silver rim immediately without a timer or cache");
        app.State = FreezeState.Running;
        using var cancelled = new TestOverlay(app, () => resumes++)
        {
            ShowInTaskbar = false, Bounds = new(-10000, -10000, 240, 180), MotionEnabled = true
        };
        cancelled.Show();
        cancelled.FadeOrDispose(overlay.Handle, Environment.ProcessId);
        Check(cancelled.IsDisposed && !cancelled.IsAnimating, "uncommitted rollback cannot start a resume transition");

        // 复用自己的屏外测试窗作为原窗，仅检查交接，不创建或冻结 Job。
        var target = NativeHelper.Inspect(Environment.ProcessId)!;
        using var missing = new WindowPreview(target, overlay.Handle, overlay.Bounds, false, true);
        var fallback = new WindowCover(missing, app, new AppSettings { AlwaysAnimate = true }, () => { });
        try
        {
            fallback.ShowPreview();
            var placeholder = Application.OpenForms.OfType<OverlayForm>().Single(w => w != overlay);
            Check(placeholder.PreviewSize == null && OpaqueCover(placeholder.Handle),
                "a missing blurred capture uses an opaque placeholder, never a translucent one");
        }
        finally { fallback.Restore(false); }
        using var preview = new WindowPreview(target, overlay.Handle, overlay.Bounds, false, false);
        var cover = new WindowCover(preview, app, new AppSettings { EnableAnimations = false }, () => { });
        try
        {
            var elapsed = Stopwatch.StartNew();
            cover.ShowPreview();
            Check(!cover.Hidden && !cover.ReadyToHide, "the static preview does not hide the original on its first paint");
            await WaitUntil(() => cover.TryStartPreview() && cover.ReadyToHide, "the minimum static preview interval completed");
            cover.FinishPreview();
            Check(elapsed.ElapsedMilliseconds >= 500 && cover.CanHide, "static handoff waits at least half a second");
            // 在最后一次检查前模拟透明度被重置，验证读取的是实际 HWND，而不是内部的进度值。
            var surface = Application.OpenForms.OfType<OverlayForm>().Single(w => w != overlay).Handle;
            Check(NativeHelper.SetOverlayAlpha(surface, 128) && !cover.CanHide && !cover.Hidden &&
                NativeHelper.SetOverlayAlpha(surface, 255) && cover.CanHide, "a translucent surface cannot replace the original");
            cover.HideOriginal();
            await WaitUntil(() => cover.Hidden, "the offscreen test window received the hide request");
            Check(overlay.CoverReadyAtHide, "the static cover is already painted in place above the original at WM_SHOWWINDOW hide");
            Check(cover.CanCommit && NativeHelper.SetOverlayAlpha(surface, 128) && !cover.CanCommit,
                "a surface that lost opacity after hiding also blocks job suspension");
        }
        finally { cover.Restore(false); }
        await WaitUntil(() => NativeHelper.IsWindowVisible(overlay.Handle), "a failed final opacity check can still restore the original");
    }

    private static async Task TestDelayedFade()
    {
        // 原窗使用独立的屏外 HWND，刻意推迟 Show，期间托盘消息循环和淡出计时器仍在运行。
        using var original = new BackgroundAnchor
        {
            StartPosition = FormStartPosition.Manual, ShowInTaskbar = false, Bounds = new(-10000, -10000, 360, 240)
        };
        OverlayForm Release(string style)
        {
            var app = App(A);
            var cover = new TestOverlay(app, () => { })
            {
                ShowInTaskbar = false, Bounds = original.Bounds, AnimationStyle = style
            };
            cover.Show();
            app.State = FreezeState.Manual; // 静态提交，随后开启动效，不用等待一次完整入场。
            cover.MotionEnabled = true;
            cover.Refresh();
            cover.FadeOrDispose(original.Handle, Environment.ProcessId);
            return cover;
        }

        foreach (var style in Styles)
        {
            using var cover = Release(style);
            nint handle = cover.Handle;
            await Task.Delay(150);
            int alpha = CoverAlpha(handle, fading: true);
            Check(!cover.OriginalShown && cover.IsAnimating && alpha == 255,
                $"{style} stays opaque and click-through while the original is still hidden");

            int duration = style == AnimationStyles.Frost ? 330 : 480;
            var visible = Stopwatch.StartNew();
            original.Show();
            int changes = 0;
            while (!cover.IsDisposed && visible.ElapsedMilliseconds < 2000)
            {
                int next = CoverAlpha(handle, fading: true);
                if (next < 0 || next > alpha || (next < 255 && !cover.OriginalShown))
                    throw new InvalidOperationException($"{style} fade lost its surface or reversed ({alpha} -> {next})");
                // S 曲线前四分之一仍有约 84% 不透明度，不能在原窗刚显示时就跳至半透明。
                if (visible.ElapsedMilliseconds < duration / 4 && next < 200)
                    throw new InvalidOperationException($"{style} skipped the start of its fade ({next})");
                if (next < alpha) changes++;
                alpha = next;
                await Task.Delay(12);
            }
            Check(cover.IsDisposed && !cover.IsAnimating && !cover.HasRenderCache && changes >= 3 &&
                visible.ElapsedMilliseconds >= duration, $"{style} gets the full {duration} ms fade after visibility ({changes} alpha steps)");
            original.Hide();
        }

        using var absent = Release(AnimationStyles.LightRealm);
        await WaitUntil(() => absent.IsDisposed && !absent.IsAnimating && !absent.OriginalShown,
            "an original that never becomes visible cannot keep the fade timer or cover alive");
    }

    private static void TestBadges()
    {
        var app = new TargetApp { ExePath = Path.Combine(Environment.SystemDirectory, "notepad.exe"), AppName = "Notes & Drafts" };
        using var cover = new OverlayForm(app, new Bitmap(200, 112), () => { }, blurred: true);
        cover.ClientSize = new(cover.LogicalToDeviceUnits(800), cover.LogicalToDeviceUnits(448));
        var top = cover.TopIdentityBounds;
        var bottom = cover.IdentityBounds;
        Check(!top.IsEmpty && !bottom.IsEmpty && top.Left < cover.ClientSize.Width / 4 && top.Top < cover.ClientSize.Height / 4 &&
            top.Left < bottom.Left && top.Bottom < bottom.Top &&
            bottom.Right == cover.ToggleBounds.Left, "blurred preview has two readable identities and a distinct toggle");

        // 纯色底图上分别检查图标和名称的笔画，避开圆角、分隔线和开关；光有布局矩形不算绘制成功。
        using var clear = new OverlayForm(app, new Bitmap(800, 448), () => { }) { ClientSize = cover.ClientSize };
        using var missing = new OverlayForm(app, null, () => { }) { ClientSize = cover.ClientSize };
        using var missingBlur = new OverlayForm(app, null, () => { }, blurred: true) { ClientSize = cover.ClientSize };
        using var frame = new Bitmap(cover.ClientSize.Width, cover.ClientSize.Height);
        bool HasIdentity(Rectangle badge)
        {
            int inset = badge.Height / 4, split = badge.Left + badge.Height;
            bool HasDetail(int left, int right)
            {
                var first = frame.GetPixel(left, badge.Top + inset).GetBrightness();
                for (int y = badge.Top + inset; y < badge.Bottom - inset; y++)
                    for (int x = left; x < right; x++)
                        if (Math.Abs(frame.GetPixel(x, y).GetBrightness() - first) > .1f) return true;
                return false;
            }
            return badge.Width > badge.Height && HasDetail(badge.Left + inset, split - inset) && HasDetail(split, badge.Right - inset);
        }
        foreach (var (preview, blur, name) in new[]
        {
            (clear, false, "sharp"), (cover, true, "blurred"),
            (missing, false, "sharp placeholder"), (missingBlur, true, "blurred placeholder")
        })
        {
            using (var g = Graphics.FromImage(frame)) { g.Clear(Color.Black); preview.PaintOverlay(g, 1); }
            var identity = preview.IdentityBounds;
            Check(identity.Right == preview.ToggleBounds.Left && identity.Right > frame.Width / 2 && identity.Top > frame.Height / 2 &&
                HasIdentity(identity) && preview.TopIdentityBounds.IsEmpty == !blur && HasIdentity(top) == blur,
                $"{name}: icon and name at bottom right, repeated at top left only in blur mode");
        }

        // 半透明底板会透出少量光色；只比较圆角内侧的图标和字形，允许底色轻微变化。
        cover.AnimationStyle = AnimationStyles.LightRealm;
        cover.MotionEnabled = true;
        using var still = PaintFrame(cover, 1);
        using var moving = PaintFrame(cover, .35f);
        bool Stable(Rectangle badge)
        {
            int inset = badge.Height / 5, changed = 0;
            for (int y = badge.Top + inset; y < badge.Bottom - inset; y++)
                for (int x = badge.Left + inset; x < badge.Right - inset; x++)
                    if (Math.Abs(still.GetPixel(x, y).GetBrightness() - moving.GetPixel(x, y).GetBrightness()) > .15f) changed++;
            return changed < inset;
        }
        Check(Stable(top) && Stable(bottom) && Stable(cover.ToggleBounds), "LightRealm leaves both badges and toggle undistorted");

        var next = new TargetApp { ExePath = Path.Combine(Temp, "missing.exe") };
        cover.ChangeOwner(next);
        Check(cover.Text == "missing" && cover.Icon?.Handle == SystemIcons.Application.Handle && cover.TopIdentityBounds.Width < top.Width,
            $"owner transfer refreshes both badges and uses icon and name fallbacks ({cover.Text}, {top.Width} -> {cover.TopIdentityBounds.Width})");
        using var linked = new OverlayForm(next, null, () => { }, blurred: true,
            windowExePath: Path.Combine(AppContext.BaseDirectory, "WinTombstone.exe"));
        var identityBefore = (linked.Text, linked.Icon?.Handle);
        linked.ChangeOwner(app);
        Check(linked.Text == "WinTombstone" && linked.Icon != null && linked.Icon.Handle != SystemIcons.Application.Handle &&
            identityBefore == (linked.Text, linked.Icon?.Handle), "a linked window keeps its own executable name and icon on owner transfer");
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

    private static void TestAnimationStyles()
    {
        var plain = new Bitmap(512, 288, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        using (var g = Graphics.FromImage(plain))
        {
            g.Clear(Color.FromArgb(17, 28, 55));
            g.FillRectangle(Brushes.SlateBlue, 180, 96, 150, 90);
        }
        using var control = new OverlayForm(App(A), plain, () => { }) { ClientSize = plain.Size };
        var background = plain.Clone(control.ClientRectangle, plain.PixelFormat);
        using (var g = Graphics.FromImage(background))
            for (int y = 8; y < 48; y += 16)
                for (int x = 8; x < background.Width; x += 16) g.FillRectangle(Brushes.White, x, y, 8, 8);
        using var cover = new OverlayForm(App(A), background, () => { }) { ClientSize = background.Size, AnimationStyle = AnimationStyles.Frost };
        using var frame = new Bitmap(background.Width, background.Height);
        // 同一张底图按进度取样，不等动画时钟，也不依赖特定 DPI 下的参考图。
        Color[] Sample(float progress)
        {
            using (var g = Graphics.FromImage(frame)) cover.PaintOverlay(g, progress);
            var pixels = new Color[frame.Width / 4 * (frame.Height / 4)];
            int i = 0;
            for (int y = 1; y < frame.Height; y += 4)
                for (int x = 1; x < frame.Width; x += 4) pixels[i++] = frame.GetPixel(x, y);
            return pixels;
        }
        static bool Different(Color[] a, Color[] b) => a.Zip(b, (x, y) =>
            Math.Abs(x.R - y.R) + Math.Abs(x.G - y.G) + Math.Abs(x.B - y.B)).Count(delta => delta >= 16) >= 16;

        var blue = Sample(1);
        cover.MotionEnabled = true;
        Check(Different(Sample(.5f), blue) && Sample(1).SequenceEqual(blue), "Ice Blue settles back to its original outline");
        cover.AnimationStyle = AnimationStyles.LightRealm;
        var start = Sample(0);
        var frozen = Sample(1);
        Check(Different(start, frozen) && Different(Sample(.35f), frozen) && frozen.SequenceEqual(Sample(1)) && !cover.HasRenderCache,
            "LightRealm opens into a repeatable refractive still without retaining render resources");
        cover.ApplyMotion(new Preferences { EnableAnimations = false }, systemMotion: true);
        Check(blue.SequenceEqual(Sample(1)), "Off preserves the plain Ice Blue outline");
        cover.ApplyMotion(new Preferences(), systemMotion: false);
        Check(!cover.MotionEnabled && frozen.SequenceEqual(Sample(1)), "system suppression preserves the same LightRealm still");
        TestRefraction(control, cover);
    }

    private static Bitmap PaintFrame(OverlayForm cover, float progress)
    {
        var frame = new Bitmap(cover.ClientSize.Width, cover.ClientSize.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        using var g = Graphics.FromImage(frame);
        cover.PaintOverlay(g, progress);
        return frame;
    }

    private static void TestRefraction(OverlayForm plain, OverlayForm striped)
    {
        plain.AnimationStyle = striped.AnimationStyle = AnimationStyles.LightRealm;
        plain.MotionEnabled = striped.MotionEnabled = true;
        using var start = PaintFrame(striped, 0);
        using var control = PaintFrame(plain, 1);
        using var frozen = PaintFrame(striped, 1);
        // 纯色底图的最外一行/列也应有折射的变化，既不能残留固定描边，也不能留一像素空隙。
        static bool Textured(int length, Func<int, Color> pixel) =>
            Enumerable.Range(1, 9).Select(i => pixel(length * i / 10)).Distinct().Count() >= 3;
        Check(Textured(control.Width, x => control.GetPixel(x, 0)) && Textured(control.Width, x => control.GetPixel(x, control.Height - 1)) &&
            Textured(control.Height, y => control.GetPixel(0, y)) && Textured(control.Height, y => control.GetPixel(control.Width - 1, y)),
            "the LightRealm material reaches all four outer edges without a separate solid line");
        // 静止边带必须仍然折射截图。只比较白色短纹之间的暗隙，排除两图共有的叠彩。
        int displaced = 0;
        for (int y = 4; y < 48; y++)
            for (int x = 32; x < frozen.Width - 32; x += 2)
                if ((x % 16 == 4 || y % 16 == 4) &&
                    frozen.GetPixel(x, y).GetBrightness() - control.GetPixel(x, y).GetBrightness() > .07f) displaced++;
        for (int y = frozen.Height / 4; y < frozen.Height * 3 / 4; y += 5)
            for (int x = frozen.Width / 4; x < frozen.Width * 3 / 4; x += 5)
                if (frozen.GetPixel(x, y) != start.GetPixel(x, y)) throw new Exception($"LightRealm changed the center at {x}, {y}");
        Check(displaced >= 16, $"the settled rim still refracts the striped edge ({displaced} samples) without changing the center");
    }

    private static void TestRim()
    {
        using var background = new Bitmap(801, 451);
        using (var g = Graphics.FromImage(background)) g.Clear(Color.FromArgb(17, 28, 55));
        using var cover = new OverlayForm(App(A), new Bitmap(background), () => { })
        {
            ClientSize = background.Size, AnimationStyle = AnimationStyles.Frost, MotionEnabled = true
        };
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
        FrostRim.Draw(surface, new(0, 0, 9, 5), 192, .5f);
        Check(tiny.GetPixel(3, 0).B > 200, "very small windows use the plain outline without overlapping effects");
    }

    private static string ShellExe => Environment.GetEnvironmentVariable("WINTOMBSTONE_TEST_SHELL") ??
        Path.GetFullPath(Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "ShellExecutable").Value!);

    private static AppSettings ReadSaved(string path)
    {
        // 轮询时允许宿主原子替换配置，不让检查本身造成文件占用。
        using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return JsonSerializer.Deserialize<AppSettings>(file)!;
    }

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
        await WaitUntil(() => !ReadSaved(path).Whitelist.Single().AutoFreeze, "the last toggle change reached disk before editing preferences");
        var settings = snapshot.Options;
        settings.BlurScreenshots = true;
        settings.AnimationStyle = AnimationStyles.Frost;
        settings.AlwaysAnimate = true;
        settings.Theme = "Dark";
        settings.LinkedApps["editor.exe"] = ["renderer.exe"];
        Check(!core.Settings.BlurScreenshots && core.Settings.LinkedApps.Count == 0, "snapshot draft isolated");
        var first = new ShellCommand(ShellAction.Save, Options: settings, PreferenceRevision: snapshot.PreferenceRevision + 1);
        await host.HandleCommand(first);
        var next = host.Snapshot();
        next.Options.EnableAnimations = false;
        await host.HandleCommand(new(ShellAction.Save, Options: next.Options, PreferenceRevision: next.PreferenceRevision + 1));
        await host.HandleCommand(first); // 模拟旧版本迟到，既不能回滚新偏好，也不能改回旧列表。
        var latest = host.Snapshot();
        Check(latest.PreferenceRevision == first.PreferenceRevision + 1 && !latest.Options.EnableAnimations &&
            core.Settings.Whitelist.Single() == b && latest.Apps.Single() is { Automatic: false, Seconds: 500 },
            "the latest preference revision wins without replacing the live app or reverting its state");
        await WaitUntil(() => ReadSaved(path) is { AnimationStyle: AnimationStyles.Frost, EnableAnimations: false },
            "the latest preference edit reaches disk through the debounce without flush or shutdown");
        using var saved = new SettingsStore(path);
        Check(saved.Settings is { BlurScreenshots: true, EnableAnimations: false, AlwaysAnimate: true, Theme: "Dark", AnimationStyle: AnimationStyles.Frost } &&
            saved.Settings.LinkedApps.TryGetValue("EDITOR.EXE", out var links) && links is ["renderer.exe"] && saved.Settings.Whitelist.Single().ExePath == B.Path &&
            !File.ReadAllText(path).Contains(nameof(ShellCommand.PreferenceRevision)),
            "autosave preserves appearance, live list and case-insensitive links but not the session revision");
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
            string preview = blur ? "blurred" : "clear";
            Save(overlay, preview);
            overlay.MotionEnabled = true;
            using var frame = new Bitmap(overlay.Width, overlay.Height);
            foreach (string style in Styles)
            {
                overlay.AnimationStyle = style;
                foreach (int percent in new[] { 0, 20, 50, 80, 100 })
                {
                    using (var g = Graphics.FromImage(frame)) overlay.PaintOverlay(g, percent / 100f);
                    frame.Save(Path.Combine(Temp, $"motion-{style}-{preview}-{percent}.png"));
                    if (style == AnimationStyles.Frost && percent == 50)
                        frame.Save(Path.Combine(Temp, blur ? "rim-blurred.png" : "rim.png"));
                }
            }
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

    private sealed class BackgroundAnchor : Form
    {
        protected override bool ShowWithoutActivation => true;
    }

    // 唯一的可执行路径，绝不按名称操作用户的其他应用。
    private static async Task NativeCycle(bool withShell)
    {
        // 在同一个 UI 回合内比较解冻前后的实际绘制，不让计时器推进相位。
        static int[] RimLine(OverlayForm window)
        {
            using var bitmap = new Bitmap(window.ClientSize.Width, window.ClientSize.Height);
            window.DrawToBitmap(bitmap, window.ClientRectangle);
            int y = window.LogicalToDeviceUnits(6);
            return Enumerable.Range(0, bitmap.Width).Select(x => bitmap.GetPixel(x, y).ToArgb() & 0xffffff).ToArray();
        }

        string exe = Path.Combine(Temp, "Probe.exe");
        foreach (var file in Directory.GetFiles(AppContext.BaseDirectory, "WinTombstone*"))
            File.Copy(file, Path.Combine(Temp, Path.GetFileName(file)), true);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "WinTombstone.Checks.exe"), exe);
        string beat = Path.Combine(Temp, "heartbeat.txt");
        string shown = beat + ".shown";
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
            async Task<OverlayForm> DuringEntry(Task request, bool animated)
            {
                await WaitUntil(() => request.IsCompleted || Application.OpenForms.OfType<OverlayForm>().Any(w =>
                        !w.IsFading && w.IsAnimating == animated && CoversWindow(hwnd, w.Handle)),
                    "freeze prepares a cover without blocking the host");
                var cover = Application.OpenForms.OfType<OverlayForm>().Single(w => !w.IsFading);
                bool blending = animated && core.Settings.BlurScreenshots;
                int alpha = CoverAlpha(cover.Handle);
                Check(!request.IsCompleted && core.Busy && app.Busy && !app.IsFrozen && !cover.Committed &&
                    cover.IsAnimating == animated && (blending ? alpha is > 0 and < 255 : alpha == 255) && NativeHelper.IsWindowVisible(hwnd) &&
                    CoversWindow(hwnd, cover.Handle),
                    $"{(animated ? cover.AnimationStyle : "static")} cover precedes hiding and job suspension (blur={core.Settings.BlurScreenshots}, alpha={alpha})");
                return cover;
            }
            async Task CheckBlurEntry(OverlayForm cover, Task request)
            {
                var handle = cover.Handle;
                int alpha = CoverAlpha(handle), steps = 0;
                while (alpha < 255 && !request.IsCompleted)
                {
                    await Task.Delay(12);
                    int next = CoverAlpha(handle);
                    if (next < alpha || !NativeHelper.IsWindowVisible(hwnd) || !CoversWindow(hwnd, handle))
                        throw new InvalidOperationException($"blur entry lost coverage or reversed ({alpha} -> {next})");
                    if (next > alpha) steps++;
                    alpha = next;
                }
                Check(steps >= 2 && alpha == 255 && cover.IsAnimating && !cover.Committed && !request.IsCompleted,
                    $"{cover.AnimationStyle} blur reaches full opacity during entry, before the original is hidden ({steps} steps)");
            }
            Console.WriteLine($"Windows animations: {NativeHelper.ClientAnimationsEnabled()}, remote session: {SystemInformation.TerminalServerSession}");
            var pending = core.FreezeAsync(app, expected: target.Key);
            core.RestoreAll();
            Check(!await pending && !app.IsFrozen, "restore all supersedes pending freeze");
            Check(!await core.FreezeAsync(app, expected: new(target.Key.Pid, 0)) && !app.IsFrozen && NativeHelper.IsWindowVisible(hwnd), "outdated shortcut target ignored");
            // 模拟另一个窗口叠在后台应用上方。只调整两个屏外测试窗，不依赖用户前台或 WinUI 刚退出时的层序。
            var desktop = SystemInformation.VirtualScreen;
            using var anchor = new BackgroundAnchor
            {
                StartPosition = FormStartPosition.Manual, ShowInTaskbar = false,
                Bounds = new(desktop.Left - 2048, desktop.Top - 2048, 160, 90)
            };
            anchor.Show();
            Check(NativeHelper.SetWindowPos(hwnd, anchor.Handle, 0, 0, 0, 0, NativeHelper.SWP_ASYNCWINDOWPOS |
                NativeHelper.SWP_NOOWNERZORDER | NativeHelper.SWP_NOMOVE | NativeHelper.SWP_NOSIZE | NativeHelper.SWP_NOACTIVATE),
                "position the background probe below a nonactivating test window");
            await WaitUntil(() => NativeHelper.IsDirectlyAbove(anchor.Handle, hwnd), "the probe starts in the background");
            app.AutoFreeze = true;
            time = 4000;
            await core.TickAsync();
            time += 29000;
            await core.TickAsync();
            Check(!app.IsFrozen, "newly discovered process has not timed out");
            time += 1000;
            await core.TickAsync();
            Check(app.IsAutoFrozen && !NativeHelper.IsWindowVisible(hwnd), "automatic freeze after measured timeout");
            var automaticCover = Application.OpenForms.OfType<OverlayForm>().Single();
            Check(NativeHelper.IsDirectlyAbove(anchor.Handle, automaticCover.Handle) &&
                NativeHelper.GetForegroundWindow() != automaticCover.Handle, "automatic freeze keeps the cover below the other window and inactive");
            foreground = child.Id;
            await core.TickAsync();
            await WaitUntil(() => !app.IsFrozen && NativeHelper.IsWindowVisible(hwnd), "automatic foreground resume");
            foreground = Environment.ProcessId;
            time += 3000;
            await core.TickAsync();
            time += 31000;
            var tick = core.TickAsync();
            foreground = child.Id;
            await tick;
            Check(!app.IsFrozen && NativeHelper.IsWindowVisible(hwnd), "foreground change during observation prevents freeze");
            foreground = Environment.ProcessId;
            core.Settings.EnableAnimations = core.Settings.AlwaysAnimate = true;
            time += 3000;
            await core.TickAsync();
            time += 31000;
            var automatic = core.TickAsync();
            var interrupted = await DuringEntry(automatic, true);
            foreground = child.Id;
            await automatic;
            Check(!core.Busy && !app.IsFrozen && interrupted.IsDisposed && NativeHelper.IsWindowVisible(hwnd),
                "returning to the app during auto-freeze cancels entry before hiding");
            foreground = Environment.ProcessId;
            foreach (var (style, animated, blur) in new[]
            {
                (AnimationStyles.LightRealm, true, false), (AnimationStyles.Frost, false, true),
                (AnimationStyles.Frost, true, false), (AnimationStyles.Frost, false, false),
                (AnimationStyles.LightRealm, true, true), (AnimationStyles.Frost, true, true)
            })
            {
                core.Settings.BlurScreenshots = blur;
                core.Settings.EnableAnimations = core.Settings.AlwaysAnimate = animated;
                core.Settings.AnimationStyle = style;
                FormStyle.RefreshMotion(core.Settings);
                var started = Stopwatch.StartNew();
                var freezing = core.FreezeAsync(app, expected: target.Key);
                var overlay = await DuringEntry(freezing, animated);
                nint handle = overlay.Handle;
                var earlier = File.GetLastWriteTimeUtc(beat);
                if (animated && blur) await CheckBlurEntry(overlay, freezing);
                await WaitUntil(() => File.GetLastWriteTimeUtc(beat) > earlier, "the probe heartbeat continues under the cover");
                Check(!freezing.IsCompleted && NativeHelper.IsWindowVisible(hwnd), "the running original remains visible during entry");
                Check(await freezing && !NativeHelper.IsWindowVisible(hwnd), "native freeze and hide");
                Check(started.ElapsedMilliseconds >= 500 && overlay.Committed && !overlay.IsAnimating && overlay.Handle == handle && OpaqueCover(handle) &&
                    overlay.MotionEnabled == FormStyle.AllowMotion(core.Settings) && overlay.AnimationStyle == core.Settings.AnimationStyle,
                    $"entry finishes before commit without replay ({(animated ? overlay.AnimationStyle : "static")}, {started.ElapsedMilliseconds} ms)");
                var size = overlay.ClientSize;
                var expectedSize = blur ? new Size((size.Width + 3) / 4, (size.Height + 3) / 4) : size;
                Check(overlay.PreviewSize == expectedSize, $"live overlay retains expected bitmap dimensions: {expectedSize}");
                Check(!overlay.IdentityBounds.IsEmpty && overlay.TopIdentityBounds.IsEmpty == !blur,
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
                File.Delete(shown); // 探针已冻结，不会读到上一轮显示记录。
                var targetPoint = TestOverlay.Drag(overlay);
                Check(app.IsFrozen && !NativeHelper.IsWindowVisible(hwnd), "dragging leaves the original hidden and frozen");
                if (!animated && blur)
                {
                    overlay.Close();
                    await WaitUntil(() => !app.IsFrozen, "closing a cover requests resume");
                }
                else
                {
                    if (!animated)
                    {
                        core.Settings.EnableAnimations = core.Settings.AlwaysAnimate = true;
                        FormStyle.RefreshMotion(core.Settings);
                        Check(overlay.Handle == handle && OpaqueCover(handle), "enabling frost on a frozen cover keeps its surface");
                    }
                    var settled = core.Settings.EnableAnimations ? RimLine(overlay) : null;
                    Check(!overlay.HasRenderCache, "a frozen repaint retains no frame, scaled preview or edge samples");
                    Check(core.Unfreeze(app), "native resume");
                    if (settled != null)
                    {
                        Check(settled.SequenceEqual(RimLine(overlay)), $"{overlay.AnimationStyle} release starts at the static rim without a second flash");
                        Check(!app.IsFrozen && overlay.IsFading && overlay.IsAnimating && overlay.Handle == handle &&
                            (NativeHelper.GetWindowLong(handle, NativeHelper.GWL_EXSTYLE) & 0x08080020) == 0x08080020,
                            "resume immediately releases job and fades the same click-through nonactivating HWND");
                        await WaitUntil(() => File.GetLastWriteTimeUtc(beat) > stamp && NativeHelper.IsWindowVisible(hwnd),
                            "probe resumes during the exit transition");
                        Check(!overlay.IsDisposed, "animation does not gate probe recovery");
                    }
                }
                if (!core.Settings.EnableAnimations) Check(overlay.IsDisposed, "motion off disposes the cover immediately");
                await WaitUntil(() => overlay.IsDisposed && !overlay.IsAnimating, "restored window retains no animation timer or cover");
                await WaitUntil(() => File.GetLastWriteTimeUtc(beat) > stamp && NativeHelper.IsWindowVisible(hwnd), "heartbeat and window restored");
                await WaitUntil(() => File.Exists(shown), "probe recorded its first visible WM_WINDOWPOSCHANGED");
                string[] firstShow = File.ReadAllText(shown).Split(';');
                if (core.Settings.EnableAnimations)
                    Check(firstShow[1] == handle.ToString(), "the first visible frame is already directly below the fading cover");
                string firstPosition = firstShow[0];
                Check(firstPosition == $"{targetPoint.X},{targetPoint.Y}" && NativeHelper.GetWindowRect(hwnd, out var rect) &&
                    rect.Left == targetPoint.X && rect.Top == targetPoint.Y,
                    $"dragged restore (motion={core.Settings.EnableAnimations}, blur={core.Settings.BlurScreenshots}): first visible {firstPosition} and final position match {targetPoint}");
            }
            core.Settings.EnableAnimations = core.Settings.AlwaysAnimate = true;
            core.Settings.AnimationStyle = AnimationStyles.LightRealm;
            var clicking = core.FreezeAsync(app, expected: target.Key);
            var entering = await DuringEntry(clicking, true);
            TestOverlay.ClickBody(entering);
            Check(!await clicking && entering.IsDisposed && !entering.IsAnimating && !app.IsFrozen && !core.Busy &&
                NativeHelper.IsWindowVisible(hwnd), "clicking during entry cancels without hiding, suspending or starting a fade");
            core.Settings.EnableAnimations = false;
            var closing = core.FreezeAsync(app, expected: target.Key);
            var toClose = await DuringEntry(closing, false);
            toClose.Close();
            Check(!await closing && toClose.IsDisposed && !app.IsFrozen && !core.Busy && NativeHelper.IsWindowVisible(hwnd),
                "closing a static preview leaves the running original visible");
            var waiting = core.FreezeAsync(app, expected: target.Key);
            var still = await DuringEntry(waiting, false);
            Check(core.RestoreAll() && !await waiting && still.IsDisposed && !core.Busy && NativeHelper.IsWindowVisible(hwnd),
                "restore-all cancels the static hold without a late freeze");
            var moving = core.FreezeAsync(app, expected: target.Key);
            var stale = await DuringEntry(moving, false);
            var newLocation = stale.Location - new Size(35, 18);
            Check(NativeHelper.SetWindowPos(hwnd, 0, newLocation.X, newLocation.Y, 0, 0,
                NativeHelper.SWP_NOZORDER | NativeHelper.SWP_NOSIZE | NativeHelper.SWP_NOACTIVATE | NativeHelper.SWP_ASYNCWINDOWPOS),
                "the probe accepts a move while its preview is still on screen");
            Check(!await moving && stale.IsDisposed && !app.IsFrozen && !core.Busy && NativeHelper.IsWindowVisible(hwnd) &&
                NativeHelper.GetWindowRect(hwnd, out var moved) && moved.Left == newLocation.X && moved.Top == newLocation.Y,
                "a stale preview cannot hide or reposition an original that moved during entry");
            core.Settings.EnableAnimations = true;
            Check(await core.FreezeAsync(app, expected: target.Key), "freeze after cancelling entry");
            var first = Application.OpenForms.OfType<OverlayForm>().Single();
            Check(core.Unfreeze(app) && first.IsFading, "committed freeze still fades on resume");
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
                core.Settings.AnimationStyle = Styles[cycle / 4 % Styles.Length];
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
                    core.Settings.EnableAnimations = core.Settings.AlwaysAnimate = true;
                    core.Settings.BlurScreenshots = true;
                    core.Settings.AnimationStyle = AnimationStyles.LightRealm;
                    var started = Stopwatch.StartNew();
                    var request = tray.HandleCommand(new(ShellAction.Freeze, app.ExePath));
                    var cover = await DuringEntry(request, true);
                    var state = tray.Snapshot();
                    state.Options.EnableAnimations = false;
                    await tray.HandleCommand(new(ShellAction.Save, Options: state.Options, PreferenceRevision: state.PreferenceRevision + 1));
                    Check(!cover.IsAnimating && OpaqueCover(cover.Handle) && !request.IsCompleted && NativeHelper.IsWindowVisible(hwnd),
                        "disabling motion during blur entry makes the cover opaque and retains the static hold");
                    await request;
                    state = tray.Snapshot();
                    Check(started.ElapsedMilliseconds >= 500 && state.Apps.Single().Frozen && !NativeHelper.IsWindowVisible(hwnd),
                        "a motion-only settings change still lets the freeze commit after the minimum hold");
                    state.Options.EnableAnimations = true;
                    state.Options.AnimationStyle = AnimationStyles.LightRealm;
                    await tray.HandleCommand(new(ShellAction.Save, Options: state.Options, PreferenceRevision: state.PreferenceRevision + 1));
                    Check(app.IsFrozen && !NativeHelper.IsWindowVisible(hwnd) && cover.Visible && !cover.IsAnimating && cover.AnimationStyle == AnimationStyles.LightRealm,
                        "applying a style to a live cover keeps the same frozen session and hidden original");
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
        private bool _hidden;
        private string? _firstVisible;

        protected override void WndProc(ref Message m)
        {
            // 只锁存隐藏后首次已可见的位置和上方 HWND，不能被之后的移动或调层覆盖。
            const int WM_WINDOWPOSCHANGED = 0x0047;
            if (m.Msg == WM_WINDOWPOSCHANGED)
            {
                bool visible = NativeHelper.IsWindowVisible(m.HWnd);
                if (!visible) _firstVisible = null;
                else if (_hidden && NativeHelper.GetWindowRect(m.HWnd, out var rect))
                    _firstVisible = $"{rect.Left},{rect.Top};{NativeHelper.GetWindow(m.HWnd, NativeHelper.GW_HWNDPREV)}";
                _hidden = !visible;
            }
            base.WndProc(ref m);
        }

        public Probe(string beat)
        {
            Text = "WinTombstone Test Probe";
            StartPosition = FormStartPosition.Manual;
            var desktop = SystemInformation.VirtualScreen;
            Bounds = new(desktop.Left - 2048, desktop.Top - 2048, 300, 180);
            _timer.Tick += (_, _) =>
            {
                // 不在窗口消息里做 I/O；心跳只负责发布锁存值，不在这里重新读取窗口位置。
                File.WriteAllText(beat, Environment.TickCount64.ToString());
                if (_firstVisible is { } first)
                {
                    File.WriteAllText(beat + ".tmp", first);
                    File.Move(beat + ".tmp", beat + ".shown", overwrite: true);
                    _firstVisible = null;
                }
            };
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
