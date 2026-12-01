using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using PaPack.Api.Evaluation;

namespace PaPack.Tests;

public class TypeSafeJudgeTests
{
    [Theory]
    [InlineData(0.91, ClinicalJudgment.Met)]
    [InlineData(0.03, ClinicalJudgment.NotMet)]
    [InlineData(0.5, ClinicalJudgment.NeedsReview)]
    public async Task Answers_payload_maps_the_noul(double noul, ClinicalJudgment expected)
    {
        var json = "{\"model\":\"jev-1.14.0\",\"answers\":{\"neuro-deficit\":{\"type\":\"noul\",\"noul\":" + noul.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}},\"usage\":{\"input_tokens\":1,\"output_tokens\":1}}";
        var judge = Judge(json);

        var result = await judge.JudgeAsync(
            [new ClinicalQuestion("neuro-deficit", "Whether a progressive neurologic deficit is present.", "quote")],
            CancellationToken.None);

        Assert.Equal(expected, result["neuro-deficit"]);
    }

    private static TypeSafeJudge Judge(string json)
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        });
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["TYPESAFE_API_KEY"] = "test-key" })
            .Build();
        return new TypeSafeJudge(new HttpClient(handler), configuration);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}
