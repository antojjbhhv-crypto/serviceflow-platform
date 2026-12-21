using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ServiceFlow.Application.Operations;

namespace ServiceFlow.Integration.OneC;

public sealed class OneCInventoryClient : IInventoryClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _httpClient;

    public OneCInventoryClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<InventoryReservationResult> ReserveAsync(
        InventoryReservationRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _httpClient.PostAsJsonAsync(
                "/api/v1/reservations",
                request,
                JsonOptions,
                cancellationToken);

            if (response.StatusCode == HttpStatusCode.Conflict)
            {
                return Failed(request.RequestId, "request_conflict: 1C requestId is already used with another payloadHash.");
            }

            if ((int)response.StatusCode >= 500)
            {
                // A 5xx may arrive after 1C has already persisted the reservation
                // (for example an error while composing the response). Treat it as
                // an unknown outcome so the caller retries with the same requestId
                // and reconciles instead of writing Failed.
                return new InventoryReservationResult(
                    request.RequestId,
                    "timeout",
                    null,
                    Array.Empty<InventoryReservationItemResult>(),
                    $"1C returned HTTP {(int)response.StatusCode}.");
            }

            if (!response.IsSuccessStatusCode)
            {
                return Failed(request.RequestId, $"1C returned HTTP {(int)response.StatusCode}.");
            }

            var result = await response.Content.ReadFromJsonAsync<InventoryReservationResult>(
                JsonOptions,
                cancellationToken);

            return result ?? Failed(request.RequestId, "1C returned an empty response.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new InventoryReservationResult(
                request.RequestId,
                "timeout",
                null,
                Array.Empty<InventoryReservationItemResult>(),
                "1C request timed out.");
        }
        catch (HttpRequestException exception)
        {
            // The request may already have been executed by 1C even though the
            // connection dropped before the response arrived. Treat this as an
            // unknown/timeout outcome so the caller retries with the same
            // requestId and reconciles instead of writing Failed.
            return new InventoryReservationResult(
                request.RequestId,
                "timeout",
                null,
                Array.Empty<InventoryReservationItemResult>(),
                $"1C transport failure: {exception.Message}");
        }
    }

    private static InventoryReservationResult Failed(string requestId, string error) =>
        new(requestId, "failed", null, Array.Empty<InventoryReservationItemResult>(), error);

    public async Task ReleaseAsync(string reservationId, CancellationToken cancellationToken)
    {
        var result = await ReleaseAsync(
            reservationId,
            new InventoryReleaseRequest(),
            cancellationToken);

        if (result is null || result.Status is not ("released" or "not_found"))
        {
            throw new InvalidOperationException(
                $"1C release returned status {result?.Status ?? "null"} for {reservationId}.");
        }
    }

    public async Task<InventoryReleaseResult?> ReleaseAsync(
        string reservationId,
        InventoryReleaseRequest request,
        CancellationToken cancellationToken)
    {
        using var response = await _httpClient.PostAsJsonAsync(
            $"/api/v1/reservations/{Uri.EscapeDataString(reservationId)}/release",
            request,
            JsonOptions,
            cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return new InventoryReleaseResult(reservationId, "not_found");
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<InventoryReleaseResult>(JsonOptions, cancellationToken)
            ?? new InventoryReleaseResult(reservationId, "released");
    }

    public async Task<InventoryReservationState?> ReconcileAsync(
        string reservationId,
        CancellationToken cancellationToken)
    {
        using var response = await _httpClient.GetAsync(
            $"/api/v1/reservations/{Uri.EscapeDataString(reservationId)}",
            cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return new InventoryReservationState(
                reservationId,
                null,
                "not_found",
                Array.Empty<InventoryReservationItemResult>());
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<InventoryReservationState>(
            JsonOptions,
            cancellationToken);
    }
}

public sealed class InMemoryInventoryClient : IInventoryClient
{
    private readonly Dictionary<string, string> _reservations = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _requestHashes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, InventoryReservationState> _states = new(StringComparer.Ordinal);

    public Task<InventoryReservationResult> ReserveAsync(
        InventoryReservationRequest request,
        CancellationToken cancellationToken)
    {
        lock (_reservations)
        {
            if (request.PayloadHash is not null &&
                _requestHashes.TryGetValue(request.RequestId, out var previousHash) &&
                !string.Equals(previousHash, request.PayloadHash, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "request_conflict: requestId is already used with another payloadHash.");
            }

            if (request.PayloadHash is not null)
            {
                _requestHashes[request.RequestId] = request.PayloadHash;
            }

            if (!_reservations.TryGetValue(request.RequestId, out var reservationId))
            {
                reservationId = $"mock-{Guid.NewGuid():N}";
                _reservations[request.RequestId] = reservationId;
            }

            var items = request.Items
                .Select(item => new InventoryReservationItemResult(item.Sku, item.Quantity, item.Quantity))
                .ToArray();
            _states[reservationId] = new InventoryReservationState(
                reservationId,
                request.RequestId,
                "reserved",
                items);

            return Task.FromResult(new InventoryReservationResult(
                request.RequestId,
                "reserved",
                reservationId,
                items,
                null));
        }
    }

    public async Task ReleaseAsync(string reservationId, CancellationToken cancellationToken)
    {
        await ReleaseAsync(reservationId, new InventoryReleaseRequest(), cancellationToken);
    }

    public Task<InventoryReleaseResult?> ReleaseAsync(
        string reservationId,
        InventoryReleaseRequest request,
        CancellationToken cancellationToken)
    {
        lock (_reservations)
        {
            if (_states.TryGetValue(reservationId, out var state))
            {
                _states[reservationId] = state with { Status = "released" };
                return Task.FromResult<InventoryReleaseResult?>(
                    new InventoryReleaseResult(reservationId, "released"));
            }

            return Task.FromResult<InventoryReleaseResult?>(
                new InventoryReleaseResult(reservationId, "not_found"));
        }
    }

    public Task<InventoryReservationState?> ReconcileAsync(
        string reservationId,
        CancellationToken cancellationToken)
    {
        lock (_reservations)
        {
            _states.TryGetValue(reservationId, out var state);
            return Task.FromResult<InventoryReservationState?>(state);
        }
    }
}
