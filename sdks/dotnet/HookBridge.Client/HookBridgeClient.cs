using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace HookBridge.Client;

public sealed class HookBridgeClient(HttpClient http, string apiKey)
{
    public async Task<JsonDocument> SendEventAsync<T>(string type, T data, string idempotencyKey, string environment = "production", CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(type);
        ArgumentException.ThrowIfNullOrWhiteSpace(idempotencyKey);
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/events")
        {
            Content = JsonContent.Create(new { type, data, environment })
        };
        request.Headers.Add("X-API-Key", apiKey);
        request.Headers.Add("Idempotency-Key", idempotencyKey);
        using var response = await http.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStreamAsync(cancellationToken));
    }

    public static bool VerifyWebhookSignature(ReadOnlySpan<byte> rawBody, string? signatureHeader, string secret, TimeSpan? tolerance = null, DateTimeOffset? now = null)
    {
        if (string.IsNullOrWhiteSpace(signatureHeader) || string.IsNullOrWhiteSpace(secret)) return false;
        var values = signatureHeader.Split(',').Select(part => part.Split('=', 2)).Where(part => part.Length == 2).ToDictionary(part => part[0], part => part[1], StringComparer.Ordinal);
        if (!values.TryGetValue("t", out var timeText) || !long.TryParse(timeText, out var timestamp) || !values.TryGetValue("v1", out var suppliedHex)) return false;
        var current = now ?? DateTimeOffset.UtcNow;
        if (Math.Abs(current.ToUnixTimeSeconds() - timestamp) > (tolerance ?? TimeSpan.FromMinutes(5)).TotalSeconds) return false;
        byte[] supplied;
        try { supplied = Convert.FromHexString(suppliedHex); } catch (FormatException) { return false; }
        var prefix = Encoding.UTF8.GetBytes($"{timestamp}.");
        var message = new byte[prefix.Length + rawBody.Length];
        prefix.CopyTo(message, 0); rawBody.CopyTo(message.AsSpan(prefix.Length));
        var expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), message);
        return supplied.Length == expected.Length && CryptographicOperations.FixedTimeEquals(supplied, expected);
    }
}
