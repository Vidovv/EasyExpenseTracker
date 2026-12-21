using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Caching.Memory;

namespace EasyExpenseTracker.Web.Identity;

// Single application instance. Process restart signs everyone out.
// CookieAuthenticationHandler removes only this login's ticket on sign-out.
internal sealed class LocalTicketStore : ITicketStore, IDisposable
{
    internal static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);
    private const int Capacity = 2048;
    private readonly MemoryCache _tickets = new(new MemoryCacheOptions { SizeLimit = Capacity });
    private readonly object _gate = new();

    public Task<string> StoreAsync(AuthenticationTicket ticket)
    {
        var key = RandomNumberGenerator.GetHexString(64);
        lock (_gate)
        {
            if (_tickets.Count >= Capacity)
                _tickets.Compact(0.01);
            Save(key, ticket);
        }
        return Task.FromResult(key);
    }

    public Task RenewAsync(string key, AuthenticationTicket ticket)
    {
        lock (_gate)
        {
            // A concurrent renewal must not bring a signed-out session back to life.
            if (_tickets.TryGetValue(key, out _))
                Save(key, ticket);
        }
        return Task.CompletedTask;
    }

    private void Save(string key, AuthenticationTicket ticket) =>
        _tickets.Set(key, TicketSerializer.Default.Serialize(ticket),
            new MemoryCacheEntryOptions().SetSize(1).SetAbsoluteExpiration(Lifetime));

    public Task<AuthenticationTicket?> RetrieveAsync(string key)
    {
        var data = _tickets.Get<byte[]>(key);
        return Task.FromResult(data is null ? null : TicketSerializer.Default.Deserialize(data));
    }

    public Task RemoveAsync(string key)
    {
        lock (_gate)
            _tickets.Remove(key);
        return Task.CompletedTask;
    }

    public void Dispose() => _tickets.Dispose();
}
