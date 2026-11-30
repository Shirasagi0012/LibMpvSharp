using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using LibMpvSharp.Demo.Shared.Settings;

namespace LibMpvSharp.Demo.Wpf;

public partial class SettingsWindow : Window
{
    private SettingsBrowser Browser => (SettingsBrowser)DataContext!;
    public SettingsWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => BuildTree();
        Closed += (_, _) =>
        {
            Browser.PageChanged -= ScrollToTop;
            Browser.Dispose();
        };
    }

    private void BuildTree()
    {
        Browser.PageChanged += ScrollToTop;
        foreach (var section in Browser.Sections)
        {
            var parent = new TreeViewItem { Header = section.Title, Tag = section };
            AutomationProperties.SetName(parent, section.Title);
            Navigation.Items.Add(parent);
            foreach (var page in section.Pages)
            {
                var item = new TreeViewItem { Header = new TextBlock { Text = page.Title, MaxWidth = 158, FontSize = 12.5, TextWrapping = TextWrapping.Wrap }, Tag = page };
                AutomationProperties.SetName(item, page.Title);
                parent.Items.Add(item);
                if (page == Browser.Page)
                {
                    parent.IsExpanded = true;
                    item.IsSelected = true;
                }
            }
        }
        SearchBox.Focus();
    }

    private void Navigate(object? sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (Navigation.SelectedItem is not TreeViewItem item) return;
        if (item.Tag is BrowserPage page) Browser.Navigate(page);
        else if (item.Tag is BrowserSection section)
        {
            item.IsExpanded = true;
            Browser.Navigate(section.Pages[0]);
        }
    }

    private void ScrollToTop()
    {
        if (Browser.Rows.Count > 0)
            RowsList.ScrollIntoView(Browser.Rows[0]);
    }
}
