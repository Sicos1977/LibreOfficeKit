using System.Text.Json.Serialization;

namespace LibreOfficeKit.Dialogs;

/// <summary>
///     Represents ARIA (Accessible Rich Internet Applications) attributes for accessibility in the LibreOfficeKit UI system.
/// </summary>
public class Aria
{
    /// <summary>
    ///     Gets or sets the ARIA label for accessibility purposes.
    /// </summary>
    [JsonPropertyName("label")]
    public string? Label { get; set; }
}