using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace LibMpvSharp.Demo.Shared.Settings;

public sealed record BrowserSection(string Title, IReadOnlyList<BrowserPage> Pages);
public sealed record BrowserPage(string Section, string Title, IReadOnlyList<SettingLocation> Items);

public sealed partial class SettingsGroupHeader : ObservableObject
{
    private readonly SettingsBrowser _browser;
    internal SettingsGroupHeader(SettingsBrowser browser, string title, IReadOnlyList<SettingRow> rows, bool expanded)
    {
        _browser = browser;
        Title = title;
        Rows = rows;
        IsExpanded = expanded;
    }

    public string Title { get; }
    public IReadOnlyList<SettingRow> Rows { get; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Chevron))]
    public partial bool IsExpanded { get; private set; }
    public string Chevron => IsExpanded ? "▾" : "▸";

    [RelayCommand]
    private void Toggle()
    {
        IsExpanded = !IsExpanded;
        _browser.SetExpanded(this);
    }
}

public sealed partial class SettingsBrowser : ObservableObject, IDisposable
{
    private readonly SettingsSession _session;
    private readonly Dictionary<string, SettingRow> _editors = [];
    private readonly HashSet<string> _collapsed = [];
    private readonly CancellationTokenSource _lifetime = new();
    internal CancellationToken Lifetime => _lifetime.Token;
    public IReadOnlyList<BrowserSection> Sections { get; }
    [ObservableProperty] public partial ObservableCollection<object> Rows { get; private set; } = [];
    public BrowserPage Page { get; private set; }
    public string Title => Searching ? "Search results" : Page.Title;
    public string Context => Searching ? $"{MatchCount} matching settings" : Page.Section;
    public bool Empty => MatchCount == 0;
    private bool Searching => !string.IsNullOrWhiteSpace(Search);
    public int MatchCount { get; private set; }
    [ObservableProperty] public partial string? Search { get; set; }
    [ObservableProperty] public partial string ProfileName { get; set; } = "player";
    [ObservableProperty] public partial bool ExportRunning { get; internal set; }
    public event Action? PageChanged;

    public SettingsBrowser(SettingsSession session)
    {
        _session = session;
        var catalog = PlayerSettingsCatalog.Catalog;
        Sections = catalog.Sections.Select(section => new BrowserSection(section.Title, section.Content switch
        {
            PagedContent paged => paged.Pages.Select(page => MakePage(section.Title, page.Title, page.Entries)).ToArray(),
            DirectContent direct => [MakePage(section.Title, section.Title, direct.Entries)],
            _ => throw new InvalidOperationException()
        })).ToArray();
        Page = Sections[0].Pages[0];
        Rebuild();

        BrowserPage MakePage(string section, string title, IEnumerable<PageEntry> entries)
        {
            var items = new List<SettingLocation>();
            foreach (var entry in entries)
            {
                switch (entry)
                {
                    case SettingOption option: items.Add(catalog.ByKey[option.Key]); break;
                    case SettingGroup group: items.AddRange(group.Options.Select(o => catalog.ByKey[o.Key])); break;
                }
            }
            return new(section, title, items);
        }
    }

    public void Navigate(BrowserPage page)
    {
        Page = page;
        if (Searching) Search = null;
        else Rebuild();
    }

    partial void OnSearchChanged(string? value) => Rebuild();

    private void Rebuild()
    {
        var content = new List<object>();
        MatchCount = 0;
        string query = Search?.Trim().TrimStart('-') ?? "";
        IEnumerable<BrowserPage> pages = Searching ? Sections.SelectMany(s => s.Pages) : [Page];
        foreach (var page in pages)
        {
            foreach (var group in page.Items.GroupBy(location => location.Group))
            {
                var rows = group.Where(l => !Searching || l.Option.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    l.Option.Key.Contains(query, StringComparison.OrdinalIgnoreCase)).Select(l => Editor(l.Option)).ToArray();
                if (rows.Length == 0) continue;
                MatchCount += rows.Length;
                if (group.Key != null || Searching)
                {
                    var title = Searching ? $"{page.Section} / {page.Title}" : "";
                    if (group.Key != null) title = Searching ? $"{title} / {group.Key.Title}" : group.Key.Title;
                    var header = new SettingsGroupHeader(this, title, rows, Searching || !_collapsed.Contains(rows[0].Option.Key));
                    content.Add(header);
                    if (!header.IsExpanded) continue;
                }
                content.AddRange(rows);
            }
        }
        Rows = new(content);
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Context));
        OnPropertyChanged(nameof(Empty));
        PageChanged?.Invoke();
    }

    private SettingRow Editor(SettingOption option)
    {
        if (!_editors.TryGetValue(option.Key, out var row))
            _editors[option.Key] = row = new(_session, option, this);
        return row;
    }

    internal void SetExpanded(SettingsGroupHeader group)
    {
        int start = Rows.IndexOf(group) + 1;
        if (start == 0) return;
        if (group.IsExpanded)
        {
            if (!Searching) _collapsed.Remove(group.Rows[0].Option.Key);
            foreach (var row in group.Rows) Rows.Insert(start++, row);
        }
        else
        {
            if (!Searching) _collapsed.Add(group.Rows[0].Option.Key);
            foreach (var row in group.Rows) Rows.RemoveAt(start);
        }
    }

    public void Dispose()
    {
        foreach (var row in _editors.Values) row.Deactivate();
        _lifetime.Cancel();
        _lifetime.Dispose();
    }
}
