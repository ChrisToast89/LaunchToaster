using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Data;
using LaunchToaster.Core;

namespace LaunchToaster;

public sealed class ImportRow : Observable
{
    public ImportRow(PlanEntry entry, IReadOnlyList<string> choices)
    {
        Entry = entry;
        Choices = choices;
        _category = string.IsNullOrEmpty(entry.Category) ? Library.UnsortedName : entry.Category;
    }

    public PlanEntry Entry { get; }
    public IReadOnlyList<string> Choices { get; }
    public string Name => Entry.Name;

    public string From => Entry.Kind switch
    {
        SourceKind.Desktop => "Desktop (move)",
        SourceKind.PublicDesktop => "Public desktop (move)",
        SourceKind.StartMenu => "Start menu (copy)",
        _ => "Apps (new shortcut)",
    };

    bool _include = true;
    public bool Include { get => _include; set { if (Set(ref _include, value)) Changed?.Invoke(); } }

    string _category;
    public string Category { get => _category; set => Set(ref _category, value?.Trim() ?? ""); }

    public event Action? Changed;
}

/// <summary>
/// The GUI version of launchtoaster-organize: scan, review and edit sections, import, and undo.
/// Nothing on disk changes until Import is clicked.
/// </summary>
public partial class ImportWindow : Window
{
    readonly ShelfSettings _settings;
    readonly ObservableCollection<ImportRow> _rows = new();
    readonly ICollectionView _view;
    OrganizePlan? _plan;

    /// <summary>True once an import (or undo) changed the library.</summary>
    public bool Changed { get; private set; }

    public ImportWindow(ShelfSettings settings, bool welcome)
    {
        _settings = settings;
        InitializeComponent();
        _view = CollectionViewSource.GetDefaultView(_rows);
        _view.SortDescriptions.Add(new SortDescription(nameof(ImportRow.Category), ListSortDirection.Ascending));
        _view.SortDescriptions.Add(new SortDescription(nameof(ImportRow.Name), ListSortDirection.Ascending));
        _view.Filter = o => o is ImportRow r && (FilterBox.Text.Length == 0
            || r.Name.Contains(FilterBox.Text, StringComparison.CurrentCultureIgnoreCase)
            || r.Category.Contains(FilterBox.Text, StringComparison.CurrentCultureIgnoreCase));
        Grid.ItemsSource = _view;
        UndoButton.IsEnabled = Organizer.LatestLog() != null;

        if (welcome)
        {
            Title = "Welcome to LaunchToaster";
            TitleText.Text = "Welcome to LaunchToaster";
            IntroText.Text = "Your shelf is empty. LaunchToaster can gather the apps from your desktop and Start menu into sections for you. " +
                             "Scan, review what it found (change any section, or untick what you don't want), then import. " +
                             "You can undo an import later from Settings.";
        }
    }

    /// <summary>Runs work on an STA thread: the shell's COM objects used for scanning require one.</summary>
    static Task<T> RunSta<T>(Func<T> work)
    {
        var tcs = new TaskCompletionSource<T>();
        var t = new Thread(() =>
        {
            try { tcs.SetResult(work()); }
            catch (Exception ex) { tcs.SetException(ex); }
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        return tcs.Task;
    }

    async void Scan_Click(object sender, RoutedEventArgs e) => await ScanAsync();

    /// <summary>Scans (read-only) and fills the review list.</summary>
    public async Task ScanAsync()
    {
        var options = new OrganizeOptions
        {
            Desktop = DesktopCheck.IsChecked == true,
            StartMenu = StartMenuCheck.IsChecked == true,
            AppsFolder = AppsCheck.IsChecked == true,
        };
        ScanButton.IsEnabled = false;
        ImportButton.IsEnabled = false;
        StatusText.Text = "Scanning…";
        try
        {
            var settings = _settings;
            _plan = await RunSta(() => Organizer.BuildPlan(settings, Categorizer.LoadOrCreate(), options));
            var choices = _plan.Entries.Select(x => x.Category).Where(c => !string.IsNullOrEmpty(c))
                .Concat(ExistingSections())
                .Append(Library.UnsortedName)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(c => c, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            _rows.Clear();
            foreach (var entry in _plan.Entries.Where(x => x.Action != PlanAction.Skip))
            {
                var row = new ImportRow(entry, choices);
                row.Changed += UpdateStatus;
                _rows.Add(row);
            }
            ReviewArea.Visibility = Visibility.Visible;
            UpdateStatus();
        }
        catch (Exception ex)
        {
            StatusText.Text = "Scan failed: " + ex.Message;
        }
        finally
        {
            ScanButton.IsEnabled = true;
            ScanButton.Content = "Scan again";
        }
    }

    IEnumerable<string> ExistingSections()
    {
        try
        {
            return Directory.Exists(_settings.LibraryPath)
                ? Directory.EnumerateDirectories(_settings.LibraryPath).Select(d => Path.GetFileName(d)!).Where(n => !n.StartsWith('.'))
                : Enumerable.Empty<string>();
        }
        catch { return Enumerable.Empty<string>(); }
    }

    void UpdateStatus()
    {
        if (_plan == null) return;
        var chosen = _rows.Where(r => r.Include).ToList();
        int move = chosen.Count(r => r.Entry.Action == PlanAction.Move);
        int copy = chosen.Count(r => r.Entry.Action == PlanAction.Copy);
        int create = chosen.Count(r => r.Entry.Action == PlanAction.Create);
        int already = _plan.Entries.Count(x => x.Action == PlanAction.Skip);
        StatusText.Text = $"{chosen.Count} of {_rows.Count} selected: {move} moved off the desktop, {copy} copied from Start, {create} new." +
                          (already > 0 ? $" {already} already on your shelf." : "");
        ImportButton.IsEnabled = chosen.Count > 0;
    }

    void Filter_Changed(object sender, System.Windows.Controls.TextChangedEventArgs e) => _view.Refresh();

    void SelectAll_Click(object sender, RoutedEventArgs e) { foreach (ImportRow r in _view) r.Include = true; }

    void SelectNone_Click(object sender, RoutedEventArgs e) { foreach (ImportRow r in _view) r.Include = false; }

    async void Import_Click(object sender, RoutedEventArgs e)
    {
        if (_plan == null) return;
        Grid.CommitEdit();
        foreach (var r in _rows)
        {
            r.Entry.Action = r.Include ? r.Entry.Action : PlanAction.Skip;
            r.Entry.Category = r.Category.Equals(Library.UnsortedName, StringComparison.OrdinalIgnoreCase) ? "" : r.Category;
        }
        _plan.LibraryPath = _settings.LibraryPath;
        ImportButton.IsEnabled = false;
        ScanButton.IsEnabled = false;
        StatusText.Text = "Importing…";
        try
        {
            var plan = _plan;
            var result = await RunSta(() => Organizer.Apply(plan));
            Changed = true;
            var msg = $"Imported {result.Done} app{(result.Done == 1 ? "" : "s")}.";
            if (result.Errors.Count > 0)
                msg += $"\n\n{result.Errors.Count} note{(result.Errors.Count == 1 ? "" : "s")}:\n" + string.Join("\n", result.Errors.Take(10));
            MessageBox.Show(this, msg + "\n\nYou can undo this import from Settings > Import apps.", "LaunchToaster");
            DialogResult = true;
        }
        catch (Exception ex)
        {
            StatusText.Text = "Import failed: " + ex.Message;
            ScanButton.IsEnabled = true;
        }
    }

    async void Undo_Click(object sender, RoutedEventArgs e)
    {
        var log = Organizer.LatestLog();
        if (log == null) return;
        if (MessageBox.Show(this,
                "Undo the last import? Shortcuts it moved go back to the desktop, and the copies it made are deleted. " +
                "Apps you've moved or renamed since then stay where they are.",
                "LaunchToaster", MessageBoxButton.OKCancel) != MessageBoxResult.OK)
            return;
        try
        {
            var result = await RunSta(() => Organizer.Undo(log));
            Changed = true;
            MessageBox.Show(this, $"Undid {result.Done} item{(result.Done == 1 ? "" : "s")}." +
                                  (result.Errors.Count > 0 ? "\n\n" + string.Join("\n", result.Errors.Take(10)) : ""), "LaunchToaster");
            UndoButton.IsEnabled = Organizer.LatestLog() != null;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Undo failed: " + ex.Message, "LaunchToaster");
        }
    }

    void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = Changed;
}
