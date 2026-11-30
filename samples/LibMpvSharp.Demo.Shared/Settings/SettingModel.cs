using System.Collections;
using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;

namespace LibMpvSharp.Demo.Shared.Settings;

public enum EditorKind
{
    Toggle, Number, Integer, Slider, SliderWithNumber, Choice, Text, Color, File, Folder, OrderedList, FileList,
    KeyValues, FilterChain, ObjectList, Expression, Time, Size, FormattedValue, Action, Device
}

public enum EditorCommit { Immediate, Confirm, EndOfEdit }

// Entries can repeat and their order can matter (e.g. script options and filter parameters).
public sealed record KeyValueEntry(string Key, string Value);
public sealed record ObjectEntry(string Name, string? Label, bool Enabled, ImmutableArray<KeyValueEntry> Parameters);

public abstract record EditorSpec(EditorKind Kind, EditorCommit Commit)
{
    public string? Unit { get; init; }
    public double? Minimum { get; init; }
    public double? Maximum { get; init; }
    public double? Step { get; init; }
    public string? Syntax { get; init; }
    public string? MaximumFrom { get; init; }
    public char? ListSeparator { get; init; }
    public string? ChoicesProperty { get; init; }
    public ImmutableArray<string> Choices { get; init; } = [];
}

public sealed record Editor<T>(EditorKind Kind, EditorCommit Commit) : EditorSpec(Kind, Commit);

// A declaration of the intended binding. An executor belongs to the player integration.
public interface ISettingBinding;
public interface ISettingBinding<T> : ISettingBinding;
public interface IMpvOptionBinding : ISettingBinding
{
    Mpv Mode { get; }
}
public enum Mpv
{
    Live, OnNextFile, BeforeInit, RecreateOutput, HostManaged, Action, ExportJob, InspectOnly
}
public sealed record MpvBinding<T>(Mpv Mode) : ISettingBinding<T>, IMpvOptionBinding;
public sealed record HostBinding<T>(string Target) : ISettingBinding<T>;
public sealed record ProfileFieldBinding<T>(string Field) : ISettingBinding<T>;
public sealed record CommandBinding<T>(string Command, ImmutableArray<string> Arguments) : ISettingBinding<T>;
public sealed record SettingCondition(string Condition, string Reason);

public abstract record SettingOption(string Key, string Title)
{
    public abstract EditorSpec Control { get; }
    public abstract ISettingBinding Target { get; }
    public string? Help { get; init; }
    public ImmutableArray<string> RelatedKeys { get; init; } = [];
    public ImmutableArray<SettingCondition> Conditions { get; init; } = [];

}

public sealed record SettingOption<T>(string Key, string Title, Editor<T> Editor, ISettingBinding<T> Binding)
    : SettingOption(Key, Title)
{
    public override EditorSpec Control => Editor;
    public override ISettingBinding Target => Binding;

    public SettingOption<T> Description(string text) => this with { Help = text };
    public SettingOption<T> RelatedTo(string key) => this with { RelatedKeys = RelatedKeys.Add(key) };
    public SettingOption<T> EffectiveWhen(string condition, string reason) =>
        this with { Conditions = Conditions.Add(new(condition, reason)) };
}

public sealed record SettingGroup(string Title, ImmutableArray<SettingOption> Options, string? Description = null);
public union PageEntry(SettingOption, SettingGroup);
public sealed record SettingPage(string Id, string Title, ImmutableArray<PageEntry> Entries, string? Icon = null);
public sealed record PagedContent(ImmutableArray<SettingPage> Pages);
public sealed record DirectContent(ImmutableArray<PageEntry> Entries);
public union SectionContent(PagedContent, DirectContent);
public sealed record SettingSection(string Id, string Title, SectionContent Content, string? Icon = null);
public sealed record SettingLocation(SettingSection Section, SettingPage? Page, SettingGroup? Group, SettingOption Option);

[CollectionBuilder(typeof(SettingCatalogBuilder), nameof(SettingCatalogBuilder.Create))]
public sealed class SettingCatalog : IEnumerable<SettingSection>
{
    public string AppName { get; }
    public ImmutableArray<SettingSection> Sections { get; }
    public FrozenDictionary<string, SettingLocation> ByKey { get; }

    internal SettingCatalog(string appName, ImmutableArray<SettingSection> sections)
    {
        AppName = appName;
        Sections = sections;
        var locations = new Dictionary<string, SettingLocation>(StringComparer.Ordinal);
        var sectionIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var section in sections)
        {
            if (!sectionIds.Add(section.Id))
                throw new ArgumentException($"Duplicate settings section: {section.Id}.");
            switch (section.Content)
            {
                case PagedContent paged:
                    var pageIds = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var page in paged.Pages)
                    {
                        if (!pageIds.Add(page.Id))
                            throw new ArgumentException($"Duplicate settings page: {section.Id}/{page.Id}.");
                        AddEntries(section, page, page.Entries);
                    }
                    break;
                case DirectContent direct:
                    AddEntries(section, null, direct.Entries);
                    break;
            }
        }
        foreach (var location in locations.Values)
        {
            foreach (var key in location.Option.RelatedKeys)
                if (!locations.ContainsKey(key))
                    throw new ArgumentException($"Unknown setting '{key}' referenced by '{location.Option.Key}'.");
            if (location.Option.Control.MaximumFrom is { } limit && !locations.ContainsKey(limit))
                throw new ArgumentException($"Unknown upper limit '{limit}' referenced by '{location.Option.Key}'.");
        }

        ByKey = locations.ToFrozenDictionary(StringComparer.Ordinal);

        void AddEntries(SettingSection section, SettingPage? page, ImmutableArray<PageEntry> entries)
        {
            foreach (var entry in entries)
            {
                switch (entry)
                {
                    case SettingOption option: Add(option, null); break;
                    case SettingGroup group:
                        foreach (var child in group.Options)
                            Add(child, group);
                        break;
                }
            }

            void Add(SettingOption option, SettingGroup? group)
            {
                if (!locations.TryAdd(option.Key, new(section, page, group, option)))
                    throw new ArgumentException($"Duplicate setting '{option.Key}' in {section.Id}/{page?.Id}.");
            }
        }
    }

    public IEnumerator<SettingSection> GetEnumerator() => ((IEnumerable<SettingSection>)Sections).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

public static class SettingCatalogBuilder
{
    public static SettingCatalog Create(string appName, ReadOnlySpan<SettingSection> sections) =>
        new(appName, [.. sections]);
}
