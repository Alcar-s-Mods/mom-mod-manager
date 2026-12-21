using ModManager.Core.ModConfig;

namespace ModManager.App.ViewModels;

/// <summary>One setting row in the settings editor.</summary>
public sealed class SettingItem : ObservableObject
{
    private string _value;
    private string? _error;

    public ConfigEntry Entry { get; }

    private readonly SettingDisplay? _display;

    public SettingItem(ConfigEntry entry, SettingDisplay? display)
    {
        Entry = entry;
        _display = display;
        _value = entry.Value;
    }

    /// <summary>The display file's name when the mod ships one, otherwise the key in plain words.</summary>
    public string Name => _display?.Name ?? Readable.Name(Entry.Key);
    public string Group => _display?.Category ?? Readable.Name(Entry.Section);
    public string Description => _display?.Description ?? Entry.Description;
    public bool HasDescription => Description.Length > 0;
    public int Order => _display?.Order ?? 0;
    public bool IsAdvanced => _display?.Advanced == true;

    /// <summary>Hidden in Mod Menu, or in an "Internal" section when Mod Menu's info is missing.</summary>
    public bool IsHidden => _display != null ? !_display.Browsable : Entry.Section.Equals("Internal", StringComparison.OrdinalIgnoreCase);

    /// <summary>Shown only in developer mode.</summary>
    public bool IsDeveloperOnly => _display?.Developer == true;

    public bool IsBool => Entry.IsBoolean;
    public bool IsChoice => Entry.IsChoice;
    public bool IsText => !IsBool && !IsChoice;
    public IReadOnlyList<string> Choices => Entry.AcceptableValues;

    public string Hint
    {
        get
        {
            var parts = new List<string>();
            if (Entry.RangeMin != null)
                parts.Add($"From {Entry.RangeMin} to {Entry.RangeMax}");
            if (Entry.AllowsMultiple && Entry.AcceptableValues.Count > 0)
                parts.Add("One or more of: " + string.Join(", ", Entry.AcceptableValues) + " (comma separated)");
            if (Entry.DefaultValue != null)
                parts.Add("Default: " + (IsBool ? (Entry.DefaultValue.Equals("true", StringComparison.OrdinalIgnoreCase) ? "on" : "off")
                    : Entry.DefaultValue.Length > 0 ? Entry.DefaultValue : "(empty)"));
            return string.Join("   ·   ", parts);
        }
    }

    public string Value
    {
        get => _value;
        set
        {
            if (!Set(ref _value, value))
                return;
            Error = ConfigFile.Validate(Entry, value);
            Raise(nameof(BoolValue));
            Raise(nameof(IsChanged));
        }
    }

    public bool BoolValue
    {
        get => bool.TryParse(_value, out bool b) && b;
        set => Value = value ? "true" : "false";
    }

    public string? Error
    {
        get => _error;
        private set
        {
            if (Set(ref _error, value))
                Raise(nameof(HasError));
        }
    }

    public bool HasError => _error != null;
    public bool IsChanged => _value != Entry.Value;

    public void ResetToDefault()
    {
        if (Entry.DefaultValue != null)
            Value = Entry.DefaultValue;
    }

    public void Apply() => Entry.Value = _value;
}

public sealed record SettingSection(string Name, IReadOnlyList<SettingItem> Items);
