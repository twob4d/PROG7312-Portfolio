using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace SmartX.Authentication;

public sealed class GatewayTicketStore : ITicketStore
{
    private readonly ConcurrentDictionary<string, AuthenticationTicket> _tickets = new();

    public Task<string> StoreAsync(AuthenticationTicket ticket)
    {
        foreach (var entry in _tickets)
        {
            if (entry.Value.Properties.ExpiresUtc <= DateTimeOffset.UtcNow)
            {
                _tickets.TryRemove(entry.Key, out _);
            }
        }

        string key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        _tickets[key] = ticket;
        return Task.FromResult(key);
    }

    public Task RenewAsync(string key, AuthenticationTicket ticket)
    {
        if (_tickets.TryGetValue(key, out AuthenticationTicket? previous))
        {
            _tickets.TryUpdate(key, ticket, previous);
        }
        return Task.CompletedTask;
    }

    public Task<AuthenticationTicket?> RetrieveAsync(string key)
    {
        if (_tickets.TryGetValue(key, out AuthenticationTicket? ticket) &&
            ticket.Properties.ExpiresUtc > DateTimeOffset.UtcNow)
        {
            return Task.FromResult<AuthenticationTicket?>(ticket);
        }
        _tickets.TryRemove(key, out _);
        return Task.FromResult<AuthenticationTicket?>(null);
    }

    public Task RemoveAsync(string key)
    {
        _tickets.TryRemove(key, out _);
        return Task.CompletedTask;
    }
}
