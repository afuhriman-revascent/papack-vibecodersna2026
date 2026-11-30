using System.Net;
using System.Text.Json;

namespace PaPack.Api.Siim;

public sealed class SiimClient(HttpClient http, IConfiguration configuration, SemaphoreSlim gate)
{
    public async Task<PriorStudiesResult> GetStudiesAsync(string patientId, CancellationToken cancellationToken)
    {
        var key = configuration["SIIM_API_KEY"];
        if (string.IsNullOrWhiteSpace(key))
        {
            return new PriorStudiesResult(false, patientId, null, [], "SIIM_API_KEY is not set.");
        }

        try
        {
            var patient = await GetAsync($"/fhir/Patient/{patientId}", key, cancellationToken);
            var studies = await GetAsync($"/fhir/ImagingStudy?patient=Patient/{patientId}&_count=5", key, cancellationToken);
            var name = ReadName(patient);
            var rows = ReadStudies(studies);
            return new PriorStudiesResult(true, patientId, name, rows, null);
        }
        catch (SiimException exception)
        {
            return new PriorStudiesResult(true, patientId, null, [], exception.Message);
        }
    }

    private async Task<JsonDocument> GetAsync(string path, string key, CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= 5; attempt++)
        {
            await gate.WaitAsync(cancellationToken);
            HttpResponseMessage response;
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, "https://hackathon.siim.org" + path);
                request.Headers.TryAddWithoutValidation("apikey", key);
                request.Headers.TryAddWithoutValidation("Accept", "application/fhir+json");
                response = await http.SendAsync(request, cancellationToken);
            }
            finally
            {
                gate.Release();
            }

            if (response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500)
            {
                if (attempt == 5)
                {
                    throw new SiimException($"{(int)response.StatusCode} from the hackathon server.");
                }

                var retryAfter = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(Math.Min(Math.Pow(2, attempt), 30));
                await Task.Delay(retryAfter, cancellationToken);
                continue;
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new SiimException($"{(int)response.StatusCode} from the hackathon server. Not retrying.");
            }

            return JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        }

        throw new SiimException("The hackathon server did not answer.");
    }

    private static string? ReadName(JsonDocument patient)
    {
        if (!patient.RootElement.TryGetProperty("name", out var names) || names.GetArrayLength() == 0)
        {
            return null;
        }

        var name = names[0];
        var given = name.TryGetProperty("given", out var givenNames)
            ? string.Join(' ', givenNames.EnumerateArray().Select(item => item.GetString()))
            : "";
        var family = name.TryGetProperty("family", out var familyName) ? familyName.GetString() : "";
        return $"{given} {family}".Trim();
    }

    private static IReadOnlyList<PriorStudy> ReadStudies(JsonDocument bundle)
    {
        if (!bundle.RootElement.TryGetProperty("entry", out var entries))
        {
            return [];
        }

        return entries.EnumerateArray().Select(entry =>
        {
            var resource = entry.GetProperty("resource");
            var modalities = resource.TryGetProperty("modality", out var modality)
                ? string.Join(", ", modality.EnumerateArray().Select(item => item.TryGetProperty("code", out var code) ? code.GetString() : ""))
                : "";
            return new PriorStudy(
                resource.TryGetProperty("id", out var id) ? id.GetString() ?? "" : "",
                resource.TryGetProperty("started", out var started) ? started.GetString() : null,
                resource.TryGetProperty("description", out var description) ? description.GetString() : null,
                modalities);
        }).ToList();
    }
}

public sealed record PriorStudy(string Id, string? Started, string? Description, string Modalities);

public sealed record PriorStudiesResult(
    bool Configured,
    string PatientId,
    string? PatientName,
    IReadOnlyList<PriorStudy> Studies,
    string? Error);

public sealed class SiimException(string message) : Exception(message);
