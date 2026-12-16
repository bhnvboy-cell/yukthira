using System.Collections.Concurrent;
using System.Security.Claims;

namespace YuktiraERP.Api.Middleware;

public class ApiThrottlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly int _maxRequestsPerMinute;
    private readonly ConcurrentDictionary<string, ClientRequestTracker> _clients = new();
    private long _lastCleanupTicks = DateTime.UtcNow.Ticks;

    public ApiThrottlingMiddleware(RequestDelegate next, int maxRequestsPerMinute = 100)
    {
        _next = next;
        _maxRequestsPerMinute = maxRequestsPerMinute;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        EvictExpiredTrackersIfNeeded();

        var bucketKey = ResolveBucketKey(context);
        var tracker = _clients.GetOrAdd(bucketKey, _ => new ClientRequestTracker());

        lock (tracker)
        {
            var now = DateTime.UtcNow;
            if (tracker.WindowStart == DateTime.MinValue || (now - tracker.WindowStart).TotalMinutes >= 1)
            {
                tracker.WindowStart = now;
                tracker.RequestCount = 0;
            }

            tracker.RequestCount++;

            var windowElapsed = (now - tracker.WindowStart).TotalSeconds;
            var resetSeconds = (int)Math.Ceiling(Math.Max(0, 60 - windowElapsed));

            context.Response.Headers.TryAdd("X-RateLimit-Limit", _maxRequestsPerMinute.ToString());
            context.Response.Headers.TryAdd("X-RateLimit-Remaining", Math.Max(0, _maxRequestsPerMinute - tracker.RequestCount).ToString());
            context.Response.Headers.TryAdd("X-RateLimit-Reset", DateTimeOffset.UtcNow.AddSeconds(resetSeconds).ToUnixTimeSeconds().ToString());

            if (tracker.RequestCount > _maxRequestsPerMinute)
            {
                context.Response.StatusCode = 429;
                context.Response.Headers.TryAdd("Retry-After", "60");
                return;
            }
        }

        await _next(context);
    }

    private void EvictExpiredTrackersIfNeeded()
    {
        var now = DateTime.UtcNow;
        var last = Interlocked.Read(ref _lastCleanupTicks);
        if ((now.Ticks - last) < TimeSpan.FromMinutes(2).Ticks && _clients.Count < 10_000)
            return;

        if (Interlocked.CompareExchange(ref _lastCleanupTicks, now.Ticks, last) != last)
            return;

        var cutoff = now.AddMinutes(-2);
        foreach (var kvp in _clients)
        {
            if (kvp.Value.WindowStart < cutoff)
                _clients.TryRemove(kvp.Key, out _);
        }
    }

    private static string ResolveBucketKey(HttpContext context)
    {
        // Only trust identity claims after signature validation by UseAuthentication().
        if (context.User?.Identity?.IsAuthenticated == true)
        {
            var subject = context.User.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? context.User.FindFirstValue("sub")
                ?? context.User.Identity.Name;
            if (!string.IsNullOrEmpty(subject))
                return $"user:{subject}";
        }

        return $"ip:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}";
    }

    private class ClientRequestTracker
    {
        public DateTime WindowStart { get; set; } = DateTime.MinValue;
        public int RequestCount { get; set; }
    }
}
