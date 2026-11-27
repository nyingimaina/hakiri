namespace Hakiri.Ai;

public interface IAiRuntimeRegistry
{
    void Register(AiRuntimeDescriptor descriptor);
    IReadOnlyList<AiRuntimeDescriptor> All { get; }
    AiRuntimeDescriptor? Find(string id);
    IAiRuntime Create(string id, AiRuntimeOptions? options = null);
}

/// <summary>A small, thread-safe registry. The host registers the adapters it ships with.</summary>
public sealed class AiRuntimeRegistry : IAiRuntimeRegistry
{
    private readonly Dictionary<string, AiRuntimeDescriptor> _items = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();

    public void Register(AiRuntimeDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        if (string.IsNullOrWhiteSpace(descriptor.Id))
            throw new ArgumentException("A runtime descriptor needs an id.", nameof(descriptor));
        lock (_gate) _items[descriptor.Id] = descriptor;
    }

    public IReadOnlyList<AiRuntimeDescriptor> All
    {
        get { lock (_gate) return _items.Values.OrderBy(d => d.Id, StringComparer.OrdinalIgnoreCase).ToList(); }
    }

    public AiRuntimeDescriptor? Find(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        lock (_gate) return _items.GetValueOrDefault(id);
    }

    public IAiRuntime Create(string id, AiRuntimeOptions? options = null)
    {
        var descriptor = Find(id) ?? throw new AiException(
            AiErrorCode.NotFound,
            $"Unknown AI runtime '{id}'. Known runtimes: {string.Join(", ", All.Select(d => d.Id))}.");
        return descriptor.Create(options ?? new AiRuntimeOptions());
    }
}
