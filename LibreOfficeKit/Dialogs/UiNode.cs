using System.Text.Json;
using System.Text.Json.Serialization;

namespace LibreOfficeKit.Dialogs;

/// <summary>
///     Represents a UI node in the LibreOfficeKit UI system.
/// </summary>
public class UiNode
{
    /// <summary>
    ///     Gets or sets the ID of the UI node, which is a JSON element.
    /// </summary>
    [JsonPropertyName("id")]
    public JsonElement Id { get; set; }

    /// <summary>
    ///     Gets or sets the type of the UI node, which is a string.
    /// </summary>
    [JsonPropertyName("type")]
    public string? Type { get; set; }

    /// <summary>
    ///     Gets or sets the text associated with the UI node, which is a string.
    /// </summary>
    [JsonPropertyName("text")]
    public string? Text { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether the UI node is enabled or disabled.
    /// </summary>
    [JsonPropertyName("enabled")]
    public bool? Enabled { get; set; }

    /// <summary>
    ///     Gets or sets the list of child UI nodes, which is a list of UiNode objects.
    /// </summary>
    [JsonPropertyName("children")]
    public List<UiNode>? Children { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether the UI node is visible or hidden.
    /// </summary>
    [JsonPropertyName("visible")]
    public bool? Visible { get; set; }

    /// <summary>
    ///     Gets or sets the ARIA (Accessible Rich Internet Applications) attributes for accessibility, which is an Aria object.
    /// </summary>
    [JsonPropertyName("aria")]
    public Aria? Aria { get; set; }

    /// <summary>
    ///    Gets or sets a value indicating whether the UI node has a cursor, which is a boolean.
    /// </summary>
    [JsonPropertyName("cursor")]
    public bool? Cursor { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether the UI node is arranged vertically, which is a boolean.
    /// </summary>
    [JsonPropertyName("vertical")]
    public bool? Vertical { get; set; }

    /// <summary>
    ///     Gets or sets the left position of the UI node, which is an integer.
    /// </summary>
    [JsonPropertyName("left")]
    public int? Left { get; set; }

    /// <summary>
    ///     Gets or sets the top position of the UI node, which is an integer.
    /// </summary>
    [JsonPropertyName("top")]
    public int? Top { get; set; }

    /// <summary>
    ///     Gets or sets the width of the UI node, which is an integer.
    /// </summary>
    [JsonPropertyName("image")]
    public string? Image { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether the UI node has a default value, which is a boolean.
    /// </summary>
    [JsonPropertyName("has_default")]
    public bool? HasDefault { get; set; }

    /// <summary>
    ///     Gets or sets the layout style of the UI node, which is a string.
    /// </summary>
    [JsonPropertyName("layoutstyle")]
    public string? LayoutStyle { get; set; }
}