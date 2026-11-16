using LaunchToaster.Core;

namespace LaunchToaster.Organize;

static class Program
{
    const string Usage = """
        launchtoaster-organize: fill the LaunchToaster library from your desktop and Start menu.

          plan  [--out <file>] [--no-desktop] [--no-startmenu] [--no-apps]
                Scan and write a plan. Nothing is changed. Edit the plan's "Category" or set
                "Action": "Skip" on any entry, then run apply.
          apply [--plan <file>]
                Carry out the plan: desktop shortcuts are MOVED into the library, Start menu
                shortcuts are COPIED (the Start menu is untouched), Store apps get new shortcuts.
          undo  [--log <file>]
                Reverse the most recent apply (or the given log).

        Library:    {0}
        Rules:      {1}
        Plan file:  {2}
        """;

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            var settings = ShelfSettings.Load();
            string? Opt(string name) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
            bool Flag(string name) => args.Contains(name);

            switch (args.FirstOrDefault()?.ToLowerInvariant())
            {
                case "plan":
                {
                    var categorizer = Categorizer.LoadOrCreate();
                    var plan = Organizer.BuildPlan(settings, categorizer, new OrganizeOptions
                    {
                        Desktop = !Flag("--no-desktop"), StartMenu = !Flag("--no-startmenu"), AppsFolder = !Flag("--no-apps"),
                    });
                    var path = Opt("--out") ?? Organizer.DefaultPlanPath;
                    Organizer.SavePlan(plan, path);
                    PrintPlan(plan);
                    Console.WriteLine();
                    Console.WriteLine($"Plan written to {path}");
                    Console.WriteLine("Review or edit it, then run:  launchtoaster-organize apply");
                    return 0;
                }
                case "apply":
                {
                    var path = Opt("--plan") ?? Organizer.DefaultPlanPath;
                    if (!File.Exists(path)) { Console.Error.WriteLine($"No plan at {path}. Run 'plan' first."); return 2; }
                    var plan = Organizer.LoadPlan(path);
                    var result = Organizer.Apply(plan);
                    Console.WriteLine($"Done: {result.Done} item(s) into {plan.LibraryPath}");
                    foreach (var err in result.Errors) Console.WriteLine($"  failed  {err}");
                    Console.WriteLine($"Undo log: {result.LogPath}");
                    return result.Errors.Count == 0 ? 0 : 1;
                }
                case "undo":
                {
                    var log = Opt("--log") ?? Organizer.LatestLog();
                    if (log == null || !File.Exists(log)) { Console.Error.WriteLine("No organize log to undo."); return 2; }
                    var result = Organizer.Undo(log);
                    Console.WriteLine($"Undone: {result.Done} item(s) from {log}");
                    foreach (var err in result.Errors) Console.WriteLine($"  failed  {err}");
                    return result.Errors.Count == 0 ? 0 : 1;
                }
                default:
                    Console.WriteLine(string.Format(Usage, settings.LibraryPath, Categorizer.RulesPath, Organizer.DefaultPlanPath));
                    return args.Length == 0 ? 0 : 2;
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    static void PrintPlan(OrganizePlan plan)
    {
        var active = plan.Entries.Where(e => e.Action != PlanAction.Skip).ToList();
        foreach (var group in active.GroupBy(e => string.IsNullOrEmpty(e.Category) ? Library.UnsortedName : e.Category)
                     .OrderBy(g => g.Key == Library.UnsortedName ? 1 : 0).ThenBy(g => g.Key))
        {
            Console.WriteLine();
            Console.WriteLine($"{group.Key} ({group.Count()})");
            foreach (var e in group.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase))
                Console.WriteLine($"  {e.Action,-6} {Label(e.Kind),-14} {e.Name}{(e.Note != null ? "   [" + e.Note + "]" : "")}");
        }
        var skipped = plan.Entries.Where(e => e.Action == PlanAction.Skip).ToList();
        if (skipped.Count > 0)
        {
            Console.WriteLine();
            Console.WriteLine($"Skipped ({skipped.Count})");
            foreach (var e in skipped) Console.WriteLine($"  {e.Name}   [{e.Note}]");
        }
        Console.WriteLine();
        Console.WriteLine($"Total: {active.Count(e => e.Action == PlanAction.Move)} to move off the desktop, " +
                          $"{active.Count(e => e.Action == PlanAction.Copy)} to copy from the Start menu, " +
                          $"{active.Count(e => e.Action == PlanAction.Create)} Store/system apps to add.");
    }

    static string Label(SourceKind k) => k switch
    {
        SourceKind.Desktop => "desktop",
        SourceKind.PublicDesktop => "public desktop",
        SourceKind.StartMenu => "start menu",
        _ => "apps folder",
    };
}
