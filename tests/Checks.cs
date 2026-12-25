using System.Diagnostics;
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
                TestRegistry();
                TestCatalog();
                TestSettings();
                TestPreview();
                TestObservation();
                if (args.Contains("--render")) Render();
                if (args.Contains("--native")) { Trace.Listeners.Add(new TextWriterTraceListener(Console.Error)); await NativeCycle(); }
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
            Check(!s.BlurScreenshots && s.EnableAnimations, "old settings default to a sharp preview and system motion");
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
    }

    private static void Render()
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
        using var core = new CoreManager(Path.Combine(Temp, "ui.json"));
        core.Settings.HotkeyKey = (int)Keys.F16;
        using var form = new MainForm(core);
        Save(form, "empty");
        core.Settings.Whitelist.Add(new() { AppName = "Studio", State = FreezeState.Automatic, AutoFreeze = true });
        core.Settings.Whitelist.Add(new() { AppName = "Text Editor", TimeoutSeconds = 120 });
        core.Settings.Whitelist.Add(new() { AppName = "Browser", State = FreezeState.RecoveryRequired });
        Save(form, "main");
        using var settings = new SettingsForm(core.Settings, draft => { core.Settings.ApplyPreferences(draft); return true; });
        Save(settings, "settings");
        var tabs = settings.Controls.OfType<TabControl>().Single();
        tabs.SelectedIndex = 2;
        Save(settings, "linked");
        Check(tabs.SelectedTab!.Controls[0].Controls.OfType<Button>().All(b => b.Height >= 25), "linked settings actions fit at current DPI");
        tabs.SelectedIndex = 1;
        Save(settings, "blocked");
        tabs.SelectedIndex = 3;
        Save(settings, "appearance");
        var options = tabs.SelectedTab!.Controls[0].Controls;
        var quality = options.OfType<RadioButton>().ToArray();
        var motion = options.OfType<CheckBox>().Single();
        Check(quality[0].Checked && !quality[1].Checked && motion.Checked, "appearance tab shows the current preferences");
        quality[1].PerformClick();
        motion.Checked = false;
        Check(!quality[0].Checked && quality[1].Checked && !core.Settings.BlurScreenshots && core.Settings.EnableAnimations,
            "preview choices are exclusive and editing does not change live settings");
        settings.Controls.OfType<FlowLayoutPanel>().Single().Controls.OfType<Button>().Single(b => b.Text == Localization.Get("BtnSave")).PerformClick();
        Check(core.Settings.BlurScreenshots && !core.Settings.EnableAnimations, "Save applies both controls");
        Localization.CurrentLanguage = "EN";
        using var english = new SettingsForm(core.Settings, _ => true);
        english.Controls.OfType<TabControl>().Single().SelectedIndex = 3;
        Save(english, "appearance-en");
        Localization.CurrentLanguage = "CN";
        using var original = new Bitmap(Path.Combine(Temp, "main.png"));
        foreach (bool blur in new[] { false, true })
        {
            using var overlay = new OverlayForm(App(A), blur ? PreviewImage.CreateBlurred(original) : new Bitmap(original), () => { }, () => { });
            overlay.ClientSize = original.Size;
            Save(overlay, blur ? "blurred" : "clear");
        }
        using var full = new Bitmap(3840, 2160, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        using var reduced = PreviewImage.CreateBlurred(full);
        Check(reduced.Size == new Size(960, 540) && Image.GetPixelFormatSize(reduced.PixelFormat) == 32,
            "4K preview reduces to a 960 x 540 bitmap at 32 bits per pixel");
    }

    // 唯一的可执行路径，绝不按名称操作用户的其他应用。
    private static async Task NativeCycle()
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
                Check(await core.FreezeAsync(app, expected: target.Key) && !NativeHelper.IsWindowVisible(hwnd), "native freeze and hide");
                var overlay = Application.OpenForms.OfType<OverlayForm>().Single();
                var size = overlay.ClientSize;
                var expectedSize = i == 1 ? new Size((size.Width + 3) / 4, (size.Height + 3) / 4) : size;
                Check(overlay.PreviewSize == expectedSize, $"live overlay retains expected bitmap dimensions: {expectedSize}");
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
                else Check(core.Unfreeze(app), "native resume");
                await Task.Delay(200);
                Check(File.GetLastWriteTimeUtc(beat) > stamp && NativeHelper.IsWindowVisible(hwnd), "heartbeat and window restored");
            }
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
                if (!await core.FreezeAsync(app, expected: target.Key) || !core.RestoreAll())
                    throw new InvalidOperationException($"Repeated freeze {cycle}: {string.Join("; ", messages)}");
                for (int wait = 0; wait < 50 && !NativeHelper.IsWindowVisible(hwnd); wait++) await Task.Delay(10);
                if (!NativeHelper.IsWindowVisible(hwnd) || Application.OpenForms.OfType<OverlayForm>().Any())
                    throw new InvalidOperationException($"Window not restored: {cycle}");
            }
            Check(!app.IsFrozen && !core.Busy, "40 native cycles restore the window and leave no overlays");
            int after = CountHandles(runner);
            Check(after - baseline < 16, $"handle count bounded after 40 cycles ({baseline} -> {after})");
            Check(messages.Count == 1 && messages[0] == Localization.Get("NotRunning"), "only stale shortcut reports a failure");
            Check(await core.FreezeAsync(app, expected: target.Key), "native freeze before shutdown");
            core.Dispose();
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
