using System.Windows;
using Trainer.Core.Compatibility;
using Trainer.Core.GameDetection;
using Trainer.Core.ModManagement;
using Trainer.Core.ProcessManagement;
using Trainer.Native.Interop;
using Trainer.UI.Services;

namespace Trainer.Games.BeatdownCitySurvivors;

public static class Program
{
    public const string Id = "BeatdownCitySurvivors";
    public const string PackageFamily = "NuchallengerLLC.203282BAF8B26_37yyt105ky0x2";

    /// <summary>Builds whose variables were checked one by one. The identity is that of GameAssembly.dll.</summary>
    public static CompatibilityCatalog Catalog { get; } = new(
    [
        new GameBuild(new Version(1, 0, 7, 0), new ImageIdentity(0x6A598945, 0x47A0000), new DateTime(2026, 12, 28)),
        new GameBuild(new Version(1, 0, 8, 0), new ImageIdentity(0x6B340BDE, 0x47B4000), new DateTime(2027, 1, 1)),
    ]);

    public static TrainerDefinition Definition { get; } = new(
        Id, "Beatdown City Survivors", new Version(1, 1, 0),
        () => new PackagedGameDetector(PackageFamily, "BDC Survivors.exe"), new NativeGameMemoryFactory(), Catalog,
        Mods.Create, new RunGuard(), Characters.All, () => InstalledPackage.Find(PackageFamily), "Square480x480Logo.png");

    [STAThread]
    public static void Main(string[] arguments)
    {
        if (RestoreGuard.Run(arguments, Id, Definition.Memory)) return; // this is the copy that undoes the mods
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/Trainer;component/UI/Themes/LightGlass/LightGlass.xaml", UriKind.Absolute),
        });
        TrainerHost.Run(app, Definition);
        app.Run();
    }
}
