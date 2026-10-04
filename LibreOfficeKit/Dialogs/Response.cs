using System.Text.Json.Serialization;

namespace LibreOfficeKit.Dialogs;

/// <summary>
///     Represents a response in the LibreOfficeKit UI system.
/// </summary>
public class Response
{
    /// <summary>
    ///    Gets or sets the ID of the response.
    /// </summary>
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    /// <summary>
    ///     Gets or sets the value of the response, which is an integer.
    /// </summary>
    [JsonPropertyName("response")]
    public int? Value { get; set; }
}