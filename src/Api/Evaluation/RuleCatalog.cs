using System.Text.Json;

namespace PaPack.Api.Evaluation;

public sealed record LoadedRule(string FileName, string RawJson, RulePack Pack);

public sealed class RuleCatalog
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private readonly IReadOnlyList<LoadedRule> _rules;

    public RuleCatalog(string rulesDirectory)
    {
        _rules = Directory.EnumerateFiles(rulesDirectory, "*.json")
            .OrderBy(path => path, StringComparer.Ordinal)
            .Select(path =>
            {
                var raw = File.ReadAllText(path);
                var pack = JsonSerializer.Deserialize<RulePack>(raw, JsonOptions)
                    ?? throw new InvalidOperationException($"Rule file {path} is empty.");
                return new LoadedRule(Path.GetFileName(path), raw, pack);
            })
            .ToList();
    }

    public IReadOnlyList<LoadedRule> Rules => _rules;

    public LoadedRule? Find(string id) =>
        _rules.FirstOrDefault(rule => string.Equals(rule.Pack.Id, id, StringComparison.OrdinalIgnoreCase));
}
