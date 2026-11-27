namespace Hakiri.Ai;

public enum AiResponseKind
{
    Text,
    Json,
}

public sealed record AiResponseFormat(AiResponseKind Kind, string? JsonSchema = null)
{
    public static AiResponseFormat Text { get; } = new(AiResponseKind.Text);

    public static AiResponseFormat Json(string schema) => new(AiResponseKind.Json, schema);
}
