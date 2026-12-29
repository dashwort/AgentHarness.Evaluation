using AgentHarness.Composition;
using AgentHarness.Protocol;
using System.Security.Cryptography;
using System.Text.Json;
using AgentHarness.Evaluation.ScenarioCatalog;

namespace AgentHarness.Evaluation.Runs;

// The manifest commits a prefix of the scheduled trials. The JSONL file is a progress view.
internal sealed class RunJournal : IDisposable
{
    private readonly FileStream _writer;

    /// <summary>Gets root.</summary>
    public string Root
    {
        get;
    }

    /// <summary>Initializes run journal.</summary>

    public RunJournal(string root, bool resume = false)
    {
        Root = root;

        _writer = File.Open(WorkspacePaths.Inside(root, "writer.lock"), resume ? FileMode.Open : FileMode.CreateNew,
            FileAccess.ReadWrite, FileShare.None);
    }

    /// <summary>Performs dispose.</summary>

    public void Dispose()
    {
        _writer.Dispose();
    }

    /// <summary>Performs read.</summary>

    public async Task<Manifest> Read(CancellationToken token)
    {
        if (File.Exists(WorkspacePaths.Inside(Root, "report.json")))
        {
            throw new InvalidOperationException("Run already finished.");
        }

        var file = WorkspacePaths.Inside(Root, "manifest.json");

        if (!File.Exists(file) || new FileInfo(file).Length > 32_000_000)
        {
            throw new InvalidDataException("Missing or oversized run manifest.");
        }

        var manifest = JsonSerializer.Deserialize<Manifest>(await File.ReadAllTextAsync(file, token), Wire.Json);

        if (manifest?.Plan == null)
        {
            throw new InvalidDataException("Expected an interrupted evaluation run.");
        }

        if (manifest.Plan.Limits == null || manifest.Plan.ReplayedFrom != null)
        {
            throw new InvalidDataException("Expected an interrupted evaluation run.");
        }

        if (manifest.Completed == null || manifest.Checksum != manifest.Digest())
        {
            throw new InvalidDataException("Expected an interrupted evaluation run.");
        }

        return manifest;
    }

    /// <summary>Performs verify.</summary>

    public async Task Verify(CompletedTrial saved, Scenario scenario, int repeat, string session, CancellationToken token)
    {
        if (saved?.Row == null)
        {
            throw new InvalidDataException("Completed trials do not match the schedule.");
        }

        if (saved.Row.Id != scenario.Id || saved.Row.Group != scenario.Group)
        {
            throw new InvalidDataException("Completed trials do not match the schedule.");
        }

        if (saved.Row.Repeat != repeat || saved.Row.Session != session)
        {
            throw new InvalidDataException("Completed trials do not match the schedule.");
        }

        var tape = WorkspacePaths.Inside(Root, session + "/turns.json");

        if (!File.Exists(tape) || new FileInfo(tape).Length > 32_000_000)
        {
            throw new InvalidDataException($"Missing or oversized recording for {session}.");
        }

        await using var stream = File.OpenRead(tape);

        if (Convert.ToHexString(await SHA256.HashDataAsync(stream, token)) != saved.TapeHash)
        {
            throw new InvalidDataException($"Recording changed for {session}.");
        }
    }

    /// <summary>Performs prepare.</summary>

    public void Prepare(string session)
    {
        var path = WorkspacePaths.Inside(Root, session);

        if (Directory.Exists(path))
        {
            Directory.Move(path, WorkspacePaths.Inside(Root, $"interrupted-{Guid.NewGuid():N}"));
        }
    }

    /// <summary>Performs save.</summary>

    public async Task Save(Manifest manifest, CancellationToken token)
    {
        await Publish(Root, "manifest.json", Wire.Encode(manifest with
        {
            Checksum = manifest.Digest()
        }), token);

        await Publish(Root, "trials.jsonl",
            string.Concat(manifest.Completed.Select(t => Wire.Encode(t.Row) + "\n")), token);
    }

    /// <summary>Performs publish.</summary>

    public static async Task Publish(string folder, string name, string content, CancellationToken token)
    {
        var temp = WorkspacePaths.Inside(folder, Guid.NewGuid().ToString("N") + ".tmp");

        await using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            await stream.WriteAsync(System.Text.Encoding.UTF8.GetBytes(content), token);
        }

        File.Move(temp, WorkspacePaths.Inside(folder, name), true);
    }
}
