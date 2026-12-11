using System.Text.Json.Serialization;

namespace AFMSpecificationTool.Models;

public sealed class NoteAttachment
{
    public string FileName { get; set; } = "";
    public string RelativePath { get; set; } = "";
    [JsonIgnore]
    public string LocalPath { get; set; } = "";
}
