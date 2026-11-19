using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Grid.AddinManager.Core;
using Grid.AddinManager.UI;

namespace Grid.AddinManager.Sandbox
{
    /// <summary>
    /// Runs the Add-in Manager window on a fake computer (<see cref="FakeMachine"/>, under %TEMP%).
    ///   no arguments          opens the window in the first scenario (close it to exit)
    ///   --scenario NAME       opens it in that scenario
    ///   --snapshot FOLDER     saves FOLDER\NAME.png for every scenario and exits; look at them to check the layout
    /// </summary>
    public static class Program
    {
        static readonly string Trees = Path.Combine(Path.GetTempPath(), "Grid.AddinManager-sandbox-trees");

        /// <summary>Every state worth seeing: a fresh fake computer, then what to do in the window before the picture.</summary>
        static readonly Scenario[] Scenarios =
        {
            new Scenario("window", m => m.Host(), (vm, w) => { }),

            new Scenario("year-and-search", m => m.Host(), (vm, w) =>
            {
                vm.Years.Single(c => c.Year == 2025).IsChecked = true;
                vm.Search = "di";
            }),

            // Revit 2025 chosen, slowest first, pyRevit staged off: the total shows now and after Apply.
            new Scenario("load-times", m => m.Host(), (vm, w) =>
            {
                vm.Years.Single(c => c.Year == 2025).IsChecked = true;
                vm.Sort.Execute("Load");
                Row(vm, "PyRevitLoader", 2025).IsOn = false;
            }),

            new Scenario("staged", m => m.Host(), (vm, w) =>
            {
                vm.Years.Single(c => c.Year == 2025).IsChecked = true;
                Row(vm, "ProSheets", 2025).IsChecked = true;
                Row(vm, "MKS Revit Tools", 2025).IsChecked = true;
                Row(vm, "Kinship", 2025).IsChecked = true;
                vm.TurnOff.Execute(null);
                Row(vm, "DiRoots.One", 2025).IsOn = true;
                vm.CheckNone.Execute(null);
                Row(vm, "RevitLookup", 2025).IsChecked = true;
                vm.CheckSameName.Execute(null);
            }),

            new Scenario("after-apply-declined", m => m.Host(declineAdmin: true), (vm, w) =>
            {
                Row(vm, "Kinship", 2025).IsOn = false;
                Row(vm, "ModPlus", 2025).IsOn = false;
                Row(vm, "ProSheets", 2025).IsOn = false;
                Row(vm, "D5 Converter", 2025).IsOn = false;
                vm.Apply.Execute(null);
            }),

            new Scenario("profiles", m =>
            {
                MachineHost host = m.Host(running: new int[0]);
                List<AddinEntry> entries = host.Scan().Entries;
                host.Profiles.Save(new[]
                {
                    ProfileLogic.Capture("Everything on", entries.Select(e => new KeyValuePair<AddinEntry, bool>(e, true)), new DateTime(2026, 11, 3, 9, 30, 0)),
                    ProfileLogic.Capture("Light 2025 (coordination)", entries.Where(e => e.Years.Contains(2025))
                        .Select(e => new KeyValuePair<AddinEntry, bool>(e, e.Vendor.StartsWith("Autodesk"))), new DateTime(2026, 11, 10, 17, 5, 0)),
                });
                return host;
            }, (vm, w) =>
            {
                vm.SelectedProfile = vm.Profiles.Single(p => p.Name.StartsWith("Light"));
                vm.ApplyProfile.Execute(null);
                vm.StateOption = vm.StateOptions.Single(o => o.Value == StateFilter.Pending);
                vm.ProfileName = "Rendering";
            }),

            new Scenario("empty-search", m => m.Host(), (vm, w) => vm.Search = "nothing like this"),

            new Scenario("problems", m => m.Host(), (vm, w) =>
            {
                vm.StateOption = vm.StateOptions.Single(o => o.Value == StateFilter.All);
                vm.Search = "o";
                vm.Sort.Execute("Status");
                vm.ShowProfiles = false;
            }, brokenBundle: true),

            new Scenario("narrow", m => m.Host(), (vm, w) =>
            {
                w.Width = w.MinWidth;
                w.Height = w.MinHeight;
            }),

            // Tools tab: every plugin, a tool selected (notes, tags, star, details).
            new Scenario("tools", m => m.Host(), (vm, w) =>
            {
                vm.ShowTools = true;
                vm.Tools.Selected = vm.Tools.Rows.Single(r => r.Name == "Verificar Interferências");
            }),

            new Scenario("tools-search", m => m.Host(), (vm, w) =>
            {
                vm.ShowTools = true;
                vm.Tools.Search = "sheets";
                vm.Tools.Selected = vm.Tools.Rows.Single(r => r.Name == "SheetGen");
            }),

            // Tools whose add-in or extension is off; the selected one comes from a pyRevit folder only.
            new Scenario("tools-off", m => m.Host(), (vm, w) =>
            {
                vm.ShowTools = true;
                vm.Tools.Show = vm.Tools.ShowOptions.Single(o => o.Value == ToolShow.Off);
                vm.Tools.Selected = vm.Tools.Rows.Single(r => r.Name == "Profile Generator");
            }),

            new Scenario("tools-narrow", m => m.Host(), (vm, w) =>
            {
                vm.ShowTools = true;
                vm.Tools.Selected = vm.Tools.Rows.Single(r => r.Name == "Inventário Casework");
                w.Width = w.MinWidth;
                w.Height = w.MinHeight;
            }),

            // Back on the Add-ins tab: the name tooltip now counts each add-in's tools; turning one off says how many.
            new Scenario("tools-then-addins", m => m.Host(), (vm, w) =>
            {
                vm.ShowTools = true;
                vm.ShowAddinsOf.Execute(vm.Tools.Rows.Single(r => r.Name == "SheetGen"));
                Row(vm, "DiRoots.One", 2026).IsChecked = true;
                vm.TurnOff.Execute(null);
            }),
        };

        static AddinRow Row(MainViewModel vm, string name, int year) =>
            vm.Rows.Single(r => r.Name == name && r.Entry.Years.Contains(year));

        [STAThread]
        public static int Main(string[] args)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            try
            {
                int snap = Array.IndexOf(args, "--snapshot");
                if (snap >= 0)
                {
                    string folder = Path.GetFullPath(snap + 1 < args.Length ? args[snap + 1] : "snapshots");
                    Directory.CreateDirectory(folder);
                    foreach (Scenario s in Scenarios)
                    {
                        string file = Path.Combine(folder, s.Name + ".png");
                        Snapshot(Open(s), file);
                        Console.WriteLine("ok " + file);
                    }
                    return 0;
                }
                // This computer's real add-ins and saved ribbons, read only (Apply is never called): pictures of the
                // Tools tab to check the catalog against what Revit really shows.
                int real = Array.IndexOf(args, "--real-tools");
                if (real >= 0)
                {
                    string folder = Path.GetFullPath(real + 1 < args.Length ? args[real + 1] : "snapshots");
                    Directory.CreateDirectory(folder);
                    string[] picks = { null, "GRIDLab", "DiRoots" };
                    foreach (string pickPlugin in picks)
                    {
                        var vm = new MainViewModel(MachineHost.ForThisMachine(null));
                        var realWindow = new MainWindow(vm);
                        vm.ShowTools = true;
                        if (pickPlugin != null)
                        {
                            vm.Tools.Search = pickPlugin;
                            vm.Tools.Selected = vm.Tools.Shown.Cast<ToolRow>().FirstOrDefault(r => r.HasDescription);
                        }
                        string file = Path.Combine(folder, "real-tools" + (pickPlugin == null ? "" : "-" + pickPlugin) + ".png");
                        Snapshot(realWindow, file);
                        Console.WriteLine("ok " + file);
                    }
                    return 0;
                }
                int pick = Array.IndexOf(args, "--scenario");
                string name = pick >= 0 && pick + 1 < args.Length ? args[pick + 1] : Scenarios[0].Name;
                Scenario scenario = Scenarios.FirstOrDefault(s => s.Name == name)
                    ?? throw new ArgumentException("No scenario named " + name);
                Window window = Open(scenario);
                window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                window.ShowDialog();
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                return 1;
            }
            finally
            {
                app.Shutdown();
            }
        }

        static MainWindow Open(Scenario scenario)
        {
            var machine = new FakeMachine(Path.Combine(Trees, scenario.Name), scenario.BrokenBundle);
            var vm = new MainViewModel(scenario.Host(machine));
            var window = new MainWindow(vm);
            scenario.Prepare(vm, window);
            return window;
        }

        /// <summary>
        /// PNG of the whole window (shadow margin included) on white, drawn off screen. Rendering the window's content
        /// element keeps its offset inside the window, so the picture matches the real layout.
        /// </summary>
        static void Snapshot(Window window, string file)
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = -20000;
            window.Top = -20000;
            window.ShowActivated = false;
            window.Show();
            window.UpdateLayout();
            int w = (int)Math.Ceiling(window.ActualWidth);
            int h = (int)Math.Ceiling(window.ActualHeight);

            var background = new DrawingVisual();
            using (DrawingContext dc = background.RenderOpen())
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, w, h));
            var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(background);
            bitmap.Render((Visual)window.Content);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (FileStream fs = File.Create(file))
                encoder.Save(fs);
            // Pending changes would ask "Apply before closing?": the picture is taken, just drop them.
            ((MainViewModel)window.DataContext).Discard.Execute(null);
            window.Close();
        }

        sealed class Scenario
        {
            public Scenario(string name, Func<FakeMachine, MachineHost> host, Action<MainViewModel, MainWindow> prepare,
                bool brokenBundle = false)
            {
                Name = name;
                Host = host;
                Prepare = prepare;
                BrokenBundle = brokenBundle;
            }

            public string Name { get; }
            public Func<FakeMachine, MachineHost> Host { get; }
            public Action<MainViewModel, MainWindow> Prepare { get; }
            public bool BrokenBundle { get; }
        }
    }
}
