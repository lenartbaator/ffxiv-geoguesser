namespace GeoGuesser.Core;

/// <summary>Plugin-wide settings. Defaults are applied to newly created events.</summary>
public class Settings
{
    public EventDef Defaults { get; set; } = new();
}
