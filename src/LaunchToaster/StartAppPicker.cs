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
                    .Where(a => !Organizer.IsJunk(a.Name, null))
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
        "<StackPanel Orientation='Horizontal' Margin='2,3'>" +
        "<Image Source='{Binding Icon}' Width='24' Height='24' Margin='0,0,10,0'/>" +
        "<TextBlock Text='{Binding Name}' VerticalAlignment='Center' TextTrimming='CharacterEllipsis'/>" +
        "</StackPanel></DataTemplate>";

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
            SelectionMode = SelectionMode.Extended,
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
            Text = "Search the apps in your Start menu. Ctrl-click or Shift-click to pick several.",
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
        // Down arrow from the search box moves into the list.
        search.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Down || list.Items.Count == 0) return;
            list.SelectedIndex = 0;
            (list.ItemContainerGenerator.ContainerFromIndex(0) as ListBoxItem)?.Focus();
            e.Handled = true;
        };
        list.SelectionChanged += (_, _) => add.IsEnabled = list.SelectedItems.Count > 0;
        list.MouseDoubleClick += (_, e) =>
        {
            if (list.SelectedItems.Count > 0 && e.OriginalSource is DependencyObject d && ItemsControl.ContainerFromElement(list, d) != null)
                win.DialogResult = true;
        };
        add.Click += (_, _) => win.DialogResult = true;
        win.Loaded += (_, _) => { search.Focus(); Keyboard.Focus(search); };

        if ((show != null ? show(win) : win.ShowDialog()) != true) return null;
        return (list.SelectedItems.Cast<StartApp>().ToList(), where.SelectedIndex);
    }
}
