using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Trainer.Core.GameDetection;
using Trainer.Core.Hotkeys;
using Trainer.Core.Logging;
using Trainer.Core.ModManagement;
using Trainer.Core.ProcessManagement;
using Trainer.Games.BeatdownCitySurvivors;
using Trainer.UI.Services;
using Trainer.UI.ViewModels;
using Trainer.UI.Views;

namespace Trainer.Tests.VisualRegression;

/// <summary>The real window, drawn without being shown, against the approved reference.</summary>
public sealed class WindowTests
{
    private static readonly string Output = Directory.CreateDirectory(Path.Combine(Root, "builds", "visual")).FullName;

    private static string Root
    {
        get
        {
            var folder = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (!File.Exists(Path.Combine(folder.FullName, "Directory.Build.props"))) folder = folder.Parent!;
            return folder.FullName;
        }
    }

    [Theory]
    [InlineData("on", 1)]
    [InlineData("off", 1)]
    [InlineData("on", 2)]
    [InlineData("off", 2)]
    public void Matches_the_reference(string state, int scale) => Ui.Run(app =>
    {
        var (mean, far) = Compare(Reference(app, state == "on", scale), Path.Combine(Root, "assets", "References", $"C1-{state}@{scale}x.png"), scale, $"C1-{state}@{scale}x");
        File.AppendAllText(Path.Combine(Output, "differences.txt"), $"{DateTime.Now:s} C1-{state}@{scale}x: mean {mean:0.00}, {far:P2} of the pixels above 64\r\n");
        // The limits of the approved window, with the precision in which they were noted.
        Assert.True(Math.Round(mean, 1) <= 1.7, $"mean difference {mean:0.00}");
        Assert.True(far <= 0.007, $"{far:P2} of the pixels are far from the reference");
    });

    [Theory]
    [InlineData("pt-BR")]
    [InlineData("en-US")]
    public void Every_text_of_this_trainer_fits(string language) => Ui.Run(app =>
    {
        var localization = new LocalizationService(app.Resources);
        localization.SetLanguage(language);
        var features = Mods.Create();
        foreach (var feature in features.Take(4)) feature.IsEnabled = true;
        features[2].Value = 5;
        var controller = new Controller(features, new DetectedGame(30616, Program.PackageFamily, new Version(1, 0, 8, 0), "BDC Survivors.exe")) { Unlockables = Characters.All };
        var cover = InstalledPackage.Find(Program.PackageFamily) is { } game ? CoverArt.Load([Path.Combine(game.Folder, Program.Definition.CoverFile)], new Quiet()) : null;
        var window = new TrainerWindow(new MainViewModel(Program.Definition.GameName, Program.Definition.Version.ToString(3), controller, localization, cover), 2000);
        Save(Draw(window, 2), $"window-{language}");
        // Without the cover, which belongs to the game.
        Save(Draw(new TrainerWindow(new MainViewModel(Program.Definition.GameName, Program.Definition.Version.ToString(3), controller, localization), 2000), 2), $"readme-{language}");
        Fits(window);

        // The panel of the characters, in each of its moments.
        var main = (MainViewModel)window.DataContext;
        foreach (var moment in new[] { "waiting", "choose", "done", "none" })
        {
            main.Characters.IsOpen = false;
            controller.Unlocks = id => moment == "waiting" ? UnlockState.Unknown : moment != "none" && id is "Shibuya" or "Cat3" or "Cat4" or "Mike" or "Skech" or "Doseone" ? UnlockState.Locked : UnlockState.Unlocked;
            main.Characters.IsOpen = true;
            if (moment is "choose" or "done") main.Characters.Selected = main.Characters.Items.Single(i => i.Id == "Mike");
            if (moment == "done") main.Characters.UnlockCommand.Execute(null);
            Save(Draw(window, 2), $"characters-{moment}-{language}");
            Assert.EndsWith(moment, main.Characters.MessageKey, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(moment == "choose", main.Characters.CanUnlock);
            Fits(window);
            var list = Descendants((DependencyObject)window.Content).OfType<System.Windows.Controls.ListBox>().Single();
            Assert.Equal(0, Descendants(list).OfType<System.Windows.Controls.ScrollViewer>().First().ScrollableHeight);
        }
        main.Characters.IsOpen = false;
        var balloon = new System.Windows.Controls.ToolTip { Content = localization["Feature.FreeShop.Description"] }; // the longest one
        balloon.Measure(new Size(800, 800));
        balloon.Arrange(new Rect(balloon.DesiredSize));
        Assert.InRange(balloon.ActualWidth, 100, 300);
        var image = new RenderTargetBitmap((int)balloon.ActualWidth * 2, (int)balloon.ActualHeight * 2, 192, 192, PixelFormats.Pbgra32);
        image.Render(balloon);
        Save(image, $"balloon-{language}");
    });

    private static void Fits(TrainerWindow window)
    {
        foreach (var text in Descendants((DependencyObject)window.Content).OfType<Trainer.UI.Controls.CssText>().Where(t => t.IsVisible || t.ActualWidth > 0))
        {
            var needed = new FormattedText(text.Text ?? "", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(text.FontFamily, FontStyles.Normal, text.FontWeight, FontStretches.Normal), text.FontSize, Brushes.White, 1).WidthIncludingTrailingWhitespace + (text.LetterSpacing * text.Text?.Length ?? 0);
            Assert.True(needed <= text.ActualWidth + 2, $"'{text.Text}' needs {needed:0} and has {text.ActualWidth:0}");
        }
    }

    [Fact]
    public void Buttons_stay_in_place_in_every_state_and_language() => Ui.Run(app =>
    {
        foreach (var language in LocalizationService.Languages)
        {
            var positions = new HashSet<Rect>[] { [], [] };
            foreach (var state in new[] { ConnectionState.Connected, ConnectionState.Disconnected, ConnectionState.WaitingForGame })
            {
                var localization = new LocalizationService(app.Resources);
                localization.SetLanguage(language);
                var controller = new Controller(Mods.Create(), null) { State = state };
                var window = new TrainerWindow(new MainViewModel("Game", "1.0.0", controller, localization), 2000);
                Draw(window, 1);
                var content = (FrameworkElement)window.Content;
                var buttons = Descendants(content).OfType<Trainer.UI.Controls.ActionButton>().Where(b => b.ActualWidth > 0).Select(b => new Rect(b.TranslatePoint(new Point(), content), b.RenderSize)).ToList();
                Assert.Equal(2, buttons.Count);
                Assert.Equal(buttons[0].Size, buttons[1].Size);
                for (var i = 0; i < 2; i++) positions[i].Add(buttons[i]);
            }
            Assert.All(positions, p => Assert.Single(p));
        }
    });

    [Fact]
    public void The_mods_scroll_on_a_low_screen() => Ui.Run(app =>
    {
        var localization = new LocalizationService(app.Resources);
        var window = new TrainerWindow(new MainViewModel("Game", "1.0.0", new Controller(Mods.Create(), null), localization), 700);
        Assert.Equal(700, window.Height);
        Save(Draw(window, 1), "window-low");
        var scroll = Descendants((DependencyObject)window.Content).OfType<System.Windows.Controls.ScrollViewer>().Single(s => s.Name == "ModsScroll");
        Assert.True(scroll.ScrollableHeight > 0);
    });

    [Fact]
    public void A_light_runs_inside_the_bolt_of_the_logo_and_leaves_no_trace() => Ui.Run(app =>
    {
        const int scale = 2, width = 160 * scale, height = 64 * scale; // only the logo
        var window = new TrainerWindow(new MainViewModel("Game", "1.0.0", new Controller(Mods.Create(), null), new LocalizationService(app.Resources)), 2000)
            { WindowStartupLocation = WindowStartupLocation.Manual, Left = -4000, Top = 0, ShowActivated = false, ShowInTaskbar = false };
        byte[] Logo()
        {
            var image = new RenderTargetBitmap(width, height, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            image.Render((FrameworkElement)window.Content);
            return Pixels(image);
        }
        Draw(window, 1);
        var still = Logo();
        window.Show();
        try
        {
            var (most, clean) = (0, 0);
            for (var clock = System.Diagnostics.Stopwatch.StartNew(); clock.Elapsed < TimeSpan.FromSeconds(4.2);)
            {
                Wait(TimeSpan.FromMilliseconds(50));
                var (now, changed) = (Logo(), 0);
                for (var i = 0; i < now.Length; i += 4)
                {
                    if (Math.Abs(now[i] - still[i]) + Math.Abs(now[i + 1] - still[i + 1]) + Math.Abs(now[i + 2] - still[i + 2]) <= 6) continue;
                    changed++;
                    Assert.True(i / 4 % width < 51 * scale, "the light left the bolt");
                    Assert.True(still[i] > 18, "the light left the line of the bolt"); // the blue of the background
                }
                if (changed > most) Save(new CroppedBitmap(BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, now, width * 4), new Int32Rect(0, 0, width, height)), "logo-light");
                most = Math.Max(most, changed);
                if (changed == 0) clean++;
            }
            Assert.True(clean > 10, "the logo never rests");
            if (SystemParameters.ClientAreaAnimation) Assert.True(most > 100, $"the light changed only {most} pixels");
            else Assert.Equal(0, most);
        }
        finally { window.Close(); }
    });

    [Fact]
    public void The_badge_names_both_stores_in_the_green_of_Xbox() => Ui.Run(app =>
    {
        var window = new TrainerWindow(new MainViewModel("Game", "1.0.0", new Controller(Mods.Create(), null), new LocalizationService(app.Resources)), 2000);
        Draw(window, 1);
        var badge = Descendants((DependencyObject)window.Content).OfType<Trainer.UI.Controls.CssText>().Single(t => t.Text?.Contains("Game Pass") == true);
        Assert.Equal("MS Store | PC Game Pass", badge.Text);
        Assert.Equal("#FF107C10", ((SolidColorBrush)((System.Windows.Controls.Border)VisualTreeHelper.GetParent(badge)).Background).Color.ToString());
    });
    [Fact]
    public void The_window_has_the_name_of_the_product() => Ui.Run(app =>
        Assert.Equal("Beatdown City Survivors Trainer", new TrainerWindow(new MainViewModel(Program.Definition.GameName, "1.0.0", new Controller(Mods.Create(), null), new LocalizationService(app.Resources)), 2000).Title));

    /// <summary>What nobody sees must not cost anything while the player is in the game.</summary>
    [Fact]
    public void Nothing_moves_while_the_window_is_minimized() => Ui.Run(app =>
    {
        var window = new TrainerWindow(new MainViewModel("Game", "1.0.0", new Controller(Mods.Create(), null), new LocalizationService(app.Resources)), 2000)
            { WindowStartupLocation = WindowStartupLocation.Manual, Left = -4000, Top = 0, ShowActivated = false, ShowInTaskbar = false };
        window.Show();
        Wait(TimeSpan.FromMilliseconds(100));
        var light = Descendants(window).OfType<System.Windows.Shapes.Path>().Single(p => p.Name == "Head");
        var text = Descendants(window).OfType<Trainer.UI.Controls.CssText>().First(t => t.Foreground is LinearGradientBrush);
        (int Light, int Text) Positions()
        {
            var (lights, texts) = (new HashSet<double>(), new HashSet<double>());
            for (var clock = System.Diagnostics.Stopwatch.StartNew(); clock.Elapsed < TimeSpan.FromSeconds(4.2);)
            {
                lights.Add(light.StrokeDashOffset);
                texts.Add(((TranslateTransform)text.Foreground.RelativeTransform).X);
                Wait(TimeSpan.FromMilliseconds(50));
            }
            return (lights.Count, texts.Count);
        }
        try
        {
            window.WindowState = WindowState.Minimized;
            Wait(TimeSpan.FromMilliseconds(50));
            Assert.Equal((1, 1), Positions());
            window.WindowState = WindowState.Normal;
            Wait(TimeSpan.FromMilliseconds(50));
            var (lights, texts) = Positions();
            Assert.Equal((SystemParameters.ClientAreaAnimation, SystemParameters.ClientAreaAnimation), (lights > 10, texts > 10));
        }
        finally { window.Close(); }
    });

    /// <summary>The example of the reference: twelve mods, four of them on.</summary>
    private static BitmapSource Reference(Application app, bool on, int scale)
    {
        (string Name, double Value, bool On)[] left = [("Infinite Health", 0, true), ("God Mode", 0, false), ("Infinite Stamina", 0, false), ("Damage Multiplier", 5, true), ("Attack Speed", 1, false), ("No Cooldown", 0, true)];
        (string Name, double Value, bool On)[] right = [("Infinite Money", 0, true), ("Infinite Resources", 0, false), ("EXP Multiplier", 1, false), ("Infinite Items", 0, false), ("Free Upgrades", 0, false), ("Game Speed", 1, false)];
        var localization = new LocalizationService(app.Resources);
        app.Resources["Example.Left"] = "Player & Combat";
        app.Resources["Example.Right"] = "Items & Progression";
        List<Feature> features = [];
        foreach (var (mods, category, key) in new[] { (left, "Example.Left", (Func<int, HotkeyGesture>)HotkeyGesture.Num), (right, "Example.Right", HotkeyGesture.Ctrl) })
            for (var i = 0; i < mods.Length; i++)
            {
                var id = category + i;
                app.Resources["Feature." + id] = mods[i].Name;
                app.Resources["Feature." + id + ".Description"] = mods[i].Name;
                app.Resources["Feature." + id + ".Summary"] = "What it does, in a few words";
                var metadata = mods[i].Value > 0 ? FeatureMetadata.Multiplier(id, category, key(i + 1), 1, 2, 5, 10) : FeatureMetadata.Toggle(id, category, key(i + 1));
                var feature = new HoldValueFeature(metadata, "", 0) { IsEnabled = on && mods[i].On };
                if (on && mods[i].On && mods[i].Value > 0) feature.Value = mods[i].Value;
                features.Add(feature);
            }
        // The reference has a drawing in place of the cover; that square is left out of the comparison.
        var cover = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgr32, null, new byte[4], 4);
        var controller = new Controller(features, new DetectedGame(12345, "", new Version(1, 0, 0), "Jogo.exe"));
        TrainerWindow Window() => new(new MainViewModel("Nome do jogo", "1.0.0", controller, localization, cover), 2000);
        return (scale == 1 ? Photograph(Window()) : null) ?? Draw(Window(), scale);
    }

    /// <summary>
    /// The window as Windows shows it, outside of the screen and without taking the focus. Windows draws
    /// letters a little differently from <see cref="Draw"/>. Null if the screen is not at 100%.
    /// </summary>
    private static BitmapSource? Photograph(TrainerWindow window)
    {
        (window.WindowStartupLocation, window.Left, window.Top) = (WindowStartupLocation.Manual, -4000, 0);
        (window.ShowActivated, window.ShowInTaskbar) = (false, false);
        window.Show();
        try
        {
            Wait(TimeSpan.FromSeconds(3.3)); // the moving lights, which the reference does not have, rest from 3 s to 4 s
            if (VisualTreeHelper.GetDpi(window).PixelsPerDip != 1) return null;
            var (width, height) = ((int)window.ActualWidth, (int)window.ActualHeight);
            var screen = GetDC(IntPtr.Zero);
            var device = CreateCompatibleDC(screen);
            // 32 bits without transparency; with it, pure black would become white dots.
            var header = new BitmapHeader { Size = Marshal.SizeOf<BitmapHeader>(), Width = width, Height = -height, Planes = 1, Bits = 32 };
            var bitmap = CreateDIBSection(device, ref header, 0, out var bits, IntPtr.Zero, 0);
            var previous = SelectObject(device, bitmap);
            try
            {
                const uint fullContent = 2;
                Assert.True(PrintWindow(new System.Windows.Interop.WindowInteropHelper(window).Handle, device, fullContent));
                GdiFlush();
                return BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, bits, width * height * 4, width * 4);
            }
            finally
            {
                SelectObject(device, previous);
                DeleteObject(bitmap);
                DeleteDC(device);
                ReleaseDC(IntPtr.Zero, screen);
            }
        }
        finally { window.Close(); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapHeader
    {
        public int Size, Width, Height;
        public short Planes, Bits;
        public int Compression, ImageSize, XPerMeter, YPerMeter, Used, Important;
    }

    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr window, IntPtr device, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr device);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr device);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr device, ref BitmapHeader header, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr device, IntPtr item);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr item);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr device);
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();

    private static RenderTargetBitmap Draw(TrainerWindow window, int scale)
    {
        var content = (FrameworkElement)window.Content;
        var size = new Size(window.Width, window.Height);
        for (var pass = 0; pass < 2; pass++)
        {
            content.Measure(size);
            content.Arrange(new Rect(size));
            content.UpdateLayout();
            Wait(TimeSpan.FromMilliseconds(300)); // the switches slide for 140 ms
        }
        var image = new RenderTargetBitmap((int)size.Width * scale, (int)size.Height * scale, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        image.Render(content);
        return image;
    }

    private static void Wait(TimeSpan time)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(time, DispatcherPriority.ApplicationIdle, (_, _) => frame.Continue = false, Dispatcher.CurrentDispatcher);
        Dispatcher.PushFrame(frame);
        timer.Stop();
    }

    private static void Save(BitmapSource image, string name)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var file = File.Create(Path.Combine(Output, name + ".png"));
        encoder.Save(file);
    }

    private static (double Mean, double Far) Compare(BitmapSource actual, string reference, int scale, string name)
    {
        Save(actual, name);
        var (ours, theirs) = (Pixels(actual), Pixels(BitmapFrame.Create(new Uri(reference), BitmapCreateOptions.None, BitmapCacheOption.OnLoad)));
        Assert.Equal(theirs.Length, ours.Length);
        var width = actual.PixelWidth;
        double sum = 0;
        long far = 0, count = 0;
        for (var i = 0; i < ours.Length; i += 4)
        {
            var (x, y) = (i / 4 % width / (double)scale, i / 4 / width / (double)scale);
            if (x is >= 24 and < 139 && y is >= 78 and < 193) continue; // the cover
            if ((x < 12 || x > 756) && (y < 12 || y > 740)) continue;   // outside of the round corners
            var difference = (Math.Abs(ours[i] - theirs[i]) + Math.Abs(ours[i + 1] - theirs[i + 1]) + Math.Abs(ours[i + 2] - theirs[i + 2])) / 3.0;
            sum += difference;
            if (difference > 64) far++;
            count++;
        }
        return (sum / count, far / (double)count);
    }

    private static byte[] Pixels(BitmapSource image)
    {
        var plain = new FormatConvertedBitmap(image, PixelFormats.Bgr32, null, 0);
        var pixels = new byte[plain.PixelWidth * plain.PixelHeight * 4];
        plain.CopyPixels(pixels, plain.PixelWidth * 4, 0);
        return pixels;
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            yield return child;
            foreach (var inner in Descendants(child)) yield return inner;
        }
    }

    private sealed class Controller(IReadOnlyList<Feature> features, DetectedGame? game) : ITrainerController
    {
        public ConnectionState State { get; set; } = ConnectionState.Connected;
        public GuardResult Readiness => GuardResult.Ready;
        public IReadOnlyList<Feature> Features => features;
        public int ActiveCount => features.Count(f => f.IsEnabled);
        public DetectedGame? Game => game;
        public Version? GameVersion => game?.PackageVersion;
        public IReadOnlyList<Unlockable> Unlockables { get; set; } = [];
        public Func<string, UnlockState> Unlocks { get; set; } = _ => UnlockState.Unknown;
        public IReadOnlyList<UnlockState> ReadUnlocks() => [.. Unlockables.Select(u => Unlocks(u.Id))];
        public bool Unlock(string id) => true;
        public event Action? Changed { add { } remove { } }
        public void Toggle(string featureId) { }
        public void SetValue(string featureId, double value) { }
        public void ResetAll() { }
        public void Disconnect() { }
        public void Reconnect() { }
    }

    private sealed class Quiet : ILog
    {
        public void Write(LogLevel level, string source, string message, Exception? error = null) { }
    }
}

/// <summary>One interface thread for every test, because a process can only have one Application.</summary>
internal static class Ui
{
    private static readonly Lazy<Application> App = new(() =>
    {
        using var ready = new ManualResetEventSlim();
        Application? app = null;
        var thread = new Thread(() =>
        {
            app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Application.ResourceAssembly ??= typeof(Program).Assembly;
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Trainer;component/UI/Themes/LightGlass/LightGlass.xaml", UriKind.Absolute) });
            app.Startup += (_, _) => ready.Set();
            app.Run();
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait();
        return app!;
    });

    public static void Run(Action<Application> test) => App.Value.Dispatcher.Invoke(() => test(App.Value));
}
