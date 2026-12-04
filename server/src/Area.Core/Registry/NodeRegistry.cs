using System.Text.RegularExpressions;
using Area.Abstractions;

namespace Area.Core.Registry;

public interface INodeRegistry
{
    IReadOnlyList<ServiceInfo> Services { get; }

    IReadOnlyList<INodeType> Nodes { get; }

    INodeType? Find(string type);

    IEnumerable<INodeType> NodesOf(string serviceId, NodeKind kind);
}

/// <summary>
/// Every service and node registered by the connectors. Checked once at startup:
/// a broken connector stops the server at boot, not at the first workflow run.
/// </summary>
public sealed partial class NodeRegistry : INodeRegistry
{
    private readonly Dictionary<string, INodeType> _byType;

    public NodeRegistry(IEnumerable<ServiceInfo> services, IEnumerable<INodeType> nodes)
    {
        Services = services.ToList();
        Nodes = nodes.ToList();

        var errors = Check(Services, Nodes);
        if (errors.Count > 0)
        {
            throw new InvalidOperationException("Invalid node registry:\n- " + string.Join("\n- ", errors));
        }
        _byType = Nodes.ToDictionary(n => n.Type);
    }

    public IReadOnlyList<ServiceInfo> Services { get; }

    public IReadOnlyList<INodeType> Nodes { get; }

    public INodeType? Find(string type) => _byType.GetValueOrDefault(type);

    public IEnumerable<INodeType> NodesOf(string serviceId, NodeKind kind) =>
        Nodes.Where(n => n.ServiceId == serviceId && n.Kind == kind);

    private static List<string> Check(IReadOnlyList<ServiceInfo> services, IReadOnlyList<INodeType> nodes)
    {
        var errors = new List<string>();

        foreach (var s in services.Where(s => !ServiceId().IsMatch(s.Id)))
        {
            errors.Add($"Service id '{s.Id}' must be lowercase letters, digits or '_'.");
        }
        foreach (var group in services.GroupBy(s => s.Id).Where(g => g.Count() > 1))
        {
            errors.Add($"Service '{group.Key}' is registered {group.Count()} times.");
        }
        foreach (var group in nodes.GroupBy(n => n.Type).Where(g => g.Count() > 1))
        {
            errors.Add($"Node type '{group.Key}' is registered {group.Count()} times.");
        }

        var serviceIds = services.Select(s => s.Id).ToHashSet();
        foreach (var node in nodes)
        {
            if (!NodeType().IsMatch(node.Type))
            {
                errors.Add($"Node type '{node.Type}' must look like 'service.name' (lowercase letters, digits, '_').");
            }
            else if (!serviceIds.Contains(node.ServiceId))
            {
                errors.Add($"Node '{node.Type}' belongs to unknown service '{node.ServiceId}'.");
            }
            if (string.IsNullOrWhiteSpace(node.Description))
            {
                errors.Add($"Node '{node.Type}' has no description.");
            }
            var implementsKind = node.Kind == NodeKind.Trigger ? node is ITriggerNode : node is IReactionNode;
            if (!implementsKind)
            {
                errors.Add($"Node '{node.Type}' is a {node.Kind} but does not implement the matching interface.");
            }
        }
        return errors;
    }

    [GeneratedRegex("^[a-z][a-z0-9_]*$")]
    private static partial Regex ServiceId();

    [GeneratedRegex("^[a-z][a-z0-9_]*\\.[a-z][a-z0-9_]*$")]
    private static partial Regex NodeType();
}
