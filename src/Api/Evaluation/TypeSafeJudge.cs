using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace PaPack.Api.Evaluation;

public sealed class TypeSafeJudge(HttpClient http, IConfiguration configuration) : IClinicalJudge
{
    public async Task<IReadOnlyDictionary<string, ClinicalJudgment>> JudgeAsync(
        IReadOnlyList<ClinicalQuestion> questions,
        CancellationToken cancellationToken)
    {
        var key = configuration["TYPESAFE_API_KEY"];
        if (string.IsNullOrWhiteSpace(key) || questions.Count == 0)
        {
            return questions.ToDictionary(question => question.CriterionId, _ => ClinicalJudgment.NotConfigured);
        }

        var body = new
        {
            model = "jev-latest",
            state = new
            {
                questions = questions.Select(question => new
                {
                    id = question.CriterionId,
                    criterion = question.Sentence,
                    quote = question.Quote,
                }),
            },
            questions = questions.ToDictionary(
                question => question.CriterionId,
                question => new
                {
                    type = "noul",
                    instructions = "Does the quote document this criterion: " + question.Sentence,
                }),
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.typesafe.ai/v1/systemone");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        using var response = await http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return questions.ToDictionary(question => question.CriterionId, _ => ClinicalJudgment.NotConfigured);
        }

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var results = new Dictionary<string, ClinicalJudgment>();
        foreach (var question in questions)
        {
            results[question.CriterionId] = ReadNoul(document.RootElement, question.CriterionId);
        }

        return results;
    }

    private static ClinicalJudgment ReadNoul(JsonElement root, string id)
    {
        // Current responses key judgments under "answers". Older responses used "nouls".
        if (!TryGetAnswer(root, id, out var item))
        {
            return ClinicalJudgment.NotConfigured;
        }

        if (!item.TryGetProperty("noul", out var value) || !value.TryGetDouble(out var probability))
        {
            return ClinicalJudgment.NotConfigured;
        }

        if (probability >= 0.7)
        {
            return ClinicalJudgment.Met;
        }

        if (probability <= 0.3)
        {
            return ClinicalJudgment.NotMet;
        }

        return ClinicalJudgment.NeedsReview;
    }

    private static bool TryGetAnswer(JsonElement root, string id, out JsonElement item)
    {
        foreach (var name in new[] { "answers", "nouls" })
        {
            if (root.TryGetProperty(name, out var group) && group.TryGetProperty(id, out item))
            {
                return true;
            }
        }

        item = default;
        return false;
    }
}
