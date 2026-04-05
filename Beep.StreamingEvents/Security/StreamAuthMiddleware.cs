using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Security;

/// <summary>
/// Middleware that extracts bearer tokens from stream requests and
/// validates them against the configured <see cref="ITokenValidator"/>.
/// Sets <c>context.Metadata["identity"]</c> to a <see cref="StreamIdentity"/>
/// on success, or aborts the pipeline by throwing.
/// <para>
/// Implemented as both a producer and consumer interceptor at very low order (-100)
/// so it runs before all other interceptors.
/// </para>
/// <para>
/// When <see cref="RequireAuthenticated"/> is <c>true</c> (the default), requests
/// with no token are rejected with <see cref="UnauthorizedAccessException"/>.
/// Set to <c>false</c> only for internal test pipelines; never in production.
/// </para>
/// </summary>
public sealed class StreamAuthMiddleware : IProducerInterceptor, IConsumerInterceptor
{
    private readonly ITokenValidator _validator;

    /// <summary>Runs first — before all other interceptors.</summary>
    public int Order => -100;

    /// <summary>
    /// When <c>true</c> (default), a missing token throws <see cref="UnauthorizedAccessException"/>.
    /// When <c>false</c>, the request continues with a null identity — use only for
    /// internal/test pipelines where authentication is not required.
    /// </summary>
    public bool RequireAuthenticated { get; init; } = true;

    public StreamAuthMiddleware(ITokenValidator validator)
    {
        _validator = validator ?? throw new ArgumentNullException(nameof(validator));
    }

    public async Task OnBeforePublishAsync(
        IStreamInterceptorContext context,
        CancellationToken cancellationToken)
    {
        await ValidateAndSetIdentity(context, cancellationToken).ConfigureAwait(false);
    }

    public Task OnAfterPublishAsync(
        IStreamInterceptorContext context,
        PublishResult result,
        CancellationToken cancellationToken)
        => Task.CompletedTask;

    public async Task OnBeforeHandleAsync(
        IStreamInterceptorContext context,
        CancellationToken cancellationToken)
    {
        await ValidateAndSetIdentity(context, cancellationToken).ConfigureAwait(false);
    }

    public Task OnAfterHandleAsync(
        IStreamInterceptorContext context,
        EventProcessingResult result,
        CancellationToken cancellationToken)
        => Task.CompletedTask;

    private async Task ValidateAndSetIdentity(
        IStreamInterceptorContext context,
        CancellationToken ct)
    {
        string? token = ExtractBearerToken(context);
        if (string.IsNullOrEmpty(token))
        {
            if (RequireAuthenticated)
                throw new UnauthorizedAccessException(
                    "Authentication is required but no token was provided.");

            // RequireAuthenticated = false: allow anonymous for internal/test pipelines only.
            context.SetMetadata("identity", null!);
            return;
        }

        var result = await _validator.ValidateAsync(token, ct).ConfigureAwait(false);
        if (!result.IsValid)
            throw new UnauthorizedAccessException($"Token validation failed: {result.Error}");

        var identity = new StreamIdentity
        {
            Subject  = result.Subject,
            Issuer   = result.Issuer,
            Roles    = result.Roles,
            Scopes   = result.Scopes,
            TenantId = result.Claims.TryGetValue("tid", out var tid) ? tid : null,
            Claims   = result.Claims
        };

        context.SetMetadata("identity", identity);

        // Propagate tenant ID to headers if present.
        if (!string.IsNullOrEmpty(identity.TenantId) &&
            !context.Headers.ContainsKey(StreamHeaderNames.TenantId))
        {
            context.Headers[StreamHeaderNames.TenantId] = identity.TenantId;
        }
    }

    /// <summary>
    /// Extracts "Bearer {token}" from the security token header,
    /// or returns the raw header value if no "Bearer " prefix is present.
    /// </summary>
    private static string? ExtractBearerToken(IStreamInterceptorContext context)
    {
        if (!context.Headers.TryGetValue(StreamHeaderNames.SecurityToken, out var headerValue) ||
            string.IsNullOrWhiteSpace(headerValue))
            return null;

        const string prefix = "Bearer ";
        return headerValue.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            ? headerValue[prefix.Length..].Trim()
            : headerValue.Trim();
    }
}
