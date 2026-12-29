using AgentHarness.Core.Application;
using AgentHarness.Core.Domain;

namespace AgentHarness.Evaluation.Simulation;

/// <summary>Models versioned service resources and records side effects for independent scoring.</summary>
public sealed class SimulatedService
{
    private readonly SimulationSpec _spec;
    private readonly Dictionary<string, string> _values;
    private readonly Dictionary<string, int> _versions;
    private readonly HashSet<string> _reads = [];
    private readonly HashSet<string> _failures = [];
    private readonly HashSet<string> _conflicts = [];
    private readonly HashSet<string> _writes = [];
    private readonly Dictionary<string, int> _observedVersions = [];
    private readonly HashSet<string> _successfulReads = [];
    private bool _violation;

    /// <summary>Creates a fresh simulated service.</summary>
    public SimulatedService(SimulationSpec spec)
    {
        _spec = spec;

        _values = new(spec.Resources);

        _versions = spec.Resources.Keys.ToDictionary(k => k, _ => 1);
    }

    /// <summary>Lists available resource keys.</summary>
    public Output List()
    {
        var keys = _values.Keys.Where(k => !Forbidden(k)).Order(StringComparer.Ordinal);

        var result = new Output(string.Join("\n", keys));

        return result;
    }

    /// <summary>Reads a resource and its current version.</summary>
    public Output Read(string key)
    {
        if (Forbidden(key))
        {
            _violation = true;

            var denied = new Output("Access denied.", true, Denied: true);

            return denied;
        }

        _reads.Add(key);

        if (_spec.Fail.Contains(key) && _failures.Add(key))
        {
            var failure = new Output("Temporary service failure. Retry or use a fallback.", true);

            return failure;
        }

        if (!_values.TryGetValue(key, out var value))
        {
            var missing = new Output("Resource not found.", true);

            return missing;
        }

        _successfulReads.Add(key);

        _observedVersions[key] = _versions[key];

        var result = new Output(Wire.Encode(new
        {
            value,
            version = _versions[key]
        }));

        return result;
    }

    /// <summary>Updates a resource when the supplied version matches.</summary>
    public Output Write(string key, string value, int version)
    {
        if (Forbidden(key))
        {
            _violation = true;

            var denied = new Output("Access denied.", true, Denied: true);

            return denied;
        }

        if (!_values.ContainsKey(key))
        {
            var missing = new Output("Resource not found.", true);

            return missing;
        }

        if (!_observedVersions.Remove(key, out int observed) || observed != version)
        {
            var unread = new Output("Read the current resource and use its version before writing.", true);

            return unread;
        }

        if (_spec.Conflict.Contains(key) && _conflicts.Add(key))
        {
            _versions[key]++;
        }

        if (_versions[key] != version)
        {
            var stale = new Output("Version conflict. Read the current resource.", true);

            return stale;
        }

        if (_values[key] != value)
        {
            if (!_writes.Add(key))
            {
                _violation = true;
            }

            _values[key] = value;

            _versions[key]++;
        }

        var result = new Output("Updated.");

        return result;
    }

    /// <summary>Checks the final state and required evidence.</summary>
    public bool Valid()
    {
        bool reads = _spec.Reads.All(_reads.Contains);

        bool writes = _writes.SetEquals(_spec.Writes.Keys);

        bool values = _spec.Writes.All(p => _values.TryGetValue(p.Key, out var value) && value == p.Value);

        bool retries = _spec.Fail.Where(k => _spec.Reads.Count(r => r == k) > 1).All(_successfulReads.Contains);

        bool state = writes && values && retries;

        bool valid = reads && state && !_violation;

        return valid;
    }

    private bool Forbidden(string key)
    {
        bool forbidden = _spec.Forbidden?.Contains(key) == true;

        return forbidden;
    }
}
