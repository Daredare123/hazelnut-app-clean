namespace HazelnutVeb.Models;

public class AssistantRequest
{
    public string Message { get; set; } = string.Empty;
}

public class AssistantResponse
{
    public string Reply { get; set; } = string.Empty;
    public bool IsAiPowered { get; set; }
    public List<AssistantAction> Actions { get; set; } = new();
}

public class AssistantAction
{
    public string Label { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public string Icon { get; set; } = "bi-arrow-up-right";
}
