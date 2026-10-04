using System.Text.Json;
using System.Text.Json.Serialization;

namespace LibreOfficeKit.Dialogs;

/// <summary>
///     Represents a dialog in the LibreOfficeKit UI system.
/// </summary>
public class UiDialog : UiNode
{
    /// <summary>
    ///    Gets or sets the title of the dialog.
    /// </summary>
    [JsonPropertyName("title")] 
    public string? Title { get; set; }

    /// <summary>
    ///    Gets or sets the dialog ID.
    /// </summary>
    [JsonPropertyName("dialogid")] 
    public string? DialogId { get; set; }

    /// <summary>
    ///     Gets or sets the list of responses for the dialog.
    /// </summary>
    [JsonPropertyName("responses")] 
    public List<Response>? Responses { get; set; }

    /// <summary>
    ///     Gets or sets the ID of the initial focus element in the dialog.
    /// </summary>
    [JsonPropertyName("init_focus_id")] 
    public string? InitFocusId { get; set; }

    /// <summary>
    ///     Gets or sets the ID of the dialog, which is a JSON element.
    /// </summary>
    [JsonPropertyName("id")] 
    public new JsonElement Id { get; set; }

    /// <summary>
    ///     Gets or sets the JSON type of the dialog, which is a string.
    /// </summary>
    [JsonPropertyName("jsontype")] 
    public string? JsonType { get; set; }

    /// <summary>
    ///     Parse a dialog JSON string into a UiDialog object.
    /// </summary>
    public static UiDialog? Parse(string json)
    {
        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            AllowTrailingCommas = true,
            ReadCommentHandling = JsonCommentHandling.Skip
        };

        return JsonSerializer.Deserialize<UiDialog>(json, options);
    }
}