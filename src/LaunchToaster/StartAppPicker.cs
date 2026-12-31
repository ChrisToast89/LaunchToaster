using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using LaunchToaster.Core;

namespace LaunchToaster;

/// <summary>One app in Start's "All apps" list.</summary>
public sealed class StartApp : Observable
{
    public StartApp(string name, string id)
    {
        Name = name;
        Source = ShellDrop.AppsFolderPrefix + id;
    }

    public string Name { get; }

    /// <summary><c>shell:AppsFolder\{ID}</c>: what <see cref="Library.AddToSection"/> makes a shortcut to.</summary>
    public string Source { get; }

    bool _isPicked;
    /// <summary>Ticked in the list. Kept apart from the list's selection, which a search clears.</summary>
    public bool IsPicked { get => _isPicked; set => Set(ref _isPicked, value); }

    bool _iconRequested;
    ImageSource? _icon;

    /// <summary>Loads the icon right away (the off-screen render can't wait for it).</summary>
    public void LoadIconNow()
    {
        _iconRequested = true;
        _icon = IconLoader.LoadNow(Source);
    }

    /// <summary>Loaded the first time a row scrolls into view.</summary>
    public ImageSource? Icon
    {
        get
        {
            if (!_iconRequested)
            {
                _iconRequested = true;
                IconLoader.Request(Source, img => Set(ref _icon, img, nameof(Icon)));
            }
            return _icon;
        }
    }
}

/// <summary>
/// "Add from Start…": a searchable list of every app in Start, Store apps included. Start's own
/// menu covers the shelf when it's open, so apps can't be dragged straight across.
/// </summary>
static class StartAppPicker
{
    /// <summary>Every app in Start, minus uninstallers and readmes, sorted by name.</summary>
    public static Task<List<StartApp>> LoadAsync()
    {
        var tcs = new TaskCompletionSource<List<StartApp>>();
        var t = new Thread(() =>
        {
            try
            {
                tcs.SetResult(AppsFolder.EnumerateAll()
                    // The ID stands in for the target: a desktop app's ID ends in its file path, a web link's is the URL.
                    .Where(a => !Organizer.IsJunk(a.Name, a.Id))
                    .DistinctBy(a => a.Id, StringComparer.OrdinalIgnoreCase)
                    .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
                    .Select(a => new StartApp(a.Name, a.Id))
                    .ToList());
            }
            catch (Exception ex) { tcs.SetException(ex); }
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);   // the shell's Apps folder needs one
        t.Start();
        return tcs.Task;
    }

    const string RowTemplate =
        "<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'>" +
        "<CheckBox IsChecked='{Binding IsPicked, Mode=TwoWay}' Focusable='False' VerticalContentAlignment='Center' Margin='2,1'>" +
        "<StackPanel Orientation='Horizontal'>" +
        "<Image Source='{Binding Icon}' Width='24' Height='24' Margin='2,0,10,0'/>" +
        "<TextBlock Text='{Binding Name}' VerticalAlignment='Center' TextTrimming='CharacterEllipsis'/>" +
        "</StackPanel></CheckBox></DataTemplate>";

    /// <summary>
    /// Shows the list. Returns the apps picked and the index in <paramref name="targets"/> to add
    /// them to, or null if cancelled. <paramref name="show"/> replaces ShowDialog (the off-screen render uses it).
    /// </summary>
    public static (List<StartApp> Apps, int Target)? Ask(Window? owner, IReadOnlyList<StartApp> apps, IReadOnlyList<string> targets, int target,
        Func<Window, bool?>? show = null)
    {
        var search = new TextBox { Margin = new Thickness(0, 6, 0, 8) };
        var view = new ListCollectionView(apps.ToList());
        view.Filter = o => search.Text.Length == 0 || ((StartApp)o).Name.Contains(search.Text.Trim(), StringComparison.CurrentCultureIgnoreCase);
        var list = new ListBox
        {
            ItemsSource = view,
            IsSynchronizedWithCurrentItem = false,
            SelectionMode = SelectionMode.Single,   // just the keyboard cursor: what's added is what's ticked
            Height = 380,
            ItemTemplate = (DataTemplate)XamlReader.Parse(RowTemplate),
        };
        VirtualizingPanel.SetIsVirtualizing(list, true);
        // Fluent's rows are roomy; this list is long, so fit more of it.
        list.ItemContainerStyle = new Style(typeof(ListBoxItem), Application.Current?.TryFindResource(typeof(ListBoxItem)) as Style)
        {
            Setters =
            {
                new Setter(Control.PaddingProperty, new Thickness(8, 1, 8, 1)),
                new Setter(FrameworkElement.MinHeightProperty, 0.0),
            },
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);

        var where = new ComboBox { ItemsSource = targets, SelectedIndex = Math.Clamp(target, 0, targets.Count - 1), MinWidth = 160, Margin = new Thickness(8, 0, 0, 0) };
        var add = new Button { Content = "Add", IsDefault = true, MinWidth = 80, Margin = new Thickness(0, 0, 8, 0), IsEnabled = false };
        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 80 };

        var whereRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 12) };
        whereRow.Children.Add(new TextBlock { Text = "Add to", VerticalAlignment = VerticalAlignment.Center });
        whereRow.Children.Add(where);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(add);
        buttons.Children.Add(cancel);

        var panel = new StackPanel { Margin = new Thickness(16), Width = 400 };
        panel.Children.Add(new TextBlock
        {
            Text = "Search the apps in your Start menu and tick the ones to add. Ticks stay when you search again.",
            TextWrapping = TextWrapping.Wrap,
        });
        panel.Children.Add(search);
        panel.Children.Add(list);
        panel.Children.Add(whereRow);
        panel.Children.Add(buttons);

        var win = new Window
        {
            Title = "Add apps from Start",
            Content = panel,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = owner != null && owner.IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            ShowInTaskbar = false,
            Topmost = true,
        };
        if (owner != null && owner.IsVisible) win.Owner = owner;

        search.TextChanged += (_, _) => view.Refresh();
        // Down arrow from the search box moves into the list (focus only: nothing gets ticked).
        search.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Down || list.Items.Count == 0) return;
            list.UpdateLayout();
            (list.ItemContainerGenerator.ContainerFromIndex(0) as ListBoxItem)?.Focus();
            e.Handled = true;
        };
        // Space ticks or unticks the row with the keyboard cursor.
        list.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Space || (Keyboard.FocusedElement as ListBoxItem)?.DataContext is not StartApp app) return;
            app.IsPicked = !app.IsPicked;
            e.Handled = true;
        };
        void Count()
        {
            int n = apps.Count(a => a.IsPicked);
            add.IsEnabled = n > 0;
            add.Content = n > 1 ? $"Add {n}" : "Add";
        }
        foreach (var a in apps)
            a.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(StartApp.IsPicked)) Count(); };
        // Double-click adds that app (and anything already ticked).
        list.MouseDoubleClick += (_, e) =>
        {
            if (e.OriginalSource is not DependencyObject d || ItemsControl.ContainerFromElement(list, d) is not ListBoxItem { DataContext: StartApp app }) return;
            app.IsPicked = true;
            win.DialogResult = true;
        };
        add.Click += (_, _) => win.DialogResult = true;
        win.Loaded += (_, _) => { Count(); search.Focus(); Keyboard.Focus(search); };

        if ((show != null ? show(win) : win.ShowDialog()) != true) return null;
        return (apps.Where(a => a.IsPicked).ToList(), where.SelectedIndex);
    }
}
